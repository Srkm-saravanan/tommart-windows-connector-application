using Tommart.Sync.Core.Models;

namespace Tommart.Sync.Core.Services
{
    public enum ConnectorErrorCategory
    {
        NONE = 0,
        SQL_CONNECTION = 1,
        CLOUD_CONNECTION = 2,
        CORRUPT_CHECKPOINT = 3,
        SNAPSHOT_ANOMALY = 4,
        CONFLICT_QUARANTINE = 5,
        ENVIRONMENT_BOUNDARY = 6,
        UNKNOWN = 7
    }

    /// <summary>
    /// Source-verified telemetry snapshot compatible with otp_server_dev/backend/posConnectorHealth.js.
    /// Never reports a healthy heartbeat as proof of accurate inventory.
    /// </summary>
    public sealed class ConnectorHealthTelemetry
    {
        public bool Connected { get; init; }
        public string Status { get; init; } = "NOT_CONNECTED";
        public long? LastHeartbeatAtMillis { get; init; }
        public long? LastCatalogSyncAtMillis { get; init; }

        // Mandatory invariant until verified Phase 8C.3 stock ledger:
        public long? LastInventorySyncAtMillis => null;
        public bool InventorySyncImplemented => false;
        public bool MetadataSyncOnly => true;

        public int PendingEventCount { get; init; }
        public int FailedEventCount { get; init; }
        public int UnresolvedConflictCount { get; init; }
        public string ProtocolVersion { get; init; } = "8c.2a";
        public string ConnectorVersion { get; init; } = "1.0.0-phase8c2a";
        public string LifecycleState { get; init; } = "Stopped";
        public string ExecutionMode { get; init; } = "DryRun";
        public string LastErrorCategory { get; init; } = "NONE";
        public string? LastError { get; init; }

        public IReadOnlyDictionary<string, object?> ToFirestoreDocumentMap() =>
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["connected"] = Connected,
                ["status"] = Status,
                ["lastHeartbeatAtMillis"] = LastHeartbeatAtMillis,
                ["lastCatalogSyncAtMillis"] = LastCatalogSyncAtMillis,
                ["lastInventorySyncAtMillis"] = null,
                ["inventorySyncImplemented"] = false,
                ["metadataSyncOnly"] = true,
                ["pendingEventCount"] = PendingEventCount,
                ["failedEventCount"] = FailedEventCount,
                ["unresolvedConflictCount"] = UnresolvedConflictCount,
                ["protocolVersion"] = ProtocolVersion,
                ["connectorVersion"] = ConnectorVersion,
                ["lifecycleState"] = LifecycleState,
                ["executionMode"] = ExecutionMode,
                ["lastErrorCategory"] = LastErrorCategory,
                ["lastError"] = LastError
            };

        public static ConnectorHealthTelemetry Build(
            SyncLifecycleState lifecycleState,
            SyncExecutionMode executionMode,
            bool sqlConnected,
            bool cloudConnected,
            DateTimeOffset? nowUtc,
            DateTimeOffset? lastCatalogSyncUtc,
            int pendingEventCount,
            int failedEventCount,
            int unresolvedConflictCount,
            ConnectorErrorCategory errorCategory,
            string? rawErrorMessage)
        {
            long nowMs = (nowUtc ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds();
            long? catalogMs = lastCatalogSyncUtc?.ToUnixTimeMilliseconds();
            string? sanitizedError = string.IsNullOrWhiteSpace(rawErrorMessage)
                ? null
                : LogSanitizer.Sanitize(rawErrorMessage, 240);

            bool hasFailure =
                lifecycleState == SyncLifecycleState.Faulted ||
                lifecycleState == SyncLifecycleState.SafeRecovery ||
                failedEventCount > 0 ||
                errorCategory != ConnectorErrorCategory.NONE ||
                !string.IsNullOrWhiteSpace(sanitizedError);

            bool connected = lifecycleState != SyncLifecycleState.Stopped && sqlConnected && cloudConnected;

            // Maps cleanly to posConnectorHealth.js status checks:
            // rawStatus === 'ERROR' || Boolean(raw.lastError) || failedEventCount > 0
            string mappedBackendStatus = hasFailure
                ? "ERROR"
                : !connected
                    ? "NOT_CONNECTED"
                    : "HEALTHY";

            return new ConnectorHealthTelemetry
            {
                Connected = connected,
                Status = mappedBackendStatus,
                LastHeartbeatAtMillis = nowMs,
                LastCatalogSyncAtMillis = catalogMs,
                PendingEventCount = Math.Max(0, pendingEventCount),
                FailedEventCount = Math.Max(0, failedEventCount),
                UnresolvedConflictCount = Math.Max(0, unresolvedConflictCount),
                LifecycleState = lifecycleState.ToString(),
                ExecutionMode = executionMode.ToString(),
                LastErrorCategory = errorCategory.ToString(),
                LastError = sanitizedError
            };
        }
    }
}
