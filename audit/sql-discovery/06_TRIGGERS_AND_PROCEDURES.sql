/* ============================================================================
   06_TRIGGERS_AND_PROCEDURES.sql
   Target: SQL Server (2012+ / Express compatible) — READ-ONLY METADATA ONLY
   Purpose:
     1. Discover all database and table triggers (and whether they are enabled).
     2. Discover stored procedures, functions, and views.
     3. Discover object dependencies referencing dbo.Product or stock/billing.
     4. Retrieve definitions ONLY via OBJECT_DEFINITION() where authorized
        (returns NULL without failing if VIEW DEFINITION is restricted).

   Safety:
     - NEVER executes stored procedures or triggers.
     - Contains ZERO database mutations and ZERO business-table data reads.
   ============================================================================ */

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- ----------------------------------------------------------------------------
-- 1. All Table & Database Triggers
-- Reveals: Whether NSSOFT maintains stock balances or audit logs via
-- SQL triggers when billing, purchase, or product rows change.
-- ----------------------------------------------------------------------------
SELECT
    tr.name                               AS TriggerName,
    tr.parent_class_desc                  AS ParentClass,
    OBJECT_SCHEMA_NAME(tr.parent_id)      AS TargetSchema,
    OBJECT_NAME(tr.parent_id)             AS TargetObject,
    tr.is_disabled                        AS IsDisabled,
    tr.is_instead_of_trigger              AS IsInsteadOfTrigger,
    STUFF((
        SELECT ', ' + te.type_desc
        FROM sys.trigger_events AS te
        WHERE te.object_id = tr.object_id
        ORDER BY te.type
        FOR XML PATH(''), TYPE
    ).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS TriggerEvents,
    tr.create_date                        AS CreateDate,
    tr.modify_date                        AS ModifyDate,
    OBJECT_DEFINITION(tr.object_id)       AS TriggerDefinition
FROM sys.triggers AS tr
WHERE tr.is_ms_shipped = 0
ORDER BY
    TargetSchema,
    TargetObject,
    tr.name;

-- ----------------------------------------------------------------------------
-- 2. Stored Procedures, Functions, and Views (Metadata + Relevant Definitions)
-- Reveals: How NSSOFT reads/writes stock, creates products, or posts bills.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    o.name                                AS ObjectName,
    o.type                                AS ObjectTypeCode,
    o.type_desc                           AS ObjectType,
    o.create_date                         AS CreateDate,
    o.modify_date                         AS ModifyDate,
    LEN(OBJECT_DEFINITION(o.object_id))   AS DefinitionLengthChars
FROM sys.objects AS o
INNER JOIN sys.schemas AS s
    ON o.schema_id = s.schema_id
WHERE o.is_ms_shipped = 0
  AND o.type IN ('P', 'V', 'FN', 'IF', 'TF')
ORDER BY
    o.type_desc,
    s.name,
    o.name;

-- ----------------------------------------------------------------------------
-- 3. Definitions of Procedures / Views / Functions Related to Products, Stock,
--    Billing, Purchases, Returns, or Categories (Where Authorized)
-- Reveals: Exact SQL logic NSSOFT uses to maintain inventory and allocate IDs.
-- Note: OBJECT_DEFINITION() returns NULL if VIEW DEFINITION is not granted.
-- ----------------------------------------------------------------------------
SELECT
    s.name                                AS SchemaName,
    o.name                                AS ObjectName,
    o.type_desc                           AS ObjectType,
    OBJECT_DEFINITION(o.object_id)        AS ObjectDefinition
FROM sys.objects AS o
INNER JOIN sys.schemas AS s
    ON o.schema_id = s.schema_id
WHERE o.is_ms_shipped = 0
  AND o.type IN ('P', 'V', 'FN', 'IF', 'TF')
  AND (
        o.name LIKE '%Product%'
     OR o.name LIKE '%Stock%'
     OR o.name LIKE '%Stk%'
     OR o.name LIKE '%Inv%'
     OR o.name LIKE '%Qty%'
     OR o.name LIKE '%Sale%'
     OR o.name LIKE '%Bill%'
     OR o.name LIKE '%Pur%'
     OR o.name LIKE '%Ret%'
     OR o.name LIKE '%Adj%'
     OR o.name LIKE '%Group%'
     OR o.name LIKE '%Grp%'
     OR o.name LIKE '%Cat%'
     OR o.name LIKE '%Unit%'
     OR o.name LIKE '%Tax%'
     OR OBJECT_DEFINITION(o.object_id) LIKE '%dbo.Product%'
     OR OBJECT_DEFINITION(o.object_id) LIKE '%ProId%'
  )
ORDER BY
    o.type_desc,
    s.name,
    o.name;

-- ----------------------------------------------------------------------------
-- 4. SQL Expression Dependencies Referencing dbo.Product
-- Reveals: Every view, procedure, function, or trigger that depends on
-- dbo.Product (or is referenced by objects touching dbo.Product).
-- ----------------------------------------------------------------------------
SELECT
    OBJECT_SCHEMA_NAME(d.referencing_id)  AS ReferencingSchema,
    OBJECT_NAME(d.referencing_id)         AS ReferencingObject,
    o.type_desc                           AS ReferencingObjectType,
    ISNULL(d.referenced_schema_name, 'dbo') AS ReferencedSchema,
    d.referenced_entity_name              AS ReferencedEntity,
    d.is_caller_dependent                 AS IsCallerDependent
FROM sys.sql_expression_dependencies AS d
INNER JOIN sys.objects AS o
    ON d.referencing_id = o.object_id
WHERE d.referenced_entity_name = 'Product'
   OR o.name LIKE '%Product%'
   OR o.name LIKE '%Stock%'
ORDER BY
    ReferencingObjectType,
    ReferencingSchema,
    ReferencingObject;
