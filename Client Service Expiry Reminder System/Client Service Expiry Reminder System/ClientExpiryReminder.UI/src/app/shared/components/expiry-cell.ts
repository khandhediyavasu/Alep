import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { ServiceStatus } from '../../models/client.models';
import { DaysLeftPipe, DmyDatePipe } from '../pipes/display.pipes';

export interface ExpiryInfo {
  expiryDate: string;
  daysRemaining: number;
  status: ServiceStatus;
}

/** An expiry date with a coloured "In 15 days" / "Expired 3 days ago" caption, or "—" if absent. */
@Component({
  selector: 'app-expiry-cell',
  imports: [DmyDatePipe, DaysLeftPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (expiry(); as e) {
      <span class="expiry-cell">
        <span class="expiry-date">{{ e.expiryDate | dmyDate }}</span>
        <span class="expiry-days" [class]="'expiry-days days-' + e.status">{{ e.daysRemaining | daysLeft }}</span>
      </span>
    } @else {
      <span class="muted" aria-label="Not held">—</span>
    }
  `,
})
export class ExpiryCell {
  readonly expiry = input<ExpiryInfo | null | undefined>();
}
