# Thomas Mart — Phase 8C.1 Remaining Blockers

**Date:** 2026-12-16  
**Status:** Phase 8C.1 Safety Foundation Complete. Stopped before SQL schema discovery, Render backend changes, or inventory/billing integration.

---

## 1. Critical Blockers Before Inventory, Billing, or Mobile Product Creation

| Blocker ID | Category | Description | Required Unblock Action |
|---|---|---|---|
| **BLK-8C1-01** | **NSSOFT SQL Schema Unknown** | Actual stock balance tables, billing headers/lines, purchases, returns, adjustments, category master tables (`ProGrpId` vs `ProStGrpId` vs `ProDeptId`), `ProId` `IDENTITY` vs counter, `NOT NULL` defaults, and SQL Server Express version remain unknown. | Run `audit/sql-discovery/01`–`07` against restored/isolated `THOMAS_TRADERS_TEST` on roommate's Windows laptop. |
| **BLK-8C1-02** | **Windows WPF & MSSQL Runtime Unverified** | `Tommart_windows.csproj` compiled cleanly cross-platform on Arch Linux (`-p:EnableWindowsTargeting=true`), but real WPF UI rendering, `OnClosing` drain under Win32 message loop, `SingleInstanceGuard` across Windows processes, and `Microsoft.Data.SqlClient` queries have not yet run on Windows. | Execute Phase W1–W3 tests from [PHASE_8C0_ARCH_LINUX_AND_WINDOWS_TEST_PLAN.md](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/PHASE_8C0_ARCH_LINUX_AND_WINDOWS_TEST_PLAN.md) on Windows laptop. |
| **BLK-8C1-03** | **Scoped Render Backend Connector Endpoints Not Implemented** | `otp_server_dev` does not yet expose connector HTTP endpoints (`/api/connector/*`) or scoped connector token auth; shop PC currently relies on `serviceAccount.json` if `FirestoreCatalogGateway` is used directly. | Owner approval to implement scoped connector routes in `otp_server_dev` and migrate shop credential boundary off `serviceAccount.json`. |
| **BLK-8C1-04** | **Durable SQLite Outbox & Rate-Limited Remote Alerting Pending** | Phase 8C.1 hardened `sync_state.json` atomically (`AtomicSyncStateStore`), while the full `%ProgramData%\ThomasMart\` SQLite outbox ledger (`ProcessedEvents`, dead-letter queue) and sustained-failure email/FCM alerts are planned for the next phase. | Implement bounded SQLite outbox + `systemHealth/posConnector` telemetry + Render rate-limited alerting after schema discovery. |
| **BLK-8C1-05** | **DPAPI SQL Credential Migration & Least-Privilege Login** | Existing hardcoded SQL credentials in `DatabaseService.cs` are preserved as instructed; production hardening requires owner-approved migration to DPAPI-encrypted `%ProgramData%\ThomasMart\config.json` and a least-privilege SQL login. | Owner approval during Windows staging setup. |
| **BLK-8C1-06** | **Live `adminProductPrivate` Migration & `ProWRate` Backfill Check** | Existing live `products` documents populated by connector v1.0.0 still contain `ProPurRate`, `ProACost`, `ProSupId`, `ProWRate` until `otp_server_dev/backend/productPrivateMigration.js` runs in coordinated cutover. | Run `planPrivateProductCostMigration` dry-run and backfill any `ProWRate`-only items before deploying locked `firestore.rules`. |
