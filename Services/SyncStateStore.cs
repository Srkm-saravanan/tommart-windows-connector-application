using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Tommart_windows.Services
{
    public static class SyncStateStore
    {
        private static readonly object _lock = new object();

        private static readonly string _folderPath =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ThomasMart");

        private static readonly string _stateFilePath =
            Path.Combine(_folderPath, "sync_state.json");

        public static Dictionary<string, string> LoadProductHashes()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(_stateFilePath))
                    {
                        return new Dictionary<string, string>();
                    }

                    string json = File.ReadAllText(_stateFilePath);

                    return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                           ?? new Dictionary<string, string>();
                }
                catch
                {
                    return new Dictionary<string, string>();
                }
            }
        }

        public static void SaveProductHashes(
            Dictionary<string, string> hashes)
        {
            lock (_lock)
            {
                Directory.CreateDirectory(_folderPath);

                string json = JsonSerializer.Serialize(
                    hashes,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    });

                File.WriteAllText(_stateFilePath, json);
            }
        }
    }
}
