/* ============================================================================
   04_INVENTORY_AND_BILLING_DISCOVERY.sql
   Target: SQL Server (2012+ / Express compatible) — READ-ONLY METADATA ONLY
   Purpose:
     1. Identify candidate tables and views related to stock, quantity,
        inventory balances, sales, billing, purchases, returns, adjustments,
        opening balances, units, and warehouse/location balances.
     2. Identify every table/view containing a candidate product-key column
        (e.g., ProId, ProdId, ItemId, ProCode, Barcode) without assuming names.
     3. Identify foreign-key paths between dbo.Product and transaction/stock
        tables.

   Safety:
     - Contains ZERO database mutations and ZERO business-table data reads.
     - Does NOT extract customer names, phone numbers, addresses, payments,
       or billing transaction rows.
   ============================================================================ */

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- ----------------------------------------------------------------------------
-- 1. Candidate Tables & Views by Name Pattern (with Metadata Row Counts)
-- Reveals: Tables/views likely involved in stock balances, billing headers,
-- billing line items, purchases, returns, adjustments, and opening balances.
-- ----------------------------------------------------------------------------
WITH ObjectRows AS (
    SELECT
        o.object_id,
        s.name AS SchemaName,
        o.name AS ObjectName,
        o.type_desc AS ObjectType,
        SUM(CASE WHEN p.index_id IN (0, 1) THEN p.rows ELSE 0 END) AS ApproxRowCount
    FROM sys.objects AS o
    INNER JOIN sys.schemas AS s
        ON o.schema_id = s.schema_id
    LEFT JOIN sys.partitions AS p
        ON o.object_id = p.object_id
    WHERE o.is_ms_shipped = 0
      AND o.type IN ('U', 'V')
    GROUP BY
        o.object_id,
        s.name,
        o.name,
        o.type_desc
)
SELECT
    SchemaName,
    ObjectName,
    ObjectType,
    ApproxRowCount,
    CASE
        WHEN ObjectName LIKE '%Stock%' OR ObjectName LIKE '%Stk%' OR ObjectName LIKE '%Inv%' OR ObjectName LIKE '%Bal%'
            THEN 'Stock / Inventory'
        WHEN ObjectName LIKE '%Sale%' OR ObjectName LIKE '%Bill%' OR ObjectName LIKE '%Invoice%' OR ObjectName LIKE '%POS%' OR ObjectName LIKE '%Receipt%' OR ObjectName LIKE '%Order%'
            THEN 'Sales / Billing'
        WHEN ObjectName LIKE '%Pur%' OR ObjectName LIKE '%GRN%' OR ObjectName LIKE '%Inward%' OR ObjectName LIKE '%Recv%'
            THEN 'Purchase / Inward'
        WHEN ObjectName LIKE '%Ret%' OR ObjectName LIKE '%Cancel%' OR ObjectName LIKE '%Refund%' OR ObjectName LIKE '%CreditNote%' OR ObjectName LIKE '%DebitNote%'
            THEN 'Returns / Cancellations'
        WHEN ObjectName LIKE '%Adj%' OR ObjectName LIKE '%Wast%' OR ObjectName LIKE '%Damag%' OR ObjectName LIKE '%Issue%' OR ObjectName LIKE '%Transfer%' OR ObjectName LIKE '%Ledger%' OR ObjectName LIKE '%Open%' OR ObjectName LIKE '%Opn%'
            THEN 'Adjustments / Transfers / Opening'
        WHEN ObjectName LIKE '%Godown%' OR ObjectName LIKE '%Ware%' OR ObjectName LIKE '%Loc%' OR ObjectName LIKE '%Branch%' OR ObjectName LIKE '%Store%' OR ObjectName LIKE '%Rack%' OR ObjectName LIKE '%Batch%'
            THEN 'Warehouse / Location / Batch'
        WHEN ObjectName LIKE '%Unit%' OR ObjectName LIKE '%UOM%' OR ObjectName LIKE '%Pack%'
            THEN 'Units / Packaging'
        ELSE 'Other Candidate'
    END AS CandidateDomain
FROM ObjectRows
WHERE ObjectName LIKE '%Stock%'
   OR ObjectName LIKE '%Stk%'
   OR ObjectName LIKE '%Inv%'
   OR ObjectName LIKE '%Bal%'
   OR ObjectName LIKE '%Qty%'
   OR ObjectName LIKE '%Sale%'
   OR ObjectName LIKE '%Bill%'
   OR ObjectName LIKE '%Invoice%'
   OR ObjectName LIKE '%POS%'
   OR ObjectName LIKE '%Receipt%'
   OR ObjectName LIKE '%Order%'
   OR ObjectName LIKE '%Pur%'
   OR ObjectName LIKE '%GRN%'
   OR ObjectName LIKE '%Inward%'
   OR ObjectName LIKE '%Recv%'
   OR ObjectName LIKE '%Ret%'
   OR ObjectName LIKE '%Cancel%'
   OR ObjectName LIKE '%Refund%'
   OR ObjectName LIKE '%Adj%'
   OR ObjectName LIKE '%Wast%'
   OR ObjectName LIKE '%Damag%'
   OR ObjectName LIKE '%Issue%'
   OR ObjectName LIKE '%Transfer%'
   OR ObjectName LIKE '%Ledger%'
   OR ObjectName LIKE '%Open%'
   OR ObjectName LIKE '%Opn%'
   OR ObjectName LIKE '%Godown%'
   OR ObjectName LIKE '%Ware%'
   OR ObjectName LIKE '%Loc%'
   OR ObjectName LIKE '%Branch%'
   OR ObjectName LIKE '%Store%'
   OR ObjectName LIKE '%Batch%'
   OR ObjectName LIKE '%Unit%'
   OR ObjectName LIKE '%UOM%'
   OR ObjectName LIKE '%Trn%'
   OR ObjectName LIKE '%Trans%'
ORDER BY
    CandidateDomain,
    ApproxRowCount DESC,
    SchemaName,
    ObjectName;

-- ----------------------------------------------------------------------------
-- 2. Tables and Views Referencing a Product Identifier Column
-- Reveals: Every table/view that links to products via ProId (or similar
-- product ID column names), even when Foreign Keys are not enforced.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    o.name                                AS ObjectName,
    o.type_desc                           AS ObjectType,
    c.name                                AS MatchingColumnName,
    tp.name                               AS DataType,
    c.precision                           AS NumericPrecision,
    c.scale                               AS NumericScale,
    c.is_nullable                         AS IsNullable,
    ISNULL((
        SELECT SUM(CASE WHEN p.index_id IN (0, 1) THEN p.rows ELSE 0 END)
        FROM sys.partitions AS p
        WHERE p.object_id = o.object_id
    ), 0)                                 AS ApproxRowCount
FROM sys.objects AS o
INNER JOIN sys.schemas AS s
    ON o.schema_id = s.schema_id
INNER JOIN sys.columns AS c
    ON o.object_id = c.object_id
INNER JOIN sys.types AS tp
    ON c.user_type_id = tp.user_type_id
WHERE o.is_ms_shipped = 0
  AND o.type IN ('U', 'V')
  AND (
        c.name LIKE '%ProId%'
     OR c.name LIKE '%ProdId%'
     OR c.name LIKE '%ProductId%'
     OR c.name LIKE '%PrId%'
     OR c.name LIKE '%ItemId%'
     OR c.name LIKE '%ProCode%'
  )
ORDER BY
    ApproxRowCount DESC,
    s.name,
    o.name,
    c.column_id;

-- ----------------------------------------------------------------------------
-- 3. Candidate Stock, Quantity, Balance, Date, and Warehouse Columns
-- Reveals: Exact column names used by NSSOFT to store quantities, stock
-- balances, opening/closing stock, godown/location IDs, and bill/purchase dates.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    o.name                                AS ObjectName,
    o.type_desc                           AS ObjectType,
    c.name                                AS ColumnName,
    tp.name                               AS DataType,
    c.precision                           AS NumericPrecision,
    c.scale                               AS NumericScale,
    c.is_nullable                         AS IsNullable,
    c.is_computed                         AS IsComputed
FROM sys.objects AS o
INNER JOIN sys.schemas AS s
    ON o.schema_id = s.schema_id
INNER JOIN sys.columns AS c
    ON o.object_id = c.object_id
INNER JOIN sys.types AS tp
    ON c.user_type_id = tp.user_type_id
WHERE o.is_ms_shipped = 0
  AND o.type IN ('U', 'V')
  AND (
        c.name LIKE '%Qty%'
     OR c.name LIKE '%Quant%'
     OR c.name LIKE '%Stock%'
     OR c.name LIKE '%Stk%'
     OR c.name LIKE '%Bal%'
     OR c.name LIKE '%OnHand%'
     OR c.name LIKE '%Avail%'
     OR c.name LIKE '%Open%'
     OR c.name LIKE '%Opn%'
     OR c.name LIKE '%Clos%'
     OR c.name LIKE '%Godown%'
     OR c.name LIKE '%Ware%'
     OR c.name LIKE '%LocId%'
     OR c.name LIKE '%BranchId%'
     OR c.name LIKE '%StoreId%'
     OR c.name LIKE '%Batch%'
     OR c.name LIKE '%Unit%'
     OR c.name LIKE '%Free%'
     OR c.name LIKE '%Wast%'
     OR c.name LIKE '%Ret%'
     OR c.name LIKE '%Adj%'
     OR c.name LIKE '%BillNo%'
     OR c.name LIKE '%BillDate%'
     OR c.name LIKE '%InvNo%'
     OR c.name LIKE '%InvDate%'
  )
ORDER BY
    s.name,
    o.name,
    c.column_id;

-- ----------------------------------------------------------------------------
-- 4. Enforced Foreign Keys Connecting dbo.Product to Any Other Table
-- Reveals: Explicit FK relationships involving dbo.Product (if declared).
-- ----------------------------------------------------------------------------
SELECT
    fk.name                               AS ForeignKeyName,
    ps.name + '.' + pt.name               AS ChildTable,
    pc.name                               AS ChildColumn,
    rs.name + '.' + rt.name               AS ParentTable,
    rc.name                               AS ParentColumn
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
    ChildTable,
    fk.name;
