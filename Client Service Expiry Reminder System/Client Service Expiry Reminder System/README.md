# Client Service Expiry Reminder System

Admin web application for tracking clients' **CTE / CCA / CGWA** service expiry dates, with automated daily reminders (FCM push + optional email), a dashboard, and Excel reports.

| Layer | Technology |
|---|---|
| Frontend | Angular 22 + Angular Material, PWA |
| Backend | ASP.NET Core Web API (.NET 10 LTS), EF Core 10 |
| Database | Microsoft SQL Server |
| Notifications | Firebase Cloud Messaging, SMTP (MailKit), `BackgroundService` scheduler (09:00 Asia/Kolkata) |
| Excel | ClosedXML |

## Repository layout

```
ClientExpiryReminder.API/     ASP.NET Core Web API             (Phase 2+)
ClientExpiryReminder.Tests/   xUnit tests (dotnet test)        (Phase 3+)
ClientExpiryReminder.UI/      Angular SPA                      (Phase 4+)
Database/
  Scripts/                    Hand-written setup scripts       (Phase 1)
  Migrations/                 EF-generated idempotent scripts  (Phase 2+)
Documentation/
  01-Architecture.md          Architecture, reminder engine, API design
  02-Database-Design.md       Tables, constraints, indexes, ERD
  03-Phase2-API-Setup.md      API project, configuration, migrations, how to run
  04-Phase3-Client-API.md     Client endpoints, filters, validation rules, tests
  05-Phase4-Angular-UI.md     Angular app, client screens, dashboard/report API
  06-Phase5-Reminders.md      Daily reminder engine, email (SMTP), history and settings screens
  07-Phase6-Push-Notifications.md  Firebase Cloud Messaging setup, devices, installable app (PWA)
```

## Development phases

| # | Phase | Status |
|---|---|---|
| 1 | Architecture & database design | ✅ Delivered |
| 2 | ASP.NET Core Web API + SQL Server integration | ✅ Delivered |
| 3 | Client CRUD + validation | ✅ Delivered |
| 4 | Angular dashboard + client management | ✅ Delivered |
| 5 | Automated expiry checking + reminder scheduling | ✅ Delivered |
| 6 | Firebase Cloud Messaging | ✅ Delivered, awaiting review |
| 7 | Excel export | ⏳ |
| 8 | Authentication & security | ✅ Super admin, users and sign-in |
| 9 | End-to-end testing & bug fixes | ⏳ |
| 10 | Deployment (IIS / Windows Server) | ⏳ |

## Prerequisites (verified on the development machine)

- .NET SDK 10.0.x
- Node.js 24.x / npm 11.x
- SQL Server 2019+ or LocalDB (`(localdb)\MSSQLLocalDB`)
- `sqlcmd`

## Run the API (Phase 2)

```powershell
dotnet tool restore
```
```powershell
dotnet run --project ClientExpiryReminder.API --launch-profile http
```

Set the connection string once with `dotnet user-secrets`. The first run creates and seeds the `ClientExpiryReminder` database on that server. Open http://localhost:5080/swagger. Details are in [Documentation/03-Phase2-API-Setup.md](Documentation/03-Phase2-API-Setup.md).

## Sign-in and users (Phase 8)

Everyone signs in. Create the first **super admin** with this command, which asks for an email address and password:

```powershell
dotnet run --project ClientExpiryReminder.API --launch-profile http -- super-admin
```

On the server:

```bash
docker compose exec api dotnet ClientExpiryReminder.API.dll super-admin
```

Run it again with the same email address to set a forgotten password. The super admin adds everyone else on the **Users** page. Users and the key that signs sign-ins are in the database, so `.env` needs no sign-in settings.

## Run the UI (Phase 4)

With the API running, in a second terminal (first time: `npm install` in `ClientExpiryReminder.UI`):

```powershell
npm --prefix ClientExpiryReminder.UI start
```

Open http://localhost:4200. Details are in [Documentation/05-Phase4-Angular-UI.md](Documentation/05-Phase4-Angular-UI.md).

## Importing clients from Excel

**Clients → Import** reads an `.xlsx` file, shows what will happen to each row, and adds the new clients once you confirm. It needs the columns name, area, mobile, email and at least one of CTE / CCA / CGWA; GPCB ID is optional. A row is skipped as a duplicate when a client in the system (or an earlier row) has the same GPCB ID, the same email address, or the same name and area (unless both have different GPCB IDs). Existing clients are never changed.

## Reminders and email (Phase 5)

The API sends reminders by itself every day at 09:00 India time (catching up if it was off), and failed ones are retried every 30 minutes. Recipients and timing are set on the **Settings** page; every notification is listed on **Notification History**.

In development, emails are **saved as `.eml` files** in `ClientExpiryReminder.API\mail-pickup\`, not delivered. To send real emails, set the `Smtp` values (password via `dotnet user-secrets set "Smtp:Password" "..."`). Details are in [Documentation/06-Phase5-Reminders.md](Documentation/06-Phase5-Reminders.md).

## Greetings (New Year and festivals)

The **Greetings** page holds festival emails for active clients and open inquiries (not Lost or Converted): write the text (`{client}` and `{year}` are filled in), format it with the buttons above the message (bold, italic, underline, strikethrough, lists), pick a design, check the preview, then send it by hand or turn on **Send automatically on this date**. Automatic greetings go out at the daily reminder time, skip anyone who got the same greeting in the last 60 days, and are never sent late. They do not depend on the reminder email switches in Settings. A New Year greeting is created on first start, with automatic sending off. Every email is listed on **Notification History**.

## Push notifications (Phase 6)

Reminders also arrive as push notifications through **Firebase Cloud Messaging**, on every computer or phone turned on in **Settings → Push notifications on your devices**. The app can be installed (PWA); iPhones need it on the Home Screen for notifications.

Push needs your Firebase project: a service-account key (secret: `dotnet user-secrets set "Firebase:CredentialsPath" "C:\Secrets\...json"`) and the web app's public values (`Firebase:Web:*`). Step-by-step setup is in [Documentation/07-Phase6-Push-Notifications.md](Documentation/07-Phase6-Push-Notifications.md).

## Phase 1: try the database design (reference only)

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -i Database\Scripts\01_CreateDatabase.sql
```
```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -d ClientExpiryReminder -i Database\Scripts\02_CreateSchema.sql
```
```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -d ClientExpiryReminder -W -i Database\Scripts\03_SeedData.sql
```

The last script prints a service-level overview (days remaining and status), just as the dashboard will show it.

> From Phase 2, EF Core migrations create the schema. Use these scripts only on a separate scratch database, not on the one the API manages.
