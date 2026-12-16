# Thomas Mart — Phase 8C.0 Connector Source Audit

**Audit Date:** 2026-12-16  
**Target Repository:** [tommart-windows-connector-application](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application) (`integration/phase-8c0`)  
**Reference Baselines (Read-Only):**
- Android (`TomMart2`): verified commit `2892cb7e`
- Shared Backend (`otp_server_dev`): verified commit `092d21e`

**Environment & Safety Compliance:**
- Performed via direct static inspection on Arch Linux (`.NET` SDK/`dotnet` is not installed in this environment).
- Zero executable C#, XAML, `.csproj`, Android, iOS, or backend source files were modified.
- Zero live SQL Server, Firebase (`jose-fdb42`), Render, or NSSOFT systems were contacted.
- Hardcoded SQL connection credential values in `Data/DatabaseService.cs` are preserved untouched and **redacted** throughout this audit.

---

## 1. Project & Build Topology

| File | Verified Details |
|---|---|
| [Tommart_windows.slnx](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Tommart_windows.slnx) | Visual Studio XML solution (`Any CPU` and `x64` configurations). |
| [Tommart_windows.csproj](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Tommart_windows.csproj) | `WinExe`, `net10.0-windows`, `Nullable=enable`, `ImplicitUsings=enable`, `UseWPF=true`, `AssemblyName=ThomasMart Sync`, `Version=1.0.0`. NuGet packages: `FirebaseAdmin 3.6.0`, `Google.Cloud.Firestore 4.4.0`, `Microsoft.Data.SqlClient 7.0.3`. Bundles `Firebase\serviceAccount.json` via `<Content>` with `CopyToOutputDirectory=PreserveNewest` and `CopyToPublishDirectory=Always` (`lines 64-72`). |
| [.gitignore](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/.gitignore) | Standard VS `.gitignore` plus `**/serviceAccount.json` at `line 485` (`serviceAccount.json` is not present in the repo). |
| [App.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml) / [App.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml.cs) | WPF entry point (`StartupUri="MainWindow.xaml"`) and dark-theme button/brush styles. |

---

## 2. Complete Source Inventory & Behavioral Audit

### 2.1 Models (`Models/`)
- **[ProductModel.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Models/ProductModel.cs)** (`lines 3-84`): Defines **58 properties** (`12 int`, `10 string`, `21 decimal`, `15 bool`) mapped 1:1 to `dbo.Product`:
  - Identity/codes: `ProGId`, `ProId`, `ProCodeInt`, `ProCodeStr`, `ProBarcode`, `ProHSN`, `ProDesignNo`.
  - Names: `ProName`, `ProLName`, `ProPrnName`, `ProSName`, `ProIngrediants`.
  - Group/master IDs: `ProStGrpId`, `ProGrpId`, `ProDeptId`, `ProTaxGrpId`, `ProFloorId`, `ProSupId`, `ProSecId`, `ProUnitId`.
  - Unit/packaging: `ProUnit`, `ProUnitPer`, `ProCases`, `ProSize`, `ProBoxQty`, `ProIsPack`, `ProWeighScale`, `ProQtyDecimal`.
  - Prices/costs/discounts/taxes: `ProMRP`, `ProPurRate`, `ProWRate`, `ProSRate`, `ProCuRate`, `ProACost`, `ProWebRate`, `ProWDiscPer`, `ProSDiscPer`, `ProCuDiscPer`, `ProSLess`, `ProTax`, `ProCGSTPer`, `ProSGSTPer`, `ProIGSTPer`, `ProCess`.
  - Flags/thresholds: `ProActive`, `ProActiveStock` (`bool`), `ProMinStock` (`decimal`), `ProAllowMeter`, `ProAllowBrand`, `ProAllowPattern`, `ProAllowStyle`, `ProAllowSize`, `ProAllowColor`, `ProAllowFromToSize`, `ProIsParentStGrp`, `ProAllowDisc`, `ProIsToken`, `ProIsCalcGiftVoucher`.
  - **Key observation:** Zero properties represent actual inventory balance (`stock` / `quantityAvailable`), online merchandising categories (`onlineCategoryId`), product images (`imageUrls`), or optimistic concurrency revisions (`revision`).
- **[ProductChangeModel.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Models/ProductChangeModel.cs)** (`lines 3-16`): Unused DTO (`0` references in the codebase).
- **[ActivityLogModel.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Models/ActivityLogModel.cs)** (`lines 5-14`): Local log record (`Timestamp`, `ProId`, `ProductName`, `Action`, `Source`, `Destination`, `Details`).

### 2.2 SQL Data Access (`Data/DatabaseService.cs`)
- **Credentials & Connection (`lines 16-21`):** Hardcodes SQL Server connection string pointing to database `THOMAS_TRADERS` with a privileged SQL login, plaintext password, and `TrustServerCertificate=True` (exact values redacted).
- **Single-Table Scope (`lines 77, 195, 623, 1086, 1115`):** Touches **only** `dbo.Product`. No queries read billing, sales, purchases, returns, stock balance, godown, unit master, tax master, or category master tables.
- **Synchronous Blocking Calls:** All SQL methods (`TestConnection`, `GetProductCount`, `GetProductsForSynchronization`, `UpdateProduct`, `GetProductById`, `UpsertProductFromSynchronization`, `DeleteProductFromSynchronization`) use synchronous `connection.Open()` / `ExecuteReader()` / `ExecuteNonQuery()` without `CancellationToken` or `OpenAsync()`.
- **`GetProductById` Full-Table Scan (`lines 1051-1055`):** Calls `GetProductsForSynchronization().FirstOrDefault(p => p.ProId == proId)` — loading the entire `dbo.Product` table (all 58 columns of every row) into memory just to check one `ProId`.
- **`UpsertProductFromSynchronization` (`lines 1062-1105`):** Calls `GetProductById(product.ProId)`. If null, dynamically constructs `INSERT INTO dbo.Product ([col1],...) VALUES (@col1,...)` using reflection over all 58 `ProductModel` properties, **including `ProId`**.
- **`UpdateProduct` (`lines 612-982`):** Updates all 57 non-`ProId` columns unconditionally on `WHERE ProId = @ProId`, using `command.Parameters.AddWithValue(...)` (`lines 720-968`).
- **Null/Default Coercion Asymmetry (`lines 989-1151` vs `733-968` vs `1096-1099`):** `GetInt`/`GetString`/`GetDecimal`/`GetBool` convert SQL `DBNull` into `0`, `""`, `0m`, `false`. `UpdateProduct` writes `""` for null strings and `0` for all `int` fields (including nullable foreign keys like `ProSupId`, `ProFloorId`, etc.), whereas `UpsertProductFromSynchronization` writes `DBNull.Value` for `null` properties.
- **Hard Delete (`lines 1112-1130`):** Executes `DELETE FROM dbo.Product WHERE ProId = @ProId`.

### 2.3 Firebase Connectivity (`Firebase/FirebaseService.cs`)
- **Authentication (`lines 22-108`):** Reads `Firebase/serviceAccount.json` from `AppContext.BaseDirectory`, initializes `FirebaseApp` and `FirestoreDb` with project-wide Firebase Admin credentials.
- **Connection Test (`lines 135-155`):** Queries `_firestoreDb.Collection("config").Limit(1).GetSnapshotAsync()` and catches all exceptions returning `false` without surfacing the failure reason.

### 2.4 Synchronization Engine (`Services/SynchronizationService.cs`)
- **Manual / Initial Sync (`SynchronizeAllAsync`, `lines 65-258`):**
  1. Loads all SQL rows via `GetProductsForSynchronization()` (`line 72`) and **all** Firestore `products` documents via `GetSnapshotAsync()` (`line 77`).
  2. Loads `sync_state.json` baseline hashes (`line 88`).
  3. Iterates sorted union of SQL `ProId` strings and Firestore document IDs (`lines 90-93`).
  4. **Both exist (`lines 102-167`):**
     - If `TryConvertFirestoreProduct` returns `null`, overwrites Firestore from SQL (`line 108`).
     - If `sqlHash == cloudHash`, marks unchanged.
     - If baseline exists and only Firestore changed (`sqlHash == baseline && cloudHash != baseline`), calls `UpdateProductFromSynchronization(cloudProduct)` (`line 129`), but increments `result.ProductsUpdated++` (`line 136`) instead of `ProductsUpdatedFromFirestore`.
     - If baseline exists and only SQL changed, writes Firestore (`line 144`).
     - If **both changed** (`lines 151-157`) or **no baseline exists** (`lines 160-166`), **SQL Server wins** and overwrites Firestore (incrementing `ProductsUpdated++`, never `ProductsConflicts`).
  5. **SQL-only (`lines 169-197`):** If baseline exists and `sqlOnlyHash == baseline`, **hard-deletes the SQL row** via `DeleteProductFromSynchronization` (`line 175`); otherwise pushes SQL product to Firestore.
  6. **Firestore-only (`lines 199-233`):**
     - If `TryConvertFirestoreProduct` returns `null`, **silently calls `cloudDocument.Reference.DeleteAsync()`** without even logging (`lines 203-208`).
     - If baseline exists and `cloudHash == baseline`, **hard-deletes the Firestore document** (`line 215`).
     - Otherwise calls `UpsertProductFromSynchronization(cloudProduct)` (`line 222`), which inserts into `dbo.Product` (or overwrites `ProId = 0` if `ProId` was absent from the doc).
  7. Saves `sync_state.json` **only once at the end** (`line 236`), then executes a **second full-collection `GetSnapshotAsync()`** (`line 240`) solely to read `.Count`.
- **Auto Sync Lifecycle (`StartAutoSyncAsync` / `StopAutoSyncAsync`, `lines 264-336`):**
  - Runs `RunSynchronizationAsync()` before setting `_autoSyncRunning = true` (`lines 273-282`), with no start lock guarding concurrent invocations.
  - Starts `FirestoreDb.Collection("products").Listen(snapshot => { _ = HandleFirestoreChangesAsync(snapshot); })` (`lines 286-289`) — unawaited fire-and-forget per snapshot, with no fault-restart or reconnect loop.
  - Starts `SqlWatcherLoopAsync` (`lines 291-293, 338-360`), polling all 58 columns of all `dbo.Product` rows every **2 seconds** (`line 353`).
- **Auto Sync SQL Watcher (`ProcessSqlChangesAsync`, `lines 362-673`):**
  - If SQL row missing and baseline exists: fetches Firestore doc; if `missingCloudHash == missingBaseline`, hard-deletes Firestore doc (`line 422`); else restores Firestore doc to SQL (`line 436`).
  - If SQL row has no baseline: fetches Firestore doc; if missing, pushes to Firestore; if exists and hashes differ, **Firestore wins** (`lines 533-551`).
  - If SQL row changed (`currentSqlHash != previousHash`): fetches Firestore doc (`line 571`); if unreadable, overwrites from SQL (`line 601`); if `currentCloudHash == previousHash`, pushes SQL to Firestore; if **both changed**, **Firestore wins** (`lines 646-664`).
  - Calls `SyncStateStore.SaveProductHashes(state)` at `line 667` on **every 2-second cycle** even when zero products changed!
- **Auto Sync Firestore Listener (`HandleFirestoreChangesAsync` / `ProcessFirestoreChangeAsync`, `lines 675-815`):**
  - Reads the entire `dbo.Product` table once per snapshot batch (`lines 691-694`).
  - On `Removed` (`lines 738-757`): if `string.IsNullOrWhiteSpace(removedBaseline) || removedSqlHash == removedBaseline`, **hard-deletes the SQL row** (`line 749`). That means if `sync_state.json` is missing/empty, a Firestore removal deletes the SQL product without verifying a baseline!
  - On `Added`/`Modified` (`lines 759-814`): if `TryConvertFirestoreProduct` returns `null`, silently returns (`line 761`); if missing in SQL, upserts to SQL (`line 770`); if both changed, **Firestore wins** (`lines 802-814`).
- **Firestore Writes & Verification (`WriteSingleProductAsync`, `CreateProductDictionary`, `lines 821-890`):**
  - Writes all 58 `ProductModel` properties (converting `decimal` to `double` via `Convert.ToDouble`) plus `syncSource`, `_syncHash`, `lastSyncedAt` (**61 fields total**) to `products/{ProId}` using `SetOptions.MergeAll`.
  - When `verify == true` (every write in the codebase passes `true`!), immediately reads the document back with `GetSnapshotAsync()` (`line 840`), deserializes it, and throws if hashes differ (`lines 845-850`).
- **Serialization & Hashing (`TryConvertFirestoreProduct`, `CalculateProductHash`, `lines 896-974`):**
  - `TryConvertFirestoreProduct` never inspects `document.Id` (`ParseId` at `916-919` is dead code); round-trips via `JsonSerializer.Serialize(document.ToDictionary())` -> `JsonSerializer.Deserialize<ProductModel>(json)`.
  - `CalculateProductHash` formats `decimal` using `"G29"`, which preserves trailing decimal scale (e.g., `100.00m` -> `"100.00"` vs Firestore JSON round-trip `100m` -> `"100"`), causing hash mismatches.

### 2.5 Local Persistence (`Services/SyncStateStore.cs` & `Services/ActivityLogService.cs`)
- Both write JSON to `%LOCALAPPDATA%\ThomasMart\` (`sync_state.json`, `activity_logs.json`) using non-atomic `File.WriteAllText(...)` (`SyncStateStore.cs:57`, `ActivityLogService.cs:110`).
- Both catch all read/parse exceptions and silently return an empty dictionary/list (`SyncStateStore.cs:36-39`, `ActivityLogService.cs:93-96`).

### 2.6 WPF UI (`MainWindow.*`, `ProductsWindow.*`, `ActivityLogsWindow.*`, `SyncStatusWindow.*`)
- **[MainWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml.cs)** & **[MainWindow.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml)**:
  - `Orders_Click` (`200-215`), `Inventory_Click` (`222-237`), `Settings_Click` (`326-341`) are placeholder `MessageBox` dialogs.
  - `SyncNow_Click` (`360-484`) checks `result.Success` and opens `SyncStatusWindow` (without ever calling `SetStatus`, `SetProgress`, `AddLog`, `ShowSuccess`, or `ShowError` on it). Does not block running while Auto Sync is active.
  - `SynchronizationService_AutoSyncStatusChanged` (`570-581`) drops its `message` argument and calls synchronous `Dispatcher.Invoke(...)`, while `OnClosed` (`690-707`) is `async void` awaiting `StopAutoSyncAsync()` — creating a UI-thread close deadlock risk.
  - Dashboard cards in `MainWindow.xaml` display hardcoded static placeholders (`"WAITING"`, `"No synchronization engine yet"`, `"0"` counters, `"Firestore: Not configured"`, `"Billing system: Pending"`), and the `"View all"` button (`line 1055`) has no `Click` handler.
- **[ProductsWindow.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/ProductsWindow.xaml)** & **[ProductsWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/ProductsWindow.xaml.cs)**:
  - Read-only grid loading all `dbo.Product` rows on the UI thread (`LoadProducts`, `163-198`).
  - `AddProduct_Click` (`147-156`) is a stub dialog.
  - Column `"ID"` (`ProductsWindow.xaml:431-433`) binds to `ProGId` instead of `ProId`; column `"ACTIVE STOCK"` (`501-503`) binds to `bool` `ProActiveStock`; local grid exposes `ProPurRate` ("PURCHASE") and `ProWRate` ("WHOLESALE").
- **[ActivityLogsWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/ActivityLogsWindow.xaml.cs)**: Reads, filters, sorts, and clears `activity_logs.json` locally.

---

## 3. Revalidation of Existing Audit Reports

Previous untracked audit documents exist in this repository (`CONNECTOR_SOURCE_VERIFICATION_REPORT.md`, `CONNECTOR_STABILIZATION_PLAN.md`, `SHARED_POS_FIREBASE_CONTRACT_DRAFT.md`, `NSSOFT_SQL_SCHEMA_DISCOVERY_GUIDE.md`). Direct revalidation against current source, `TomMart2` (`2892cb7e`), and `otp_server_dev` (`092d21e`) confirms:

1. **Confirmed Accurate:**
   - The 1:1 match between this C# source and the previously inspected compiled binary (`CONNECTOR_SOURCE_VERIFICATION_REPORT.md` Section 2).
   - Every core defect documented in `CONNECTOR_SOURCE_VERIFICATION_REPORT.md` Sections 4–5 (single-table `dbo.Product`, decimal `"G29"` vs `double`/JSON scale mismatch, inconsistent conflict resolution, hard deletes, `GetProductById` full-table scan, non-atomic JSON state, shutdown deadlock, `sa` credentials, `Null`/`0` coercion).
   - The 7 read-only SQL discovery scripts in `audit/sql-discovery/` (`01`–`07`) are safe, read-only `sys.*` metadata queries with zero mutations or PII extraction.
2. **Contract Drift Found During Revalidation Against Phase 8 (`092d21e` / `2892cb7e`):**
   - `SHARED_POS_FIREBASE_CONTRACT_DRAFT.md` and `CONNECTOR_STABILIZATION_PLAN.md` (labeled `Phase 3C.1`) proposed draft names that **do not match** the implemented Phase 8 backend (`otp_server_dev` @ `092d21e`):
     - Phase 8 uses `posSyncStatus: "PENDING_POS_CREATE"` (uppercase) and collection `pendingPosProductCreates/{productId}` (`adminProducts.js:477,494`), not `"pending_pos_create"`.
     - Phase 8 uses `inventoryAdjustments` and `inventoryMovements` (`adminShared.js:545,554`, `inventory.js`), not `inventoryEvents`.
     - Phase 8 uses `adminProductPrivate/{productId}` (`productPrivateMigration.js`) and `systemHealth/posConnector` (`posConnectorHealth.js`) with specific field names (`lastHeartbeatAtMillis`, `lastCatalogSyncAtMillis`, `pendingEventCount`, `failedEventCount`, `protocolVersion`).
     - Phase 8 `adminProducts.js` (`upsetAdminProduct`) validates `onlineCategories` (`onlineCategoryId`, `onlineCategoryName`, `catalogCategoryId`) and enforces integer `revision` optimistic locking, whereas `ProCategory` is treated solely as a legacy cloud alias.
     - Phase 8 `capabilities.js` (`217-227`) gates `posInventorySyncEnabled` and `posProductCreationEnabled` behind `TOMMART_POS_SCHEMA_VERIFIED === 'true'`, and `render_auth.js` does **not** yet expose connector ingestion endpoints.
3. **Additional Source Defects Newly Documented in This Audit:**
   - `ProductsWindow.xaml:431-433` binds `"ID"` to `ProGId` instead of `ProId`.
   - `SynchronizeAllAsync` (`203-208`) silently deletes unreadable Firestore docs, `ProcessSqlChangesAsync` (`499-518`) overwrites them, and `ProcessFirestoreChangeAsync` (`759-764`) skips them — three conflicting behaviors for the exact same condition.
   - `Tommart_windows.csproj:70` includes `<CopyToPublishDirectory>Always</CopyToPublishDirectory>` on `Firebase\serviceAccount.json`, causing `dotnet publish` to bundle raw Firebase Admin credentials into publish artifacts.
   - `MainWindow.xaml:1055` `"View all"` button is unwired, and dashboard cards show hardcoded static text unrelated to live sync state.
