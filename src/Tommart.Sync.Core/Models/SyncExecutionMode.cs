namespace Tommart.Sync.Core.Models
{
    public enum SyncExecutionMode
    {
        /// <summary>
        /// Inspects SQL and cloud state and logs proposed operations without performing any SQL or cloud writes.
        /// </summary>
        DryRun = 0,

        /// <summary>
        /// Executes safe catalog-only synchronization against isolated development/emulator resources.
        /// </summary>
        Development = 1,

        /// <summary>
        /// Fail-closed in Phase 8C.1 until SQL schema discovery and Phase 8C.2/8C.3 verification are complete.
        /// </summary>
        FutureProduction = 2
    }

    public enum SyncLifecycleState
    {
        Stopped = 0,
        Starting = 1,
        Running = 2,
        Stopping = 3,
        SafeRecovery = 4,
        Faulted = 5
    }

    public sealed class SyncExecutionOptions
    {
        public SyncExecutionMode Mode { get; init; } = SyncExecutionMode.DryRun;

        /// <summary>
        /// Explicitly gated until Phase 8C.2 SQL schema discovery and Windows verification succeed.
        /// </summary>
        public bool AllowFutureProduction { get; init; } = false;

        /// <summary>
        /// Phase 8C.1 keeps physical inventory and billing sync strictly disabled.
        /// </summary>
        public bool InventoryAndBillingSyncEnabled { get; init; } = false;

        /// <summary>
        /// Phase 8C.1 keeps mobile-to-POS product creation blocked until ProId/defaults/FKs are verified.
        /// </summary>
        public bool MobileProductCreationToPosEnabled { get; init; } = false;

        /// <summary>
        /// Configurable incremental SQL check interval (default 20s; bounded 15..300s unless test override is enabled).
        /// </summary>
        public TimeSpan IncrementalPollInterval { get; init; } = TimeSpan.FromSeconds(20);

        public bool AllowShortTestInterval { get; init; } = false;

        public TimeSpan InitialReconnectDelay { get; init; } = TimeSpan.FromSeconds(2);
        public TimeSpan MaxReconnectDelay { get; init; } = TimeSpan.FromSeconds(60);

        public string OriginWriteToken { get; init; } = $"connector-{Guid.NewGuid():N}";

        public TimeSpan GetEffectivePollInterval()
        {
            if (AllowShortTestInterval && IncrementalPollInterval > TimeSpan.Zero)
            {
                return IncrementalPollInterval;
            }

            if (IncrementalPollInterval < TimeSpan.FromSeconds(15))
            {
                return TimeSpan.FromSeconds(15);
            }

            if (IncrementalPollInterval > TimeSpan.FromSeconds(300))
            {
                return TimeSpan.FromSeconds(300);
            }

            return IncrementalPollInterval;
        }
    }
}
