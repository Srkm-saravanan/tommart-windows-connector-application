# Thomas Mart — Phase 8C.1 Connector Safety Implementation Report

**Date:** 2026-12-16  
**Branch:** `integration/phase-8c0`  
**Architecture Approved:** Approach B (Incremental stabilization with `Tommart.Sync.Core`, preserved WPF UI, and future scoped Render backend integration).  
**Operational Context:** Developers in Chennai; supermarket in Panagudi. NSSOFT physical counter billing remains 100% independent of connector availability.

---

## 1. Summary of Implemented Safety Foundation

Phase 8C.1 implemented **only** the safety foundation inside [tommart-windows-connector-application](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application) without modifying Android, iOS, `otp_server_dev`, production Firebase, live Render, or live SQL Server:

1. **Extracted Platform-Independent Core (`src/Tommart.Sync.Core`):**
   - [Tommart.Sync.Core.csproj](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Tommart.Sync.Core.csproj) targets `net10.0` with zero WPF dependencies, allowing full unit testing on Arch Linux.
   - Preserved existing `Tommart_windows.Models` and `Tommart_windows.Services` contracts (`ProductModel`, `ActivityLogModel`, `SyncResult`, `SynchronizationResult`, `SynchronizationService`, `SyncStateStore`, `ActivityLogService`, `DatabaseService`).
2. **Removed Automated Hard Deletes:**
   - Removed `DeleteProductFromSynchronization` (`DELETE FROM dbo.Product`) from [DatabaseService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Data/DatabaseService.cs) and removed all `DeleteAsync()` calls from cloud sync ([FirestoreCatalogGateway.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Firebase/FirestoreCatalogGateway.cs) & [SafeSyncEngine.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/SafeSyncEngine.cs)).
   - Missing SQL products now trigger non-destructive **soft deactivation** (`ProActive = false`, `isActive = false`, `isOrderable = false`, `isArchivedInPos = true`) preserving `imageUrls`, `onlineCategoryId`, and historical order links.
   - Disappeared Firestore documents (both full-sweep and `Removed` listener events) preserve the NSSOFT SQL row and log `CloudMissingPreservedSql` / `CloudRemovedIgnoredSqlDelete`.
3. **Blocked Unsafe Mobile Inserts & Invalid `ProId` Values:**
   - Removed `UpsertProductFromSynchronization` (`INSERT INTO dbo.Product`) and blind 57-column `UpdateProduct` from [DatabaseService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Data/DatabaseService.cs).
   - Added [ProductIdentityValidator.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/ProductIdentityValidator.cs): blocks `PENDING_POS_CREATE` / `tm_app_*`, rejects `ProId <= 0`, rejects non-numeric doc IDs, rejects mismatched `docId != ProId`, and quarantines malformed cloud documents without deleting or overwriting them.
   - Replaced `GetProductById`'s full-table scan with a parameterized `WHERE ProId = @ProId` query (`SqlDbType.Int`).
4. **Explicit Execution Modes & Safety Gates:**
   - Added `SyncExecutionMode` (`DryRun`, `Development`, `FutureProduction`) in [SyncExecutionMode.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Models/SyncExecutionMode.cs) and defense-in-depth `DryRunGuardedSqlRepository` / `DryRunGuardedCloudGateway` wrappers in [ISyncAbstractions.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/ISyncAbstractions.cs).
   - [MainWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml.cs) initializes `SynchronizationService` in `SyncExecutionMode.DryRun` by default (zero SQL or cloud writes).
   - `FutureProduction`, `InventoryAndBillingSyncEnabled`, and `MobileProductCreationToPosEnabled` are fail-closed in Phase 8C.1.
5. **Deterministic Field Ownership & Confidential Field Isolation:**
   - [FieldOwnershipPolicy.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/FieldOwnershipPolicy.cs) strips `ProPurRate`, `ProACost`, `ProSupId`, `ProWRate`, and `ProWDiscPer` from public `products/{id}` payloads, routing them to `adminProductPrivate/{id}` and flagging `RequiresSellingPriceBackfill` if `ProWRate > 0` is the only positive rate.
   - Separates NSSOFT `ProActive` from cloud `isVisibleOnline` (never overwrites `isVisibleOnline`, `imageUrls`, `onlineCategoryId`, `stock`, or `revision`).
   - Cloud-to-SQL updates are restricted to 5 safe display/web columns (`ProName`, `ProLName`, `ProSName`, `ProPrnName`, `ProWebRate`) using explicit `SqlDbType` parameters.
6. **Concurrency, Cancellation, Shutdown & UI Safety:**
   - Added [SingleInstanceGuard.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/SingleInstanceGuard.cs) (`Global\ThomasMartSyncConnector` OS mutex).
   - Fixed `MainWindow.xaml.cs` `AutoSyncStatusChanged` (`Dispatcher.BeginInvoke`, surfaces error/recovery states), added `OnClosing` bounded 5-second drain (eliminating shutdown deadlock), blocked overlapping `SyncNow` while Auto Sync is active, fixed `ProductsWindow.xaml` `"ID"` binding (`ProGId` -> `ProId`), and set `CopyToPublishDirectory=Never` on `serviceAccount.json` in [Tommart_windows.csproj](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Tommart_windows.csproj).

---

## 2. Modified & Created Files

| File | Change | Purpose |
|---|---|---|
| `src/Tommart.Sync.Core/Tommart.Sync.Core.csproj` | Created | Platform-independent `.NET 10` core sync library. |
| `src/Tommart.Sync.Core/Models/ProductModel.cs` | Created | Preserved 58-field model in `Tommart_windows.Models`. |
| `src/Tommart.Sync.Core/Models/ActivityLogModel.cs` | Created | Preserved activity log DTO. |
| `src/Tommart.Sync.Core/Models/SyncExecutionMode.cs` | Created | `SyncExecutionMode`, `SyncLifecycleState`, `SyncExecutionOptions` (15–300s bounded poll). |
| `src/Tommart.Sync.Core/Models/CloudProductDocument.cs` | Created | Explicit cloud snapshot & narrow patch models. |
| `src/Tommart.Sync.Core/Services/SynchronizationResult.cs` | Created | Extended `SyncResult` (`ProductsSoftDeactivated`, `ProductsSkipped`, `ProductsErrors`, `IsDryRun`, `IsSafeRecoveryMode`). |
| `src/Tommart.Sync.Core/Services/ISyncAbstractions.cs` | Created | Repository/gateway interfaces + `DryRunGuarded*` wrappers. |
| `src/Tommart.Sync.Core/Services/ProductHashCalculator.cs` | Created | Canonical decimal normalization & culture-invariant SHA-256. |
| `src/Tommart.Sync.Core/Services/ProductIdentityValidator.cs` | Created | Strict `ProId` / `PENDING_POS_CREATE` / malformed doc validation. |
| `src/Tommart.Sync.Core/Services/FieldOwnershipPolicy.cs` | Created | Deterministic ownership, `adminProductPrivate` split, `ProActive` vs `isVisibleOnline`. |
| `src/Tommart.Sync.Core/Services/AtomicSyncStateStore.cs` | Created | Atomic `WriteThrough` + `File.Replace` checkpoint + `.corrupt.*` evidence backup. |
| `src/Tommart.Sync.Core/Services/AtomicActivityLogStore.cs` | Created | Atomic activity log store with corrupt backup. |
| `src/Tommart.Sync.Core/Services/SingleInstanceGuard.cs` | Created | Named OS mutex preventing duplicate connector instances. |
| `src/Tommart.Sync.Core/Services/SafeSyncEngine.cs` | Created | Core engine: overlap lock, bounded channel listener queue, backoff reconnect, cancellation. |
| `Firebase/FirestoreCatalogGateway.cs` | Created | Typed Firestore mapping (no JSON round-trip), `MergeFields`, zero `DeleteAsync`. |
| `Data/DatabaseService.cs` | Modified | Preserved hardcoded credentials untouched; removed `DELETE`/`INSERT`/57-col `UPDATE`; added `ISqlProductRepository` + `WHERE ProId = @ProId` + 5-col `UpdateSharedProductFieldsAsync`. |
| `Services/SynchronizationService.cs` | Modified | Thin adapter over `SafeSyncEngine` preserving WPF signature. |
| `Services/SyncStateStore.cs` | Modified | Delegates to `AtomicSyncStateStore`. |
| `Services/ActivityLogService.cs` | Modified | Delegates to `AtomicActivityLogStore`. |
| `MainWindow.xaml.cs` | Modified | `SingleInstanceGuard`, `DryRun` default, non-deadlocking `Dispatcher.BeginInvoke` + `OnClosing` drain, overlap guard. |
| `ProductsWindow.xaml` | Modified | Fixed `"ID"` column binding (`ProGId` -> `ProId`). |
| `Tommart_windows.csproj` & `Tommart_windows.slnx` | Modified | References `Tommart.Sync.Core`, excludes `src/`/`tests/` from WPF globs, `CopyToPublishDirectory=Never` + `Condition="Exists(...)"` on `serviceAccount.json`. |
| `tests/Tommart.Sync.Tests/*` | Created | Isolated xUnit suite (13 tests). |
