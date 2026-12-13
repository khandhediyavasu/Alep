import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ExpiryTable } from '../../components/expiry-table/expiry-table';
import { PageHeader } from '../../shared/components/page-header';

/** Expiry Reports: every client service, filterable; filters are kept in the URL. (Excel export: Phase 7.) */
@Component({
  selector: 'app-reports',
  imports: [PageHeader, ExpiryTable],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header
      heading="Expiry Reports"
      subtitle="Every client service with its expiry date and status. Filter, sort, bookmark or export the view you need."
    />
    <app-expiry-table [syncWithUrl]="true" [showExport]="true" />
  `,
})
export class Reports {}
