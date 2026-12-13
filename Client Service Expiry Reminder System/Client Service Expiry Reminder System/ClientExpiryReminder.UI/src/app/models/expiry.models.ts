import { SortDirection } from './api.models';
import { ClientAccountStatus, ServiceStatus, ServiceType } from './client.models';

/** GET /api/dashboard/summary. Service counts cover active clients only. */
export interface DashboardSummary {
  totalClients: number;
  totalCteServices: number;
  totalCcaServices: number;
  totalCgwaServices: number;
  expiringSoonServices: number;
  expiredServices: number;
  activeServices: number;
  /** The "Expiring Soon" threshold in days (setting Reminder.ExpiringSoonDays). */
  expiringSoonDays: number;
  /** Today in the business time zone, `yyyy-MM-dd`. */
  today: string;
}

/** One client service: a row of the expiry overview. */
export interface ServiceExpiryRow {
  clientId: number;
  clientName: string;
  area: string;
  phoneNumber: string;
  emailAddress: string;
  accountStatus: ClientAccountStatus;
  accountStatusLabel: string;
  serviceType: ServiceType;
  /** For 'Other': which of the client's other services, and its name. */
  otherServiceId?: number | null;
  otherServiceName?: string | null;
  expiryDate: string;
  daysRemaining: number;
  status: ServiceStatus;
  statusLabel: string;
}

export type ExpirySortBy = 'ExpiryDate' | 'ClientName' | 'Area' | 'ServiceType';

/** Query string of GET /api/reports/expiry. */
export interface ExpiryQuery {
  clientName?: string | null;
  area?: string | null;
  phone?: string | null;
  serviceType?: ServiceType | null;
  status?: ServiceStatus | null;
  accountStatus?: ClientAccountStatus | null;
  fromDate?: string | null;
  toDate?: string | null;
  page: number;
  pageSize: number;
  sortBy: ExpirySortBy;
  sortDir: SortDirection;
}
