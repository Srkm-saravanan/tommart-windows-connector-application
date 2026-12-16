using System;
using System.Collections.Generic;
using Tommart.Sync.Core.Services;

namespace Tommart_windows.Services
{
    public static class SyncStateStore
    {
        private static readonly AtomicSyncStateStore _store = new AtomicSyncStateStore();

        public static string StateFilePath => _store.StateFilePath;

        public static SyncStateLoadResult LoadState() => _store.LoadState();

        public static void SaveState(SyncStateSnapshot state) => _store.SaveState(state);

        public static Dictionary<string, string> LoadProductHashes()
        {
            SyncStateLoadResult result = _store.LoadState();
            var legacy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string id, ProductSyncCheckpoint checkpoint) in result.State.Products)
            {
                legacy[id] = checkpoint.SharedCatalogHash;
            }
            return legacy;
        }

        public static void SaveProductHashes(Dictionary<string, string> hashes)
        {
            var snapshot = new SyncStateSnapshot();
            foreach ((string id, string hash) in hashes)
            {
                snapshot.Products[id] = new ProductSyncCheckpoint
                {
                    SqlHash = hash,
                    SharedCatalogHash = hash,
                    LastSyncedUtc = DateTimeOffset.UtcNow
                };
            }
            _store.SaveState(snapshot);
        }
    }
}
