# Phase 4: Angular UI (dashboard + client management)

Phase 4 was delivered in two parts, at the user's request:

| Part | Scope | Status |
|---|---|---|
| 4a | Angular app, layout, client list / add / edit / details / delete; dashboard + report **API** endpoints | ✅ Delivered |
| **4b** | Dashboard page (summary cards + expiry overview) and Expiry Reports page | ✅ Delivered, awaiting review |

Login and the auth interceptor come in Phase 8; the PWA service worker comes with push in Phase 6.

---

## 1. How to run

Two terminals, from the repository root.

**API** (uses the connection string from User Secrets; see `03-Phase2-API-Setup.md`):

```powershell
dotnet run --project ClientExpiryReminder.API --launch-profile http
```

**UI** (first time: `npm install` inside `ClientExpiryReminder.UI`):

```powershell
npm --prefix ClientExpiryReminder.UI start
```

Open **http://localhost:4200**. The dev server forwards `/api` to `http://localhost:5080` (`proxy.conf.json`), so no CORS setup is needed in development.

To point the API at LocalDB for a throw-away test run (leaves User Secrets untouched):

```powershell
$env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\MSSQLLocalDB;Database=ClientExpiryReminder;Trusted_Connection=True;TrustServerCertificate=True'; dotnet run --project ClientExpiryReminder.API --launch-profile http
```

The API now logs the server and database it uses at start-up (never the password):
`Database target: 192.168.0.160\SQLEXPRESS / ClientExpiryReminder (MigrateOnStartup=True)`.

### Tests and builds

```powershell
npm --prefix ClientExpiryReminder.UI test -- --watch=false
```
```powershell
npm --prefix ClientExpiryReminder.UI run build
```
```powershell
dotnet test ClientExpiryReminder.slnx
```

---

## 2. Screens

| Route | Screen | What it does |
|---|---|---|
| `/dashboard` (home) | Dashboard | Six cards: total clients; CTE, CCA and CGWA service counts; expiring soon (within 30 days); expired. Each card opens the matching list (clients, or Expiry Reports filtered by service or status). Below: the expiry overview, one row per client service, opening on **Expiring Soon**, soonest first, with a status toggle (All / Expiring Soon / Expired / Active), filters (client name, area, phone, service, expiry date range), sorting and paging. *Refresh* reloads cards and table. |
| `/reports` | Expiry Reports | The same overview, opening on **All**, with every filter, the sort and the page kept in the URL (e.g. `/reports?serviceType=CCA&status=ExpiringSoon`), so views can be bookmarked or shared and Back restores them. Excel export is added here in Phase 7. |
| `/clients` | Client Management | Search (name, area, email, phone), filters (area, service, status, expiry date range), sorting on name / area / each service date / next expiry, paging 10–100. Filters, sort and page are kept in the URL, so a filtered view can be bookmarked and Back restores it. Click a row for details; edit and delete buttons per row. |
| `/clients/new` | Add client | Reactive form; see validation below. Saves, shows a toast, opens the new client. |
| `/clients/:id` | Client details | Contact details, overall status, and each service with its date, days remaining and status. Edit and Delete. |
| `/clients/:id/edit` | Edit client | Same form, pre-filled. |
| `/notifications`, `/settings` | Placeholders | Phases 5 and 6. |

**Layout:** a fixed sidebar on screens 960 px and wider; below that, a hamburger menu. Below 600 px the client table shows only client, next expiry and actions, and the filters fold behind a *Filters* button.

**Feedback:** a progress bar under the toolbar during every API call; green toasts for success, red toasts with the API's message for errors (including "Cannot reach the server" when the API is down); a confirmation dialog before delete; a "Discard changes?" prompt when leaving a form with unsaved edits (also on browser close/refresh).

### Form validation (mirrors the API)

| Field | Rule |
|---|---|
| Client name | Required, 2–200 characters |
| Area | Required, up to 100 characters; suggestions from existing areas |
| Phone | Required Indian mobile: `9876543210`, `98765 43210`, `+91 98765 43210`, `09876543210` and similar. The hint shows how it will be saved (`Saved as +91 98765 43210`). |
| Email | Required, same pattern as the API, up to 256 characters |
| CTE / CCA / CGWA valid upto | Optional each, **at least one required**; typed as DD-MM-YYYY (also `5-3-2027`, `05/03/2027`) or picked from a calendar; 01-01-2000 to 31-12-2099. A live hint shows "In 20 days" / "Expired yesterday" in the status colour. |

If the API still rejects a value, its field errors are shown under the matching inputs.

---

## 3. Code layout (`ClientExpiryReminder.UI/src/app`)

```
core/        http/ (interceptors: loading bar, error toasts; context tokens)
             services/ (LoadingService, ToastService, ViewportService)
             utils/ (dates, phone, status, API helpers, URL state)  app-title.strategy.ts
models/      API DTOs as TypeScript interfaces
services/    ClientApiService, DashboardApiService, ReportApiService
shared/      components/ (StatusBadge, ExpiryCell, PageHeader, ConfirmDialog)
             pipes/ (dmyDate, timestamp, indianPhone, daysLeft)  validators/  date-formats.ts
guards/      unsavedChangesGuard
components/  Shell (layout), SummaryCard, ExpiryTable (shared by Dashboard and Expiry Reports)
pages/       clients/ (client-list, client-form, client-detail), dashboard, reports, coming-soon
environments/ environment.ts (production), environment.development.ts
```

Angular 22 conventions: standalone components, signals, zoneless change detection, OnPush, lazy-loaded routes, built-in control flow (`@if`, `@for`). Dates use `@angular/material-date-fns-adapter` with the `en-IN` locale.

---

## 4. New API endpoints

| Method | Route | Returns |
|---|---|---|
| GET | `/api/dashboard/summary` | Total clients; CTE / CCA / CGWA service counts; expiring soon, expired and active service counts; the threshold (30); today's date (India time) |
| GET | `/api/dashboard/expiring-services?days=N` | Services expiring from today to N days ahead (default 30), soonest first |
| GET | `/api/dashboard/expired-services` | Expired services, oldest first |
| GET | `/api/reports/expiry` | One row per client service, with `clientName`, `area`, `phone`, `serviceType`, `status`, `fromDate`, `toDate`, `page`, `pageSize`, `sortBy` (`ExpiryDate` \| `ClientName` \| `Area` \| `ServiceType`), `sortDir` |

All count active (not deleted) clients only. Code: `Controllers/DashboardController.cs`, `Controllers/ReportsController.cs`, `Services/DashboardService.cs`, `Repositories/ClientServiceRepository.cs` (reads the `vw_ClientServices` view).

---

## 5. Verification (11-12-2026)

| Check | Result |
|---|---|
| `dotnet test` | 89 passed (9 new dashboard/report tests) |
| UI unit tests (Vitest) | 42 passed: phone rules (same cases as the API), dates, status rule, validators, API error handling, URL state |
| Browser test, dashboard (4b) | Cards show 12 / 9 / 10 / 8 / 12 / 5, matching `/api/dashboard/summary`; table opens on Expiring Soon with "Expires today" first; Expired toggle → the 5 expired services, oldest first; + client name "krishna" → its 2 services, filter count shows 1; CTE card → Expiry Reports with the 9 CTE services |
| Browser test, Expiry Reports (4b) | `?status=ExpiringSoon&serviceType=CCA` restores both filters and returns 4 rows (incl. "In 30 days", the inclusive boundary); sort by client updates the URL; the menu link resets to all 27 services; Back restores the filtered, sorted view |
| Production build | OK; initial bundle 843 kB raw / 178 kB compressed |
| Browser test against the API (LocalDB) | List loads 12 clients; phone search; sort by CTE both ways (clients without CTE last); paging; URL keeps filters; empty-form validation; invalid phone / email / impossible date messages; `5-3-2027` accepted; create → details page + toast; edit + unsaved-changes prompt; delete with confirmation → back to list; unknown client id → "Client not found"; phone layout (375 px) |

Test data created during the browser test was removed afterwards.

### Known points

- The first save after the API starts takes about 2 seconds (EF Core warm-up); later saves are fast.
- The date hint in the form ("In 20 days") uses the browser's date; the saved status uses India time on the server. They differ only around midnight for users outside India.
- Fonts and icons load from Google Fonts. Offline use is handled with the PWA in Phase 6.
- The dashboard was not separately checked at phone width (the client screens were); its cards and table use the same responsive rules.
- **Development machine performance (11-12-2026):** the disk was saturated ("% Disk Time" ≈ 4,400%) while transferring under 3 MB/s, with Windows Defender (`MsMpEng`), Defender for Endpoint (`MsSense`) and `WerFault` busy. A one-row SQL query took 49 s and API calls 8 s; `npm install` took over 10 minutes. This is the machine, not the app (the same calls took under 100 ms earlier). If IT allows, a Defender exclusion for the project's `node_modules` and `.angular` folders usually fixes it.
- If a page stays blank after adding a new Material module during `ng serve`, the dev server is re-bundling dependencies; wait, or restart `ng serve`.
