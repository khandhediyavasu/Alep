/* =============================================================================
   Client Service Expiry Reminder System
   01_CreateDatabase.sql  -  creates the database if it does not already exist.

   Run (LocalDB example):
     sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -i Database\Scripts\01_CreateDatabase.sql

   Note: from Phase 2, EF Core migrations can create the database as well.
         Use either these scripts or migrations on a given database, not both.
   ============================================================================= */
USE [master];
GO

IF DB_ID(N'ClientExpiryReminder') IS NULL
BEGIN
    CREATE DATABASE [ClientExpiryReminder];
    PRINT 'Database ClientExpiryReminder created.';
END
ELSE
BEGIN
    PRINT 'Database ClientExpiryReminder already exists - nothing to do.';
END
GO

-- Read-committed snapshot reduces blocking between the dashboard reads
-- and the background reminder job writes.
IF EXISTS (SELECT 1 FROM sys.databases
           WHERE name = N'ClientExpiryReminder' AND is_read_committed_snapshot_on = 0)
BEGIN
    ALTER DATABASE [ClientExpiryReminder] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
    PRINT 'READ_COMMITTED_SNAPSHOT enabled.';
END
GO
