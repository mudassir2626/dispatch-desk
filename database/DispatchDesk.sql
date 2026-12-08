/* =====================================================================================
   Dispatch Desk - SQL Server schema + sample data (OPTION B: database-first setup)

   Use this ONLY if you do not want to run EF Core migrations.
   1. Run this script in SSMS / Azure Data Studio / sqlcmd against your SQL Server.
   2. In backend/src/Dispatch.Api/appsettings.json set  "Database": { "Initialization": "None" }
   3. dotnet run

   The tables match the EF Core code-first model exactly (DispatchDbContext).
   Do NOT mix options: a database created by this script has no __EFMigrationsHistory,
   so "Initialization": "Migrate" would try to create the tables again.
   Promised times are relative to the moment you run the script (SYSUTCDATETIME()).
   ===================================================================================== */

IF DB_ID(N'DispatchDesk') IS NULL
    CREATE DATABASE DispatchDesk;
GO
USE DispatchDesk;
GO

IF OBJECT_ID(N'dbo.DeliveryHistory', N'U') IS NOT NULL DROP TABLE dbo.DeliveryHistory;
IF OBJECT_ID(N'dbo.Deliveries', N'U')      IS NOT NULL DROP TABLE dbo.Deliveries;
IF OBJECT_ID(N'dbo.Drivers', N'U')         IS NOT NULL DROP TABLE dbo.Drivers;
IF OBJECT_ID(N'dbo.Users', N'U')           IS NOT NULL DROP TABLE dbo.Users;
GO

/* ------------------------------------------------------------------ tables */

CREATE TABLE dbo.Users (
    Id    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
    Name  NVARCHAR(100)     NOT NULL,
    Role  NVARCHAR(20)      NOT NULL CONSTRAINT CK_Users_Role CHECK (Role IN (N'Dispatcher', N'Supervisor', N'Support'))
);

CREATE TABLE dbo.Drivers (
    Id                    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Drivers PRIMARY KEY,
    Name                  NVARCHAR(100)     NOT NULL,
    Phone                 NVARCHAR(30)      NULL,
    Availability          NVARCHAR(20)      NOT NULL CONSTRAINT CK_Drivers_Availability CHECK (Availability IN (N'Available', N'Unavailable')),
    AvailabilityChangedAt DATETIME2         NOT NULL,
    Version               INT               NOT NULL CONSTRAINT DF_Drivers_Version DEFAULT (0)   -- optimistic concurrency token
);

CREATE TABLE dbo.Deliveries (
    Id               INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Deliveries PRIMARY KEY,
    Destination      NVARCHAR(200)     NOT NULL,
    PromisedAt       DATETIME2         NOT NULL,                       -- UTC
    Status           NVARCHAR(20)      NOT NULL CONSTRAINT CK_Deliveries_Status CHECK (Status IN (N'Pending', N'Assigned', N'InTransit', N'Delivered')),
    AssignedDriverId INT               NULL CONSTRAINT FK_Deliveries_Drivers_AssignedDriverId REFERENCES dbo.Drivers (Id),
    CreatedAt        DATETIME2         NOT NULL,
    UpdatedAt        DATETIME2         NOT NULL,
    DeliveredAt      DATETIME2         NULL,
    Version          INT               NOT NULL CONSTRAINT DF_Deliveries_Version DEFAULT (0)  -- optimistic concurrency token
);
CREATE INDEX IX_Deliveries_AssignedDriverId  ON dbo.Deliveries (AssignedDriverId);
CREATE INDEX IX_Deliveries_Status_PromisedAt ON dbo.Deliveries (Status, PromisedAt);

/* Append-only timeline per delivery (assignment + status changes). Names are snapshots. */
CREATE TABLE dbo.DeliveryHistory (
    Id                BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DeliveryHistory PRIMARY KEY,
    DeliveryId        INT              NOT NULL CONSTRAINT FK_DeliveryHistory_Deliveries_DeliveryId REFERENCES dbo.Deliveries (Id) ON DELETE CASCADE,
    EventType         NVARCHAR(30)     NOT NULL,   -- Created | Assigned | Reassigned | Unassigned | Handover | StatusChanged
    FromStatus        NVARCHAR(20)     NULL,
    ToStatus          NVARCHAR(20)     NULL,
    FromDriverId      INT              NULL CONSTRAINT FK_DeliveryHistory_Drivers_FromDriverId REFERENCES dbo.Drivers (Id),
    FromDriverName    NVARCHAR(100)    NULL,
    ToDriverId        INT              NULL CONSTRAINT FK_DeliveryHistory_Drivers_ToDriverId REFERENCES dbo.Drivers (Id),
    ToDriverName      NVARCHAR(100)    NULL,
    Reason            NVARCHAR(250)    NULL,
    PerformedByUserId INT              NOT NULL CONSTRAINT FK_DeliveryHistory_Users_PerformedByUserId REFERENCES dbo.Users (Id),
    PerformedByName   NVARCHAR(100)    NOT NULL,
    PerformedByRole   NVARCHAR(20)     NOT NULL,
    OccurredAt        DATETIME2        NOT NULL    -- UTC
);
CREATE INDEX IX_DeliveryHistory_DeliveryId_OccurredAt ON dbo.DeliveryHistory (DeliveryId, OccurredAt);
CREATE INDEX IX_DeliveryHistory_FromDriverId          ON dbo.DeliveryHistory (FromDriverId);
CREATE INDEX IX_DeliveryHistory_ToDriverId            ON dbo.DeliveryHistory (ToDriverId);
CREATE INDEX IX_DeliveryHistory_PerformedByUserId     ON dbo.DeliveryHistory (PerformedByUserId);
GO

/* ------------------------------------------------------------------ sample data (same as DbSeeder.cs) */

DECLARE @now DATETIME2 = SYSUTCDATETIME();

SET IDENTITY_INSERT dbo.Users ON;
INSERT dbo.Users (Id, Name, Role) VALUES
 (1, N'Sara Khan',   N'Dispatcher'),
 (2, N'Hamza Ali',   N'Dispatcher'),
 (3, N'Ahmed Raza',  N'Supervisor'),
 (4, N'Ayesha Noor', N'Support');
SET IDENTITY_INSERT dbo.Users OFF;

SET IDENTITY_INSERT dbo.Drivers ON;
INSERT dbo.Drivers (Id, Name, Phone, Availability, AvailabilityChangedAt, Version) VALUES
 (1, N'Ali Hassan',   N'+92 300 1111111', N'Available',   DATEADD(MINUTE, -300, @now), 2),
 (2, N'Bilal Ahmed',  N'+92 300 2222222', N'Available',   DATEADD(MINUTE, -300, @now), 3),
 (3, N'Sana Iqbal',   N'+92 300 3333333', N'Available',   DATEADD(MINUTE, -300, @now), 1),
 (4, N'Usman Tariq',  N'+92 300 4444444', N'Unavailable', DATEADD(MINUTE,  -15, @now), 2),  -- called in sick after being assigned
 (5, N'Zainab Malik', N'+92 300 5555555', N'Available',   DATEADD(MINUTE, -300, @now), 1),
 (6, N'Fahad Sheikh', N'+92 300 6666666', N'Unavailable', DATEADD(MINUTE, -300, @now), 0);
SET IDENTITY_INSERT dbo.Drivers OFF;

SET IDENTITY_INSERT dbo.Deliveries ON;
INSERT dbo.Deliveries (Id, Destination, PromisedAt, Status, AssignedDriverId, CreatedAt, UpdatedAt, DeliveredAt, Version) VALUES
 (1,  N'House 14, Street 7, F-8/3, Islamabad',      DATEADD(MINUTE,  -20, @now), N'Pending',   NULL, DATEADD(MINUTE, -180, @now), DATEADD(MINUTE, -180, @now), NULL, 0),
 (2,  N'Plot 22, Block 5, Clifton, Karachi',        DATEADD(MINUTE,   -5, @now), N'Assigned',  2,    DATEADD(MINUTE, -200, @now), DATEADD(MINUTE, -150, @now), NULL, 1),
 (3,  N'Office 301, Arfa Tower, Lahore',            DATEADD(MINUTE,   20, @now), N'Pending',   NULL, DATEADD(MINUTE,  -60, @now), DATEADD(MINUTE,  -60, @now), NULL, 0),
 (4,  N'12-B Gulberg III, Lahore',                  DATEADD(MINUTE,   90, @now), N'Assigned',  1,    DATEADD(MINUTE,  -90, @now), DATEADD(MINUTE,  -60, @now), NULL, 1),
 (5,  N'Shop 9, Saddar Bazaar, Rawalpindi',         DATEADD(MINUTE,   60, @now), N'Assigned',  4,    DATEADD(MINUTE, -120, @now), DATEADD(MINUTE,  -90, @now), NULL, 1),
 (6,  N'Flat 5, Bahria Heights, Karachi',           DATEADD(MINUTE,   45, @now), N'InTransit', 3,    DATEADD(MINUTE, -150, @now), DATEADD(MINUTE,  -30, @now), NULL, 2),
 (7,  N'Street 3, DHA Phase 6, Karachi',            DATEADD(MINUTE,   25, @now), N'InTransit', 5,    DATEADD(MINUTE, -160, @now), DATEADD(MINUTE,  -40, @now), NULL, 2),
 (8,  N'House 7, Model Town, Lahore',               DATEADD(MINUTE,  -60, @now), N'Delivered', 1,    DATEADD(MINUTE, -300, @now), DATEADD(MINUTE,  -75, @now), DATEADD(MINUTE, -75, @now),  4),
 (9,  N'Block C, Johar Town, Lahore',               DATEADD(MINUTE, -120, @now), N'Delivered', 2,    DATEADD(MINUTE, -320, @now), DATEADD(MINUTE, -100, @now), DATEADD(MINUTE, -100, @now), 3),
 (10, N'Main Boulevard, Gulshan-e-Iqbal, Karachi',  DATEADD(MINUTE,  180, @now), N'Pending',   NULL, DATEADD(MINUTE,  -20, @now), DATEADD(MINUTE,  -20, @now), NULL, 0);
SET IDENTITY_INSERT dbo.Deliveries OFF;

INSERT dbo.DeliveryHistory (DeliveryId, EventType, FromStatus, ToStatus, FromDriverId, FromDriverName, ToDriverId, ToDriverName, Reason, PerformedByUserId, PerformedByName, PerformedByRole, OccurredAt)
SELECT d.Id, N'Created', NULL, N'Pending', NULL, NULL, NULL, NULL, NULL, 1, N'Sara Khan', N'Dispatcher', d.CreatedAt
FROM dbo.Deliveries d;

INSERT dbo.DeliveryHistory (DeliveryId, EventType, FromStatus, ToStatus, FromDriverId, FromDriverName, ToDriverId, ToDriverName, Reason, PerformedByUserId, PerformedByName, PerformedByRole, OccurredAt) VALUES
 (2, N'Assigned',      N'Pending',   N'Assigned',  NULL, NULL,            2, N'Bilal Ahmed',  NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -150, @now)),
 (4, N'Assigned',      N'Pending',   N'Assigned',  NULL, NULL,            1, N'Ali Hassan',   NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE,  -60, @now)),
 (5, N'Assigned',      N'Pending',   N'Assigned',  NULL, NULL,            4, N'Usman Tariq',  NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE,  -90, @now)),
 (6, N'Assigned',      N'Pending',   N'Assigned',  NULL, NULL,            3, N'Sana Iqbal',   NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -120, @now)),
 (6, N'StatusChanged', N'Assigned',  N'InTransit', 3,    N'Sana Iqbal',   3, N'Sana Iqbal',   NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE,  -30, @now)),
 (7, N'Assigned',      N'Pending',   N'Assigned',  NULL, NULL,            5, N'Zainab Malik', NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -130, @now)),
 (7, N'StatusChanged', N'Assigned',  N'InTransit', 5,    N'Zainab Malik', 5, N'Zainab Malik', NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE,  -40, @now)),
 (8, N'Assigned',      N'Pending',   N'Assigned',  NULL, NULL,            2, N'Bilal Ahmed',  NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -240, @now)),
 (8, N'Reassigned',    N'Assigned',  N'Assigned',  2,    N'Bilal Ahmed',  1, N'Ali Hassan',   N'Bilal''s van broke down', 1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -200, @now)),
 (8, N'StatusChanged', N'Assigned',  N'InTransit', 1,    N'Ali Hassan',   1, N'Ali Hassan',   NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -150, @now)),
 (8, N'StatusChanged', N'InTransit', N'Delivered', 1,    N'Ali Hassan',   1, N'Ali Hassan',   NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE,  -75, @now)),
 (9, N'Assigned',      N'Pending',   N'Assigned',  NULL, NULL,            2, N'Bilal Ahmed',  NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -260, @now)),
 (9, N'StatusChanged', N'Assigned',  N'InTransit', 2,    N'Bilal Ahmed',  2, N'Bilal Ahmed',  NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -180, @now)),
 (9, N'StatusChanged', N'InTransit', N'Delivered', 2,    N'Bilal Ahmed',  2, N'Bilal Ahmed',  NULL,                     1, N'Sara Khan', N'Dispatcher', DATEADD(MINUTE, -100, @now));
GO

/* Quick check */
SELECT d.Id, d.Destination, d.Status, dr.Name AS Driver, dr.Availability, d.PromisedAt, d.Version
FROM dbo.Deliveries d LEFT JOIN dbo.Drivers dr ON dr.Id = d.AssignedDriverId
ORDER BY d.PromisedAt;
GO
