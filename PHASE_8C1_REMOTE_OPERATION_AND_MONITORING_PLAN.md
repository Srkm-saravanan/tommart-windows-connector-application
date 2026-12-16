# Thomas Mart — Phase 8C.1 Remote Operation & Monitoring Plan

**Operational Reality:** Developers operate from **Chennai** while the store operates in **Panagudi**. Physical counter billing (NSSOFT) must continue uninterrupted even if internet, Render, Firebase, or the connector fails.  
**Status:** Architectural design plan for Phase 8C.2/8C.3 (zero backend changes or extra paid infrastructure introduced in Phase 8C.1).

---

## 1. Unattended Reliability & Recovery Architecture (Future Checkpoints)

1. **Single Active Connector Enforcement:**
   - Local OS named mutex (`Global\ThomasMartSyncConnector` — implemented in Phase 8C.1) prevents two instances on the shop PC.
   - Future cloud lease (`systemHealth/posConnector.connectorInstanceId` + `leaseExpiresAtMillis`) prevents two different shop PCs from syncing simultaneously.
2. **Bounded Durable Outbox (SQLite WAL in `%ProgramData%\ThomasMart\`):**
   - Persist pending outbound cloud mutations and inbound SQL mutations in a bounded SQLite outbox (`maxPendingEvents` cap + dead-letter quarantine table for poison events) so power cuts or multi-hour internet outages resume cleanly on restart.
3. **Stable Event Identifiers & Cross-System Idempotency:**
   - Every movement/sync event carries a deterministic `eventId` (e.g., `pos:bill:<billId>:line:<lineNo>` or `catalog:<proId>:<hash>`).
   - SQL side commits stock/state mutation + `ProcessedEvents(EventId)` inside a single `SqlTransaction`.
   - Cloud side (`otp_server_dev`) checks `idempotencyKeys` inside a Firestore transaction before mutating `products`, `adminProductPrivate`, or `inventoryAdjustments`.
4. **Capped Exponential Backoff & Automatic Listener Recovery:**
   - Network/Render/Firestore failures retry with capped exponential backoff + jitter (implemented for listener recovery in `SafeSyncEngine.ReconnectCloudListenerAsync`: `2s -> 4s -> ... -> 60s`).
   - Sustained failure degrades connector health cleanly without blocking NSSOFT counter billing.

---

## 2. Truthful POS Heartbeat & Remote Diagnostics (`systemHealth/posConnector`)

Aligned with `otp_server_dev/backend/posConnectorHealth.js` (`getPosConnectorHealth`):

| Telemetry Field | Purpose & Safety Rule |
|---|---|
| `connected` / `status` | `HEALTHY`, `DEGRADED`, `SAFE_RECOVERY`, `ERROR`, `OFFLINE`. |
| `protocolVersion` / `connectorVersion` | Exact connector build & schema version (e.g., `"8c.1"`). |
| `lastHeartbeatAtMillis` | Periodic heartbeat timestamp (60s cadence). |
| `lastCatalogSyncAtMillis` | Timestamp of last **verified** successful catalog sync (distinct from heartbeat). |
| `lastInventorySyncAtMillis` | Remains `null` (`inventorySyncImplemented: false`, `metadataSyncOnly: true`) until Phase 8C.3 verified stock ledger is active. **A healthy heartbeat MUST NEVER be reported as proof of accurate inventory.** |
| `pendingEventCount` / `failedEventCount` | Current outbox depth and dead-letter/unresolved conflict counts. |
| `unresolvedConflictCount` | Count of items requiring owner/admin review. |
| `lastErrorCategory` / `lastErrorSummary` | Sanitized category enum (`SQL_UNREACHABLE`, `CLOUD_TIMEOUT`, `CORRUPT_CHECKPOINT`, `INVALID_PRO_ID`, `CONFLICT_QUARANTINE`) + non-secret summary. **Never includes SQL connection strings, passwords, hostnames, or customer PII.** |

---

## 3. Rate-Limited Failure Alerting (Existing Infrastructure Only)

- **Channel:** Reuse existing `otp_server_dev` + Resend email / Admin FCM push infrastructure (zero new paid monitoring services).
- **Rate-Limiting & Anti-Noise Policy:**
  - Trigger alert only after sustained degradation (e.g., `SAFE_RECOVERY` entered immediately, or `ERROR` / stale heartbeat persisting `>= 10–15 minutes` during configured store open hours).
  - Deduplicate alerts per incident episode (`cooldown >= 60 minutes` via Firestore `systemHealth/posConnectorAlertState`) and send one recovery confirmation email/notification when restored.

---

## 4. Strict Boundaries on Remote Corrective Operations

1. **No Unrestricted Remote SQL Execution:** Neither `otp_server_dev`, Firebase, nor any mobile/web Admin screen may ever accept or execute arbitrary SQL queries or raw connection commands on the Panagudi shop PC.
2. **No Exposed Credentials:** Remote diagnostics never return SQL passwords, `serviceAccount.json`, DPAPI keys, or raw machine paths.
3. **Authenticated, Narrow, Auditable Corrective Actions (Future & Separately Approved Only):**
   - Only pre-defined, allowlisted commands may ever be supported (e.g., `REQUEST_DRY_RUN_RESYNC`, `PAUSE_ONLINE_CHECKOUT`, `REBUILD_SAFE_BASELINE_FROM_SQL`, `RETRY_FAILED_OUTBOX_EVENT`), authenticated via `OWNER` grant on `otp_server_dev`, logged to `securityAuditLogs`, and executed only after explicit owner approval.
4. **Failure Isolation Rule:**
   - Any connector crash, corrupt checkpoint, or sustained sync error **must**: (a) leave NSSOFT physical billing completely untouched, (b) enter `SafeRecovery` / pause unsafe online checkout when inventory is active and stale, and (c) **never** attempt automated destructive recovery or restore old SQL backups over newer supermarket transactions.
