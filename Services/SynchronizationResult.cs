namespace Tommart_windows.Services
{
    // =========================================================
    // SYNCHRONIZATION RESULT
    // =========================================================

    public class SyncResult
    {
        // -----------------------------------------------------
        // PRODUCT COUNTS
        // -----------------------------------------------------

        public int SqlProductCount { get; set; }

        public int FirestoreProductCount { get; set; }


        // -----------------------------------------------------
        // SQL → FIRESTORE
        // -----------------------------------------------------

        public int ProductsAdded { get; set; }

        public int ProductsUpdated { get; set; }


        // -----------------------------------------------------
        // FIRESTORE → SQL
        // -----------------------------------------------------

        public int ProductsUpdatedFromFirestore { get; set; }


        // -----------------------------------------------------
        // CONFLICTS
        // -----------------------------------------------------

        public int ProductsConflicts { get; set; }


        // -----------------------------------------------------
        // DELETED
        // -----------------------------------------------------

        public int ProductsDeleted { get; set; }


        // -----------------------------------------------------
        // UNCHANGED
        // -----------------------------------------------------

        public int ProductsUnchanged { get; set; }


        // -----------------------------------------------------
        // TOTAL PROCESSED
        // -----------------------------------------------------

        public int TotalProcessed { get; set; }


        // -----------------------------------------------------
        // TOTAL CHANGES
        // -----------------------------------------------------

        public int TotalChanges =>
            ProductsAdded +
            ProductsUpdated +
            ProductsUpdatedFromFirestore +
            ProductsDeleted +
            ProductsConflicts;


        // -----------------------------------------------------
        // STATUS
        // -----------------------------------------------------

        public bool Success { get; set; }

        public string Message { get; set; } = "";


        // -----------------------------------------------------
        // COMPATIBILITY PROPERTIES
        // -----------------------------------------------------

        public int Added =>
            ProductsAdded;

        public int Updated =>
            ProductsUpdated;

        public int Deleted =>
            ProductsDeleted;

        public int Unchanged =>
            ProductsUnchanged;
    }


    // =========================================================
    // BACKWARD COMPATIBILITY
    // =========================================================

    public class SynchronizationResult : SyncResult
    {
    }
}