# Thomas Mart — Connector Stabilization & Remediation Plan

**Target Codebase:** `Tommart_windows` (`net10.0-windows` WPF Connector)  
**Scope:** Engineering remediation roadmap derived from verified source inspection. **No source files were modified in Phase 3C.1.** Implementation begins only after report review and SQL schema discovery (`audit/sql-discovery/`).

---

## 1. Prioritized Confirmed Defects

| Priority | Defect | Source Location | Impact |
|---|---|---|---|
| **P0** | **No inventory / stock quantity synchronization** | `ProductModel.cs`, `DatabaseService.cs`, `SynchronizationService.cs` | Physical and online sales do not update stock; overselling occurs whenever both channels sell. |
| **P0** | **`decimal` scale & JSON round-trip hash mismatch** | `SynchronizationService.cs:873-878, 896-914, 940-943` | `100.00m` (SQL) vs `100m` (Firestore round-trip) fails `WriteSingleProductAsync` verification (`line 848`) and causes false conflict loops. |
| **P0** | **Destructive hard deletes & silent unreadable-doc deletion** | `DatabaseService.cs:1112-1130`, `SynchronizationService.cs:175, 203-219, 422, 747-754` | SQL or Firestore `DeleteAsync()` destroys cloud-only `imageUrls` and historical references; unreadable Firestore docs are deleted silently (`line 205`), and missing `sync_state.json` allows Firestore `Removed` events to delete SQL rows (`line 747`). |
| **P0** | **Inconsistent conflict resolution across sync modes** | `SynchronizationService.cs:151-166` vs `533-551, 646-664, 789-814` | Manual sync picks **SQL Server** on conflict/missing baseline; Auto Sync picks **Firestore**. |
| **P0** | **Unsafe mobile product `INSERT` & `ProId = 0` collision** | `DatabaseService.cs:1062-1105`, `SynchronizationService.cs:896-919` | `UpsertProductFromSynchronization` inserts explicit `ProId` (fails if SQL `IDENTITY`), ignores `document.Id` (`ParseId` unused), and collides/overwrites `ProId = 0` when missing. |
| **P0** | **Hardcoded SQL `sa` credentials & broad Firestore service account** | `DatabaseService.cs:16-21`, `FirebaseService.cs:24-107`, `Tommart_windows.csproj:66-72` | Compiled `sa` password and `TrustServerCertificate=True`; shop PC holds project-wide Firebase admin credentials; `ProPurRate`/`ProACost`/`ProSupId` written to `products`. |
| **P1** | **Non-atomic checkpoint writes & silent wipe on corrupt JSON** | `SyncStateStore.cs:36-59`, `ActivityLogService.cs:93-111`, `SynchronizationService.cs:667` | Mid-write crash corrupts `sync_state.json`; `LoadProductHashes` returns `{}` silently, wiping baselines; `ProcessSqlChangesAsync` rewrites the file every 2s even with 0 changes. |
| **P1** | **Silent Auto Sync background errors & shutdown deadlock** | `MainWindow.xaml.cs:570-581, 690-707`, `SyncStatusWindow.xaml.cs` | `AutoSyncStatusChanged` discards its `message` argument and uses synchronous `Dispatcher.Invoke`; `async void OnClosed` can deadlock on close; errors never reach `activity_logs.json`. |
| **P1** | **No listener reconnect, unbounded `_ =` tasks, start race** | `SynchronizationService.cs:264-296, 675-729` | Dropped `FirestoreChangeListener` never recovers; rapid snapshots queue unbounded `_ = HandleFirestoreChangesAsync` tasks; `StartAutoSyncAsync` lacks a start guard lock. |
| **P1** | **High SQL & Firestore read amplification** | `SynchronizationService.cs:76, 240, 353, 840`, `DatabaseService.cs:1053, 1069` | Full 58-col SQL scan every 2s + full scan on every Firestore batch + full scan inside `GetProductById` per insert; 2–3× full Firestore collection reads + per-doc verify reads. |
| **P2** | **Dead code, misleading counters, & `NULL` -> `0` FK risk** | `DatabaseService.cs:733-968, 989-1151`, `SynchronizationResult.cs:31,38`, `ProductChangeModel.cs` | `UpdateProduct` turns SQL `NULL` FKs into `0`; `ProductsUpdatedFromFirestore` / `ProductsConflicts` never incremented; `SyncStatusWindow` progress methods unused; `MainWindow.xaml` displays static placeholder health labels. |

---

## 2. Targeted Fixes & Architecture Stabilization

### 2.1 Canonical Hashing & Serialization (Immediate Phase 1 Fix)
- **Normalize decimals before hashing:** Strip trailing scale (`decimalValue / 1.000000000000000000000000000000000m` or format with fixed canonical representation after normalizing scale) so `100m == 100.00m`.
- **Eliminate `JsonSerializer` round-trip in `TryConvertFirestoreProduct`:** Map `DocumentSnapshot` fields explicitly using Firestore's typed getters (`TryGetValue<double>`, `TryGetValue<long>`, `TryGetValue<bool>`, `TryGetValue<string>`) with strict validation rather than `JsonSerializer.Serialize(document.ToDictionary())`.
- **Echo suppression:** Store a connector-generated `syncOriginToken` / `lastWriteId` + `revision` on writes and skip echoed `Listen` events matching the connector's own write token (still verifying via hash/revision).
- **Remove redundant verification reads:** Remove the per-document `GetSnapshotAsync()` in `WriteSingleProductAsync` (`line 840`) and the second full-collection `GetSnapshotAsync()` in `SynchronizeAllAsync` (`line 240`). Batch initial/bulk Firestore writes via `WriteBatch` (up to 500 ops/batch, or 200–400 ops to stay under transaction payload limits).

### 2.2 Unified Conflict Resolution & Field Ownership
Replace mode-dependent conflict winners (`SQL` in Manual vs `Firestore` in Auto) with a single deterministic rule enforced across `SynchronizeAllAsync`, `ProcessSqlChangesAsync`, and `ProcessFirestoreChangeAsync`:
- **SQL-owned structural/accounting fields** (`ProId`, `ProCodeInt`, `ProCodeStr`, `ProHSN`, tax slabs, cost fields `ProPurRate`/`ProACost`, `ProWeighScale`, `ProQtyDecimal`): SQL Server is always authoritative.
- **Shared catalog fields** (`ProName`, `ProLName`, `ProSRate`, `ProMRP`, `ProWebRate`, `ProActive`, `ProBarcode`, category/unit mapping): governed by field-level merge (`SetOptions.MergeFields` / column-scoped `UPDATE`) + monotonic `revision` and `lastUpdatedBy`. If both sides change offline, apply an owner-approved policy (e.g., `ProWebRate`/`ProActive` favor Thomas Mart Admin; `ProSRate`/`ProMRP` favor NSSOFT POS—or newest verified server timestamp with explicit conflict log).
- **Cloud-only fields** (`imageUrls`, `imageUrl`, `description`, `searchKeywords`): never written to SQL, never hashed, and never deleted by SQL sync.
- **Hard-delete prohibition:** Remove `DeleteAsync()` and `DELETE FROM dbo.Product` from automated sync. Missing/deactivated SQL products set `{ ProActive: false, isArchivedInPos: true, posStatus: "archived" }`. Unreadable Firestore docs are logged as errors and quarantined—**never silently deleted**.

### 2.3 Atomic Checkpoint Persistence & Durable Ledger
- **Immediate JSON hardening:** Write `sync_state.json` and `activity_logs.json` to `<file>.tmp`, flush to disk (`FileStream(..., FileOptions.WriteThrough)`), and atomically replace via `File.Replace` / `File.Move(..., overwrite: true)`. On corrupt JSON, rename to `.corrupt.<timestamp>` and raise a visible operator alert instead of silently returning `{}`. Only save `sync_state.json` when hashes actually changed.
- **Target durable state:** Move checkpoints, processed-event IDs, and outbox queue out of `%LOCALAPPDATA%` JSON into `%ProgramData%\ThomasMart\` SQLite (or a dedicated SQL Server schema/table such as `dbo.ThomasMartSyncState` / `dbo.ThomasMartProcessedEvents` if owner-approved after NSSOFT schema discovery).
- **Cross-system atomicity:** A local JSON/SQLite checkpoint alone **cannot** guarantee exactly-once processing across SQL Server and Firebase. On SQL Server, stock updates and `ProcessedEvents(EventId)` insertion must commit in the **same SQL transaction** (`SqlTransaction`), while Firestore/Render backend transactions enforce idempotency on cloud writes via `eventId` / `transactionId`.

### 2.4 Error Reporting, Concurrency & Lifecycle
- Fix `MainWindow.SynchronizationService_AutoSyncStatusChanged` (`line 570`) to:
  1. Display and persist the `message` parameter (`ActivityLogService.Add(..., "Error", ...)` + status banner/counter in UI).
  2. Use `Dispatcher.BeginInvoke` (async) instead of synchronous `Dispatcher.Invoke` to eliminate close-time deadlock.
- Replace `async void OnClosed` with `Closing` cancellation + bounded graceful drain (`StopAutoSyncAsync().WaitAsync(TimeSpan.FromSeconds(5))`).
- Guard `StartAutoSyncAsync` / `RunSynchronizationAsync` / `StopAutoSyncAsync` with an explicit state machine (`Stopped`, `Starting`, `Running`, `Stopping`, `Faulted`) and disable conflicting UI controls (`SyncNow` vs `AutoSyncToggle`).
- Pass `CancellationToken` to `_syncLock.WaitAsync(token)`, SQL commands, and Firestore calls.
- Coalesce `FirestoreChangeListener` callbacks (single worker queue / channel instead of `_ = HandleFirestoreChangesAsync(snapshot)`) and add exponential-backoff reconnect for both SQL and Firestore listeners, including a `Faulted` listener restart loop.
- Replace `GetProductById` full-table scan (`DatabaseService.cs:1051-1055`) with a parameterized `WHERE ProId = @ProId` query, and replace `GetProductsForSynchronization()` polling with SQL Change Tracking (`CHANGETABLE`) or timestamp/version watermarks once SQL Server edition & NSSOFT schema are verified.

### 2.5 Synchronization Correctness & Recovery Policies

| Scenario | Required Behavior |
|---|---|
| **SQL 100 & Firebase 100; simultaneous physical `-5` & online `-3`** | Never overwrite stock by snapshot. Apply two distinct signed delta events: POS bill `-5` (`100 -> 95`) and online order `-3` (`95 -> 92` locally, `100 -> 97 -> 92` in cloud). Final balance = **92** on both sides. |
| **Connector closed overnight with online orders (`-7`); morning physical billing (`-1`) starts before sync** | Online orders sit in durable cloud `inventoryEvents` / outbox (`-7`). Morning physical sale applies `-1` in SQL (`100 -> 99`). When connector starts, it processes the `-7` online delta (`99 -> 92`) and pushes the `-1` physical delta (`93 -> 92`). Final balance = **92**. |
| **Duplicate event delivery (listener replay or retry)** | SQL checks `ProcessedEvents(EventId)` inside the same SQL transaction as the stock update; duplicate `EventId` is a no-op returning `alreadyApplied`. Cloud backend checks `eventId` idempotency key before mutating `stock`. |
| **Crash after SQL update, before cloud ack** | SQL transaction committed both stock change and local outbox/watermark; on restart, connector reads un-acked outbox/watermark and replays the cloud delta with the same deterministic `eventId` (idempotent). |
| **Crash after Firestore update, before local ack** | Local checkpoint was not advanced; on restart, connector re-reads pending cloud event, checks SQL `ProcessedEvents` (if not present, applies SQL update; if present, advances ack cleanly). |
| **Internet loss / SQL failure / Firestore listener failure** | Connector switches `connectorHealth` to `degraded`/`offline` locally, queues local deltas in durable outbox, retries with exponential backoff + jitter, and recreates `FirestoreChangeListener` on fault. |
| **Multiple connector instances** | Acquire a machine-wide OS named mutex (`Global\ThomasMartSyncConnector`) + a Firestore/backend connector lease (`connectorId`, `leaseExpiresAt`) so two shop PCs/instances cannot run simultaneously. |
| **Conflicting metadata edits** | Field-ownership matrix + per-field/revision check; unresolvable conflicts on shared fields follow deterministic owner-approved rule and log to `Conflict` audit trail. |
| **Out-of-order events** | Inventory deltas are commutative additions (`stock += delta`) keyed by `eventId`; metadata updates carry monotonic `revision` / `effectiveAt` so stale revisions are ignored (`if incoming.revision <= current.revision skip`). |
| **Missing or corrupt checkpoints** | Halt auto-mutation for ambiguous conflicts, rename corrupt file, rebuild baseline via dry-run/reconciliation using server-side `_syncHash`/`revision` and `ProcessedEvents` rather than blindly overwriting Firestore or SQL. |
| **Offline Ordering Policy (Anti-Overselling)** | **Eventual sync alone cannot prevent overselling** while the connector is offline or polling. Require a connector heartbeat (`health/connector.lastHeartbeatAt`). If heartbeat age exceeds threshold (e.g. `> 60–120s`), either: (a) enforce an owner-approved **reserved safety buffer** (`onlineAvailable = max(0, stock - offlineBufferQty)`), or (b) temporarily pause checkout/require store confirmation for low-stock items (`stock <= lowStockThreshold`). |

---

## 3. Credential Protection & Integration Boundary

1. **Immediate Local Protection (Phase 1):**
   - Remove hardcoded `Server`, `Database`, `User Id=sa`, and password from [DatabaseService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Data/DatabaseService.cs#L16-L21).
   - Store connection settings in external config (`%ProgramData%\ThomasMart\config.json`), encrypting the SQL password with Windows **DPAPI** (`ProtectedData.Protect(..., DataProtectionScope.LocalMachine)`).
   - Create a dedicated least-privilege SQL Server login (granted `SELECT`/`INSERT`/`UPDATE` only on `dbo.Product` and verified inventory/sync tables—never `sa` and never `DELETE` on `dbo.Product`).
   - Stop trusting arbitrary SQL certs (`TrustServerCertificate=True`) unless using a local/self-signed SQL Express cert explicitly pinned or `Encrypt=Optional`/`TrustServerCertificate` scoped strictly to loopback `localhost\SQLEXPRESS`.
   - Use explicit `SqlDbType` parameters instead of `AddWithValue` to avoid SQL plan-cache bloat.
2. **Firebase Credential Boundary Assessment:**
   - Currently, `Firebase/serviceAccount.json` grants **broad Firebase Admin / Firestore project privileges** directly on the shop Windows PC.
   - **Recommended Target Architecture:** Route connector cloud operations through **dedicated authenticated connector endpoints on the shared Render backend (`otp_server`)** (using a short-lived/scoped connector API credential or workload token) rather than distributing broad Firestore admin service-account keys to store PCs. The Render backend already owns trusted order/inventory transactions, idempotency, and FCM/validation logic, making it the natural single enforcement point for stock invariants and financial-field isolation. (Interim fallback if direct Firestore remains during migration: scope a dedicated GCP IAM custom role to only the required collections.)

---

## 4. Incremental Worker Extraction & Performance Plan

1. **Zero-UI Engine Separation:** `SynchronizationService`, `DatabaseService`, `FirebaseService`, `SyncStateStore`, and `ActivityLogService` have **zero WPF UI dependencies**. Move them into a shared `Tommart.Sync.Core` class library.
2. **Incremental Hosting Path:**
   - *Step A:* Keep the existing WPF application (`MainWindow`, `ProductsWindow`, `ActivityLogsWindow`) referencing `Tommart.Sync.Core` via `IHostedService` / `ISyncCoordinator`, surfacing real `SyncState`/`LastSyncAt`/errors on the Dashboard instead of static XAML text.
   - *Step B:* Move `%LOCALAPPDATA%\ThomasMart\` paths to `%ProgramData%\ThomasMart\` so a future Windows Service (`LocalSystem` / `NetworkService`) and the WPF/tray UI share the exact same state and logs.
   - *Step C (Future):* Host `Tommart.Sync.Core` in a `.NET 10` Windows Service (`Microsoft.Extensions.Hosting.WindowsServices`) with automatic crash recovery and let the WPF app act as a lightweight status/admin monitor over local IPC (named pipes/HTTP localhost).

---

## 5. Testing & Rollback Strategy

### Isolated Testing (Zero Production Touch)
- **SQL Sandbox:** Restore a sanitized backup of `THOMAS_TRADERS` to a staging SQL Express instance (`THOMAS_TRADERS_TEST`), verifying NSSOFT itself continues billing cleanly against it.
- **Firebase Sandbox:** Use Firebase Local Emulator Suite or a dedicated staging Firebase project + staging Render `otp_server`.
- **Automated Test Suite (`Tommart.Sync.Tests`):**
  1. Unit tests for `CalculateProductHash` (`100m` vs `100.00m`, scale normalization, >16-digit decimals, `null` vs `""`, culture independence).
  2. Conflict matrix & field-ownership tests (Manual vs Auto consistency).
  3. Atomic checkpoint & corrupt-file recovery tests.
  4. Concurrency & chaos tests (`100 - 5 - 3 = 92`, overnight `-7` + morning `-1 = 92`, crash mid-batch, duplicate events, listener drop/reconnect).
  5. NSSOFT compatibility smoke tests on `THOMAS_TRADERS_TEST`.

### Rollback Plan
1. Take full backup of `THOMAS_TRADERS` + Firestore `products` export + `%LOCALAPPDATA%\ThomasMart\sync_state.json` before any rollout.
2. Deploy stabilized connector first in **Shadow / Dry-Run Mode** (logs proposed diffs without mutating SQL or Firestore) to verify zero spurious hash mismatches across the full catalog.
3. Retain the v1.0.0 binary package; if regression occurs, stop the connector, toggle cloud maintenance/offline buffer flag in `otp_server`/Firestore, restore pre-migration checkpoint/backup if required, and re-enable the prior binary.
