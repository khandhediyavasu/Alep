import { MatDateFormats } from '@angular/material/core';

/**
 * Material datepicker formats for date-fns: dates are typed and shown as DD-MM-YYYY.
 * Typing also accepts DD/MM/YYYY and single-digit day/month (5-3-2027).
 */
export const DMY_DATE_FORMATS: MatDateFormats = {
  parse: {
    dateInput: ['dd-MM-yyyy', 'd-M-yyyy', 'dd/MM/yyyy', 'd/M/yyyy', 'dd.MM.yyyy'],
  },
  display: {
    dateInput: 'dd-MM-yyyy',
    monthYearLabel: 'MMM yyyy',
    dateA11yLabel: 'd MMMM yyyy',
    monthYearA11yLabel: 'MMMM yyyy',
  },
};
