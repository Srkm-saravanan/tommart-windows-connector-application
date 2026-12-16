using Google.Cloud.Firestore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tommart.Sync.Core.Models;
using Tommart.Sync.Core.Services;
using Tommart_windows.Models;

namespace Tommart_windows.Firebase
{
    public sealed class FirestoreCatalogGateway : ICloudCatalogGateway
    {
        private readonly FirestoreDb _firestoreDb;

        public FirestoreCatalogGateway(FirestoreDb firestoreDb)
        {
            _firestoreDb = firestoreDb ?? throw new ArgumentNullException(nameof(firestoreDb));
        }

        public async Task<IReadOnlyList<CloudProductDocument>> GetAllProductsAsync(CancellationToken cancellationToken)
        {
            QuerySnapshot snapshot = await _firestoreDb
                .Collection("products")
                .GetSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);

            var list = new List<CloudProductDocument>(snapshot.Count);
            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                list.Add(MapSnapshot(doc));
            }

            return list;
        }

        public async Task<CloudProductDocument?> GetProductAsync(string documentId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(documentId))
            {
                return null;
            }

            DocumentSnapshot snapshot = await _firestoreDb
                .Collection("products")
                .Document(documentId)
                .GetSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);

            return snapshot.Exists ? MapSnapshot(snapshot) : null;
        }

        public async Task UpsertPublicCatalogProductAsync(PublicCatalogSyncPayload payload, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(payload);

            var data = new Dictionary<string, object>(payload.Fields, StringComparer.Ordinal)
            {
                ["lastSyncedAt"] = Timestamp.GetCurrentTimestamp()
            };

            string[] mergeFieldNames = data.Keys.ToArray();

            DocumentReference docRef = _firestoreDb
                .Collection("products")
                .Document(payload.DocumentId);

            await docRef
                .SetAsync(data, SetOptions.MergeFields(mergeFieldNames), cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task UpsertPrivateProductDataAsync(PrivateProductSyncPayload payload, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(payload);

            var data = new Dictionary<string, object>(payload.Fields, StringComparer.Ordinal)
            {
                ["updatedAt"] = Timestamp.GetCurrentTimestamp()
            };

            string[] mergeFieldNames = data.Keys.ToArray();

            DocumentReference docRef = _firestoreDb
                .Collection("adminProductPrivate")
                .Document(payload.DocumentId);

            await docRef
                .SetAsync(data, SetOptions.MergeFields(mergeFieldNames), cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task SoftDeactivateProductAsync(ProductDeactivationPayload payload, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(payload);

            // Hard deletes are strictly prohibited. Soft-deactivate and preserve media/categories/order history.
            var patch = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["ProActive"] = false,
                ["isActive"] = false,
                ["isOrderable"] = false,
                ["isArchivedInPos"] = true,
                ["posSyncStatus"] = "ARCHIVED_IN_POS",
                ["posArchiveReason"] = payload.Reason,
                ["originWriteToken"] = payload.OriginWriteToken,
                ["lastSyncedAt"] = Timestamp.GetCurrentTimestamp()
            };

            DocumentReference docRef = _firestoreDb
                .Collection("products")
                .Document(payload.DocumentId);

            await docRef
                .SetAsync(patch, SetOptions.MergeFields(patch.Keys.ToArray()), cancellationToken)
                .ConfigureAwait(false);
        }

        public IDisposable StartListening(
            Func<IReadOnlyList<CloudProductChange>, CancellationToken, Task> onBatch,
            Action<Exception> onError,
            CancellationToken cancellationToken)
        {
            Query query = _firestoreDb.Collection("products");

            FirestoreChangeListener listener = query.Listen(snapshot =>
            {
                if (cancellationToken.IsCancellationRequested || snapshot.Changes.Count == 0)
                {
                    return;
                }

                var changes = new List<CloudProductChange>(snapshot.Changes.Count);
                foreach (DocumentChange change in snapshot.Changes)
                {
                    CloudChangeKind kind = change.ChangeType switch
                    {
                        DocumentChange.Type.Added => CloudChangeKind.Added,
                        DocumentChange.Type.Modified => CloudChangeKind.Modified,
                        DocumentChange.Type.Removed => CloudChangeKind.Removed,
                        _ => CloudChangeKind.Modified
                    };

                    changes.Add(new CloudProductChange
                    {
                        ChangeKind = kind,
                        DocumentId = change.Document.Id,
                        Document = kind == CloudChangeKind.Removed ? null : MapSnapshot(change.Document)
                    });
                }

                _ = onBatch(changes, cancellationToken);
            }, cancellationToken);

            _ = listener.ListenerTask.ContinueWith(
                task =>
                {
                    if (task.IsFaulted && task.Exception != null && !cancellationToken.IsCancellationRequested)
                    {
                        onError(task.Exception.GetBaseException());
                    }
                },
                TaskScheduler.Default);

            return new ListenerHandle(listener);
        }

        public static CloudProductDocument MapSnapshot(DocumentSnapshot document)
        {
            if (!document.Exists)
            {
                return new CloudProductDocument
                {
                    DocumentId = document.Id,
                    Exists = false
                };
            }

            try
            {
                Dictionary<string, object> raw = document.ToDictionary();

                int? explicitProId = TryReadInt(raw, nameof(ProductModel.ProId));
                string? posSyncStatus = TryReadString(raw, "posSyncStatus");
                bool? isOrderable = TryReadNullableBool(raw, "isOrderable");
                bool? isVisibleOnline = TryReadNullableBool(raw, "isVisibleOnline");
                bool? isArchivedInPos = TryReadNullableBool(raw, "isArchivedInPos");
                long? revision = TryReadLong(raw, "revision");
                string? originWriteToken = TryReadString(raw, "originWriteToken");
                string? syncHash = TryReadString(raw, "_syncHash");

                if (!TryReadRequiredBoolOrDefault(raw, nameof(ProductModel.ProActive), out bool proActive))
                {
                    return Malformed(document.Id, "Field 'ProActive' has an invalid non-boolean value.");
                }

                var model = new ProductModel
                {
                    ProId = explicitProId ?? 0,
                    ProGId = TryReadInt(raw, nameof(ProductModel.ProGId)) ?? 0,
                    ProCodeInt = TryReadInt(raw, nameof(ProductModel.ProCodeInt)) ?? 0,

                    ProCodeStr = TryReadString(raw, nameof(ProductModel.ProCodeStr)) ?? "",
                    ProName = TryReadString(raw, nameof(ProductModel.ProName)) ?? "",
                    ProLName = TryReadString(raw, nameof(ProductModel.ProLName)) ?? "",
                    ProPrnName = TryReadString(raw, nameof(ProductModel.ProPrnName)) ?? "",
                    ProSName = TryReadString(raw, nameof(ProductModel.ProSName)) ?? "",
                    ProHSN = TryReadString(raw, nameof(ProductModel.ProHSN)) ?? "",

                    ProStGrpId = TryReadInt(raw, nameof(ProductModel.ProStGrpId)) ?? 0,
                    ProGrpId = TryReadInt(raw, nameof(ProductModel.ProGrpId)) ?? 0,
                    ProDeptId = TryReadInt(raw, nameof(ProductModel.ProDeptId)) ?? 0,
                    ProTaxGrpId = TryReadInt(raw, nameof(ProductModel.ProTaxGrpId)) ?? 0,
                    ProFloorId = TryReadInt(raw, nameof(ProductModel.ProFloorId)) ?? 0,
                    ProSupId = TryReadInt(raw, nameof(ProductModel.ProSupId)) ?? 0,
                    ProSecId = TryReadInt(raw, nameof(ProductModel.ProSecId)) ?? 0,
                    ProUnitId = TryReadInt(raw, nameof(ProductModel.ProUnitId)) ?? 0,

                    ProUnit = TryReadString(raw, nameof(ProductModel.ProUnit)) ?? "",
                    ProUnitPer = TryReadDecimal(raw, nameof(ProductModel.ProUnitPer)),

                    ProAllowMeter = TryReadBool(raw, nameof(ProductModel.ProAllowMeter)),
                    ProAllowBrand = TryReadBool(raw, nameof(ProductModel.ProAllowBrand)),
                    ProAllowPattern = TryReadBool(raw, nameof(ProductModel.ProAllowPattern)),
                    ProAllowStyle = TryReadBool(raw, nameof(ProductModel.ProAllowStyle)),
                    ProAllowSize = TryReadBool(raw, nameof(ProductModel.ProAllowSize)),
                    ProAllowColor = TryReadBool(raw, nameof(ProductModel.ProAllowColor)),
                    ProAllowFromToSize = TryReadBool(raw, nameof(ProductModel.ProAllowFromToSize)),

                    ProActive = proActive,
                    ProQtyDecimal = TryReadInt(raw, nameof(ProductModel.ProQtyDecimal)) ?? 0,

                    ProMinStock = TryReadDecimal(raw, nameof(ProductModel.ProMinStock)),
                    ProTax = TryReadDecimal(raw, nameof(ProductModel.ProTax)),
                    ProMRP = TryReadDecimal(raw, nameof(ProductModel.ProMRP)),
                    ProPurRate = TryReadDecimal(raw, nameof(ProductModel.ProPurRate)),
                    ProWRate = TryReadDecimal(raw, nameof(ProductModel.ProWRate)),
                    ProSRate = TryReadDecimal(raw, nameof(ProductModel.ProSRate)),
                    ProCuRate = TryReadDecimal(raw, nameof(ProductModel.ProCuRate)),

                    ProWDiscPer = TryReadDecimal(raw, nameof(ProductModel.ProWDiscPer)),
                    ProSDiscPer = TryReadDecimal(raw, nameof(ProductModel.ProSDiscPer)),
                    ProCuDiscPer = TryReadDecimal(raw, nameof(ProductModel.ProCuDiscPer)),

                    ProSLess = TryReadDecimal(raw, nameof(ProductModel.ProSLess)),
                    ProIsParentStGrp = TryReadBool(raw, nameof(ProductModel.ProIsParentStGrp)),

                    ProCGSTPer = TryReadDecimal(raw, nameof(ProductModel.ProCGSTPer)),
                    ProSGSTPer = TryReadDecimal(raw, nameof(ProductModel.ProSGSTPer)),
                    ProIGSTPer = TryReadDecimal(raw, nameof(ProductModel.ProIGSTPer)),

                    ProBarcode = TryReadString(raw, nameof(ProductModel.ProBarcode)) ?? "",
                    ProCases = TryReadDecimal(raw, nameof(ProductModel.ProCases)),
                    ProACost = TryReadDecimal(raw, nameof(ProductModel.ProACost)),
                    ProWebRate = TryReadDecimal(raw, nameof(ProductModel.ProWebRate)),

                    ProWeighScale = TryReadBool(raw, nameof(ProductModel.ProWeighScale)),
                    ProIngrediants = TryReadString(raw, nameof(ProductModel.ProIngrediants)) ?? "",
                    ProActiveStock = TryReadBool(raw, nameof(ProductModel.ProActiveStock)),
                    ProAllowDisc = TryReadBool(raw, nameof(ProductModel.ProAllowDisc)),
                    ProIsPack = TryReadBool(raw, nameof(ProductModel.ProIsPack)),

                    ProCess = TryReadDecimal(raw, nameof(ProductModel.ProCess)),
                    ProSize = TryReadDecimal(raw, nameof(ProductModel.ProSize)),
                    ProBoxQty = TryReadDecimal(raw, nameof(ProductModel.ProBoxQty)),

                    ProIsToken = TryReadBool(raw, nameof(ProductModel.ProIsToken)),
                    ProIsCalcGiftVoucher = TryReadBool(raw, nameof(ProductModel.ProIsCalcGiftVoucher)),
                    ProDesignNo = TryReadString(raw, nameof(ProductModel.ProDesignNo)) ?? ""
                };

                return new CloudProductDocument
                {
                    DocumentId = document.Id,
                    Exists = true,
                    IsMalformed = false,
                    ExplicitProId = explicitProId,
                    PosSyncStatus = posSyncStatus,
                    IsOrderable = isOrderable,
                    IsVisibleOnline = isVisibleOnline,
                    IsArchivedInPos = isArchivedInPos,
                    Revision = revision,
                    OriginWriteToken = originWriteToken,
                    CloudSyncHash = syncHash,
                    Product = model
                };
            }
            catch (Exception ex)
            {
                return Malformed(document.Id, ex.Message);
            }
        }

        private static CloudProductDocument Malformed(string documentId, string reason) =>
            new CloudProductDocument
            {
                DocumentId = documentId,
                Exists = true,
                IsMalformed = true,
                MalformedReason = reason
            };

        private static string? TryReadString(IReadOnlyDictionary<string, object> raw, string key)
        {
            if (!raw.TryGetValue(key, out object? value) || value == null)
            {
                return null;
            }

            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static int? TryReadInt(IReadOnlyDictionary<string, object> raw, string key)
        {
            if (!raw.TryGetValue(key, out object? value) || value == null)
            {
                return null;
            }

            return value switch
            {
                int i => i,
                long l when l >= int.MinValue && l <= int.MaxValue => (int)l,
                double d when double.IsFinite(d) && d >= int.MinValue && d <= int.MaxValue && Math.Abs(d % 1) < 1e-9 => (int)d,
                string s when int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed,
                _ => null
            };
        }

        private static long? TryReadLong(IReadOnlyDictionary<string, object> raw, string key)
        {
            if (!raw.TryGetValue(key, out object? value) || value == null)
            {
                return null;
            }

            return value switch
            {
                long l => l,
                int i => i,
                double d when double.IsFinite(d) && Math.Abs(d % 1) < 1e-9 => (long)d,
                _ => null
            };
        }

        private static decimal TryReadDecimal(IReadOnlyDictionary<string, object> raw, string key)
        {
            if (!raw.TryGetValue(key, out object? value) || value == null)
            {
                return 0m;
            }

            decimal parsed = value switch
            {
                decimal m => m,
                double d when double.IsFinite(d) => Convert.ToDecimal(d, CultureInfo.InvariantCulture),
                float f when float.IsFinite(f) => Convert.ToDecimal(f, CultureInfo.InvariantCulture),
                long l => l,
                int i => i,
                string s when decimal.TryParse(s.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal d) => d,
                _ => 0m
            };

            return ProductHashCalculator.NormalizeDecimal(parsed);
        }

        private static bool TryReadBool(IReadOnlyDictionary<string, object> raw, string key)
        {
            if (!raw.TryGetValue(key, out object? value) || value == null)
            {
                return false;
            }

            return value is bool b && b;
        }

        private static bool? TryReadNullableBool(IReadOnlyDictionary<string, object> raw, string key)
        {
            if (!raw.TryGetValue(key, out object? value) || value == null)
            {
                return null;
            }

            return value is bool b ? b : null;
        }

        private static bool TryReadRequiredBoolOrDefault(IReadOnlyDictionary<string, object> raw, string key, out bool result)
        {
            if (!raw.TryGetValue(key, out object? value) || value == null)
            {
                result = false;
                return true;
            }

            if (value is bool b)
            {
                result = b;
                return true;
            }

            result = false;
            return false;
        }

        private sealed class ListenerHandle : IDisposable
        {
            private readonly FirestoreChangeListener _listener;
            private int _disposed;

            public ListenerHandle(FirestoreChangeListener listener)
            {
                _listener = listener;
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    try
                    {
                        _listener.StopAsync().GetAwaiter().GetResult();
                    }
                    catch
                    {
                    }
                }
            }
        }
    }
}
