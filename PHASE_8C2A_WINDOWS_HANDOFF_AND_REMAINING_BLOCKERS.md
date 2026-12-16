# Thomas Mart — Phase 8C.2A Windows Handoff & Remaining Blockers

**Next Phase:** Phase 8C.2B (Isolated Windows Runtime Verification & NSSOFT SQL Discovery on roommate's Windows laptop).  
**Rule:** Stop after Phase 8C.2A. Do not perform inventory or billing integration until SQL schema discovery completes.

---

## 1. Windows Laptop Handoff Checklist (Phase 8C.2B)

1. **Isolated SQL Database Preparation:**
   - Restore a sanitized backup of `THOMAS_TRADERS` as **`THOMAS_TRADERS_TEST`** (or use a synthetic test database) on the Windows laptop's SQL Server Express instance. **Never** run experiments against the live Panagudi store database.
2. **Execute Read-Only SQL Discovery (`audit/sql-discovery/01`–`07`):**
   - Run scripts `01` through `07` in SSMS against `THOMAS_TRADERS_TEST` (Results to Grid -> Save As `.csv`).
   - Redact `ServerName`/`MachineName` and local paths before sharing CSV results back for Phase 8C.3 planning.
3. **Verify WPF Desktop & Safety Boundary:**
   - Launch `Tommart_windows` pointing to `THOMAS_TRADERS_TEST` and isolated Firebase Local Emulator (`FIRESTORE_EMULATOR_HOST=127.0.0.1:8080`, `GCLOUD_PROJECT=demo-tommart-dev`).
   - Verify `ExecutionBoundaryGuard` **blocks** `jose-fdb42` and `THOMAS_TRADERS` by default.
   - Verify `MainWindow` dashboard cards (SQL status, Cloud status, Last sync, Dry-Run badge, quarantined count, Recent Activity, `"View all"` logs), `SyncNow` overlap prevention, `--minimized` startup flag, and clean `OnClosing` exit (`<= 5s`).
   - Verify `ProductsWindow` displays `ProId` under `"ID"` and loads cleanly.
4. **Verify `RepeatableRead` Snapshot & NSSOFT Co-Existence:**
   - Run `DryRun` and `Development` catalog sync against `THOMAS_TRADERS_TEST` and verify zero locking contention or errors while running sample NSSOFT billing operations in the isolated test environment.

---

## 2. Remaining Blockers Before Live Store Deployment

| Blocker | Status | Required Resolution |
|---|---|---|
| **BLK-8C2A-01: NSSOFT SQL Schema Unknown** | Blocked until 8C.2B | Run `audit/sql-discovery/01`–`07` on Windows to discover stock, billing, purchase, return, category master tables, and `ProId` `IDENTITY`/defaults. |
| **BLK-8C2A-02: Windows WPF & `SqlClient` Runtime Unverified** | Blocked until 8C.2B | Execute Windows laptop verification checklist above (WPF runtime, `RepeatableRead` query, tray/Task Scheduler behavior). |
| **BLK-8C2A-03: Scoped Render Backend Connector Endpoints (`otp_server_dev`)** | Planned (Deferred to 8C.3) | Add authenticated `/api/connector/*` routes on `otp_server_dev` with transactional `expectedRevision` checks, `systemHealth/posConnector` ingestion, and rate-limited Resend/FCM sustained-failure alerts; remove `serviceAccount.json` from shop PC. |
| **BLK-8C2A-04: Bounded SQLite Outbox & DPAPI Config** | Planned (Deferred to 8C.3) | Add `%ProgramData%\ThomasMart\` SQLite WAL outbox + `ProcessedEvents` table and migrate SQL credentials to Windows DPAPI + least-privilege SQL login with owner approval. |
| **BLK-8C2A-05: Live `adminProductPrivate` Migration** | Gated until cutover | Execute `planPrivateProductCostMigration` dry-run and backfill `ProWRate`-only products before enabling production sync or locked `firestore.rules`. |
