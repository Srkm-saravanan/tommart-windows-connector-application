# Thomas Mart — Phase 8C.1 Verification Report

**Date:** 2026-12-16  
**Host Environment:** Arch Linux (`linux-x64`), `.NET 10.0.405` SDK installed user-locally in `$HOME/.dotnet` with explicit owner approval (zero MSSQL, zero SQL containers, zero Windows VM, zero Wine).  
**Live Resources Contacted:** **None.** Zero connections made to production Firebase (`jose-fdb42`), live Render, supermarket SQL Server, or NSSOFT.

---

## 1. Verification Breakdown by Category

### A. Static & Cross-Target Compilation Verification
- **WPF Desktop Project (`Tommart_windows.csproj`, `net10.0-windows`):**
  - Command: `"$HOME/.dotnet/dotnet" build Tommart_windows.csproj -p:EnableWindowsTargeting=true`
  - Result: **Build succeeded — `0 Warning(s)`, `0 Error(s)`** (produces `bin/Debug/net10.0-windows/ThomasMart Sync.dll`).
  - Confirmed `DatabaseService.cs` preserves hardcoded SQL credential values untouched, zero `DELETE FROM dbo.Product` or `INSERT INTO dbo.Product` paths remain, and `Firebase\serviceAccount.json` is set to `CopyToPublishDirectory=Never` with `Condition="Exists(...)"`.
- **Android (`TomMart2`) & Shared Backend (`otp_server_dev`):**
  - Confirmed `git status` clean/unmodified relative to Phase 8C.0 starting state.

### B. Automated Unit Tests (`tests/Tommart.Sync.Tests/Tommart.Sync.Tests.csproj`, `net10.0`)
- Command: `"$HOME/.dotnet/dotnet" test tests/Tommart.Sync.Tests/Tommart.Sync.Tests.csproj --verbosity normal`
- Result: **Total tests: `13`, Passed: `13`, Failed: `0`, Skipped: `0`, `0 Warning(s)`, `0 Error(s)`** (using strictly isolated in-memory repositories, fake cloud gateways, and temporary directories).

| Test Method | Verified Behavior | Result |
|---|---|---|
| `SqlProductDisappearance_SoftDeactivatesInCloud_NeverDeletes` | Missing SQL product triggers `SoftDeactivateProductAsync` (`ProActive=false`, `isArchivedInPos=true`); zero cloud deletes. | **Passed** |
| `FirestoreDocumentDisappearance_PreservesSqlRow_NeverDeletes` | Cloud doc missing in sweep and `Removed` listener event both preserve SQL row and log cleanly; zero SQL writes/deletes. | **Passed** |
| `CorruptAndEmptyCheckpoints_PreserveEvidenceAndEnterSafeRecoveryMode` | Corrupt JSON and whitespace-only checkpoint preserve `*corrupt*.json` evidence, enter `SafeRecovery`, and perform zero writes. | **Passed** |
| `MalformedCloudDocument_IsQuarantinedAndNeverDeletedOrOverwritten` | Malformed cloud documents are skipped/logged and never deleted or overwritten. | **Passed** |
| `InvalidProIdAndPendingPosCreate_AreRejectedSafely` | `PENDING_POS_CREATE` / `tm_app_*`, `ProId=0`, mismatched `docId != ProId`, and missing `ProId` are rejected without SQL writes or cloud deletes. | **Passed** |
| `OverlappingSyncAndDuplicateInstance_ArePrevented` | Concurrent `RunSynchronizationAsync` returns `WasSkippedDueToOverlap=true`; `SingleInstanceGuard` blocks second-thread acquisition until disposed. | **Passed** |
| `DryRunMode_PerformsZeroSqlOrCloudWritesAndZeroCheckpointMutations` | `DryRun` computes proposed stats with zero SQL writes, zero cloud writes, zero checkpoint files, and `DryRunGuarded*` throws on write attempt. | **Passed** |
| `AtomicCheckpointPersistence_And_DecimalScaleNormalization` | `100.00m == 100m`, `0.00m == 0m`, `1.500m == 1.5m` across `fr-FR` and `en-IN` cultures; atomic save leaves zero `.tmp` files; v1 dict loads cleanly. | **Passed** |
| `ConfidentialFieldsAreSegregated_And_ErrorVisibilityAndCancellationWork` | `ProPurRate`, `ProACost`, `ProSupId`, `ProWRate`, `ProWDiscPer` and `isVisibleOnline` excluded from public payload; `RequiresSellingPriceBackfill` flagged; echo token suppressed; listener errors surfaced; clean `StopAutoSyncAsync` cancellation. | **Passed** |
| `SafetyGates_BlockFutureProductionAndInventorySyncInPhase8C1` | `FutureProduction` mode and `InventoryAndBillingSyncEnabled=true` fail closed before any I/O. | **Passed** |
| `DeterministicConflictResolution_SameOutcomeInManualAndAutoSync` | Manual and Auto sync both select NSSOFT SQL deterministically on dual-side changes. | **Passed** |
| `AllowedCloudFieldUpdate_UpdatesOnlySharedColumns_AndSqlOwnedDriftIsRestored` | Cloud edit updates only 5 allowed SQL columns (`ProSRate`/`ProPurRate` untouched); cloud drift on `ProSRate` restores SQL value. | **Passed** |
| `PollInterval_IsBoundedBetween15And300SecondsInProductionMode` | Poll interval clamps `<15s` to `15s` and `>300s` to `300s`. | **Passed** |

### C. Isolated Integration Tests (Not Executed in Phase 8C.1)
- No live `otp_server_dev` or Firebase Local Emulator integration test was run from C# in Phase 8C.1 because scoped Render connector endpoints are planned for a later phase (policy decision #6: do not modify/deploy shared backend during Phase 8C.1).

### D. Pending Windows Runtime Verification (Roommate's Windows Laptop)
Cannot be executed on Arch Linux; required before any shop rollout:
1. Execute `audit/sql-discovery/01`–`07` against restored/isolated `THOMAS_TRADERS_TEST` in SSMS.
2. Run WPF desktop app (`MainWindow`, `ProductsWindow`, `ActivityLogsWindow`, `SyncStatusWindow`) on Windows 10/11: verify `ProductsWindow` `"ID"` shows `ProId`, closing `MainWindow` during active `Auto Sync` exits cleanly in `<= 5s` without deadlock, and `SingleInstanceGuard` warns on duplicate launch.
3. Run `DryRun` and `Development` smoke tests against isolated `THOMAS_TRADERS_TEST` + staging/emulator Firebase via `Microsoft.Data.SqlClient`.
4. Verify NSSOFT counter billing co-existence on `THOMAS_TRADERS_TEST`.
