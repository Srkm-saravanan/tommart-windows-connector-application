/* ============================================================================
   01_DATABASE_OVERVIEW.sql
   Target: SQL Server (2012+ / Express compatible) — READ-ONLY METADATA ONLY
   Purpose:
     1. Inspect SQL Server version, edition, instance, and collation.
     2. Inspect current database settings, compatibility level, and recovery.
     3. List schemas, user tables (with approximate metadata row counts), and views.
     4. Check whether Change Tracking or Change Data Capture (CDC) is enabled.

   Safety:
     - Contains ZERO INSERT / UPDATE / DELETE / ALTER / DROP / EXEC statements.
     - Reads ONLY SQL Server system catalog views and metadata functions.
     - Uses sys.partitions for approximate row counts (no full-table scans).
   ============================================================================ */

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- ----------------------------------------------------------------------------
-- 1. SQL Server Instance Overview
-- Reveals: Exact SQL Server version/edition (determines supported features
-- such as Change Tracking vs CDC, STRING_AGG, JSON, etc.).
-- ----------------------------------------------------------------------------
SELECT
    SERVERPROPERTY('ServerName')          AS ServerName,
    SERVERPROPERTY('MachineName')         AS MachineName,
    SERVERPROPERTY('InstanceName')        AS InstanceName,
    SERVERPROPERTY('ProductVersion')      AS ProductVersion,
    SERVERPROPERTY('ProductLevel')        AS ProductLevel,
    SERVERPROPERTY('Edition')             AS Edition,
    SERVERPROPERTY('EngineEdition')       AS EngineEdition,
    SERVERPROPERTY('Collation')           AS ServerCollation,
    @@VERSION                             AS FullVersionString;

-- ----------------------------------------------------------------------------
-- 2. Current Database Configuration
-- Reveals: Active database name, compatibility level, recovery model,
-- snapshot isolation, and whether CDC is already enabled at database level.
-- ----------------------------------------------------------------------------
SELECT
    d.database_id                         AS DatabaseId,
    d.name                                AS DatabaseName,
    d.compatibility_level                 AS CompatibilityLevel,
    d.collation_name                      AS CollationName,
    d.recovery_model_desc                 AS RecoveryModel,
    d.state_desc                          AS DatabaseState,
    d.is_read_only                        AS IsReadOnly,
    d.snapshot_isolation_state_desc       AS SnapshotIsolationState,
    d.is_read_committed_snapshot_on       AS IsReadCommittedSnapshotOn,
    d.is_cdc_enabled                      AS IsCdcEnabled,
    d.create_date                         AS CreateDate
FROM sys.databases AS d
WHERE d.database_id = DB_ID();

-- ----------------------------------------------------------------------------
-- 3. Database Schemas
-- Reveals: All user/system schemas and schema owners.
-- ----------------------------------------------------------------------------
SELECT
    s.schema_id                           AS SchemaId,
    s.name                                AS SchemaName,
    USER_NAME(s.principal_id)             AS SchemaOwner
FROM sys.schemas AS s
WHERE s.schema_id < 16384
ORDER BY s.name;

-- ----------------------------------------------------------------------------
-- 4. User Tables and Approximate Row Counts (Metadata Only)
-- Reveals: Every user table in the database, its schema, approximate row count
-- from sys.partitions (no table scan), and whether CDC is enabled on it.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS FullTableName,
    SUM(CASE WHEN p.index_id IN (0, 1) THEN p.rows ELSE 0 END) AS ApproxRowCount,
    COUNT(DISTINCT c.column_id)           AS ColumnCount,
    t.is_tracked_by_cdc                   AS IsTrackedByCdc,
    t.create_date                         AS CreateDate,
    t.modify_date                         AS SchemaModifyDate
FROM sys.tables AS t
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
LEFT JOIN sys.partitions AS p
    ON t.object_id = p.object_id
LEFT JOIN sys.columns AS c
    ON t.object_id = c.object_id
WHERE t.is_ms_shipped = 0
GROUP BY
    s.name,
    t.name,
    t.is_tracked_by_cdc,
    t.create_date,
    t.modify_date
ORDER BY
    ApproxRowCount DESC,
    s.name,
    t.name;

-- ----------------------------------------------------------------------------
-- 5. User Views
-- Reveals: All views in the database (NSSOFT often builds reporting or
-- stock-balance views on top of transaction tables).
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    v.name                                AS ViewName,
    QUOTENAME(s.name) + '.' + QUOTENAME(v.name) AS FullViewName,
    v.create_date                         AS CreateDate,
    v.modify_date                         AS SchemaModifyDate
FROM sys.views AS v
INNER JOIN sys.schemas AS s
    ON v.schema_id = s.schema_id
WHERE v.is_ms_shipped = 0
ORDER BY
    s.name,
    v.name;

-- ----------------------------------------------------------------------------
-- 6. Existing Change Tracking Configuration (Database & Table Level)
-- Reveals: Whether SQL Server Change Tracking is already enabled on the
-- current database or any tables (requires VIEW DEFINITION; returns 0 rows if off).
-- ----------------------------------------------------------------------------
SELECT
    DB_NAME(ctd.database_id)              AS DatabaseName,
    ctd.is_auto_cleanup_on                AS IsAutoCleanupOn,
    ctd.retention_period                  AS RetentionPeriod,
    ctd.retention_period_units_desc       AS RetentionUnits
FROM sys.change_tracking_databases AS ctd
WHERE ctd.database_id = DB_ID();

SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    ctt.is_track_columns_updated_on       AS IsTrackColumnsUpdatedOn,
    ctt.min_valid_version                 AS MinValidVersion,
    ctt.begin_version                     AS BeginVersion,
    ctt.cleanup_version                   AS CleanupVersion
FROM sys.change_tracking_tables AS ctt
INNER JOIN sys.tables AS t
    ON ctt.object_id = t.object_id
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
ORDER BY
    s.name,
    t.name;
