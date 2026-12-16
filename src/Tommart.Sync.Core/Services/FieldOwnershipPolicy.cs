using System.Globalization;
using Tommart.Sync.Core.Models;
using Tommart_windows.Models;

namespace Tommart.Sync.Core.Services
{
    public enum ConflictResolutionDecision
    {
        NoChange = 0,
        PushSqlToCloud = 1,
        PullAllowedCloudFieldsToSql = 2,
        ConflictQuarantined = 3,
        BlockedUnsafe = 4
    }

    public static class FieldOwnershipPolicy
    {
        public static readonly IReadOnlySet<string> ConfidentialPrivateFields =
            new HashSet<string>(StringComparer.Ordinal)
            {
                nameof(ProductModel.ProPurRate),
                nameof(ProductModel.ProACost),
                nameof(ProductModel.ProSupId),
                nameof(ProductModel.ProWRate),
                nameof(ProductModel.ProWDiscPer)
            };

        public static readonly IReadOnlySet<string> CloudOnlyPreservedFields =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "imageUrls",
                "ProImages",
                "imageUrl",
                "ProImageUrl",
                "image",
                "thumbnailUrl",
                "ProThumbnailUrl",
                "onlineCategoryId",
                "onlineCategoryName",
                "catalogCategoryId",
                "isVisibleOnline",
                "stock",
                "quantityAvailable",
                "isLowStock",
                "lowStockThreshold",
                "inventoryReorderThreshold",
                "inventoryAlertV1",
                "manualAvailabilityDisabled",
                "autoOutOfStock",
                "revision"
            };

        public static PublicCatalogSyncPayload BuildPublicCatalogPayload(
            ProductModel sqlProduct,
            string originWriteToken)
        {
            ArgumentNullException.ThrowIfNull(sqlProduct);

            bool hasPublicSellingRate =
                sqlProduct.ProSRate > 0m ||
                sqlProduct.ProWebRate > 0m ||
                sqlProduct.ProMRP > 0m;

            bool requiresSellingPriceBackfill = !hasPublicSellingRate && sqlProduct.ProWRate > 0m;

            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [nameof(ProductModel.ProId)] = sqlProduct.ProId,
                [nameof(ProductModel.ProGId)] = sqlProduct.ProGId,
                [nameof(ProductModel.ProCodeInt)] = sqlProduct.ProCodeInt,
                [nameof(ProductModel.ProCodeStr)] = sqlProduct.ProCodeStr ?? "",
                [nameof(ProductModel.ProName)] = sqlProduct.ProName ?? "",
                [nameof(ProductModel.ProLName)] = sqlProduct.ProLName ?? "",
                [nameof(ProductModel.ProPrnName)] = sqlProduct.ProPrnName ?? "",
                [nameof(ProductModel.ProSName)] = sqlProduct.ProSName ?? "",
                [nameof(ProductModel.ProHSN)] = sqlProduct.ProHSN ?? "",

                [nameof(ProductModel.ProStGrpId)] = sqlProduct.ProStGrpId,
                [nameof(ProductModel.ProGrpId)] = sqlProduct.ProGrpId,
                [nameof(ProductModel.ProDeptId)] = sqlProduct.ProDeptId,
                [nameof(ProductModel.ProTaxGrpId)] = sqlProduct.ProTaxGrpId,
                [nameof(ProductModel.ProFloorId)] = sqlProduct.ProFloorId,
                [nameof(ProductModel.ProSecId)] = sqlProduct.ProSecId,
                [nameof(ProductModel.ProUnitId)] = sqlProduct.ProUnitId,

                [nameof(ProductModel.ProUnit)] = sqlProduct.ProUnit ?? "",
                [nameof(ProductModel.ProUnitPer)] = ToDouble(sqlProduct.ProUnitPer),

                [nameof(ProductModel.ProAllowMeter)] = sqlProduct.ProAllowMeter,
                [nameof(ProductModel.ProAllowBrand)] = sqlProduct.ProAllowBrand,
                [nameof(ProductModel.ProAllowPattern)] = sqlProduct.ProAllowPattern,
                [nameof(ProductModel.ProAllowStyle)] = sqlProduct.ProAllowStyle,
                [nameof(ProductModel.ProAllowSize)] = sqlProduct.ProAllowSize,
                [nameof(ProductModel.ProAllowColor)] = sqlProduct.ProAllowColor,
                [nameof(ProductModel.ProAllowFromToSize)] = sqlProduct.ProAllowFromToSize,

                // NSSOFT active status is written as ProActive; cloud-only isVisibleOnline is NEVER overwritten.
                [nameof(ProductModel.ProActive)] = sqlProduct.ProActive,
                [nameof(ProductModel.ProQtyDecimal)] = sqlProduct.ProQtyDecimal,

                // ProMinStock is a reorder threshold (not shelf stock). ProActiveStock is NOT written as stock quantity.
                [nameof(ProductModel.ProMinStock)] = ToDouble(sqlProduct.ProMinStock),
                [nameof(ProductModel.ProTax)] = ToDouble(sqlProduct.ProTax),
                [nameof(ProductModel.ProMRP)] = ToDouble(sqlProduct.ProMRP),
                [nameof(ProductModel.ProSRate)] = ToDouble(sqlProduct.ProSRate),
                [nameof(ProductModel.ProCuRate)] = ToDouble(sqlProduct.ProCuRate),

                [nameof(ProductModel.ProSDiscPer)] = ToDouble(sqlProduct.ProSDiscPer),
                [nameof(ProductModel.ProCuDiscPer)] = ToDouble(sqlProduct.ProCuDiscPer),
                [nameof(ProductModel.ProSLess)] = ToDouble(sqlProduct.ProSLess),
                [nameof(ProductModel.ProIsParentStGrp)] = sqlProduct.ProIsParentStGrp,

                [nameof(ProductModel.ProCGSTPer)] = ToDouble(sqlProduct.ProCGSTPer),
                [nameof(ProductModel.ProSGSTPer)] = ToDouble(sqlProduct.ProSGSTPer),
                [nameof(ProductModel.ProIGSTPer)] = ToDouble(sqlProduct.ProIGSTPer),

                [nameof(ProductModel.ProBarcode)] = sqlProduct.ProBarcode ?? "",
                [nameof(ProductModel.ProCases)] = ToDouble(sqlProduct.ProCases),
                [nameof(ProductModel.ProWebRate)] = ToDouble(sqlProduct.ProWebRate),
                [nameof(ProductModel.ProWeighScale)] = sqlProduct.ProWeighScale,
                [nameof(ProductModel.ProAllowDisc)] = sqlProduct.ProAllowDisc,
                [nameof(ProductModel.ProIsPack)] = sqlProduct.ProIsPack,
                [nameof(ProductModel.ProCess)] = ToDouble(sqlProduct.ProCess),
                [nameof(ProductModel.ProSize)] = ToDouble(sqlProduct.ProSize),
                [nameof(ProductModel.ProBoxQty)] = ToDouble(sqlProduct.ProBoxQty),
                [nameof(ProductModel.ProIsToken)] = sqlProduct.ProIsToken,
                [nameof(ProductModel.ProIsCalcGiftVoucher)] = sqlProduct.ProIsCalcGiftVoucher,
                [nameof(ProductModel.ProDesignNo)] = sqlProduct.ProDesignNo ?? "",

                ["isArchivedInPos"] = false,
                ["posSyncStatus"] = "SYNCED",
                ["syncSource"] = "nssoft_connector_v8c2a",
                ["originWriteToken"] = originWriteToken,
                ["_syncHash"] = ProductHashCalculator.CalculateSharedCatalogHash(sqlProduct)
            };

            if (!string.IsNullOrWhiteSpace(sqlProduct.ProIngrediants))
            {
                fields[nameof(ProductModel.ProIngrediants)] = sqlProduct.ProIngrediants;
            }

            return new PublicCatalogSyncPayload
            {
                DocumentId = sqlProduct.ProId.ToString(CultureInfo.InvariantCulture),
                ProId = sqlProduct.ProId,
                Fields = fields,
                RequiresSellingPriceBackfill = requiresSellingPriceBackfill
            };
        }

        public static PrivateProductSyncPayload BuildPrivateProductPayload(
            ProductModel sqlProduct,
            string originWriteToken)
        {
            ArgumentNullException.ThrowIfNull(sqlProduct);

            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [nameof(ProductModel.ProId)] = sqlProduct.ProId,
                [nameof(ProductModel.ProCodeInt)] = sqlProduct.ProCodeInt,
                [nameof(ProductModel.ProPurRate)] = ToDouble(sqlProduct.ProPurRate),
                [nameof(ProductModel.ProACost)] = ToDouble(sqlProduct.ProACost),
                [nameof(ProductModel.ProSupId)] = sqlProduct.ProSupId,
                [nameof(ProductModel.ProWRate)] = ToDouble(sqlProduct.ProWRate),
                [nameof(ProductModel.ProWDiscPer)] = ToDouble(sqlProduct.ProWDiscPer),
                ["sourceSyncHash"] = ProductHashCalculator.CalculatePrivateProductHash(sqlProduct),
                ["originWriteToken"] = originWriteToken
            };

            return new PrivateProductSyncPayload
            {
                DocumentId = sqlProduct.ProId.ToString(CultureInfo.InvariantCulture),
                ProId = sqlProduct.ProId,
                Fields = fields
            };
        }

        public static List<string> GetDifferingCloudEditableFields(ProductModel sqlProduct, ProductModel cloudProduct)
        {
            ArgumentNullException.ThrowIfNull(sqlProduct);
            ArgumentNullException.ThrowIfNull(cloudProduct);

            var diffs = new List<string>();
            if (!string.Equals((sqlProduct.ProName ?? "").Trim(), (cloudProduct.ProName ?? "").Trim(), StringComparison.Ordinal))
            {
                diffs.Add(nameof(ProductModel.ProName));
            }
            if (!string.Equals((sqlProduct.ProLName ?? "").Trim(), (cloudProduct.ProLName ?? "").Trim(), StringComparison.Ordinal))
            {
                diffs.Add(nameof(ProductModel.ProLName));
            }
            if (!string.Equals((sqlProduct.ProSName ?? "").Trim(), (cloudProduct.ProSName ?? "").Trim(), StringComparison.Ordinal))
            {
                diffs.Add(nameof(ProductModel.ProSName));
            }
            if (!string.Equals((sqlProduct.ProPrnName ?? "").Trim(), (cloudProduct.ProPrnName ?? "").Trim(), StringComparison.Ordinal))
            {
                diffs.Add(nameof(ProductModel.ProPrnName));
            }
            if (ProductHashCalculator.NormalizeDecimal(sqlProduct.ProWebRate) !=
                ProductHashCalculator.NormalizeDecimal(cloudProduct.ProWebRate))
            {
                diffs.Add(nameof(ProductModel.ProWebRate));
            }

            return diffs;
        }

        public static bool HasAllowedCloudEditableDiff(ProductModel sqlProduct, ProductModel cloudProduct) =>
            GetDifferingCloudEditableFields(sqlProduct, cloudProduct).Count > 0;

        public static SharedSqlUpdatePatch BuildAllowedSqlUpdateFromCloud(
            ProductModel sqlProduct,
            ProductModel cloudProduct)
        {
            ArgumentNullException.ThrowIfNull(sqlProduct);
            ArgumentNullException.ThrowIfNull(cloudProduct);

            return new SharedSqlUpdatePatch
            {
                ProId = sqlProduct.ProId,
                ProName = string.IsNullOrWhiteSpace(cloudProduct.ProName) ? sqlProduct.ProName : cloudProduct.ProName.Trim(),
                ProLName = cloudProduct.ProLName?.Trim() ?? sqlProduct.ProLName,
                ProSName = cloudProduct.ProSName?.Trim() ?? sqlProduct.ProSName,
                ProPrnName = cloudProduct.ProPrnName?.Trim() ?? sqlProduct.ProPrnName,
                ProWebRate = cloudProduct.ProWebRate >= 0m ? ProductHashCalculator.NormalizeDecimal(cloudProduct.ProWebRate) : sqlProduct.ProWebRate
            };
        }

        public static ConflictResolutionDecision ResolvePair(
            ProductSyncCheckpoint? checkpoint,
            string currentSqlSharedHash,
            string currentCloudSharedHash,
            ProductModel sqlProduct,
            CloudProductDocument cloudDoc)
        {
            if (currentSqlSharedHash == currentCloudSharedHash)
            {
                return ConflictResolutionDecision.NoChange;
            }

            string? baselineSharedHash = checkpoint?.SharedCatalogHash;
            if (string.IsNullOrWhiteSpace(baselineSharedHash))
            {
                // First-time baseline establishment: push SQL-owned fields only if cloud has no shared-editable difference,
                // OR if both differ on shared editable fields without a baseline, quarantine so existing cloud edits are never lost.
                return HasAllowedCloudEditableDiff(sqlProduct, cloudDoc.Product!)
                    ? ConflictResolutionDecision.ConflictQuarantined
                    : ConflictResolutionDecision.PushSqlToCloud;
            }

            bool sqlChanged = currentSqlSharedHash != baselineSharedHash;
            bool cloudChanged = currentCloudSharedHash != baselineSharedHash;

            bool cloudRevisionAdvanced =
                checkpoint?.LastKnownCloudRevision != null &&
                cloudDoc.Revision.HasValue &&
                cloudDoc.Revision.Value > checkpoint.LastKnownCloudRevision.Value;

            if (sqlChanged && !cloudChanged)
            {
                // If an Admin concurrently edited a shared field (cloud revision jumped AND shared editable diff exists), quarantine!
                if (cloudRevisionAdvanced && HasAllowedCloudEditableDiff(sqlProduct, cloudDoc.Product!))
                {
                    return ConflictResolutionDecision.ConflictQuarantined;
                }

                return ConflictResolutionDecision.PushSqlToCloud;
            }

            if (!sqlChanged && cloudChanged)
            {
                return HasAllowedCloudEditableDiff(sqlProduct, cloudDoc.Product!)
                    ? ConflictResolutionDecision.PullAllowedCloudFieldsToSql
                    : ConflictResolutionDecision.PushSqlToCloud;
            }

            // Both sides changed since last baseline:
            // If differing fields include genuinely shared-editable fields, QUARANTINE and disclose instead of blindly overwriting!
            if (HasAllowedCloudEditableDiff(sqlProduct, cloudDoc.Product!))
            {
                return ConflictResolutionDecision.ConflictQuarantined;
            }

            // Only SQL-owned fields (e.g. ProSRate, ProTax) changed on both sides; SQL is deterministic owner.
            return ConflictResolutionDecision.PushSqlToCloud;
        }

        public static QuarantinedConflictRecord BuildQuarantinedConflict(
            ProductModel sqlProduct,
            CloudProductDocument cloudDoc)
        {
            ProductModel cloudProduct = cloudDoc.Product!;
            List<string> diffs = GetDifferingCloudEditableFields(sqlProduct, cloudProduct);

            return new QuarantinedConflictRecord
            {
                ProId = sqlProduct.ProId,
                ProductName = sqlProduct.ProName,
                DifferingFields = diffs,
                SqlSummary = $"Name='{sqlProduct.ProName}', WebRate={ProductHashCalculator.NormalizeDecimal(sqlProduct.ProWebRate)}",
                CloudSummary = $"Name='{cloudProduct.ProName}', WebRate={ProductHashCalculator.NormalizeDecimal(cloudProduct.ProWebRate)}",
                CloudRevision = cloudDoc.Revision,
                DetectedAtUtc = DateTimeOffset.UtcNow
            };
        }

        private static double ToDouble(decimal value) =>
            Convert.ToDouble(ProductHashCalculator.NormalizeDecimal(value), CultureInfo.InvariantCulture);
    }
}
