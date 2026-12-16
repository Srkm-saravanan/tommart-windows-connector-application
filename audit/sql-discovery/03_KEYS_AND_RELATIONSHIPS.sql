/* ============================================================================
   03_KEYS_AND_RELATIONSHIPS.sql
   Target: SQL Server (2012+ / Express compatible) — READ-ONLY METADATA ONLY
   Purpose:
     1. Discover all Primary Keys and Unique Constraints.
     2. Discover all Foreign Key relationships across the database.
     3. Discover all Indexes (with key columns and included columns).
     4. Specifically isolate relationships involving dbo.Product and
        Product ID generation mechanisms (IDENTITY, SEQUENCE, DEFAULT).

   Safety:
     - Contains ZERO database mutations and ZERO business-table data reads.
     - Uses FOR XML PATH for SQL Server 2012+ compatibility (no STRING_AGG).
   ============================================================================ */

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- ----------------------------------------------------------------------------
-- 1. Primary Keys and Unique Constraints
-- Reveals: How every table identifies rows and enforces uniqueness.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    kc.name                               AS ConstraintName,
    kc.type_desc                          AS ConstraintType,
    i.type_desc                           AS IndexType,
    STUFF((
        SELECT ', ' + c.name + CASE WHEN ic.is_descending_key = 1 THEN ' DESC' ELSE '' END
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
FROM sys.key_constraints AS kc
INNER JOIN sys.tables AS t
    ON kc.parent_object_id = t.object_id
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
INNER JOIN sys.indexes AS i
    ON kc.parent_object_id = i.object_id
   AND kc.unique_index_id = i.index_id
WHERE t.is_ms_shipped = 0
ORDER BY
    s.name,
    t.name,
    kc.type_desc;

-- ----------------------------------------------------------------------------
-- 2. All Foreign Key Relationships
-- Reveals: Referential integrity links between products, groups, billing,
-- purchases, stock, suppliers, tax slabs, and units.
-- ----------------------------------------------------------------------------
SELECT
    fk.name                               AS ForeignKeyName,
    ps.name + '.' + pt.name               AS ChildTable,
    pc.name                               AS ChildColumn,
    rs.name + '.' + rt.name               AS ReferencedParentTable,
    rc.name                               AS ReferencedParentColumn,
    fk.delete_referential_action_desc     AS OnDeleteAction,
    fk.update_referential_action_desc     AS OnUpdateAction,
    fk.is_disabled                        AS IsDisabled,
    fk.is_not_trusted                     AS IsNotTrusted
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
ORDER BY
    ChildTable,
    fk.name,
    fkc.constraint_column_id;

-- ----------------------------------------------------------------------------
-- 3. Relationships Specifically Involving dbo.Product
-- Reveals: Which tables reference dbo.Product (e.g. stock, billing, purchase)
-- and which master tables dbo.Product itself references.
-- ----------------------------------------------------------------------------
SELECT
    CASE
        WHEN pt.name = 'Product' AND ps.name = 'dbo' THEN 'OUTGOING (dbo.Product -> Parent)'
        ELSE 'INCOMING (Child -> dbo.Product)'
    END                                   AS RelationshipDirection,
    fk.name                               AS ForeignKeyName,
    ps.name + '.' + pt.name               AS ChildTable,
    pc.name                               AS ChildColumn,
    rs.name + '.' + rt.name               AS ReferencedParentTable,
    rc.name                               AS ReferencedParentColumn,
    fk.delete_referential_action_desc     AS OnDeleteAction,
    fk.update_referential_action_desc     AS OnUpdateAction,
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
WHERE (ps.name = 'dbo' AND pt.name = 'Product')
   OR (rs.name = 'dbo' AND rt.name = 'Product')
ORDER BY
    RelationshipDirection,
    fk.name;

-- ----------------------------------------------------------------------------
-- 4. Indexes (Primary, Unique, and Non-Unique)
-- Reveals: Unique constraints (such as barcodes/product codes), lookup
-- indexes, and filtered indexes across user tables.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    i.name                                AS IndexName,
    i.type_desc                           AS IndexType,
    i.is_primary_key                      AS IsPrimaryKey,
    i.is_unique                           AS IsUnique,
    i.is_unique_constraint                AS IsUniqueConstraint,
    i.has_filter                          AS HasFilter,
    i.filter_definition                   AS FilterDefinition,
    STUFF((
        SELECT ', ' + c.name + CASE WHEN ic.is_descending_key = 1 THEN ' DESC' ELSE '' END
        FROM sys.index_columns AS ic
        INNER JOIN sys.columns AS c
            ON ic.object_id = c.object_id
           AND ic.column_id = c.column_id
        WHERE ic.object_id = i.object_id
          AND ic.index_id = i.index_id
          AND ic.is_included_column = 0
        ORDER BY ic.key_ordinal
        FOR XML PATH(''), TYPE
    ).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS KeyColumns,
    STUFF((
        SELECT ', ' + c.name
        FROM sys.index_columns AS ic
        INNER JOIN sys.columns AS c
            ON ic.object_id = c.object_id
           AND ic.column_id = c.column_id
        WHERE ic.object_id = i.object_id
          AND ic.index_id = i.index_id
          AND ic.is_included_column = 1
        ORDER BY ic.index_column_id
        FOR XML PATH(''), TYPE
    ).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS IncludedColumns
FROM sys.indexes AS i
INNER JOIN sys.tables AS t
    ON i.object_id = t.object_id
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
WHERE t.is_ms_shipped = 0
  AND i.index_id > 0
ORDER BY
    s.name,
    t.name,
    i.is_primary_key DESC,
    i.is_unique DESC,
    i.name;

-- ----------------------------------------------------------------------------
-- 5. Identity Columns & Database Sequences (ID Generation Mechanisms)
-- Reveals: Whether ProId or other keys use SQL IDENTITY or SEQUENCE objects.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    ic.name                               AS ColumnName,
    tp.name                               AS DataType,
    ic.seed_value                         AS SeedValue,
    ic.increment_value                    AS IncrementValue,
    ic.last_value                         AS LastValue
FROM sys.identity_columns AS ic
INNER JOIN sys.tables AS t
    ON ic.object_id = t.object_id
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
INNER JOIN sys.types AS tp
    ON ic.user_type_id = tp.user_type_id
WHERE t.is_ms_shipped = 0
ORDER BY
    s.name,
    t.name,
    ic.column_id;

SELECT
    s.name                                AS SchemaName,
    seq.name                              AS SequenceName,
    tp.name                               AS DataType,
    seq.start_value                       AS StartValue,
    seq.increment                         AS IncrementBy,
    seq.current_value                     AS CurrentValue,
    seq.is_cycling                        AS IsCycling
FROM sys.sequences AS seq
INNER JOIN sys.schemas AS s
    ON seq.schema_id = s.schema_id
ORDER BY
    s.name,
    seq.name;
