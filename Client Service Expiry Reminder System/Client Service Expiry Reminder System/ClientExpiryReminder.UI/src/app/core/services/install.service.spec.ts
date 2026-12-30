import { TestBed } from '@angular/core/testing';
import { InstallService } from './install.service';

function offerInstall() {
  let prompts = 0;
  const event = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
    prompt: async () => void prompts++,
  });
  globalThis.dispatchEvent(event);
  return { event, prompts: () => prompts };
}

describe('InstallService', () => {
  it('offers the install only once the browser allows it, and prompts once', async () => {
    const service = TestBed.inject(InstallService);
    expect(service.canInstall()).toBe(false);

    const offer = offerInstall();
    expect(service.canInstall()).toBe(true);
    expect(offer.event.defaultPrevented).toBe(true);

    await service.install();
    await service.install();
    expect(offer.prompts()).toBe(1);
    expect(service.canInstall()).toBe(false);
  });

  it('stops offering after the app was installed another way', () => {
    const service = TestBed.inject(InstallService);
    offerInstall();
    globalThis.dispatchEvent(new Event('appinstalled'));
    expect(service.canInstall()).toBe(false);
  });
});
