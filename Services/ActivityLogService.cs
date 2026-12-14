using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Tommart_windows.Models;

namespace Tommart_windows.Services
{
    public static class ActivityLogService
    {
        private static readonly object _lock = new object();

        private static readonly string _folderPath =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ThomasMart");

        private static readonly string _logFilePath =
            Path.Combine(_folderPath, "activity_logs.json");

        public static string LogFilePath => _logFilePath;

        public static void Add(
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
                        ProductName = productName ?? "",
                        Action = action ?? "",
                        Source = source ?? "",
                        Destination = destination ?? "",
                        Details = details ?? ""
                    });

                if (logs.Count > 5000)
                {
                    logs = logs.Take(5000).ToList();
                }

                SaveInternal(logs);
            }
        }

        public static List<ActivityLogModel> Load()
        {
            lock (_lock)
            {
                return LoadInternal();
            }
        }

        public static void Clear()
        {
            lock (_lock)
            {
                SaveInternal(new List<ActivityLogModel>());
            }
        }

        private static List<ActivityLogModel> LoadInternal()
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
                return new List<ActivityLogModel>();
            }
        }

        private static void SaveInternal(List<ActivityLogModel> logs)
        {
            Directory.CreateDirectory(_folderPath);

            string json = JsonSerializer.Serialize(
                logs,
                new JsonSerializerOptions
                {
                    WriteIndented = true
                });

            File.WriteAllText(_logFilePath, json);
        }
    }
}
