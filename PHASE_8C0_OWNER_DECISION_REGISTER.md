# Thomas Mart — Phase 8C.0 Owner Decision Register

**Purpose:** Before writing Phase 8C.1 connector code or modifying sync behavior, the supermarket owner must resolve the critical business and architectural policies below.  
**Rule:** No business policy is chosen silently. Where three safe options genuinely do not exist, this document says so explicitly instead of inventing an unsafe alternative.

---

## Plain-Language Summary of Confirmed Critical Problems

Right now, the existing Windows connector only copies basic product master details (`dbo.Product` — names, barcodes, prices, tax rates) back and forth. It **does not** sync actual stock counts or billing sales yet. In addition, our source code audit confirmed seven critical risks that must be fixed before real store rollout:

1. **It can permanently delete products:** If a product disappears from one side (or fails to read cleanly), the connector can hard-delete the product row in NSSOFT SQL or delete the product and its photos in Firebase.
2. **It uploads private cost and supplier prices publicly:** Purchase cost (`ProPurRate`), average cost (`ProACost`), wholesale rate (`ProWRate`), and supplier ID (`ProSupId`) are written into the public customer catalog (`products`).
3. **It creates false mismatches and sync errors on prices:** Numbers like `100.00` in SQL turn into `100` in Firebase, causing hash verification failures and false conflict overwrites.
4. **Manual sync and Auto sync disagree on who wins:** Clicking "Sync Now" lets SQL Server win conflicts; turning on "Auto Sync" lets Firebase win conflicts.
5. **Creating products from the mobile app can break or overwrite `ProId = 0`:** The connector inserts explicit `ProId` values (which can crash if NSSOFT auto-numbers `ProId`) and maps new app products (`tm_app_*`) to `ProId = 0`.
6. **Inventory/billing is not integrated:** `ProActiveStock` is just an on/off switch and `ProMinStock` is a minimum alert threshold — neither holds actual shelf quantity.
7. **Security and crash recovery gaps:** The shop PC holds a full-access Firebase admin key (`serviceAccount.json`), SQL credentials are hardcoded in the program, and a power cut while saving `sync_state.json` can wipe sync history.

---

## Decisions Required From the Owner

### Decision 1: Product Deletion vs. Soft Deactivation
*Note: Three safe options do **not** exist for automated hard deletion. Allowing automated sync to run `DELETE FROM dbo.Product` or delete Firestore product documents destroys product photos, breaks historical customer order receipts, and risks corrupting NSSOFT billing foreign keys. Only safe deactivation options are presented below.*

- **Option 1 (Recommended): Soft Deactivation Only (`ProActive = false` + `isArchivedInPos = true`)**
  - *How it works:* Automated sync never deletes rows in SQL or documents in Firebase. Disabling or deleting a product in NSSOFT marks it `ProActive = false`, `isOrderable = false`, `isArchivedInPos = true` online while keeping its images and order history. Disabling online sets `ProActive = false` (or `isVisibleOnline = false` in Option 2).
  - *Pros:* Zero accidental data loss; preserves order history and uploaded images; reversible in seconds.
  - *Cons:* Archived items remain in the database (hidden from customers).
- **Option 2: Separate Storefront Visibility From NSSOFT Active Flag (`isVisibleOnline` vs. `ProActive`)**
  - *How it works:* Disabling a product in the Thomas Mart Admin app hides it from online shoppers (`isVisibleOnline = false` / `isOrderable = false`) **without** setting `ProActive = false` inside NSSOFT, so counter cashiers can still bill or process returns in-store. Conversely, setting `ProActive = false` in NSSOFT disables it online too.
  - *Pros:* Online-only assortment control without interfering with physical counter billing or returns.
  - *Cons:* Slightly more nuanced status in Admin UI ("Hidden Online" vs "Disabled in Store").
- **Option 3:** *(No 3rd safe automated-delete option exists — manual hard deletion of unreferenced test products should only ever be a manual DBA task outside automated sync.)*

---

### Decision 2: Field Ownership Between NSSOFT and Online Admin App
Which system is the boss ("authoritative owner") when a shared product field is edited, or if both are edited while offline?

- **Option 1 (Recommended): Split Domain Ownership ("POS Owns Store Master & Tax, App Owns Online Presentation")**
  - *How it works:*
    - **NSSOFT owns:** `ProId`, codes, HSN, GST/tax fields, cost/supplier (`ProPurRate`, `ProACost`, `ProSupId`), weigh-scale/decimal flags, `ProSRate` (in-store price), `ProMRP`, `ProUnit`.
    - **Online Admin App owns:** `imageUrls`, `onlineCategoryId`, online `description`, and online availability toggles (unless NSSOFT marks `ProActive = false`).
    - **Shared fields (`ProName`, `ProLName`, `ProWebRate`/`ProSRate` if app-editable):** NSSOFT wins on offline tie for store-master fields (`ProSRate`, `ProMRP`, `ProName`); Admin wins on online-only presentation (`description`, `onlineCategoryId`, `imageUrls`).
  - *Pros:* Cashiers never get surprised by mobile edits changing counter tax/MRP/cost; Admin can freely curate photos, descriptions, and categories.
  - *Cons:* Price changes must follow the agreed rule (e.g., store counter price in NSSOFT, or explicit online price `ProWebRate`).
- **Option 2: NSSOFT Strict Master for All Catalog Data (Admin App Read-Only for Catalog Metadata)**
  - *How it works:* NSSOFT owns 100% of names, prices, units, barcodes, and active status. Online Admin app can **only** edit images, online categories, online descriptions, and coupons/promotions.
  - *Pros:* Zero conflict possibility on product metadata; simplest mental model.
  - *Cons:* Owner cannot fix a product name or price from the mobile Admin app while away from the shop PC.
- **Option 3: Last-Writer-Wins by Server Timestamp for Shared Fields (`ProName`, `ProSRate`, `ProMRP`, `ProActive`)**
  - *How it works:* Either NSSOFT or Admin app can edit shared fields; whichever updated most recently wins, using per-field merge (`MergeFields`) so images and tax fields are untouched.
  - *Pros:* Maximum flexibility to edit from phone or counter.
  - *Cons:* Requires reliable clock/revision tracking; if NSSOFT has no `UpdatedAt` column, detecting exact edit time in SQL is harder and offline counter edits can still surprise online admins (or vice versa).

---

### Decision 3: Product Creation and Verified POS Identity (`ProId`) Allocation
How should brand-new products be created across NSSOFT and the mobile Admin app?

- **Option 1 (Recommended for Launch): NSSOFT-First Creation (Disable Mobile `CREATE` Until SQL Schema Verified)**
  - *How it works:* New products are created inside NSSOFT on the shop PC (which safely allocates `ProId`, GST tax group, unit, and opening stock). The connector syncs them to Firebase, and the owner adds photos/online category in the mobile Admin app. (`capabilities.js` already defaults `posProductCreationEnabled = false` until `TOMMART_POS_SCHEMA_VERIFIED=true`!)
  - *Pros:* Zero risk of SQL Error `544`, broken NSSOFT foreign keys, missing tax slabs, or duplicate items; ready immediately without risky `dbo.Product` inserts.
  - *Cons:* New SKUs cannot be created solely from a phone until Phase 8C.2/discovery finishes.
- **Option 2: Mobile Queued Creation (`PENDING_POS_CREATE`) After SQL Discovery (`07_PRODUCT_ID_AND_DEFAULTS.sql`)**
  - *How it works:* Mobile Admin creates a draft (`tm_app_*`, `isOrderable: false`, `posSyncStatus: "PENDING_POS_CREATE"`). Once `07_PRODUCT_ID_AND_DEFAULTS.sql` verifies `ProId` allocation and mandatory NSSOFT defaults/FKs, the connector inserts the product into `dbo.Product`, gets the real `ProId`, and marks it `SYNCED` / `isOrderable: true`.
  - *Pros:* Full mobile product creation while preserving NSSOFT integrity and preventing un-synced items from being sold.
  - *Cons:* Blocked until SQL schema discovery confirms safe `INSERT` defaults, tax/unit mapping, and `ProId` generation; slightly more connector logic.
- **Option 3: Cloud-Only Non-POS Products (`cloudOnlyProductCreationApproved`)**
  - *How it works:* Allow mobile-created products to sell online without ever inserting them into NSSOFT.
  - *Pros:* Works without SQL `INSERT` support.
  - *Cons:* **High operational risk** — those items won't exist in NSSOFT counter billing, GST reports, or purchase stock ledgers. Not recommended for regular supermarket inventory.

---

### Decision 4: Direct Firebase Access vs. Trusted Shared Backend (`otp_server_dev`)
How should the Windows connector communicate with the cloud?

- **Option 1 (Recommended): Connector Authenticates to Dedicated Endpoints on Shared Render Backend (`otp_server_dev`)**
  - *How it works:* Add a small set of authenticated connector endpoints on the existing Render server (using a scoped connector secret/token). Render validates payloads and writes to `products`, `adminProductPrivate`, `pendingPosProductCreates`, `systemHealth/posConnector`, and future `inventoryAdjustments`.
  - *Pros:* Removes raw project-wide `serviceAccount.json` admin keys from the shop Windows PC; keeps one central rulebook for `revision`, `catalogIdentifierIndex`, and `adminProductPrivate`; zero extra paid servers.
  - *Cons:* Connector depends on Render server availability (mitigated by local durable outbox + retry queue; note Render free/starter tier cold-starts add 1–30s latency on first request after idle unless kept warm by periodic heartbeat).
- **Option 2: Scoped Direct Firestore Service Account (Custom Least-Privilege GCP IAM Role)**
  - *How it works:* Keep direct Firestore SDK in the C# connector, but replace the project-wide admin key with a restricted IAM role limited to `products`, `adminProductPrivate`, `pendingPosProductCreates`, and `systemHealth/posConnector`.
  - *Pros:* Lowest latency (no Render hop or cold-start); minimal backend code changes.
  - *Cons:* Connector must duplicate backend invariants (`revision`, `catalogIdentifierIndex`, `adminProductPrivate` sync); custom GCP IAM still exposes full read/write on `products` if the shop PC is compromised, and cannot trigger future server-side FCM/checkout hooks cleanly.
- **Option 3: Hybrid (Direct Firestore Read/Listen + Render Backend for Sensitive/Transactional Writes)**
  - *How it works:* Connector reads/watches changes from Firestore or Render polling, but sends writes through Render.
  - *Pros:* Avoids cold-start on idle checks if listening directly.
  - *Cons:* Still requires placing a Firestore credential on the shop PC *and* maintaining two auth mechanisms—more complexity than Option 1 or 2 for little gain.

---

### Decision 5: Offline Shopping & Stale Inventory Policy
When the shop PC is turned off overnight, or internet drops so `systemHealth/posConnector` heartbeat becomes stale (e.g., `> 2–5 minutes`), physical counter sales might still happen offline. What should the online customer app do?

- **Option 1 (Recommended): Store-Hours / Heartbeat-Aware Safety Buffer (`offlineSafetyBuffer`)**
  - *How it works:* When the connector is healthy and online, customers can buy up to actual tracked stock. When the connector heartbeat is stale (`> 5 minutes`, matching `posConnectorHealth.js`), online checkout reserves an owner-configured safety buffer per item (e.g., `availableOnline = max(0, stock - buffer)` so items with only 1–2 units left cannot be oversold while the PC is offline), while high-stock items stay orderable.
  - *Pros:* Allows overnight/early-morning online orders without risking overselling scarce items.
  - *Cons:* Requires picking a sensible buffer rule (e.g., fixed `2` units or percentage) and verifying low-stock picks in the morning.
- **Option 2: Strict Pause Online Checkout When Connector Is Offline (`temporaryClosed` / Stale Gate)**
  - *How it works:* Automatically pause online ordering (`createTrustedOrder`) whenever the shop PC connector has been offline longer than a threshold (e.g., `> 10 minutes`), showing customers "Store sync paused — ordering reopens shortly."
  - *Pros:* Strongest protection against overselling during shop power/internet outages.
  - *Cons:* Blocks customers from placing overnight orders for next-day delivery if the store turns off its PC at night.
- **Option 3: Allow Unbounded Online Ordering Regardless of Connector Freshness (Manual Store Verification)**
  - *How it works:* Customers keep ordering up to the last known Firestore stock even if the connector has been offline for hours; staff reconcile or cancel/substitute missing items manually when packing.
  - *Pros:* Never blocks online sales during brief outages.
  - *Cons:* Higher chance of out-of-stock cancellations and disappointed customers if many counter sales occurred offline.

---

### Decision 6: Handling Simultaneous Physical and Online Sales
*Note: Three safe options do **not** exist for blind stock-number overwriting. Overwriting stock with a snapshot (`stock = 95` or `stock = 97`) will always lose either a physical counter sale or an online app sale when both happen near the same time (`100 - 5 - 3` becomes `95` or `97` instead of `92`). Only safe options are listed below:*

- **Option 1 (Recommended): Event-Based Signed Delta Ledger (`quantityDelta` + Idempotent `eventId`)**
  - *How it works:* Once SQL discovery (`04_INVENTORY_AND_BILLING_DISCOVERY.sql`) reveals NSSOFT's billing/stock tables, every physical bill line emits a signed delta (`-5`) with a unique `eventId`, and every online order/cancellation emits a signed delta (`-3`) via `inventoryAdjustments`/`inventoryMovements`. Both SQL and cloud apply each `eventId` at most once inside a transaction (`100 - 5 - 3 = 92`).
  - *Pros:* Mathematically prevents lost updates across simultaneous physical and online sales, overnight queues, and crash retries.
  - *Cons:* Cannot be enabled until `04_INVENTORY_AND_BILLING_DISCOVERY.sql` identifies NSSOFT's exact stock & billing tables (and whether NSSOFT supports safe SQL stock adjustments or requires read-only physical delta + reservation).
- **Option 2: Phased Interim Metadata-Only Sync (Keep Current `TOMMART_POS_SCHEMA_VERIFIED=false` Gate Until SQL Discovery)**
  - *How it works:* Ship Phase 8C.1 with **catalog/price/status/private-cost isolation + connector health** first (fixing all critical catalog bugs), keeping physical-to-online stock delta sync disabled until the Windows SQL discovery scripts run against `THOMAS_TRADERS`.
  - *Pros:* Immediately delivers safe catalog sync and security isolation without guessing NSSOFT stock tables.
  - *Cons:* Stock counts must continue to be managed conservatively via `ProActiveStock` / Admin `adjustProductInventory` until Phase 8C.2 stock discovery finishes.
- **Option 3:** *(No 3rd safe snapshot-overwrite option exists — blind snapshot overwrite is strictly unsafe for concurrent POS + online retail.)*

---

### Decision 7: Synchronization Interval vs. Performance & Firebase Cost
How frequently should the connector check NSSOFT SQL Server and sync changes?

- **Option 1 (Recommended): 15–30 Second Incremental Watermark / Change Tracking Poll + Coalesced Cloud Push**
  - *How it works:* Replace the 2-second 58-column full-table scan with a lightweight incremental check every 15–30 seconds (using SQL Change Tracking `CHANGETABLE` if supported, or a lightweight `CHECKSUM`/timestamp query), pushing **only** changed products and batching updates. Pull online changes via cursor (`updatedAtMillis > lastSync`) or bounded listener.
  - *Pros:* Cuts SQL CPU/disk I/O and Firebase costs by >90% compared to 2-second full scans while keeping shelf/price updates under 30 seconds.
  - *Cons:* 15–30 second delay before a counter price edit appears online (acceptable for a supermarket; billing stock deltas can use 5–10s lightweight query once discovered).
- **Option 2: Fast 5-Second Lightweight Incremental Poll**
  - *How it works:* Same incremental query (only changed IDs, never full 58-column table load) every 5 seconds.
  - *Pros:* Near real-time stock/price freshness (~5s).
  - *Cons:* Slightly higher SQL Express wakeups; unnecessary if 15–30s suffices for catalog. (Best reserved for stock-delta polling once inventory sync is active.)
- **Option 3: Longer 60-Second+ Periodic Sync + Manual "Sync Now" Button**
  - *How it works:* Sync automatically every 60–120 seconds, with manual "Sync Now" for urgent changes.
  - *Pros:* Lowest resource and Firebase/Render cost.
  - *Cons:* Up to 1–2 minutes lag between counter stock/price changes and app visibility—higher overselling window during busy hours.

---

### Decision 8: Background Operation vs. Keeping the Existing WPF Application Running
How should the connector run day-to-day on the supermarket Windows PC?

- **Option 1 (Recommended for Phase 8C.1): Keep Existing WPF App + System Tray Minimize & Auto-Start Option**
  - *How it works:* Keep the existing WPF application (`MainWindow`) as a single Windows app (as requested), adding clean shutdown handling, real live status/error display, single-instance lock, and optional "Minimize to System Tray" / Windows Startup shortcut so staff don't accidentally close it.
  - *Pros:* Zero Windows Service installation/permission complexity; store staff can see status and logs immediately; preserves existing UI investment.
  - *Cons:* Only runs while a Windows user is logged in and the app is open (not running if someone signs out of Windows).
- **Option 2: WPF App + Windows Task Scheduler Auto-Launch on Startup/Wake**
  - *How it works:* Same single WPF app, configured via Windows Task Scheduler to launch automatically at Windows startup/logon and restart if closed.
  - *Pros:* Virtually zero extra code; prevents forgotten launches after morning boot or power recovery.
  - *Cons:* Still tied to a logged-in Windows desktop session.
- **Option 3: Separate Headless Windows Service + WPF Monitor (Approach C)**
  - *How it works:* Move sync engine into a 24/7 Windows Service (`LocalSystem`/service account) with WPF purely as a viewer.
  - *Pros:* Runs even at the Windows login screen before anyone signs in.
  - *Cons:* Highest development, installer, IPC, and support complexity for a single store. (Can be adopted cleanly *later* on top of Approach B's `Tommart.Sync.Core` if needed.)

---

### Decision 9: Recovery From Conflicting or Missing Synchronization State
What should the connector do if `sync_state.json` / local state is missing, deleted, corrupted, or out of sync after a crash?

- **Option 1 (Recommended): Fail-Closed Corrupt Guard + Dry-Run Reconciliation With Deterministic NSSOFT Authority for Store Master Fields**
  - *How it works:* If local checkpoint state is corrupt or missing: (a) never silently wipe or hard-delete anything, (b) back up corrupt state to `.corrupt.<timestamp>` and alert the operator, (c) compare SQL vs. cloud using deterministic rules (preserve cloud `imageUrls`/`onlineCategoryId`/`description`, trust NSSOFT for structural/tax/price master fields unless owner chooses otherwise, and **never** overwrite tracked inventory counts by snapshot — reconcile stock only via `inventoryAdjustments` / explicit Admin count), and (d) commit checkpoint atomically via SQLite WAL / temp-file + `File.Replace`.
  - *Pros:* Safe automatic recovery for normal restarts; zero silent data loss or deleted photos; prevents blind overwrites on ambiguous stock states.
  - *Cons:* True ambiguous conflicts (e.g., missing checkpoint + differing shared field) may require a one-click operator review or applying the pre-approved field-owner default.
- **Option 2: Strict Manual Quarantine on Any Missing/Corrupt State**
  - *How it works:* Halt automatic sync completely whenever local checkpoint state is missing or corrupt until an operator manually reviews every differing product in a reconciliation screen.
  - *Pros:* Zero risk of an automated conflict choice surprising the owner.
  - *Cons:* Blocks all sync (including prices and stock) during busy hours until someone manually resolves diffs.
- **Option 3: Full SQL-Wins Baseline Rebuild on Missing State**
  - *How it works:* On missing state, overwrite all shared fields in Firebase from SQL Server (while still preserving `imageUrls` and `onlineCategoryId`).
  - *Pros:* Fast, simple recovery.
  - *Cons:* Overwrites any recent mobile Admin price/name edits made since the last checkpoint.

---

## Summary Recommendation Checklist for Owner Approval

| # | Decision Topic | Recommended Choice |
|---|---|---|
| 1 | Deletion vs. Deactivation | **Option 1** (or Option 2 if online-hidden != counter-disabled) — Hard delete prohibited |
| 2 | Shared Field Ownership | **Option 1** — Split Domain Ownership (NSSOFT owns store master/tax/cost; App owns images/online category/description) |
| 3 | Product Creation & `ProId` | **Option 1** at launch (NSSOFT-first) → **Option 2** (`PENDING_POS_CREATE`) after `07_PRODUCT_ID_AND_DEFAULTS.sql` |
| 4 | Direct Firebase vs. Render API | **Option 1** — Dedicated authenticated endpoints on existing Render `otp_server_dev` |
| 5 | Offline / Stale Inventory Policy | **Option 1** — Heartbeat-aware `offlineSafetyBuffer` (or Option 2 strict pause if owner prefers zero overnight risk) |
| 6 | Simultaneous Physical + Online Sales | **Option 2** (metadata-only until SQL discovery) → **Option 1** (Idempotent signed delta ledger) |
| 7 | Sync Interval & Cost | **Option 1** — 15–30s incremental watermark / Change Tracking (5–10s for stock deltas once active) |
| 8 | Background Operation | **Option 1 / 2** — Keep existing WPF app + tray minimize & startup launch (Approach B, upgradeable to Service later) |
| 9 | Missing/Corrupt State Recovery | **Option 1** — Fail-closed corrupt backup + atomic SQLite/outbox + split-owner reconciliation |
