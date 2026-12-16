using System.Globalization;
using Tommart.Sync.Core.Models;
using Tommart_windows.Models;

namespace Tommart.Sync.Core.Services
{
    public enum IdentityValidationStatus
    {
        Valid = 0,
        InvalidSqlProId = 1,
        PendingPosCreateBlocked = 2,
        MalformedCloudDocument = 3,
        InvalidCloudProId = 4,
        AmbiguousDocumentIdentity = 5
    }

    public sealed class IdentityValidationResult
    {
        public bool IsValid => Status == IdentityValidationStatus.Valid;
        public IdentityValidationStatus Status { get; init; }
        public int? VerifiedProId { get; init; }
        public string Reason { get; init; } = "";
    }

    public static class ProductIdentityValidator
    {
        public static IdentityValidationResult ValidateSqlProduct(ProductModel? product)
        {
            if (product == null)
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.InvalidSqlProId,
                    Reason = "SQL product record is null."
                };
            }

            if (product.ProId <= 0)
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.InvalidSqlProId,
                    Reason = $"SQL product '{product.ProName}' has invalid ProId={product.ProId}. Only positive ProId values are allowed."
                };
            }

            return new IdentityValidationResult
            {
                Status = IdentityValidationStatus.Valid,
                VerifiedProId = product.ProId
            };
        }

        public static IdentityValidationResult ValidateCloudDocument(CloudProductDocument? doc)
        {
            if (doc == null || !doc.Exists)
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.MalformedCloudDocument,
                    Reason = "Cloud document does not exist."
                };
            }

            if (string.Equals(doc.PosSyncStatus, "PENDING_POS_CREATE", StringComparison.OrdinalIgnoreCase) ||
                doc.DocumentId.StartsWith("tm_app_", StringComparison.OrdinalIgnoreCase))
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.PendingPosCreateBlocked,
                    Reason = $"Document '{doc.DocumentId}' is pending POS creation (posSyncStatus='{doc.PosSyncStatus ?? ""}'); Phase 8C.1 blocks SQL insertion."
                };
            }

            if (doc.IsMalformed || doc.Product == null)
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.MalformedCloudDocument,
                    Reason = doc.MalformedReason ?? $"Cloud document '{doc.DocumentId}' is malformed or unreadable."
                };
            }

            if (!int.TryParse(doc.DocumentId, NumberStyles.None, CultureInfo.InvariantCulture, out int docNumericId) || docNumericId <= 0)
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.InvalidCloudProId,
                    Reason = $"Cloud document ID '{doc.DocumentId}' is not a positive integer POS ProId."
                };
            }

            int? explicitProId = doc.ExplicitProId ?? (doc.Product.ProId > 0 ? doc.Product.ProId : null);
            if (!explicitProId.HasValue || explicitProId.Value <= 0)
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.InvalidCloudProId,
                    Reason = $"Cloud document '{doc.DocumentId}' lacks a verified positive ProId field."
                };
            }

            if (explicitProId.Value != docNumericId)
            {
                return new IdentityValidationResult
                {
                    Status = IdentityValidationStatus.AmbiguousDocumentIdentity,
                    Reason = $"Cloud document ID '{doc.DocumentId}' mismatches ProId={explicitProId.Value}."
                };
            }

            return new IdentityValidationResult
            {
                Status = IdentityValidationStatus.Valid,
                VerifiedProId = explicitProId.Value
            };
        }
    }
}
