import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { statusLabel } from '../../core/utils/status-utils';
import { ServiceStatus } from '../../models/client.models';

/** Coloured pill: green Active, amber Expiring Soon, red Expired. */
@Component({
  selector: 'app-status-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="status-badge" [class]="'status-badge status-' + status()">{{ text() }}</span>`,
})
export class StatusBadge {
  readonly status = input.required<ServiceStatus>();
  /** Optional override of the label text. */
  readonly label = input<string>();

  protected readonly text = computed(() => this.label() || statusLabel(this.status()));
}
