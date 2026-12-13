# Phase 3: Client CRUD and Validation

| Item | Value |
|---|---|
| Phase | 3 of 10 |
| Status | Delivered, awaiting review |
| Tests | 80 unit tests (`ClientExpiryReminder.Tests`) + 32 live API checks against SQL Server, all passing |

---

## 1. Endpoints

| Method | Route | Success | Errors |
|---|---|---|---|
| GET | `/api/clients` | 200 `PagedResult<ClientDto>` | 400 bad query |
| GET | `/api/clients/{id}` | 200 `ClientDto` | 404 |
| GET | `/api/clients/areas` | 200 `string[]` | |
| POST | `/api/clients` | 201 `ClientDto` + `Location` header | 400 |
| PUT | `/api/clients/{id}` | 200 `ClientDto` | 400, 404 |
| DELETE | `/api/clients/{id}` | 200 message | 404 |

All responses use the `ApiResponse` envelope (`success`, `message`, `data`, `errors`, `traceId`).

### List query parameters

| Parameter | Example | Meaning |
|---|---|---|
| `search` | `abc`, `90000 00005` | Name, area, email or phone contains the text (case-insensitive; phone formatting ignored) |
| `area` | `gidc` | Area contains the text |
| `phone` | `+91 90000 00012` | Phone contains these digits (`+91`, a leading `0` and spaces are ignored) |
| `serviceType` | `CTE` \| `CCA` \| `CGWA` | Client holds this service |
| `status` | `Active` \| `ExpiringSoon` \| `Expired` | At least one service is in this status |
| `expiryFrom`, `expiryTo` | `2026-12-01` | At least one service expires within this range (inclusive) |
| `page`, `pageSize` | `1`, `10` | Paging. `pageSize` is 1–100, default 10 |
| `sortBy` | `Name` (default) \| `Area` \| `Expiry` \| `CteExpiry` \| `CcaExpiry` \| `CgwaExpiry` \| `CreatedAt` | `Expiry` = each client's **nearest** expiry date. Per-service sorts put clients without that service last |
| `sortDir` | `Asc` (default) \| `Desc` | |

**Combining filters:** `serviceType`, `status` and the date range all apply to **the same service**. For example, `serviceType=CTE&status=ExpiringSoon` matches clients whose **CTE** is expiring soon. It does not match a client whose CTE has expired but whose CCA is expiring soon. Without `serviceType`, any of the three services can match. Enum values are case-insensitive.

All filtering, sorting and paging run in SQL. Status filters are translated to expiry-date ranges using today in Asia/Kolkata and the `Reminder.ExpiringSoonDays` setting.

### Client response

```json
{
  "id": 4,
  "clientName": "Patel Engineering Works",
  "area": "Sanand GIDC",
  "phoneNumber": "9000000004",
  "emailAddress": "patel.engineering@example.com",
  "cteExpiryDate": "2026-12-14",
  "ccaExpiryDate": "2026-12-12",
  "cgwaExpiryDate": "2026-12-11",
  "services": [
    { "serviceType": "CTE",  "expiryDate": "2026-12-14", "daysRemaining": 3, "status": "ExpiringSoon", "statusLabel": "Expiring Soon" },
    { "serviceType": "CCA",  "expiryDate": "2026-12-12", "daysRemaining": 1, "status": "ExpiringSoon", "statusLabel": "Expiring Soon" },
    { "serviceType": "CGWA", "expiryDate": "2026-12-11", "daysRemaining": 0, "status": "ExpiringSoon", "statusLabel": "Expiring Soon" }
  ],
  "nearestExpiryDate": "2026-12-11",
  "overallStatus": "ExpiringSoon",
  "overallStatusLabel": "Expiring Soon",
  "createdAt": "2026-12-11T08:19:44Z",
  "updatedAt": "2026-12-11T08:19:44Z"
}
```

`services` lists only the services the client holds. `overallStatus` is the most urgent one (Expired, then Expiring Soon, then Active). Status is computed on every read and never stored.

---

## 2. Validation

| Field | Rule | Message |
|---|---|---|
| `clientName` | Required, 2–200 characters, trimmed | "Client name is required." |
| `area` | Required, ≤ 100 characters, trimmed | "Area is required." |
| `phoneNumber` | Required Indian mobile. Accepts `9876543210`, `98765 43210`, `+91 98765 43210`, `+91-9876543210`, `919876543210`, `09876543210`. **Stored as 10 digits** | "Enter a valid 10-digit Indian mobile number (starting with 6, 7, 8 or 9)." |
| `emailAddress` | Required, ≤ 256, `name@domain.tld` | "Enter a valid email address." |
| `cteExpiryDate`, `ccaExpiryDate`, `cgwaExpiryDate` | Optional `yyyy-MM-dd`; impossible dates (31-02) rejected; between 2000-01-01 and 2099-12-31 | "Enter a valid date in yyyy-MM-dd format." / "Date must be between 01-01-2000 and 31-12-2099." |
| *(all three dates)* | **At least one** must be present | "Enter at least one service expiry date (CTE, CCA or CGWA)." |

Example 400 response:

```json
{
  "success": false,
  "message": "Validation failed.",
  "data": null,
  "errors": {
    "clientName": ["Client name is required."],
    "phoneNumber": ["Enter a valid 10-digit Indian mobile number (starting with 6, 7, 8 or 9)."],
    "emailAddress": ["Enter a valid email address."]
  },
  "traceId": "00-ed88f5…"
}
```

- A malformed JSON body returns `errors: { "body": ["The request body is not valid JSON."] }`.
- The "at least one service date" and date-range checks run **after** the field checks pass, which is standard ASP.NET Core behaviour. The Angular form (Phase 4) shows all errors at once.
- Past expiry dates are **allowed**, because clients may be entered with already-expired services.
- The database `CHECK` constraints enforce the same rules as a second line of defence.

**Known limitation:** a landline written with its STD code (`079 2658 1234`) has the same digits as the mobile `79265 81234` with a leading `0`, so it is accepted as a mobile. No number-based rule can tell the two apart.

---

## 3. Deletion

`DELETE` is a **soft delete** (`IsActive = 0`). The client disappears from lists, details, areas and (from Phase 4/5) the dashboard, reports and reminders. Its row stays in the table, so notification history stays intact. Deleting twice returns 404.

**Concurrency:** updates are last-write-wins, and no optimistic concurrency check is done. That is fine for a small admin team; a `rowversion` column can be added later if needed.

---

## 4. Code added

| File | Purpose |
|---|---|
| `Controllers/ClientsController.cs` | The six endpoints |
| `Services/ClientService.cs` | Business logic: create, update, soft delete, status computation |
| `Repositories/ClientRepository.cs` | SQL-side search, filter, sort (including nearest expiry), paging, areas |
| `DTOs/ClientDtos.cs` | `ClientSaveRequest` (with validation), `ClientDto`, `ServiceExpiryDto`, `ClientQueryParameters`, sort enums |
| `Helpers/PhoneNumberHelper.cs` | Indian mobile normalisation and search digits |
| `Helpers/ServiceStatusCalculator.cs` | **Single definition of status**, reused by the dashboard, reports and reminders |
| `Helpers/ValidationRules.cs` | Messages, date limits, `[IndianMobile]` attribute |
| `Helpers/ClientMapper.cs` | Entity ↔ DTO mapping |
| `Helpers/ServiceCollectionExtensions.cs` | Registrations; friendlier model-binding errors |
| `Program.cs` | Request logging now wraps the exception handler, so 404s are logged as 404 (INF), not 500 (ERR) |
| `ClientExpiryReminder.Tests/` | xUnit tests: phone rules, status boundaries, request validation, service + repository (EF in-memory) |

---

## 5. How to test

### Unit tests

```powershell
dotnet test ClientExpiryReminder.slnx
```

Expected: `Passed! - Failed: 0, Passed: 80`.

### In Swagger

Run the API (`dotnet run --project ClientExpiryReminder.API --launch-profile http`), open http://localhost:5080/swagger, and try:

1. `GET /api/clients` → 12 sample clients, 10 per page.
2. `GET /api/clients?status=Expired&sortBy=Expiry` → 4 clients, Bharat Steel Fabricators first.
3. `POST /api/clients` with:
   ```json
   { "clientName": "Test Co", "area": "Test Area", "phoneNumber": "+91 98250 12345",
     "emailAddress": "test@example.com", "cteExpiryDate": "2027-01-31" }
   ```
   → 201, `phoneNumber` stored as `9825012345`.
4. Repeat with no dates → 400 "Enter at least one service expiry date…".
5. `PUT /api/clients/{id}` to change the data, then `DELETE /api/clients/{id}`, then `GET` the same id → 404.

### Live checks performed

The 32 checks covered the list, every filter, combined filters, sorting, paging limits, create (trimming, phone normalisation, computed statuses, `Location` header), get, update, delete, a second delete, the areas list, and each validation and error path. They ran against LocalDB, so no test rows were written to the shared server, and the test rows were removed afterwards. Read-only list, filter and areas calls were then repeated against `192.168.0.160\SQLEXPRESS`.

---

## 6. Next: Phase 4 (Angular dashboard and client management)

This phase covers the Angular 22 + Material app: shell and navigation, the dashboard (summary cards and expiry overview table with filters), client list, add/edit form, details view, delete confirmation, toasts and loading indicators. Phase 4 also adds the backend endpoints these screens need: `/api/dashboard/*` and `/api/reports/expiry`.
