# Client Service Expiry Reminder System — Database Design (Phase 1)

| Item | Value |
|---|---|
| DBMS | Microsoft SQL Server 2019+ (LocalDB / Express / Standard) |
| Database name | `ClientExpiryReminder` |
| Collation | Server default (`SQL_Latin1_General_CP1_CI_AS` is fine: case-insensitive search) |
| Schema source of truth | Phase 1: `Database/Scripts/*.sql` (design baseline). From Phase 2: **EF Core migrations**, which produce the same schema |

---

## 1. Entity-relationship diagram

```mermaid
erDiagram
    Roles ||--o{ Users : "has"
    Users ||--o{ DeviceTokens : "registers"
    Clients ||--o{ NotificationLogs : "receives"

    Roles {
        int Id PK
        nvarchar50 Name UK
        nvarchar200 Description
        datetime2 CreatedAt
    }
    Users {
        int Id PK
        nvarchar150 FullName
        nvarchar256 Email UK
        nvarchar500 PasswordHash
        int RoleId FK
        bit IsActive
        datetime2 LastLoginAt
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    Clients {
        int Id PK
        nvarchar200 ClientName
        nvarchar100 Area
        varchar10 PhoneNumber
        nvarchar256 EmailAddress
        date CTEExpiryDate "nullable"
        date CCAExpiryDate "nullable"
        date CGWAExpiryDate "nullable"
        datetime2 CreatedAt
        datetime2 UpdatedAt
        bit IsActive
    }
    NotificationLogs {
        bigint Id PK
        varchar20 NotificationType
        int ClientId FK "nullable (Test)"
        varchar10 ServiceType
        date ExpiryDate
        smallint ReminderDays
        varchar20 NotificationChannel
        nvarchar500 Recipient
        nvarchar200 Title
        nvarchar1000 Message
        varchar20 DeliveryStatus
        int AttemptCount
        datetime2 CreatedAt
        datetime2 SentAt
        datetime2 LastAttemptAt
        nvarchar2000 ErrorMessage
    }
    DeviceTokens {
        int Id PK
        int UserId FK
        nvarchar512 DeviceToken UK
        varchar20 Platform
        nvarchar200 DeviceName
        datetime2 CreatedAt
        datetime2 LastSeenAt
        bit IsActive
    }
    ApplicationSettings {
        int Id PK
        varchar100 SettingName UK
        nvarchar1000 SettingValue
        nvarchar300 Description
        datetime2 UpdatedAt
    }
```

`Roles` and `Users` are **additions** to the four tables in the spec. `DeviceTokens.UserId` needs a users table to reference, and the login and future staff roles need somewhere to live.

---

## 2. Conventions

| Rule | Detail |
|---|---|
| Keys | `int IDENTITY` surrogate PKs (`bigint` for `NotificationLogs`, which grows daily) |
| Business dates | `date`: expiry dates have no time component |
| Timestamps | `datetime2(0)` in **UTC** (`SYSUTCDATETIME()` default); shown in IST by the UI |
| Codes / enums | `varchar` + `CHECK` constraint (readable in SQL, cheap to index), mapped to C# enums with EF value converters |
| Free text | `nvarchar` (client names may contain non-ASCII characters) |
| Booleans | `bit NOT NULL` with a default |
| Naming | `PK_Table`, `FK_Child_Parent`, `UX_` unique index, `IX_` index, `CK_` check, `DF_` default |

---

## 3. Tables

### 3.1 `Clients`

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| Id | int IDENTITY | No | | PK |
| ClientName | nvarchar(200) | No | | `CHECK (LEN(TRIM(ClientName)) > 0)` |
| Area | nvarchar(100) | No | | `CHECK (LEN(TRIM(Area)) > 0)` |
| PhoneNumber | varchar(10) | No | | Normalised Indian mobile, `CHECK` pattern `[6-9]` + 9 digits |
| EmailAddress | nvarchar(256) | No | | `CHECK (EmailAddress LIKE '%_@_%._%')` (a basic sanity check; full validation is done in the API) |
| CTEExpiryDate | date | **Yes** | | CTE valid upto |
| CCAExpiryDate | date | **Yes** | | CCA valid upto |
| CGWAExpiryDate | date | **Yes** | | CGWA valid upto |
| CreatedAt | datetime2(0) | No | `SYSUTCDATETIME()` | |
| UpdatedAt | datetime2(0) | No | `SYSUTCDATETIME()` | Set by the API on every update |
| IsActive | bit | No | `1` | Soft delete flag |

Constraints:

- `CK_Clients_AtLeastOneService`: `CTEExpiryDate IS NOT NULL OR CCAExpiryDate IS NOT NULL OR CGWAExpiryDate IS NOT NULL`
- `CK_Clients_CTEExpiryDate_Range` (and the same for CCA and CGWA): date between `2000-01-01` and `2099-12-31`. This rejects typos such as year `0226` or `20026`; `date` itself already rejects impossible dates like 31-02.

Indexes:

| Name | Columns | Purpose |
|---|---|---|
| `IX_Clients_ClientName` | (ClientName) INCLUDE (Area, PhoneNumber, IsActive) | Search and sort by name |
| `IX_Clients_Area` | (Area) | Area filter |
| `IX_Clients_PhoneNumber` | (PhoneNumber) | Phone search |
| `IX_Clients_CTEExpiryDate` | (CTEExpiryDate) WHERE IsActive = 1 AND CTEExpiryDate IS NOT NULL | Dashboard and reminder scans |
| `IX_Clients_CCAExpiryDate` | same pattern | |
| `IX_Clients_CGWAExpiryDate` | same pattern | |

> **Why three columns and not a child `ClientServices` table?** The spec fixes exactly three services per client, and three nullable columns keep CRUD, the edit form and the Excel export (one row per client) trivial. For the dashboard, reports and reminder engine, which need **one row per service**, the view `vw_ClientServices` (below) unpivots the columns. If a fourth service is ever added, the migration is: add a column, add one line to the view, and add one enum value.

### 3.2 `NotificationLogs`

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| Id | bigint IDENTITY | No | | PK |
| NotificationType | varchar(20) | No | `'Reminder'` | `Reminder` \| `Test` |
| ClientId | int | Yes* | | FK → Clients.Id (`NO ACTION`; clients are soft-deleted) |
| ServiceType | varchar(10) | Yes* | | `CTE` \| `CCA` \| `CGWA` |
| ExpiryDate | date | Yes* | | The expiry date the reminder was about (renewals start a new cycle) |
| ReminderDays | smallint | Yes* | | Interval: 30, 15, 7, 3, 1, 0 |
| NotificationChannel | varchar(20) | No | | `Push` \| `Email` \| `ClientEmail` |
| Recipient | nvarchar(500) | Yes | | e.g. `admin@x.com` or `3 device(s)` |
| Title | nvarchar(200) | No | | |
| Message | nvarchar(1000) | No | | Exact text sent |
| DeliveryStatus | varchar(20) | No | `'Pending'` | `Pending` \| `Sent` \| `Failed` |
| AttemptCount | int | No | `0` | Incremented on every send attempt |
| CreatedAt | datetime2(0) | No | `SYSUTCDATETIME()` | **Notification date** (when the reminder was generated) |
| SentAt | datetime2(0) | Yes | | When delivery succeeded |
| LastAttemptAt | datetime2(0) | Yes | | |
| ErrorMessage | nvarchar(2000) | Yes | | Last error, truncated |

\* Required when `NotificationType = 'Reminder'`. This is enforced by `CK_NotificationLogs_ReminderFields`. Test notifications have no client or service.

Constraints and indexes:

| Name | Definition | Purpose |
|---|---|---|
| **`UX_NotificationLogs_Reminder`** | UNIQUE (ClientId, ServiceType, ExpiryDate, ReminderDays, NotificationChannel) **WHERE NotificationType = 'Reminder'** | **Database-level guarantee against duplicate reminders** |
| `IX_NotificationLogs_CreatedAt` | (CreatedAt DESC) | Notification history page (newest first) |
| `IX_NotificationLogs_Retry` | (DeliveryStatus, AttemptCount) INCLUDE (LastAttemptAt) WHERE DeliveryStatus IN ('Failed','Pending') | Retry sweep |
| `IX_NotificationLogs_ClientId` | (ClientId) | FK lookups, client detail history |
| `CK_NotificationLogs_*` | CHECKs on every code column; `ReminderDays BETWEEN 0 AND 365`; `AttemptCount >= 0` | Data integrity |

### 3.3 `DeviceTokens`

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| Id | int IDENTITY | No | | PK |
| UserId | int | **Yes** (Phase 6) | | FK → Users.Id, `ON DELETE CASCADE`. The user who turned the device on (Phase 8); NULL for clients' devices; migration `MakeDeviceOwnerOptional` |
| DeviceToken | nvarchar(512) | No | | The device's FCM address: its **Firebase Installation ID (FID)** (registration tokens are deprecated). **Unique** (`UX_DeviceTokens_DeviceToken`) |
| Platform | varchar(20) | No | | `Android` \| `iOS` \| `Desktop` \| `Unknown` |
| DeviceName | nvarchar(200) | Yes | | e.g. "Chrome on Windows" |
| CreatedAt | datetime2(0) | No | `SYSUTCDATETIME()` | |
| LastSeenAt | datetime2(0) | Yes | | Updated on every re-registration (tokens are refreshed by the app) |
| IsActive | bit | No | `1` | Set to 0 when FCM reports the token invalid or unregistered, or the user removes the device |

Index `IX_DeviceTokens_UserId_IsActive (UserId, IsActive)`. Several rows per user are allowed (multiple devices).

### 3.4 `ApplicationSettings`

| Column | Type | Null | Notes |
|---|---|---|---|
| Id | int IDENTITY | No | PK |
| SettingName | varchar(100) | No | **Unique** (`UX_ApplicationSettings_SettingName`) |
| SettingValue | nvarchar(1000) | No | Stored as text; parsed by `SettingsService` |
| Description | nvarchar(300) | Yes | Shown as help text in the Settings page |
| UpdatedAt | datetime2(0) | No | |

Seeded settings (**no secrets are ever stored here**):

| SettingName | Default | Meaning |
|---|---|---|
| `Reminder.Enabled` | `true` | Master switch for the daily job |
| `Reminder.RunTime` | `09:00` | Daily run time (24h, in the server's configured time zone, `App:TimeZone` in `appsettings.json`) |
| `Reminder.IntervalDays` | `30,15,7,3,1,0` | Reminder intervals (days before expiry) |
| `Reminder.ExpiringSoonDays` | `30` | Threshold for the *Expiring Soon* status |
| `Reminder.MaxRetryAttempts` | `3` | Automatic retry limit for failed sends |
| `Reminder.LastRunDate` | *(empty)* | **System-managed**: last date the daily pass completed |
| `Notification.PushEnabled` | `true` | Send push via FCM |
| `Notification.EmailEnabled` | `false` | Send email to admins (enable after SMTP is configured) |
| `Notification.AdminEmailRecipients` | *(empty)* | Comma-separated admin emails |
| `Notification.ClientEmailEnabled` | `false` | Also email the client directly |

### 3.5 `Roles`

| Column | Type | Null | Notes |
|---|---|---|---|
| Id | int IDENTITY | No | PK |
| Name | nvarchar(50) | No | **Unique**. Seeded: `SuperAdmin`, `User` |
| Description | nvarchar(200) | Yes | |
| CreatedAt | datetime2(0) | No | |

### 3.6 `Users`

| Column | Type | Null | Notes |
|---|---|---|---|
| Id | int IDENTITY | No | PK |
| FullName | nvarchar(150) | No | |
| Email | nvarchar(256) | No | **Unique**; used as the login name |
| PasswordHash | nvarchar(500) | No | ASP.NET Core Identity `PasswordHasher` v3 format (PBKDF2, salted). Never plain text |
| RoleId | int | No | FK → Roles.Id |
| IsActive | bit | No | Disabled users cannot log in |
| LastLoginAt | datetime2(0) | Yes | |
| CreatedAt / UpdatedAt | datetime2(0) | No | |

The first super admin is created with the API's `super-admin` command, not by SQL, so no password hash is ever committed.

### 3.7 `AppSecrets`

Secrets the API creates for itself (migration `AddAppSecrets`). Never returned by the API.

| Column | Type | Null | Notes |
|---|---|---|---|
| Name | varchar(100) | No | PK. `Jwt.SigningKey` signs the sign-in tokens |
| Value | varchar(500) | No | Base64. Deleting the row and restarting signs everyone out |
| CreatedAt | datetime2(0) | No | |

---

## 4. View: `vw_ClientServices`

Unpivots the three service columns into **one row per active client service**. It is used by the dashboard, the expiry report and the reminder engine (mapped in EF Core as a keyless entity).

```sql
SELECT c.Id AS ClientId, c.ClientName, c.Area, c.PhoneNumber, c.EmailAddress,
       s.ServiceType, s.ExpiryDate
FROM dbo.Clients c
CROSS APPLY (VALUES ('CTE',  c.CTEExpiryDate),
                    ('CCA',  c.CCAExpiryDate),
                    ('CGWA', c.CGWAExpiryDate)) s(ServiceType, ExpiryDate)
WHERE c.IsActive = 1 AND s.ExpiryDate IS NOT NULL;
```

Status and days remaining are **not** computed in the view, because they depend on "today in Asia/Kolkata", which the API supplies as a query parameter (`IClock`). This keeps the logic in one testable place. For ad-hoc SQL checks, see the sample query in `03_SeedData.sql`.

---

## 5. Example: how duplicate prevention plays out

Client 1, ABC Industries, CTE expires **31-12-2026**; channels Push + Email.

| Run date | d | Due interval | Rows inserted |
|---|---|---|---|
| 01-12-2026 | 30 | 30 | (1, CTE, 2026-12-31, 30, Push), (1, CTE, 2026-12-31, 30, Email) |
| 02-12-2026 | 29 | 30 | none (the unique key already exists) |
| 16-12-2026 | 15 | 15 | 2 rows for interval 15 |
| 24-12-2026 | 7 | 7 | 2 rows for interval 7 |
| 28-12-2026 | 3 | 3 | … |
| 30-12-2026 | 1 | 1 | … |
| 31-12-2026 | 0 | 0 | … |
| 01-01-2027 | −1 | — | none (expired) |
| Renewed to 31-12-2031 | | | New cycle: `ExpiryDate` is part of the key |

A second process running the same pass at the same moment gets a unique-key violation on its `INSERT` and skips the reminder, so nothing is sent twice.

---

## 6. Setup scripts

| File | Purpose |
|---|---|
| `Database/Scripts/01_CreateDatabase.sql` | Creates the `ClientExpiryReminder` database if it does not exist |
| `Database/Scripts/02_CreateSchema.sql` | Tables, constraints, indexes, view. Refuses to run if the tables already exist |
| `Database/Scripts/03_SeedData.sql` | Role, application settings, 12 sample clients with dates **relative to today**, so every status appears whenever you seed |

Run them with `sqlcmd` (the `-I` switch turns on `QUOTED_IDENTIFIER`, which filtered indexes require; the scripts also set it themselves):

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -i Database\Scripts\01_CreateDatabase.sql
```
```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -d ClientExpiryReminder -i Database\Scripts\02_CreateSchema.sql
```
```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -d ClientExpiryReminder -i Database\Scripts\03_SeedData.sql
```

Or open each file in SSMS / Azure Data Studio and execute it.

> **Important for Phase 2:** EF Core migrations will create this same schema. Use the scripts **either** to review or validate the design now, **or** on servers where migrations can't be run, but don't mix both on one database. From Phase 2, an idempotent script generated by `dotnet ef migrations script --idempotent` is saved under `Database/Migrations/` for DBA-run deployments.
