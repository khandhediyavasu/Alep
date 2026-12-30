import { inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import type { Messaging } from 'firebase/messaging';
import { firstValueFrom } from 'rxjs';
import { Device, DevicePlatform, PushConfig } from '../../models/device.models';
import { DeviceApiService } from '../../services/device-api.service';
import { toApiError } from '../utils/api-utils';
import { ToastService } from './toast.service';

/**
 * Where push stands on this browser:
 * - checking: not known yet
 * - unsupported: the browser can't receive web push
 * - needs-install: iPhone/iPad; push works only in the app added to the Home Screen (iOS 16.4+)
 * - not-ready: Firebase isn't configured on the server (see `reason`)
 * - blocked: the user blocked notifications for this site
 * - off / on: this device does not / does receive notifications
 * - working: turning on or off right now
 */
export type PushState = 'checking' | 'unsupported' | 'needs-install' | 'not-ready' | 'blocked' | 'off' | 'on' | 'working';

/** Service worker that receives FCM web push. Its own scope keeps it apart from the Angular worker. */
const PUSH_SW_URL = '/firebase-messaging-sw.js';
const PUSH_SW_SCOPE = '/firebase-cloud-messaging-push-scope';
const DEVICE_ID_KEY = 'push.deviceId';
const REGISTER_TIMEOUT_MS = 30_000;

/**
 * Push notifications through Firebase Cloud Messaging (FCM).
 *
 * Turning on: browser permission → push service worker → Firebase JS SDK register() → the device's
 * Firebase Installation ID (FID) arrives in onRegistered() → POST /api/devices/register.
 * The Firebase SDK is loaded only when push is used, so it adds nothing to the app's start-up size.
 */
@Injectable({ providedIn: 'root' })
export class PushService {
  private readonly api = inject(DeviceApiService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  private readonly _state = signal<PushState>('checking');
  private readonly _reason = signal<string | null>(null);
  private readonly _deviceId = signal<number | null>(readStoredId());

  /** Where push stands on this browser. */
  readonly state = this._state.asReadonly();
  /** Why push can't be used (not-ready / unsupported), for the Settings page. */
  readonly reason = this._reason.asReadonly();
  /** Id of this browser in GET /api/devices, when it receives notifications. */
  readonly deviceId = this._deviceId.asReadonly();

  private config: PushConfig | null = null;
  private messaging: Messaging | null = null;
  private initialised: Promise<void> | null = null;
  private listening = false;
  private pendingFid: { resolve: (fid: string) => void; reject: (error: unknown) => void } | null = null;

  /** Works out the state and, if this device is on, refreshes its registration. Safe to call repeatedly. */
  init(): Promise<void> {
    this.initialised ??= this.initialise();
    return this.initialised;
  }

  /** Checks again, e.g. after the server's Firebase settings were changed. */
  recheck(): Promise<void> {
    this.initialised = this.initialise();
    return this.initialised;
  }

  /**
   * Turns notifications on for this device. Call it straight from a click: browsers only show the
   * permission prompt in response to the user's action.
   */
  async enable(): Promise<boolean> {
    // Ask first, before any other await, so the click still counts as the user's action (Safari).
    const permission = await Notification.requestPermission();
    if (permission !== 'granted') {
      this._state.set(permission === 'denied' ? 'blocked' : 'off');
      if (permission === 'denied') this.toast.error('Notifications are blocked for this site. Allow them in the browser\'s site settings.');
      return false;
    }

    this._state.set('working');
    try {
      const device = await this.registerDevice(false);
      this._state.set('on');
      this.toast.success(`Notifications turned on for ${device.deviceName ?? 'this device'}.`);
      return true;
    } catch (error) {
      this._state.set('off');
      this.toast.error(`Could not turn on notifications: ${describe(error)}`);
      return false;
    }
  }

  /** Turns notifications off for this device (on the server and in Firebase). */
  async disable(): Promise<void> {
    const id = this._deviceId();
    this._state.set('working');
    try {
      if (id !== null) await firstValueFrom(this.api.unregister(id, true)).catch(ignoreNotFound);
      await this.unregisterFirebase();
      this.forget();
      this._state.set('off');
      this.toast.success('Notifications turned off for this device.');
    } catch (error) {
      this._state.set('on');
      this.toast.error(`Could not turn off notifications: ${describe(error)}`);
    }
  }

  /** Another device's list removed this one: stop locally too. */
  async forgetThisDevice(): Promise<void> {
    await this.unregisterFirebase().catch(() => undefined);
    this.forget();
    this._state.set(this.config?.enabled ? 'off' : 'not-ready');
  }

  private async initialise(): Promise<void> {
    this._state.set('checking');
    this._reason.set(null);

    if (!('serviceWorker' in navigator) || !('PushManager' in window) || !('Notification' in window)) {
      this._state.set(isIos() && !isStandalone() ? 'needs-install' : 'unsupported');
      return;
    }
    this.listenToServiceWorker();

    try {
      this.config = await firstValueFrom(this.api.getPushConfig());
    } catch (error) {
      this._reason.set(describe(error));
      this._state.set('not-ready');
      return;
    }
    if (!this.config.enabled) {
      this._reason.set(this.config.reason);
      this._state.set('not-ready');
      return;
    }
    if (Notification.permission === 'denied') {
      this._state.set('blocked');
      return;
    }

    const id = this._deviceId();
    if (id === null || Notification.permission !== 'granted') {
      this._state.set('off');
      return;
    }

    // This device was on. If it was removed elsewhere (or stopped working), respect that;
    // otherwise refresh the registration so the server keeps a current address for it.
    try {
      const devices = await firstValueFrom(this.api.getDevices(true));
      if (!devices.some((d) => d.id === id)) {
        await this.forgetThisDevice();
        return;
      }
      this._state.set('on');
      await this.registerDevice(true);
    } catch {
      // Offline or the server is unavailable: keep showing "on"; the next start refreshes it.
      this._state.set('on');
    }
  }

  /** Firebase register() → FID via onRegistered → saved on the server. */
  private async registerDevice(silent: boolean): Promise<Device> {
    const config = this.config;
    if (!config?.enabled) throw new Error(config?.reason ?? 'Push is not configured on the server.');

    const fid = await this.requestFid(config);
    const device = await firstValueFrom(this.api.register({ token: fid, ...describeDevice() }, silent));
    this.remember(device.id);
    return device;
  }

  /**
   * For a client's sign-up page: this browser's FCM address (FID), registering with Firebase if needed.
   * Notification permission must already be granted. The caller saves the FID for the client.
   */
  async getFidFor(config: PushConfig): Promise<string> {
    if (!config.enabled) throw new Error(config.reason ?? 'Push is not configured on the server.');
    this.listenToServiceWorker();
    return this.requestFid(config);
  }

  /** For a client's sign-up page: stop Firebase delivering to this browser. */
  async releaseFidFor(config: PushConfig): Promise<void> {
    if (!config.enabled) return;
    const { fcm, messaging } = await this.loadMessaging(config);
    await fcm.unregister(messaging);
  }

  /**
   * This browser now belongs to a client (its one FCM address moved to them on the server):
   * stop treating it as an admin device here, without touching its Firebase registration.
   */
  releaseAdminDevice(): void {
    this.forget();
  }

  private async requestFid(config: PushConfig): Promise<string> {
    const { fcm, messaging } = await this.loadMessaging(config);
    const registration = await navigator.serviceWorker.register(PUSH_SW_URL, { scope: PUSH_SW_SCOPE });
    await waitUntilActive(registration);

    const fid = await new Promise<string>((resolve, reject) => {
      const timer = setTimeout(() => reject(new Error('Firebase did not answer in time.')), REGISTER_TIMEOUT_MS);
      this.pendingFid = {
        resolve: (value) => (clearTimeout(timer), resolve(value)),
        reject: (error) => (clearTimeout(timer), reject(error)),
      };
      fcm.register(messaging, { vapidKey: config.vapidKey ?? undefined, serviceWorkerRegistration: registration })
        .catch((error) => this.pendingFid?.reject(error));
    }).finally(() => (this.pendingFid = null));

    return fid;
  }

  private async onFid(fid: string): Promise<void> {
    if (this.pendingFid) {
      this.pendingFid.resolve(fid);
      return;
    }
    // A new FID outside register(): Firebase rotated it. Keep the server up to date.
    if (this._deviceId() === null) return;
    try {
      const device = await firstValueFrom(this.api.register({ token: fid, ...describeDevice() }, true));
      this.remember(device.id);
    } catch {
      // The next app start registers again.
    }
  }

  /** Deletes this device's FCM registration, so Firebase stops delivering to it. */
  private async unregisterFirebase(): Promise<void> {
    if (!this.config?.enabled) return;
    const { fcm, messaging } = await this.loadMessaging(this.config);
    await fcm.unregister(messaging);
  }

  /** Loads the Firebase SDK on first use and creates the Messaging instance once. */
  private async loadMessaging(config: PushConfig): Promise<{ fcm: typeof import('firebase/messaging'); messaging: Messaging }> {
    const [{ getApp, getApps, initializeApp }, fcm] = await Promise.all([import('firebase/app'), import('firebase/messaging')]);
    if (!(await fcm.isSupported())) throw new Error('This browser does not support push notifications.');

    if (!this.messaging) {
      const app = getApps().length
        ? getApp()
        : initializeApp({
            apiKey: config.apiKey ?? undefined,
            authDomain: config.authDomain ?? undefined,
            projectId: config.projectId ?? undefined,
            messagingSenderId: config.messagingSenderId ?? undefined,
            appId: config.appId ?? undefined,
          });
      this.messaging = fcm.getMessaging(app);
      // Fires for every register() call, and by itself when Firebase rotates the device's FID.
      fcm.onRegistered(this.messaging, (fid) => void this.onFid(fid));
    }
    return { fcm, messaging: this.messaging };
  }

  /** Messages from the push service worker: a push while the app is open, or a clicked notification. */
  private listenToServiceWorker(): void {
    if (this.listening) return;
    this.listening = true;
    navigator.serviceWorker.addEventListener('message', (event: MessageEvent) => {
      const message = event.data as { type?: string; title?: string; body?: string; url?: string } | null;
      if (message?.type === 'push-received') {
        this.toast.info([message.title, message.body].filter(Boolean).join(': '));
      } else if (message?.type === 'push-open' && message.url?.startsWith('/')) {
        void this.router.navigateByUrl(message.url);
      }
    });
    navigator.serviceWorker.startMessages();
  }

  private remember(id: number): void {
    this._deviceId.set(id);
    localStorage.setItem(DEVICE_ID_KEY, String(id));
  }

  private forget(): void {
    this._deviceId.set(null);
    localStorage.removeItem(DEVICE_ID_KEY);
  }
}

function readStoredId(): number | null {
  const value = Number(globalThis.localStorage?.getItem(DEVICE_ID_KEY));
  return Number.isInteger(value) && value > 0 ? value : null;
}

function ignoreNotFound(error: unknown): void {
  if (toApiError(error).status !== 404) throw error;
}

function describe(error: unknown): string {
  if (error instanceof Error && !('status' in error)) {
    // Firebase errors read "Messaging: The notification permission was not granted… (messaging/permission-blocked)."
    return error.message.replace(/^Messaging: /, '');
  }
  return toApiError(error).message;
}

async function waitUntilActive(registration: ServiceWorkerRegistration): Promise<void> {
  if (registration.active) return;
  const worker = registration.installing ?? registration.waiting;
  if (!worker) return;
  await new Promise<void>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('The push service worker did not start.')), REGISTER_TIMEOUT_MS);
    worker.addEventListener('statechange', () => {
      if (worker.state === 'activated') {
        clearTimeout(timer);
        resolve();
      }
    });
  });
}

function isIos(): boolean {
  return /iPad|iPhone|iPod/.test(navigator.userAgent) || (navigator.userAgent.includes('Macintosh') && navigator.maxTouchPoints > 1);
}

function isStandalone(): boolean {
  return matchMedia('(display-mode: standalone)').matches || (navigator as { standalone?: boolean }).standalone === true;
}

/** Platform and a readable name such as "Chrome on Windows". */
export function describeDevice(userAgent = navigator.userAgent, touchPoints = navigator.maxTouchPoints): {
  platform: DevicePlatform;
  deviceName: string;
} {
  const ua = userAgent;
  const os = /Android/.test(ua) ? 'Android'
    : /iPhone|iPod/.test(ua) ? 'iPhone'
    : /iPad/.test(ua) || (/Macintosh/.test(ua) && touchPoints > 1) ? 'iPad'
    : /Windows/.test(ua) ? 'Windows'
    : /Mac OS X|Macintosh/.test(ua) ? 'macOS'
    : /CrOS/.test(ua) ? 'ChromeOS'
    : /Linux/.test(ua) ? 'Linux'
    : null;
  const browser = /Edg\//.test(ua) ? 'Edge'
    : /OPR\/|Opera/.test(ua) ? 'Opera'
    : /SamsungBrowser/.test(ua) ? 'Samsung Internet'
    : /Firefox\/|FxiOS/.test(ua) ? 'Firefox'
    : /CriOS|Chrome\//.test(ua) ? 'Chrome'
    : /Safari\//.test(ua) ? 'Safari'
    : 'Browser';
  const platform: DevicePlatform = os === 'Android' ? 'Android'
    : os === 'iPhone' || os === 'iPad' ? 'iOS'
    : os === null ? 'Unknown'
    : 'Desktop';
  return { platform, deviceName: os ? `${browser} on ${os}` : browser };
}
