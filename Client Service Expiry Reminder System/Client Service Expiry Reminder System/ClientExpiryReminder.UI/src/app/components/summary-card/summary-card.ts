import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatRippleModule } from '@angular/material/core';
import { Params, RouterLink } from '@angular/router';

export type SummaryTone = 'primary' | 'sky' | 'teal' | 'violet' | 'success' | 'warning' | 'danger' | 'neutral';

/** A dashboard count card. Clicking it opens the matching filtered list. */
@Component({
  selector: 'app-summary-card',
  imports: [RouterLink, MatIconModule, MatRippleModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a
      class="summary-card"
      [class]="'summary-card tone-' + tone()"
      matRipple
      [routerLink]="link()"
      [queryParams]="queryParams()"
      [attr.aria-label]="label() + ': ' + (value() ?? 'loading')"
    >
      <span class="summary-icon"><mat-icon>{{ icon() }}</mat-icon></span>
      <span class="summary-text">
        <span class="summary-value">{{ value() ?? '–' }}</span>
        <span class="summary-label">{{ label() }}</span>
        @if (caption()) {
          <span class="summary-caption">{{ caption() }}</span>
        }
      </span>
    </a>
  `,
})
export class SummaryCard {
  readonly label = input.required<string>();
  readonly value = input<number | null>(null);
  readonly icon = input('info');
  readonly tone = input<SummaryTone>('primary');
  readonly caption = input<string>();
  readonly link = input<string>('/');
  readonly queryParams = input<Params | null>(null);
}
