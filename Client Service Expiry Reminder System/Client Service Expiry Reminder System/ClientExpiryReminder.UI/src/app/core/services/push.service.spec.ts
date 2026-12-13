import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { describeDevice, PushService } from './push.service';

describe('describeDevice', () => {
  it.each([
    [
      'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36',
      0,
      'Desktop',
      'Chrome on Windows',
    ],
    [
      'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36 Edg/141.0.0.0',
      0,
      'Desktop',
      'Edge on Windows',
    ],
    [
      'Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Mobile Safari/537.36',
      5,
      'Android',
      'Chrome on Android',
    ],
    [
      'Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1',
      5,
      'iOS',
      'Safari on iPhone',
    ],
    // iPadOS asks for the desktop site and says "Macintosh"; touch points give it away.
    [
      'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Safari/605.1.15',
      5,
      'iOS',
      'Safari on iPad',
    ],
    [
      'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Safari/605.1.15',
      0,
      'Desktop',
      'Safari on macOS',
    ],
    ['Mozilla/5.0 (X11; Linux x86_64; rv:140.0) Gecko/20100101 Firefox/140.0', 0, 'Desktop', 'Firefox on Linux'],
    ['SomeBot/1.0', 0, 'Unknown', 'Browser'],
  ])('%s', (userAgent, touchPoints, platform, deviceName) => {
    expect(describeDevice(userAgent, touchPoints)).toEqual({ platform, deviceName });
  });
});

describe('PushService', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    localStorage.clear();
  });

  it('reports a browser without web push as unsupported, without calling the server', async () => {
    // jsdom has no service workers or Push API, like an old browser.
    const push = TestBed.inject(PushService);
    await push.init();
    expect(push.state()).toBe('unsupported');
    http.expectNone(() => true);
  });

  describe('in a browser with web push', () => {
    let permission: NotificationPermission;

    beforeEach(() => {
      permission = 'default';
      vi.stubGlobal('Notification', { get permission() { return permission; }, requestPermission: vi.fn() });
      vi.stubGlobal('PushManager', class {});
      Object.defineProperty(navigator, 'serviceWorker', {
        configurable: true,
        value: { addEventListener: vi.fn(), startMessages: vi.fn() },
      });
    });

    afterEach(() => {
      delete (navigator as { serviceWorker?: unknown }).serviceWorker;
    });

    const config = (enabled: boolean, reason: string | null = null) => ({
      success: true,
      data: { enabled, reason, apiKey: 'k', authDomain: null, projectId: 'p', messagingSenderId: '1', appId: 'a', vapidKey: 'v' },
    });

    async function init(push: PushService, response: object): Promise<void> {
      const done = push.init();
      await Promise.resolve();
      http.expectOne('/api/devices/push-config').flush(response);
      await done;
    }

    it('explains why push is not ready when Firebase is not configured on the server', async () => {
      const push = TestBed.inject(PushService);
      await init(push, config(false, 'The server has no Firebase service-account key (Firebase:CredentialsPath).'));
      expect(push.state()).toBe('not-ready');
      expect(push.reason()).toContain('service-account key');
    });

    it('is off until the user turns it on', async () => {
      const push = TestBed.inject(PushService);
      await init(push, config(true));
      expect(push.state()).toBe('off');
      expect(push.deviceId()).toBeNull();
    });

    it('shows blocked when the user denied notifications', async () => {
      permission = 'denied';
      const push = TestBed.inject(PushService);
      await init(push, config(true));
      expect(push.state()).toBe('blocked');
    });

    it('forgets this device when it was removed from another device', async () => {
      permission = 'granted';
      localStorage.setItem('push.deviceId', '7');
      const push = TestBed.inject(PushService);
      expect(push.deviceId()).toBe(7);

      const done = push.init();
      await Promise.resolve();
      http.expectOne('/api/devices/push-config').flush(config(true));
      await vi.waitFor(() => http.expectOne('/api/devices').flush({ success: true, data: [] }));
      await done.catch(() => undefined);

      expect(push.deviceId()).toBeNull();
      expect(localStorage.getItem('push.deviceId')).toBeNull();
    });
  });
});
