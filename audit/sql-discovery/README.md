# NSSOFT SQL Schema Discovery Scripts — Execution Guide

These scripts perform **read-only metadata discovery** against the `THOMAS_TRADERS` SQL Server database (ideally against a **sanitized backup copy**, or using a **read-only account** with shop owner authorization).

## Safety Guarantees

All 7 scripts in this directory:
- Execute **only** `SELECT` queries against SQL Server catalog views (`sys.*`, `SERVERPROPERTY`, `DB_NAME`, `OBJECT_DEFINITION`).
- Contain **zero** `INSERT`, `UPDATE`, `DELETE`, `ALTER`, `DROP`, `CREATE`, or `EXEC` statements.
- Contain **zero** credentials, server names, or passwords.
- Do **not** run `SELECT *` on business tables, do **not** read customer PII (names, phones, addresses, payments), and do **not** read billing or sales transaction records.
- Do **not** enable Change Tracking, CDC, or create triggers.
- Use `sys.partitions` for approximate row counts to avoid full-table scans.

---

## Recommended Execution Environment

1. **Preferred (Safest):** Restore a recent `.bak` backup of `THOMAS_TRADERS` onto a local or staging SQL Server Express instance (for example, `THOMAS_TRADERS_AUDIT`) and run the scripts there.
2. **If running on the shop PC:** Obtain explicit owner authorization, connect via **SQL Server Management Studio (SSMS)** using a **read-only login** (never share `sa` credentials in exported artifacts), and ensure **no production billing rush** is active (all queries use `READ UNCOMMITTED` and catalog metadata only).

### Minimum Read-Only SQL Permissions Required

A dedicated read-only login needs only:

```sql
-- Example only (do not run unless creating an audit login as DBA):
-- GRANT CONNECT TO [thomas_audit_ro];
-- GRANT VIEW DEFINITION TO [thomas_audit_ro];
-- (Optional if viewing database-level metadata): GRANT VIEW DATABASE STATE TO [thomas_audit_ro];
```

`db_datareader` is **not** strictly required for catalog queries (`sys.tables`, `sys.columns`, `sys.foreign_keys`), and `GRANT VIEW DEFINITION` allows `OBJECT_DEFINITION()` in `06_TRIGGERS_AND_PROCEDURES.sql` and `07_PRODUCT_ID_AND_DEFAULTS.sql` to return trigger/procedure/constraint definitions instead of `NULL`.

---

## Step-by-Step SSMS Execution Instructions

1. Open **SQL Server Management Studio (SSMS)**.
2. Connect to the target SQL Server instance (prefer the restored audit database).
3. Select the target database (`THOMAS_TRADERS` or `THOMAS_TRADERS_AUDIT`) in the **Available Databases** dropdown.
4. Configure SSMS result output before running:
   - Option A (Recommended): **Query → Results To → Results to Grid** (then right-click each result grid → **Save Results As...** → `.csv`).
   - Option B (Text export): **Query → Results To → Results to File** (`Ctrl+Shift+F`), and under **Tools → Options → Query Results → SQL Server → Results to Text**, set **Maximum number of characters displayed in each column** to `8192` (or use Grid → CSV so `OBJECT_DEFINITION` is not truncated).
   - Note: For `06_TRIGGERS_AND_PROCEDURES.sql`, if a procedure definition is long, **Results to Grid** followed by **Save Results As... (.csv)** or copying XML/text cells preserves long definitions better than Results to Text.
5. Run the scripts in order (`01` through `07`):
   - `01_DATABASE_OVERVIEW.sql` → Save results as `01_overview_*.csv`
   - `02_TABLE_COLUMN_SCHEMA.sql` → Save results as `02_columns_*.csv`
   - `03_KEYS_AND_RELATIONSHIPS.sql` → Save results as `03_keys_*.csv`
   - `04_INVENTORY_AND_BILLING_DISCOVERY.sql` → Save results as `04_inventory_billing_*.csv`
   - `05_CATEGORY_AND_MASTER_TABLE_DISCOVERY.sql` → Save results as `05_categories_masters_*.csv`
   - `06_TRIGGERS_AND_PROCEDURES.sql` → Save results as `06_triggers_procs_*.csv`
   - `07_PRODUCT_ID_AND_DEFAULTS.sql` → Save results as `07_product_defaults_*.csv`

---

## Redaction & Safe Sharing Checklist

Before sharing exported CSV/text results with the engineering team:
1. Check `01_DATABASE_OVERVIEW.sql` result set #1 and redact `ServerName` / `MachineName` if hostnames should remain private.
2. Check `06_TRIGGERS_AND_PROCEDURES.sql` definitions for any hardcoded paths, linked-server names, or legacy credentials and redact them.
3. Confirm no customer/supplier row data was exported (the scripts themselves query metadata only).
4. Do **not** commit exported `.csv` files containing store-specific metadata into public repositories.
