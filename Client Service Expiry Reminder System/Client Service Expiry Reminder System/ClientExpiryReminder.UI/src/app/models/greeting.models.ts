import { DeliveryStatus } from './notification.models';

export type GreetingTheme = 'NewYear' | 'Festival' | 'Nature' | 'Simple';

export const GREETING_THEMES: readonly { theme: GreetingTheme; label: string }[] = [
  { theme: 'NewYear', label: 'Midnight blue and gold' },
  { theme: 'Festival', label: 'Maroon and orange' },
  { theme: 'Nature', label: 'Green' },
  { theme: 'Simple', label: 'Plain' },
];

/** POST /api/greetings, PUT /api/greetings/{id}. The text may contain {client} and {year}. */
export interface GreetingSaveRequest {
  /** Only shown in the app, not to clients. */
  name: string;
  subject: string;
  heading: string;
  message: string;
  theme: GreetingTheme;
  greetingDate: string | null;
  /** Fixed dates such as 1 January; off for dates that move, such as Diwali. */
  repeatsYearly: boolean;
  autoSend: boolean;
}

export interface Greeting extends GreetingSaveRequest {
  id: number;
  /** The next day it falls on; null when it has no date or the date has passed. */
  nextDate: string | null;
  /** "HH:mm", India time: when an automatic greeting goes out on its date. */
  runTime: string;
  lastSentAt: string | null;
}

/** An active client or open inquiry (exactly one id is set) with an email address, and what happened to this greeting in the last 60 days. */
export interface GreetingRecipient {
  clientId: number | null;
  inquiryId: number | null;
  name: string;
  area: string;
  emailAddress: string;
  /** For an inquiry: who else has this address. Automatic sending leaves the inquiry out then. */
  sameEmailAs: string | null;
  status: DeliveryStatus | null;
  statusAt: string | null;
  errorMessage: string | null;
}

export interface GreetingPreview {
  subject: string;
  html: string;
}
