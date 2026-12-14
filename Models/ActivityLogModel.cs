using System;

namespace Tommart_windows.Models
{
    public class ActivityLogModel
    {
        public DateTime Timestamp { get; set; }
        public int ProId { get; set; }
        public string ProductName { get; set; } = "";
        public string Action { get; set; } = "";
        public string Source { get; set; } = "";
        public string Destination { get; set; } = "";
        public string Details { get; set; } = "";
    }
}
