# Phase 2: ASP.NET Core Web API and SQL Server Integration

| Item | Value |
|---|---|
| Phase | 2 of 10 |
| Status | Delivered, awaiting review |
| Runtime | .NET 10 (SDK 10.0.401, pinned in `global.json`) |
| Packages | EF Core SqlServer/Design 10.0.16 · HealthChecks.EntityFrameworkCore 10.0.16 · Serilog.AspNetCore 10.0.0 · Swashbuckle.AspNetCore 10.3.1 |
| Tools | `dotnet-ef` 10.0.16 as a **local** tool (`dotnet-tools.json`) |

---

## 1. What this phase delivers

- Solution `ClientExpiryReminder.slnx` with the `ClientExpiryReminder.API` project.
- EF Core model for all six tables plus the `vw_ClientServices` view. **Its schema matches the Phase 1 design exactly**: columns, types, defaults, 17 check constraints, foreign keys, 22 indexes (including the filtered unique index that prevents duplicate reminders) and the view. This was confirmed by building both on SQL Server and diffing the system catalog.
- `InitialCreate` migration, plus an idempotent SQL script for DBA-run deployments.
- Start-up database initialiser: applies migrations (development), seeds the Admin role and 10 settings, and in development seeds 12 sample clients.
- Infrastructure that every later phase uses:

| Piece | File | Purpose |
|---|---|---|
| `IClock` / `AppClock` | `Helpers/Clock.cs` | "Today" in Asia/Kolkata. Built on `TimeProvider`, so tests can fake time |
| `ISettingsService` | `Services/SettingsService.cs` | Typed, cached access to `ApplicationSettings`, with defaults as fallback |
| `IRepository<T>` | `Repositories/Repository.cs` | Shared persistence operations. Entity-specific repositories extend it from Phase 3 |
| `ApiResponse<T>` / `PagedResult<T>` | `DTOs/ApiResponse.cs` | Standard response envelope |
| `ExceptionHandlingMiddleware` | `Middleware/` | Turns exceptions into the envelope: 400 validation, 404, 409 unique-key violation, 500 with trace id |
| App exceptions | `Helpers/AppExceptions.cs` | `NotFoundException`, `BusinessValidationException`, `ConflictException` |
| Timestamp stamping | `Data/AppDbContext.cs` | `CreatedAt` / `UpdatedAt` set automatically in UTC; `CreatedAt` is immutable |
| Soft-delete filter | `Data/Configurations/ClientConfiguration.cs` | Inactive clients are hidden from every query automatically |
| Serilog | `appsettings.json` | Console + `logs/app-YYYYMMDD.log`, 30-day retention |
| Swagger UI | `/swagger` | XML-commented API documentation |
| Health check | `/health` | Includes a database check, for IIS and uptime monitoring |
| Status endpoint | `GET /api/system/status` | Version, DB connectivity, migrations, time zone, today, counts |

### Change from the Phase 1 design

The **business time zone moved from the `ApplicationSettings` table to `appsettings.json` (`App:TimeZone`)**. It is read once at start-up and validated, so a typo stops the app immediately instead of silently producing wrong dates. It is also what the spec calls the "server's configured timezone". The `Reminder.TimeZone` setting row was removed, and the Phase 1 docs and `03_SeedData.sql` were updated to match.

---

## 2. Project layout

```
ClientExpiryReminder.slnx
global.json                         pins the .NET 10 SDK
dotnet-tools.json                   local dotnet-ef tool
ClientExpiryReminder.API/
├── Controllers/
│   ├── ApiControllerBase.cs        envelope helpers, [ApiController], JSON only
│   └── SystemController.cs         GET /api/system/status
├── Data/
│   ├── AppDbContext.cs             DbSets, UTC conventions, timestamp stamping
│   ├── DbSeeder.cs                 roles, settings, sample clients (idempotent)
│   ├── DatabaseInitializer.cs      migrate (dev) + seed at start-up
│   ├── Configurations/             one IEntityTypeConfiguration per entity + view
│   └── Migrations/                 20261211081620_InitialCreate (+ view SQL)
├── DTOs/                           ApiResponse<T>, PagedResult<T>, SystemStatusDto
├── Helpers/                        AppOptions, Clock, SettingKeys, AppExceptions,
│                                   ServiceCollectionExtensions (all DI wiring)
├── Middleware/                     ExceptionHandlingMiddleware
├── Models/                         Client, NotificationLog, DeviceToken,
│                                   ApplicationSetting, User, Role, ClientServiceView, enums
├── Repositories/                   IRepository<T> / Repository<T>
├── Services/                       SettingsService, SystemStatusService
├── BackgroundJobs/                 (Phase 5)
├── appsettings.json                production defaults, no secrets
├── appsettings.Development.json    LocalDB, auto-migrate, sample data, Swagger on
└── Program.cs
Database/
├── Scripts/                        Phase 1 design scripts (reference)
└── Migrations/
    └── ClientExpiryReminder_Idempotent.sql   generated from EF; safe to re-run
```

---

## 3. Configuration

| Key | Development | Production |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | **.NET User Secrets** (stored outside the project; see below). Currently the shared SQL Express server `192.168.0.160\SQLEXPRESS`, database `ClientExpiryReminder` | **Environment variable** `ConnectionStrings__DefaultConnection` |
| `App:TimeZone` | `Asia/Kolkata` | `Asia/Kolkata` |
| `Database:MigrateOnStartup` | `true` | `false`: run the idempotent script instead |
| `Database:SeedSampleData` | `true` | `false` |
| `Cors:AllowedOrigins` | `http://localhost:4200` | The UI's URL (or empty if served from the same site) |
| `Swagger:Enabled` | `true` | `false` (decided in Phase 10) |

**The connection string never goes in `appsettings*.json`**, because those files are committed. Each developer sets it once in User Secrets (stored under `%APPDATA%\Microsoft\UserSecrets\0da82cac-2d1c-43c4-93ad-61a8620c2199\secrets.json`):

```powershell
cd ClientExpiryReminder.API
```
```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "data source=192.168.0.160\SQLEXPRESS;Initial Catalog=ClientExpiryReminder;User ID=<login>;Password=<password>;Encrypt=True;TrustServerCertificate=True;Connection Timeout=60;"
```

Configuration precedence (last wins): `appsettings.json` → `appsettings.Development.json` → **User Secrets** (Development only) → environment variables. Visual Studio reads User Secrets automatically (right-click the project → *Manage User Secrets*).

To use LocalDB instead, set the secret to `Server=(localdb)\MSSQLLocalDB;Database=ClientExpiryReminder;Trusted_Connection=True;TrustServerCertificate=True`.

If the connection string is missing, the app refuses to start and the message explains how to set it. If the database is unreachable at start-up, it also fails immediately and logs the cause.

---

## 4. How to run

From the solution folder (`D:\Projects\Client Service Expiry Reminder System`):

```powershell
dotnet tool restore
```
```powershell
dotnet run --project ClientExpiryReminder.API --launch-profile http
```

Set the connection string in User Secrets first (section 3). On first start, the API creates the `ClientExpiryReminder` database on the configured server, applies the migration and seeds data. The log shows:

```
Applying 1 migration(s): 20261211081620_InitialCreate
Seeded role Admin
Seeded 10 application setting(s): ...
Seeded 12 sample clients (today = 11-12-2026)
Now listening on: http://localhost:5080
```

Then open:

| URL | Expect |
|---|---|
| http://localhost:5080/swagger | Swagger UI |
| http://localhost:5080/health | `Healthy` |
| http://localhost:5080/api/system/status | `databaseConnected: true`, `timeZone: "Asia/Kolkata"`, `activeClients: 12`, `activeServices: 27`, `settings: 10` |

The `https` profile (`https://localhost:7080`) also works once a dev certificate is trusted (`dotnet dev-certs https --trust`).

### Working with migrations

```powershell
dotnet ef migrations add <Name> --project ClientExpiryReminder.API --output-dir Data/Migrations
```
```powershell
dotnet ef database update --project ClientExpiryReminder.API
```
```powershell
dotnet ef migrations script --idempotent --project ClientExpiryReminder.API --output Database\Migrations\ClientExpiryReminder_Idempotent.sql
```

Regenerate the idempotent script after every new migration.

### Start over with a fresh development database

```powershell
dotnet ef database drop --project ClientExpiryReminder.API --force
```

The next `dotnet run` recreates and reseeds it. The sample expiry dates are relative to the day you seed.

### Production database (no `dotnet ef` on the server)

```powershell
sqlcmd -S <server> -E -I -b -d ClientExpiryReminder -i Database\Migrations\ClientExpiryReminder_Idempotent.sql
```

The script records itself in `__EFMigrationsHistory` and skips anything already applied, so it is safe to run on every deployment. Reference data (role and settings) is seeded by the API on its first start.

---

## 5. Verification performed

| Check | Result |
|---|---|
| `dotnet build` | 0 warnings, 0 errors |
| Idempotent script on an empty database, run twice | Both runs succeeded; second run changed nothing |
| EF schema vs Phase 1 `02_CreateSchema.sql` (catalog diff of columns, defaults, checks, FKs, indexes, view) | Identical apart from how the `bit` default is written (`CONVERT(bit,1)` vs `1`), which means the same thing |
| First start on LocalDB | Migration applied; 1 role, 10 settings, 12 clients seeded |
| `GET /api/system/status` | `activeClients 12`, `activeServices 27` (view mapping works), today `2026-12-11` IST |
| Restart | No duplicate seed data; no warnings |
| `/health`, `/swagger`, `swagger.json` | 200 |
| CORS preflight | Allowed from `http://localhost:4200`, no CORS headers for other origins |
| Stored timestamps | UTC (08:19 UTC = 13:49 IST); log timestamps carry `+05:30` |

**Not yet exercised:** the validation and error envelope responses (400/404/409). No endpoint can raise them yet. The Phase 3 client CRUD endpoints will exercise them.

---

## 6. Next: Phase 3 (client CRUD and validation)

`ClientsController`, `IClientRepository`, `ClientService`, request/response DTOs, Indian-mobile normalisation and validation, the "at least one service date" rule, status calculation, server-side search, filter, sort and paging, and soft delete.
