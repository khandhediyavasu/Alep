import { SortDirection } from './api.models';

export type InquiryServiceType = 'CTE' | 'CCA' | 'EPR' | 'CGWA' | 'ECMining' | 'ECConstruction' | 'ETP' | 'STP' | 'Other';
export type InquirySource = 'PhoneCall' | 'WalkIn' | 'Email' | 'WhatsApp' | 'Reference' | 'Website' | 'Other';
export type InquiryStatus = 'New' | 'FollowUp' | 'QuotationSent' | 'Confirmed' | 'Converted' | 'Lost';

export interface InquiryServiceInfo {
  type: InquiryServiceType;
  /** Short label shown on chips. */
  label: string;
  name: string;
}

/** The services a party can ask about, in display order. */
export const INQUIRY_SERVICES: readonly InquiryServiceInfo[] = [
  { type: 'CTE', label: 'CTE', name: 'Consent to Establish' },
  { type: 'CCA', label: 'CCA', name: 'Consolidated Consent & Authorisation' },
  { type: 'EPR', label: 'EPR', name: 'Extended Producer Responsibility' },
  { type: 'CGWA', label: 'CGWA', name: 'Central Ground Water Authority NOC' },
  { type: 'ECMining', label: 'EC – Mining', name: 'Environmental Clearance – Mining' },
  { type: 'ECConstruction', label: 'EC – Construction', name: 'Environmental Clearance – Construction' },
  { type: 'ETP', label: 'ETP', name: 'Effluent Treatment Plant' },
  { type: 'STP', label: 'STP', name: 'Sewage Treatment Plant' },
  { type: 'Other', label: 'Other', name: 'Any other service' },
];

export function inquiryServiceLabel(type: InquiryServiceType): string {
  return INQUIRY_SERVICES.find((s) => s.type === type)?.label ?? type;
}

export const INQUIRY_SOURCES: readonly { source: InquirySource; label: string }[] = [
  { source: 'PhoneCall', label: 'Phone call' },
  { source: 'WalkIn', label: 'Walk-in' },
  { source: 'Email', label: 'Email' },
  { source: 'WhatsApp', label: 'WhatsApp' },
  { source: 'Reference', label: 'Reference' },
  { source: 'Website', label: 'Website' },
  { source: 'Other', label: 'Other' },
];

export const INQUIRY_STATUSES: readonly { status: InquiryStatus; label: string; hint: string }[] = [
  { status: 'New', label: 'New', hint: 'Just received; not followed up yet' },
  { status: 'FollowUp', label: 'In follow-up', hint: 'In discussion: calls, visits, documents' },
  { status: 'QuotationSent', label: 'Quotation sent', hint: 'Waiting for their decision' },
  { status: 'Confirmed', label: 'Confirmed', hint: 'They said yes: convert to a client' },
  { status: 'Converted', label: 'Converted to client', hint: 'Now a client' },
  { status: 'Lost', label: 'Lost', hint: 'Not interested or went elsewhere' },
];

/** Statuses the user can pick (Converted is reached only by converting). */
export const EDITABLE_INQUIRY_STATUSES = INQUIRY_STATUSES.filter((s) => s.status !== 'Converted');

export function isOpenInquiry(status: InquiryStatus): boolean {
  return status !== 'Converted' && status !== 'Lost';
}

export interface InquiryRemark {
  id: number;
  remark: string;
  /** ISO timestamp, UTC. */
  createdAt: string;
}

export interface Inquiry {
  id: number;
  /** "INQ-0007" */
  inquiryNumber: string;
  clientName: string;
  contactPerson: string | null;
  area: string;
  phoneNumber: string;
  emailAddress: string | null;
  /** yyyy-MM-dd */
  inquiryDate: string;
  source: InquirySource;
  sourceLabel: string;
  status: InquiryStatus;
  statusLabel: string;
  services: InquiryServiceType[];
  otherServiceDetails: string | null;
  requirement: string | null;
  nextFollowUpDate: string | null;
  isFollowUpDue: boolean;
  /** Newest first. */
  remarks: InquiryRemark[];
  convertedClientId: number | null;
  /** Null if the client has since been deleted. */
  convertedClientName: string | null;
  convertedAt: string | null;
  /** When the thank-you letter was last emailed to the inquirer (ISO, UTC); null = never. */
  thankYouEmailSentAt: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface InquirySaveRequest {
  clientName: string;
  contactPerson: string | null;
  area: string;
  phoneNumber: string;
  emailAddress: string | null;
  inquiryDate: string | null;
  source: InquirySource;
  status: InquiryStatus;
  services: InquiryServiceType[];
  otherServiceDetails: string | null;
  requirement: string | null;
  nextFollowUpDate: string | null;
  /** On create only: first remark. */
  remark?: string | null;
}

export interface InquiryRemarkRequest {
  remark: string;
  nextFollowUpDate?: string | null;
  status?: InquiryStatus | null;
}

export interface InquirySummary {
  total: number;
  open: number;
  followUpsDue: number;
  byStatus: Record<InquiryStatus, number>;
}

export type InquirySortBy = 'InquiryDate' | 'Name' | 'NextFollowUp' | 'CreatedAt';

export interface InquiryQuery {
  search?: string | null;
  status?: InquiryStatus | null;
  openOnly?: boolean | null;
  serviceType?: InquiryServiceType | null;
  source?: InquirySource | null;
  followUpDue?: boolean | null;
  fromDate?: string | null;
  toDate?: string | null;
  page: number;
  pageSize: number;
  sortBy: InquirySortBy;
  sortDir: SortDirection;
}
