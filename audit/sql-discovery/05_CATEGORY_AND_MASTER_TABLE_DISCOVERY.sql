/* ============================================================================
   05_CATEGORY_AND_MASTER_TABLE_DISCOVERY.sql
   Target: SQL Server (2012+ / Express compatible) — READ-ONLY METADATA ONLY
   Purpose:
     1. Inspect declared Foreign Keys for dbo.Product group/master columns:
        ProGId, ProStGrpId, ProGrpId, ProDeptId, ProSecId, ProFloorId,
        ProSupId, ProUnitId, ProTaxGrpId.
     2. Discover candidate master tables and columns for categories, product
        groups, stock groups, departments, sections, floors, suppliers, units,
        and tax groups via catalog metadata.
     3. Note: Avoids extracting supplier PII (phone/address/bank details) —
        returns schema/column metadata only.

   Safety:
     - Contains ZERO database mutations and ZERO business-table data reads.
   ============================================================================ */

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- ----------------------------------------------------------------------------
-- 1. Declared Foreign Keys on dbo.Product Master-Reference Columns
-- Reveals: Any enforced FK targets for the 9 known integer reference columns.
-- ----------------------------------------------------------------------------
SELECT
    pc.name                               AS ProductColumn,
    fk.name                               AS ForeignKeyName,
    rs.name + '.' + rt.name               AS ReferencedMasterTable,
    rc.name                               AS ReferencedKeyColumn,
    fk.delete_referential_action_desc     AS OnDeleteAction,
    fk.is_disabled                        AS IsDisabled
FROM sys.columns AS pc
INNER JOIN sys.tables AS pt
    ON pc.object_id = pt.object_id
INNER JOIN sys.schemas AS ps
    ON pt.schema_id = ps.schema_id
LEFT JOIN sys.foreign_key_columns AS fkc
    ON pc.object_id = fkc.parent_object_id
   AND pc.column_id = fkc.parent_column_id
LEFT JOIN sys.foreign_keys AS fk
    ON fkc.constraint_object_id = fk.object_id
LEFT JOIN sys.tables AS rt
    ON fkc.referenced_object_id = rt.object_id
LEFT JOIN sys.schemas AS rs
    ON rt.schema_id = rs.schema_id
LEFT JOIN sys.columns AS rc
    ON fkc.referenced_object_id = rc.object_id
   AND fkc.referenced_column_id = rc.column_id
WHERE ps.name = 'dbo'
  AND pt.name = 'Product'
  AND pc.name IN (
      'ProGId',
      'ProStGrpId',
      'ProGrpId',
      'ProDeptId',
      'ProSecId',
      'ProFloorId',
      'ProSupId',
      'ProUnitId',
      'ProTaxGrpId'
  )
ORDER BY
    pc.column_id;

-- ----------------------------------------------------------------------------
-- 2. Candidate Category, Group, Department, Section, Floor, Supplier, Unit,
--    and Tax Master Tables
-- Reveals: Tables matching NSSOFT naming conventions when FKs are omitted.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    ISNULL((
        SELECT SUM(CASE WHEN p.index_id IN (0, 1) THEN p.rows ELSE 0 END)
        FROM sys.partitions AS p
        WHERE p.object_id = t.object_id
    ), 0)                                 AS ApproxRowCount,
    STUFF((
        SELECT ', ' + c.name + ' (' + tp.name + ')'
        FROM sys.columns AS c
        INNER JOIN sys.types AS tp
            ON c.user_type_id = tp.user_type_id
        WHERE c.object_id = t.object_id
          -- Exclude obvious PII columns from even schema-summary noise if desired,
          -- though column names themselves are metadata.
        ORDER BY c.column_id
        FOR XML PATH(''), TYPE
    ).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS ColumnsSummary
FROM sys.tables AS t
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
WHERE t.is_ms_shipped = 0
  AND (
        t.name LIKE '%Group%'
     OR t.name LIKE '%Grp%'
     OR t.name LIKE '%StGrp%'
     OR t.name LIKE '%StockGroup%'
     OR t.name LIKE '%Cat%'
     OR t.name LIKE '%Dept%'
     OR t.name LIKE '%Department%'
     OR t.name LIKE '%Sec%'
     OR t.name LIKE '%Section%'
     OR t.name LIKE '%Floor%'
     OR t.name LIKE '%Sup%'
     OR t.name LIKE '%Vendor%'
     OR t.name LIKE '%Party%'
     OR t.name LIKE '%Unit%'
     OR t.name LIKE '%UOM%'
     OR t.name LIKE '%Tax%'
     OR t.name LIKE '%GST%'
     OR t.name LIKE '%Brand%'
     OR t.name LIKE '%Company%'
     OR t.name LIKE '%Comp%'
     OR t.name LIKE '%Master%'
  )
ORDER BY
    s.name,
    t.name;

-- ----------------------------------------------------------------------------
-- 3. Column-Level Key Matching for the 9 dbo.Product Master IDs
-- Reveals: Tables whose Primary Key or ID column matches NSSOFT prefix
-- patterns (GId, StGrpId, GrpId, DeptId, SecId, FloorId, SupId, UnitId, TaxGrpId).
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    t.name                                AS TableName,
    c.name                                AS CandidateKeyColumn,
    tp.name                               AS DataType,
    c.is_identity                         AS IsIdentity,
    CASE
        WHEN EXISTS (
            SELECT 1
            FROM sys.index_columns AS ic
            INNER JOIN sys.indexes AS i
                ON ic.object_id = i.object_id
               AND ic.index_id = i.index_id
            WHERE ic.object_id = c.object_id
              AND ic.column_id = c.column_id
              AND i.is_primary_key = 1
        ) THEN 1 ELSE 0
    END                                   AS IsPrimaryKeyColumn
FROM sys.tables AS t
INNER JOIN sys.schemas AS s
    ON t.schema_id = s.schema_id
INNER JOIN sys.columns AS c
    ON t.object_id = c.object_id
INNER JOIN sys.types AS tp
    ON c.user_type_id = tp.user_type_id
WHERE t.is_ms_shipped = 0
  AND NOT (s.name = 'dbo' AND t.name = 'Product')
  AND (
        c.name LIKE '%GId'
     OR c.name LIKE '%StGrpId%'
     OR c.name LIKE '%GrpId%'
     OR c.name LIKE '%GroupId%'
     OR c.name LIKE '%DeptId%'
     OR c.name LIKE '%SecId%'
     OR c.name LIKE '%FloorId%'
     OR c.name LIKE '%SupId%'
     OR c.name LIKE '%SupplierId%'
     OR c.name LIKE '%UnitId%'
     OR c.name LIKE '%TaxGrpId%'
     OR c.name LIKE '%TaxId%'
     OR c.name LIKE '%CatId%'
     OR c.name LIKE '%CategoryId%'
  )
ORDER BY
    IsPrimaryKeyColumn DESC,
    s.name,
    t.name,
    c.column_id;
