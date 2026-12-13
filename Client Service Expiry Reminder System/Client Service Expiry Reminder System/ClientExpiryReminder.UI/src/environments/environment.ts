/**
 * Production settings (used by `ng build`).
 * apiBaseUrl is relative: the SPA is expected to be served from the same origin as the API, or
 * behind a reverse proxy that forwards /api. Hosting is finalised in Phase 10.
 * No secrets belong here: everything in this file is shipped to the browser.
 */
export const environment = {
  production: true,
  appName: 'Client Expiry Reminder',
  apiBaseUrl: '/api',
};
