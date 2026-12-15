import { Pipe, PipeTransform } from '@angular/core';
import { describeDays, formatApiDate, formatTimestamp } from '../../core/utils/date-utils';
import { formatIndianMobile } from '../../core/utils/phone-utils';

/** `yyyy-MM-dd` → `dd-MM-yyyy`. */
@Pipe({ name: 'dmyDate' })
export class DmyDatePipe implements PipeTransform {
  transform(value: string | null | undefined, fallback = '—'): string {
    return formatApiDate(value, fallback);
  }
}

/** ISO UTC timestamp → local `dd-MM-yyyy hh:mm a`. */
@Pipe({ name: 'timestamp' })
export class TimestampPipe implements PipeTransform {
  transform(value: string | null | undefined, fallback = '—'): string {
    return formatTimestamp(value, fallback);
  }
}

/** `9876543210` → `+91 98765 43210`. */
@Pipe({ name: 'indianPhone' })
export class IndianPhonePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatIndianMobile(value);
  }
}

/** Days remaining → "In 15 days" / "Expires today" / "Expired 3 days ago". */
@Pipe({ name: 'daysLeft' })
export class DaysLeftPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return value === null || value === undefined ? '' : describeDays(value);
  }
}

const INR = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 2, minimumFractionDigits: 0 });

/** 150000 → "₹1,50,000". */
@Pipe({ name: 'inr' })
export class InrPipe implements PipeTransform {
  transform(value: number | null | undefined, fallback = '—'): string {
    return value === null || value === undefined ? fallback : INR.format(value);
  }
}
