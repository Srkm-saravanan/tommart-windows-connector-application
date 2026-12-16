/* ============================================================================
   07_PRODUCT_ID_AND_DEFAULTS.sql
   Target: SQL Server (2012+ / Express compatible) — READ-ONLY METADATA ONLY
   Purpose:
     1. Determine whether dbo.Product.ProId is an IDENTITY column, backed by
        a SEQUENCE/DEFAULT, or manually allocated by NSSOFT.
     2. Identify all NOT NULL columns without defaults (strictly required
        when inserting a mobile-created product into SQL).
     3. Identify all DEFAULT constraints, CHECK constraints, FOREIGN KEY
        constraints, UNIQUE constraints/indexes (barcodes, codes), and
        triggers attached specifically to dbo.Product.

   Safety:
     - Contains ZERO database mutations and ZERO business-table data reads.
   ============================================================================ */

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- ----------------------------------------------------------------------------
-- 1. ProId Identity & Key Allocation Inspection
-- Reveals: Whether INSERT INTO dbo.Product must omit ProId (IDENTITY) or
-- allocate the next integer ProId safely (non-IDENTITY).
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    c.name                                AS ColumnName,
    tp.name                               AS DataType,
    c.is_nullable                         AS IsNullable,
    c.is_identity                         AS IsIdentity,
    ic.seed_value                         AS IdentitySeed,
    ic.increment_value                    AS IdentityIncrement,
    ic.last_value                         AS IdentityLastValue,
    dc.name                               AS DefaultConstraintName,
    dc.definition                         AS DefaultDefinition,
    CASE
        WHEN EXISTS (
            SELECT 1
            FROM sys.index_columns AS ic2
            INNER JOIN sys.indexes AS i
                ON ic2.object_id = i.object_id
               AND ic2.index_id = i.index_id
            WHERE ic2.object_id = c.object_id
              AND ic2.column_id = c.column_id
              AND i.is_primary_key = 1
        ) THEN 1 ELSE 0
    END                                   AS IsPrimaryKey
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
LEFT JOIN sys.default_constraints AS dc
    ON c.default_object_id = dc.object_id
WHERE s.name = 'dbo'
  AND t.name = 'Product'
  AND (c.name IN ('ProId', 'ProGId', 'ProCodeInt', 'ProCodeStr', 'ProBarcode') OR c.is_identity = 1)
ORDER BY
    c.column_id;

-- ----------------------------------------------------------------------------
-- 2. Required Columns & Default Values on dbo.Product
-- Reveals: Which columns are NOT NULL with NO default (must be provided on
-- INSERT), and which columns rely on SQL DEFAULT constraints.
-- ----------------------------------------------------------------------------
SELECT
    c.column_id                           AS ColumnOrdinal,
    c.name                                AS ColumnName,
    tp.name                               AS DataType,
    c.max_length                          AS MaxLengthBytes,
    c.precision                           AS NumericPrecision,
    c.scale                               AS NumericScale,
    c.is_nullable                         AS IsNullable,
    c.is_identity                         AS IsIdentity,
    c.is_computed                         AS IsComputed,
    dc.name                               AS DefaultConstraintName,
    dc.definition                         AS DefaultDefinition,
    CASE
        WHEN c.is_nullable = 0
         AND c.is_identity = 0
         AND c.is_computed = 0
         AND dc.object_id IS NULL
        THEN 'REQUIRED_ON_INSERT'
        WHEN c.is_identity = 1
        THEN 'SQL_IDENTITY'
        WHEN c.is_computed = 1
        THEN 'SQL_COMPUTED'
        WHEN dc.object_id IS NOT NULL
        THEN 'HAS_DEFAULT'
        ELSE 'OPTIONAL_NULLABLE'
    END                                   AS InsertRequirement
FROM sys.tables AS t
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
INNER JOIN sys.columns AS c
    ON t.object_id = c.object_id
INNER JOIN sys.types AS tp
    ON c.user_type_id = tp.user_type_id
LEFT JOIN sys.default_constraints AS dc
    ON c.default_object_id = dc.object_id
WHERE s.name = 'dbo'
  AND t.name = 'Product'
ORDER BY
    CASE
        WHEN c.is_nullable = 0 AND c.is_identity = 0 AND c.is_computed = 0 AND dc.object_id IS NULL THEN 1
        WHEN c.is_identity = 1 THEN 2
        WHEN dc.object_id IS NOT NULL THEN 3
        ELSE 4
    END,
    c.column_id;

-- ----------------------------------------------------------------------------
-- 3. Foreign Key Constraints Required When Inserting/Updating dbo.Product
-- Reveals: Any parent master rows (tax group, unit, group, department,
-- supplier, etc.) that must already exist before a mobile product INSERT.
-- ----------------------------------------------------------------------------
SELECT
    fk.name                               AS ForeignKeyName,
    pc.name                               AS ProductColumn,
    pc.is_nullable                        AS IsProductColumnNullable,
    rs.name + '.' + rt.name               AS ReferencedTable,
    rc.name                               AS ReferencedColumn,
    fk.is_disabled                        AS IsDisabled
FROM sys.foreign_keys AS fk
INNER JOIN sys.foreign_key_columns AS fkc
    ON fk.object_id = fkc.constraint_object_id
INNER JOIN sys.tables AS pt
    ON fkc.parent_object_id = pt.object_id
INNER JOIN sys.schemas AS ps
    ON pt.schema_id = ps.schema_id
INNER JOIN sys.columns AS pc
    ON fkc.parent_object_id = pc.object_id
   AND fkc.parent_column_id = pc.column_id
INNER JOIN sys.tables AS rt
    ON fkc.referenced_object_id = rt.object_id
INNER JOIN sys.schemas AS rs
    ON rt.schema_id = rs.schema_id
INNER JOIN sys.columns AS rc
    ON fkc.referenced_object_id = rc.object_id
   AND fkc.referenced_column_id = rc.column_id
WHERE ps.name = 'dbo'
  AND pt.name = 'Product'
ORDER BY
    pc.column_id;

-- ----------------------------------------------------------------------------
-- 4. Unique Constraints, Unique Indexes & Check Constraints on dbo.Product
-- Reveals: Uniqueness rules on ProBarcode, ProCodeStr, ProCodeInt, ProName,
-- and any CHECK constraint rules that could reject mobile-created rows.
-- ----------------------------------------------------------------------------
SELECT
    i.name                                AS IndexOrConstraintName,
    i.type_desc                           AS IndexType,
    i.is_primary_key                      AS IsPrimaryKey,
    i.is_unique                           AS IsUnique,
    i.is_unique_constraint                AS IsUniqueConstraint,
    i.has_filter                          AS HasFilter,
    i.filter_definition                   AS FilterDefinition,
    STUFF((
        SELECT ', ' + c.name
        FROM sys.index_columns AS ic
        INNER JOIN sys.columns AS c
            ON ic.object_id = c.object_id
           AND ic.column_id = c.column_id
        WHERE ic.object_id = i.object_id
          AND ic.index_id = i.index_id
          AND ic.is_included_column = 0
        ORDER BY ic.key_ordinal
        FOR XML PATH(''), TYPE
    ).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS KeyColumns
FROM sys.indexes AS i
INNER JOIN sys.tables AS t
    ON i.object_id = t.object_id
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
WHERE s.name = 'dbo'
  AND t.name = 'Product'
  AND i.index_id > 0
ORDER BY
    i.is_primary_key DESC,
    i.is_unique DESC,
    i.name;

SELECT
    cc.name                               AS CheckConstraintName,
    OBJECT_DEFINITION(cc.object_id)       AS CheckDefinition,
    cc.is_disabled                        AS IsDisabled,
    COL_NAME(cc.parent_object_id, cc.parent_column_id) AS ColumnName
FROM sys.check_constraints AS cc
INNER JOIN sys.tables AS t
    ON cc.parent_object_id = t.object_id
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
WHERE s.name = 'dbo'
  AND t.name = 'Product'
ORDER BY
    cc.name;

-- ----------------------------------------------------------------------------
-- 5. Triggers Attached to dbo.Product
-- Reveals: Whether inserting/updating/deleting dbo.Product automatically
-- inserts opening stock, audit rows, or secondary NSSOFT records.
-- ----------------------------------------------------------------------------
SELECT
    tr.name                               AS TriggerName,
    tr.is_disabled                        AS IsDisabled,
    tr.is_instead_of_trigger              AS IsInsteadOfTrigger,
    STUFF((
        SELECT ', ' + te.type_desc
        FROM sys.trigger_events AS te
        WHERE te.object_id = tr.object_id
        ORDER BY te.type
        FOR XML PATH(''), TYPE
    ).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS TriggerEvents,
    OBJECT_DEFINITION(tr.object_id)       AS TriggerDefinition
FROM sys.triggers AS tr
INNER JOIN sys.tables AS t
    ON tr.parent_id = t.object_id
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
WHERE s.name = 'dbo'
  AND t.name = 'Product'
ORDER BY
    tr.name;
