# Thomas Mart — Connector Source Verification Report

**Workspace:** `/home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application`  
**Audit Date:** 2026-12-14  
**Verification Basis:** Direct static inspection of the original `.slnx`, `.csproj`, `.cs`, `.xaml`, and `.gitignore` files in this repository, cross-checked against the sibling compiled Release artifacts (`../tommart-connector-application/ThomasMart Sync.dll`, `ThomasMart Sync.pdb`, `ThomasMart Sync.deps.json`, `ThomasMart Sync.runtimeconfig.json`).  
**Safety Compliance:** No production code was modified, no live SQL Server or Firebase project was contacted, and no credentials are exposed in this report.

---

## 1. Original Source Project Structure

- **Git Repository & Branch:** Present (`.git`), active branch `main` tracking `origin/main`, single commit `4e91960` (`Initial commit`).
- **Solution File:** [Tommart_windows.slnx](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Tommart_windows.slnx) (Visual Studio XML solution defining `Any CPU` and `x64` platform configurations).
- **Project File:** [Tommart_windows.csproj](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Tommart_windows.csproj)
  - `OutputType`: `WinExe`
  - `TargetFramework`: `net10.0-windows`
  - `Nullable`: `enable`, `ImplicitUsings`: `enable`, `UseWPF`: `true`
  - `AssemblyName` / `Product` / `ApplicationTitle`: `ThomasMart Sync`
  - `RootNamespace`: `Tommart_windows`
  - `Version` / `AssemblyVersion` / `FileVersion`: `1.0.0` / `1.0.0.0` / `1.0.0.0`
- **NuGet Package References (`Tommart_windows.csproj:81-95`):**
  - `FirebaseAdmin` `3.6.0`
  - `Google.Cloud.Firestore` `4.4.0`
  - `Microsoft.Data.SqlClient` `7.0.3`
- **Configuration & Assets:**
  - `ThomasMart.ico` (application icon)
  - `.gitignore` (includes `**/serviceAccount.json` at line 485)
  - `Firebase/serviceAccount.json` is referenced as `<Content>` with `CopyToOutputDirectory=PreserveNewest` and `CopyToPublishDirectory=Always` (`Tommart_windows.csproj:64-72`), and is **absent** from the repository.
  - **No** `App.config`, `appsettings.json`, or external environment configuration files exist.
- **Application Entry Point:** [App.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml) (`StartupUri="MainWindow.xaml"`) and [App.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml.cs).

---

## 2. Comparison With Previously Audited Compiled Binary

The source code in `tommart-windows-connector-application` matches the previously audited compiled binary (`../tommart-connector-application/ThomasMart Sync.dll` and `ThomasMart Sync.pdb`) **1:1**—it is **not** a newer implementation:

| Comparison Dimension | Compiled Binary (`tommart-connector-application`) | Original Source (`tommart-windows-connector-application`) | Result |
|---|---|---|---|
| Target Framework | `net10.0` (`Microsoft.WindowsDesktop.App 10.0.0`) | `net10.0-windows`, `UseWPF=true` | Exact match |
| Assembly / File Version | `1.0.0.0` (`ThomasMart Sync`) | `1.0.0` / `1.0.0.0` | Exact match |
| NuGet Packages | `FirebaseAdmin 3.6.0`, `Google.Cloud.Firestore 4.4.0`, `Microsoft.Data.SqlClient 7.0.3` | Identical versions in `Tommart_windows.csproj` | Exact match |
| Source Files in PDB | 15 `.cs` files + 5 `.xaml` files | Exact same 15 `.cs` files + 5 `.xaml` files | Exact match |
| Method Signatures & Line Ranges | e.g., `SynchronizeAllAsync (67-258)`, `SqlWatcherLoopAsync (340-360)`, `UpdateProduct (615-982)` | Exact line ranges (`SynchronizationService.cs:65-258`, `338-360`; `DatabaseService.cs:612-982`) | Exact match |

*Historical note evidenced by source comments:* Comments in [MainWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml.cs#L416-L419) (`"The old MainWindow ignored this flag..."`) and [SynchronizationService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Services/SynchronizationService.cs#L460-L465) (`"The old code skipped it..."`) show that the author previously patched an earlier prototype before building the compiled Release binary, and those patches are already present in both this source and the audited DLL.

---

## 3. Source-File Responsibility Map

| File | Primary Types | Key Methods / Members & Line References | Responsibility |
|---|---|---|---|
| [App.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml) / [App.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml.cs) | `App` | `StartupUri="MainWindow.xaml"` (`App.xaml:4`), `App` (`App.xaml.cs:5-7`) | WPF application entry point and shared dark theme styles. |
| [AssemblyInfo.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/AssemblyInfo.cs) | Assembly attribute | `ThemeInfo` (`3-10`) | WPF theme resource lookup attribute. |
| [MainWindow.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml) / [MainWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml.cs) | `MainWindow` | `.ctor` (`37-54`), `InitializeFirebase` (`61-94`), `Orders_Click` (`200-215`), `Inventory_Click` (`222-237`), `Settings_Click` (`326-341`), `SyncNow_Click` (`360-484`), `AutoSyncToggle_Checked` (`491-532`), `AutoSyncToggle_Unchecked` (`534-568`), `SynchronizationService_AutoSyncStatusChanged` (`570-581`), `TestFirebaseConnectionAsync` (`588-641`), `TestDatabaseConnection` (`648-689`), `OnClosed` (`690-707`) | Dashboard shell, service construction, manual sync & Auto Sync lifecycle, connectivity test buttons; `Orders`, `Inventory`, and `Settings` are placeholder dialogs. |
| [ProductsWindow.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/ProductsWindow.xaml) / [ProductsWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/ProductsWindow.xaml.cs) | `ProductsWindow` | `.ctor` (`32-40`), `AddProduct_Click` (`147-156`), `LoadProducts` (`163-198`), `SearchTextBox_TextChanged` (`205-314`) | Read-only `dbo.Product` grid and 10-field in-memory search; `Add Product` is a stub dialog. |
| [ActivityLogsWindow.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/ActivityLogsWindow.xaml) / [ActivityLogsWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/ActivityLogsWindow.xaml.cs) | `ActivityLogsWindow` | `LoadLogs` (`34-39`), `ApplyFilters` (`46-133`), `Clear_Click` (`167-189`) | Displays, filters by sync direction, sorts, and clears local `activity_logs.json`. |
| [SyncStatusWindow.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/SyncStatusWindow.xaml) / [SyncStatusWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/SyncStatusWindow.xaml.cs) | `SyncStatusWindow` | `SetStatus` (`18-24`), `SetProgress` (`31-43`), `AddLog` (`50-59`), `ShowSuccess` (`66-80`), `ShowError` (`87-101`) | Modal progress window shown during `SyncNow_Click`; its 5 update methods are never called. |
| [Data/DatabaseService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Data/DatabaseService.cs) | `DatabaseService` | `_connectionString` (`16-21`), `TestConnection` (`28-66`), `GetProductCount` (`73-96`), `GetProducts` (`103-106`), `GetProductsForSynchronization` (`113-581`), `UpdateProductFromSynchronization` (`595-605`), `UpdateProduct` (`612-982`), `GetProductById` (`1051-1055`), `UpsertProductFromSynchronization` (`1062-1105`), `DeleteProductFromSynchronization` (`1112-1130`), `GetString`/`GetInt`/`GetDecimal`/`GetBool` (`989-1151`) | All SQL Server access against `dbo.Product` using `Microsoft.Data.SqlClient`. |
| [Firebase/FirebaseService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Firebase/FirebaseService.cs) | `FirebaseService` | `.ctor` (`22-108`), `GetFirestore` (`115-118`), `GetProjectId` (`125-128`), `TestConnectionAsync` (`135-155`) | Reads `Firebase/serviceAccount.json`, initializes `FirebaseApp` and `FirestoreDb`, tests `config` collection access. |
| [Services/SynchronizationService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Services/SynchronizationService.cs) | `SynchronizationService` | `RunSynchronizationAsync` (`51-63`), `SynchronizeAllAsync` (`65-258`), `StartAutoSyncAsync` (`264-296`), `StopAutoSyncAsync` (`298-336`), `SqlWatcherLoopAsync` (`338-360`), `ProcessSqlChangesAsync` (`362-673`), `HandleFirestoreChangesAsync` (`675-729`), `ProcessFirestoreChangeAsync` (`731-815`), `WriteSingleProductAsync` (`821-851`), `CreateProductDictionary` (`853-890`), `TryConvertFirestoreProduct` (`896-914`), `ParseId` (`916-919`), `CalculateProductHash` (`925-974`), `Log` (`976-990`), `RunInitialSynchronizationAsync` (`996-1006`) | Core sync engine: full bidirectional sweep, 2s SQL polling, Firestore `Listen` handler, SHA-256 hashing, Firestore merge writes & verification. |
| [Services/SyncStateStore.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Services/SyncStateStore.cs) | `SyncStateStore` | `_stateFilePath` (`17-18`), `LoadProductHashes` (`20-41`), `SaveProductHashes` (`43-59`) | Thread-locked JSON persistence of `{ ProId: sha256 }` at `%LOCALAPPDATA%\ThomasMart\sync_state.json`. |
| [Services/ActivityLogService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Services/ActivityLogService.cs) | `ActivityLogService` | `_logFilePath` (`19-20`), `Add` (`24-56`), `Load` (`58-64`), `Clear` (`66-72`), `LoadInternal` (`74-97`), `SaveInternal` (`99-111`) | Thread-locked JSON persistence of up to 5,000 `ActivityLogModel` items at `%LOCALAPPDATA%\ThomasMart\activity_logs.json`. |
| [Services/SynchronizationResult.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Services/SynchronizationResult.cs) | `SyncResult`, `SynchronizationResult` | Properties (`13-98`), `SynchronizationResult` (`105-107`) | Summary DTO returned by `RunSynchronizationAsync`. |
| [Models/ProductModel.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Models/ProductModel.cs) | `ProductModel` | 58 properties (`5-83`): `12 int`, `10 string`, `21 decimal`, `15 bool` | 1:1 representation of the 58 `dbo.Product` columns. |
| [Models/ActivityLogModel.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Models/ActivityLogModel.cs) | `ActivityLogModel` | 7 properties (`7-13`) | Local activity log DTO. |
| [Models/ProductChangeModel.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Models/ProductChangeModel.cs) | `ProductChangeModel` | 6 properties (`5-15`) | Unused DTO (no references in solution). |

---

## 4. Verification of Previous Audit Findings

| Finding | Classification | Source Evidence & Nuances Discovered in Original Source |
|---|---|---|
| **Only `dbo.Product` accessed (58 fields)** | **Confirmed by original source** | `DatabaseService.cs:77,195,623,1086,1115` touches only `dbo.Product`; `ProductModel.cs` defines 58 properties (`21 decimal`, `15 bool`, `12 int`, `10 string`). |
| **No stock quantity, billing, or category sync** | **Confirmed by original source** | `ProActiveStock` is `bool` (`ProductModel.cs:71`), `ProMinStock` is `decimal` (`line 41`), `ProBoxQty`/`ProCases`/`ProUnitPer` are packaging factors. `MainWindow.xaml.cs:207,230` explicitly states Orders and Inventory are unbuilt pending NSSOFT table discovery. |
| **Inconsistent manual vs. auto conflict resolution** | **Confirmed by original source** | `SynchronizeAllAsync` (`151-166`) selects **SQL Server** on both-changed conflicts and missing baselines; `ProcessSqlChangesAsync` (`533-551, 646-664`) and `ProcessFirestoreChangeAsync` (`789-814`) select **Firestore**. |
| **2-second full-table SQL polling** | **Confirmed by original source** | `SqlWatcherLoopAsync` (`353`) delays `2s` and calls `ProcessSqlChangesAsync` -> `GetProductsForSynchronization()` (`374`), reading all 58 columns of all rows. |
| **Additional hidden full SQL scans** | **Confirmed (Expanded in source)** | `HandleFirestoreChangesAsync` (`691-694`) runs a full SQL read per snapshot batch, and `UpsertProductFromSynchronization` (`DatabaseService.cs:1069`) calls `GetProductById` (`1051-1055`), which runs **another** full-table `GetProductsForSynchronization()` per inserted Firestore product! |
| **Firestore full-collection reads & per-doc verify reads** | **Confirmed by original source** | `SynchronizeAllAsync` calls `Collection("products").GetSnapshotAsync()` at `line 77` AND again at `line 240` solely for `.Count`. `StartAutoSyncAsync` adds a 3rd full read via `Listen`'s initial snapshot (`286`). Every `WriteSingleProductAsync(..., true)` (`840`) performs an extra `GetSnapshotAsync()` immediately after `SetAsync`. |
| **Merge vs. full-doc replacement & image loss on delete** | **Confirmed by original source** | `WriteSingleProductAsync` (`833`) uses `SetOptions.MergeAll`, preserving non-colliding fields like `imageUrls`. However, `DeleteAsync()` is called at `lines 205, 215, 422`, erasing the entire Firestore doc and its images. **New nuance:** `SynchronizeAllAsync:203-208` silently deletes any Firestore-only document when `TryConvertFirestoreProduct` returns `null`, without even writing an activity log entry. |
| **SQL and Firestore hard deletes** | **Confirmed (Expanded in source)** | `DeleteProductFromSynchronization` (`DatabaseService.cs:1115`) executes `DELETE FROM dbo.Product WHERE ProId = @ProId`. **New nuance:** In `ProcessFirestoreChangeAsync` (`747`), if `sync_state.json` is empty/missing (`string.IsNullOrWhiteSpace(removedBaseline)`), a Firestore `Removed` event deletes the SQL row *without* verifying a baseline! |
| **Product ID allocation & mobile-created products** | **Confirmed for connector; Cannot verify SQL `IDENTITY` without schema** | `ParseId` (`916-919`) is dead code. `TryConvertFirestoreProduct` never copies `document.Id` into `ProId`. `UpsertProductFromSynchronization` (`DatabaseService.cs:1085-1086`) runs `INSERT INTO dbo.Product (<58 cols including ProId>)`. Whether `ProId` is SQL `IDENTITY` (causing Error 544) or non-`IDENTITY` cannot be verified without SQL DDL. |
| **Missing or corrupt `sync_state.json` & non-atomic writes** | **Confirmed by original source** | `SyncStateStore.cs:36-39,57` uses non-atomic `File.WriteAllText` and catches all deserialization exceptions returning `{}`. `ProcessSqlChangesAsync:667` unconditionally rewrites `sync_state.json` every 2 seconds even when zero changes occurred. `ActivityLogService.cs:93-96,110` has the same non-atomic write and silent wipe-on-corrupt-JSON defect. |
| **Duplicate listeners / lock contention** | **Confirmed by original source** | `StartAutoSyncAsync` (`264-296`) runs `RunSynchronizationAsync()` before setting `_autoSyncRunning = true` without a start lock; `_ = HandleFirestoreChangesAsync(snapshot)` (`288`) is unawaited fire-and-forget. `MainWindow` does not disable `SyncNow` while Auto Sync is active or vice versa. |
| **Background task cancellation & shutdown deadlock** | **Confirmed by original source** | `MainWindow.OnClosed` (`690-707`) is `async void` awaiting `StopAutoSyncAsync()`, while `SynchronizationService_AutoSyncStatusChanged` (`570-581`) uses synchronous `Dispatcher.Invoke(...)`, risking UI-thread deadlock on close. `WaitAsync()` (`369, 684`) and Firestore/SQL calls do not pass `_autoSyncCts.Token`. |
| **Error visibility & dead UI telemetry** | **Confirmed (with nuance)** | `SynchronizationService_AutoSyncStatusChanged` (`570-581`) drops its `string message` parameter (`SQL listener error`, `Firestore listener error`), and errors are not written to `ActivityLogService`. `SyncStatusWindow` update methods and `SyncResult.ProductsUpdatedFromFirestore` / `ProductsConflicts` (`SynchronizationResult.cs:31,38`) are dead/unused. *Nuance:* Manual `SyncNow_Click` (`MainWindow.xaml.cs:420-429`) **does** check `result.Success` and display an error `MessageBox` (the comment notes an older version did not). |
| **Hardcoded credentials & `sa` permissions** | **Confirmed by original source** | `DatabaseService.cs:16-21` hardcodes `Server=OBITOPC\SQLEXPRESS;Database=THOMAS_TRADERS;User Id=sa;Password=[REDACTED];TrustServerCertificate=True;`. `FirebaseService.cs:24-28` loads `Firebase/serviceAccount.json` copied to output (`Tommart_windows.csproj:66-72`). Actual SQL object permissions beyond `sa` require SQL discovery. |
| **Null/default conversions** | **Confirmed (Expanded in source)** | `DatabaseService.cs:989-1151` maps `DBNull` -> `""`/`0`/`0m`/`false`. `UpdateProduct` (`733-968`) writes `""` for null strings, while `UpsertProductFromSynchronization` (`1096-1099`) writes `DBNull.Value` for null values. Reading a SQL `NULL` nullable FK (e.g., `ProSupId`) as `0` and writing `0` back in `UpdateProduct` will fail if a SQL FK constraint requires `NULL` or a valid parent ID. |

---

## 5. Verification of the Suspected Decimal Hash Defect

### Runtime Availability Notice

A local `.NET` SDK or runtime (`dotnet`, `mono`, `csc`) is **not installed** in this Linux workspace environment (verified via `which dotnet mono mcs csc`). In compliance with strict reporting rules, **no fabricated test outputs are reported**. Below is the exact source-level verification of `CalculateProductHash`, `CreateProductDictionary`, and `TryConvertFirestoreProduct` ([Services/SynchronizationService.cs:853-974](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Services/SynchronizationService.cs#L853-L974)).

### Exact Defect Mechanism in Source

1. **SQL Read (`DatabaseService.cs:1030-1044`):** `SqlDataReader` reads SQL `DECIMAL(p, s)` / `NUMERIC(p, s)` / `MONEY` columns into .NET `decimal` values that retain their SQL scale (for example, `100.00` has scale `2` -> `100.00m`).
2. **Firestore Write (`CreateProductDictionary`, `SynchronizationService.cs:873-878`):** Every `decimal` property (all 21 of them on `ProductModel`) is converted via `Convert.ToDouble(value, CultureInfo.InvariantCulture)` because Firestore has no native `decimal` type. This strips trailing scale (`100.00m` -> `100.0d`) and truncates values exceeding IEEE-754 `double` 15–17 significant digits.
3. **Firestore Verification Read (`TryConvertFirestoreProduct`, `SynchronizationService.cs:896-914`):** `document.ToDictionary()` returns `double` (`100.0`). `JsonSerializer.Serialize(...)` serializes `100.0` as JSON `100`, and `JsonSerializer.Deserialize<ProductModel>(json)` parses JSON `100` into `decimal` `100m` (scale `0`).
4. **Hash Comparison (`CalculateProductHash`, `SynchronizationService.cs:940-943`):**
   - Calls `decimalValue.ToString("G29", CultureInfo.InvariantCulture)`.
   - In .NET `System.Decimal`, `"G29"` **preserves trailing zeros encoded in the `decimal` scale**: `100.00m.ToString("G29", InvariantCulture)` produces `"100.00"`, whereas `100m.ToString("G29", InvariantCulture)` produces `"100"`.
   - `CalculateProductHash` length-prefixes each value (`text.Length:text`), producing `6:100.00` for SQL vs. `3:100` for Firestore—**two completely different SHA-256 hashes for the exact same numeric price**.

### Case-by-Case Expected Behavior From Source Inspection

| Test Case | Source Behavior in `CalculateProductHash` / Round-Trip | Mismatch? |
|---|---|---|
| `100m` vs `100.00m` | `100m` formats as `"100"` (`3:100`), `100.00m` formats as `"100.00"` (`6:100.00`). | **Yes — Mismatch** |
| Different decimal scales (`12.5m` vs `12.50m`, `0m` vs `0.00m`) | Any SQL `DECIMAL(18,2)` value like `0.00m` or `12.50m` preserves scale `2`, while Firestore JSON round-trip produces `0m` or `12.5m`. | **Yes — Mismatch** (triggers `Firestore verification failed` exception in `WriteSingleProductAsync:848`) |
| `decimal` -> `double` -> JSON -> `decimal` (`19.99m`) | `19.99m` -> `19.99d` -> `"19.99"` -> `19.99m` (scale 2 happens to match only when no trailing zero is lost). | **No for non-trailing-zero 2dp; Yes whenever trailing digit is 0** |
| High-precision prices (>15–17 digits, e.g., `123456789012345.6789m`) | `Convert.ToDouble` rounds to 53-bit IEEE-754 mantissa (~15–17 digits), losing low-order digits before `SetAsync`. | **Yes — Precision loss & Mismatch** |
| Different `CultureInfo.CurrentCulture` (e.g., `fr-FR`, `de-DE`) | `CalculateProductHash` (`942-955`) and `CreateProductDictionary` (`877`) pass `CultureInfo.InvariantCulture`, and `System.Text.Json` is culture-invariant. | **No** (protected by `InvariantCulture`, except if `GetDecimal` ever parses a SQL string column) |
| `null` vs `""` strings | `null` hashes as `"<null>"` (`6:<null>`), `""` hashes as `""` (`0:`). `ProductModel` defaults to `""`, `GetString` converts `DBNull` to `""`, **but** explicit JSON `"ProName": null` in Firestore deserializes to `null`, causing a mismatch. | **Yes if Firestore contains explicit `null` for a string field** |
| Canonical field ordering | `CalculateProductHash:929-931` sorts properties with `.OrderBy(p => p.Name, StringComparer.Ordinal)` and length-prefixes keys and values (`nameLen:name=valLen:val\|`). | **No** (ordering itself is deterministic and unambiguous) |
