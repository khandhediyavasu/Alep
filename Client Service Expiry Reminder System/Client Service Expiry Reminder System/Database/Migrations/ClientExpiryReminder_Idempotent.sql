IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE TABLE [ApplicationSettings] (
        [Id] int NOT NULL IDENTITY,
        [SettingName] varchar(100) NOT NULL,
        [SettingValue] nvarchar(1000) NOT NULL,
        [Description] nvarchar(300) NULL,
        [UpdatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_ApplicationSettings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE TABLE [Clients] (
        [Id] int NOT NULL IDENTITY,
        [ClientName] nvarchar(200) NOT NULL,
        [Area] nvarchar(100) NOT NULL,
        [PhoneNumber] varchar(10) NOT NULL,
        [EmailAddress] nvarchar(256) NOT NULL,
        [CTEExpiryDate] date NULL,
        [CCAExpiryDate] date NULL,
        [CGWAExpiryDate] date NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_Clients] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Clients_Area] CHECK (LEN(TRIM([Area])) > 0),
        CONSTRAINT [CK_Clients_AtLeastOneService] CHECK ([CTEExpiryDate] IS NOT NULL OR [CCAExpiryDate] IS NOT NULL OR [CGWAExpiryDate] IS NOT NULL),
        CONSTRAINT [CK_Clients_CCAExpiryDate_Range] CHECK ([CCAExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'),
        CONSTRAINT [CK_Clients_CGWAExpiryDate_Range] CHECK ([CGWAExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'),
        CONSTRAINT [CK_Clients_ClientName] CHECK (LEN(TRIM([ClientName])) > 0),
        CONSTRAINT [CK_Clients_CTEExpiryDate_Range] CHECK ([CTEExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'),
        CONSTRAINT [CK_Clients_EmailAddress] CHECK ([EmailAddress] LIKE N'%_@_%._%'),
        CONSTRAINT [CK_Clients_PhoneNumber] CHECK ([PhoneNumber] LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]')
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE TABLE [Roles] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(50) NOT NULL,
        [Description] nvarchar(200) NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_Roles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE TABLE [NotificationLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [NotificationType] varchar(20) NOT NULL DEFAULT 'Reminder',
        [ClientId] int NULL,
        [ServiceType] varchar(10) NULL,
        [ExpiryDate] date NULL,
        [ReminderDays] smallint NULL,
        [NotificationChannel] varchar(20) NOT NULL,
        [Recipient] nvarchar(500) NULL,
        [Title] nvarchar(200) NOT NULL,
        [Message] nvarchar(1000) NOT NULL,
        [DeliveryStatus] varchar(20) NOT NULL DEFAULT 'Pending',
        [AttemptCount] int NOT NULL DEFAULT 0,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [SentAt] datetime2(0) NULL,
        [LastAttemptAt] datetime2(0) NULL,
        [ErrorMessage] nvarchar(2000) NULL,
        CONSTRAINT [PK_NotificationLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_NotificationLogs_AttemptCount] CHECK ([AttemptCount] >= 0),
        CONSTRAINT [CK_NotificationLogs_DeliveryStatus] CHECK ([DeliveryStatus] IN ('Pending', 'Sent', 'Failed')),
        CONSTRAINT [CK_NotificationLogs_NotificationChannel] CHECK ([NotificationChannel] IN ('Push', 'Email', 'ClientEmail')),
        CONSTRAINT [CK_NotificationLogs_NotificationType] CHECK ([NotificationType] IN ('Reminder', 'Test')),
        CONSTRAINT [CK_NotificationLogs_ReminderDays] CHECK ([ReminderDays] BETWEEN 0 AND 365),
        CONSTRAINT [CK_NotificationLogs_ReminderFields] CHECK ([NotificationType] <> 'Reminder' OR ([ClientId] IS NOT NULL AND [ServiceType] IS NOT NULL AND [ExpiryDate] IS NOT NULL AND [ReminderDays] IS NOT NULL)),
        CONSTRAINT [CK_NotificationLogs_ServiceType] CHECK ([ServiceType] IN ('CTE', 'CCA', 'CGWA')),
        CONSTRAINT [FK_NotificationLogs_Clients] FOREIGN KEY ([ClientId]) REFERENCES [Clients] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] int NOT NULL IDENTITY,
        [FullName] nvarchar(150) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [PasswordHash] nvarchar(500) NOT NULL,
        [RoleId] int NOT NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [LastLoginAt] datetime2(0) NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Users_Email] CHECK ([Email] LIKE N'%_@_%._%'),
        CONSTRAINT [FK_Users_Roles] FOREIGN KEY ([RoleId]) REFERENCES [Roles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE TABLE [DeviceTokens] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [DeviceToken] nvarchar(512) NOT NULL,
        [Platform] varchar(20) NOT NULL,
        [DeviceName] nvarchar(200) NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [LastSeenAt] datetime2(0) NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_DeviceTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_DeviceTokens_Platform] CHECK ([Platform] IN ('Android', 'iOS', 'Desktop', 'Unknown')),
        CONSTRAINT [FK_DeviceTokens_Users] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_ApplicationSettings_SettingName] ON [ApplicationSettings] ([SettingName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Clients_Area] ON [Clients] ([Area]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Clients_CCAExpiryDate] ON [Clients] ([CCAExpiryDate]) WHERE [IsActive] = 1 AND [CCAExpiryDate] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Clients_CGWAExpiryDate] ON [Clients] ([CGWAExpiryDate]) WHERE [IsActive] = 1 AND [CGWAExpiryDate] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Clients_ClientName] ON [Clients] ([ClientName]) INCLUDE ([Area], [PhoneNumber], [IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Clients_CTEExpiryDate] ON [Clients] ([CTEExpiryDate]) WHERE [IsActive] = 1 AND [CTEExpiryDate] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Clients_PhoneNumber] ON [Clients] ([PhoneNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_DeviceTokens_UserId_IsActive] ON [DeviceTokens] ([UserId], [IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_DeviceTokens_DeviceToken] ON [DeviceTokens] ([DeviceToken]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_NotificationLogs_ClientId] ON [NotificationLogs] ([ClientId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_NotificationLogs_CreatedAt] ON [NotificationLogs] ([CreatedAt] DESC);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_NotificationLogs_Retry] ON [NotificationLogs] ([DeliveryStatus], [AttemptCount]) INCLUDE ([LastAttemptAt], [CreatedAt]) WHERE [DeliveryStatus] IN (''Failed'', ''Pending'')');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_NotificationLogs_Reminder] ON [NotificationLogs] ([ClientId], [ServiceType], [ExpiryDate], [ReminderDays], [NotificationChannel]) WHERE [NotificationType] = ''Reminder''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Roles_Name] ON [Roles] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Users_RoleId] ON [Users] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Users_Email] ON [Users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    EXEC(N'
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
    CROSS APPLY (VALUES (CAST(''CTE''  AS VARCHAR(10)), c.CTEExpiryDate),
                        (CAST(''CCA''  AS VARCHAR(10)), c.CCAExpiryDate),
                        (CAST(''CGWA'' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
    WHERE   c.IsActive = 1
      AND   s.ExpiryDate IS NOT NULL;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211081620_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261211081620_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211114154_MakeDeviceOwnerOptional'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DeviceTokens]') AND [c].[name] = N'UserId');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [DeviceTokens] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [DeviceTokens] ALTER COLUMN [UserId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211114154_MakeDeviceOwnerOptional'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261211114154_MakeDeviceOwnerOptional', N'10.0.16');
END;

COMMIT;
GO

