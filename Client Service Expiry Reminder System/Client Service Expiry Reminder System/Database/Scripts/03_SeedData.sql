/* =============================================================================
   Client Service Expiry Reminder System
   03_SeedData.sql  -  reference data + sample clients for testing.

   Run in the target database (safe to re-run):
     sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -d ClientExpiryReminder -i Database\Scripts\03_SeedData.sql

   * Roles and settings are inserted only if missing (existing values are kept).
   * Sample clients are inserted only if the Clients table is empty.
   * Sample expiry dates are RELATIVE to today's date in India, so every status
     (Active / Expiring Soon / Expired) and every reminder interval shows up
     whenever you seed.
   * Phone numbers (90000000xx) and e-mails (@example.com) are placeholders.
   * The admin user is NOT created here - the API creates it at start-up from
     environment variables (Seed__AdminEmail / Seed__AdminPassword).
   ============================================================================= */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.Clients', N'U') IS NULL
BEGIN
    RAISERROR('Schema not found - run 02_CreateSchema.sql first (in the application database).', 16, 1);
    SET NOEXEC ON;
END
GO

/* -----------------------------------------------------------------------------
   Roles
   ----------------------------------------------------------------------------- */
INSERT INTO dbo.Roles (Name, Description)
SELECT v.Name, v.Description
FROM (VALUES
    (N'SuperAdmin', N'Full access, including managing users.'),
    (N'User', N'Clients, inquiries, reports, notifications and settings. Cannot manage users.')
) AS v (Name, Description)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.Name = v.Name);

PRINT 'Roles seeded.';
GO

/* -----------------------------------------------------------------------------
   Application settings (business settings only)
   ----------------------------------------------------------------------------- */
INSERT INTO dbo.ApplicationSettings (SettingName, SettingValue, Description)
SELECT v.SettingName, v.SettingValue, v.Description
FROM (VALUES
    ('Reminder.Enabled',                  N'true',          N'Master switch for the daily reminder job.'),
    ('Reminder.RunTime',                  N'09:00',         N'Daily run time (24-hour HH:mm) in the server''s configured time zone.'),
    ('Reminder.IntervalDays',             N'30,15,7,3,1,0', N'Days before expiry on which reminders are sent (comma-separated).'),
    ('Reminder.ExpiringSoonDays',         N'30',            N'A service is "Expiring Soon" when this many days or fewer remain.'),
    ('Reminder.MaxRetryAttempts',         N'3',             N'Automatic retry limit for failed notifications.'),
    ('Reminder.LastRunDate',              N'',              N'System-managed: date of the last completed daily run. Do not edit.'),
    ('Notification.PushEnabled',          N'true',          N'Send push notifications (FCM) to registered admin devices.'),
    ('Notification.EmailEnabled',         N'false',         N'Send reminder e-mails to admin recipients (requires SMTP configuration).'),
    ('Notification.AdminEmailRecipients', N'',              N'Comma-separated admin e-mail addresses for reminders.'),
    ('Notification.ClientEmailEnabled',   N'false',         N'Also e-mail the reminder directly to the client.')
) AS v (SettingName, SettingValue, Description)
WHERE NOT EXISTS (SELECT 1 FROM dbo.ApplicationSettings s WHERE s.SettingName = v.SettingName);

PRINT 'Application settings seeded.';
GO

/* -----------------------------------------------------------------------------
   Sample clients (only when the table is empty)
   Offsets are days from today (India). NULL = client does not have that service.
   ----------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Clients)
BEGIN
    DECLARE @Today DATE = CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATE);

    INSERT INTO dbo.Clients (ClientName, Area, PhoneNumber, EmailAddress, CTEExpiryDate, CCAExpiryDate, CGWAExpiryDate)
    SELECT  v.ClientName, v.Area, v.PhoneNumber, v.EmailAddress,
            DATEADD(DAY, v.CteOffset,  @Today),
            DATEADD(DAY, v.CcaOffset,  @Today),
            DATEADD(DAY, v.CgwaOffset, @Today)
    FROM (VALUES
        --  Client name                        Area                     Phone         E-mail                                 CTE    CCA    CGWA
        (N'ABC Industries',                N'GIDC Vatva',           '9000000001', N'abc.industries@example.com',        7,    400,   NULL),
        (N'Shree Ganesh Chemicals',        N'Ankleshwar GIDC',      '9000000002', N'ganesh.chemicals@example.com',    -10,     15,    200),
        (N'Om Textiles',                   N'Naroda GIDC',          '9000000003', N'om.textiles@example.com',         NULL,    30,   NULL),
        (N'Patel Engineering Works',       N'Sanand GIDC',          '9000000004', N'patel.engineering@example.com',      3,     1,      0),
        (N'Gujarat Polymers',              N'Vapi GIDC',            '9000000005', N'gujarat.polymers@example.com',     365,   500,    730),
        (N'Krishna Pharma',                N'Changodar',            '9000000006', N'krishna.pharma@example.com',       -45,    -1,   NULL),
        (N'Sai Food Products',             N'Kathwada GIDC',        '9000000007', N'sai.foods@example.com',             90,  NULL,     20),
        (N'Mahalaxmi Dyes',                N'Odhav GIDC',           '9000000008', N'mahalaxmi.dyes@example.com',      NULL,  NULL,      5),
        (N'Riddhi Siddhi Plastics',        N'Sachin GIDC, Surat',   '9000000009', N'riddhisiddhi.plastics@example.com', 29,    31,   NULL),
        (N'Bharat Steel Fabricators',      N'Dahej SEZ',            '9000000010', N'bharat.steel@example.com',         180,  -200,     10),
        (N'Narmada Agro Industries',       N'Bharuch',              '9000000011', N'narmada.agro@example.com',           2,    60,    120),
        (N'Shiv Shakti Packaging',         N'Kalol GIDC',           '9000000012', N'shivshakti.packaging@example.com', NULL,    12,     -3)
    ) AS v (ClientName, Area, PhoneNumber, EmailAddress, CteOffset, CcaOffset, CgwaOffset);

    PRINT CONCAT('Sample clients inserted: ', @@ROWCOUNT, ' (today in India = ', CONVERT(CHAR(10), @Today, 105), ').');
END
ELSE
BEGIN
    PRINT 'Clients table is not empty - sample clients skipped.';
END
GO

/* -----------------------------------------------------------------------------
   Verification: service-level overview exactly as the dashboard will show it.
   ----------------------------------------------------------------------------- */
DECLARE @Today DATE = CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATE);
DECLARE @ExpiringSoonDays INT = 30;

SELECT  cs.ClientName,
        cs.Area,
        cs.PhoneNumber,
        cs.ServiceType,
        CONVERT(CHAR(10), cs.ExpiryDate, 105)            AS ExpiryDate,      -- DD-MM-YYYY
        DATEDIFF(DAY, @Today, cs.ExpiryDate)             AS DaysRemaining,
        CASE
            WHEN DATEDIFF(DAY, @Today, cs.ExpiryDate) < 0                  THEN 'Expired'
            WHEN DATEDIFF(DAY, @Today, cs.ExpiryDate) <= @ExpiringSoonDays THEN 'Expiring Soon'
            ELSE 'Active'
        END                                              AS Status
FROM    dbo.vw_ClientServices AS cs
ORDER BY DATEDIFF(DAY, @Today, cs.ExpiryDate), cs.ClientName, cs.ServiceType;
GO

SET NOEXEC OFF;
GO
