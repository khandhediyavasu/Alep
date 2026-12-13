import { ServiceStatus } from '../../models/client.models';

/** Same rule as the API: d < 0 → Expired; 0 ≤ d ≤ threshold → Expiring Soon; otherwise Active. */
export function statusForDays(days: number, expiringSoonDays = 30): ServiceStatus {
  if (days < 0) return 'Expired';
  if (days <= expiringSoonDays) return 'ExpiringSoon';
  return 'Active';
}

export function statusLabel(status: ServiceStatus): string {
  return status === 'ExpiringSoon' ? 'Expiring Soon' : status;
}
