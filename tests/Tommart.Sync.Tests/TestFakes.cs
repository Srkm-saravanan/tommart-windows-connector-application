using System.Collections.Concurrent;
using Tommart.Sync.Core.Models;
using Tommart.Sync.Core.Services;
using Tommart_windows.Models;

namespace Tommart.Sync.Tests
{
    internal sealed class InMemorySqlProductRepository : ISqlProductRepository
    {
        public Dictionary<int, ProductModel> Products { get; } = new();
        public List<SharedSqlUpdatePatch> AppliedSqlUpdates { get; } = new();
        public TaskCompletionSource<bool>? GetAllStartedSignal { get; set; }
        public TaskCompletionSource<bool>? ReleaseGetAllSignal { get; set; }

        public bool SimulateIncompleteSnapshot { get; set; }
        public bool SimulateTruncatedSnapshot { get; set; }
        public int? OverrideExpectedRowCount { get; set; }
        public Exception? ExceptionOnSnapshotRead { get; set; }
        public bool OmitFromBulkSnapshotOnly { get; set; }

        public async Task<SqlCatalogSnapshot> GetCatalogSnapshotAsync(CancellationToken cancellationToken)
        {
            GetAllStartedSignal?.TrySetResult(true);
            if (ReleaseGetAllSignal != null)
            {
                await ReleaseGetAllSignal.Task.WaitAsync(cancellationToken);
            }

            if (ExceptionOnSnapshotRead != null)
            {
                throw ExceptionOnSnapshotRead;
            }

            List<ProductModel> rows = OmitFromBulkSnapshotOnly
                ? new List<ProductModel>()
                : Products.Values.OrderBy(p => p.ProId).ToList();

            if (SimulateIncompleteSnapshot)
            {
                return new SqlCatalogSnapshot
                {
                    Products = rows,
                    IsComplete = false,
                    WasTruncated = SimulateTruncatedSnapshot,
                    ExpectedRowCount = OverrideExpectedRowCount,
                    IncompleteReason = "Simulated interrupted SQL read."
                };
            }

            return new SqlCatalogSnapshot
            {
                Products = rows,
                IsComplete = !SimulateTruncatedSnapshot,
                WasTruncated = SimulateTruncatedSnapshot,
                ExpectedRowCount = OverrideExpectedRowCount ?? rows.Count
            };
        }

        public Task<ProductModel?> GetProductByIdAsync(int proId, CancellationToken cancellationToken)
        {
            Products.TryGetValue(proId, out ProductModel? product);
            return Task.FromResult(product);
        }

        public Task<int> GetProductCountAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Products.Count);

        public Task<bool> UpdateSharedProductFieldsAsync(SharedSqlUpdatePatch patch, CancellationToken cancellationToken)
        {
            AppliedSqlUpdates.Add(patch);
            if (!Products.TryGetValue(patch.ProId, out ProductModel? existing))
            {
                return Task.FromResult(false);
            }

            existing.ProName = patch.ProName;
            existing.ProLName = patch.ProLName;
            existing.ProSName = patch.ProSName;
            existing.ProPrnName = patch.ProPrnName;
            existing.ProWebRate = patch.ProWebRate;
            return Task.FromResult(true);
        }
    }

    internal sealed class InMemoryCloudCatalogGateway : ICloudCatalogGateway
    {
        public Dictionary<string, CloudProductDocument> Documents { get; } = new(StringComparer.Ordinal);
        public List<PublicCatalogSyncPayload> PublicWrites { get; } = new();
        public List<PrivateProductSyncPayload> PrivateWrites { get; } = new();
        public List<ProductDeactivationPayload> Deactivations { get; } = new();
        public List<string> DeletedDocumentIds { get; } = new();

        private Func<IReadOnlyList<CloudProductChange>, CancellationToken, Task>? _onBatch;
        private Action<Exception>? _onError;
        private CancellationToken _listenerToken;

        public Task<IReadOnlyList<CloudProductDocument>> GetAllProductsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CloudProductDocument>>(Documents.Values.ToList());

        public Task<CloudProductDocument?> GetProductAsync(string documentId, CancellationToken cancellationToken)
        {
            Documents.TryGetValue(documentId, out CloudProductDocument? doc);
            return Task.FromResult(doc);
        }

        public Task UpsertPublicCatalogProductAsync(PublicCatalogSyncPayload payload, CancellationToken cancellationToken)
        {
            PublicWrites.Add(payload);
            return Task.CompletedTask;
        }

        public Task UpsertPrivateProductDataAsync(PrivateProductSyncPayload payload, CancellationToken cancellationToken)
        {
            PrivateWrites.Add(payload);
            return Task.CompletedTask;
        }

        public Task SoftDeactivateProductAsync(ProductDeactivationPayload payload, CancellationToken cancellationToken)
        {
            Deactivations.Add(payload);
            return Task.CompletedTask;
        }

        public IDisposable StartListening(
            Func<IReadOnlyList<CloudProductChange>, CancellationToken, Task> onBatch,
            Action<Exception> onError,
            CancellationToken cancellationToken)
        {
            _onBatch = onBatch;
            _onError = onError;
            _listenerToken = cancellationToken;
            return new DummyDisposable();
        }

        public Task EmitChangesAsync(params CloudProductChange[] changes)
        {
            if (_onBatch == null)
            {
                throw new InvalidOperationException("Listener not started.");
            }

            return _onBatch(changes, _listenerToken);
        }

        public void EmitError(Exception ex) => _onError?.Invoke(ex);

        private sealed class DummyDisposable : IDisposable
        {
            public void Dispose() { }
        }
    }

    internal sealed class InMemoryActivityLogger : IActivityLogger
    {
        public ConcurrentQueue<ActivityLogModel> Entries { get; } = new();

        public void Add(
            int proId,
            string productName,
            string action,
            string source,
            string destination,
            string details)
        {
            Entries.Enqueue(new ActivityLogModel
            {
                Timestamp = DateTime.UtcNow,
                ProId = proId,
                ProductName = LogSanitizer.Sanitize(productName, 180),
                Action = LogSanitizer.Sanitize(action, 80),
                Source = source,
                Destination = destination,
                Details = LogSanitizer.Sanitize(details, 500)
            });
        }
    }

    internal static class TestFixtures
    {
        public static ProductModel MakeSqlProduct(int proId = 101, decimal sRate = 45.00m, decimal purRate = 30.00m) =>
            new ProductModel
            {
                ProId = proId,
                ProGId = 1,
                ProCodeInt = 1000 + proId,
                ProCodeStr = $"SKU-{proId}",
                ProName = $"Basmati Rice {proId}",
                ProLName = "பாஸ்மதி அரிசி",
                ProPrnName = $"Basmati {proId}",
                ProSName = $"Rice {proId}",
                ProUnit = "KG",
                ProUnitPer = 1.00m,
                ProActive = true,
                ProActiveStock = true,
                ProMinStock = 5.00m,
                ProMRP = 50.00m,
                ProSRate = sRate,
                ProWebRate = 44.00m,
                ProPurRate = purRate,
                ProACost = purRate,
                ProWRate = 40.00m,
                ProSupId = 77,
                ProWDiscPer = 5.00m,
                ProGrpId = 12,
                ProBarcode = $"890123456{proId}"
            };

        public static CloudProductDocument MakeCloudDoc(
            ProductModel model,
            string? docId = null,
            string? originToken = null,
            long? revision = null) =>
            new CloudProductDocument
            {
                DocumentId = docId ?? model.ProId.ToString(),
                Exists = true,
                ExplicitProId = model.ProId > 0 ? model.ProId : null,
                OriginWriteToken = originToken,
                Revision = revision,
                Product = model
            };
    }
}
