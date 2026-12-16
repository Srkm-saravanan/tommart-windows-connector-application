using Tommart.Sync.Core.Models;
using Tommart_windows.Models;

namespace Tommart.Sync.Core.Services
{
    public sealed class SqlCatalogSnapshot
    {
        public IReadOnlyList<ProductModel> Products { get; init; } = Array.Empty<ProductModel>();
        public bool IsComplete { get; init; } = true;
        public bool WasTruncated { get; init; }
        public int? ExpectedRowCount { get; init; }
        public string? IncompleteReason { get; init; }
    }

    public interface ISqlProductRepository
    {
        Task<SqlCatalogSnapshot> GetCatalogSnapshotAsync(CancellationToken cancellationToken);
        Task<ProductModel?> GetProductByIdAsync(int proId, CancellationToken cancellationToken);
        Task<int> GetProductCountAsync(CancellationToken cancellationToken);
        Task<bool> UpdateSharedProductFieldsAsync(SharedSqlUpdatePatch patch, CancellationToken cancellationToken);
    }

    public interface ICloudCatalogGateway
    {
        Task<IReadOnlyList<CloudProductDocument>> GetAllProductsAsync(CancellationToken cancellationToken);
        Task<CloudProductDocument?> GetProductAsync(string documentId, CancellationToken cancellationToken);
        Task UpsertPublicCatalogProductAsync(PublicCatalogSyncPayload payload, CancellationToken cancellationToken);
        Task UpsertPrivateProductDataAsync(PrivateProductSyncPayload payload, CancellationToken cancellationToken);
        Task SoftDeactivateProductAsync(ProductDeactivationPayload payload, CancellationToken cancellationToken);

        IDisposable StartListening(
            Func<IReadOnlyList<CloudProductChange>, CancellationToken, Task> onBatch,
            Action<Exception> onError,
            CancellationToken cancellationToken);
    }

    public interface IActivityLogger
    {
        void Add(
            int proId,
            string productName,
            string action,
            string source,
            string destination,
            string details);
    }

    public interface ISyncStateStore
    {
        SyncStateLoadResult LoadState();
        void SaveState(SyncStateSnapshot state);
    }

    public sealed class SyncStateLoadResult
    {
        public SyncStateSnapshot State { get; init; } = new SyncStateSnapshot();
        public bool WasCorrupt { get; init; }
        public string? CorruptBackupPath { get; init; }
        public string? ErrorMessage { get; init; }
    }

    public sealed class SyncStateSnapshot
    {
        public int SchemaVersion { get; set; } = 3;
        public bool SafeRecoveryMode { get; set; }
        public string? SafeRecoveryReason { get; set; }
        public DateTimeOffset? LastUpdatedUtc { get; set; }
        public DateTimeOffset? LastSuccessfulSyncUtc { get; set; }

        public Dictionary<string, ProductSyncCheckpoint> Products { get; set; } =
            new Dictionary<string, ProductSyncCheckpoint>(StringComparer.Ordinal);

        public Dictionary<string, QuarantinedConflictRecord> QuarantinedConflicts { get; set; } =
            new Dictionary<string, QuarantinedConflictRecord>(StringComparer.Ordinal);
    }

    public sealed class ProductSyncCheckpoint
    {
        public string SqlHash { get; set; } = "";
        public string SharedCatalogHash { get; set; } = "";
        public string PrivateHash { get; set; } = "";
        public long? LastKnownCloudRevision { get; set; }
        public bool IsArchivedInPos { get; set; }
        public DateTimeOffset LastSyncedUtc { get; set; }
    }

    public sealed class QuarantinedConflictRecord
    {
        public int ProId { get; set; }
        public string ProductName { get; set; } = "";
        public List<string> DifferingFields { get; set; } = new();
        public string SqlSummary { get; set; } = "";
        public string CloudSummary { get; set; } = "";
        public long? CloudRevision { get; set; }
        public DateTimeOffset DetectedAtUtc { get; set; }
    }

    /// <summary>
    /// Defense-in-depth wrapper guaranteeing zero SQL mutations in DryRun mode.
    /// </summary>
    public sealed class DryRunGuardedSqlRepository : ISqlProductRepository
    {
        private readonly ISqlProductRepository _inner;
        private readonly bool _isDryRun;

        public DryRunGuardedSqlRepository(ISqlProductRepository inner, bool isDryRun)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _isDryRun = isDryRun;
        }

        public Task<SqlCatalogSnapshot> GetCatalogSnapshotAsync(CancellationToken cancellationToken) =>
            _inner.GetCatalogSnapshotAsync(cancellationToken);

        public Task<ProductModel?> GetProductByIdAsync(int proId, CancellationToken cancellationToken) =>
            _inner.GetProductByIdAsync(proId, cancellationToken);

        public Task<int> GetProductCountAsync(CancellationToken cancellationToken) =>
            _inner.GetProductCountAsync(cancellationToken);

        public Task<bool> UpdateSharedProductFieldsAsync(SharedSqlUpdatePatch patch, CancellationToken cancellationToken)
        {
            if (_isDryRun)
            {
                throw new InvalidOperationException("DRY-RUN GUARD: SQL write blocked in DryRun mode.");
            }

            return _inner.UpdateSharedProductFieldsAsync(patch, cancellationToken);
        }
    }

    /// <summary>
    /// Defense-in-depth wrapper guaranteeing zero cloud writes in DryRun mode.
    /// </summary>
    public sealed class DryRunGuardedCloudGateway : ICloudCatalogGateway
    {
        private readonly ICloudCatalogGateway _inner;
        private readonly bool _isDryRun;

        public DryRunGuardedCloudGateway(ICloudCatalogGateway inner, bool isDryRun)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _isDryRun = isDryRun;
        }

        public Task<IReadOnlyList<CloudProductDocument>> GetAllProductsAsync(CancellationToken cancellationToken) =>
            _inner.GetAllProductsAsync(cancellationToken);

        public Task<CloudProductDocument?> GetProductAsync(string documentId, CancellationToken cancellationToken) =>
            _inner.GetProductAsync(documentId, cancellationToken);

        public Task UpsertPublicCatalogProductAsync(PublicCatalogSyncPayload payload, CancellationToken cancellationToken)
        {
            if (_isDryRun)
            {
                throw new InvalidOperationException("DRY-RUN GUARD: Cloud public write blocked in DryRun mode.");
            }

            return _inner.UpsertPublicCatalogProductAsync(payload, cancellationToken);
        }

        public Task UpsertPrivateProductDataAsync(PrivateProductSyncPayload payload, CancellationToken cancellationToken)
        {
            if (_isDryRun)
            {
                throw new InvalidOperationException("DRY-RUN GUARD: Cloud private write blocked in DryRun mode.");
            }

            return _inner.UpsertPrivateProductDataAsync(payload, cancellationToken);
        }

        public Task SoftDeactivateProductAsync(ProductDeactivationPayload payload, CancellationToken cancellationToken)
        {
            if (_isDryRun)
            {
                throw new InvalidOperationException("DRY-RUN GUARD: Cloud deactivation write blocked in DryRun mode.");
            }

            return _inner.SoftDeactivateProductAsync(payload, cancellationToken);
        }

        public IDisposable StartListening(
            Func<IReadOnlyList<CloudProductChange>, CancellationToken, Task> onBatch,
            Action<Exception> onError,
            CancellationToken cancellationToken) =>
            _inner.StartListening(onBatch, onError, cancellationToken);
    }
}
