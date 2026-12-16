# Thomas Mart — Phase 8C Connector Implementation Plan

**Approved Architecture:** **Approach B** — Incremental stabilization with cross-platform `Tommart.Sync.Core` (`net10.0`), preserved WPF desktop UI (`Tommart_windows`), durable local recovery, and future scoped endpoints on the shared Render backend (`otp_server_dev`).  
**Operational Constraints:** Developers in **Chennai**, supermarket in **Panagudi**. Prioritize unattended reliability, automatic recovery, sanitized remote diagnostics, zero extra paid hosting, and 100% NSSOFT physical billing independence.

---

## Accepted Policy Decisions

1. Automated permanent deletion is strictly prohibited from both SQL Server and Firestore.
2. NSSOFT `ProActive` status is separated from cloud `isVisibleOnline` storefront visibility.
3. Deterministic field-level ownership governs all shared catalog updates (no timestamp last-writer-wins); genuinely ambiguous shared-field conflicts are quarantined and disclosed rather than blindly overwritten.
4. NSSOFT `ProId` and existing Firestore document IDs are preserved untouched.
5. Mobile product creation (`PENDING_POS_CREATE`) remains gated until `07_PRODUCT_ID_AND_DEFAULTS.sql` verifies `ProId` allocation, defaults, and FKs.
6. Dedicated scoped connector endpoints are planned on `otp_server_dev` (zero shared backend edits in Phases 8C.1 / 8C.2A).
7. Physical stock and billing mutations remain disabled until SQL discovery (`01`–`07`) verifies NSSOFT tables and transaction semantics.
8. Once inventory integration activates, stale online inventory fails closed by pausing affected online checkout while physical NSSOFT billing remains independent.
9. Incremental synchronization targets configurable `15–30` second intervals (clamped `[15s, 300s]`), without speculative SQL Change Tracking or CDC.
10. Existing WPF host is preserved (with `--minimized` startup support and future tray / Task Scheduler verification).
11. Corrupt, empty, or anomalous snapshots/checkpoints preserve evidence and enter `SafeRecovery` mode with zero destructive automatic reconciliation.

---

## Stage Roadmap

### Phase 8C.1 — Safety Foundation *(Completed)*
- Extracted `Tommart.Sync.Core` (`net10.0`) + `Tommart.Sync.Tests` (`net10.0`), removed hard deletes & unsafe SQL writes, added `DryRun` guards, `ProductIdentityValidator`, `AtomicSyncStateStore`, `SingleInstanceGuard`, and `OnClosing` drain.

### Phase 8C.2A — Corrective Hardening & Remote Monitoring Preparation *(Completed — Stopped Here)*
- **Snapshot Completeness:** Added `SqlCatalogSnapshot` (`RepeatableRead` `COUNT(*)` + row parity), unexpected-empty & >50% mass-disappearance circuit breakers, and point-lookup verification before soft-deactivating any missing SQL item.
- **Strict Environment Isolation:** Added `ExecutionBoundaryGuard` enforced before constructing `FirestoreDb` or executing SQL sync (`jose-fdb42` and `THOMAS_TRADERS` blocked in dev/dry-run unless isolated).
- **Lossless Canonicalization & Conflict Quarantine:** Replaced 6-decimal rounding with exact `decimal.GetBits` scale-stripping, audited `<null>` / `<empty>` / whitespace trimming, and quarantined dual-side shared-field + concurrent `CloudRevision` conflicts in `SyncStateSnapshot.QuarantinedConflicts`.
- **Shop-Manager UI & Telemetry:** Wired live SQL/Cloud/Sync cards, `Last sync`, `Dry-Run` badge, overlap locks, `--minimized` flag, `LogSanitizer`, and `ConnectorHealthTelemetry` (`inventorySyncImplemented = false`, `lastInventorySyncAtMillis = null`).
- **Verified on Arch Linux:** `dotnet build -p:EnableWindowsTargeting=true` (`0` warnings, `0` errors) and `15/15` passing xUnit tests.

### Phase 8C.2B — Windows Runtime Verification & NSSOFT SQL Discovery *(Next — Roommate's Windows Laptop)*
1. Execute `audit/sql-discovery/01`–`07` against restored/isolated `THOMAS_TRADERS_TEST` in SSMS; redact hostnames/paths.
2. Verify WPF UI (`MainWindow`, `ProductsWindow`, `ActivityLogsWindow`, `SyncStatusWindow`), `--minimized`/tray startup, `OnClosing` clean exit, and `DryRun` / `Development` sync against `THOMAS_TRADERS_TEST` + isolated Firebase Emulator.
3. Confirm NSSOFT counter billing runs cleanly alongside connector polling.

### Phase 8C.3 — Remote Reliability, Scoped Render Endpoints & Verified Inventory Ledger *(Approval-Gated)*
1. Implement scoped connector endpoints on `otp_server_dev` (remove `serviceAccount.json` from shop PC; enable `systemHealth/posConnector` ingestion + rate-limited Resend/FCM sustained-failure alerts; transactional `expectedRevision` enforcement).
2. Add bounded `%ProgramData%\ThomasMart\` SQLite WAL outbox + `ProcessedEvents` ledger and migrate SQL credentials to DPAPI + least-privilege SQL login.
3. Based on verified Phase 8C.2B SQL discovery CSVs, implement idempotent signed-delta stock ledger (`inventoryAdjustments`), stale-inventory checkout pause gate, verified category mapping, and (if approved) validated `PENDING_POS_CREATE` allocation.

### Phase 8C.4 — Coordinated Production Cutover *(Explicit Owner Approval Required)*
1. Backup `THOMAS_TRADERS`, export Firestore catalog, run `planPrivateProductCostMigration` dry-run.
2. Deploy `otp_server_dev`, Firestore indexes, `adminProductPrivate` migration, and candidate `firestore.rules` / `storage.rules`.
3. Roll out Phase 8C connector in `DryRun` verification on Panagudi PC before enabling live metadata/inventory sync.
