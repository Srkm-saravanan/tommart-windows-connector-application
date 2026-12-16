using System.Globalization;
using Tommart.Sync.Core.Models;
using Tommart.Sync.Core.Services;
using Tommart_windows.Models;
using Tommart_windows.Services;
using Xunit;

namespace Tommart.Sync.Tests
{
    public sealed class SafeSyncEngineTests : IDisposable
    {
        private readonly string _tempDir;
        private readonly string _statePath;

        public SafeSyncEngineTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "tommart_sync_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _statePath = Path.Combine(_tempDir, "sync_state.json");
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, recursive: true);
                }
            }
            catch
            {
            }
        }

        private SafeSyncEngine CreateEngine(
            InMemorySqlProductRepository sql,
            InMemoryCloudCatalogGateway cloud,
            InMemoryActivityLogger logger,
            SyncExecutionMode mode = SyncExecutionMode.Development,
            SyncExecutionOptions? customOptions = null)
        {
            var options = customOptions ?? new SyncExecutionOptions
            {
                Mode = mode,
                IncrementalPollInterval = TimeSpan.FromMilliseconds(50),
                AllowShortTestInterval = true,
                InitialReconnectDelay = TimeSpan.FromMilliseconds(25),
                MaxReconnectDelay = TimeSpan.FromMilliseconds(100),
                OriginWriteToken = "connector-test-token"
            };

            return new SafeSyncEngine(
                sql,
                cloud,
                new AtomicSyncStateStore(_statePath),
                logger,
                options);
        }

        [Fact]
        public async Task SqlProductDisappearance_WhenSnapshotCompleteAndPointCheckConfirmsAbsent_SoftDeactivates()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            // Keep 4 other products active so 1 missing item stays below mass-disappearance threshold
            for (int id = 101; id <= 105; id++)
            {
                sql.Products[id] = TestFixtures.MakeSqlProduct(id);
                cloud.Documents[id.ToString()] = TestFixtures.MakeCloudDoc(TestFixtures.MakeSqlProduct(id));
            }

            await using var engine = CreateEngine(sql, cloud, logger);
            Assert.True((await engine.RunSynchronizationAsync()).Success);

            // Product 101 disappears cleanly from NSSOFT dbo.Product
            sql.Products.Remove(101);

            SyncResult second = await engine.RunSynchronizationAsync();
            Assert.True(second.Success);
            Assert.Equal(1, second.ProductsSoftDeactivated);
            Assert.Equal(0, second.ProductsDeleted);
            Assert.Empty(cloud.DeletedDocumentIds);
            Assert.Single(cloud.Deactivations);
            Assert.Equal("101", cloud.Deactivations[0].DocumentId);
        }

        [Fact]
        public async Task IncompleteTruncatedOrUnexpectedEmptySnapshot_EntersSafeRecoveryAndPreservesCloud()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            for (int id = 101; id <= 105; id++)
            {
                sql.Products[id] = TestFixtures.MakeSqlProduct(id);
                cloud.Documents[id.ToString()] = TestFixtures.MakeCloudDoc(TestFixtures.MakeSqlProduct(id));
            }

            await using var engine = CreateEngine(sql, cloud, logger);
            Assert.True((await engine.RunSynchronizationAsync()).Success);

            // 1) Incomplete / interrupted SQL read must NEVER deactivate anything
            sql.SimulateIncompleteSnapshot = true;
            sql.SimulateTruncatedSnapshot = true;
            SyncResult incompleteRes = await engine.RunSynchronizationAsync();
            Assert.False(incompleteRes.Success);
            Assert.True(incompleteRes.IsSafeRecoveryMode);
            Assert.Equal(SyncLifecycleState.SafeRecovery, engine.LifecycleState);
            Assert.Empty(cloud.Deactivations);

            // 2) ExpectedRowCount mismatch (partial read) must enter SafeRecovery
            sql.SimulateIncompleteSnapshot = false;
            sql.SimulateTruncatedSnapshot = false;
            sql.OverrideExpectedRowCount = 10;
            SyncResult countMismatchRes = await engine.RunSynchronizationAsync();
            Assert.False(countMismatchRes.Success);
            Assert.True(countMismatchRes.IsSafeRecoveryMode);
            Assert.Empty(cloud.Deactivations);

            // 3) Unexpected empty catalog when previously populated must enter SafeRecovery
            sql.OverrideExpectedRowCount = 0;
            sql.OmitFromBulkSnapshotOnly = true;
            SyncResult emptyRes = await engine.RunSynchronizationAsync();
            Assert.False(emptyRes.Success);
            Assert.True(emptyRes.IsSafeRecoveryMode);
            Assert.Empty(cloud.Deactivations);

            // 4) SQL connection failure returns clean failure without deactivating cloud
            sql.OmitFromBulkSnapshotOnly = false;
            sql.OverrideExpectedRowCount = null;
            sql.ExceptionOnSnapshotRead = new TimeoutException("SQL Server connection timeout; Password=secret_value;");
            SyncResult connFailRes = await engine.RunSynchronizationAsync();
            Assert.False(connFailRes.Success);
            Assert.DoesNotContain("secret_value", connFailRes.Message);
            Assert.Empty(cloud.Deactivations);
        }

        [Fact]
        public async Task FirestoreDocumentDisappearance_PreservesSqlRow_NeverDeletes()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            sql.Products[101] = TestFixtures.MakeSqlProduct(101);
            cloud.Documents["101"] = TestFixtures.MakeCloudDoc(TestFixtures.MakeSqlProduct(101));

            await using var engine = CreateEngine(sql, cloud, logger);
            Assert.True((await engine.RunSynchronizationAsync()).Success);

            cloud.Documents.Remove("101");

            SyncResult second = await engine.RunSynchronizationAsync();
            Assert.True(second.Success);
            Assert.True(sql.Products.ContainsKey(101));
            Assert.Empty(sql.AppliedSqlUpdates);
            Assert.Equal(1, second.ProductsSkipped);
            Assert.Contains(logger.Entries, e => e.Action == "CloudMissingPreservedSql");

            await engine.StartAutoSyncAsync();
            await cloud.EmitChangesAsync(new CloudProductChange
            {
                ChangeKind = CloudChangeKind.Removed,
                DocumentId = "101"
            });

            await Task.Delay(120);
            await engine.StopAutoSyncAsync();

            Assert.True(sql.Products.ContainsKey(101));
            Assert.Contains(logger.Entries, e => e.Action == "CloudRemovedIgnoredSqlDelete");
        }

        [Fact]
        public async Task CorruptAndEmptyCheckpoints_PreserveEvidenceAndEnterSafeRecoveryMode()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();
            sql.Products[101] = TestFixtures.MakeSqlProduct(101);

            await File.WriteAllTextAsync(_statePath, "{ invalid json !!!");

            await using var engine = CreateEngine(sql, cloud, logger);
            SyncResult corruptResult = await engine.RunSynchronizationAsync();

            Assert.False(corruptResult.Success);
            Assert.True(corruptResult.IsSafeRecoveryMode);
            Assert.Equal(SyncLifecycleState.SafeRecovery, engine.LifecycleState);
            Assert.Empty(cloud.PublicWrites);
            Assert.Empty(sql.AppliedSqlUpdates);
            Assert.NotEmpty(Directory.GetFiles(_tempDir, "*corrupt*.json"));

            await File.WriteAllTextAsync(_statePath, "   ");
            SyncResult emptyResult = await engine.RunSynchronizationAsync();
            Assert.False(emptyResult.Success);
            Assert.True(emptyResult.IsSafeRecoveryMode);
            Assert.Empty(cloud.PublicWrites);
        }

        [Fact]
        public async Task MalformedCloudDocument_IsQuarantinedAndNeverDeletedOrOverwritten()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            sql.Products[101] = TestFixtures.MakeSqlProduct(101);
            cloud.Documents["101"] = new CloudProductDocument
            {
                DocumentId = "101",
                Exists = true,
                IsMalformed = true,
                MalformedReason = "Invalid ProActive type"
            };
            cloud.Documents["999"] = new CloudProductDocument
            {
                DocumentId = "999",
                Exists = true,
                IsMalformed = true,
                MalformedReason = "Unreadable document"
            };

            await using var engine = CreateEngine(sql, cloud, logger);
            SyncResult result = await engine.RunSynchronizationAsync();

            Assert.True(result.Success);
            Assert.Equal(2, result.ProductsSkipped);
            Assert.Empty(cloud.PublicWrites);
            Assert.Empty(cloud.DeletedDocumentIds);
            Assert.Empty(sql.AppliedSqlUpdates);
            Assert.Contains(logger.Entries, e => e.Action == "MalformedCloudDocument");
        }

        [Fact]
        public async Task InvalidProIdAndPendingPosCreate_AreRejectedSafely()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            sql.Products[0] = TestFixtures.MakeSqlProduct(0);

            var pendingModel = TestFixtures.MakeSqlProduct(0);
            pendingModel.ProName = "Mobile Draft";
            cloud.Documents["tm_app_abc123"] = new CloudProductDocument
            {
                DocumentId = "tm_app_abc123",
                Exists = true,
                PosSyncStatus = "PENDING_POS_CREATE",
                IsOrderable = false,
                Product = pendingModel
            };

            var mismatchModel = TestFixtures.MakeSqlProduct(201);
            cloud.Documents["200"] = new CloudProductDocument
            {
                DocumentId = "200",
                Exists = true,
                ExplicitProId = 201,
                Product = mismatchModel
            };

            var zeroProIdModel = TestFixtures.MakeSqlProduct(0);
            cloud.Documents["300"] = new CloudProductDocument
            {
                DocumentId = "300",
                Exists = true,
                ExplicitProId = null,
                Product = zeroProIdModel
            };

            await using var engine = CreateEngine(sql, cloud, logger);
            SyncResult result = await engine.RunSynchronizationAsync();

            Assert.True(result.Success);
            Assert.Equal(1, result.ProductsErrors);
            Assert.Equal(3, result.ProductsSkipped);
            Assert.Empty(cloud.PublicWrites);
            Assert.Empty(cloud.DeletedDocumentIds);
            Assert.Empty(sql.AppliedSqlUpdates);
            Assert.Contains(logger.Entries, e => e.Action == "PendingPosCreateBlocked");
            Assert.Contains(logger.Entries, e => e.Action == "AmbiguousDocumentIdentity");
            Assert.Contains(logger.Entries, e => e.Action == "InvalidCloudProId");
        }

        [Fact]
        public async Task OverlappingSyncAndDuplicateInstance_ArePrevented()
        {
            var sql = new InMemorySqlProductRepository
            {
                GetAllStartedSignal = new TaskCompletionSource<bool>(),
                ReleaseGetAllSignal = new TaskCompletionSource<bool>()
            };
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            await using var engine = CreateEngine(sql, cloud, logger);
            Task<SyncResult> firstTask = engine.RunSynchronizationAsync();
            await sql.GetAllStartedSignal.Task;

            SyncResult overlapResult = await engine.RunSynchronizationAsync();
            Assert.False(overlapResult.Success);
            Assert.True(overlapResult.WasSkippedDueToOverlap);

            sql.ReleaseGetAllSignal.SetResult(true);
            SyncResult firstResult = await firstTask;
            Assert.True(firstResult.Success);

            string mutexName = "TommartTestMutex_" + Guid.NewGuid().ToString("N");
            using var guard1 = new SingleInstanceGuard(mutexName);
            using var guard2 = new SingleInstanceGuard(mutexName);
            Assert.True(guard1.TryAcquire());
            bool secondAcquiredOnOtherThread = await Task.Run(() => guard2.TryAcquire());
            Assert.False(secondAcquiredOnOtherThread);
            guard1.Dispose();
            bool reacquiredAfterDispose = await Task.Run(() => guard2.TryAcquire());
            Assert.True(reacquiredAfterDispose);
        }

        [Fact]
        public async Task DryRunMode_PerformsZeroSqlOrCloudWritesAndZeroCheckpointMutations()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            sql.Products[101] = TestFixtures.MakeSqlProduct(101);
            sql.Products[102] = TestFixtures.MakeSqlProduct(102);
            cloud.Documents["102"] = TestFixtures.MakeCloudDoc(TestFixtures.MakeSqlProduct(102, sRate: 99m));

            await using var engine = CreateEngine(sql, cloud, logger, mode: SyncExecutionMode.DryRun);
            SyncResult result = await engine.RunSynchronizationAsync();

            Assert.True(result.Success);
            Assert.True(result.IsDryRun);
            Assert.Equal(1, result.ProductsAdded);
            Assert.Equal(1, result.ProductsUpdated);
            Assert.Empty(cloud.PublicWrites);
            Assert.Empty(cloud.PrivateWrites);
            Assert.Empty(cloud.Deactivations);
            Assert.Empty(sql.AppliedSqlUpdates);
            Assert.False(File.Exists(_statePath));

            var guardedSql = new DryRunGuardedSqlRepository(sql, isDryRun: true);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                guardedSql.UpdateSharedProductFieldsAsync(new SharedSqlUpdatePatch { ProId = 101 }, CancellationToken.None));

            var guardedCloud = new DryRunGuardedCloudGateway(cloud, isDryRun: true);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                guardedCloud.SoftDeactivateProductAsync(new ProductDeactivationPayload { DocumentId = "101", ProId = 101 }, CancellationToken.None));
        }

        [Fact]
        public void ExecutionBoundaryGuard_BlocksProductionFirebaseAndLiveSqlBeforeClientConstruction()
        {
            var dryRunOpts = new SyncExecutionOptions { Mode = SyncExecutionMode.DryRun };
            var devOpts = new SyncExecutionOptions { Mode = SyncExecutionMode.Development };

            // Production Firebase blocked in DryRun & Development unless emulator is targeted
            Assert.False(ExecutionBoundaryGuard.ValidateFirestoreTarget(dryRunOpts, "jose-fdb42", null).IsAllowed);
            Assert.False(ExecutionBoundaryGuard.ValidateFirestoreTarget(devOpts, "jose-fdb42", null).IsAllowed);
            Assert.False(ExecutionBoundaryGuard.ValidateFirestoreTarget(dryRunOpts, "jose-fdb42", "127.0.0.1:8080").IsAllowed);

            // Isolated emulator allowed
            BoundaryValidationResult emu = ExecutionBoundaryGuard.ValidateFirestoreTarget(dryRunOpts, "demo-tommart-dev", "127.0.0.1:8080");
            Assert.True(emu.IsAllowed);
            Assert.Equal(SyncEnvironmentKind.LocalEmulator, emu.DetectedEnvironment);

            // Live store DB blocked unless explicitly authorized
            Assert.False(ExecutionBoundaryGuard.ValidateSqlTarget(dryRunOpts, "THOMAS_TRADERS", allowAuthorizedReadOnlyLiveDryRun: false).IsAllowed);
            Assert.False(ExecutionBoundaryGuard.ValidateSqlTarget(devOpts, "THOMAS_TRADERS", allowAuthorizedReadOnlyLiveDryRun: false).IsAllowed);
            Assert.True(ExecutionBoundaryGuard.ValidateSqlTarget(dryRunOpts, "THOMAS_TRADERS_TEST", allowAuthorizedReadOnlyLiveDryRun: false).IsAllowed);
        }

        [Fact]
        public async Task LosslessDecimalNormalization_And_NullEmptyWhitespaceDistinction()
        {
            var p1 = TestFixtures.MakeSqlProduct(101, sRate: 100.00m);
            var p2 = TestFixtures.MakeSqlProduct(101, sRate: 100m);
            p1.ProMRP = 0.00m;
            p2.ProMRP = 0m;
            p1.ProUnitPer = 12.123456789000m;
            p2.ProUnitPer = 12.123456789m;

            // Verify high-precision decimals (>6 decimals) are NOT silently rounded!
            var pHighA = TestFixtures.MakeSqlProduct(101);
            var pHighB = TestFixtures.MakeSqlProduct(101);
            pHighA.ProUnitPer = 12.1234561m;
            pHighB.ProUnitPer = 12.1234562m;
            Assert.NotEqual(
                ProductHashCalculator.CalculateSqlMasterHash(pHighA),
                ProductHashCalculator.CalculateSqlMasterHash(pHighB));

            // Verify null vs empty vs trimmed string distinctions
            Assert.Equal("<null>", ProductHashCalculator.CanonicalizeStringForHash(null));
            Assert.Equal("<empty>", ProductHashCalculator.CanonicalizeStringForHash(""));
            Assert.Equal("<empty>", ProductHashCalculator.CanonicalizeStringForHash("   "));
            Assert.Equal("s:Tea", ProductHashCalculator.CanonicalizeStringForHash("  Tea  "));

            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                string h1 = ProductHashCalculator.CalculateSharedCatalogHash(p1);
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-IN");
                string h2 = ProductHashCalculator.CalculateSharedCatalogHash(p2);
                Assert.Equal(h1, h2);
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }

            var store = new AtomicSyncStateStore(_statePath);
            var snapshot = new SyncStateSnapshot();
            snapshot.Products["101"] = new ProductSyncCheckpoint
            {
                SqlHash = "abc",
                SharedCatalogHash = "def",
                PrivateHash = "ghi",
                LastKnownCloudRevision = 4
            };
            store.SaveState(snapshot);

            SyncStateLoadResult loaded = store.LoadState();
            Assert.False(loaded.WasCorrupt);
            Assert.Equal(4, loaded.State.Products["101"].LastKnownCloudRevision);
            Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));

            await File.WriteAllTextAsync(_statePath, "{\"101\":\"legacyhash\"}");
            SyncStateLoadResult legacyLoaded = store.LoadState();
            Assert.False(legacyLoaded.WasCorrupt);
            Assert.Equal("legacyhash", legacyLoaded.State.Products["101"].SharedCatalogHash);
        }

        [Fact]
        public async Task SharedFieldConflicts_AreQuarantinedAndDisclosed_NeverBlindlyOverwritten()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            sql.Products[101] = TestFixtures.MakeSqlProduct(101);
            cloud.Documents["101"] = TestFixtures.MakeCloudDoc(TestFixtures.MakeSqlProduct(101), revision: 1);

            await using var engine = CreateEngine(sql, cloud, logger);
            Assert.True((await engine.RunSynchronizationAsync()).Success);

            int writesBeforeConflict = cloud.PublicWrites.Count;

            // Both SQL and Cloud edit shared field ProName -> MUST quarantine, never overwrite either side!
            sql.Products[101].ProName = "SQL Counter Rename";
            cloud.Documents["101"].Product!.ProName = "Admin Mobile Rename";
            cloud.Documents["101"] = TestFixtures.MakeCloudDoc(cloud.Documents["101"].Product!, revision: 2);

            SyncResult conflictRes = await engine.RunSynchronizationAsync();
            Assert.True(conflictRes.Success);
            Assert.Equal(1, conflictRes.ProductsConflicts);
            Assert.Equal(writesBeforeConflict, cloud.PublicWrites.Count);
            Assert.Empty(sql.AppliedSqlUpdates);
            Assert.Equal(1, engine.UnresolvedConflictCount);
            Assert.Contains(logger.Entries, e => e.Action == "ConflictQuarantined");

            // Check restart recovery persists quarantined conflict and telemetry reports it accurately
            SyncStateLoadResult reloaded = new AtomicSyncStateStore(_statePath).LoadState();
            Assert.True(reloaded.State.QuarantinedConflicts.ContainsKey("101"));
            Assert.Contains("ProName", reloaded.State.QuarantinedConflicts["101"].DifferingFields);

            ConnectorHealthTelemetry telemetry = engine.GetHealthTelemetry(sqlConnected: true, cloudConnected: true);
            Assert.False(telemetry.InventorySyncImplemented);
            Assert.Null(telemetry.LastInventorySyncAtMillis);
            Assert.Equal(1, telemetry.UnresolvedConflictCount);
            Assert.Equal("ERROR", telemetry.Status);
            Assert.Equal("CONFLICT_QUARANTINE", telemetry.LastErrorCategory);

            // Once reconciled to matching value, conflict clears automatically
            cloud.Documents["101"].Product!.ProName = "SQL Counter Rename";
            SyncResult resolvedRes = await engine.RunSynchronizationAsync();
            Assert.True(resolvedRes.Success);
            Assert.Equal(0, engine.UnresolvedConflictCount);
        }

        [Fact]
        public async Task ConfidentialFieldsAreSegregated_And_ErrorVisibilitySanitizationAndCancellationWork()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            var product = TestFixtures.MakeSqlProduct(101, sRate: 0m, purRate: 35.00m);
            product.ProWebRate = 0m;
            product.ProMRP = 0m;
            sql.Products[101] = product;

            await using var engine = CreateEngine(sql, cloud, logger);
            SyncResult result = await engine.RunSynchronizationAsync();

            Assert.True(result.Success);
            Assert.Single(cloud.PublicWrites);
            Assert.Single(cloud.PrivateWrites);
            Assert.NotNull(engine.LastSuccessfulCatalogSyncUtc);

            PublicCatalogSyncPayload publicPayload = cloud.PublicWrites[0];
            Assert.True(publicPayload.RequiresSellingPriceBackfill);
            foreach (string secretField in FieldOwnershipPolicy.ConfidentialPrivateFields)
            {
                Assert.False(publicPayload.Fields.ContainsKey(secretField));
            }
            Assert.False(publicPayload.Fields.ContainsKey("isVisibleOnline"));

            var statusMessages = new List<string>();
            engine.AutoSyncStatusChanged += msg => statusMessages.Add(msg);

            await engine.StartAutoSyncAsync();
            Assert.True(engine.IsAutoSyncRunning);

            // Echo suppression: event with same OriginWriteToken must not trigger SQL updates
            await cloud.EmitChangesAsync(new CloudProductChange
            {
                ChangeKind = CloudChangeKind.Modified,
                DocumentId = "101",
                Document = TestFixtures.MakeCloudDoc(TestFixtures.MakeSqlProduct(101), originToken: "connector-test-token")
            });
            await Task.Delay(80);
            Assert.Empty(sql.AppliedSqlUpdates);

            cloud.EmitError(new InvalidOperationException("Simulated stream drop; Password=topsecret; User Id=sa;"));
            await Task.Delay(80);
            Assert.Contains(statusMessages, m => m.Contains("Simulated stream drop") && !m.Contains("topsecret"));
            Assert.Contains(logger.Entries, e => e.Action == "CloudListenerError" && !e.Details.Contains("topsecret"));

            ConnectorHealthTelemetry errTelemetry = engine.GetHealthTelemetry(sqlConnected: true, cloudConnected: false);
            Assert.DoesNotContain("topsecret", errTelemetry.LastError ?? "");
            Assert.False(errTelemetry.InventorySyncImplemented);
            Assert.Null(errTelemetry.LastInventorySyncAtMillis);

            using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await engine.StopAutoSyncAsync(stopCts.Token);
            Assert.Equal(SyncLifecycleState.Stopped, engine.LifecycleState);
        }

        [Fact]
        public async Task SafetyGates_BlockFutureProductionAndInventorySyncInPhase8C2A()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            await using var futureProdEngine = CreateEngine(
                sql,
                cloud,
                logger,
                customOptions: new SyncExecutionOptions { Mode = SyncExecutionMode.FutureProduction });
            SyncResult futureResult = await futureProdEngine.RunSynchronizationAsync();
            Assert.False(futureResult.Success);
            Assert.Contains("FutureProduction mode is locked", futureResult.Message);

            await using var invEngine = CreateEngine(
                sql,
                cloud,
                logger,
                customOptions: new SyncExecutionOptions
                {
                    Mode = SyncExecutionMode.Development,
                    InventoryAndBillingSyncEnabled = true
                });
            SyncResult invResult = await invEngine.RunSynchronizationAsync();
            Assert.False(invResult.Success);
            Assert.Contains("Inventory and billing sync cannot be enabled", invResult.Message);
        }

        [Fact]
        public async Task AllowedCloudFieldUpdate_UpdatesOnlySharedColumns_AndSqlOwnedDriftIsRestored()
        {
            var sql = new InMemorySqlProductRepository();
            var cloud = new InMemoryCloudCatalogGateway();
            var logger = new InMemoryActivityLogger();

            sql.Products[101] = TestFixtures.MakeSqlProduct(101, sRate: 55.00m, purRate: 30.00m);
            cloud.Documents["101"] = TestFixtures.MakeCloudDoc(TestFixtures.MakeSqlProduct(101, sRate: 55.00m, purRate: 30.00m));

            await using var engine = CreateEngine(sql, cloud, logger);
            Assert.True((await engine.RunSynchronizationAsync()).Success);

            cloud.Documents["101"].Product!.ProName = "Basmati Gold";
            cloud.Documents["101"].Product!.ProWebRate = 52.00m;

            SyncResult pullResult = await engine.RunSynchronizationAsync();
            Assert.True(pullResult.Success);
            Assert.Equal(1, pullResult.ProductsUpdatedFromFirestore);
            Assert.Single(sql.AppliedSqlUpdates);
            Assert.Equal("Basmati Gold", sql.Products[101].ProName);
            Assert.Equal(52.00m, sql.Products[101].ProWebRate);
            Assert.Equal(55.00m, sql.Products[101].ProSRate);
            Assert.Equal(30.00m, sql.Products[101].ProPurRate);

            cloud.Documents["101"].Product!.ProSRate = 1.00m;
            SyncResult restoreResult = await engine.RunSynchronizationAsync();
            Assert.True(restoreResult.Success);
            Assert.Equal(1, restoreResult.ProductsUpdated);
            Assert.Equal(55.00m, sql.Products[101].ProSRate);
            Assert.Equal(55.0, cloud.PublicWrites.Last().Fields[nameof(ProductModel.ProSRate)]);
        }

        [Fact]
        public void PollInterval_IsBoundedBetween15And300SecondsInProductionMode()
        {
            var tooFast = new SyncExecutionOptions { IncrementalPollInterval = TimeSpan.FromSeconds(2) };
            Assert.Equal(TimeSpan.FromSeconds(15), tooFast.GetEffectivePollInterval());

            var tooSlow = new SyncExecutionOptions { IncrementalPollInterval = TimeSpan.FromMinutes(10) };
            Assert.Equal(TimeSpan.FromSeconds(300), tooSlow.GetEffectivePollInterval());

            var valid = new SyncExecutionOptions { IncrementalPollInterval = TimeSpan.FromSeconds(20) };
            Assert.Equal(TimeSpan.FromSeconds(20), valid.GetEffectivePollInterval());
        }
    }
}
