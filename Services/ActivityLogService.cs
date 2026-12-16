using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tommart.Sync.Core.Services;
using Tommart_windows.Models;

namespace Tommart_windows.Services
{
    public static class ActivityLogService
    {
        private static readonly AtomicActivityLogStore _store = new AtomicActivityLogStore();

        public static string LogFilePath => _store.LogFilePath;

        public static void Add(
            int proId,
            string productName,
            string action,
            string source,
            string destination,
            string details)
        {
            _store.Add(proId, productName, action, source, destination, details);
        }

        public static List<ActivityLogModel> Load()
        {
            return _store.Load();
        }

        public static void Clear()
        {
            _store.Clear();
        }
    }

    public sealed class ActivityLoggerAdapter : IActivityLogger
    {
        public void Add(
            int proId,
            string productName,
            string action,
            string source,
            string destination,
            string details)
        {
            ActivityLogService.Add(proId, productName, action, source, destination, details);
        }
    }
}
