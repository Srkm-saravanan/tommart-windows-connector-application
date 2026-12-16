# Thomas Mart — Phase 8C.2A Verification Report

**Date:** 2026-12-16  
**Host:** Arch Linux (`linux-x64`), `.NET 10.0.405` SDK (`$HOME/.dotnet`).  
**Live Resources Contacted:** **None.** Zero MSSQL, Docker SQL, Wine, Windows VM, live Render, or production Firebase (`jose-fdb42`) execution.

---

## 1. Exact Commands & Observed Results

### 1. Cross-Target WPF Desktop Build (Static / Compilation Only)
- **Command:**
  `"$HOME/.dotnet/dotnet" build /home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Tommart_windows.csproj -p:EnableWindowsTargeting=true`
- **Result:** **Build succeeded — `0 Warning(s)`, `0 Error(s)`** (output: `bin/Debug/net10.0-windows/ThomasMart Sync.dll`).
- *Note:* Cross-compilation confirms C#/XAML syntax and type safety only; it does **not** verify Windows WPF UI runtime behavior or Win32 SQL execution.

### 2. Platform-Independent Unit Test Suite (`Tommart.Sync.Tests`)
- **Command:**
  `"$HOME/.dotnet/dotnet" test /home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/tests/Tommart.Sync.Tests/Tommart.Sync.Tests.csproj --verbosity normal`
- **Result:** **Total tests: `15`, Passed: `15`, Failed: `0`, Skipped: `0`, Duration: `~1.0s`, `0 Warning(s)`, `0 Error(s)`.**

| Test Method | Coverage Scope | Result |
|---|---|---|
| `SqlProductDisappearance_WhenSnapshotCompleteAndPointCheckConfirmsAbsent_SoftDeactivates` | Complete snapshot + point-lookup absence confirmation triggers soft deactivation (`ProActive=false`), zero hard deletes. | **Passed** |
| `IncompleteTruncatedOrUnexpectedEmptySnapshot_EntersSafeRecoveryAndPreservesCloud` | Interrupted/incomplete read, `ExpectedRowCount` mismatch, unexpected `0`-row catalog, and SQL exception with `Password=...` all preserve cloud docs, enter `SafeRecovery`, and sanitize error text. | **Passed** |
| `FirestoreDocumentDisappearance_PreservesSqlRow_NeverDeletes` | Missing cloud doc in sweep & `Removed` listener event preserve SQL row. | **Passed** |
| `CorruptAndEmptyCheckpoints_PreserveEvidenceAndEnterSafeRecoveryMode` | Corrupt JSON and whitespace checkpoint preserve `*corrupt*.json` evidence and enter `SafeRecovery` with zero writes. | **Passed** |
| `MalformedCloudDocument_IsQuarantinedAndNeverDeletedOrOverwritten` | Unreadable/malformed cloud docs skipped and logged cleanly. | **Passed** |
| `InvalidProIdAndPendingPosCreate_AreRejectedSafely` | `PENDING_POS_CREATE` / `tm_app_*`, `ProId=0`, mismatched `docId != ProId`, and missing `ProId` rejected safely. | **Passed** |
| `OverlappingSyncAndDuplicateInstance_ArePrevented` | Concurrent sync returns `WasSkippedDueToOverlap=true`; cross-thread `SingleInstanceGuard` mutex blocks second instance. | **Passed** |
| `DryRunMode_PerformsZeroSqlOrCloudWritesAndZeroCheckpointMutations` | `DryRun` performs zero writes/checkpoints; `DryRunGuarded*` wrappers throw if write attempted. | **Passed** |
| `ExecutionBoundaryGuard_BlocksProductionFirebaseAndLiveSqlBeforeClientConstruction` | Blocks `jose-fdb42` without emulator and `THOMAS_TRADERS` in dev/dry-run; allows `demo-tommart-dev` emulator and `THOMAS_TRADERS_TEST`. | **Passed** |
| `LosslessDecimalNormalization_And_NullEmptyWhitespaceDistinction` | Verifies `12.1234561m != 12.1234562m` (no 6dp rounding), `12.123456789000m == 12.123456789m`, `<null>` vs `<empty>` vs trimmed `"Tea"`, culture invariance, and checkpoint v1/v3 load. | **Passed** |
| `SharedFieldConflicts_AreQuarantinedAndDisclosed_NeverBlindlyOverwritten` | Dual-side `ProName` edit + `CloudRevision` bump quarantines conflict, persists `QuarantinedConflicts`, reports `CONFLICT_QUARANTINE` telemetry (`inventorySyncImplemented=false`, `lastInventorySyncAtMillis=null`), and clears when reconciled. | **Passed** |
| `ConfidentialFieldsAreSegregated_And_ErrorVisibilitySanitizationAndCancellationWork` | Isolates private cost/supplier fields, flags `RequiresSellingPriceBackfill`, suppresses echoes, sanitizes `Password`/`User Id` from errors & telemetry, and cleanly cancels/stops Auto Sync. | **Passed** |
| `SafetyGates_BlockFutureProductionAndInventorySyncInPhase8C2A` | `FutureProduction` and `InventoryAndBillingSyncEnabled=true` fail closed. | **Passed** |
| `AllowedCloudFieldUpdate_UpdatesOnlySharedColumns_AndSqlOwnedDriftIsRestored` | Cloud edit updates only 5 allowed SQL columns; cloud drift on `ProSRate` restores SQL value. | **Passed** |
| `PollInterval_IsBoundedBetween15And300SecondsInProductionMode` | Poll interval clamps `<15s` to `15s` and `>300s` to `300s`. | **Passed** |

### 3. Untouched External Repositories
- `TomMart2` (`2892cb7e`) and `otp_server_dev` (`092d21e`): Verified zero modifications.

### 4. Remaining Windows-Dependent Verification (Deferred to Phase 8C.2B)
- SSMS read-only SQL discovery (`audit/sql-discovery/01`–`07`).
- Actual Windows WPF UI rendering, `--minimized` / tray / Task Scheduler startup, `OnClosing` clean exit, and `Microsoft.Data.SqlClient` `RepeatableRead` snapshot reads against `THOMAS_TRADERS_TEST`.
- NSSOFT physical billing co-existence verification.
