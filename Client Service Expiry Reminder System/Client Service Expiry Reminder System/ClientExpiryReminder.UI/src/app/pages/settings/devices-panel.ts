import { ChangeDetectionStrategy, Component, DestroyRef, inject, OnInit, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { filter, finalize, switchMap } from 'rxjs';
import { PushService } from '../../core/services/push.service';
import { ToastService } from '../../core/services/toast.service';
import { toApiError } from '../../core/utils/api-utils';
import { formatTimestamp } from '../../core/utils/date-utils';
import { Device, PLATFORM_ICONS } from '../../models/device.models';
import { DeviceApiService } from '../../services/device-api.service';
import { ConfirmDialogService } from '../../shared/components/confirm-dialog';

/** Settings → push notifications: this device's on/off switch, the registered devices and the test push. */
@Component({
  selector: 'app-devices-panel',
  imports: [MatButtonModule, MatIconModule, MatProgressSpinnerModule, MatTooltipModule],
  templateUrl: './devices-panel.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DevicesPanel implements OnInit {
  private readonly api = inject(DeviceApiService);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmDialogService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly push = inject(PushService);

  /** The device list changed (the status panel shows the count). */
  readonly changed = output<void>();

  protected readonly devices = signal<Device[]>([]);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  /** Id of the device being tested or removed; 0 = all devices. */
  protected readonly busyId = signal<number | null>(null);

  protected readonly platformIcons = PLATFORM_ICONS;
  protected readonly formatTimestamp = formatTimestamp;

  ngOnInit(): void {
    void this.push.init();
    this.loadDevices();
  }

  protected loadDevices(): void {
    this.loading.set(true);
    this.loadError.set(null);
    this.api
      .getDevices(true)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (devices) => this.devices.set(devices),
        error: (error: unknown) => this.loadError.set(toApiError(error).message),
      });
  }

  protected async turnOn(): Promise<void> {
    if (await this.push.enable()) this.afterChange();
  }

  protected async turnOff(): Promise<void> {
    await this.push.disable();
    this.afterChange();
  }

  protected sendTest(device: Device | null): void {
    this.busyId.set(device?.id ?? 0);
    this.api
      .sendTestPush(device?.id ?? null)
      .pipe(
        finalize(() => this.busyId.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          if (response.data?.deliveryStatus === 'Sent') this.toast.success(response.message ?? 'Test notification sent.');
          else this.toast.error(response.message ?? 'Test notification failed.');
          // Devices that no longer exist are removed by the server.
          this.afterChange();
        },
        // The error toast comes from the HTTP interceptor.
      });
  }

  protected remove(device: Device): void {
    const isThis = device.id === this.push.deviceId();
    this.confirm
      .confirm({
        title: 'Stop notifications on this device?',
        message: `${device.deviceName ?? 'This device'} will no longer receive reminders.`,
        detail: isThis ? 'This is the device you are using now.' : 'It can be turned on again from that device.',
        confirmText: 'Stop notifications',
        danger: true,
      })
      .pipe(
        filter(Boolean),
        switchMap(() => {
          this.busyId.set(device.id);
          return this.api.unregister(device.id).pipe(finalize(() => this.busyId.set(null)));
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(async (response) => {
        if (isThis) await this.push.forgetThisDevice();
        this.toast.success(response.message ?? 'Notifications turned off for that device.');
        this.afterChange();
      });
  }

  private afterChange(): void {
    this.loadDevices();
    this.changed.emit();
  }
}
