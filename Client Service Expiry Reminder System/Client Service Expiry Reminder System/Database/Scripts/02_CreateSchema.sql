/* =============================================================================
   Client Service Expiry Reminder System
   02_CreateSchema.sql  -  tables, constraints, indexes and views.

   Run in the target database:
     sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -d ClientExpiryReminder -i Database\Scripts\02_CreateSchema.sql

   The script stops if it is run against a system database or if the schema
   already exists (it never drops anything).
   ============================================================================= */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;   -- required for filtered indexes
SET NOCOUNT ON;
GO

IF DB_NAME() IN (N'master', N'model', N'msdb', N'tempdb')
BEGIN
    RAISERROR('Run this script inside the application database (e.g. sqlcmd -d ClientExpiryReminder).', 16, 1);
    SET NOEXEC ON;
END
ELSE IF OBJECT_ID(N'dbo.Clients', N'U') IS NOT NULL
BEGIN
    RAISERROR('Schema already exists in this database - script stopped, nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

/* -----------------------------------------------------------------------------
   Roles
   ----------------------------------------------------------------------------- */
CREATE TABLE dbo.Roles
(
    Id           INT            IDENTITY(1,1) NOT NULL,
    Name         NVARCHAR(50)   NOT NULL,
    Description  NVARCHAR(200)  NULL,
    CreatedAt    DATETIME2(0)   NOT NULL CONSTRAINT DF_Roles_CreatedAt DEFAULT (SYSUTCDATETIME()),

    CONSTRAINT PK_Roles PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_Roles_Name UNIQUE (Name)
);
GO

/* -----------------------------------------------------------------------------
   Users  (admin now; staff roles later via Roles)
   ----------------------------------------------------------------------------- */
CREATE TABLE dbo.Users
(
    Id            INT            IDENTITY(1,1) NOT NULL,
    FullName      NVARCHAR(150)  NOT NULL,
    Email         NVARCHAR(256)  NOT NULL,
    PasswordHash  NVARCHAR(500)  NOT NULL,
    RoleId        INT            NOT NULL,
    IsActive      BIT            NOT NULL CONSTRAINT DF_Users_IsActive  DEFAULT (1),
    LastLoginAt   DATETIME2(0)   NULL,
    CreatedAt     DATETIME2(0)   NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (SYSUTCDATETIME()),
    UpdatedAt     DATETIME2(0)   NOT NULL CONSTRAINT DF_Users_UpdatedAt DEFAULT (SYSUTCDATETIME()),

    CONSTRAINT PK_Users PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_Users_Email UNIQUE (Email),
    CONSTRAINT FK_Users_Roles FOREIGN KEY (RoleId) REFERENCES dbo.Roles (Id),
    CONSTRAINT CK_Users_Email CHECK (Email LIKE N'%_@_%._%')
);
GO

CREATE INDEX IX_Users_RoleId ON dbo.Users (RoleId);
GO

/* -----------------------------------------------------------------------------
   Clients
   ----------------------------------------------------------------------------- */
CREATE TABLE dbo.Clients
(
    Id              INT            IDENTITY(1,1) NOT NULL,
    ClientName      NVARCHAR(200)  NOT NULL,
    Area            NVARCHAR(100)  NOT NULL,
    PhoneNumber     VARCHAR(10)    NOT NULL,   -- normalised 10-digit Indian mobile
    EmailAddress    NVARCHAR(256)  NOT NULL,
    CTEExpiryDate   DATE           NULL,       -- CTE  valid upto
    CCAExpiryDate   DATE           NULL,       -- CCA  valid upto
    CGWAExpiryDate  DATE           NULL,       -- CGWA valid upto
    CreatedAt       DATETIME2(0)   NOT NULL CONSTRAINT DF_Clients_CreatedAt DEFAULT (SYSUTCDATETIME()),
    UpdatedAt       DATETIME2(0)   NOT NULL CONSTRAINT DF_Clients_UpdatedAt DEFAULT (SYSUTCDATETIME()),
    IsActive        BIT            NOT NULL CONSTRAINT DF_Clients_IsActive  DEFAULT (1),

    CONSTRAINT PK_Clients PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT CK_Clients_ClientName   CHECK (LEN(TRIM(ClientName)) > 0),
    CONSTRAINT CK_Clients_Area         CHECK (LEN(TRIM(Area)) > 0),
    CONSTRAINT CK_Clients_PhoneNumber  CHECK (PhoneNumber LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'),
    CONSTRAINT CK_Clients_EmailAddress CHECK (EmailAddress LIKE N'%_@_%._%'),
    CONSTRAINT CK_Clients_AtLeastOneService CHECK (
        CTEExpiryDate IS NOT NULL OR CCAExpiryDate IS NOT NULL OR CGWAExpiryDate IS NOT NULL),
    CONSTRAINT CK_Clients_CTEExpiryDate_Range  CHECK (CTEExpiryDate  BETWEEN '2000-01-01' AND '2099-12-31'),
    CONSTRAINT CK_Clients_CCAExpiryDate_Range  CHECK (CCAExpiryDate  BETWEEN '2000-01-01' AND '2099-12-31'),
    CONSTRAINT CK_Clients_CGWAExpiryDate_Range CHECK (CGWAExpiryDate BETWEEN '2000-01-01' AND '2099-12-31')
);
GO

CREATE INDEX IX_Clients_ClientName  ON dbo.Clients (ClientName) INCLUDE (Area, PhoneNumber, IsActive);
CREATE INDEX IX_Clients_Area        ON dbo.Clients (Area);
CREATE INDEX IX_Clients_PhoneNumber ON dbo.Clients (PhoneNumber);

CREATE INDEX IX_Clients_CTEExpiryDate  ON dbo.Clients (CTEExpiryDate)
    WHERE IsActive = 1 AND CTEExpiryDate IS NOT NULL;
CREATE INDEX IX_Clients_CCAExpiryDate  ON dbo.Clients (CCAExpiryDate)
    WHERE IsActive = 1 AND CCAExpiryDate IS NOT NULL;
CREATE INDEX IX_Clients_CGWAExpiryDate ON dbo.Clients (CGWAExpiryDate)
    WHERE IsActive = 1 AND CGWAExpiryDate IS NOT NULL;
GO

/* -----------------------------------------------------------------------------
   NotificationLogs
   One row per (reminder x channel). Retries update the same row.
   ----------------------------------------------------------------------------- */
CREATE TABLE dbo.NotificationLogs
(
    Id                   BIGINT          IDENTITY(1,1) NOT NULL,
    NotificationType     VARCHAR(20)     NOT NULL CONSTRAINT DF_NotificationLogs_NotificationType DEFAULT ('Reminder'),
    ClientId             INT             NULL,
    ServiceType          VARCHAR(10)     NULL,
    ExpiryDate           DATE            NULL,
    ReminderDays         SMALLINT        NULL,
    NotificationChannel  VARCHAR(20)     NOT NULL,
    Recipient            NVARCHAR(500)   NULL,
    Title                NVARCHAR(200)   NOT NULL,
    Message              NVARCHAR(1000)  NOT NULL,
    DeliveryStatus       VARCHAR(20)     NOT NULL CONSTRAINT DF_NotificationLogs_DeliveryStatus DEFAULT ('Pending'),
    AttemptCount         INT             NOT NULL CONSTRAINT DF_NotificationLogs_AttemptCount   DEFAULT (0),
    CreatedAt            DATETIME2(0)    NOT NULL CONSTRAINT DF_NotificationLogs_CreatedAt      DEFAULT (SYSUTCDATETIME()),
    SentAt               DATETIME2(0)    NULL,
    LastAttemptAt        DATETIME2(0)    NULL,
    ErrorMessage         NVARCHAR(2000)  NULL,

    CONSTRAINT PK_NotificationLogs PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_NotificationLogs_Clients FOREIGN KEY (ClientId) REFERENCES dbo.Clients (Id),
    CONSTRAINT CK_NotificationLogs_NotificationType    CHECK (NotificationType    IN ('Reminder', 'Test')),
    CONSTRAINT CK_NotificationLogs_ServiceType         CHECK (ServiceType         IN ('CTE', 'CCA', 'CGWA')),
    CONSTRAINT CK_NotificationLogs_NotificationChannel CHECK (NotificationChannel IN ('Push', 'Email', 'ClientEmail')),
    CONSTRAINT CK_NotificationLogs_DeliveryStatus      CHECK (DeliveryStatus      IN ('Pending', 'Sent', 'Failed')),
    CONSTRAINT CK_NotificationLogs_ReminderDays        CHECK (ReminderDays BETWEEN 0 AND 365),
    CONSTRAINT CK_NotificationLogs_AttemptCount        CHECK (AttemptCount >= 0),
    -- Reminder rows must identify client, service, expiry date and interval.
    CONSTRAINT CK_NotificationLogs_ReminderFields CHECK (
        NotificationType <> 'Reminder'
        OR (ClientId IS NOT NULL AND ServiceType IS NOT NULL
            AND ExpiryDate IS NOT NULL AND ReminderDays IS NOT NULL))
);
GO

-- Database-level guarantee: one reminder per client / service / expiry date / interval / channel.
CREATE UNIQUE INDEX UX_NotificationLogs_Reminder
    ON dbo.NotificationLogs (ClientId, ServiceType, ExpiryDate, ReminderDays, NotificationChannel)
    WHERE NotificationType = 'Reminder';

CREATE INDEX IX_NotificationLogs_CreatedAt ON dbo.NotificationLogs (CreatedAt DESC);
CREATE INDEX IX_NotificationLogs_ClientId  ON dbo.NotificationLogs (ClientId);
CREATE INDEX IX_NotificationLogs_Retry
    ON dbo.NotificationLogs (DeliveryStatus, AttemptCount) INCLUDE (LastAttemptAt, CreatedAt)
    WHERE DeliveryStatus IN ('Failed', 'Pending');
GO

/* -----------------------------------------------------------------------------
   DeviceTokens  (FCM registration tokens; many per user)
   ----------------------------------------------------------------------------- */
CREATE TABLE dbo.DeviceTokens
(
    Id           INT            IDENTITY(1,1) NOT NULL,
    UserId       INT            NOT NULL,
    DeviceToken  NVARCHAR(512)  NOT NULL,
    Platform     VARCHAR(20)    NOT NULL,
    DeviceName   NVARCHAR(200)  NULL,
    CreatedAt    DATETIME2(0)   NOT NULL CONSTRAINT DF_DeviceTokens_CreatedAt DEFAULT (SYSUTCDATETIME()),
    LastSeenAt   DATETIME2(0)   NULL,
    IsActive     BIT            NOT NULL CONSTRAINT DF_DeviceTokens_IsActive DEFAULT (1),

    CONSTRAINT PK_DeviceTokens PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_DeviceTokens_DeviceToken UNIQUE (DeviceToken),
    CONSTRAINT FK_DeviceTokens_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE,
    CONSTRAINT CK_DeviceTokens_Platform CHECK (Platform IN ('Android', 'iOS', 'Desktop', 'Unknown'))
);
GO

CREATE INDEX IX_DeviceTokens_UserId_IsActive ON dbo.DeviceTokens (UserId, IsActive);
GO

/* -----------------------------------------------------------------------------
   ApplicationSettings  (business settings only - never secrets)
   ----------------------------------------------------------------------------- */
CREATE TABLE dbo.ApplicationSettings
(
    Id            INT             IDENTITY(1,1) NOT NULL,
    SettingName   VARCHAR(100)    NOT NULL,
    SettingValue  NVARCHAR(1000)  NOT NULL,
    Description   NVARCHAR(300)   NULL,
    UpdatedAt     DATETIME2(0)    NOT NULL CONSTRAINT DF_ApplicationSettings_UpdatedAt DEFAULT (SYSUTCDATETIME()),

    CONSTRAINT PK_ApplicationSettings PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_ApplicationSettings_SettingName UNIQUE (SettingName)
);
GO

/* -----------------------------------------------------------------------------
   vw_ClientServices - one row per active client service (unpivots the three
   expiry columns). Status / days remaining are computed by the API using
   "today" in Asia/Kolkata.
   ----------------------------------------------------------------------------- */
CREATE VIEW dbo.vw_ClientServices
AS
SELECT  c.Id           AS ClientId,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        s.ServiceType,
        s.ExpiryDate
FROM    dbo.Clients AS c
CROSS APPLY (VALUES (CAST('CTE'  AS VARCHAR(10)), c.CTEExpiryDate),
                    (CAST('CCA'  AS VARCHAR(10)), c.CCAExpiryDate),
                    (CAST('CGWA' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
WHERE   c.IsActive = 1
  AND   s.ExpiryDate IS NOT NULL;
GO

PRINT 'Schema created successfully.';
GO

SET NOEXEC OFF;
GO
