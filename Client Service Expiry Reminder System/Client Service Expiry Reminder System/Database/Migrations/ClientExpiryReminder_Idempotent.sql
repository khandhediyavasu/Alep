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

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    ALTER TABLE [NotificationLogs] DROP CONSTRAINT [CK_NotificationLogs_NotificationChannel];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    ALTER TABLE [DeviceTokens] ADD [ClientId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    ALTER TABLE [Clients] ADD [PushLinkToken] varchar(32) NOT NULL DEFAULT (LOWER(REPLACE(CONVERT(varchar(36), NEWID()), '-', '')));
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    EXEC(N'ALTER TABLE [NotificationLogs] ADD CONSTRAINT [CK_NotificationLogs_NotificationChannel] CHECK ([NotificationChannel] IN (''Push'', ''Email'', ''ClientEmail'', ''ClientPush''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    CREATE INDEX [IX_DeviceTokens_ClientId_IsActive] ON [DeviceTokens] ([ClientId], [IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Clients_PushLinkToken] ON [Clients] ([PushLinkToken]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    ALTER TABLE [DeviceTokens] ADD CONSTRAINT [FK_DeviceTokens_Clients] FOREIGN KEY ([ClientId]) REFERENCES [Clients] ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213045636_AddClientPush'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213045636_AddClientPush', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213051414_AddManualNotificationType'
)
BEGIN
    ALTER TABLE [NotificationLogs] DROP CONSTRAINT [CK_NotificationLogs_NotificationType];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213051414_AddManualNotificationType'
)
BEGIN
    EXEC(N'ALTER TABLE [NotificationLogs] ADD CONSTRAINT [CK_NotificationLogs_NotificationType] CHECK ([NotificationType] IN (''Reminder'', ''Test'', ''Manual''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213051414_AddManualNotificationType'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213051414_AddManualNotificationType', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    ALTER TABLE [NotificationLogs] DROP CONSTRAINT [CK_NotificationLogs_ServiceType];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    ALTER TABLE [Clients] DROP CONSTRAINT [CK_Clients_AtLeastOneService];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    ALTER TABLE [Clients] ADD [OtherExpiryDate] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    ALTER TABLE [Clients] ADD [OtherServiceName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    EXEC(N'ALTER TABLE [NotificationLogs] ADD CONSTRAINT [CK_NotificationLogs_ServiceType] CHECK ([ServiceType] IN (''CTE'', ''CCA'', ''CGWA'', ''Other''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    EXEC(N'ALTER TABLE [Clients] ADD CONSTRAINT [CK_Clients_AtLeastOneService] CHECK ([CTEExpiryDate] IS NOT NULL OR [CCAExpiryDate] IS NOT NULL OR [CGWAExpiryDate] IS NOT NULL OR [OtherExpiryDate] IS NOT NULL)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    EXEC(N'ALTER TABLE [Clients] ADD CONSTRAINT [CK_Clients_OtherExpiryDate_Range] CHECK ([OtherExpiryDate] BETWEEN ''2000-01-01'' AND ''2099-12-31'')');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    EXEC(N'ALTER TABLE [Clients] ADD CONSTRAINT [CK_Clients_OtherService] CHECK (([OtherExpiryDate] IS NULL AND [OtherServiceName] IS NULL) OR ([OtherExpiryDate] IS NOT NULL AND LEN(TRIM([OtherServiceName])) > 0))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    EXEC(N'
    ALTER VIEW dbo.vw_ClientServices
    AS
    SELECT  c.Id           AS ClientId,
            c.ClientName,
            c.Area,
            c.PhoneNumber,
            c.EmailAddress,
            s.ServiceType,
            CASE WHEN s.ServiceType = ''Other'' THEN c.OtherServiceName END AS OtherServiceName,
            s.ExpiryDate
    FROM    dbo.Clients AS c
    CROSS APPLY (VALUES (CAST(''CTE''  AS VARCHAR(10)), c.CTEExpiryDate),
                        (CAST(''CCA''  AS VARCHAR(10)), c.CCAExpiryDate),
                        (CAST(''CGWA'' AS VARCHAR(10)), c.CGWAExpiryDate),
                        (CAST(''Other'' AS VARCHAR(10)), c.OtherExpiryDate)) AS s (ServiceType, ExpiryDate)
    WHERE   c.IsActive = 1
      AND   s.ExpiryDate IS NOT NULL;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213053954_AddOtherService'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213053954_AddOtherService', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    CREATE TABLE [ClientOtherServices] (
        [Id] int NOT NULL IDENTITY,
        [ClientId] int NOT NULL,
        [ServiceName] nvarchar(100) NOT NULL,
        [ExpiryDate] date NOT NULL,
        CONSTRAINT [PK_ClientOtherServices] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ClientOtherServices_ExpiryDate_Range] CHECK ([ExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'),
        CONSTRAINT [CK_ClientOtherServices_ServiceName] CHECK (LEN(TRIM([ServiceName])) > 0),
        CONSTRAINT [FK_ClientOtherServices_Clients] FOREIGN KEY ([ClientId]) REFERENCES [Clients] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    CREATE INDEX [IX_ClientOtherServices_ExpiryDate] ON [ClientOtherServices] ([ExpiryDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    CREATE UNIQUE INDEX [UX_ClientOtherServices_ClientId_ServiceName] ON [ClientOtherServices] ([ClientId], [ServiceName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN

    INSERT INTO dbo.ClientOtherServices (ClientId, ServiceName, ExpiryDate)
    SELECT Id, OtherServiceName, OtherExpiryDate
    FROM   dbo.Clients
    WHERE  OtherExpiryDate IS NOT NULL AND LEN(TRIM(ISNULL(OtherServiceName, N''))) > 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    ALTER TABLE [NotificationLogs] ADD [OtherServiceId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    EXEC(N'
    UPDATE n SET n.OtherServiceId = o.Id
    FROM   dbo.NotificationLogs AS n
    JOIN   dbo.ClientOtherServices AS o ON o.ClientId = n.ClientId
    WHERE  n.ServiceType = ''Other'';');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    DROP INDEX [UX_NotificationLogs_Reminder] ON [NotificationLogs];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_NotificationLogs_Reminder] ON [NotificationLogs] ([ClientId], [ServiceType], [OtherServiceId], [ExpiryDate], [ReminderDays], [NotificationChannel]) WHERE [NotificationType] = ''Reminder''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    EXEC(N'
    ALTER VIEW dbo.vw_ClientServices
    AS
    SELECT  c.Id           AS ClientId,
            c.ClientName,
            c.Area,
            c.PhoneNumber,
            c.EmailAddress,
            s.ServiceType,
            CAST(NULL AS INT)           AS OtherServiceId,
            CAST(NULL AS NVARCHAR(100)) AS OtherServiceName,
            s.ExpiryDate
    FROM    dbo.Clients AS c
    CROSS APPLY (VALUES (CAST(''CTE''  AS VARCHAR(10)), c.CTEExpiryDate),
                        (CAST(''CCA''  AS VARCHAR(10)), c.CCAExpiryDate),
                        (CAST(''CGWA'' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
    WHERE   c.IsActive = 1
      AND   s.ExpiryDate IS NOT NULL
    UNION ALL
    SELECT  c.Id,
            c.ClientName,
            c.Area,
            c.PhoneNumber,
            c.EmailAddress,
            CAST(''Other'' AS VARCHAR(10)),
            o.Id,
            o.ServiceName,
            o.ExpiryDate
    FROM    dbo.Clients AS c
    JOIN    dbo.ClientOtherServices AS o ON o.ClientId = c.Id
    WHERE   c.IsActive = 1;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    ALTER TABLE [Clients] DROP CONSTRAINT [CK_Clients_AtLeastOneService];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    ALTER TABLE [Clients] DROP CONSTRAINT [CK_Clients_OtherExpiryDate_Range];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    ALTER TABLE [Clients] DROP CONSTRAINT [CK_Clients_OtherService];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Clients]') AND [c].[name] = N'OtherExpiryDate');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Clients] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [Clients] DROP COLUMN [OtherExpiryDate];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    DECLARE @var2 nvarchar(max);
    SELECT @var2 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Clients]') AND [c].[name] = N'OtherServiceName');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Clients] DROP CONSTRAINT ' + @var2 + ';');
    ALTER TABLE [Clients] DROP COLUMN [OtherServiceName];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213060304_MultipleOtherServices'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213060304_MultipleOtherServices', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213061314_AddClientAccountStatus'
)
BEGIN
    ALTER TABLE [Clients] ADD [AccountStatus] varchar(10) NOT NULL DEFAULT 'Active';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213061314_AddClientAccountStatus'
)
BEGIN
    EXEC(N'ALTER TABLE [Clients] ADD CONSTRAINT [CK_Clients_AccountStatus] CHECK ([AccountStatus] IN (''Active'', ''OnHold'', ''Inactive''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213061314_AddClientAccountStatus'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213061314_AddClientAccountStatus', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213064737_AddEnquiryStatus'
)
BEGIN
    ALTER TABLE [Clients] DROP CONSTRAINT [CK_Clients_AccountStatus];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213064737_AddEnquiryStatus'
)
BEGIN
    EXEC(N'ALTER TABLE [Clients] ADD CONSTRAINT [CK_Clients_AccountStatus] CHECK ([AccountStatus] IN (''Active'', ''OnHold'', ''Inactive'', ''Enquiry''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213064737_AddEnquiryStatus'
)
BEGIN

    ALTER VIEW dbo.vw_ClientServices
    AS
    SELECT  c.Id           AS ClientId,
            c.ClientName,
            c.Area,
            c.PhoneNumber,
            c.EmailAddress,
            c.AccountStatus,
            s.ServiceType,
            CAST(NULL AS INT)           AS OtherServiceId,
            CAST(NULL AS NVARCHAR(100)) AS OtherServiceName,
            s.ExpiryDate
    FROM    dbo.Clients AS c
    CROSS APPLY (VALUES (CAST('CTE'  AS VARCHAR(10)), c.CTEExpiryDate),
                        (CAST('CCA'  AS VARCHAR(10)), c.CCAExpiryDate),
                        (CAST('CGWA' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
    WHERE   c.IsActive = 1
      AND   s.ExpiryDate IS NOT NULL
    UNION ALL
    SELECT  c.Id,
            c.ClientName,
            c.Area,
            c.PhoneNumber,
            c.EmailAddress,
            c.AccountStatus,
            CAST('Other' AS VARCHAR(10)),
            o.Id,
            o.ServiceName,
            o.ExpiryDate
    FROM    dbo.Clients AS c
    JOIN    dbo.ClientOtherServices AS o ON o.ClientId = c.Id
    WHERE   c.IsActive = 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213064737_AddEnquiryStatus'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213064737_AddEnquiryStatus', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE TABLE [Inquiries] (
        [Id] int NOT NULL IDENTITY,
        [ClientName] nvarchar(200) NOT NULL,
        [ContactPerson] nvarchar(100) NULL,
        [Area] nvarchar(100) NOT NULL,
        [PhoneNumber] varchar(10) NOT NULL,
        [EmailAddress] nvarchar(256) NULL,
        [InquiryDate] date NOT NULL,
        [Source] varchar(20) NOT NULL,
        [Status] varchar(20) NOT NULL,
        [OtherServiceDetails] nvarchar(200) NULL,
        [Requirement] nvarchar(2000) NULL,
        [QuotedAmount] decimal(12,2) NULL,
        [NextFollowUpDate] date NULL,
        [ConvertedClientId] int NULL,
        [ConvertedAt] datetime2(0) NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_Inquiries] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Inquiries_Area] CHECK (LEN(TRIM([Area])) > 0),
        CONSTRAINT [CK_Inquiries_ClientName] CHECK (LEN(TRIM([ClientName])) > 0),
        CONSTRAINT [CK_Inquiries_Converted] CHECK (([Status] = 'Converted' AND [ConvertedClientId] IS NOT NULL) OR ([Status] <> 'Converted' AND [ConvertedClientId] IS NULL)),
        CONSTRAINT [CK_Inquiries_EmailAddress] CHECK ([EmailAddress] IS NULL OR [EmailAddress] LIKE N'%_@_%._%'),
        CONSTRAINT [CK_Inquiries_InquiryDate_Range] CHECK ([InquiryDate] BETWEEN '2000-01-01' AND '2099-12-31'),
        CONSTRAINT [CK_Inquiries_NextFollowUpDate_Range] CHECK ([NextFollowUpDate] BETWEEN '2000-01-01' AND '2099-12-31'),
        CONSTRAINT [CK_Inquiries_PhoneNumber] CHECK ([PhoneNumber] LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'),
        CONSTRAINT [CK_Inquiries_QuotedAmount] CHECK ([QuotedAmount] IS NULL OR [QuotedAmount] >= 0),
        CONSTRAINT [CK_Inquiries_Source] CHECK ([Source] IN ('PhoneCall', 'WalkIn', 'Email', 'WhatsApp', 'Reference', 'Website', 'Other')),
        CONSTRAINT [CK_Inquiries_Status] CHECK ([Status] IN ('New', 'FollowUp', 'QuotationSent', 'Confirmed', 'Converted', 'Lost')),
        CONSTRAINT [FK_Inquiries_Clients_ConvertedClientId] FOREIGN KEY ([ConvertedClientId]) REFERENCES [Clients] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE TABLE [InquiryRemarks] (
        [Id] int NOT NULL IDENTITY,
        [InquiryId] int NOT NULL,
        [Remark] nvarchar(1000) NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_InquiryRemarks] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_InquiryRemarks_Remark] CHECK (LEN(TRIM([Remark])) > 0),
        CONSTRAINT [FK_InquiryRemarks_Inquiries] FOREIGN KEY ([InquiryId]) REFERENCES [Inquiries] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE TABLE [InquiryServices] (
        [InquiryId] int NOT NULL,
        [ServiceType] varchar(20) NOT NULL,
        CONSTRAINT [PK_InquiryServices] PRIMARY KEY ([InquiryId], [ServiceType]),
        CONSTRAINT [CK_InquiryServices_ServiceType] CHECK ([ServiceType] IN ('CTE', 'CCA', 'EPR', 'CGWA', 'ECMining', 'ECConstruction', 'ETP', 'STP', 'Other')),
        CONSTRAINT [FK_InquiryServices_Inquiries] FOREIGN KEY ([InquiryId]) REFERENCES [Inquiries] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE INDEX [IX_Inquiries_ClientName] ON [Inquiries] ([ClientName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Inquiries_ConvertedClientId] ON [Inquiries] ([ConvertedClientId]) WHERE [ConvertedClientId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Inquiries_NextFollowUpDate] ON [Inquiries] ([NextFollowUpDate]) WHERE [IsActive] = 1 AND [NextFollowUpDate] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE INDEX [IX_Inquiries_PhoneNumber] ON [Inquiries] ([PhoneNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE INDEX [IX_Inquiries_Status_InquiryDate] ON [Inquiries] ([Status], [InquiryDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE INDEX [IX_InquiryRemarks_InquiryId_CreatedAt] ON [InquiryRemarks] ([InquiryId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    CREATE INDEX [IX_InquiryServices_ServiceType] ON [InquiryServices] ([ServiceType]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215050402_AddInquiries'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215050402_AddInquiries', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215055226_AddInquirySummaryNotificationType'
)
BEGIN
    ALTER TABLE [NotificationLogs] DROP CONSTRAINT [CK_NotificationLogs_NotificationType];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215055226_AddInquirySummaryNotificationType'
)
BEGIN
    EXEC(N'ALTER TABLE [NotificationLogs] ADD CONSTRAINT [CK_NotificationLogs_NotificationType] CHECK ([NotificationType] IN (''Reminder'', ''Test'', ''Manual'', ''InquirySummary''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215055226_AddInquirySummaryNotificationType'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215055226_AddInquirySummaryNotificationType', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216092345_RemoveInquiryQuotedAmount'
)
BEGIN
    ALTER TABLE [Inquiries] DROP CONSTRAINT [CK_Inquiries_QuotedAmount];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216092345_RemoveInquiryQuotedAmount'
)
BEGIN
    DECLARE @var3 nvarchar(max);
    SELECT @var3 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Inquiries]') AND [c].[name] = N'QuotedAmount');
    IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [Inquiries] DROP CONSTRAINT ' + @var3 + ';');
    ALTER TABLE [Inquiries] DROP COLUMN [QuotedAmount];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216092345_RemoveInquiryQuotedAmount'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216092345_RemoveInquiryQuotedAmount', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093227_AddClientGpcbId'
)
BEGIN
    ALTER TABLE [Clients] ADD [GpcbId] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093227_AddClientGpcbId'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216093227_AddClientGpcbId', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218061706_AddInquiryThankYouEmail'
)
BEGIN
    ALTER TABLE [NotificationLogs] DROP CONSTRAINT [CK_NotificationLogs_NotificationType];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218061706_AddInquiryThankYouEmail'
)
BEGIN
    ALTER TABLE [NotificationLogs] ADD [InquiryId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218061706_AddInquiryThankYouEmail'
)
BEGIN
    ALTER TABLE [Inquiries] ADD [ThankYouEmailSentAt] datetime2(0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218061706_AddInquiryThankYouEmail'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_NotificationLogs_InquiryId] ON [NotificationLogs] ([InquiryId]) WHERE [InquiryId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218061706_AddInquiryThankYouEmail'
)
BEGIN
    EXEC(N'ALTER TABLE [NotificationLogs] ADD CONSTRAINT [CK_NotificationLogs_NotificationType] CHECK ([NotificationType] IN (''Reminder'', ''Test'', ''Manual'', ''InquirySummary'', ''InquiryThankYou''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218061706_AddInquiryThankYouEmail'
)
BEGIN
    ALTER TABLE [NotificationLogs] ADD CONSTRAINT [FK_NotificationLogs_Inquiries] FOREIGN KEY ([InquiryId]) REFERENCES [Inquiries] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218061706_AddInquiryThankYouEmail'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261218061706_AddInquiryThankYouEmail', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228053240_AddGreetings'
)
BEGIN
    ALTER TABLE [NotificationLogs] DROP CONSTRAINT [CK_NotificationLogs_NotificationType];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228053240_AddGreetings'
)
BEGIN
    ALTER TABLE [NotificationLogs] ADD [GreetingId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228053240_AddGreetings'
)
BEGIN
    CREATE TABLE [Greetings] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [Subject] nvarchar(200) NOT NULL,
        [Heading] nvarchar(150) NOT NULL,
        [Message] nvarchar(4000) NOT NULL,
        [Theme] varchar(20) NOT NULL,
        [GreetingDate] date NULL,
        [RepeatsYearly] bit NOT NULL,
        [AutoSend] bit NOT NULL,
        [LastAutoSentOn] date NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_Greetings] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Greetings_AutoSend] CHECK ([AutoSend] = 0 OR [GreetingDate] IS NOT NULL),
        CONSTRAINT [CK_Greetings_GreetingDate_Range] CHECK ([GreetingDate] BETWEEN '2000-01-01' AND '2099-12-31'),
        CONSTRAINT [CK_Greetings_Name] CHECK (LEN(TRIM([Name])) > 0),
        CONSTRAINT [CK_Greetings_Theme] CHECK ([Theme] IN ('NewYear', 'Festival', 'Nature', 'Simple'))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228053240_AddGreetings'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_NotificationLogs_GreetingId_CreatedAt] ON [NotificationLogs] ([GreetingId], [CreatedAt]) WHERE [GreetingId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228053240_AddGreetings'
)
BEGIN
    EXEC(N'ALTER TABLE [NotificationLogs] ADD CONSTRAINT [CK_NotificationLogs_NotificationType] CHECK ([NotificationType] IN (''Reminder'', ''Test'', ''Manual'', ''InquirySummary'', ''InquiryThankYou'', ''Greeting''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228053240_AddGreetings'
)
BEGIN
    ALTER TABLE [NotificationLogs] ADD CONSTRAINT [FK_NotificationLogs_Greetings] FOREIGN KEY ([GreetingId]) REFERENCES [Greetings] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228053240_AddGreetings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261228053240_AddGreetings', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230170000_AddAppSecrets'
)
BEGIN
    CREATE TABLE [AppSecrets] (
        [Name] varchar(100) NOT NULL,
        [Value] varchar(500) NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_AppSecrets] PRIMARY KEY ([Name])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230170000_AddAppSecrets'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261230170000_AddAppSecrets', N'10.0.16');
END;

COMMIT;
GO

