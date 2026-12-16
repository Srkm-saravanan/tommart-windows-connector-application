using System;
using System.Threading;
using System.Threading.Tasks;
using Tommart.Sync.Core.Models;
using Tommart.Sync.Core.Services;
using Tommart_windows.Data;
using Tommart_windows.Firebase;

namespace Tommart_windows.Services
{
    public class SynchronizationService : IAsyncDisposable
    {
        private readonly SafeSyncEngine _engine;

        public event Action<string>? AutoSyncStatusChanged;
        public event Action<SyncLifecycleState, string>? LifecycleStateChanged;

        public bool IsAutoSyncRunning => _engine.IsAutoSyncRunning;
        public SyncLifecycleState LifecycleState => _engine.LifecycleState;
        public SyncExecutionMode ExecutionMode { get; }
        public DateTimeOffset? LastSuccessfulCatalogSyncUtc => _engine.LastSuccessfulCatalogSyncUtc;
        public ConnectorErrorCategory LastErrorCategory => _engine.LastErrorCategory;
        public string? LastErrorMessage => _engine.LastErrorMessage;
        public int UnresolvedConflictCount => _engine.UnresolvedConflictCount;

        public SynchronizationService(
            DatabaseService databaseService,
            FirebaseService firebaseService,
            SyncExecutionOptions? options = null,
            bool allowAuthorizedReadOnlyLiveDryRun = false)
        {
            if (databaseService == null)
            {
                throw new ArgumentNullException(nameof(databaseService));
            }

            if (firebaseService == null)
            {
                throw new ArgumentNullException(nameof(firebaseService));
            }

            SyncExecutionOptions effectiveOptions = options ?? new SyncExecutionOptions
            {
                Mode = SyncExecutionMode.DryRun
            };

            if (firebaseService.IsBlockedByBoundary)
            {
                throw new InvalidOperationException(firebaseService.BoundaryReason);
            }

            BoundaryValidationResult sqlBoundary = ExecutionBoundaryGuard.ValidateSqlTarget(
                effectiveOptions,
                databaseService.GetTargetDatabaseName(),
                allowAuthorizedReadOnlyLiveDryRun);
            if (!sqlBoundary.IsAllowed)
            {
                throw new InvalidOperationException(sqlBoundary.Reason);
            }

            var firestoreDb = firebaseService.GetFirestore()
                ?? throw new InvalidOperationException("Firestore database is not initialized.");

            ExecutionMode = effectiveOptions.Mode;

            _engine = new SafeSyncEngine(
                databaseService,
                new FirestoreCatalogGateway(firestoreDb),
                new AtomicSyncStateStore(),
                new ActivityLoggerAdapter(),
                effectiveOptions);

            _engine.AutoSyncStatusChanged += msg => AutoSyncStatusChanged?.Invoke(msg);
            _engine.LifecycleStateChanged += (state, msg) => LifecycleStateChanged?.Invoke(state, msg);
        }

        public ConnectorHealthTelemetry GetHealthTelemetry(
            bool sqlConnected,
            bool cloudConnected,
            int pendingEventCount = 0,
            int failedEventCount = 0) =>
            _engine.GetHealthTelemetry(sqlConnected, cloudConnected, pendingEventCount, failedEventCount);

        public Task<SyncResult> RunSynchronizationAsync(CancellationToken cancellationToken = default) =>
            _engine.RunSynchronizationAsync(cancellationToken);

        public Task StartAutoSyncAsync(CancellationToken cancellationToken = default) =>
            _engine.StartAutoSyncAsync(cancellationToken);

        public Task StopAutoSyncAsync(CancellationToken timeoutToken = default) =>
            _engine.StopAutoSyncAsync(timeoutToken);

        public async Task<int> RunInitialSynchronizationAsync(CancellationToken cancellationToken = default)
        {
            SyncResult result = await RunSynchronizationAsync(cancellationToken).ConfigureAwait(false);
            if (!result.Success)
            {
                throw new Exception(result.Message);
            }

            return result.TotalChanges;
        }

        public ValueTask DisposeAsync() => _engine.DisposeAsync();
    }
}
