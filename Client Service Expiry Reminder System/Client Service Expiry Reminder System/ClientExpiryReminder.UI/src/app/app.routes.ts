import { Routes } from '@angular/router';
import { Shell } from './components/shell/shell';
import { authGuard, loginPageGuard, superAdminGuard } from './guards/auth.guard';
import { unsavedChangesGuard } from './guards/unsaved-changes.guard';

/** Pages are lazy-loaded. Everything inside the shell needs a signed-in user. */
export const routes: Routes = [
  {
    // The client's personal sign-up page: public, outside the admin layout.
    path: 'subscribe/:link',
    title: 'Renewal reminders',
    loadComponent: () => import('./pages/subscribe/subscribe').then((m) => m.Subscribe),
  },
  {
    path: 'login',
    title: 'Sign in',
    canActivate: [loginPageGuard],
    loadComponent: () => import('./pages/login/login').then((m) => m.Login),
  },
  {
    path: '',
    component: Shell,
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'inquiries',
        title: 'Inquiries',
        loadComponent: () => import('./pages/inquiries/inquiry-list/inquiry-list').then((m) => m.InquiryList),
      },
      {
        path: 'inquiries/new',
        title: 'New inquiry',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/inquiries/inquiry-form/inquiry-form').then((m) => m.InquiryForm),
      },
      {
        path: 'inquiries/:id',
        title: 'Inquiry details',
        loadComponent: () => import('./pages/inquiries/inquiry-detail/inquiry-detail').then((m) => m.InquiryDetail),
      },
      {
        path: 'inquiries/:id/edit',
        title: 'Edit inquiry',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/inquiries/inquiry-form/inquiry-form').then((m) => m.InquiryForm),
      },
      {
        path: 'clients',
        title: 'Clients',
        loadComponent: () => import('./pages/clients/client-list/client-list').then((m) => m.ClientList),
      },
      {
        path: 'clients/new',
        title: 'Add client',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/clients/client-form/client-form').then((m) => m.ClientForm),
      },
      {
        path: 'clients/:id',
        title: 'Client details',
        loadComponent: () => import('./pages/clients/client-detail/client-detail').then((m) => m.ClientDetail),
      },
      {
        path: 'clients/:id/edit',
        title: 'Edit client',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/clients/client-form/client-form').then((m) => m.ClientForm),
      },
      {
        path: 'greetings',
        title: 'Greetings',
        loadComponent: () => import('./pages/greetings/greeting-list/greeting-list').then((m) => m.GreetingList),
      },
      {
        path: 'greetings/new',
        title: 'New greeting',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/greetings/greeting-editor/greeting-editor').then((m) => m.GreetingEditor),
      },
      {
        path: 'greetings/:id',
        title: 'Greeting',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/greetings/greeting-editor/greeting-editor').then((m) => m.GreetingEditor),
      },
      {
        path: 'dashboard',
        title: 'Dashboard',
        loadComponent: () => import('./pages/dashboard/dashboard').then((m) => m.Dashboard),
      },
      {
        path: 'reports',
        title: 'Expiry reports',
        loadComponent: () => import('./pages/reports/reports').then((m) => m.Reports),
      },
      {
        path: 'notifications',
        title: 'Notification history',
        loadComponent: () =>
          import('./pages/notifications/notification-history').then((m) => m.NotificationHistory),
      },
      {
        path: 'settings',
        title: 'Settings',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/settings/settings').then((m) => m.Settings),
      },
      {
        path: 'users',
        title: 'Users',
        canActivate: [superAdminGuard],
        loadComponent: () => import('./pages/users/users').then((m) => m.Users),
      },
      { path: '**', redirectTo: 'dashboard' },
    ],
  },
];
