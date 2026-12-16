# Thomas Mart — Shared POS ↔ Firebase Integration Contract Draft

**Status:** Draft Contract (Phase 3C.1 — Pending SQL Schema Discovery)  
**Boundary:** `Thomas Mart Android / iOS` → `Shared Render Backend (otp_server)` → `Firebase (Firestore + Storage)` ↔ `C# Windows Connector` ↔ `Local SQL Server (THOMAS_TRADERS)` ↔ `NSSOFT Billing`  
**Constraint:** Connector remains independent of Android/iOS UI internals; NSSOFT continues operating uninterrupted.

---

## 1. Product Identity & Creation Architecture

### Verified Current Connector Behavior (`SynchronizationService.cs` & `DatabaseService.cs`)
- **ID Parsing:** `ParseId(string)` (`SynchronizationService.cs:916-919`) is unused. Firestore keys are matched strictly by `sqlProduct.ProId.ToString()`. `TryConvertFirestoreProduct` (`lines 896-914`) does **not** populate `ProId` from `document.Id`.
- **Non-numeric Firestore IDs:** Ignored by SQL dictionary lookup (`sql.TryGetValue(id)`), treated as Firestore-only (`!sqlExists && cloudExists`). If deserialization fails, `SynchronizeAllAsync:203-208` **deletes the Firestore document**. If deserialization succeeds and `ProId` is missing (`0`), `UpsertProductFromSynchronization` checks `GetProductById(0)` and either **overwrites SQL `ProId = 0`** or executes `INSERT INTO dbo.Product (..., ProId, ...)`.
- **SQL `INSERT` Risk:** `UpsertProductFromSynchronization` (`DatabaseService.cs:1085-1086`) includes `ProId` in the `INSERT` column list. If `dbo.Product.ProId` is a SQL `IDENTITY` column, every new mobile product insert fails (SQL Error 544). No relational validation is performed on `ProGrpId`, `ProUnitId`, `ProTaxGrpId`, etc.

### Proposed Safe Product Creation Workflow (Candidate — Pending `07_PRODUCT_ID_AND_DEFAULTS.sql`)
1. **Admin Request (`otp_server`):** Admin submits `upsertAdminProduct` (with `clientRequestId` / idempotency key) via Render backend.
2. **Durable Pending State:** Backend creates/updates `products/{cloudProductId}` with `posSyncStatus: "pending_pos_create"` (and `isOrderable: false`, `pendingPosPayload: { ... }`), preserving `cloudProductId` as the canonical Firestore document ID if desired—or using a `posMapping` lookup.
   - *Important Historical Preservation Rule:* **Never rename or delete existing `products/{ProId}` document IDs referenced by historical orders.** For existing POS products, `docId == ProId.ToString()` remains intact. For new mobile-created products, either keep `docId` and store `posProId: <int>` + index `posProductMap/{ProId} -> cloudProductId`, OR allocate `ProId` first via connector before finalizing `products/{ProId}` (requires synchronous/queued creation before `isOrderable: true`). Storing `posProId` on `products/{docId}` plus a lookup map avoids breaking references if `docId` is generated at request time!
3. **NSSOFT Validation:** Connector validates mandatory `dbo.Product` defaults (`07_PRODUCT_ID_AND_DEFAULTS.sql`), valid `ProTaxGrpId` / `ProUnitId` / `ProGrpId`, and barcode uniqueness (`ProBarcode`).
4. **SQL Identity Allocation:** Connector allocates `ProId` inside a SQL transaction (omitting `ProId` if `IDENTITY`, or using NSSOFT's verified allocation mechanism if non-`IDENTITY`) and inserts the row with NSSOFT-safe defaults.
5. **POS Acknowledgment:** Connector reports success (`posProId`, `posSyncStatus: "synced"`, `posSyncedAt`) or structured validation failure (`posSyncStatus: "failed"`, `posSyncError`) back to `otp_server` / Firestore.
6. **Cloud Association:** Backend links `posProId` ↔ `cloudProductId` atomically.
7. **Orderability Gate:** `isOrderable` becomes `true` **only** when `posSyncStatus == "synced"`, `ProActive == true`, required pricing/unit fields are valid, and `stock > 0` (unless backorder allowed).

---

## 2. Field Ownership & Public vs. Restricted Data Boundary

Currently, `CreateProductDictionary` (`SynchronizationService.cs:853-890`) writes **all 58 SQL columns**—including purchase costs `ProPurRate`, `ProACost`, and supplier ID `ProSupId`—into `products/{ProId}` via `SetOptions.MergeAll`.

### Recommended Field Ownership Matrix

| Category | Fields | Owner | Sync Direction | Public `products` Doc? |
|---|---|---|---|---|
| **SQL Identity & Tax/POS Structure** | `ProId`, `ProCodeInt`, `ProCodeStr`, `ProHSN`, `ProTaxGrpId`, `ProTax`, `ProCGSTPer`, `ProSGSTPer`, `ProIGSTPer`, `ProCess`, `ProQtyDecimal`, `ProWeighScale`, `ProAllowDisc`, `ProIsPack`, `ProIsToken`, `ProIsCalcGiftVoucher` | **SQL / NSSOFT** | SQL → Cloud | Yes (read-only to mobile) |
| **Private Financial & Supplier Data** | `ProPurRate`, `ProACost`, `ProSupId`, `ProWDiscPer` (cost/wholesale internals) | **SQL / NSSOFT** | SQL → Restricted Admin Doc (`adminProductPrivate/{productId}` or Render API only) | **NO — Remove from public `products`** |
| **Shared Editable Catalogue** | `ProName`, `ProLName`, `ProSName`, `ProPrnName`, `ProBarcode`, `ProSRate`, `ProMRP`, `ProWebRate`, `ProActive`, `ProUnit`, `ProUnitId`, `ProUnitPer`, `ProMinStock`, `ProIngrediants`, `ProGrpId`/`categoryId` | **Shared (Governed)** | Bidirectional with `revision` + `updatedFields` + origin | Yes |
| **Cloud-Only Product Media** | `imageUrls`, `imageUrl`, `thumbnailUrl` | **Firebase / Thomas Mart** | Cloud Only (never touched by SQL sync) | Yes |
| **Cloud-Only Marketing Metadata** | `description`, `searchKeywords`, `tags`, `isFeatured`, `displayOrder`, `seoSlug` | **Firebase / Thomas Mart** | Cloud Only (never touched by SQL sync) | Yes |
| **Inventory Quantity** | `stock`, `quantityAvailable` (legacy alias), `reservedStock`, `availableOnlineStock` | **Dual-Source Event Ledger** | Signed delta events (never full snapshot overwrite) | Yes (read-only derived balance) |
| **Internal Sync Metadata** | `posSyncStatus`, `posSyncRevision`, `lastWriteToken`, `lastSyncedAt`, `isArchivedInPos` | **Connector / Backend** | System managed | Minimal status only |

### Image Preservation & Archival Policy
- **Merge-only writes:** Connector must use explicit `SetOptions.MergeFields(...)` restricted to SQL-owned/shared fields—never whole-document replacement and never touching `imageUrls`/`imageUrl`.
- **Deactivation != Deletion:** Disabling a product (`setProductAvailability` / `ProActive = false`) sets `ProActive = false` while keeping the record, images, barcode mapping, and historical order links intact. Hard deletion (`DeleteAsync()` / `DELETE FROM dbo.Product`) is prohibited in sync; SQL deletion translates to `{ ProActive: false, isArchivedInPos: true }`.

---

## 3. Category & Master Data Contract

- **Current Gap:** `dbo.Product` stores 9 integer master IDs (`ProGId`, `ProStGrpId`, `ProGrpId`, `ProDeptId`, `ProSecId`, `ProFloorId`, `ProSupId`, `ProUnitId`, `ProTaxGrpId`) with no master table queries in the connector.
- **Target Contract (`categories/{categoryId}`):**
  - Pending `05_CATEGORY_AND_MASTER_TABLE_DISCOVERY.sql` to identify which SQL table (`ProGrpId` vs `ProStGrpId` vs `ProDeptId`) represents NSSOFT categories.
  - Each mapped category carries `posMasterType` (e.g., `"ProGrpId"`), `posMasterId` (`int`), `posName` (`string`, synced from NSSOFT), `displayName` (cloud override), `imageUrl` (cloud-only), `displayOrder`, `isActive`, `isVisibleOnline`.
  - Mobile product creation must select a valid mapped category (`posMasterId`) or use an owner-approved default SQL group ID so NSSOFT foreign keys/reports remain valid.

---

## 4. Event-Based Inventory Synchronization Contract

### Fractional & Weighted Product Compatibility
- `ProductModel` contains `ProWeighScale` (`bool`), `ProQtyDecimal` (`int`), `ProAllowMeter` (`bool`), `ProUnit` (`string`), `ProUnitPer` (`decimal`), `ProBoxQty` (`decimal`), `ProCases` (`decimal`).
- Current Android development uses **integer** `stock` / `quantityAvailable`.
- **Compatibility Rules:**
  1. Store exact decimal quantities (`decimal(18,3)` or integer milli-units / `stock` + `qtyDecimal`) in the shared inventory ledger so NSSOFT weighted sales (e.g., `0.250 kg`) and pack conversions (`ProUnitPer`) never suffer rounding drift.
  2. For standard unit items (`ProQtyDecimal == 0 && !ProWeighScale`), `stock` equals exact integer count.
  3. For weighted/fractional items (`ProWeighScale == true` or `ProQtyDecimal > 0`), either sell online in fixed pre-packed units (e.g., `500g` pack mapped to `0.500` base unit via `onlineUnitMultiplier`) or upgrade Android/iOS cart quantities to decimal before enabling those SKUs online.

### Canonical `InventoryMovementEvent` Schema

Every movement from **either** NSSOFT or Thomas Mart emits an immutable event:

```json
{
  "eventId": "pos:bill:10492:line:2",
  "source": "pos_sql | thomasmart_order | thomasmart_admin",
  "movementType": "PHYSICAL_SALE | ONLINE_SALE | PHYSICAL_RETURN | ONLINE_CANCELLATION | RESTOCK | STOCK_CORRECTION | WASTAGE | OPENING_RECONCILIATION",
  "proId": 1024,
  "productId": "1024",
  "quantityDelta": -3.000,
  "unit": "PCS",
  "referenceId": "ORD-20261214-0088",
  "originWriteToken": "connector-instance-01",
  "baselineRevision": 42,
  "occurredAt": "2026-12-14T15:30:00Z",
  "processingState": "pending | applied | rejected | failed",
  "appliedAt": null,
  "errorMessage": null
}
```

### Movement Semantics & Idempotency Rules
- **Physical Sale / Purchase / Physical Return / Wastage / Opening Reconciliation:** Detected via SQL Change Tracking or NSSOFT billing/purchase/adjustment tables (`04_INVENTORY_AND_BILLING_DISCOVERY.sql`). Connector assigns deterministic `eventId` (e.g., `pos:{table}:{pk}:{line}:{version}`), skips any SQL row tagged with the connector's own `originWriteToken` (preventing echo loops), and posts signed `quantityDelta` to `otp_server` / Firestore transactionally.
- **Online Sale / Online Cancellation / Admin `adjustProductInventory`:** Created transactionally by `otp_server` when an order is confirmed, cancelled, or adjusted (`Stock In`, `Stock Out`, `Inventory Correction`). Connector consumes pending events, applies the SQL stock update + inserts `eventId` into SQL `ProcessedEvents` **inside the same `SqlTransaction`**, then marks `processingState: "applied"` in cloud.
- **Stock Correction (`Inventory Correction`):** Must carry the Admin's observed `baselineRevision` / `expectedCurrentStock` or convert into a signed `quantityDelta` at execution time so concurrent physical sales are not silently wiped.

---

## 5. Connector Health, Freshness & Offline Ordering Policy

Maintain a single lease/heartbeat document (`systemHealth/posConnector`):
- `connectorId`, `status` (`online | degraded | offline`), `lastHeartbeatAt`, `lastSuccessfulSyncAt`, `pendingOutboxCount`, `sqlConnected`, `schemaVersion`.
- **Freshness Threshold:** If `now - lastHeartbeatAt > 120s`, Thomas Mart backend treats the store POS connector as **offline/stale**.
- **Recommended Owner-Approved Offline Policy:** Because eventual sync cannot prevent concurrent physical counter sales while offline, configure a store-level policy in `systemHealth/posConnector` / store config:
  - *Option A (Conservative — Recommended for low-stock grocery/retail):* Reserve an explicit `offlineSafetyBuffer` per SKU (e.g. `availableOnline = max(0, stock - buffer)`) and block online checkout for items below buffer when connector is stale.
  - *Option B (Strict):* Pause online checkout when connector heartbeat is stale > N minutes (e.g., overnight maintenance if shop owner opts out of overnight orders).

---

## 6. Compatibility Impact on Android, iOS & Shared Render Backend (`otp_server`)

| Planned Endpoint / Feature | Required Contract Adaptation |
|---|---|
| **`upsertAdminProduct` (Create)** | Must support asynchronous `posSyncStatus` (`pending_pos_create` -> `synced` / `failed`), require valid mapped `categoryId` (`ProGrpId`) + `taxGroupId` + `unitId`, and keep `isOrderable = false` until SQL allocates `ProId` and confirms defaults. |
| **`upsertAdminProduct` (Edit)** | Must accept/increment `revision`, send only changed fields + `updatedFields`, preserve `imageUrls`, and never overwrite SQL-owned tax/cost fields from unprivileged mobile payloads. |
| **`setProductAvailability`** | Map `isAvailable` cleanly to `ProActive` (`bool`), and separate online storefront visibility (`isVisibleOnline`) from `ProActive` if NSSOFT requires `ProActive = 1` for physical returns/audits. |
| **`adjustProductInventory`** | Require `clientRequestId` / `eventId` for idempotency, emit `InventoryMovementEvent` (`RESTOCK` / `STOCK_CORRECTION` / `WASTAGE`) for connector consumption, and support fractional/decimal quantities for `ProWeighScale` items. |
| **Checkout & Cancellation** | On order confirmation/cancellation, atomically update `stock` (+ legacy mirror `quantityAvailable`) AND enqueue an `InventoryMovementEvent` (`ONLINE_SALE` / `ONLINE_CANCELLATION`) for the connector; check `systemHealth/posConnector` freshness against owner-approved buffer policy. |
| **Low Stock Dashboard** | Compare `stock` against `ProMinStock` (already synced from SQL). |
| **Financial Confidentiality** | Strip `ProPurRate`, `ProACost`, and `ProSupId` from public `products` projections; serve them only via authenticated Render Admin endpoints or admin-only Firestore paths. |

---

## 7. Unresolved SQL Schema & Owner Decisions

1. **SQL Discovery Blockers (Execute `audit/sql-discovery/` scripts 01–07 first):**
   - Exact NSSOFT stock balance table(s) / views / triggers / stored procedures.
   - Exact NSSOFT billing header & line-item, purchase, return, and stock-adjustment tables.
   - Which column (`ProGrpId`, `ProStGrpId`, `ProDeptId`, `ProSecId`) represents NSSOFT Categories and its master table.
   - Whether `dbo.Product.ProId` is `IDENTITY`, all `NOT NULL` columns without defaults, and unique constraints on `ProBarcode`/`ProCodeStr`.
   - SQL Server Express version (`01_DATABASE_OVERVIEW.sql`) to confirm Change Tracking support.
2. **Owner Policy Decisions Required:**
   - **Offline Ordering Policy:** Safety buffer quantity vs. pausing checkout when the shop PC is powered off overnight.
   - **Product Creation Authority:** Allow mobile Admin product creation with default NSSOFT tax/unit templates, or restrict new SKU creation to NSSOFT and enrich images/online settings in Thomas Mart.
   - **Shared-Field Conflict Winner:** Which system wins if `ProSRate`/`ProWebRate`/`ProName` are edited on both NSSOFT and Thomas Mart while offline.
   - **Connector Hosting:** Confirm keeping shop PC/Windows Service running during store hours (or 24/7) and approving Render backend (`otp_server`) connector endpoints to eliminate raw service-account credentials on the POS PC.
