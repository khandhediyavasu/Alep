# Phase 5: Automated expiry checking and reminder scheduling

Status: ✅ Delivered, awaiting review.

The API now checks every client service once a day and sends reminders **30, 15, 7, 3 and 1 days before expiry and on the expiry date**. Every notification is logged, failures are retried automatically, and no reminder is ever sent twice. Two new screens, **Notification History** and **Settings**, replace the Phase 4 placeholders.

Push notifications (Firebase) arrive in Phase 6. Until then the Push channel is skipped (see §3).

---

## 1. How it works

| Step | What happens |
|---|---|
| Every 60 s | `ReminderBackgroundService` wakes up and reads the settings (enabled, run time, last run date). |
| Daily at the run time (default **09:00 IST**) | If today's pass hasn't run yet, it runs now. It then stores `Reminder.LastRunDate = today` in the database. |
| Server was down at 09:00 | The first check after start-up sees today's pass is missing and runs it straight away (catch-up). |
| Restart after today's pass | Nothing is resent: the last run date is in the database, not in memory. |
| Every 30 min | Failed notifications with attempts left are resent on the **same log row**. A row stuck in *Pending* for 15 minutes (process stopped mid-send) is also resent. |
| Settings changed | Picked up on the next check, within a minute. No restart. |

**Which reminder is due.** For each service with *d* days left, the due interval is the closest configured interval at or above *d*:

| Days left | Reminder | Why |
|---|---|---|
| 30 | 30-day | normal |
| 29 (client added late) | 30-day, once, text says "expires in 29 days" | not lost |
| 6 (server was down on day 7) | 7-day, a day late | not lost |
| 0 | "expires today" | |
| −1 | none | expired: shown red on the dashboard |

**Never twice.** The engine writes the log row first (*Pending*), then sends, then marks it *Sent* or *Failed*. A unique index on (client, service, expiry date, interval, channel) makes a second copy impossible, even if two servers run at once. Renewing a service (new expiry date) starts a fresh cycle.

**Retries skip stale reminders.** A failed reminder is not resent if the client was deleted, the service was renewed, or it has already expired. A manual *Retry* says why.

---

## 2. Channels

| Channel | Goes to | Turned on in | Requires |
|---|---|---|---|
| Admin email | Every address in *Settings → Admin email addresses* | Settings | SMTP configured on the server |
| Client email | The client's own email address, with client-friendly wording | Settings (off by default) | SMTP configured on the server |
| Push | All registered admin devices | Settings | **Phase 6** (Firebase) |

A channel that is off, not configured, or has no recipients writes **no** log row. Its reminders go out on a later day once it is usable, as long as the interval is still due.

Message examples:

- Admin: `ABC Industries – CTE service expires in 7 days (18-12-2026).` The email also lists area, phone and email.
- Client: subject `Reminder: your CTE expires in 7 days (18-12-2026)`, starting "Dear ABC Industries, … Please start the renewal process in time."

---

## 3. Email configuration (SMTP)

Non-secret values go in `appsettings.json` (or environment variables). The **password is a secret**: User Secrets in development, an environment variable on the server.

```json
"Smtp": {
  "Host": "smtp.office365.com",
  "Port": 587,
  "Security": "StartTls",
  "UserName": "reminders@yourcompany.com",
  "FromAddress": "reminders@yourcompany.com",
  "FromName": "Client Expiry Reminder"
}
```

```powershell
cd ClientExpiryReminder.API
dotnet user-secrets set "Smtp:Password" "<app password>"
```

On the server: environment variable `Smtp__Password` (and `Smtp__Host` etc. if preferred).

`Security`: `Auto` (default), `StartTls` (port 587), `SslOnConnect` (port 465), or `None` for an internal relay. Gmail and Microsoft 365 need an **app password**, not the normal account password.

`CheckCertificateRevocation` (default `true`): if sending fails with *"The revocation function was unable to check revocation because the revocation server was offline"*, the network cannot reach the certificate authority's revocation servers. Set it to `false` on that machine only, e.g. `dotnet user-secrets set "Smtp:CheckCertificateRevocation" "false"` (environment variable `Smtp__CheckCertificateRevocation` on a server). The connection is still encrypted and the certificate still validated; only the revocation lookup is skipped.

### Development: pickup folder (nothing is sent)

`appsettings.Development.json` sets `"Smtp": { "PickupDirectory": "mail-pickup" }`. In development, every email is **saved as a `.eml` file** in `ClientExpiryReminder.API\mail-pickup\` instead of being delivered. Double-click a file to open it in Outlook or any mail app. The Settings page shows *"Not delivered (development)"* in this mode, and *Send test email* says so too.

To deliver real emails while developing, set the SMTP values above with User Secrets and remove (or blank) `PickupDirectory`:

```powershell
dotnet user-secrets set "Smtp:Host" "smtp.gmail.com"
dotnet user-secrets set "Smtp:FromAddress" "you@gmail.com"
dotnet user-secrets set "Smtp:UserName" "you@gmail.com"
dotnet user-secrets set "Smtp:Password" "<app password>"
dotnet user-secrets set "Smtp:PickupDirectory" " "
```

(A single space switches the pickup folder off. An empty value doesn't work with PowerShell.)

---

## 4. Screens

| Route | Screen | What it does |
|---|---|---|
| `/notifications` | Notification History | Every reminder and test email, newest first: date, client (link; "(deleted)" for removed clients), service, interval ("7 days before expiry"), status, channel and recipients, attempts and the error. Filters: status (All / Sent / Failed / Pending), client name, service, channel, date range; kept in the URL. **Retry** on failed rows. **Send due reminders now** runs today's pass (safe to repeat). |
| `/notifications?clientId=…` | One client's reminders | Opened by the new **Reminders sent** button on a client's details page. |
| `/settings` | Settings | Turn automatic reminders on or off; daily run time (IST); reminder days as chips (type a number, Enter; reset to the default list); "Expiring soon" days; automatic retry count; admin email on/off and addresses; client email on/off; push on/off. A **Status** panel shows next run, last daily run, whether email and push are ready, failures waiting to retry, and the last run's result, with *Send due reminders now*, *Send test email* and a link to the history. Leaving with unsaved changes asks first. |

---

## 5. API

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/notifications/history` | Paged log, newest first. Query: `fromDate`, `toDate` (India dates), `clientId`, `clientName`, `serviceType`, `channel`, `status`, `type`, `page`, `pageSize` (≤ 100, default 25) |
| POST | `/api/notifications/{id}/retry` | Resend a failed reminder now (any attempt count). 409 if already sent; 400 with the reason if the client was deleted, the service renewed or expired, or the channel isn't usable |
| POST | `/api/notifications/run-now` | Run today's pass now. Returns counts: due, sent, failed, already sent, channels used and skipped (with reason). 409 if a pass is already running |
| POST | `/api/notifications/test-email` ➕ | Test email to the admin recipients; logged as type *Test* |
| GET | `/api/notifications/settings` | Reminder and channel settings |
| PUT | `/api/notifications/settings` | Save all settings; every validation problem is returned at once (camelCase keys) |
| GET | `/api/notifications/status` ➕ | Next/last run, last result, email/push readiness, active devices, failures waiting to retry |

`POST /api/notifications/test` (test **push**) comes with Firebase in Phase 6.

---

## 6. Code added

```
ClientExpiryReminder.API/
  BackgroundJobs/ReminderBackgroundService.cs   60-second scheduler: daily pass, catch-up, 30-minute retry sweep
  BackgroundJobs/ReminderRunCoordinator.cs      one pass at a time (scheduler + Run now); remembers the last result
  Services/ReminderService.cs                   the engine: due interval, claim → send → Sent/Failed, retries
  Services/NotificationService.cs               history, manual retry, test email
  Services/ReminderSettingsService.cs           settings read/validate/save, status
  Services/Notifications/EmailSender.cs         MailKit SMTP sender + development pickup folder
  Services/Notifications/PushSender.cs          push interface; "not configured" until Phase 6
  Repositories/NotificationLogRepository.cs     history search, duplicate keys, claim insert, retry candidates
  Helpers/ReminderSchedule.cs                   pure rules: due interval, is the daily run due, next run
  Helpers/NotificationTemplates.cs              admin / client / test wording
  Helpers/SmtpOptions.cs                        Smtp configuration section
  DTOs/NotificationDtos.cs, Controllers/NotificationsController.cs
ClientExpiryReminder.UI/src/app/
  pages/notifications/notification-history.*    Notification History
  pages/settings/settings.*                     Settings
  services/notification-api.service.ts, models/notification.models.ts
```

New package: **MailKit 5.1.0** (Microsoft's recommended replacement for `System.Net.Mail.SmtpClient`). No database migration was needed: `NotificationLogs` and its indexes were created in Phase 2.

---

## 7. Verification

| Check | Result |
|---|---|
| API unit tests | **130 passed** (89 earlier + 41 new): due-interval rules, daily-run timing, wording; engine: first run, same-day rerun sends nothing, next day only new intervals, missed-day catch-up, disabled channels write no rows, failure → retry on the same row, retry limit vs manual retry, renewal starts a new cycle, deleted clients skipped, client email wording, push with an invalid token deactivated, history filters, settings validation |
| UI unit tests | 42 passed |
| Builds | API: 0 warnings. UI production build: OK (initial 848 kB / 178 kB compressed) |
| Scheduler catch-up (LocalDB, 16:41 IST) | Started after 09:00 with no run today → ran within 10 s; email off → 0 sent, no rows; last run date stored. Restart → did **not** run again |
| Run now, email on | 24 sent (12 admin + 12 client emails) as `.eml` files; push skipped "not configured". Run again → 0 sent, 24 already sent |
| Failure and retry | SMTP pointed at a closed port → new client with 5 days left → 2 failed (7-day interval) with "connection refused"; **Retry** in the UI → still failed, 2 attempts on the same row; restart with working email → the 30-minute sweep's first run resent both → Sent |
| Settings page | Retries 13 → "Enter a number from 0 to 10"; saved 3 → toast, Save disabled again; leaving with changes → "Discard changes?"; reminder day 400 rejected, 60 added in order; Discard restored; test email failure and development-mode messages shown |
| Layout | History and Settings checked at 1024 px and phone width (375 px): no page-level sideways scroll; the history table scrolls inside its panel on narrow screens, like the other tables |

---

## 8. Known points

- **Emails in development are files, not real emails.** See §3 to deliver real ones.
- One email per reminder: a busy day can mean several emails. A single daily digest email can be added if preferred.
- No reminders after expiry (as agreed in Phase 1). Expired services stay red on the dashboard.
- The endpoints are still open; login and roles come in Phase 8.
- Push device registration and the test push arrive in Phase 6.
