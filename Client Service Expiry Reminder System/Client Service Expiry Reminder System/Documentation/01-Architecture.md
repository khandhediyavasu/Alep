# Client Service Expiry Reminder System — Architecture (Phase 1)

| Item | Value |
|---|---|
| Document | Architecture & technical design |
| Phase | 1 of 10 |
| Status | Draft for review |
| Last updated | 11-12-2026 |

---

## 1. Purpose

A small, single-tenant admin web application that:

1. Stores client records with up to three regulatory services (**CTE**, **CCA**, **CGWA**) and their expiry ("valid upto") dates.
2. Shows a dashboard of what is active, expiring soon, and expired.
3. Runs a **server-side** daily job (09:00 Asia/Kolkata) that sends reminders 30 / 15 / 7 / 3 / 1 / 0 days before each expiry, through push (FCM) and optionally email, **without ever sending the same reminder twice**.
4. Exports formatted Excel reports.

Design priorities, in order: **correctness of reminders → simplicity → maintainability → features**.

---

## 2. Technology decisions

| Concern | Choice | Why |
|---|---|---|
| Backend | ASP.NET Core Web API, **.NET 10 (LTS)** — SDK 10.0.401 is installed on this machine | LTS, first-class IIS hosting |
| ORM | **EF Core 10** + SQL Server provider, code-first **migrations** | Migrations are the source of truth for schema from Phase 2 onwards |
| Database | **Microsoft SQL Server** 2019+ (LocalDB for development, Express/Standard in production) | `date`, filtered unique indexes, `AT TIME ZONE` |
| Frontend | **Angular 22** (current stable: 22.3.3), standalone components, signals, lazy-loaded routes | Latest stable at time of writing |
| UI kit | **Angular Material** (not Bootstrap) | Ships data table + sort + paginator, dialogs, snackbars (toasts), datepicker and progress indicators: everything the spec asks for in one library |
| Date handling (UI) | `@angular/material-date-fns-adapter` + `date-fns` | Reliable **DD-MM-YYYY** parsing and display; the native adapter cannot parse DD-MM-YYYY |
| PWA | `@angular/pwa` (Angular service worker) + Web App Manifest | Required for iOS home-screen web push |
| Scheduler | **`BackgroundService`** (built-in hosted service), **not Hangfire** | One daily job plus a retry sweep does not justify Hangfire's extra tables and dashboard. Idempotency is enforced by the database, so the scheduler can stay simple (see §6) |
| Push | **Firebase Admin SDK for .NET** (`FirebaseAdmin`) server-side; Firebase JS SDK (`firebase/messaging`) client-side | Official SDKs |
| Email | **MailKit** (SMTP) | Microsoft recommends MailKit over `System.Net.Mail.SmtpClient` |
| Excel | **ClosedXML** | MIT licence, simple API for formatting, freeze panes and column widths |
| Validation | DataAnnotations + `IValidatableObject` + custom `[IndianMobile]` attribute | No extra dependency; covers the "at least one service date" rule |
| Password hashing | ASP.NET Core Identity `PasswordHasher<User>` (PBKDF2-HMAC-SHA512, 100,000 iterations, salted) | Proven, no extra dependency, no full Identity schema |
| Auth | JWT bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`), role claims | Stateless, works for the Angular SPA |
| Logging | **Serilog** → console + rolling daily files | IIS-friendly file logs; structured |
| API docs | **Swashbuckle.AspNetCore** (Swagger UI with JWT "Authorize" button) | Spec requires Swagger |

---

## 3. System context

```mermaid
flowchart LR
    subgraph Browser["Admin devices (desktop, Android, iOS home-screen PWA)"]
        UI["Angular 22 SPA + PWA<br/>Angular Material"]
        SW["Service workers<br/>(ngsw + firebase-messaging-sw)"]
    end

    subgraph Server["Windows Server / IIS"]
        API["ASP.NET Core Web API (.NET 10)<br/>Controllers → Services → Repositories"]
        JOB["ReminderBackgroundService<br/>(hosted in the same process)"]
    end

    DB[("SQL Server<br/>ClientExpiryReminder")]
    FCM["Firebase Cloud Messaging"]
    SMTP["SMTP server"]

    UI -- "HTTPS + JWT (REST/JSON)" --> API
    API -- "EF Core" --> DB
    JOB -- "EF Core" --> DB
    JOB -- "FirebaseAdmin SDK" --> FCM
    JOB -- "MailKit" --> SMTP
    FCM -- "Web push" --> SW
    UI -- "Get FCM token" --> FCM
```

**Key point:** the reminder job lives in the API process on the server. It does **not** depend on the Angular app being open. The SPA is only a management UI and an optional push subscriber.

### Deployment topology (production)

| Component | Hosted as |
|---|---|
| API + background job | IIS site, ASP.NET Core Module **in-process**, app pool set to `AlwaysRunning`, idle time-out `0`, site `preloadEnabled=true`, IIS *Application Initialization* feature installed, so the job keeps running with no traffic |
| Angular SPA | Static files, either a separate IIS site or served from the API's `wwwroot` (decided in Phase 10; same-origin hosting avoids CORS) |
| SQL Server | Same server or a dedicated DB server |

> Alternative if IIS app-pool recycling is a concern: run the API as a **Windows Service** (`UseWindowsService()`), with IIS as a reverse proxy. Phase 10 documents both.

---

## 4. Backend architecture

### 4.1 Layers

```
HTTP request
   │
   ▼
Middleware (exception handling → logging → auth → rate limiting on /auth/login)
   │
   ▼
Controllers          thin: model binding, [Authorize], map result → ApiResponse<T>
   │
   ▼
Services             business rules: status calculation, reminder logic, export, auth
   │
   ▼
Repositories         EF Core queries; no business rules
   │
   ▼
AppDbContext ──► SQL Server
```

- Every DB and I/O call is `async`.
- Services depend on interfaces (`IClientService`, `IClientRepository`, `INotificationSender`, `IClock`, …) registered in DI.
- **`IClock`** gives "today in Asia/Kolkata", so status and reminder logic can be unit-tested with a fixed date.
- **`INotificationSender`** is implemented by `FcmNotificationSender` and `EmailNotificationSender`. A new channel (SMS, WhatsApp) is a new class, not a change to the reminder engine (Open/Closed).

### 4.2 Project layout (`ClientExpiryReminder.API`)

```
ClientExpiryReminder.API/
├── Controllers/        AuthController, ClientsController, DashboardController,
│                       ReportsController, NotificationsController, DevicesController
├── Models/             Entities: Client, NotificationLog, DeviceToken, ApplicationSetting, User, Role
│                       + enums: ServiceType, ServiceStatus, NotificationChannel, DeliveryStatus
├── DTOs/               Request/response contracts (ClientCreateDto, ClientDto, ServiceExpiryDto,
│                       DashboardSummaryDto, PagedResult<T>, ApiResponse<T>, …)
├── Data/               AppDbContext, entity configurations (IEntityTypeConfiguration<T>), DbSeeder
├── Repositories/       Interfaces + EF implementations
├── Services/           ClientService, DashboardService, ReportService (ClosedXML), AuthService,
│                       TokenService, SettingsService, ReminderService, Notification senders
├── BackgroundJobs/     ReminderBackgroundService
├── Middleware/         ExceptionHandlingMiddleware
├── Helpers/            IClock/IstClock, PhoneNumberHelper, ServiceStatusCalculator, validation attributes
├── appsettings.json    Non-secret config only
└── Program.cs
```

### 4.3 Configuration and secrets

| Setting | Location | Example key |
|---|---|---|
| SQL connection string | `appsettings.{Env}.json` (dev) / environment variable (prod) | `ConnectionStrings__DefaultConnection` |
| JWT signing key (64 random bytes) | `AppSecrets` **table**, created by the API at first start; never returned by the API | `Jwt.SigningKey` |
| JWT issuer, audience, lifetime | `appsettings.json` | `Jwt:Issuer`, `Jwt:ExpiryMinutes` (default 480) |
| Firebase service-account JSON | File **outside** web root; path in environment variable (or the JSON in User Secrets) | `Firebase__CredentialsPath` / `Firebase:CredentialsJson` |
| Firebase web config (public) | API configuration, served to the browser by `GET /api/devices/push-config` (Phase 6: no UI rebuild per environment) | `Firebase:Web:ApiKey`, `ProjectId`, `MessagingSenderId`, `AppId`, `VapidKey` |
| SMTP host/port/user | `appsettings.json` | `Smtp:Host` |
| SMTP password | User Secrets / environment variable | `Smtp__Password` |
| Super admin | `Users` **table**, set with a command on the server | `dotnet ClientExpiryReminder.API.dll super-admin` |
| Business time zone (defines "today") | `appsettings.json` | `App:TimeZone` = `Asia/Kolkata` |
| Business settings (intervals, run time, recipients) | `ApplicationSettings` **table**, editable from the Settings page | `Reminder.IntervalDays` |

Nothing secret is committed. `appsettings.json` carries placeholders only.

---

## 5. Domain rules

### 5.1 Services

| Code | Meaning | Column |
|---|---|---|
| CTE | Consent to Establish | `CTEExpiryDate` |
| CCA | Consolidated Consent & Authorisation | `CCAExpiryDate` |
| CGWA | Central Ground Water Authority NOC | `CGWAExpiryDate` |

Each date is nullable and independent. **At least one must be present** (enforced in the API and by a DB `CHECK` constraint).

> The spec names the first column `CTExpiryDate`. It is spelled **`CTEExpiryDate`** here so all three columns follow the same `<Service>ExpiryDate` pattern.

### 5.2 Status calculation

`Today` is the current date in **Asia/Kolkata**. The date is never taken from the server clock's local zone or from UTC.

```
DaysRemaining = ExpiryDate − Today            (whole days)

DaysRemaining < 0                         → Expired        (red)
0 ≤ DaysRemaining ≤ ExpiringSoonDays (30) → Expiring Soon  (amber)
DaysRemaining > ExpiringSoonDays          → Active         (green)
```

"Valid upto 31-12-2026" means the service is **still valid on 31-12-2026** (shown as *Expiring Soon, expires today*) and **Expired from 01-01-2027**.

Status is **computed at query time and never stored**, because it changes every day without any data changing. `ExpiringSoonDays` comes from `ApplicationSettings` (default 30).

### 5.3 Phone numbers

- Input accepted: `9876543210`, `+91 98765 43210`, `+91-9876543210`, `09876543210`.
- Normalised and **stored as exactly 10 digits** starting with 6–9 (`varchar(10)`).
- Validation regex after normalisation: `^[6-9]\d{9}$`. The same rule is enforced in Angular, in the API, and by a DB `CHECK`.

### 5.4 Deletion

`DELETE /api/clients/{id}` is a **soft delete** (`IsActive = 0`). This keeps notification history intact (`NotificationLogs` has an FK to `Clients`), and inactive clients are excluded from the dashboard, reports and reminders.

---

## 6. Automated reminder engine (most important feature)

### 6.1 Scheduling

`ReminderBackgroundService` starts with the application and ticks **every 60 seconds** (`PeriodicTimer`). On each tick:

1. Read settings (`Reminder.Enabled`, `Reminder.RunTime` = `09:00`, `Reminder.LastRunDate`). The time zone comes from `App:TimeZone` in `appsettings.json` (default `Asia/Kolkata`).
2. `nowLocal = UtcNow` converted to Asia/Kolkata.
3. **Daily run:** if `nowLocal.TimeOfDay ≥ RunTime` **and** `LastRunDate ≠ nowLocal.Date`, run the daily reminder pass, then set `LastRunDate = today`.
4. **Retry sweep:** every 30 minutes, retry `Failed` notifications (see §6.5).

Why a tick instead of "sleep until 09:00":

- **Catch-up after downtime:** if the server was down at 09:00 and comes back at 11:40, the next tick sees today's run hasn't happened and runs it immediately.
- **Settings changes apply without restart:** a new run time from the Settings page is picked up on the next tick.
- **Restart-safe:** `LastRunDate` is stored in the database, not in memory.

Each pass runs in its own DI scope (`IServiceScopeFactory`) with its own `DbContext`, and **catches and logs every exception**, so one bad record or a failed SMTP call never stops the service.

Time zone resolution uses `TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")`, which works on Windows in .NET 6+ through ICU IANA ↔ Windows mapping, with a fallback to `"India Standard Time"`.

### 6.2 Which reminder is due? (handles missed days)

Configured intervals: `I = {30, 15, 7, 3, 1, 0}` (setting `Reminder.IntervalDays`).

For every active client × every non-null service date:

```
d = ExpiryDate − Today
if d < 0 or d > max(I):  nothing to do
dueInterval = min { i ∈ I | i ≥ d }      ← the closest interval at or above today
for each enabled channel:
    if no NotificationLog exists for (ClientId, ServiceType, ExpiryDate, dueInterval, Channel):
        send reminder (stamped with dueInterval; message uses the actual d)
```

| Days remaining (d) | Due interval | Comment |
|---|---|---|
| 30 | 30 | Normal |
| 29 … 16 | 30 | Already sent at 30 → **no duplicate**. If the client was *added* with 20 days left, the 30-day reminder goes out once, saying "expires in 20 days" |
| 15 | 15 | Normal |
| 6 | 7 | If the job missed day 7 (server down), the 7-day reminder goes out on day 6 instead of being lost |
| 0 | 0 | "expires today" |
| −1 | — | Expired; no further reminders (the dashboard shows it red) |

**Renewals:** `ExpiryDate` is part of the uniqueness key. When an admin renews CTE from 31-12-2026 to 31-12-2031, the reminder cycle starts fresh for the new date, and the old log rows remain as history.

### 6.3 Duplicate prevention: two layers

1. **Application check:** before sending, look for an existing log row with the same key.
2. **Database guarantee:** a **filtered unique index** on `NotificationLogs (ClientId, ServiceType, ExpiryDate, ReminderDays, NotificationChannel) WHERE NotificationType = 'Reminder'`.

The engine **inserts the log row first with `DeliveryStatus = 'Pending'`** (a claim), then sends, then updates the row to `Sent` or `Failed`. If two processes race, for example during an IIS overlapping recycle, the second insert hits the unique index and that process skips the reminder. **A reminder can never be sent twice, even under concurrency.**

### 6.4 Channels and recipients

| Channel (`NotificationChannel`) | Recipients | Enabled by setting |
|---|---|---|
| `Push` | All **active** `DeviceTokens` of admin users (multicast) | `Notification.PushEnabled` |
| `Email` | Admin addresses in `Notification.AdminEmailRecipients` (comma-separated) | `Notification.EmailEnabled` |
| `ClientEmail` | The client's own `EmailAddress` (optional; off by default) | `Notification.ClientEmailEnabled` |

- If a channel is disabled or has **no recipients** (for example no devices registered yet), **no log row is written**. The reminder then goes out on a later run, once the channel is usable and the interval is still due.
- Push to several devices counts as `Sent` if **at least one** device accepted it. Per-device failures go into `ErrorMessage`. Tokens that FCM reports as `Unregistered` or invalid are set to `IsActive = 0`.

Message templates:

| d | Title | Body |
|---|---|---|
| > 1 | Expiry Reminder | `ABC Industries – CTE service expires in 7 days (31-12-2026).` |
| 1 | Expiry Reminder | `ABC Industries – CTE service expires tomorrow (31-12-2026).` |
| 0 | Expiry Reminder | `ABC Industries – CTE service expires today (31-12-2026).` |

### 6.5 Failures and retries

- Every send is wrapped in `try/catch`. On failure: `DeliveryStatus = 'Failed'`, `ErrorMessage` set, `AttemptCount++`, `LastAttemptAt` set, and the error is logged by Serilog.
- **Automatic retry:** every 30 minutes, rows with `Failed` and `AttemptCount < Reminder.MaxRetryAttempts` (default 3) are resent.
- **Stale claims:** `Pending` rows older than 15 minutes (the process crashed mid-send) are treated as `Failed` and picked up by the retry sweep.
- **Manual retry:** a *Retry* button on the Notification History page calls `POST /api/notifications/{id}/retry`, which works regardless of attempt count.
- Retries **update the same row**; they never insert a new one, so history stays one row per reminder per channel.

### 6.6 Sequence

```mermaid
sequenceDiagram
    autonumber
    participant T as ReminderBackgroundService (tick 60s)
    participant R as ReminderService
    participant DB as SQL Server
    participant S as INotificationSender (Push / Email)

    T->>R: RunDailyAsync(today IST)
    R->>DB: SELECT active client services with 0 ≤ d ≤ 30 (vw_ClientServices)
    loop each service × enabled channel with a due interval
        R->>DB: INSERT NotificationLog (Pending)
        alt unique index violation
            DB-->>R: duplicate → skip
        else inserted
            R->>S: SendAsync(message, recipients)
            alt success
                R->>DB: UPDATE → Sent, SentAt
            else exception
                R->>DB: UPDATE → Failed, ErrorMessage, AttemptCount+1
            end
        end
    end
    R->>DB: UPDATE ApplicationSettings Reminder.LastRunDate = today
```

---

## 7. Push notifications (FCM)

- Push is **optional and admin-only**: admins opt in on *Settings → Push notifications on your devices → Turn on for this device*. Clients are **not** expected to install anything.
- **Devices are addressed by their Firebase Installation ID (FID).** (Updated in Phase 6: the current Firebase SDKs deprecate registration tokens, `getToken()` and `MulticastMessage.Tokens`.) Flow: the user clicks **Turn on** → the browser permission prompt appears (on iOS it must come from a user tap inside the **installed** home-screen PWA, iOS 16.4+) → `register(messaging, { vapidKey, serviceWorkerRegistration })` → the FID arrives in `onRegistered()` → `POST /api/devices/register { token: fid, platform, deviceName }`. The server sends with `MulticastMessage.Fids`.
- One admin can register many devices. The token column is **unique**: if the same FID is registered again it is updated, not duplicated. The app re-registers on every start; Firebase refreshes the FCM side weekly and reports a rotated FID through `onRegistered()`.
- **No owner until sign-in (Phase 6 decision):** `DeviceTokens.UserId` is nullable. Since Phase 8 a device belongs to the signed-in user who turned it on; every active device still gets every reminder, until its user is turned off.
- The Angular service worker (`ngsw-worker.js`, offline caching, scope `/`) and the push worker (`firebase-messaging-sw.js`, scope `/firebase-cloud-messaging-push-scope`) are registered **under separate scopes**, so they don't conflict. The push worker is plain JavaScript (no Firebase code needed to display a Web Push message).
- **Test notification:** `POST /api/notifications/test` sends to every active device (or one) and logs a row with `NotificationType = 'Test'`.

---

## 8. Authentication and authorisation

- `POST /api/auth/login` (email + password) → verifies with `PasswordHasher<User>` → returns a JWT (HMAC-SHA256) containing `sub`, `name`, `role`, a fingerprint of the password hash (`pwd`), and an 8-hour expiry. After 5 wrong passwords an email address waits up to 5 minutes.
- Every endpoint requires a signed-in user by default (fallback policy), except `/api/auth/login`, `/api/subscribe/*` (clients' personal links) and `/health`. `/api/users/*` and `/api/system/status` use the policy `SuperAdminOnly`.
- **Roles:** `SuperAdmin` manages users and can do everything else; `User` can use the whole app but not manage users. Super admins add users, change their role, turn sign-in off and reset passwords on the **Users** page. They can't turn off or demote themselves, so there is always one left. An `Admin` role seeded by earlier versions is unused.
- **Checked on every request:** the API reloads the user, so turning a user off, changing their role or changing their password takes effect at once, even for tokens that have not expired.
- **Future roles:** the `Roles` table plus role claims plus named policies (`CanManageClients`, `CanManageSettings`, …). Adding another role means inserting a row and mapping it to policies, with no schema change.
- **Logout:** the Angular app discards the token and redirects to `/login`. A copied token stays usable until it expires (8 hours) or the user's password changes; there is no server-side revocation list.
- Login is **rate-limited** (5 attempts/minute per IP) with the built-in ASP.NET Core rate limiter.
- The first super admin is created with the `super-admin` command, which asks for an email address and password on the server, so no password is ever hardcoded or kept in a file. For an existing address it sets the password, the role and turns sign-in on.

---

## 9. API design

### 9.1 Conventions

- Base path `/api`, JSON camelCase, dates as ISO `yyyy-MM-dd` (`DateOnly`), timestamps as ISO-8601 UTC (`2026-12-11T03:30:00Z`).
- All responses use one envelope:

```json
{
  "success": true,
  "message": "Client created successfully.",
  "data": { },
  "errors": null,
  "traceId": "00-4bf92f…"
}
```

- Validation failure → `400` with `errors: { "phoneNumber": ["Enter a valid 10-digit Indian mobile number."] }`.
- `401` unauthenticated, `403` forbidden, `404` not found, `409` conflict, `500` unexpected (generic message; the details go to the log only, keyed by `traceId`).
- Paged lists return `data: { items: [...], page, pageSize, totalCount, totalPages }`.

### 9.2 Endpoints

Endpoints marked ➕ are **additions** to the spec, needed by the UI it describes.

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/auth/login` ➕ | Log in, returns JWT |
| GET | `/api/auth/me` ➕ | Current user profile |
| POST | `/api/auth/change-password` ➕ | Change your own password; returns a new JWT |
| GET, POST | `/api/users` ➕ | List / add users (super admin) |
| GET, PUT | `/api/users/{id}` ➕ | Read / change name, email, role, sign-in on or off (super admin) |
| POST | `/api/users/{id}/reset-password` ➕ | Set someone else's password (super admin) |
| GET | `/api/clients` | Paged list. Query: `search`, `area`, `phone`, `serviceType`, `status`, `expiryFrom`, `expiryTo`, `page`, `pageSize`, `sortBy` (`Name` \| `Area` \| `Expiry` \| `CteExpiry` \| `CcaExpiry` \| `CgwaExpiry` \| `CreatedAt`), `sortDir` (`Asc` \| `Desc`) |
| GET | `/api/clients/areas` ➕ | Distinct areas, for the area filter drop-down |
| GET | `/api/clients/{id}` | Client details with the computed status of each service |
| POST | `/api/clients` | Create |
| PUT | `/api/clients/{id}` | Update |
| DELETE | `/api/clients/{id}` | Soft delete |
| GET | `/api/dashboard/summary` | Card counts |
| GET | `/api/dashboard/expiring-services` | Services with 0 ≤ d ≤ 30 |
| GET | `/api/dashboard/expired-services` | Services with d < 0 |
| GET | `/api/reports/expiry` | **Service-level** overview (one row per client × service) with all filters: name, area, phone, serviceType, status, `fromDate`/`toDate`, paging, sorting. Used by the dashboard table and the Expiry Reports page |
| GET | `/api/reports/export` | `.xlsx` download. Query: `scope` = `all` \| `filtered` \| `expired` \| `expiring` + the same filters |
| GET | `/api/notifications/history` | Paged log. Filters: date range, client, service, channel, status |
| POST | `/api/notifications/test` | Send a test push to the caller's devices (Phase 6) |
| POST | `/api/notifications/test-email` ➕ | Send a test email to the admin recipients (Phase 5) |
| GET | `/api/notifications/status` ➕ | Scheduler state and email/push readiness, for the Settings page (Phase 5) |
| POST | `/api/notifications/{id}/retry` ➕ | Manually retry a failed notification |
| POST | `/api/notifications/run-now` ➕ | Run the reminder pass immediately (admin; still idempotent) |
| GET | `/api/notifications/settings` | Reminder and notification settings |
| PUT | `/api/notifications/settings` ➕ | Update settings from the Settings page |
| GET | `/api/devices` ➕ | Registered devices |
| POST | `/api/devices/register` | Register or refresh a device's FCM installation ID (FID) |
| DELETE | `/api/devices/{id}` | Unregister a device |
| GET | `/api/devices/push-config` ➕ | Public Firebase web config, and whether push works on the server (Phase 6) |

---

## 10. Excel export

- Generated with ClosedXML in memory and streamed as `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`.
- **One row per client**, with columns *Client Name, Area, Phone Number, Email Address, CTE Expiry Date, CTE Status, CCA Expiry Date, CCA Status, CGWA Expiry Date, CGWA Status*.
- Scopes: `all`; `filtered` (the current UI filters); `expired` (clients with at least one expired service); `expiring` (at least one service with 0 ≤ d ≤ 30).
- Formatting: bold header with blue fill and white text, **frozen header row**, auto-filter, dates as `dd-mm-yyyy`, status cells coloured like the UI, column widths sized to content (with minimum and maximum widths), and a title or metadata line in the sheet properties.
- Filename: `Client_Expiry_Report_YYYYMMDD.xlsx` (IST date), for example `Client_Expiry_Report_20261211.xlsx`.

---

## 11. Frontend architecture (`ClientExpiryReminder.UI`)

```
src/app/
├── core/            auth.interceptor (attaches JWT, handles 401), error.interceptor (toasts),
│                    loading.interceptor, AuthService, ToastService, LoadingService, app config
├── guards/          authGuard (functional), guestGuard (for /login)
├── shared/          ConfirmDialogComponent, StatusBadgeComponent, PageHeaderComponent,
│                    pipes: dmyDate, indianPhone; DD-MM-YYYY Material date formats
├── components/      Layout: ShellComponent (sidenav + toolbar), SummaryCardComponent
├── pages/           login, dashboard, clients (list / form / detail), reports,
│                    notification-history, settings
├── services/        ClientApiService, DashboardApiService, ReportApiService,
│                    NotificationApiService, DeviceApiService, PushService (FCM)
└── models/          TypeScript interfaces mirroring the API DTOs
```

- **Navigation:** a sidebar on desktop that collapses to a hamburger menu on mobile, with *Dashboard · Client Management · Expiry Reports · Notification History · Settings*.
- **Theme:** white background, blue primary (Material M3 azure/blue palette), status colours green, amber and red.
- **Forms:** Reactive Forms, with validators that mirror the server rules (required fields, Indian mobile, email, valid dates, at least one service date as a form-group validator).
- **UX:** MatSnackBar toasts for success and error, MatDialog confirmation before delete, a global progress bar during HTTP calls, skeleton/spinner while tables load.
- **Tables:** on mobile, wide tables scroll horizontally and less important columns are hidden.

---

## 12. Non-functional

| Area | Approach |
|---|---|
| Logging | Serilog: request logs, job start/end with counts, every send failure with clientId, service and channel. Files at `logs/app-YYYYMMDD.log`, 30-day retention |
| Errors | Global exception middleware returns the envelope with `traceId` and never leaks stack traces in production |
| Security | HTTPS only, HSTS, CORS restricted to the UI origin, JWT validation (issuer, audience, lifetime, key), login rate limit, parameterised queries via EF, soft delete, no secrets in source |
| Performance | Expected volume is a few thousand clients. Filtered indexes on expiry dates; `AsNoTracking` for reads; server-side paging |
| Testability | `IClock`, `INotificationSender` and repositories are behind interfaces; unit tests for the status calculator and the due-interval logic in Phase 9 |

---

## 13. Assumptions and open questions

Please confirm or correct these before Phase 2:

1. **Single organisation, admin users only.** Clients do not log in.
2. **Client email reminders are OFF by default** (`Notification.ClientEmailEnabled = false`); admins receive reminders by push and/or email. Should clients receive reminder emails directly?
3. **No reminders after expiry.** The spec stops at "on the expiry date". Expired services stay red on the dashboard. A weekly "still expired" digest can be added if wanted.
4. **Soft delete** for clients, not a hard delete.
5. **Duplicate clients are allowed** (no unique constraint on name or phone), since two units of the same company can share a phone number. A warning can be added in the UI if needed.
6. **Angular Material** is chosen over Bootstrap 5.
7. **`BackgroundService`** is chosen over Hangfire.
