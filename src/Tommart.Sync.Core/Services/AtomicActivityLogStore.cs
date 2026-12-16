using System.Text.Json;
using Tommart_windows.Models;

namespace Tommart.Sync.Core.Services
{
    public sealed class AtomicActivityLogStore : IActivityLogger
    {
        private readonly object _lock = new object();
        private readonly string _logFilePath;
        private readonly int _maxEntries;

        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        public AtomicActivityLogStore(string? logFilePath = null, int maxEntries = 5000)
        {
            if (!string.IsNullOrWhiteSpace(logFilePath))
            {
                _logFilePath = logFilePath;
            }
            else
            {
                string folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ThomasMart");
                _logFilePath = Path.Combine(folder, "activity_logs.json");
            }

            _maxEntries = Math.Clamp(maxEntries, 100, 10000);
        }

        public string LogFilePath => _logFilePath;

        public void Add(
            int proId,
            string productName,
            string action,
            string source,
            string destination,
            string details)
        {
            lock (_lock)
            {
                List<ActivityLogModel> logs = LoadInternal();

                logs.Insert(
                    0,
                    new ActivityLogModel
                    {
                        Timestamp = DateTime.Now,
                        ProId = proId,
                        ProductName = LogSanitizer.Sanitize(productName, 180),
                        Action = LogSanitizer.Sanitize(action, 80),
                        Source = LogSanitizer.Sanitize(source, 80),
                        Destination = LogSanitizer.Sanitize(destination, 80),
                        Details = LogSanitizer.Sanitize(details, 500)
                    });

                if (logs.Count > _maxEntries)
                {
                    logs = logs.Take(_maxEntries).ToList();
                }

                SaveInternal(logs);
            }
        }

        public List<ActivityLogModel> Load()
        {
            lock (_lock)
            {
                return LoadInternal();
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                SaveInternal(new List<ActivityLogModel>());
            }
        }

        private List<ActivityLogModel> LoadInternal()
        {
            try
            {
                if (!File.Exists(_logFilePath))
                {
                    return new List<ActivityLogModel>();
                }

                string json = File.ReadAllText(_logFilePath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return new List<ActivityLogModel>();
                }

                return JsonSerializer.Deserialize<List<ActivityLogModel>>(json)
                       ?? new List<ActivityLogModel>();
            }
            catch
            {
                try
                {
                    string backupPath = _logFilePath + $".corrupt.{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}.json";
                    File.Copy(_logFilePath, backupPath, overwrite: true);
                }
                catch
                {
                }

                return new List<ActivityLogModel>();
            }
        }

        private void SaveInternal(List<ActivityLogModel> logs)
        {
            string? directory = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(logs, SerializerOptions);
            string tempPath = _logFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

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

            if (File.Exists(_logFilePath))
            {
                File.Replace(tempPath, _logFilePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, _logFilePath, overwrite: true);
            }
        }
    }
}
