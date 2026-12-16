/* ============================================================================
   02_TABLE_COLUMN_SCHEMA.sql
   Target: SQL Server (2012+ / Express compatible) — READ-ONLY METADATA ONLY
   Purpose:
     1. Inspect exact column schema for dbo.Product (or any *Product* table).
     2. Inspect all user tables and columns across the database:
        data type, max length, precision, scale, nullability, identity,
        computed columns, and default constraints.

   Safety:
     - Contains ZERO database mutations and ZERO business-table data reads.
   ============================================================================ */

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- ----------------------------------------------------------------------------
-- 1. Exact Column Schema for dbo.Product (and any table matching %Product%)
-- Reveals: Real SQL types, decimal precision/scale, nullability, identity,
-- computed columns, and default constraints for all Product columns.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    c.column_id                           AS ColumnOrdinal,
    c.name                                AS ColumnName,
    tp.name                               AS DataType,
    CASE
        WHEN tp.name IN ('nvarchar', 'nchar') THEN
            tp.name + '(' + CASE WHEN c.max_length = -1 THEN 'MAX' ELSE CAST(c.max_length / 2 AS VARCHAR(10)) END + ')'
        WHEN tp.name IN ('varchar', 'char', 'varbinary', 'binary') THEN
            tp.name + '(' + CASE WHEN c.max_length = -1 THEN 'MAX' ELSE CAST(c.max_length AS VARCHAR(10)) END + ')'
        WHEN tp.name IN ('decimal', 'numeric') THEN
            tp.name + '(' + CAST(c.precision AS VARCHAR(10)) + ',' + CAST(c.scale AS VARCHAR(10)) + ')'
        ELSE tp.name
    END                                   AS FormattedSqlType,
    c.max_length                          AS MaxLengthBytes,
    c.precision                           AS NumericPrecision,
    c.scale                               AS NumericScale,
    c.is_nullable                         AS IsNullable,
    c.is_identity                         AS IsIdentity,
    ic.seed_value                         AS IdentitySeed,
    ic.increment_value                    AS IdentityIncrement,
    ic.last_value                         AS IdentityLastValue,
    c.is_computed                         AS IsComputed,
    cc.definition                         AS ComputedDefinition,
    cc.is_persisted                       AS IsComputedPersisted,
    dc.name                               AS DefaultConstraintName,
    dc.definition                         AS DefaultDefinition
FROM sys.tables AS t
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
INNER JOIN sys.columns AS c
    ON t.object_id = c.object_id
INNER JOIN sys.types AS tp
    ON c.user_type_id = tp.user_type_id
LEFT JOIN sys.identity_columns AS ic
    ON c.object_id = ic.object_id
   AND c.column_id = ic.column_id
LEFT JOIN sys.computed_columns AS cc
    ON c.object_id = cc.object_id
   AND c.column_id = cc.column_id
LEFT JOIN sys.default_constraints AS dc
    ON c.default_object_id = dc.object_id
WHERE t.is_ms_shipped = 0
  AND (t.name = 'Product' OR t.name LIKE '%Product%')
ORDER BY
    s.name,
    t.name,
    c.column_id;

-- ----------------------------------------------------------------------------
-- 2. Full Table & Column Catalog Across All User Tables
-- Reveals: Complete column inventory, data types, identity columns,
-- computed columns, and default constraints across the entire database.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    c.column_id                           AS ColumnOrdinal,
    c.name                                AS ColumnName,
    tp.name                               AS DataType,
    CASE
        WHEN tp.name IN ('nvarchar', 'nchar') THEN
            tp.name + '(' + CASE WHEN c.max_length = -1 THEN 'MAX' ELSE CAST(c.max_length / 2 AS VARCHAR(10)) END + ')'
        WHEN tp.name IN ('varchar', 'char', 'varbinary', 'binary') THEN
            tp.name + '(' + CASE WHEN c.max_length = -1 THEN 'MAX' ELSE CAST(c.max_length AS VARCHAR(10)) END + ')'
        WHEN tp.name IN ('decimal', 'numeric') THEN
            tp.name + '(' + CAST(c.precision AS VARCHAR(10)) + ',' + CAST(c.scale AS VARCHAR(10)) + ')'
        ELSE tp.name
    END                                   AS FormattedSqlType,
    c.precision                           AS NumericPrecision,
    c.scale                               AS NumericScale,
    c.is_nullable                         AS IsNullable,
    c.is_identity                         AS IsIdentity,
    c.is_computed                         AS IsComputed,
    cc.definition                         AS ComputedDefinition,
    dc.name                               AS DefaultConstraintName,
    dc.definition                         AS DefaultDefinition
FROM sys.tables AS t
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
INNER JOIN sys.columns AS c
    ON t.object_id = c.object_id
INNER JOIN sys.types AS tp
    ON c.user_type_id = tp.user_type_id
LEFT JOIN sys.computed_columns AS cc
    ON c.object_id = cc.object_id
   AND c.column_id = cc.column_id
LEFT JOIN sys.default_constraints AS dc
    ON c.default_object_id = dc.object_id
WHERE t.is_ms_shipped = 0
ORDER BY
    s.name,
    t.name,
    c.column_id;
