import { SortDirection } from './api.models';

/** Other: any further service, named per client (Client.otherServices). */
export type ServiceType = 'CTE' | 'CCA' | 'CGWA' | 'Other';
export type ServiceStatus = 'Active' | 'ExpiringSoon' | 'Expired';

/** Chosen by the user. Only Active clients get automatic reminders. */
export type ClientAccountStatus = 'Active' | 'Enquiry' | 'OnHold' | 'Inactive';

export const ACCOUNT_STATUSES: readonly { status: ClientAccountStatus; label: string; hint: string }[] = [
  { status: 'Active', label: 'Active', hint: 'Gets automatic reminders' },
  { status: 'Enquiry', label: 'Enquiry', hint: 'Asked about services; no reminders, service dates optional' },
  { status: 'OnHold', label: 'On hold', hint: 'No automatic reminders for now' },
  { status: 'Inactive', label: 'Inactive', hint: 'No longer a client; no reminders' },
];

export interface ServiceTypeInfo {
  type: ServiceType;
  name: string;
  /** Matching field of Client / ClientSaveRequest. */
  field: 'cteExpiryDate' | 'ccaExpiryDate' | 'cgwaExpiryDate' | 'otherExpiryDate';
}

export const SERVICE_TYPES: readonly ServiceTypeInfo[] = [
  { type: 'CTE', name: 'Consent to Establish', field: 'cteExpiryDate' },
  { type: 'CCA', name: 'Consolidated Consent & Authorisation', field: 'ccaExpiryDate' },
  { type: 'CGWA', name: 'Central Ground Water Authority NOC', field: 'cgwaExpiryDate' },
];

/** The per-client "other" service; its real name is the client's otherServiceName. */
export const OTHER_SERVICE: ServiceTypeInfo = { type: 'Other', name: 'Other service', field: 'otherExpiryDate' };

/** Every service type, for filters. */
export const ALL_SERVICE_TYPES: readonly ServiceTypeInfo[] = [...SERVICE_TYPES, OTHER_SERVICE];

/** "CTE", or the other service's own name. */
export function serviceLabel(service: { serviceType: ServiceType; otherServiceName?: string | null }): string {
  return service.serviceType === 'Other' ? service.otherServiceName || 'Other' : service.serviceType;
}

export const SERVICE_STATUSES: readonly { status: ServiceStatus; label: string }[] = [
  { status: 'Active', label: 'Active' },
  { status: 'ExpiringSoon', label: 'Expiring Soon' },
  { status: 'Expired', label: 'Expired' },
];

/** One service of a client with its computed status (dates are `yyyy-MM-dd`). */
export interface ServiceExpiry {
  serviceType: ServiceType;
  /** For 'Other': which of the client's other services, and its name. */
  otherServiceId?: number | null;
  otherServiceName?: string | null;
  expiryDate: string;
  /** Days from today (Asia/Kolkata) to the expiry date; negative once expired. */
  daysRemaining: number;
  status: ServiceStatus;
  statusLabel: string;
}

export interface Client {
  id: number;
  clientName: string;
  area: string;
  /** Normalised 10-digit mobile number. */
  phoneNumber: string;
  emailAddress: string;
  /** ID with the Gujarat Pollution Control Board. */
  gpcbId: string | null;
  cteExpiryDate: string | null;
  ccaExpiryDate: string | null;
  cgwaExpiryDate: string | null;
  /** Services beyond CTE / CCA / CGWA, by expiry date. */
  otherServices: OtherService[];
  services: ServiceExpiry[];
  nearestExpiryDate: string | null;
  overallStatus: ServiceStatus;
  overallStatusLabel: string;
  accountStatus: ClientAccountStatus;
  /** "Active", "On hold" or "Inactive". */
  accountStatusLabel: string;
  /** ISO timestamp, UTC. */
  createdAt: string;
  updatedAt: string;
}

/** Body of POST /api/clients and PUT /api/clients/{id}. */
export interface ClientSaveRequest {
  clientName: string;
  area: string;
  phoneNumber: string;
  emailAddress: string;
  /** ID with the Gujarat Pollution Control Board. */
  gpcbId: string | null;
  cteExpiryDate: string | null;
  ccaExpiryDate: string | null;
  cgwaExpiryDate: string | null;
  /** The full list: rows with an id update that service, rows without add one, missing ones are removed. */
  otherServices: OtherServiceRequest[];
  accountStatus: ClientAccountStatus;
}

/** One of the client's other services (e.g. Fire NOC). */
export interface OtherService {
  id: number;
  serviceName: string;
  /** yyyy-MM-dd */
  expiryDate: string;
}

export interface OtherServiceRequest {
  id: number | null;
  serviceName: string;
  expiryDate: string | null;
}

export type ClientSortBy = 'Name' | 'Area' | 'Expiry' | 'CteExpiry' | 'CcaExpiry' | 'CgwaExpiry' | 'CreatedAt';

/** Query string of GET /api/clients. */
export interface ClientQuery {
  search?: string | null;
  area?: string | null;
  phone?: string | null;
  serviceType?: ServiceType | null;
  status?: ServiceStatus | null;
  accountStatus?: ClientAccountStatus | null;
  expiryFrom?: string | null;
  expiryTo?: string | null;
  page: number;
  pageSize: number;
  sortBy: ClientSortBy;
  sortDir: SortDirection;
}

/** New: not in the system yet. Duplicate and Invalid rows are skipped. */
export type ClientImportOutcome = 'New' | 'Duplicate' | 'Invalid';

export interface ClientImportRow {
  /** Row number as shown in Excel. */
  rowNumber: number;
  clientName: string;
  area: string;
  outcome: ClientImportOutcome;
  /** Why the row is skipped; null for new clients. */
  reason: string | null;
}

/** Result of POST /api/clients/import. */
export interface ClientImportResult {
  /** True when nothing was saved. */
  preview: boolean;
  newCount: number;
  duplicateCount: number;
  invalidCount: number;
  /** New clients with a service expiring soon: automatic reminders to them can start straight away. */
  expiringSoonCount: number;
  rows: ClientImportRow[];
}
