import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  isDevMode,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { MAT_DATE_LOCALE } from '@angular/material/core';
import { MAT_FORM_FIELD_DEFAULT_OPTIONS } from '@angular/material/form-field';
import { MatIconRegistry } from '@angular/material/icon';
import { MatPaginatorIntl } from '@angular/material/paginator';
import { provideDateFnsAdapter } from '@angular/material-date-fns-adapter';
import { provideRouter, TitleStrategy, withComponentInputBinding, withInMemoryScrolling } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { enIN } from 'date-fns/locale';
import { routes } from './app.routes';
import { AppTitleStrategy } from './core/app-title.strategy';
import { authInterceptor, errorInterceptor, loadingInterceptor } from './core/http/interceptors';
import { provideInstallPrompt } from './core/services/install.service';
import { DMY_DATE_FORMATS } from './shared/date-formats';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withInMemoryScrolling({ scrollPositionRestoration: 'top' }),
    ),
    provideHttpClient(withFetch(), withInterceptors([loadingInterceptor, errorInterceptor, authInterceptor])),
    { provide: TitleStrategy, useClass: AppTitleStrategy },

    // Dates: DD-MM-YYYY everywhere, Indian locale (week starts Sunday, English month names).
    provideDateFnsAdapter(DMY_DATE_FORMATS),
    { provide: MAT_DATE_LOCALE, useValue: enIN },

    { provide: MAT_FORM_FIELD_DEFAULT_OPTIONS, useValue: { appearance: 'outline', subscriptSizing: 'dynamic' } },
    { provide: MatPaginatorIntl, useFactory: paginatorIntl },

    // Installable app (PWA): caches the app shell for fast, offline start. Production builds only.
    // Push notifications use their own worker (public/firebase-messaging-sw.js), see PushService.
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
    provideInstallPrompt(),

    // Material Symbols (loaded in index.html) instead of the legacy Material Icons font.
    provideAppInitializer(() => {
      inject(MatIconRegistry).setDefaultFontSetClass('material-symbols-outlined');
    }),
  ],
};

function paginatorIntl(): MatPaginatorIntl {
  const intl = new MatPaginatorIntl();
  intl.itemsPerPageLabel = 'Rows per page';
  intl.getRangeLabel = (page, pageSize, length) => {
    if (length === 0) return '0 of 0';
    const start = page * pageSize + 1;
    const end = Math.min(start + pageSize - 1, length);
    return `${start}–${end} of ${length}`;
  };
  return intl;
}
