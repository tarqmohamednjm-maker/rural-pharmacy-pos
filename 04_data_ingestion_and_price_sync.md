# 04 — Initial Database Population & Automatic Price Sync (DrugEye / Egyptian Drug Data)

## 1. Verified Egyptian Drug Data Sources

DrugEye ([pharorg.com/drugeye](https://www.pharorg.com/drugeye/)) does **not** publish an official documented JSON REST API—its web search (`http://www.drugeye.pharorg.com/drugeyeapp/discount/search.aspx`) returns HTML pages. To populate and update all ~25,000–28,000 Egyptian drugs reliably without brittle scraping breaks, use these verified open-source datasets (which already sync Egyptian market & DrugEye prices):

1. **Primary Full-Schema Dataset — `mahmoudfalous/eg-drugs`:**
   - Repository: [https://github.com/mahmoudfalous/eg-drugs](https://github.com/mahmoudfalous/eg-drugs) (27,617+ records, CC BY 4.0)
   - Files: `data/eg_drugs.csv`, `data/eg_drugs.json`, `data/eg_drugs.sqlite`
   - Free Public REST API: `https://eg-drugs-api.mahmoudfalous.workers.dev/` (`/v1/search`, `/v1/drugs/{id}`, `/v1/barcode/{barcode}`)
   - Fields: `id`, `name`, `arabic`, `active`, `company`, `price`, `oldprice`, `barcode`, `barcode_valid`, `slug`, `units` (strips/pack count), `description` (category), `uses` (Arabic indications).
2. **Secondary DrugEye-Refreshed Dataset — `karem505/egyptian-drug-database`:**
   - Repository: [https://github.com/karem505/egyptian-drug-database](https://github.com/karem505/egyptian-drug-database) (25,070 records, refreshed from Drug Eye, CC0-1.0)
   - Files: `data/egyptian-drugs.csv`, `data/egyptian-drugs.json`
   - Fields: `commercial_name_en`, `commercial_name_ar`, `scientific_name`, `manufacturer`, `drug_class`, `route`, `price_egp`.

---

## 2. Initial Database Seeding (`Tools/SeedDatabase/build_seed_db.py`)

Run this script on a developer machine (with internet/downloaded CSVs) to generate the pre-populated `pharmacy.db` file that you copy onto the offline Windows 7 PC:

1. **Download `eg_drugs.csv`** (from `mahmoudfalous/eg-drugs`) and optionally cross-match `route` from `egyptian-drugs.csv` (`karem505/egyptian-drug-database`).
2. **Parse Concentration, Pack Quantity & Dosage Form** from `name`:
   - `concentration`: regex `(\d+(?:\.\d+)?(?:/\d+(?:\.\d+)?)?\s*(?:mg|gm|g|mcg|iu|ml|%))` (case-insensitive)
   - `total_pack_qty`: regex `(\d+)\s*(?:f\.?c\.?\s*)?(tabs?|tablets?|caps?|capsules?|amp|ampoules?|vials?|sachets?|ml)\b`
   - `strips_per_box`: use `units` column from `eg_drugs.csv` when numeric and `>= 1` (default `1`).
   - `units_per_strip`: `total_pack_qty // strips_per_box` when cleanly divisible (else `total_pack_qty` with `strips_per_box = 1`, editable by the pharmacist).
3. **Normalize Arabic Names (`search_ar_norm`):**
   - Replace `أ/إ/آ` → `ا`, `ة` → `ه`, `ى` → `ي`, and strip Arabic diacritics (`\u064B-\u065F`).
4. **Bulk Insert inside a Single Transaction:**
   - Create the schema from `02_DATABASE_SCHEMA_AND_PERFORMANCE.md`.
   - Insert all 27,617+ rows inside `BEGIN TRANSACTION ... COMMIT` so `drugs_fts` and all B-Tree indexes build in under 2 seconds.

---

## 3. Price Sync Module (`PriceSyncService.cs`)

Because the pharmacy PC is normally offline ("no webpage or outer access"), `PriceSyncForm` supports **two modes** using the exact same bulk-update transaction:

### Mode A: Offline USB Price Update (Primary for Air-Gapped PC)
1. On any phone or internet-connected PC, download the latest `eg_drugs.csv` / `egyptian-drugs.csv` (or JSON) onto a USB flash drive.
2. In the pharmacy app, click **تحديث الأسعار من فلاشة (USB)** and select the file.
3. `PriceSyncService` streams the file inside a single `SQLiteTransaction`, matching by `barcode` first, then normalized `trade_name_en`:
   ```sql
   UPDATE drugs
   SET old_price_egp = price_egp,
       price_egp = @newPrice,
       updated_at = datetime('now', 'localtime')
   WHERE id = @id AND ABS(price_egp - @newPrice) > 0.01;
   ```
4. Returns a clear Arabic summary: **تم تحديث سعر X صنف — لم يتغير Y صنف**.

### Mode B: Local / Temporary API & DrugEye Sync Adapter
If the PC is temporarily tethered to a mobile hotspot or connected to a local sync proxy on the LAN:
- **Default Provider (`EgDrugsApiProvider`):** Fetches updated records/prices from `https://eg-drugs-api.mahmoudfalous.workers.dev/v1/search?q=...` (respecting its 60 req/min rate limit) or downloads the latest raw CSV from GitHub (`mahmoudfalous/eg-drugs` / `karem505/egyptian-drug-database`) in a single HTTP request.
- **Pluggable `IPriceSourceAdapter` Interface:** Isolates network/parsing logic so a custom DrugEye HTML scraper (`http://www.drugeye.pharorg.com/drugeyeapp/discount/search.aspx`) can be swapped in without touching the database or UI layers.

---

## 4. Verification Checklist for the AI Agent Before Delivery

- [ ] **Windows 7 Compatibility:** Project targets `.NET Framework 4.8` (`Prefer 32-bit` enabled), uses `System.Data.SQLite.Core`, and has zero dependencies on Windows 10+ APIs.
- [ ] **Arabic RTL Layout:** Every form has `RightToLeft = Yes`, `RightToLeftLayout = true`, and all labels/messages/receipts are in clear Egyptian Arabic.
- [ ] **Speed Benchmarks Verified:** Barcode scan resolves in `< 1 ms`; FTS5 drug search across 27K+ rows returns in `< 15 ms`; shift backup completes in `< 2 s`.
- [ ] **FEFO & Atomic Units:** Selling 1 strip of a 3-strip/30-tab box deducts `10` base units from the earliest-expiring batch and never allows negative or expired batch sales without explicit override.
- [ ] **Rural Patient & Custom Forms:** Multi-phone lookup, `F3` Repeat Last Visit, visual Arabic dosage labels, `آجل` credit ledger, and `custom_fields` dynamic rendering all persist and reload cleanly.
