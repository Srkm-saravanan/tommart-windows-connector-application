# Thomas Mart — Phase 8C.0 Three Architecture Approaches

**Context:** Integration for a single independent supermarket (`THOMAS_TRADERS` NSSOFT MSSQL Express on shop Windows PC ↔ Firebase / Shared Render Backend `otp_server_dev` ↔ Android & iOS apps).  
**Constraint:** Prioritize correctness, simplicity, maintainability, low resource consumption, and minimal recurring infrastructure costs. Zero Redis, Kafka, Kubernetes, microservices, or extra paid hosting.

---

## 1. Overview of the Three Approaches

### Approach A — Minimal Changes to the Existing Connector Architecture
Keep the entire codebase inside the single `Tommart_windows` WPF `.csproj` (`net10.0-windows`) talking directly to MSSQL and directly to Firestore via `Firebase/serviceAccount.json`. Patch only critical bugs in place:
- Fix `CalculateProductHash` decimal normalization and `GetProductById` query.
- Remove `DeleteAsync()` / `DELETE FROM dbo.Product` (switch to soft deactivation).
- Unify conflict resolution winner, use `SetOptions.MergeFields`, strip sensitive cost fields from `products/{id}` (optionally writing `adminProductPrivate/{id}` directly), make `sync_state.json` writes atomic, fix `MainWindow` deadlock/error display, and increase polling interval (e.g., 2s -> 15–30s).

### Approach B — Incremental Stabilization with Testable Core, Recovery & Trusted Shared Backend *(Recommended)*
Split pure synchronization, hashing, conflict resolution, outbox/checkpoint persistence, and SQL/backend repository abstractions into a platform-independent **`Tommart.Sync.Core`** class library (`net10.0`, zero WPF references), while keeping the existing **WPF application (`Tommart_windows`)** as the host process (preserving the Windows UI):
- Add durable local recovery (SQLite WAL or atomic checkpoint + local outbox/processed-events ledger in `%ProgramData%\ThomasMart\`, single-instance OS mutex, exponential-backoff reconnect, honest `systemHealth/posConnector` telemetry).
- Add a small, narrowly scoped **POS Connector API slice to the existing Render backend (`otp_server_dev`)** (or phased direct-Firestore fallback only where explicitly approved, migrating writes to `otp_server_dev`) so the shop PC no longer holds unrestricted project-wide Firebase Admin credentials and shares one transactional gate with Android/iOS for `pendingPosProductCreates`, `adminProductPrivate`, and future `inventoryAdjustments`.
- Enables full unit & integration testing natively on **Arch Linux** (`dotnet test` against `Tommart.Sync.Core` + mock SQL repositories + Firebase Local Emulator / local `otp_server_dev`) before Windows verification.

### Approach C — Complete Worker / Service Separation with WPF Monitor
Extract `Tommart.Sync.Core` into a headless **.NET 10 Windows Service** (`Microsoft.Extensions.Hosting.WindowsServices`) running 24/7 under Windows Service Control Manager (SCM), plus a separate **WPF Monitoring Client** communicating over local IPC (Named Pipes or authenticated `127.0.0.1` HTTP/gRPC), alongside the Render `otp_server_dev` connector API:
- Includes MSI/installer packaging, Windows Service account permissions (`%ProgramData%`, SQL Express login), IPC protocol versioning, and SCM auto-restart policies.

---

## 2. Detailed Comparison Across Required Dimensions

| Dimension | Approach A (Minimal In-Place Patches) | Approach B (Incremental Core + Recovery + Shared Backend) *(Recommended)* | Approach C (Windows Service + WPF IPC Monitor) |
|---|---|---|---|
| **Development Effort** | **Low (1–2 weeks):** Fast surgical fixes inside `SynchronizationService.cs`, `DatabaseService.cs`, and `MainWindow.xaml.cs`. | **Moderate (2.5–4 weeks):** Cleanly separates `Tommart.Sync.Core` (`net10.0`), adds durable SQLite/atomic outbox + tests, and adds ~3–4 scoped connector routes to existing `otp_server_dev`. | **High (5–7 weeks):** Everything in Approach B **plus** Windows Service host, IPC server/client protocol, dual-process lifecycle, service installer/scripts, and IPC security/auth. |
| **Maintenance Complexity** | **Medium-High long term:** Sync logic stays coupled to `net10.0-windows` WPF; cannot run automated CI tests on Linux; future billing/inventory sync will tangle further with UI code-behind. | **Low-Medium:** Single Windows process to run/update; clean separation between WPF UI and testable sync engine; shared backend enforces one set of rules for Android, iOS, and POS. | **High:** Two Windows executables/processes to deploy, upgrade, and debug; shop owner/technician must manage `services.msc`, Event Viewer, and IPC connection failures. |
| **Runtime Memory & CPU** | **Low (~60–110 MB RAM, <2% CPU)** once 2s polling is relaxed; still spikes on full-table scans if watermark/CT isn't added. | **Low (~70–130 MB RAM, <2% CPU):** Single process; incremental SQL watermark/Change Tracking + coalesced sync queue avoids repeated 58-column full-table loads. | **Slightly higher (~100–170 MB RAM across 2 processes):** Service + WPF monitor + IPC serialization overhead; negligible CPU when idle. |
| **Firebase Read / Write Costs** | **Medium-Low** once verify-reads and 2s writes are fixed, **but** still relies on `Collection("products").Listen()` (full collection read on every app restart). | **Lowest / Most Predictable:** Only changed products pushed; no verify `GetSnapshotAsync()`; delta/cursor endpoints on `otp_server_dev` avoid downloading the entire `products` collection on every restart (`updatedAtMillis > lastCursor` + `pendingPosProductCreates` query). | **Same as Approach B** for Firebase reads/writes. |
| **Reliability During Network or Power Failures** | **Weak-Moderate:** Atomic `sync_state.json` helps metadata, **but** without a durable outbox/idempotency ledger, mid-batch power loss or multi-hour internet outage cannot safely replay inventory/POS-create events without duplicates or drift. | **High:** Durable SQLite/atomic outbox + deterministic `eventId` idempotency + backoff reconnect survives internet drops and power cuts cleanly; resumes pending deltas on WPF relaunch. | **Highest for unattended crashes:** Same durable recovery as B, **plus** SCM auto-restarts the worker even if no user is logged into Windows (provided PC is powered on). |
| **Compatibility with Shared Backend (`otp_server_dev`)** | **Poor / Fragile:** Direct Firestore writes bypass `otp_server_dev` (`revision`, `catalogIdentifierIndex`, `inventoryAdjustments`, `adminProductPrivate` coordination, capability gates). Risk of overwriting mobile Admin edits. | **Native & Authoritative:** Connector talks to scoped `otp_server_dev` endpoints (or backend-aligned contract), participating cleanly in `revision`, `PENDING_POS_CREATE`, `adminProductPrivate`, `systemHealth/posConnector`, and `inventoryAdjustments`. | **Native & Authoritative:** Same backend integration as Approach B. |
| **Testing Feasibility on Arch Linux** | **Poor:** `Tommart_windows.csproj` targets `net10.0-windows` (`UseWPF=true`), which **cannot build or run `dotnet test` natively on Arch Linux** without splitting out non-WPF code. | **Excellent:** `Tommart.Sync.Core` + `Tommart.Sync.Tests` target cross-platform `net10.0`; full unit, conflict, outbox crash-recovery, and Render/Firestore emulator tests run directly on Arch Linux! | **Good for core, harder for IPC/SCM:** Core tests run on Arch Linux, but Windows Service SCM/Named Pipe IPC parts still only run on Windows. |
| **Windows Verification Requirements** | High manual testing burden on roommate's Windows laptop because almost no logic can be unit-tested on Linux beforehand. | Focused Windows validation: WPF UI binding/smoke test, DPAPI config encryption, and `Microsoft.Data.SqlClient` queries against restored `THOMAS_TRADERS_TEST` (all core sync logic already proven on Linux). | Heavy Windows validation: everything in Approach B **plus** Windows Service install/uninstall, LocalSystem/service-user file & SQL permissions, sleep/wake, and IPC reconnect tests. |
| **Suitability for a Single Independent Supermarket** | **Insufficient for Phase 8:** Works for basic metadata experiments, fails safety/recovery/security guarantees needed once live inventory and mobile admin edits coexist. | **Optimal Fit:** Matches store size and budget ($0 extra infra beyond existing Render + Firebase), runs as one familiar desktop app (with optional tray minimize / startup shortcut), and still gives production-grade data safety. | **Overengineered for Stage 1:** Unnecessary operational complexity for a shop where the billing PC is typically attended or shut down at night, though easy to adopt *later* because Approach B already extracts `Tommart.Sync.Core`. |

---

## 3. Recommendation: **Approach B**

**Why Approach B is the simplest architecture that satisfies correctness and recovery guarantees:**

1. **Testability on Arch Linux:** Extracting `Tommart.Sync.Core` (`net10.0`) lets us rigorously verify hashing, conflict rules, idempotency, outbox crash recovery, and Render API payloads on Arch Linux before touching the roommate's Windows laptop.
2. **Zero Extra Paid Infrastructure:** Uses the store PC + existing Render `otp_server_dev` + existing Firebase project. No Redis, Kafka, Kubernetes, or new cloud services.
3. **Strong Security & Single Source of Truth:** Moving cloud writes behind scoped Render connector endpoints eliminates raw `serviceAccount.json` admin keys from the shop PC and prevents the connector from bypassing `revision`, `catalogIdentifierIndex`, `adminProductPrivate`, and `inventoryAdjustments`.
4. **Upgrade Path Without Lock-In:** Because `Tommart.Sync.Core` has zero WPF dependencies, if the supermarket owner later installs a dedicated 24/7 back-office server and wants headless background execution (Approach C), wrapping `Tommart.Sync.Core` in a `BackgroundService` takes days instead of a rewrite.
