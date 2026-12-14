using Google.Cloud.Firestore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Tommart_windows.Data;
using Tommart_windows.Firebase;
using Tommart_windows.Models;

namespace Tommart_windows.Services
{
    public class SynchronizationService
    {
        private readonly DatabaseService _databaseService;
        private readonly FirebaseService _firebaseService;
        private readonly FirestoreDb _firestoreDb;
        private readonly SemaphoreSlim _syncLock = new SemaphoreSlim(1, 1);

        private CancellationTokenSource? _autoSyncCts;
        private FirestoreChangeListener? _firestoreListener;
        private Task? _sqlWatcherTask;
        private bool _autoSyncRunning;

        public event Action<string>? AutoSyncStatusChanged;

        public bool IsAutoSyncRunning => _autoSyncRunning;

        public SynchronizationService(
            DatabaseService databaseService,
            FirebaseService firebaseService)
        {
            _databaseService = databaseService
                ?? throw new ArgumentNullException(nameof(databaseService));

            _firebaseService = firebaseService
                ?? throw new ArgumentNullException(nameof(firebaseService));

            _firestoreDb = _firebaseService.GetFirestore()
                ?? throw new InvalidOperationException("Firestore database is not initialized.");
        }

        // =====================================================
        // MANUAL / INITIAL BIDIRECTIONAL SYNC
        // =====================================================

        public async Task<SyncResult> RunSynchronizationAsync()
        {
            await _syncLock.WaitAsync();

            try
            {
                return await SynchronizeAllAsync();
            }
            finally
            {
                _syncLock.Release();
            }
        }

        private async Task<SyncResult> SynchronizeAllAsync()
        {
            SyncResult result = new SyncResult();

            try
            {
                List<ProductModel> sqlProducts =
                    _databaseService.GetProductsForSynchronization();

                result.SqlProductCount = sqlProducts.Count;

                QuerySnapshot firestoreSnapshot =
                    await _firestoreDb.Collection("products").GetSnapshotAsync();

                result.FirestoreProductCount = firestoreSnapshot.Count;

                Dictionary<string, ProductModel> sql =
                    sqlProducts.ToDictionary(p => p.ProId.ToString());

                Dictionary<string, DocumentSnapshot> firestoreDocuments =
                    firestoreSnapshot.Documents.ToDictionary(d => d.Id);

                Dictionary<string, string> state =
                    SyncStateStore.LoadProductHashes();

                HashSet<string> ids = new HashSet<string>(sql.Keys);
                ids.UnionWith(firestoreDocuments.Keys);

                foreach (string id in ids.OrderBy(x => x, StringComparer.Ordinal))
                {
                    bool sqlExists = sql.TryGetValue(id, out ProductModel? sqlProduct);
                    bool cloudExists = firestoreDocuments.TryGetValue(id, out DocumentSnapshot? cloudDocument);

                    string mainBaselineHash = state.TryGetValue(id, out string? storedHash)
                        ? storedHash
                        : "";

                    if (sqlExists && cloudExists)
                    {
                        ProductModel? cloudProduct = TryConvertFirestoreProduct(cloudDocument!);

                        if (cloudProduct == null)
                        {
                            await WriteSingleProductAsync(sqlProduct!, "sqlserver", true);
                            result.ProductsUpdated++;
                            state[id] = CalculateProductHash(sqlProduct!);
                            Log(sqlProduct!, "Updated", "SQL Server", "Firestore", "Firestore document was unreadable; SQL Server value was restored.");
                            continue;
                        }

                        string sqlHash = CalculateProductHash(sqlProduct!);
                        string cloudHash = CalculateProductHash(cloudProduct);

                        if (sqlHash == cloudHash)
                        {
                            result.ProductsUnchanged++;
                            state[id] = sqlHash;
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(mainBaselineHash))
                        {
                            if (sqlHash == mainBaselineHash && cloudHash != mainBaselineHash)
                            {
                                bool updated = _databaseService.UpdateProductFromSynchronization(cloudProduct);

                                if (!updated)
                                {
                                    throw new Exception($"SQL Server could not update product {id} from Firestore.");
                                }

                                result.ProductsUpdated++;
                                state[id] = cloudHash;
                                Log(cloudProduct, "Updated", "Firestore", "SQL Server", "Firestore changed; SQL Server was updated.");
                                continue;
                            }

                            if (cloudHash == mainBaselineHash && sqlHash != mainBaselineHash)
                            {
                                await WriteSingleProductAsync(sqlProduct!, "sqlserver", true);
                                result.ProductsUpdated++;
                                state[id] = sqlHash;
                                Log(sqlProduct!, "Updated", "SQL Server", "Firestore", "SQL Server changed; Firestore was updated.");
                                continue;
                            }

                            // Both sides changed since the last known synchronized state.
                            // Manual sync uses SQL Server as the deterministic conflict winner.
                            await WriteSingleProductAsync(sqlProduct!, "sqlserver", true);
                            result.ProductsUpdated++;
                            state[id] = sqlHash;
                            Log(sqlProduct!, "Conflict resolved", "SQL Server", "Firestore", "Both sides changed; SQL Server value was selected.");
                            continue;
                        }

                        // No previous baseline exists. Preserve the existing Thomas Mart
                        // behavior: SQL Server is the authoritative source for first sync.
                        await WriteSingleProductAsync(sqlProduct!, "sqlserver", true);
                        result.ProductsUpdated++;
                        state[id] = sqlHash;
                        Log(sqlProduct!, "Updated", "SQL Server", "Firestore", "No previous sync state existed; SQL Server value was selected.");
                        continue;
                    }

                    if (sqlExists && !cloudExists)
                    {
                        string sqlOnlyHash = CalculateProductHash(sqlProduct!);

                        if (!string.IsNullOrWhiteSpace(mainBaselineHash) && sqlOnlyHash == mainBaselineHash)
                        {
                            bool deleted = _databaseService.DeleteProductFromSynchronization(sqlProduct!.ProId);

                            if (deleted)
                            {
                                result.ProductsDeleted++;
                                state.Remove(id);
                                Log(sqlProduct!, "Deleted", "Firestore", "SQL Server", "Firestore product was deleted; SQL Server product was deleted to match.");
                            }
                            else
                            {
                                result.ProductsUnchanged++;
                            }
                        }
                        else
                        {
                            await WriteSingleProductAsync(sqlProduct!, "sqlserver", true);
                            result.ProductsAdded++;
                            state[id] = sqlOnlyHash;
                            Log(sqlProduct!, "Added", "SQL Server", "Firestore", "Product existed in SQL Server but not Firestore.");
                        }

                        continue;
                    }

                    if (!sqlExists && cloudExists)
                    {
                        ProductModel? cloudProduct = TryConvertFirestoreProduct(cloudDocument!);

                        if (cloudProduct == null)
                        {
                            await cloudDocument!.Reference.DeleteAsync();
                            result.ProductsDeleted++;
                            state.Remove(id);
                            continue;
                        }

                        string cloudHash = CalculateProductHash(cloudProduct);

                        if (!string.IsNullOrWhiteSpace(mainBaselineHash) && cloudHash == mainBaselineHash)
                        {
                            await cloudDocument!.Reference.DeleteAsync();
                            result.ProductsDeleted++;
                            state.Remove(id);
                            Log(cloudProduct, "Deleted", "SQL Server", "Firestore", "SQL Server product was deleted; Firestore product was deleted to match.");
                        }
                        else
                        {
                            bool inserted = _databaseService.UpsertProductFromSynchronization(cloudProduct);

                            if (!inserted)
                            {
                                throw new Exception($"SQL Server could not insert product {id} from Firestore.");
                            }

                            result.ProductsAdded++;
                            state[id] = cloudHash;
                            Log(cloudProduct, "Added", "Firestore", "SQL Server", "Product existed in Firestore but not SQL Server.");
                        }
                    }
                }

                SyncStateStore.SaveProductHashes(state);

                result.SqlProductCount = _databaseService.GetProductCount();
                result.FirestoreProductCount =
                    (await _firestoreDb.Collection("products").GetSnapshotAsync()).Count;
                result.TotalProcessed =
                    result.ProductsAdded +
                    result.ProductsUpdated +
                    result.ProductsDeleted +
                    result.ProductsUnchanged;
                result.Success = true;
                result.Message = "Bidirectional synchronization completed successfully.";

                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message =
                    "Synchronization failed.\n\n" + ex.Message;
                return result;
            }
        }

        // =====================================================
        // AUTO SYNC
        // =====================================================

        public async Task StartAutoSyncAsync()
        {
            if (_autoSyncRunning)
            {
                return;
            }

            AutoSyncStatusChanged?.Invoke("Preparing automatic synchronization...");

            SyncResult initial = await RunSynchronizationAsync();

            if (!initial.Success)
            {
                AutoSyncStatusChanged?.Invoke("Auto Sync error: " + initial.Message);
                throw new Exception(initial.Message);
            }

            _autoSyncCts = new CancellationTokenSource();
            _autoSyncRunning = true;

            Query query = _firestoreDb.Collection("products");

            _firestoreListener = query.Listen(snapshot =>
            {
                _ = HandleFirestoreChangesAsync(snapshot);
            });

            _sqlWatcherTask = Task.Run(
                () => SqlWatcherLoopAsync(_autoSyncCts.Token),
                _autoSyncCts.Token);

            AutoSyncStatusChanged?.Invoke("Auto Sync ON — listening to SQL Server and Firestore.");
        }

        public async Task StopAutoSyncAsync()
        {
            if (!_autoSyncRunning)
            {
                return;
            }

            _autoSyncRunning = false;

            try
            {
                _autoSyncCts?.Cancel();

                if (_firestoreListener != null)
                {
                    await _firestoreListener.StopAsync();
                    _firestoreListener = null;
                }

                if (_sqlWatcherTask != null)
                {
                    try
                    {
                        await _sqlWatcherTask;
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            }
            finally
            {
                _sqlWatcherTask = null;
                _autoSyncCts?.Dispose();
                _autoSyncCts = null;
            }

            AutoSyncStatusChanged?.Invoke("Auto Sync OFF.");
        }

        private async Task SqlWatcherLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await ProcessSqlChangesAsync();
                }
                catch (Exception ex)
                {
                    AutoSyncStatusChanged?.Invoke("SQL listener error: " + ex.Message);
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task ProcessSqlChangesAsync()
        {
            if (!_autoSyncRunning)
            {
                return;
            }

            await _syncLock.WaitAsync();

            try
            {
                List<ProductModel> sqlProducts =
                    _databaseService.GetProductsForSynchronization();

                Dictionary<string, string> state =
                    SyncStateStore.LoadProductHashes();

                Dictionary<string, ProductModel> sql =
                    sqlProducts.ToDictionary(p => p.ProId.ToString());

                HashSet<string> ids = new HashSet<string>(state.Keys);
                ids.UnionWith(sql.Keys);

                foreach (string id in ids.OrderBy(x => x, StringComparer.Ordinal))
                {
                    // =================================================
                    // SQL PRODUCT DOES NOT EXIST
                    // =================================================

                    if (!sql.TryGetValue(id, out ProductModel? sqlProduct))
                    {
                        if (!state.TryGetValue(id, out string? missingBaseline))
                        {
                            continue;
                        }

                        DocumentSnapshot missingCloud = await _firestoreDb
                            .Collection("products")
                            .Document(id)
                            .GetSnapshotAsync();

                        if (!missingCloud.Exists)
                        {
                            state.Remove(id);
                            continue;
                        }

                        ProductModel? missingCloudProduct =
                            TryConvertFirestoreProduct(missingCloud);

                        if (missingCloudProduct == null)
                        {
                            continue;
                        }

                        string missingCloudHash =
                            CalculateProductHash(missingCloudProduct);

                        if (missingCloudHash == missingBaseline)
                        {
                            await missingCloud.Reference.DeleteAsync();

                            state.Remove(id);

                            Log(
                                missingCloudProduct,
                                "Deleted",
                                "SQL Server",
                                "Firestore",
                                "SQL Server product was deleted while Auto Sync was enabled; the unchanged Firestore copy was removed.");
                        }
                        else
                        {
                            bool restored =
                                _databaseService.UpsertProductFromSynchronization(
                                    missingCloudProduct);

                            if (restored)
                            {
                                sql[id] = missingCloudProduct;
                                state[id] = missingCloudHash;

                                Log(
                                    missingCloudProduct,
                                    "Added",
                                    "Firestore",
                                    "SQL Server",
                                    "Firestore had a newer product value while the SQL product was missing; the Firestore product was restored to SQL.");
                            }
                        }

                        continue;
                    }

                    // =================================================
                    // NEW SQL PRODUCT / NO BASELINE YET
                    // =================================================
                    //
                    // This is the important case for a product inserted
                    // into SQL after the previous synchronization. The old
                    // code skipped it because it required an existing state
                    // hash. New SQL products must instead be detected and
                    // pushed to Firestore automatically.
                    // =================================================

                    if (!state.TryGetValue(id, out string? previousHash))
                    {
                        DocumentSnapshot newCloud = await _firestoreDb
                            .Collection("products")
                            .Document(id)
                            .GetSnapshotAsync();

                        if (!newCloud.Exists)
                        {
                            string newSqlHash =
                                CalculateProductHash(sqlProduct);

                            await WriteSingleProductAsync(
                                sqlProduct,
                                "sqlserver",
                                true);

                            state[id] = newSqlHash;

                            Log(
                                sqlProduct,
                                "Added",
                                "SQL Server",
                                "Firestore",
                                "New SQL Server product was detected automatically and added to Firestore.");

                            continue;
                        }

                        ProductModel? existingCloudProduct =
                            TryConvertFirestoreProduct(newCloud);

                        if (existingCloudProduct == null)
                        {
                            string newSqlHash =
                                CalculateProductHash(sqlProduct);

                            await WriteSingleProductAsync(
                                sqlProduct,
                                "sqlserver",
                                true);

                            state[id] = newSqlHash;

                            Log(
                                sqlProduct,
                                "Updated",
                                "SQL Server",
                                "Firestore",
                                "SQL Server product had no stored sync state and its Firestore document could not be read; SQL Server value was written to Firestore.");

                            continue;
                        }

                        string newSqlProductHash =
                            CalculateProductHash(sqlProduct);

                        string existingCloudHash =
                            CalculateProductHash(existingCloudProduct);

                        if (newSqlProductHash == existingCloudHash)
                        {
                            state[id] = newSqlProductHash;
                            continue;
                        }

                        // A cloud document already exists but this application
                        // has no baseline for it. Keep the existing Firestore
                        // value rather than overwriting it blindly.
                        bool firstObservationUpdated =
                            _databaseService.UpdateProductFromSynchronization(
                                existingCloudProduct);

                        if (firstObservationUpdated)
                        {
                            sql[id] = existingCloudProduct;
                            state[id] = existingCloudHash;

                            Log(
                                existingCloudProduct,
                                "Updated",
                                "Firestore",
                                "SQL Server",
                                "Product had no stored sync state and both databases contained different values; the existing Firestore value was selected.");
                        }

                        continue;
                    }

                    // =================================================
                    // EXISTING SQL PRODUCT
                    // =================================================

                    string currentSqlHash =
                        CalculateProductHash(sqlProduct);

                    // SQL did not change. Do absolutely nothing.
                    // This prevents the two-second watcher from repeatedly
                    // writing the same Firestore document.
                    if (currentSqlHash == previousHash)
                    {
                        continue;
                    }

                    DocumentSnapshot currentCloud = await _firestoreDb
                        .Collection("products")
                        .Document(id)
                        .GetSnapshotAsync();

                    // Firestore document disappeared while SQL changed.
                    if (!currentCloud.Exists)
                    {
                        await WriteSingleProductAsync(
                            sqlProduct,
                            "sqlserver",
                            true);

                        state[id] = currentSqlHash;

                        Log(
                            sqlProduct,
                            "Added",
                            "SQL Server",
                            "Firestore",
                            "SQL Server product changed and its Firestore document was missing; the Firestore document was recreated automatically.");

                        continue;
                    }

                    ProductModel? currentCloudProduct =
                        TryConvertFirestoreProduct(currentCloud);

                    if (currentCloudProduct == null)
                    {
                        await WriteSingleProductAsync(
                            sqlProduct,
                            "sqlserver",
                            true);

                        state[id] = currentSqlHash;

                        Log(
                            sqlProduct,
                            "Updated",
                            "SQL Server",
                            "Firestore",
                            "SQL Server product changed and the Firestore document could not be read; SQL Server value was restored to Firestore.");

                        continue;
                    }

                    string currentCloudHash =
                        CalculateProductHash(currentCloudProduct);

                    // Only SQL changed since the last synchronized state.
                    // Push ONLY this product to Firestore.
                    if (currentCloudHash == previousHash)
                    {
                        await WriteSingleProductAsync(
                            sqlProduct,
                            "sqlserver",
                            true);

                        state[id] = currentSqlHash;

                        Log(
                            sqlProduct,
                            "Updated",
                            "SQL Server",
                            "Firestore",
                            "SQL Server changed; Auto Sync pushed the changed product to Firestore.");

                        continue;
                    }

                    // =================================================
                    // BOTH SIDES CHANGED
                    // =================================================

                    if (currentCloudHash != currentSqlHash)
                    {
                        bool updated =
                            _databaseService.UpdateProductFromSynchronization(
                                currentCloudProduct);

                        if (updated)
                        {
                            sql[id] = currentCloudProduct;
                            state[id] = currentCloudHash;

                            Log(
                                currentCloudProduct,
                                "Conflict resolved",
                                "Firestore",
                                "SQL Server",
                                "Both SQL Server and Firestore changed after the last synchronized state; Firestore value was selected.");
                        }
                    }
                }

                SyncStateStore.SaveProductHashes(state);
            }
            finally
            {
                _syncLock.Release();
            }
        }

        private async Task HandleFirestoreChangesAsync(QuerySnapshot snapshot)
        {
            if (!_autoSyncRunning || snapshot.Changes.Count == 0)
            {
                return;
            }

            try
            {
                await _syncLock.WaitAsync();

                try
                {
                    // One SQL read for the complete Firestore change batch.
                    // This is especially important for the initial listener snapshot,
                    // which can contain all existing product documents.
                    Dictionary<string, ProductModel> sqlProducts =
                        _databaseService
                            .GetProductsForSynchronization()
                            .ToDictionary(p => p.ProId.ToString());

                    Dictionary<string, string> state =
                        SyncStateStore.LoadProductHashes();

                    foreach (DocumentChange change in snapshot.Changes)
                    {
                        try
                        {
                            await ProcessFirestoreChangeAsync(
                                change,
                                sqlProducts,
                                state);
                        }
                        catch (Exception ex)
                        {
                            AutoSyncStatusChanged?.Invoke(
                                "Firestore listener error for " +
                                change.Document.Id + ": " +
                                ex.Message);
                        }
                    }

                    SyncStateStore.SaveProductHashes(state);
                }
                finally
                {
                    _syncLock.Release();
                }
            }
            catch (Exception ex)
            {
                AutoSyncStatusChanged?.Invoke(
                    "Firestore listener error: " + ex.Message);
            }
        }

        private async Task ProcessFirestoreChangeAsync(
            DocumentChange change,
            Dictionary<string, ProductModel> sqlProducts,
            Dictionary<string, string> state)
        {
            string id = change.Document.Id;

            if (change.ChangeType.ToString() == "Removed")
            {
                if (sqlProducts.TryGetValue(id, out ProductModel? sqlProduct))
                {
                    string removedSqlHash = CalculateProductHash(sqlProduct);
                    string removedBaseline = state.TryGetValue(id, out string? stored)
                        ? stored
                        : "";

                    if (string.IsNullOrWhiteSpace(removedBaseline) || removedSqlHash == removedBaseline)
                    {
                        _databaseService.DeleteProductFromSynchronization(sqlProduct.ProId);
                        sqlProducts.Remove(id);
                        state.Remove(id);
                        Log(sqlProduct, "Deleted", "Firestore", "SQL Server", "Firestore document was deleted while Auto Sync was enabled.");
                    }
                }

                return;
            }

            ProductModel? firestoreChangedProduct = TryConvertFirestoreProduct(change.Document);

            if (firestoreChangedProduct == null)
            {
                return;
            }

            string firestoreChangedHash = CalculateProductHash(firestoreChangedProduct);

            if (!sqlProducts.TryGetValue(id, out ProductModel? sqlProductCurrent))
            {
                _databaseService.UpsertProductFromSynchronization(firestoreChangedProduct);
                sqlProducts[id] = firestoreChangedProduct;
                state[id] = firestoreChangedHash;
                Log(firestoreChangedProduct, "Added", "Firestore", "SQL Server", "Firestore product was added while Auto Sync was enabled.");
                return;
            }

            string currentSqlHash = CalculateProductHash(sqlProductCurrent);

            if (currentSqlHash == firestoreChangedHash)
            {
                state[id] = firestoreChangedHash;
                return;
            }

            string currentBaseline = state.TryGetValue(id, out string? storedHash)
                ? storedHash
                : "";

            if (string.IsNullOrWhiteSpace(currentBaseline) || currentSqlHash == currentBaseline)
            {
                bool updated = _databaseService.UpdateProductFromSynchronization(firestoreChangedProduct);

                if (!updated)
                {
                    throw new Exception("SQL Server update returned no affected rows.");
                }

                sqlProducts[id] = firestoreChangedProduct;
                state[id] = firestoreChangedHash;
                Log(firestoreChangedProduct, "Updated", "Firestore", "SQL Server", "Firestore changed; Auto Sync updated SQL Server.");
            }
            else
            {
                // Both sides changed. The Firestore event is the latest observed event,
                // so Auto Sync uses Firestore as the conflict winner.
                bool updated = _databaseService.UpdateProductFromSynchronization(firestoreChangedProduct);

                if (updated)
                {
                    sqlProducts[id] = firestoreChangedProduct;
                    state[id] = firestoreChangedHash;
                    Log(firestoreChangedProduct, "Conflict resolved", "Firestore", "SQL Server", "Both sides changed; latest Firestore event was selected.");
                }
            }
        }

        // =====================================================
        // FIRESTORE WRITE
        // =====================================================

        private async Task WriteSingleProductAsync(
            ProductModel product,
            string source,
            bool verify)
        {
            DocumentReference document = _firestoreDb
                .Collection("products")
                .Document(product.ProId.ToString());

            Dictionary<string, object> data =
                CreateProductDictionary(product, source);

            await document.SetAsync(data, SetOptions.MergeAll);

            if (!verify)
            {
                return;
            }

            DocumentSnapshot verification = await document.GetSnapshotAsync();

            ProductModel? verifiedProduct =
                TryConvertFirestoreProduct(verification);

            if (verifiedProduct == null ||
                CalculateProductHash(verifiedProduct) != CalculateProductHash(product))
            {
                throw new Exception(
                    $"Firestore verification failed for ProId {product.ProId}. The document did not contain the expected product values after the write.");
            }
        }

        private static Dictionary<string, object> CreateProductDictionary(
            ProductModel product,
            string source)
        {
            Dictionary<string, object> data =
                new Dictionary<string, object>();

            foreach (PropertyInfo property in typeof(ProductModel).GetProperties())
            {
                object? value = property.GetValue(product);

                if (value == null)
                {
                    data[property.Name] = null!;
                    continue;
                }

                // Firestore does not accept System.Decimal directly.
                // Store decimal values as doubles, then convert them back
                // to decimal when reading the document.
                if (property.PropertyType == typeof(decimal) ||
                    property.PropertyType == typeof(decimal?))
                {
                    data[property.Name] =
                        Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
                }
                else
                {
                    data[property.Name] = value;
                }
            }

            data["syncSource"] = source;
            data["_syncHash"] = CalculateProductHash(product);
            data["lastSyncedAt"] = Timestamp.GetCurrentTimestamp();

            return data;
        }

        // =====================================================
        // FIRESTORE -> PRODUCT MODEL
        // =====================================================

        private static ProductModel? TryConvertFirestoreProduct(
            DocumentSnapshot document)
        {
            try
            {
                if (!document.Exists)
                {
                    return null;
                }

                string json = JsonSerializer.Serialize(document.ToDictionary());

                return JsonSerializer.Deserialize<ProductModel>(json);
            }
            catch
            {
                return null;
            }
        }

        private static int ParseId(string id)
        {
            return int.TryParse(id, out int value) ? value : 0;
        }

        // =====================================================
        // HASH
        // =====================================================

        private static string CalculateProductHash(ProductModel product)
        {
            StringBuilder canonical = new StringBuilder();

            foreach (PropertyInfo property in typeof(ProductModel)
                .GetProperties()
                .OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                object? value = property.GetValue(product);
                string text;

                if (value == null)
                {
                    text = "<null>";
                }
                else if (value is decimal decimalValue)
                {
                    text = decimalValue.ToString("G29", System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (value is double doubleValue)
                {
                    text = doubleValue.ToString("G17", System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (value is float floatValue)
                {
                    text = floatValue.ToString("G9", System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (value is IFormattable formattable)
                {
                    text = formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                }
                else
                {
                    text = value.ToString() ?? "";
                }

                canonical.Append(property.Name.Length);
                canonical.Append(':');
                canonical.Append(property.Name);
                canonical.Append('=');
                canonical.Append(text.Length);
                canonical.Append(':');
                canonical.Append(text);
                canonical.Append('|');
            }

            byte[] bytes = Encoding.UTF8.GetBytes(canonical.ToString());
            byte[] hashBytes = SHA256.HashData(bytes);
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        private static void Log(
            ProductModel product,
            string action,
            string source,
            string destination,
            string details)
        {
            ActivityLogService.Add(
                product.ProId,
                product.ProName,
                action,
                source,
                destination,
                details);
        }

        // =====================================================
        // COMPATIBILITY
        // =====================================================

        public async Task<int> RunInitialSynchronizationAsync()
        {
            SyncResult result = await RunSynchronizationAsync();

            if (!result.Success)
            {
                throw new Exception(result.Message);
            }

            return result.TotalChanges;
        }
    }
}
