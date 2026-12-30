import { ServiceType } from './client.models';

/**
 * Manual: sent by hand from a client's page ("Send reminder email").
 * InquirySummary: the weekly inquiry summary to admins.
 * InquiryThankYou: the thank-you letter emailed to the person who made an inquiry.
 * Greeting: a festival or New Year email to a client.
 */
export type NotificationType = 'Reminder' | 'Test' | 'Manual' | 'InquirySummary' | 'InquiryThankYou' | 'Greeting';

export type WeekDay = 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday' | 'Sunday';
export const WEEK_DAYS: readonly WeekDay[] = [
  'Monday',
  'Tuesday',
  'Wednesday',
  'Thursday',
  'Friday',
  'Saturday',
  'Sunday',
];
export type NotificationChannel = 'Push' | 'Email' | 'ClientEmail' | 'ClientPush';
export type DeliveryStatus = 'Pending' | 'Sent' | 'Failed';

export const CHANNELS: readonly { channel: NotificationChannel; label: string; icon: string }[] = [
  { channel: 'Push', label: 'Admin notification', icon: 'notifications_active' },
  { channel: 'Email', label: 'Admin email', icon: 'mail' },
  { channel: 'ClientEmail', label: 'Client email', icon: 'forward_to_inbox' },
  { channel: 'ClientPush', label: 'Client notification', icon: 'phonelink_ring' },
];

export const DELIVERY_STATUSES: readonly { status: DeliveryStatus; label: string }[] = [
  { status: 'Sent', label: 'Sent' },
  { status: 'Failed', label: 'Failed' },
  { status: 'Pending', label: 'Pending' },
];

/** One row of GET /api/notifications/history. Timestamps are ISO UTC. */
export interface NotificationLog {
  id: number;
  notificationType: NotificationType;
  clientId: number | null;
  clientName: string | null;
  clientDeleted: boolean;
  /** Thank-you emails: the inquiry they were sent for. */
  inquiryId: number | null;
  /** Greeting emails: the greeting they were made from. */
  greetingId: number | null;
  serviceType: ServiceType | null;
  expiryDate: string | null;
  /** 30, 15, 7, 3, 1 or 0 days before expiry. */
  reminderDays: number | null;
  notificationChannel: NotificationChannel;
  recipient: string | null;
  title: string;
  message: string;
  deliveryStatus: DeliveryStatus;
  attemptCount: number;
  createdAt: string;
  sentAt: string | null;
  lastAttemptAt: string | null;
  errorMessage: string | null;
  canRetry: boolean;
}

/** Query string of GET /api/notifications/history (dates are India dates, `yyyy-MM-dd`). */
export interface NotificationHistoryQuery {
  fromDate?: string | null;
  toDate?: string | null;
  clientId?: number | null;
  clientName?: string | null;
  serviceType?: ServiceType | null;
  channel?: NotificationChannel | null;
  status?: DeliveryStatus | null;
  type?: NotificationType | null;
  page: number;
  pageSize: number;
}

/** GET/PUT /api/notifications/settings. */
export interface ReminderSettings {
  reminderEnabled: boolean;
  /** "HH:mm", 24-hour, India time. */
  runTime: string;
  intervalDays: number[];
  expiringSoonDays: number;
  maxRetryAttempts: number;
  pushEnabled: boolean;
  emailEnabled: boolean;
  adminEmailRecipients: string[];
  clientEmailEnabled: boolean;
  clientPushEnabled: boolean;
  /** Weekly summary of open inquiries and follow-ups, to admins. */
  inquirySummaryEnabled: boolean;
  /** Goes out on this day at `runTime`. */
  inquirySummaryDay: WeekDay;
  inquiryEmailEnabled: boolean;
  inquiryPushEnabled: boolean;
}

/** POST /api/notifications/inquiry-summary. */
export interface InquirySummaryResult {
  sent: number;
  failed: number;
  nothingToReport: boolean;
  headline: string | null;
  channelsUsed: string[];
  channelsSkipped: string[];
  message: string;
}

/** Result of one reminder pass (POST /api/notifications/run-now). */
export interface ReminderRunResult {
  runDate: string;
  trigger: 'Scheduled' | 'Manual';
  startedAt: string;
  finishedAt: string;
  servicesChecked: number;
  remindersDue: number;
  sent: number;
  failed: number;
  alreadySent: number;
  channelsUsed: string[];
  channelsSkipped: string[];
  error: string | null;
}

/** GET /api/notifications/status. */
export interface ReminderStatus {
  reminderEnabled: boolean;
  runTime: string;
  timeZone: string;
  today: string;
  lastRunDate: string | null;
  /** ISO with the India offset, e.g. 2026-12-12T09:00:00+05:30. */
  nextRunAt: string | null;
  lastRun: ReminderRunResult | null;
  emailConfigured: boolean;
  emailDelivery: string | null;
  /** Development: emails are saved as files on the server, not delivered. */
  emailSavedToFolder: boolean;
  pushConfigured: boolean;
  /** Admin devices. */
  activeDevices: number;
  /** Clients with at least one device turned on through their sign-up link. */
  clientsWithPush: number;
  pendingRetries: number;
  inquirySummaryEnabled: boolean;
  /** ISO with the India offset; null when the weekly summary is off. */
  inquirySummaryNextAt: string | null;
  inquirySummaryLastSentDate: string | null;
}

/** "7 days before expiry" / "1 day before expiry" / "On the expiry date". */
export function describeInterval(days: number | null): string {
  if (days === null) return '—';
  if (days === 0) return 'On the expiry date';
  return days === 1 ? '1 day before expiry' : `${days} days before expiry`;
}

export function channelLabel(channel: NotificationChannel): string {
  return CHANNELS.find((c) => c.channel === channel)?.label ?? channel;
}

export function channelIcon(channel: NotificationChannel): string {
  return CHANNELS.find((c) => c.channel === channel)?.icon ?? 'notifications';
}
