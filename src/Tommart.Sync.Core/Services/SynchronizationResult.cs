namespace Tommart_windows.Services
{
    public class SyncResult
    {
        public int SqlProductCount { get; set; }
        public int FirestoreProductCount { get; set; }

        public int ProductsAdded { get; set; }
        public int ProductsUpdated { get; set; }
        public int ProductsUpdatedFromFirestore { get; set; }
        public int ProductsConflicts { get; set; }
        public int ProductsDeleted { get; set; }
        public int ProductsSoftDeactivated { get; set; }
        public int ProductsSkipped { get; set; }
        public int ProductsErrors { get; set; }
        public int ProductsUnchanged { get; set; }
        public int TotalProcessed { get; set; }

        public bool IsDryRun { get; set; }
        public bool IsSafeRecoveryMode { get; set; }
        public bool WasSkippedDueToOverlap { get; set; }

        public int TotalChanges =>
            ProductsAdded +
            ProductsUpdated +
            ProductsUpdatedFromFirestore +
            ProductsSoftDeactivated +
            ProductsConflicts;

        public bool Success { get; set; }
        public string Message { get; set; } = "";

        public int Added => ProductsAdded;
        public int Updated => ProductsUpdated;
        public int Deleted => ProductsDeleted;
        public int Unchanged => ProductsUnchanged;
    }

    public class SynchronizationResult : SyncResult
    {
    }
}
