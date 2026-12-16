# Thomas Mart — Phase 8C.1 Data Integrity & Recovery Report

**Date:** 2026-12-16  
**Scope:** Data safety invariants, checkpoint atomicity, decimal normalization, and recovery guarantees implemented in `Tommart.Sync.Core` and `Tommart_windows`.

---

## 1. Destructive Operation Elimination

| Former Risk | Phase 8C.1 Guarantee | Code Enforcement |
|---|---|---|
| `DELETE FROM dbo.Product` when Firestore doc missing | **Eliminated** — `DeleteProductFromSynchronization` removed from `DatabaseService.cs`. Missing cloud docs log `CloudMissingPreservedSql` / `CloudRemovedIgnoredSqlDelete` and leave SQL intact. | `Data/DatabaseService.cs`, `SafeSyncEngine.cs` |
| Firestore `DeleteAsync()` when SQL row missing or doc unreadable | **Eliminated** — `FirestoreCatalogGateway` exposes no delete method. Missing SQL rows trigger `SoftDeactivateProductAsync` (`ProActive=false`, `isActive=false`, `isOrderable=false`, `isArchivedInPos=true`) using `SetOptions.MergeFields`, keeping `imageUrls`, `onlineCategoryId`, and historical orders intact. | `FirestoreCatalogGateway.cs`, `SafeSyncEngine.cs` |
| Blind `INSERT INTO dbo.Product` for `tm_app_*` or unverified docs | **Eliminated** — `UpsertProductFromSynchronization` removed. `ProductIdentityValidator` blocks `PENDING_POS_CREATE`, `tm_app_*`, missing/zero/negative `ProId`, non-numeric IDs, and `docId != ProId`. | `ProductIdentityValidator.cs`, `DatabaseService.cs` |
| Overwriting 57 SQL columns & turning `NULL` FKs to `0` | **Eliminated** — `UpdateSharedProductFieldsAsync` updates only 5 safe display/web columns (`ProName`, `ProLName`, `ProSName`, `ProPrnName`, `ProWebRate`) with explicit `SqlDbType` parameters. | `DatabaseService.cs`, `FieldOwnershipPolicy.cs` |

---

## 2. Canonical Decimal Normalization & Hash Parity

- **Root Defect Fixed:** Previously, SQL `DECIMAL(18,2)` (`100.00m`) formatted as `"100.00"` while Firestore `double`/JSON round-tripping yielded `100m` (`"100"`), breaking hash verification and triggering false conflicts.
- **Fix ([ProductHashCalculator.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/ProductHashCalculator.cs)):**
  - `NormalizeDecimal` rounds to 6 decimal places and divides by `1.0000000000000000000000000000m`, stripping trailing scale zeros (`100.00m == 100m`, `0.00m == 0m`, `1.500m == 1.5m`).
  - `null` and whitespace strings normalize deterministically.
  - All formatting uses `CultureInfo.InvariantCulture`.
  - `FirestoreCatalogGateway.MapSnapshot` reads typed fields directly from `DocumentSnapshot.ToDictionary()` instead of serializing and re-deserializing JSON.

---

## 3. Atomic Checkpoint Persistence & Corrupt-State Recovery

- **Atomic Writes ([AtomicSyncStateStore.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/AtomicSyncStateStore.cs) & [AtomicActivityLogStore.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/AtomicActivityLogStore.cs)):**
  1. Writes JSON to a unique `.tmp` file opened with `FileOptions.WriteThrough` and flushed to disk (`Flush(flushToDisk: true)`).
  2. Atomically swaps onto the target file via `File.Replace` (or `File.Move(..., overwrite: true)` on initial creation).
  3. Incremental polling skips saving `sync_state.json` completely when zero products changed.
- **Corrupt / Empty File Handling:**
  - If `sync_state.json` is empty, malformed JSON, or invalid schema, `AtomicSyncStateStore` copies the corrupt file to `sync_state.json.corrupt.<yyyyMMddHHmmssfff>.json`, sets `SafeRecoveryMode = true`, logs `CorruptCheckpointRecovery`, transitions `LifecycleState` to `SyncLifecycleState.SafeRecovery`, and **performs zero SQL or Firestore writes**.
  - Legacy v1 flat `{ "ProId": "sha256" }` dictionaries are upgraded cleanly in memory without forcing destructive reconciliation.

---

## 4. Consistent Cross-Mode Conflict & Ownership Rules

Both Manual (`RunSynchronizationAsync`) and Auto (`ProcessSqlIncrementalTickAsync`, `ProcessCloudChangesBatchAsync`) call the exact same `FieldOwnershipPolicy.ResolvePair` & `ReconcileMatchingPairAsync`:
- **SQL-owned fields** (`ProId`, codes, HSN, tax/GST, `ProSRate`, `ProMRP`, `ProUnit`, `ProActive`, `ProGrpId`..`ProUnitId`, weigh-scale flags): NSSOFT SQL is always authoritative. Cloud drift on SQL-owned fields restores SQL values cleanly.
- **Confidential fields** (`ProPurRate`, `ProACost`, `ProSupId`, `ProWRate`, `ProWDiscPer`): Never written to public `products/{id}`; projected to `adminProductPrivate/{id}`.
- **Cloud-only fields** (`imageUrls`, `onlineCategoryId`, `isVisibleOnline`, `stock`, `quantityAvailable`, `revision`): Never written, hashed, or overwritten by the connector.
- **Dual-side conflicts:** NSSOFT SQL wins deterministically in both Manual and Auto sync, logged as `ConflictResolved`.
- **NSSOFT Backup Policy:** Old SQL backups must **never** be restored over newer supermarket transactions as a routine recovery strategy.
