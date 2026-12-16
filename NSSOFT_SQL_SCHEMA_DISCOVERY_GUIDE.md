# NSSOFT SQL Server Schema Discovery Guide (`THOMAS_TRADERS`)

**Purpose:** Safely discover the complete NSSOFT database schema in `THOMAS_TRADERS` (inventory balances, billing headers/lines, purchases, returns, categories/groups, suppliers, units, tax slabs, triggers, stored procedures, and `dbo.Product` constraints) using **read-only metadata queries** before writing Phase 3C.2/Phase 4 synchronization code.

---

## 1. Known SQL Schema Information (Source-Verified)

From [Data/DatabaseService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Data/DatabaseService.cs) and [Models/ProductModel.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Models/ProductModel.cs), the connector currently accesses **only one table**: `dbo.Product`.

### Known Columns on `dbo.Product` (58 Columns, Source-Derived C# Types)

*Note: Exact SQL DDL types (`INT` vs `BIGINT`, `DECIMAL(18,2)` vs `MONEY`, `NVARCHAR(n)` vs `VARCHAR(n)`), `IDENTITY`, `NULL`ability, `DEFAULT`s, `UNIQUE` constraints, and Foreign Keys are **unverified** until the discovery scripts are run.*

| Domain | SQL Columns (`dbo.Product`) | Inferred C# Type (`ProductModel`) | Notes |
|---|---|---|---|
| **Identity & Codes** | `ProId`, `ProGId`, `ProCodeInt` | `int` | `ProId` is used as `WHERE ProId = @ProId` and `ORDER BY ProId`. |
| **Names & Codes** | `ProCodeStr`, `ProName`, `ProLName`, `ProPrnName`, `ProSName`, `ProHSN`, `ProBarcode`, `ProIngrediants`, `ProDesignNo` | `string` | `GetString` maps `DBNull` -> `""`. |
| **Master / Group IDs** | `ProStGrpId`, `ProGrpId`, `ProDeptId`, `ProTaxGrpId`, `ProFloorId`, `ProSupId`, `ProSecId`, `ProUnitId` | `int` | Numeric foreign-key candidates; master tables unknown. |
| **Units & Packaging** | `ProUnit` (`string`), `ProUnitPer`, `ProCases`, `ProSize`, `ProBoxQty` | `string`, `decimal` | Packaging/conversion factors, **not** inventory stock. |
| **Stock Flags / Threshold** | `ProActiveStock` (`bool`), `ProMinStock` (`decimal`), `ProQtyDecimal` (`int`), `ProWeighScale` (`bool`) | `bool`, `decimal`, `int` | `ProActiveStock` is a boolean flag; `ProMinStock` is a reorder threshold. |
| **Prices & Costs** | `ProMRP`, `ProPurRate`, `ProWRate`, `ProSRate`, `ProCuRate`, `ProACost`, `ProWebRate`, `ProSLess` | `decimal` | `ProPurRate` and `ProACost` are purchase/cost fields. |
| **Discounts & Taxes** | `ProWDiscPer`, `ProSDiscPer`, `ProCuDiscPer`, `ProTax`, `ProCGSTPer`, `ProSGSTPer`, `ProIGSTPer`, `ProCess` | `decimal` | Tax slabs and percentages. |
| **Behavior Flags** | `ProActive`, `ProAllowMeter`, `ProAllowBrand`, `ProAllowPattern`, `ProAllowStyle`, `ProAllowSize`, `ProAllowColor`, `ProAllowFromToSize`, `ProIsParentStGrp`, `ProAllowDisc`, `ProIsPack`, `ProIsToken`, `ProIsCalcGiftVoucher` | `bool` | 15 boolean flags total (including `ProWeighScale`, `ProActiveStock`). |

---

## 2. Missing Schema Information Blocking Full Integration

1. **Inventory / Stock Balance Storage:** Does NSSOFT maintain a current stock balance table (e.g., per product or per godown/location), compute stock dynamically from transaction ledgers, or update balances via triggers/stored procedures?
2. **Physical Billing Tables:** What are the exact bill header and bill line-item tables, cancel/return flags, unit multipliers, and date/bill-number keys?
3. **Purchase, Return, Adjustment & Opening Stock Tables:** How does NSSOFT record supplier purchases (GRN), sales returns, purchase returns, wastage/damage, stock adjustments, and fiscal-year opening balances?
4. **Category & Master Tables:** Which tables correspond to `ProGId`, `ProStGrpId`, `ProGrpId`, `ProDeptId`, `ProSecId`, `ProFloorId`, `ProSupId`, `ProUnitId`, and `ProTaxGrpId`? Which field does NSSOFT UI treat as the storefront "Category"?
5. **Product Creation Constraints (`dbo.Product`):** Is `ProId` an `IDENTITY` column or software-allocated (`MAX(ProId)+1` or counter table)? Which columns are `NOT NULL` without defaults? Are `ProBarcode`, `ProCodeStr`, or `ProCodeInt` `UNIQUE`? Do triggers fire on `dbo.Product` `INSERT`/`UPDATE`/`DELETE`?
6. **Existing Change Capture:** Are SQL Server Change Tracking or CDC already enabled, and what SQL Server edition/version is installed on `OBITOPC\SQLEXPRESS`?

---

## 3. Generated Read-Only SQL Discovery Scripts

All scripts are stored in [audit/sql-discovery/](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/README.md) and are strictly **read-only metadata queries**:

| Script | What It Discovers |
|---|---|
| [01_DATABASE_OVERVIEW.sql](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/01_DATABASE_OVERVIEW.sql) | SQL Server version/edition, current DB compatibility level & settings, schemas, user tables with approximate `sys.partitions` row counts, views, and existing Change Tracking/CDC status. |
| [02_TABLE_COLUMN_SCHEMA.sql](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/02_TABLE_COLUMN_SCHEMA.sql) | Exact data types, precision/scale, nullability, `IDENTITY` metadata, computed columns, and `DEFAULT` constraints for `dbo.Product` and all user tables. |
| [03_KEYS_AND_RELATIONSHIPS.sql](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/03_KEYS_AND_RELATIONSHIPS.sql) | Primary keys, foreign keys, unique constraints, indexes (with key & included columns), `dbo.Product` relationships, identity columns, and sequences. |
| [04_INVENTORY_AND_BILLING_DISCOVERY.sql](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/04_INVENTORY_AND_BILLING_DISCOVERY.sql) | Metadata-pattern discovery for stock, quantity, balance, sales/billing, purchases, returns, adjustments, opening balances, godowns/locations, and tables carrying `ProId`/product keys. |
| [05_CATEGORY_AND_MASTER_TABLE_DISCOVERY.sql](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/05_CATEGORY_AND_MASTER_TABLE_DISCOVERY.sql) | Declared FKs and candidate master tables/columns for `ProGId`, `ProStGrpId`, `ProGrpId`, `ProDeptId`, `ProSecId`, `ProFloorId`, `ProSupId`, `ProUnitId`, and `ProTaxGrpId`. |
| [06_TRIGGERS_AND_PROCEDURES.sql](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/06_TRIGGERS_AND_PROCEDURES.sql) | Triggers, stored procedures, functions, views, `sys.sql_expression_dependencies` referencing `dbo.Product`, and authorized `OBJECT_DEFINITION()` text for inventory/billing objects. |
| [07_PRODUCT_ID_AND_DEFAULTS.sql](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/07_PRODUCT_ID_AND_DEFAULTS.sql) | Whether `ProId` is `IDENTITY`, all `REQUIRED_ON_INSERT` columns, default values, FKs, unique barcode/code indexes, check constraints, and triggers on `dbo.Product`. |

---

## 4. SSMS Execution, Permissions & Safe Export Instructions

Full instructions are provided in [audit/sql-discovery/README.md](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/audit/sql-discovery/README.md). Summary:

1. **Preferred Target:** Run against a restored backup (`THOMAS_TRADERS_AUDIT`) rather than the live billing machine, or obtain shop owner authorization and use a **read-only login** with `CONNECT` and `VIEW DEFINITION` permissions (`VIEW DEFINITION` is needed for `OBJECT_DEFINITION()` in scripts `06` and `07`).
2. **SSMS Output:** Use **Query → Results To → Results to Grid**, then right-click each result grid → **Save Results As... (`.csv`)** so long trigger/procedure definitions are not truncated.
3. **Zero Mutation & Zero PII:** All 7 scripts contain only catalog `SELECT` queries (`sys.*`) with `READ UNCOMMITTED`, zero `INSERT`/`UPDATE`/`DELETE`/`ALTER`/`DROP`/`EXEC`, and extract zero customer, supplier, payment, or bill row data.
4. **Redaction Before Sharing:** Redact `ServerName`/`MachineName` from `01` and any hardcoded local paths/secrets found in `06` procedure definitions before sharing CSV outputs. Do not commit exported CSVs to version control.
