using Tommart_windows.Models;

namespace Tommart.Sync.Core.Models
{
    public sealed class CloudProductDocument
    {
        public string DocumentId { get; init; } = "";
        public bool Exists { get; init; }
        public bool IsMalformed { get; init; }
        public string? MalformedReason { get; init; }

        public int? ExplicitProId { get; init; }
        public string? PosSyncStatus { get; init; }
        public bool? IsOrderable { get; init; }
        public bool? IsVisibleOnline { get; init; }
        public bool? IsArchivedInPos { get; init; }
        public long? Revision { get; init; }
        public string? OriginWriteToken { get; init; }
        public string? CloudSyncHash { get; init; }

        public ProductModel? Product { get; init; }
    }

    public enum CloudChangeKind
    {
        Added = 0,
        Modified = 1,
        Removed = 2
    }

    public sealed class CloudProductChange
    {
        public CloudChangeKind ChangeKind { get; init; }
        public string DocumentId { get; init; } = "";
        public CloudProductDocument? Document { get; init; }
    }

    public sealed class PublicCatalogSyncPayload
    {
        public string DocumentId { get; init; } = "";
        public int ProId { get; init; }
        public IReadOnlyDictionary<string, object> Fields { get; init; } =
            new Dictionary<string, object>();
        public bool RequiresSellingPriceBackfill { get; init; }
    }

    public sealed class PrivateProductSyncPayload
    {
        public string DocumentId { get; init; } = "";
        public int ProId { get; init; }
        public IReadOnlyDictionary<string, object> Fields { get; init; } =
            new Dictionary<string, object>();
    }

    public sealed class ProductDeactivationPayload
    {
        public string DocumentId { get; init; } = "";
        public int ProId { get; init; }
        public string OriginWriteToken { get; init; } = "";
        public string Reason { get; init; } = "";
    }

    public sealed class SharedSqlUpdatePatch
    {
        public int ProId { get; init; }
        public string ProName { get; init; } = "";
        public string ProLName { get; init; } = "";
        public string ProSName { get; init; } = "";
        public string ProPrnName { get; init; } = "";
        public decimal ProWebRate { get; init; }
    }
}
