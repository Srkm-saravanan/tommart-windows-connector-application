# Thomas Mart — Phase 8C.0 NSSOFT Limitations, Arch Linux & Windows Test Plan

**Development Host:** Arch Linux (no MSSQL, no SQL containers, no Windows VMs, no Wine)  
**Target Verification Host:** Roommate's Windows laptop (isolated/synthetic SQL Express database `THOMAS_TRADERS_TEST`)  
**Production Freeze:** Active — zero connection to production Firebase (`jose-fdb42`), live Render, supermarket SQL Server, or NSSOFT.

---

## 1. NSSOFT Schema Limitations & Mandatory Safeguards

### 1.1 What Is Currently Verified (From `ProductModel.cs` & `DatabaseService.cs`)
- Only **`dbo.Product`** (`58` columns: `12 int`, `10 string`, `21 decimal`, `15 bool`) is known and accessed.
- **Confirmed non-inventory meanings on `dbo.Product`:**
  - `ProMinStock` (`decimal`, `ProductModel.cs:41`): Minimum stock / reorder threshold — **NOT available inventory**.
  - `ProActiveStock` (`bool`, `ProductModel.cs:71`): Boolean availability flag — **NOT stock quantity**.
  - `ProUnitPer`, `ProCases`, `ProBoxQty`, `ProSize` (`decimal`): Packaging/conversion factors — **NOT stock balances**.

### 1.2 What Remains Unknown (Blocked Pending `audit/sql-discovery/` Scripts `01`–`07`)
| Domain | Unknown Details | Covered By Script |
|---|---|---|
| **Inventory / Stock Balance** | Whether NSSOFT stores stock in a balance table (per product or per godown/batch/location), calculates it from transaction ledgers, or updates it via triggers/stored procedures. | `04_INVENTORY_AND_BILLING_DISCOVERY.sql`, `06_TRIGGERS_AND_PROCEDURES.sql` |
| **Physical Billing** | Exact bill header & line-item table names, primary keys, unit conversion multipliers, cancelled-bill flags, and timestamp/sequence columns. | `04_INVENTORY_AND_BILLING_DISCOVERY.sql`, `03_KEYS_AND_RELATIONSHIPS.sql` |
| **Purchases, Returns & Adjustments** | Supplier purchase (GRN), sales return, purchase return, wastage/damage, stock adjustment, and opening-stock tables. | `04_INVENTORY_AND_BILLING_DISCOVERY.sql` |
| **Categories & Master Tables** | Exact tables referenced by `ProGId`, `ProStGrpId`, `ProGrpId`, `ProDeptId`, `ProSecId`, `ProFloorId`, `ProSupId`, `ProUnitId`, `ProTaxGrpId` (and which column NSSOFT UI calls "Category"). | `05_CATEGORY_AND_MASTER_TABLE_DISCOVERY.sql` |
| **Product Identity & Insert Rules** | Whether `dbo.Product.ProId` is `IDENTITY`, sequence-backed, or application-allocated; required `NOT NULL` columns without defaults; `UNIQUE` indexes on `ProBarcode`/`ProCodeStr`; `CHECK` constraints; `dbo.Product` triggers. | `07_PRODUCT_ID_AND_DEFAULTS.sql`, `02_TABLE_COLUMN_SCHEMA.sql` |
| **SQL Server Edition & Change Capture** | SQL Server Express version/build and whether SQL Change Tracking (`CHANGETABLE`) is supported and/or already enabled. | `01_DATABASE_OVERVIEW.sql` |

### 1.3 Non-Negotiable Engineering Safeguards
1. **No hypothetical SQL tables:** Never write queries against guessed table names (e.g., `dbo.Stock`, `dbo.SalesDetail`) before discovery CSVs confirm them.
2. **No blind stock overwrites:** Never push or pull absolute stock snapshot numbers across NSSOFT and Firebase when concurrent sales are possible.
3. **No direct billing-record insertion:** Never insert online orders directly into NSSOFT billing tables unless a verified, owner-approved NSSOFT-safe integration contract exists.
4. **Strict testing classification:** Manual product synchronization tests (syncing `dbo.Product` metadata rows) **must never** be classified or reported as actual NSSOFT billing or inventory verification.

---

## 2. Arch Linux Verification Plan (Zero Windows / MSSQL Tooling)

*Note on local tooling:* `dotnet` is currently not installed on this Arch Linux machine (`which dotnet` returned not found). For Phase 8C.1 implementation/testing, installing the lightweight native Linux `.NET 10 SDK` package (`dotnet-sdk`) runs pure cross-platform C# (`net10.0`) builds and tests without any Windows VM, Wine, or SQL Server container.

### 2.1 Unit & Domain Logic Tests (`Tommart.Sync.Tests`, `net10.0`)
1. **Canonical Hashing (`CalculateProductHash`):**
   - `100m` vs `100.00m` vs `100.000m` -> identical SHA-256 hash.
   - `0m` vs `0.00m` -> identical SHA-256 hash.
   - High-precision decimals (>15–17 digits) -> explicit precision policy verified without `double` mismatch.
   - `null` vs `""` string normalization -> deterministic parity.
   - Culture invariance (`en-US`, `en-IN`, `fr-FR`, `de-DE`).
2. **Confidential Field Segregation & `ProWRate` Fallback Guard:**
   - Assert `ProPurRate`, `ProACost`, `ProSupId`, `ProWRate`, `ProWDiscPer` are **never** emitted into public `products/{id}` payloads.
   - Assert `ProWRate` fallback warning triggers when `ProSRate == 0 && ProWebRate == 0 && ProMRP == 0 && ProWRate > 0`.
3. **Unified Conflict Resolution & Field Ownership:**
   - Verify Manual and Auto sync execute the **exact same** field-ownership and conflict rules.
   - Verify `imageUrls`, `onlineCategoryId`, `description` (when cloud-owned), and `tm_app_*` IDs are preserved across all SQL sync paths.
   - Verify soft deactivation (`ProActive = false`, `isArchivedInPos = true`) replaces all hard-delete paths.
4. **Durable Checkpoint & Outbox Crash Recovery:**
   - Simulate mid-write crash/corrupt JSON -> `.corrupt.<timestamp>` backup created, fail-closed alert raised, baseline NOT silently wiped.
   - Simulate crash after SQL commit / before cloud ACK -> replay produces identical `eventId` (zero duplicate delta).
   - Simulate duplicate event delivery -> `ProcessedEvents` rejects replay cleanly (`alreadyApplied`).
   - Simulate simultaneous sales (`100 - 5 - 3 = 92`) and overnight queue (`-7` cloud + `-1` morning physical -> `92`) using fake SQL + fake Cloud repositories.
5. **Echo Suppression & Concurrency Guards:**
   - Verify writes stamped with `originWriteToken` suppress self-echoes.
   - Verify start/stop state machine prevents overlapping manual + auto sync runs.

### 2.2 Local Shared Backend + Firebase Emulator Integration Tests (Arch Linux)
- Start `otp_server_dev` locally against Firebase Local Emulator Suite (`demo-tommart-dev` on `127.0.0.1:8080` / `9099`).
- Point `Tommart.Sync.Tests` (with `MockSqlProductRepository`) at the local Render connector endpoints:
  - Test catalog sync -> verify `products/{id}` contains zero sensitive fields and `adminProductPrivate/{id}` receives private fields.
  - Test `pendingPosProductCreates` acknowledgment flow (when enabled in emulator).
  - Test `systemHealth/posConnector` heartbeat & `getPosConnectorHealth` response parity.
  - Test retry/outbox recovery when the local `otp_server_dev` process is stopped and restarted mid-sync.

---

## 3. Isolated Windows Verification Plan (Roommate's Windows Laptop)

Executed only after Arch Linux tests pass, using a **sanitized backup (`THOMAS_TRADERS_TEST`)** or **synthetic MSSQL Express database** — **never** the live store database or production Firebase.

### Phase W1 — NSSOFT Read-Only Schema Discovery (Pre-8C.2 Gate)
1. Restore sanitized `THOMAS_TRADERS` backup as `THOMAS_TRADERS_TEST` on roommate's SQL Express instance (or run against authorized isolated DB with a read-only login having `CONNECT` + `VIEW DEFINITION`).
2. Execute `audit/sql-discovery/01` through `07` in SSMS (**Results to Grid → Save As CSV**).
3. Redact `ServerName`/`MachineName` and any local paths; analyze CSVs to lock `ProId` identity rules, `NOT NULL`/FK defaults, category master tables, and actual stock/billing tables.

### Phase W2 — Build, Configuration & WPF Runtime Verification
1. Build `Tommart_windows.sln` (`net10.0-windows`) on Windows (`dotnet build` / Visual Studio).
2. Verify **DPAPI configuration protection** (`ProtectedData.Protect` in `%ProgramData%\ThomasMart\config.json` without printing credentials to logs).
3. Verify **Single-Instance OS Mutex** (`Global\ThomasMartSyncConnector`): launching a second copy shows a friendly warning and exits cleanly.
4. Verify **WPF UI & Lifecycle**:
   - `ProductsWindow` loads cleanly without freezing UI, displays `ProId` under `"ID"`, and labels `ProActiveStock` accurately.
   - `MainWindow` shows real SQL/Backend/Sync health, `SyncStatusWindow` reports live progress, and closing `MainWindow` while Auto Sync is active exits cleanly within 5 seconds (**zero shutdown deadlock**).
   - `ActivityLogsWindow` displays background errors and sync transactions accurately.

### Phase W3 — End-to-End Synthetic SQL ↔ Local Emulator / Staging Test
1. Run connector in **Shadow / Dry-Run Mode** against `THOMAS_TRADERS_TEST` + isolated Firebase Emulator (or dedicated non-prod staging backend): confirm zero spurious decimal hash diffs across the catalog.
2. Enable active sync against `THOMAS_TRADERS_TEST` + staging:
   - Update price/name/active flag in SQL -> verify `products/{id}` updates, `imageUrls` & `onlineCategoryId` remain intact, and `ProPurRate`/`ProACost`/`ProSupId` stay isolated in `adminProductPrivate/{id}`.
   - Disable product in SQL -> verify soft deactivation (`ProActive = false`), **zero** `DELETE` in SQL or Firestore.
   - Disconnect network / kill connector mid-sync -> restore network / relaunch -> verify outbox replays cleanly with zero duplicate mutations.
   - Confirm SQL query overhead and SQL Express CPU/RAM stay lightweight over a sustained 1-hour idle + burst test.
   - *(If NSSOFT application is installed on the isolated test laptop)*: Perform a sample counter bill in NSSOFT against `THOMAS_TRADERS_TEST` and verify NSSOFT completes billing with zero locking errors or constraint failures.
