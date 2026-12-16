# Thomas Mart — Phase 8C.2A Snapshot & Conflict Safety Report

**Scope:** Snapshot completeness guarantees, environment isolation, lossless canonicalization, and conflict quarantine behavior verified in `Tommart.Sync.Core`.

---

## 1. Snapshot Completeness & Confirmed POS Inactivity Protection

### How Incomplete or Anomalous Reads Are Blocked ([SafeSyncEngine.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/src/Tommart.Sync.Core/Services/SafeSyncEngine.cs) & [DatabaseService.cs](file:///home/obito/AndroidStudioProjects/Thomas-mart-sync/tommart-windows-connector-application/Data/DatabaseService.cs))
1. **Transactional Snapshot Read (`DatabaseService.ReadVerifiedSnapshot`):**
   - Executes `SELECT COUNT(*) FROM dbo.Product;` and `SELECT ... FROM dbo.Product ORDER BY ProId;` inside a single `IsolationLevel.RepeatableRead` transaction.
   - Verifies `!cancellationToken.IsCancellationRequested` and `products.Count == expectedCount`. Any exception, cancellation, or mismatch sets `IsComplete = false`, `WasTruncated = true`.
2. **Engine Completeness & Anomaly Gates (`ValidateSnapshotCompleteness`):**
   - **Incomplete / Truncated Snapshot:** Aborts before any cloud mutation, preserves all Firestore docs, enters `SyncLifecycleState.SafeRecovery`, and records `ConnectorErrorCategory.SNAPSHOT_ANOMALY`.
   - **Unexpected Empty Catalog:** If `state.Products` has active non-archived items (`previouslyActiveCount > 0`) and `sqlMap.Count == 0`, enters `SafeRecovery` immediately with zero deactivations.
   - **Mass-Disappearance Circuit Breaker:** If `previouslyActiveCount >= 5` and `> 50%` of active items vanish in one snapshot, enters `SafeRecovery` with zero deactivations.
3. **Point-Lookup Confirmation:**
   - Even when a single product is missing from a verified complete snapshot, `SafeSyncEngine` calls `_sqlRepository.GetProductByIdAsync(proId)` (`WHERE ProId = @ProId`). If found, deactivation aborts (`SnapshotPointCheckMismatch`).
4. **Confirmed POS Inactivity vs. Unknown Source State:**
   - `sqlProduct.ProActive == false` inside `dbo.Product` is treated as **confirmed POS inactivity** (`ProActive: false`).
   - Incomplete/failed SQL snapshots leave cloud availability untouched (`UnknownSourceState` / `SafeRecovery`).
   - Disappeared cloud items never delete or disable NSSOFT SQL rows.

---

## 2. Canonical Values: Lossless Decimal & Null/Whitespace Audit

- **Lossless Scale Normalization (`ProductHashCalculator.NormalizeDecimal`):**
  - Uses `decimal.GetBits(value)` to strip trailing fractional zeros from the exact 96-bit mantissa (`100.00m == 100m`, `12.123456789000m == 12.123456789m`) **without rounding** (`12.1234561m != 12.1234562m`).
- **Null, Empty, and Whitespace Semantics (`CanonicalizeStringForHash`):**
  - `null` -> `"<null>"` (distinct from `""` -> `"<empty>"`).
  - Outer whitespace is trimmed (`"  Tea  "` -> `"s:Tea"`, `"   "` -> `"<empty>"`) so fixed-width SQL padding does not cause sync loops.
  - Both SQL (`GetString`) and Firestore (`FirestoreCatalogGateway.MapSnapshot`) explicitly convert `DBNull` / missing fields to `""` matching `ProductModel` defaults.

---

## 3. Deterministic Field Ownership & Conflict Quarantine

| Field Category | Owner | Policy in Phase 8C.2A |
|---|---|---|
| **SQL Structural / Tax / Store Price** (`ProId`, `ProCodeInt`, `ProCodeStr`, `ProHSN`, `ProTax*`, `ProSRate`, `ProMRP`, `ProUnit`, `ProActive`, `ProGrpId`..`ProUnitId`, `ProWeighScale`) | **NSSOFT SQL** | SQL is always authoritative. Cloud drift restores SQL values; connector never writes these to SQL. |
| **Confidential Cost / Supplier** (`ProPurRate`, `ProACost`, `ProSupId`, `ProWRate`, `ProWDiscPer`) | **NSSOFT SQL (Restricted)** | Excluded from public `products/{id}`; routed only to `adminProductPrivate/{id}` (with `RequiresSellingPriceBackfill` warning when `ProSRate`/`ProWebRate`/`ProMRP` are all `0` and `ProWRate > 0`). |
| **Cloud-Only Merchandising & Stock** (`imageUrls`, `onlineCategoryId`, `isVisibleOnline`, `stock`, `quantityAvailable`, `revision`, `posSyncStatus: PENDING_POS_CREATE`) | **Cloud / Backend** | Preserved untouched (`SetOptions.MergeFields`); never hashed, overwritten, or deleted. |
| **Genuinely Shared Editable Fields** (`ProName`, `ProLName`, `ProSName`, `ProPrnName`, `ProWebRate`) | **Shared (Quarantine on Conflict)** | Single-side changes sync cleanly (SQL-to-SQL update restricted to those 5 columns). If **both** sides changed, or if no baseline exists with differing shared fields, or if `CloudRevision` jumped alongside a SQL shared edit -> **`ConflictQuarantined`**. Neither SQL nor Cloud is overwritten; diff is saved in `SyncStateSnapshot.QuarantinedConflicts` and logged. |

**Concurrent Admin Revision Guard:** Because direct Firestore `MergeFields` cannot enforce server `expectedRevision` inside a Firestore transaction, `FutureProduction` remains gated until Phase 8C.3 scoped endpoints on `otp_server_dev` enforce transactional revision checks.
