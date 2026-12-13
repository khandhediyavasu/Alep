import { afterNextRender, ChangeDetectionStrategy, Component, DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatSnackBar } from '@angular/material/snack-bar';
import { RouterOutlet } from '@angular/router';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { filter } from 'rxjs';
import { PushService } from './core/services/push.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  template: '<router-outlet />',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  constructor() {
    const push = inject(PushService);
    const updates = inject(SwUpdate);
    const snackBar = inject(MatSnackBar);
    const destroyRef = inject(DestroyRef);

    // After the first screen is up: check push, and refresh this device's registration if it is on.
    // Not on a client's sign-up page (/subscribe/…): that browser belongs to the client, not to an admin.
    afterNextRender(() => {
      if (!location.pathname.startsWith('/subscribe/')) void push.init();
    });

    // Installed app: a new version was downloaded in the background.
    if (updates.isEnabled) {
      updates.versionUpdates
        .pipe(
          filter((event): event is VersionReadyEvent => event.type === 'VERSION_READY'),
          takeUntilDestroyed(destroyRef),
        )
        .subscribe(() => {
          snackBar
            .open('A new version of the app is available.', 'Reload', { panelClass: 'toast-info' })
            .onAction()
            .subscribe(() => document.location.reload());
        });
    }
  }
}
