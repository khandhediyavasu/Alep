import { computed, inject, Injectable, provideAppInitializer, signal } from '@angular/core';
import { isIos, isStandalone } from '../utils/platform';

/** Chrome, Edge and Samsung Internet send this when the site can be installed as an app. */
interface InstallPromptEvent extends Event {
  prompt(): Promise<unknown>;
}

/**
 * Installs the site as an app from our own button. The browser's "Add to Home screen" menu can also make
 * a plain shortcut that opens in the browser; this always opens the real install prompt.
 */
@Injectable({ providedIn: 'root' })
export class InstallService {
  private readonly offer = signal<InstallPromptEvent | null>(null);

  /** The browser offers to install the app: not installed yet, and supported. */
  readonly canInstall = computed(() => this.offer() !== null);

  /** iPhone and iPad have no install prompt: the user adds the app from Safari's Share menu. */
  readonly needsIosSteps = isIos() && !isStandalone();

  constructor() {
    globalThis.addEventListener?.('beforeinstallprompt', (event) => {
      event.preventDefault(); // our button replaces the browser's own banner
      this.offer.set(event as InstallPromptEvent);
    });
    globalThis.addEventListener?.('appinstalled', () => this.offer.set(null));
  }

  async install(): Promise<void> {
    const offer = this.offer();
    this.offer.set(null); // a prompt can be shown only once; the browser sends a new one if it was dismissed
    await offer?.prompt();
  }
}

/** Starts listening at start-up: the browser sends its offer once, soon after the page loads. */
export const provideInstallPrompt = () => provideAppInitializer(() => void inject(InstallService));
