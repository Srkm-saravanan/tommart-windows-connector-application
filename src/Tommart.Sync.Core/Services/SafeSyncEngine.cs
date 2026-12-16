using System.Globalization;
using System.Threading.Channels;
using Tommart.Sync.Core.Models;
using Tommart_windows.Models;
using Tommart_windows.Services;

namespace Tommart.Sync.Core.Services
{
    public sealed class SafeSyncEngine : IAsyncDisposable
    {
        private readonly ISqlProductRepository _sqlRepository;
        private readonly ICloudCatalogGateway _cloudGateway;
        private readonly ISyncStateStore _stateStore;
        private readonly IActivityLogger _activityLogger;
        private readonly SyncExecutionOptions _options;

        private readonly SemaphoreSlim _syncLock = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim _lifecycleLock = new SemaphoreSlim(1, 1);

        private CancellationTokenSource? _autoSyncCts;
        private IDisposable? _cloudListenerHandle;
        private Channel<IReadOnlyList<CloudProductChange>>? _cloudEventChannel;
        private Task? _sqlWatcherTask;
        private Task? _cloudEventWorkerTask;
        private volatile SyncLifecycleState _lifecycleState = SyncLifecycleState.Stopped;

        private DateTimeOffset? _lastSuccessfulCatalogSyncUtc;
        private ConnectorErrorCategory _lastErrorCategory = ConnectorErrorCategory.NONE;
        private string? _lastErrorMessage;
        private int _unresolvedConflictCount;

        public event Action<string>? AutoSyncStatusChanged;
        public event Action<SyncLifecycleState, string>? LifecycleStateChanged;

        public SyncLifecycleState LifecycleState => _lifecycleState;
        public bool IsAutoSyncRunning => _lifecycleState == SyncLifecycleState.Running;
        public DateTimeOffset? LastSuccessfulCatalogSyncUtc => _lastSuccessfulCatalogSyncUtc;
        public ConnectorErrorCategory LastErrorCategory => _lastErrorCategory;
        public string? LastErrorMessage => _lastErrorMessage;
        public int UnresolvedConflictCount => _unresolvedConflictCount;

        public SafeSyncEngine(
            ISqlProductRepository sqlRepository,
            ICloudCatalogGateway cloudGateway,
            ISyncStateStore stateStore,
            IActivityLogger activityLogger,
            SyncExecutionOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(sqlRepository);
            ArgumentNullException.ThrowIfNull(cloudGateway);
            ArgumentNullException.ThrowIfNull(stateStore);
            ArgumentNullException.ThrowIfNull(activityLogger);

            _options = options ?? new SyncExecutionOptions();

            bool isDryRun = _options.Mode == SyncExecutionMode.DryRun;
            _sqlRepository = new DryRunGuardedSqlRepository(sqlRepository, isDryRun);
            _cloudGateway = new DryRunGuardedCloudGateway(cloudGateway, isDryRun);
            _stateStore = stateStore;
            _activityLogger = activityLogger;
        }

        public ConnectorHealthTelemetry GetHealthTelemetry(
            bool sqlConnected,
            bool cloudConnected,
            int pendingEventCount = 0,
            int failedEventCount = 0,
            DateTimeOffset? nowUtc = null)
        {
            return ConnectorHealthTelemetry.Build(
                _lifecycleState,
                _options.Mode,
                sqlConnected,
                cloudConnected,
                nowUtc,
                _lastSuccessfulCatalogSyncUtc,
                pendingEventCount,
                failedEventCount,
                _unresolvedConflictCount,
                _lastErrorCategory,
                _lastErrorMessage);
        }

        public async Task<SyncResult> RunSynchronizationAsync(CancellationToken cancellationToken = default)
        {
            string? gateError = ValidateExecutionGate();
            if (gateError != null)
            {
                RecordError(ConnectorErrorCategory.ENVIRONMENT_BOUNDARY, gateError);
                return CreateFailureResult(gateError, _options.Mode == SyncExecutionMode.DryRun);
            }

            if (!await _syncLock.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                return new SyncResult
                {
                    Success = false,
                    IsDryRun = _options.Mode == SyncExecutionMode.DryRun,
                    WasSkippedDueToOverlap = true,
                    Message = "Synchronization is already running. Overlapping sync skipped."
                };
            }

            try
            {
                return await SynchronizeAllInternalAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _syncLock.Release();
            }
        }

        public async Task StartAutoSyncAsync(CancellationToken cancellationToken = default)
        {
            string? gateError = ValidateExecutionGate();
            if (gateError != null)
            {
                RecordError(ConnectorErrorCategory.ENVIRONMENT_BOUNDARY, gateError);
                SetLifecycleState(SyncLifecycleState.Faulted, gateError);
                throw new InvalidOperationException(gateError);
            }

            await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_lifecycleState == SyncLifecycleState.Running || _lifecycleState == SyncLifecycleState.Starting)
                {
                    return;
                }

                SetLifecycleState(SyncLifecycleState.Starting, "Preparing safe automatic synchronization...");

                SyncResult initial = await RunSynchronizationAsync(cancellationToken).ConfigureAwait(false);
                if (!initial.Success)
                {
                    SyncLifecycleState targetState = initial.IsSafeRecoveryMode
                        ? SyncLifecycleState.SafeRecovery
                        : SyncLifecycleState.Faulted;
                    SetLifecycleState(targetState, initial.Message);
                    throw new InvalidOperationException(initial.Message);
                }

                _autoSyncCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                CancellationToken loopToken = _autoSyncCts.Token;

                _cloudEventChannel = Channel.CreateBounded<IReadOnlyList<CloudProductChange>>(
                    new BoundedChannelOptions(64)
                    {
                        FullMode = BoundedChannelFullMode.Wait,
                        SingleReader = true,
                        SingleWriter = false
                    });

                _cloudEventWorkerTask = Task.Run(
                    () => ProcessCloudEventQueueAsync(_cloudEventChannel.Reader, loopToken),
                    loopToken);

                _sqlWatcherTask = Task.Run(
                    () => SqlWatcherLoopAsync(loopToken),
                    loopToken);

                StartCloudListenerWithRecovery(loopToken);

                SetLifecycleState(
                    SyncLifecycleState.Running,
                    _options.Mode == SyncExecutionMode.DryRun
                        ? "Auto Sync ON (DRY-RUN mode — zero writes)."
                        : "Auto Sync ON (Safe catalog mode — inventory & hard deletes disabled).");
            }
            catch
            {
                await CleanupAutoSyncResourcesAsync().ConfigureAwait(false);
                throw;
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        public async Task StopAutoSyncAsync(CancellationToken timeoutToken = default)
        {
            await _lifecycleLock.WaitAsync(timeoutToken).ConfigureAwait(false);
            try
            {
                if (_lifecycleState == SyncLifecycleState.Stopped)
                {
                    return;
                }

                SetLifecycleState(SyncLifecycleState.Stopping, "Stopping automatic synchronization...");
                await CleanupAutoSyncResourcesAsync().ConfigureAwait(false);
                SetLifecycleState(SyncLifecycleState.Stopped, "Auto Sync OFF.");
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        private async Task CleanupAutoSyncResourcesAsync()
        {
            try
            {
                _autoSyncCts?.Cancel();
            }
            catch
            {
            }

            try
            {
                _cloudEventChannel?.Writer.TryComplete();
            }
            catch
            {
            }

            if (_cloudListenerHandle != null)
            {
                try
                {
                    _cloudListenerHandle.Dispose();
                }
                catch
                {
                }
                _cloudListenerHandle = null;
            }

            Task?[] workers = [_sqlWatcherTask, _cloudEventWorkerTask];
            foreach (Task? worker in workers)
            {
                if (worker != null)
                {
                    try
                    {
                        await worker.ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception ex)
                    {
                        LogError(0, "System", "AutoSyncWorkerShutdownError", ex.Message);
                    }
                }
            }

            _sqlWatcherTask = null;
            _cloudEventWorkerTask = null;
            _cloudEventChannel = null;
            _autoSyncCts?.Dispose();
            _autoSyncCts = null;
        }

        private void StartCloudListenerWithRecovery(CancellationToken token)
        {
            if (token.IsCancellationRequested || _cloudEventChannel == null)
            {
                return;
            }

            try
            {
                _cloudListenerHandle?.Dispose();
                _cloudListenerHandle = _cloudGateway.StartListening(
                    async (changes, ct) =>
                    {
                        if (_cloudEventChannel != null && !ct.IsCancellationRequested && changes.Count > 0)
                        {
                            await _cloudEventChannel.Writer.WriteAsync(changes, ct).ConfigureAwait(false);
                        }
                    },
                    ex =>
                    {
                        if (!token.IsCancellationRequested)
                        {
                            RecordError(ConnectorErrorCategory.CLOUD_CONNECTION, ex.Message);
                            LogError(0, "System", "CloudListenerError", ex.Message);
                            AutoSyncStatusChanged?.Invoke("Cloud listener error: " + LogSanitizer.Sanitize(ex.Message));
                            _ = ReconnectCloudListenerAsync(token);
                        }
                    },
                    token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                RecordError(ConnectorErrorCategory.CLOUD_CONNECTION, ex.Message);
                LogError(0, "System", "CloudListenerStartError", ex.Message);
                _ = ReconnectCloudListenerAsync(token);
            }
        }

        private async Task ReconnectCloudListenerAsync(CancellationToken token)
        {
            TimeSpan delay = _options.InitialReconnectDelay;
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(delay, token).ConfigureAwait(false);
                    StartCloudListenerWithRecovery(token);
                    return;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    RecordError(ConnectorErrorCategory.CLOUD_CONNECTION, ex.Message);
                    LogError(0, "System", "CloudListenerReconnectError", ex.Message);
                    long doubledTicks = Math.Min(delay.Ticks * 2, _options.MaxReconnectDelay.Ticks);
                    delay = TimeSpan.FromTicks(doubledTicks);
                }
            }
        }

        private async Task SqlWatcherLoopAsync(CancellationToken token)
        {
            TimeSpan pollInterval = _options.GetEffectivePollInterval();
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(pollInterval, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                try
                {
                    await ProcessSqlIncrementalTickAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    RecordError(ConnectorErrorCategory.SQL_CONNECTION, ex.Message);
                    LogError(0, "System", "SqlWatcherError", ex.Message);
                    AutoSyncStatusChanged?.Invoke("SQL watcher error: " + LogSanitizer.Sanitize(ex.Message));
                }
            }
        }

        private async Task ProcessCloudEventQueueAsync(
            ChannelReader<IReadOnlyList<CloudProductChange>> reader,
            CancellationToken token)
        {
            await foreach (IReadOnlyList<CloudProductChange> batch in reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                if (batch.Count == 0 || token.IsCancellationRequested)
                {
                    continue;
                }

                await _syncLock.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    await ProcessCloudChangesBatchAsync(batch, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    RecordError(ConnectorErrorCategory.CLOUD_CONNECTION, ex.Message);
                    LogError(0, "System", "CloudBatchError", ex.Message);
                    AutoSyncStatusChanged?.Invoke("Cloud batch error: " + LogSanitizer.Sanitize(ex.Message));
                }
                finally
                {
                    _syncLock.Release();
                }
            }
        }

        private async Task<SyncResult> SynchronizeAllInternalAsync(CancellationToken cancellationToken)
        {
            bool isDryRun = _options.Mode == SyncExecutionMode.DryRun;
            var result = new SyncResult { IsDryRun = isDryRun };

            try
            {
                SyncStateLoadResult loadResult = _stateStore.LoadState();
                if (loadResult.WasCorrupt || loadResult.State.SafeRecoveryMode)
                {
                    string reason = loadResult.ErrorMessage
                                    ?? loadResult.State.SafeRecoveryReason
                                    ?? "Checkpoint state is corrupt.";
                    string details = string.IsNullOrWhiteSpace(loadResult.CorruptBackupPath)
                        ? reason
                        : $"{reason} Evidence preserved at: {loadResult.CorruptBackupPath}";

                    RecordError(ConnectorErrorCategory.CORRUPT_CHECKPOINT, details);
                    LogError(0, "System", "CorruptCheckpointRecovery", details);
                    SetLifecycleState(SyncLifecycleState.SafeRecovery, "SAFE RECOVERY MODE: " + details);

                    return new SyncResult
                    {
                        Success = false,
                        IsDryRun = isDryRun,
                        IsSafeRecoveryMode = true,
                        Message = "Entered Safe Recovery Mode because synchronization checkpoint state was corrupt or unsafe. No SQL or Firestore writes were performed. " + details
                    };
                }

                SyncStateSnapshot state = loadResult.State;
                bool stateChanged = false;

                SqlCatalogSnapshot sqlSnapshot =
                    await _sqlRepository.GetCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false);

                string? snapshotAnomaly = ValidateSnapshotCompleteness(sqlSnapshot, state, out Dictionary<string, ProductModel> sqlMap, result);
                if (snapshotAnomaly != null)
                {
                    RecordError(ConnectorErrorCategory.SNAPSHOT_ANOMALY, snapshotAnomaly);
                    LogError(0, "System", "IncompleteOrAnomalousSqlSnapshot", snapshotAnomaly);
                    SetLifecycleState(SyncLifecycleState.SafeRecovery, "SAFE RECOVERY MODE: " + snapshotAnomaly);

                    return new SyncResult
                    {
                        Success = false,
                        IsDryRun = isDryRun,
                        IsSafeRecoveryMode = true,
                        SqlProductCount = sqlSnapshot.Products.Count,
                        Message = "Entered Safe Recovery Mode due to incomplete or anomalous SQL snapshot. Cloud products were preserved with zero deactivations. " + snapshotAnomaly
                    };
                }

                IReadOnlyList<CloudProductDocument> cloudDocuments =
                    await _cloudGateway.GetAllProductsAsync(cancellationToken).ConfigureAwait(false);

                result.SqlProductCount = sqlSnapshot.Products.Count;
                result.FirestoreProductCount = cloudDocuments.Count;

                var cloudMap = new Dictionary<string, CloudProductDocument>(StringComparer.Ordinal);
                foreach (CloudProductDocument doc in cloudDocuments)
                {
                    if (!cloudMap.TryAdd(doc.DocumentId, doc))
                    {
                        result.ProductsErrors++;
                        LogError(0, doc.DocumentId, "DuplicateCloudDocumentId", $"Duplicate cloud document ID '{doc.DocumentId}'.");
                    }
                }

                var allIds = new HashSet<string>(sqlMap.Keys, StringComparer.Ordinal);
                allIds.UnionWith(cloudMap.Keys);

                foreach (string id in allIds.OrderBy(x => x, StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    bool sqlExists = sqlMap.TryGetValue(id, out ProductModel? sqlProduct);
                    bool cloudExists = cloudMap.TryGetValue(id, out CloudProductDocument? cloudDoc);
                    state.Products.TryGetValue(id, out ProductSyncCheckpoint? checkpoint);

                    if (sqlExists && cloudExists)
                    {
                        IdentityValidationResult cloudValidation = ProductIdentityValidator.ValidateCloudDocument(cloudDoc);
                        if (!cloudValidation.IsValid)
                        {
                            result.ProductsSkipped++;
                            LogSkip(sqlProduct!.ProId, sqlProduct.ProName, cloudValidation.Status.ToString(), cloudValidation.Reason);
                            continue;
                        }

                        bool changed = await ReconcileMatchingPairAsync(
                            id,
                            sqlProduct!,
                            cloudDoc!,
                            checkpoint,
                            state,
                            isDryRun,
                            result,
                            cancellationToken).ConfigureAwait(false);
                        if (changed)
                        {
                            stateChanged = true;
                        }
                        continue;
                    }

                    if (sqlExists && !cloudExists)
                    {
                        if (checkpoint != null && !checkpoint.IsArchivedInPos)
                        {
                            result.ProductsSkipped++;
                            LogSkip(
                                sqlProduct!.ProId,
                                sqlProduct.ProName,
                                "CloudMissingPreservedSql",
                                isDryRun
                                    ? "[DRY-RUN] Cloud document is missing while SQL product exists; SQL row preserved."
                                    : "Cloud document is missing while SQL product exists; SQL row preserved (automated hard-delete prohibited).");
                            continue;
                        }

                        await PushNewSqlProductToCloudAsync(
                            id,
                            sqlProduct!,
                            state,
                            isDryRun,
                            result,
                            cancellationToken).ConfigureAwait(false);
                        if (!isDryRun)
                        {
                            stateChanged = true;
                        }
                        continue;
                    }

                    if (!sqlExists && cloudExists)
                    {
                        IdentityValidationResult cloudValidation = ProductIdentityValidator.ValidateCloudDocument(cloudDoc);
                        if (!cloudValidation.IsValid)
                        {
                            result.ProductsSkipped++;
                            LogSkip(0, cloudDoc!.DocumentId, cloudValidation.Status.ToString(), cloudValidation.Reason);
                            continue;
                        }

                        if (checkpoint != null && !checkpoint.IsArchivedInPos)
                        {
                            // Double-check point lookup in SQL before soft-deactivating so a missed row never causes false deactivation.
                            int verifiedProId = cloudValidation.VerifiedProId!.Value;
                            ProductModel? pointCheck =
                                await _sqlRepository.GetProductByIdAsync(verifiedProId, cancellationToken).ConfigureAwait(false);
                            if (pointCheck != null)
                            {
                                result.ProductsSkipped++;
                                LogSkip(
                                    verifiedProId,
                                    pointCheck.ProName,
                                    "SnapshotPointCheckMismatch",
                                    "Product missing from bulk snapshot was found by point lookup; deactivation aborted.");
                                continue;
                            }

                            if (!isDryRun)
                            {
                                await _cloudGateway.SoftDeactivateProductAsync(
                                    new ProductDeactivationPayload
                                    {
                                        DocumentId = id,
                                        ProId = verifiedProId,
                                        OriginWriteToken = _options.OriginWriteToken,
                                        Reason = "Confirmed absent from complete dbo.Product snapshot and point lookup."
                                    },
                                    cancellationToken).ConfigureAwait(false);

                                checkpoint.IsArchivedInPos = true;
                                checkpoint.LastSyncedUtc = DateTimeOffset.UtcNow;
                                stateChanged = true;
                            }

                            result.ProductsSoftDeactivated++;
                            _activityLogger.Add(
                                verifiedProId,
                                cloudDoc!.Product!.ProName,
                                isDryRun ? "DryRunSoftDeactivate" : "SoftDeactivated",
                                "SQL Server",
                                "Firestore",
                                isDryRun
                                    ? "[DRY-RUN] SQL product confirmed absent; would soft-deactivate in Firestore (ProActive=false, isArchivedInPos=true)."
                                    : "SQL product confirmed absent; soft-deactivated in Firestore without hard deletion.");
                        }
                        else
                        {
                            result.ProductsSkipped++;
                            LogSkip(
                                cloudValidation.VerifiedProId!.Value,
                                cloudDoc!.Product!.ProName,
                                "BlockedMissingSqlBaseline",
                                "Cloud product has no matching SQL row and no prior baseline; SQL insertion is blocked.");
                        }
                    }
                }

                _unresolvedConflictCount = state.QuarantinedConflicts.Count;

                if (!isDryRun)
                {
                    DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
                    state.LastSuccessfulSyncUtc = nowUtc;
                    _lastSuccessfulCatalogSyncUtc = nowUtc;
                    if (stateChanged || state.LastSuccessfulSyncUtc != null)
                    {
                        _stateStore.SaveState(state);
                    }
                }
                else
                {
                    _lastSuccessfulCatalogSyncUtc = DateTimeOffset.UtcNow;
                }

                if (_unresolvedConflictCount == 0)
                {
                    ClearError();
                }
                else
                {
                    RecordError(
                        ConnectorErrorCategory.CONFLICT_QUARANTINE,
                        $"{_unresolvedConflictCount} product conflict(s) quarantined for review.");
                }

                result.TotalProcessed =
                    result.ProductsAdded +
                    result.ProductsUpdated +
                    result.ProductsUpdatedFromFirestore +
                    result.ProductsSoftDeactivated +
                    result.ProductsConflicts +
                    result.ProductsSkipped +
                    result.ProductsErrors +
                    result.ProductsUnchanged;
                result.Success = true;
                result.Message = isDryRun
                    ? "Dry-run synchronization inspection completed with zero database or cloud writes."
                    : _unresolvedConflictCount > 0
                        ? $"Safe catalog synchronization completed with {_unresolvedConflictCount} quarantined conflict(s) preserved for review."
                        : "Safe catalog synchronization completed successfully.";

                return result;
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.Message = "Synchronization cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                RecordError(ConnectorErrorCategory.UNKNOWN, ex.Message);
                LogError(0, "System", "SynchronizationFailed", ex.Message);
                return CreateFailureResult("Synchronization failed: " + LogSanitizer.Sanitize(ex.Message), isDryRun);
            }
        }

        private async Task ProcessSqlIncrementalTickAsync(CancellationToken cancellationToken)
        {
            if (!await _syncLock.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                SyncStateLoadResult loadResult = _stateStore.LoadState();
                if (loadResult.WasCorrupt || loadResult.State.SafeRecoveryMode)
                {
                    string reason = loadResult.ErrorMessage ?? loadResult.State.SafeRecoveryReason ?? "Corrupt checkpoint.";
                    RecordError(ConnectorErrorCategory.CORRUPT_CHECKPOINT, reason);
                    SetLifecycleState(SyncLifecycleState.SafeRecovery, "SAFE RECOVERY MODE: " + reason);
                    return;
                }

                SyncStateSnapshot state = loadResult.State;
                bool isDryRun = _options.Mode == SyncExecutionMode.DryRun;
                bool stateChanged = false;

                SqlCatalogSnapshot sqlSnapshot =
                    await _sqlRepository.GetCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false);

                var tickStats = new SyncResult { IsDryRun = isDryRun };
                string? snapshotAnomaly = ValidateSnapshotCompleteness(sqlSnapshot, state, out Dictionary<string, ProductModel> sqlMap, tickStats);
                if (snapshotAnomaly != null)
                {
                    RecordError(ConnectorErrorCategory.SNAPSHOT_ANOMALY, snapshotAnomaly);
                    LogError(0, "System", "IncompleteOrAnomalousSqlSnapshot", snapshotAnomaly);
                    SetLifecycleState(SyncLifecycleState.SafeRecovery, "SAFE RECOVERY MODE: " + snapshotAnomaly);
                    return;
                }

                var keysToCheck = new HashSet<string>(state.Products.Keys, StringComparer.Ordinal);
                keysToCheck.UnionWith(sqlMap.Keys);

                foreach (string id in keysToCheck.OrderBy(x => x, StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    bool sqlExists = sqlMap.TryGetValue(id, out ProductModel? sqlProduct);
                    state.Products.TryGetValue(id, out ProductSyncCheckpoint? checkpoint);

                    if (!sqlExists)
                    {
                        if (checkpoint != null && !checkpoint.IsArchivedInPos && int.TryParse(id, out int proId))
                        {
                            ProductModel? pointCheck =
                                await _sqlRepository.GetProductByIdAsync(proId, cancellationToken).ConfigureAwait(false);
                            if (pointCheck != null)
                            {
                                LogSkip(proId, pointCheck.ProName, "SnapshotPointCheckMismatch", "Point lookup found missing product; deactivation aborted.");
                                continue;
                            }

                            if (!isDryRun)
                            {
                                await _cloudGateway.SoftDeactivateProductAsync(
                                    new ProductDeactivationPayload
                                    {
                                        DocumentId = id,
                                        ProId = proId,
                                        OriginWriteToken = _options.OriginWriteToken,
                                        Reason = "Confirmed absent from complete dbo.Product snapshot during incremental watch."
                                    },
                                    cancellationToken).ConfigureAwait(false);

                                checkpoint.IsArchivedInPos = true;
                                checkpoint.LastSyncedUtc = DateTimeOffset.UtcNow;
                                stateChanged = true;
                            }

                            _activityLogger.Add(
                                proId,
                                "",
                                isDryRun ? "DryRunSoftDeactivate" : "SoftDeactivated",
                                "SQL Server",
                                "Firestore",
                                "SQL product confirmed absent during Auto Sync; soft-deactivated in cloud.");
                        }

                        continue;
                    }

                    string sqlMasterHash = ProductHashCalculator.CalculateSqlMasterHash(sqlProduct!);
                    string sqlPrivateHash = ProductHashCalculator.CalculatePrivateProductHash(sqlProduct!);

                    if (checkpoint != null &&
                        !checkpoint.IsArchivedInPos &&
                        checkpoint.SqlHash == sqlMasterHash &&
                        checkpoint.PrivateHash == sqlPrivateHash)
                    {
                        continue;
                    }

                    CloudProductDocument? cloudDoc =
                        await _cloudGateway.GetProductAsync(id, cancellationToken).ConfigureAwait(false);

                    if (cloudDoc == null || !cloudDoc.Exists)
                    {
                        await PushNewSqlProductToCloudAsync(
                            id,
                            sqlProduct!,
                            state,
                            isDryRun,
                            tickStats,
                            cancellationToken).ConfigureAwait(false);
                        if (!isDryRun)
                        {
                            stateChanged = true;
                        }
                        continue;
                    }

                    IdentityValidationResult cloudValidation = ProductIdentityValidator.ValidateCloudDocument(cloudDoc);
                    if (!cloudValidation.IsValid)
                    {
                        LogSkip(sqlProduct!.ProId, sqlProduct.ProName, cloudValidation.Status.ToString(), cloudValidation.Reason);
                        continue;
                    }

                    bool changed = await ReconcileMatchingPairAsync(
                        id,
                        sqlProduct!,
                        cloudDoc,
                        checkpoint,
                        state,
                        isDryRun,
                        tickStats,
                        cancellationToken).ConfigureAwait(false);
                    if (changed && !isDryRun)
                    {
                        stateChanged = true;
                    }
                }

                _unresolvedConflictCount = state.QuarantinedConflicts.Count;
                _lastSuccessfulCatalogSyncUtc = DateTimeOffset.UtcNow;

                if (!isDryRun && stateChanged)
                {
                    state.LastSuccessfulSyncUtc = _lastSuccessfulCatalogSyncUtc;
                    _stateStore.SaveState(state);
                }
            }
            finally
            {
                _syncLock.Release();
            }
        }

        private async Task ProcessCloudChangesBatchAsync(
            IReadOnlyList<CloudProductChange> changes,
            CancellationToken cancellationToken)
        {
            SyncStateLoadResult loadResult = _stateStore.LoadState();
            if (loadResult.WasCorrupt || loadResult.State.SafeRecoveryMode)
            {
                string reason = loadResult.ErrorMessage ?? loadResult.State.SafeRecoveryReason ?? "Corrupt checkpoint.";
                RecordError(ConnectorErrorCategory.CORRUPT_CHECKPOINT, reason);
                SetLifecycleState(SyncLifecycleState.SafeRecovery, "SAFE RECOVERY MODE: " + reason);
                return;
            }

            SyncStateSnapshot state = loadResult.State;
            bool isDryRun = _options.Mode == SyncExecutionMode.DryRun;
            bool stateChanged = false;
            var batchStats = new SyncResult { IsDryRun = isDryRun };

            foreach (CloudProductChange change in changes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (change.ChangeKind == CloudChangeKind.Removed)
                {
                    LogSkip(
                        0,
                        change.DocumentId,
                        "CloudRemovedIgnoredSqlDelete",
                        $"Cloud document '{change.DocumentId}' reported Removed; SQL row deletion is prohibited.");
                    continue;
                }

                CloudProductDocument? doc = change.Document;
                if (doc == null)
                {
                    continue;
                }

                if (string.Equals(doc.OriginWriteToken, _options.OriginWriteToken, StringComparison.Ordinal))
                {
                    continue;
                }

                IdentityValidationResult cloudValidation = ProductIdentityValidator.ValidateCloudDocument(doc);
                if (!cloudValidation.IsValid)
                {
                    LogSkip(0, change.DocumentId, cloudValidation.Status.ToString(), cloudValidation.Reason);
                    continue;
                }

                int proId = cloudValidation.VerifiedProId!.Value;
                ProductModel? sqlProduct = await _sqlRepository.GetProductByIdAsync(proId, cancellationToken).ConfigureAwait(false);
                if (sqlProduct == null)
                {
                    LogSkip(
                        proId,
                        doc.Product!.ProName,
                        "CloudOnlyBlockedSqlInsert",
                        $"Cloud document '{change.DocumentId}' has no matching SQL ProId {proId}; unsafe SQL INSERT is blocked.");
                    continue;
                }

                state.Products.TryGetValue(change.DocumentId, out ProductSyncCheckpoint? checkpoint);
                bool changed = await ReconcileMatchingPairAsync(
                    change.DocumentId,
                    sqlProduct,
                    doc,
                    checkpoint,
                    state,
                    isDryRun,
                    batchStats,
                    cancellationToken).ConfigureAwait(false);
                if (changed && !isDryRun)
                {
                    stateChanged = true;
                }
            }

            _unresolvedConflictCount = state.QuarantinedConflicts.Count;

            if (!isDryRun && stateChanged)
            {
                state.LastSuccessfulSyncUtc = DateTimeOffset.UtcNow;
                _lastSuccessfulCatalogSyncUtc = state.LastSuccessfulSyncUtc;
                _stateStore.SaveState(state);
            }
        }

        private string? ValidateSnapshotCompleteness(
            SqlCatalogSnapshot snapshot,
            SyncStateSnapshot state,
            out Dictionary<string, ProductModel> sqlMap,
            SyncResult result)
        {
            var map = new Dictionary<string, ProductModel>(StringComparer.Ordinal);
            sqlMap = map;

            if (!snapshot.IsComplete || snapshot.WasTruncated)
            {
                return snapshot.IncompleteReason ?? "SQL catalog snapshot was incomplete or truncated.";
            }

            if (snapshot.ExpectedRowCount.HasValue && snapshot.ExpectedRowCount.Value != snapshot.Products.Count)
            {
                return $"SQL snapshot row count mismatch (expected {snapshot.ExpectedRowCount.Value}, read {snapshot.Products.Count}).";
            }

            foreach (ProductModel sqlProduct in snapshot.Products)
            {
                IdentityValidationResult validation = ProductIdentityValidator.ValidateSqlProduct(sqlProduct);
                if (!validation.IsValid)
                {
                    result.ProductsErrors++;
                    LogError(sqlProduct.ProId, sqlProduct.ProName, "InvalidSqlProId", validation.Reason);
                    continue;
                }

                string key = validation.VerifiedProId!.Value.ToString(CultureInfo.InvariantCulture);
                if (!map.TryAdd(key, sqlProduct))
                {
                    result.ProductsErrors++;
                    LogError(sqlProduct.ProId, sqlProduct.ProName, "DuplicateSqlProId", $"Duplicate SQL ProId {key} ignored.");
                }
            }

            int previouslyActiveCount = state.Products.Values.Count(p => !p.IsArchivedInPos);
            if (previouslyActiveCount > 0 && map.Count == 0)
            {
                return $"Previously populated catalog ({previouslyActiveCount} active products) unexpectedly returned 0 valid rows.";
            }

            if (previouslyActiveCount >= 5)
            {
                int disappearedCount = state.Products
                    .Where(kv => !kv.Value.IsArchivedInPos && !map.ContainsKey(kv.Key))
                    .Count();

                if (disappearedCount > previouslyActiveCount / 2)
                {
                    return $"Mass disappearance anomaly detected ({disappearedCount} of {previouslyActiveCount} active products missing in one snapshot).";
                }
            }

            return null;
        }

        private async Task<bool> ReconcileMatchingPairAsync(
            string id,
            ProductModel sqlProduct,
            CloudProductDocument cloudDoc,
            ProductSyncCheckpoint? checkpoint,
            SyncStateSnapshot state,
            bool isDryRun,
            SyncResult result,
            CancellationToken cancellationToken)
        {
            string sqlMasterHash = ProductHashCalculator.CalculateSqlMasterHash(sqlProduct);
            string sqlSharedHash = ProductHashCalculator.CalculateSharedCatalogHash(sqlProduct);
            string sqlPrivateHash = ProductHashCalculator.CalculatePrivateProductHash(sqlProduct);
            string cloudSharedHash = ProductHashCalculator.CalculateSharedCatalogHash(cloudDoc.Product!);

            ConflictResolutionDecision decision = FieldOwnershipPolicy.ResolvePair(
                checkpoint,
                sqlSharedHash,
                cloudSharedHash,
                sqlProduct,
                cloudDoc);

            switch (decision)
            {
                case ConflictResolutionDecision.NoChange:
                {
                    bool clearedQuarantine = state.QuarantinedConflicts.Remove(id);
                    bool needsPrivateSync = checkpoint == null || checkpoint.PrivateHash != sqlPrivateHash;
                    if (needsPrivateSync)
                    {
                        if (!isDryRun)
                        {
                            PrivateProductSyncPayload privatePayload =
                                FieldOwnershipPolicy.BuildPrivateProductPayload(sqlProduct, _options.OriginWriteToken);
                            await _cloudGateway.UpsertPrivateProductDataAsync(privatePayload, cancellationToken).ConfigureAwait(false);
                            UpdateCheckpoint(state, id, sqlMasterHash, sqlSharedHash, sqlPrivateHash, cloudDoc.Revision);
                        }
                        result.ProductsUpdated++;
                        return true;
                    }

                    result.ProductsUnchanged++;
                    return clearedQuarantine;
                }

                case ConflictResolutionDecision.PushSqlToCloud:
                {
                    state.QuarantinedConflicts.Remove(id);
                    PublicCatalogSyncPayload publicPayload =
                        FieldOwnershipPolicy.BuildPublicCatalogPayload(sqlProduct, _options.OriginWriteToken);
                    PrivateProductSyncPayload privatePayload =
                        FieldOwnershipPolicy.BuildPrivateProductPayload(sqlProduct, _options.OriginWriteToken);

                    if (publicPayload.RequiresSellingPriceBackfill)
                    {
                        _activityLogger.Add(
                            sqlProduct.ProId,
                            sqlProduct.ProName,
                            "Warning",
                            "SQL Server",
                            "Firestore",
                            "Public selling rates (ProSRate/ProWebRate/ProMRP) are 0 while ProWRate > 0; wholesale rate isolated to adminProductPrivate.");
                    }

                    if (!isDryRun)
                    {
                        await _cloudGateway.UpsertPublicCatalogProductAsync(publicPayload, cancellationToken).ConfigureAwait(false);
                        await _cloudGateway.UpsertPrivateProductDataAsync(privatePayload, cancellationToken).ConfigureAwait(false);
                        UpdateCheckpoint(state, id, sqlMasterHash, sqlSharedHash, sqlPrivateHash, cloudDoc.Revision);
                    }

                    result.ProductsUpdated++;
                    _activityLogger.Add(
                        sqlProduct.ProId,
                        sqlProduct.ProName,
                        isDryRun ? "DryRunPushToCloud" : "Updated",
                        "SQL Server",
                        "Firestore",
                        "Pushed SQL-owned and shared catalog fields cleanly (private cost/supplier isolated).");
                    return true;
                }

                case ConflictResolutionDecision.ConflictQuarantined:
                {
                    QuarantinedConflictRecord conflict =
                        FieldOwnershipPolicy.BuildQuarantinedConflict(sqlProduct, cloudDoc);

                    if (!isDryRun)
                    {
                        state.QuarantinedConflicts[id] = conflict;
                    }

                    result.ProductsConflicts++;
                    _activityLogger.Add(
                        sqlProduct.ProId,
                        sqlProduct.ProName,
                        isDryRun ? "DryRunConflictQuarantined" : "ConflictQuarantined",
                        "SQL Server",
                        "Firestore",
                        $"Shared-field conflict quarantined on [{string.Join(", ", conflict.DifferingFields)}]. Neither SQL nor Cloud was overwritten. SQL({conflict.SqlSummary}) vs Cloud({conflict.CloudSummary}).");
                    return !isDryRun;
                }

                case ConflictResolutionDecision.PullAllowedCloudFieldsToSql:
                {
                    state.QuarantinedConflicts.Remove(id);
                    SharedSqlUpdatePatch sqlPatch =
                        FieldOwnershipPolicy.BuildAllowedSqlUpdateFromCloud(sqlProduct, cloudDoc.Product!);

                    if (!isDryRun)
                    {
                        bool updated = await _sqlRepository.UpdateSharedProductFieldsAsync(sqlPatch, cancellationToken).ConfigureAwait(false);
                        if (!updated)
                        {
                            throw new InvalidOperationException($"SQL Server update returned 0 rows for ProId {sqlProduct.ProId}.");
                        }

                        ProductModel refreshed = await _sqlRepository.GetProductByIdAsync(sqlProduct.ProId, cancellationToken).ConfigureAwait(false)
                                                 ?? sqlProduct;
                        UpdateCheckpoint(
                            state,
                            id,
                            ProductHashCalculator.CalculateSqlMasterHash(refreshed),
                            ProductHashCalculator.CalculateSharedCatalogHash(refreshed),
                            ProductHashCalculator.CalculatePrivateProductHash(refreshed),
                            cloudDoc.Revision);
                    }

                    result.ProductsUpdatedFromFirestore++;
                    _activityLogger.Add(
                        sqlProduct.ProId,
                        sqlPatch.ProName,
                        isDryRun ? "DryRunPullToSql" : "Updated",
                        "Firestore",
                        "SQL Server",
                        "Updated allowed display/web fields in SQL Server (tax, cost, FKs, ProSRate, ProActive untouched).");
                    return true;
                }

                default:
                    return false;
            }
        }

        private async Task PushNewSqlProductToCloudAsync(
            string id,
            ProductModel sqlProduct,
            SyncStateSnapshot state,
            bool isDryRun,
            SyncResult result,
            CancellationToken cancellationToken)
        {
            PublicCatalogSyncPayload publicPayload =
                FieldOwnershipPolicy.BuildPublicCatalogPayload(sqlProduct, _options.OriginWriteToken);
            PrivateProductSyncPayload privatePayload =
                FieldOwnershipPolicy.BuildPrivateProductPayload(sqlProduct, _options.OriginWriteToken);

            if (!isDryRun)
            {
                await _cloudGateway.UpsertPublicCatalogProductAsync(publicPayload, cancellationToken).ConfigureAwait(false);
                await _cloudGateway.UpsertPrivateProductDataAsync(privatePayload, cancellationToken).ConfigureAwait(false);

                UpdateCheckpoint(
                    state,
                    id,
                    ProductHashCalculator.CalculateSqlMasterHash(sqlProduct),
                    ProductHashCalculator.CalculateSharedCatalogHash(sqlProduct),
                    ProductHashCalculator.CalculatePrivateProductHash(sqlProduct),
                    cloudRevision: null);
            }

            result.ProductsAdded++;
            _activityLogger.Add(
                sqlProduct.ProId,
                sqlProduct.ProName,
                isDryRun ? "DryRunAddToCloud" : "Added",
                "SQL Server",
                "Firestore",
                "Synced new SQL product to public catalog and isolated private cost/supplier document.");
        }

        private static void UpdateCheckpoint(
            SyncStateSnapshot state,
            string id,
            string sqlMasterHash,
            string sharedCatalogHash,
            string privateHash,
            long? cloudRevision)
        {
            state.Products[id] = new ProductSyncCheckpoint
            {
                SqlHash = sqlMasterHash,
                SharedCatalogHash = sharedCatalogHash,
                PrivateHash = privateHash,
                LastKnownCloudRevision = cloudRevision,
                IsArchivedInPos = false,
                LastSyncedUtc = DateTimeOffset.UtcNow
            };
        }

        private string? ValidateExecutionGate()
        {
            if (_options.InventoryAndBillingSyncEnabled)
            {
                return "SAFETY BLOCK: Inventory and billing sync cannot be enabled before SQL schema discovery.";
            }

            if (_options.MobileProductCreationToPosEnabled)
            {
                return "SAFETY BLOCK: Mobile-to-POS product creation cannot be enabled before ProId/defaults/FK discovery.";
            }

            if (_options.Mode == SyncExecutionMode.FutureProduction && !_options.AllowFutureProduction)
            {
                return "SAFETY BLOCK: FutureProduction mode is locked in Phase 8C.2A until SQL discovery, Render revision endpoints, and Windows verification are approved.";
            }

            return null;
        }

        private void RecordError(ConnectorErrorCategory category, string message)
        {
            _lastErrorCategory = category;
            _lastErrorMessage = LogSanitizer.Sanitize(message, 240);
        }

        private void ClearError()
        {
            _lastErrorCategory = ConnectorErrorCategory.NONE;
            _lastErrorMessage = null;
        }

        private void SetLifecycleState(SyncLifecycleState newState, string statusMessage)
        {
            _lifecycleState = newState;
            string safeMessage = LogSanitizer.Sanitize(statusMessage, 240);
            LifecycleStateChanged?.Invoke(newState, safeMessage);
            AutoSyncStatusChanged?.Invoke(safeMessage);
        }

        private void LogSkip(int proId, string productName, string action, string details)
        {
            _activityLogger.Add(proId, productName, action, "SyncEngine", "Guarded", details);
        }

        private void LogError(int proId, string productName, string action, string details)
        {
            _activityLogger.Add(proId, productName, action, "SyncEngine", "Error", details);
        }

        private static SyncResult CreateFailureResult(string message, bool isDryRun) =>
            new SyncResult
            {
                Success = false,
                IsDryRun = isDryRun,
                Message = LogSanitizer.Sanitize(message, 400)
            };

        public async ValueTask DisposeAsync()
        {
            await StopAutoSyncAsync().ConfigureAwait(false);
            _syncLock.Dispose();
            _lifecycleLock.Dispose();
        }
    }
}
