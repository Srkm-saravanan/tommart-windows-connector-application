using System.Text.Json;

namespace Tommart.Sync.Core.Services
{
    public sealed class AtomicSyncStateStore : ISyncStateStore
    {
        private readonly object _lock = new object();
        private readonly string _stateFilePath;

        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        public AtomicSyncStateStore(string? stateFilePath = null)
        {
            if (!string.IsNullOrWhiteSpace(stateFilePath))
            {
                _stateFilePath = stateFilePath;
            }
            else
            {
                string folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ThomasMart");
                _stateFilePath = Path.Combine(folder, "sync_state.json");
            }
        }

        public string StateFilePath => _stateFilePath;

        public SyncStateLoadResult LoadState()
        {
            lock (_lock)
            {
                if (!File.Exists(_stateFilePath))
                {
                    return new SyncStateLoadResult
                    {
                        State = new SyncStateSnapshot(),
                        WasCorrupt = false
                    };
                }

                try
                {
                    string raw = File.ReadAllText(_stateFilePath);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        return HandleCorruptFile("Checkpoint file is empty.");
                    }

                    using JsonDocument doc = JsonDocument.Parse(raw);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        return HandleCorruptFile("Checkpoint root JSON value must be an object.");
                    }

                    // Backward compatibility with v1 flat { "101": "sha256" } dictionaries.
                    if (!doc.RootElement.TryGetProperty("Products", out _))
                    {
                        Dictionary<string, string>? legacyHashes =
                            JsonSerializer.Deserialize<Dictionary<string, string>>(raw);

                        if (legacyHashes == null)
                        {
                            return HandleCorruptFile("Legacy checkpoint deserialized to null.");
                        }

                        var migrated = new SyncStateSnapshot();
                        foreach ((string key, string hash) in legacyHashes)
                        {
                            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(hash))
                            {
                                return HandleCorruptFile($"Legacy checkpoint contains invalid entry for key '{key}'.");
                            }

                            migrated.Products[key] = new ProductSyncCheckpoint
                            {
                                SqlHash = hash,
                                SharedCatalogHash = hash,
                                LastSyncedUtc = DateTimeOffset.UtcNow
                            };
                        }

                        return new SyncStateLoadResult
                        {
                            State = migrated,
                            WasCorrupt = false
                        };
                    }

                    SyncStateSnapshot? snapshot = JsonSerializer.Deserialize<SyncStateSnapshot>(raw);
                    if (snapshot == null || snapshot.Products == null)
                    {
                        return HandleCorruptFile("Checkpoint snapshot is null or missing Products map.");
                    }

                    return new SyncStateLoadResult
                    {
                        State = snapshot,
                        WasCorrupt = false
                    };
                }
                catch (Exception ex)
                {
                    return HandleCorruptFile($"Checkpoint parse failure: {ex.Message}");
                }
            }
        }

        public void SaveState(SyncStateSnapshot state)
        {
            ArgumentNullException.ThrowIfNull(state);

            lock (_lock)
            {
                string? directory = Path.GetDirectoryName(_stateFilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                state.LastUpdatedUtc = DateTimeOffset.UtcNow;
                string json = JsonSerializer.Serialize(state, SerializerOptions);
                string tempPath = _stateFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

                using (var stream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 4096,
                    FileOptions.WriteThrough))
                using (var writer = new StreamWriter(stream))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(flushToDisk: true);
                }

                if (File.Exists(_stateFilePath))
                {
                    File.Replace(tempPath, _stateFilePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, _stateFilePath, overwrite: true);
                }
            }
        }

        private SyncStateLoadResult HandleCorruptFile(string reason)
        {
            string timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff");
            string backupPath = _stateFilePath + $".corrupt.{timestamp}.json";

            try
            {
                if (File.Exists(_stateFilePath))
                {
                    File.Copy(_stateFilePath, backupPath, overwrite: true);
                }
            }
            catch
            {
                backupPath = "";
            }

            return new SyncStateLoadResult
            {
                State = new SyncStateSnapshot
                {
                    SafeRecoveryMode = true,
                    SafeRecoveryReason = reason
                },
                WasCorrupt = true,
                CorruptBackupPath = string.IsNullOrWhiteSpace(backupPath) ? null : backupPath,
                ErrorMessage = reason
            };
        }
    }
}
