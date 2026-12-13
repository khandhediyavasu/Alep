import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { firstValueFrom } from 'rxjs';
import { COMPANY } from '../../core/company';
import { describeDevice, PushService } from '../../core/services/push.service';
import { toApiError } from '../../core/utils/api-utils';
import { SubscribePage } from '../../models/device.models';
import { DeviceApiService } from '../../services/device-api.service';
import { StatusBadge } from '../../shared/components/status-badge';
import { DaysLeftPipe, DmyDatePipe } from '../../shared/pipes/display.pipes';

type State = 'loading' | 'invalid' | 'error' | 'unsupported' | 'needs-install' | 'not-ready' | 'blocked' | 'off' | 'on' | 'working';

/**
 * The client's personal page (/subscribe/:link), opened from the link the admin sends them.
 * Shows their services and lets them turn on reminder notifications on this phone or computer.
 * Public: the unguessable link is the only key, and the page shows nothing but this client's own services.
 */
@Component({
  selector: 'app-subscribe',
  imports: [MatButtonModule, MatIconModule, MatProgressSpinnerModule, StatusBadge, DmyDatePipe, DaysLeftPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="subscribe">
      <header class="brand">
        <img [src]="company.logo" alt="" width="54" height="32" />
        <span class="brand-text">
          <span class="brand-name">{{ company.name }}</span>
          <span class="brand-tag">Renewal reminders</span>
        </span>
      </header>

      @switch (state()) {
        @case ('loading') {
          <section class="card center"><mat-spinner diameter="36" /></section>
        }
        @case ('invalid') {
          <section class="card center">
            <mat-icon class="big muted">link_off</mat-icon>
            <h1>This link doesn't work</h1>
            <p class="muted">It may be mistyped or no longer valid. Please ask us for a new link.</p>
          </section>
        }
        @case ('error') {
          <section class="card center">
            <mat-icon class="big muted">cloud_off</mat-icon>
            <h1>Can't load the page</h1>
            <p class="muted">{{ message() }}</p>
            <button mat-stroked-button type="button" (click)="load()">Try again</button>
          </section>
        }
        @default {
          @if (page(); as p) {
            <section class="card">
              <h1>Hello, {{ p.clientName }}</h1>
              <p class="muted">Your services and when they need renewing:</p>
              <ul class="services">
                @for (s of p.services; track $index) {
                  <li>
                    <div>
                      @if (s.serviceType === 'Other') {
                        <strong>{{ s.serviceName }}</strong>
                      } @else {
                        <strong>{{ s.serviceType }}</strong>
                        <span class="muted"> · {{ s.serviceName }}</span>
                      }
                      <div class="small">Valid upto {{ s.expiryDate | dmyDate }} · {{ s.daysRemaining | daysLeft }}</div>
                    </div>
                    <app-status-badge [status]="s.status" />
                  </li>
                }
              </ul>
            </section>

            <section class="card">
              <h2>Get reminders on this device</h2>
              @switch (state()) {
                @case ('on') {
                  <p class="ok"><mat-icon>check_circle</mat-icon> Reminders are turned on for this device.</p>
                  <p class="muted small">You'll get a notification before each service expires.</p>
                  <button mat-stroked-button type="button" (click)="turnOff()">Turn off</button>
                }
                @case ('working') {
                  <p class="row"><mat-spinner diameter="20" /> Please wait…</p>
                }
                @case ('blocked') {
                  <p>Notifications are blocked for this site.</p>
                  <p class="muted small">Tap the icon left of the address bar, allow Notifications, then reload this page.</p>
                }
                @case ('needs-install') {
                  <p>On iPhone and iPad, first add this page to your Home Screen:</p>
                  <p class="muted small">Tap <b>Share</b> → <b>Add to Home Screen</b>, open it from the Home Screen, then tap Turn on.</p>
                }
                @case ('unsupported') {
                  <p class="muted">This browser can't show notifications. Please open this link in Chrome, Edge, Firefox or Safari.</p>
                }
                @case ('not-ready') {
                  <p class="muted">Notifications aren't available right now. You will still receive reminders by email.</p>
                }
                @default {
                  <p class="muted">Tap the button and choose <b>Allow</b>. You'll get a notification before each service expires.</p>
                  <button mat-flat-button type="button" class="wide" (click)="turnOn()">
                    <mat-icon>notifications</mat-icon>
                    Turn on reminders
                  </button>
                }
              }
            </section>
          }
        }
      }

      <footer class="company">
        <b>{{ company.name }}</b>
        @for (line of company.addressLines; track $index) {
          <span>{{ line }}</span>
        }
        <span>GSTIN: {{ company.gstin }}</span>
      </footer>
    </main>
  `,
  styles: `
    .subscribe { max-width: 520px; margin: 0 auto; padding: 16px; display: grid; gap: 16px; }
    .brand { display: flex; align-items: center; gap: 12px; padding: 8px 4px 0; }
    .brand img { width: 54px; height: auto; }
    .brand-text { display: flex; flex-direction: column; line-height: 1.2; }
    .brand-name { font-weight: 800; font-size: 17px; letter-spacing: 0.02em; color: #2f5d34; text-transform: uppercase; }
    .brand-tag { font-size: 13px; color: var(--app-muted); }
    .company { display: grid; justify-items: center; gap: 2px; padding: 4px 8px 16px; text-align: center;
      font-size: 12px; color: var(--app-muted); }
    .company b { color: #2f5d34; font-size: 13px; }
    .card { background: var(--app-surface); border: 1px solid var(--app-border); border-radius: 12px; padding: 20px; }
    .center { text-align: center; display: grid; justify-items: center; gap: 8px; }
    h1 { font-size: 22px; margin: 0 0 4px; }
    h2 { font-size: 18px; margin: 0 0 8px; }
    .big { font-size: 48px; width: 48px; height: 48px; }
    .services { list-style: none; margin: 12px 0 0; padding: 0; display: grid; gap: 10px; }
    .services li { display: flex; justify-content: space-between; align-items: center; gap: 12px;
      padding: 10px 12px; border: 1px solid var(--app-border); border-radius: 8px; }
    .ok { display: flex; align-items: center; gap: 6px; color: #1b7f3b; font-weight: 500; }
    .row { display: flex; align-items: center; gap: 10px; }
    .wide { width: 100%; height: 48px; }
  `,
})
export class Subscribe implements OnInit {
  /** Route parameter: the client's sign-up link key. */
  readonly link = input.required<string>();

  private readonly api = inject(DeviceApiService);
  private readonly push = inject(PushService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly company = COMPANY;
  protected readonly page = signal<SubscribePage | null>(null);
  protected readonly state = signal<State>('loading');
  protected readonly message = signal('');

  /** The FCM address this browser registered for this client (remembered per link). */
  private get storageKey(): string {
    return `subscribe.fid.${this.link()}`;
  }

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.state.set('loading');
    this.api
      .getSubscribePage(this.link())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => {
          this.page.set(page);
          void this.checkPush(page);
        },
        error: (error: unknown) => {
          const info = toApiError(error);
          if (info.status === 404) this.state.set('invalid');
          else {
            this.message.set(info.message);
            this.state.set('error');
          }
        },
      });
  }

  /** Works out whether this device can get, or already gets, the client's notifications. */
  private async checkPush(page: SubscribePage): Promise<void> {
    if (!('serviceWorker' in navigator) || !('PushManager' in window) || !('Notification' in window)) {
      this.state.set(isIos() && !isStandalone() ? 'needs-install' : 'unsupported');
      return;
    }
    if (!page.pushConfig.enabled) return this.state.set('not-ready');
    if (Notification.permission === 'denied') return this.state.set('blocked');

    const on = localStorage.getItem(this.storageKey) !== null && Notification.permission === 'granted';
    this.state.set(on ? 'on' : 'off');
    // Already on: refresh the registration quietly so the server keeps a current address.
    if (on) await this.register(true).catch(() => undefined);
  }

  /** Call straight from the click: browsers only show the permission prompt for a user action. */
  protected async turnOn(): Promise<void> {
    const permission = await Notification.requestPermission();
    if (permission !== 'granted') {
      this.state.set(permission === 'denied' ? 'blocked' : 'off');
      return;
    }
    this.state.set('working');
    try {
      await this.register(false);
      this.state.set('on');
    } catch (error) {
      this.state.set('off');
      this.message.set(describe(error));
      alert(`Could not turn on reminders: ${describe(error)}`);
    }
  }

  protected async turnOff(): Promise<void> {
    const page = this.page();
    const fid = localStorage.getItem(this.storageKey);
    this.state.set('working');
    try {
      if (fid) await firstValueFrom(this.api.unregisterClientDevice(this.link(), fid));
      if (page) await this.push.releaseFidFor(page.pushConfig).catch(() => undefined);
      localStorage.removeItem(this.storageKey);
      this.state.set('off');
    } catch (error) {
      this.state.set('on');
      alert(`Could not turn off reminders: ${describe(error)}`);
    }
  }

  private async register(silent: boolean): Promise<void> {
    const page = this.page();
    if (!page) return;
    const fid = await this.push.getFidFor(page.pushConfig);
    await firstValueFrom(this.api.registerClientDevice(this.link(), { token: fid, ...describeDevice() }, silent));
    // This browser now gets this client's reminders; it is no longer an admin device.
    this.push.releaseAdminDevice();
    localStorage.setItem(this.storageKey, fid);
  }
}

function describe(error: unknown): string {
  if (error instanceof Error && !('status' in error)) return error.message.replace(/^Messaging: /, '');
  return toApiError(error).message;
}

function isIos(): boolean {
  return /iPad|iPhone|iPod/.test(navigator.userAgent) || (navigator.userAgent.includes('Macintosh') && navigator.maxTouchPoints > 1);
}

function isStandalone(): boolean {
  return matchMedia('(display-mode: standalone)').matches || (navigator as { standalone?: boolean }).standalone === true;
}
