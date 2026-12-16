# Thomas Mart — Phase 8C.2A Shop-Manager UI & Remote Monitoring Report

**Audience:** Supermarket manager in Panagudi (local WPF desktop) & developers in Chennai (existing Android/iOS POS Connector Health screen).

---

## 1. Shop-Manager WPF Dashboard Improvements

Updated [MainWindow.xaml](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml), [MainWindow.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/MainWindow.xaml.cs), and [App.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml.cs) while preserving the existing dark WPF layout:

- **Clear SQL & Cloud Status:** Live `SqlStatusText`/`SqlDbNameText`/`SqlCheckedText` and `CloudStatusText`/`CloudTargetText`/`CloudSubStatusText` cards reflect `"Connected"`, `"Unchecked"`, `"Not configured"`, or `"Guarded"` (when `ExecutionBoundaryGuard` blocks production targets).
- **Last Successful Sync & Mode Clarity:** `SyncEngineStatusText`, `SyncEngineDetailText`, and `SyncModeBadgeText` clearly display `"MODE: DRY-RUN (NO WRITES)"`, `"Last sync: <timestamp>"` / `"Last sync: Never"`, or `"SAFE RECOVERY"`.
- **Large Understandable Sync Now Button & Overlap Guard:** `SyncNowButton` (`MinWidth="190"`, `Padding="22,12"`, `FontSize="14"`) disables both `SyncNowButton` and `AutoSyncToggle` while a sync is in flight (`_isManualSyncInFlight` + `SafeSyncEngine` `SemaphoreSlim`).
- **Plain-Language Guidance & Sanitized Logs:** `NextStepText` explains active mode, safety recovery, and errors in plain language. Recent Activity cards pull from `ActivityLogService.Load()`, `"View all"` opens `ActivityLogsWindow`, and [LogSanitizer.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/LogSanitizer.cs) redacts passwords, user IDs, server strings, bearer tokens, and PEM keys across a bounded `5,000`-entry retention cap.
- **Tray / Startup Preparation:** [App.xaml.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/App.xaml.cs) parses `--minimized` for future Windows Task Scheduler login startup; full Windows `NotifyIcon` / tray runtime testing is deferred to Phase 8C.2B on Windows. *(No Windows WPF runtime execution was performed on Arch Linux.)*

---

## 2. Remote Monitoring Contract (Existing Android/iOS POS Connector Health Screen Only)

No separate developer portal or remote-control app is proposed. The connector publishes telemetry compatible with `otp_server_dev/backend/posConnectorHealth.js` (`getPosConnectorHealth` -> `systemHealth/posConnector`):

### 2.1 Existing Backend Fields Mapped Directly
| Field (`systemHealth/posConnector`) | `ConnectorHealthTelemetry` Source | Behavior in `posConnectorHealth.js` |
|---|---|---|
| `connected` (`bool`) | `lifecycleState != Stopped && sqlConnected && cloudConnected` | Controls `NOT_CONNECTED` vs active health checks. |
| `status` (`string`) | `"ERROR"` on fault/safe-recovery/quarantine/error; `"HEALTHY"` when running clean; `"NOT_CONNECTED"` when stopped | `posConnectorHealth.js:61-86` maps `"ERROR"` / `STALE` (>5 min) / `"HEALTHY"`. |
| `lastHeartbeatAtMillis` (`long`) | Current UTC epoch ms | Freshness check against `STALE_HEARTBEAT_THRESHOLD_MS` (`300000` ms). |
| `lastCatalogSyncAtMillis` (`long?`) | `LastSuccessfulCatalogSyncUtc` | Distinct from heartbeat timestamp. |
| `lastInventorySyncAtMillis` | **`null` (mandatory)** | Never inferred from heartbeat. |
| `inventorySyncImplemented` | **`false` (mandatory)** | Truthful disclosure until Phase 8C.3 stock ledger. |
| `metadataSyncOnly` | **`true` (mandatory)** | Matches `CONNECTED_METADATA_DISCLOSURE_NOTE`. |
| `pendingEventCount` / `failedEventCount` | Local queue / error counters | Surfaced in Android/iOS POS Health card. |
| `protocolVersion` | `"8c.2a"` | Displayed on POS Health card. |
| `lastError` (`string?`) | `LogSanitizer.Sanitize(...)` | Triggers `ERROR` status without leaking credentials/SQL strings. |

### 2.2 Additive Fields Requiring Later Backend/UI Approval (Phase 8C.3)
When scoped Render endpoints are added in Phase 8C.3, `posConnectorHealth.js` can optionally expose these additive fields already included in `ConnectorHealthTelemetry.ToFirestoreDocumentMap()`:
- `connectorVersion` (`string`)
- `lifecycleState` (`"Stopped" | "Starting" | "Running" | "Stopping" | "SafeRecovery" | "Faulted"`)
- `executionMode` (`"DryRun" | "Development" | "FutureProduction"`)
- `unresolvedConflictCount` (`int`)
- `lastErrorCategory` (`"NONE" | "SQL_CONNECTION" | "CLOUD_CONNECTION" | "CORRUPT_CHECKPOINT" | "SNAPSHOT_ANOMALY" | "CONFLICT_QUARANTINE" | "ENVIRONMENT_BOUNDARY" | "UNKNOWN"`)

**Remote Security Boundary:** No unrestricted remote SQL execution, credential inspection, or custom remote-control protocol will be built. Shop-PC troubleshooting uses separately authorized remote desktop access when needed.
