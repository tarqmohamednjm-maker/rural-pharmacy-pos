# 07 — Commercial Pharmacy Screens, Pharmacist Workflows & Phase-2 Backend Hooks

This specification defines every screen inside `MainShellForm` from the perspective of an experienced Egyptian rural pharmacist, incorporating all upgrades from `05_PHARMACIST_UX_AND_OPERATIONAL_UPGRADES.md` and fixing every `F4`, `F6`, and `F8` usability flaw.

---

## 1. Additive Backend Extensions (Keep Existing Core Intact)

Keep `pharmacy.db` and all existing `Data/` + `Services/` logic intact. Add only these non-breaking schema extensions in `SchemaInitializer.cs`:

```sql
-- Additive columns on drugs (check PRAGMA table_info(drugs) before ALTER)
ALTER TABLE drugs ADD COLUMN shelf_location TEXT;
ALTER TABLE drugs ADD COLUMN storage_type TEXT NOT NULL DEFAULT 'NORMAL'; -- 'NORMAL'|'FRIDGE'|'CONTROLLED'
ALTER TABLE drugs ADD COLUMN quick_sale_pinned INTEGER NOT NULL DEFAULT 0;

-- Additive columns on batches
ALTER TABLE batches ADD COLUMN discount_pct REAL NOT NULL DEFAULT 0.0;
ALTER TABLE batches ADD COLUMN bonus_qty INTEGER NOT NULL DEFAULT 0;

-- Additive column on prescriptions
ALTER TABLE prescriptions ADD COLUMN image_path TEXT;

-- New lightweight tables for 05 upgrades
CREATE TABLE IF NOT EXISTS parked_carts (
    park_id         INTEGER PRIMARY KEY AUTOINCREMENT,
    customer_label  TEXT NOT NULL,
    cart_json       TEXT NOT NULL,
    created_at      TEXT DEFAULT (datetime('now', 'localtime'))
);

CREATE TABLE IF NOT EXISTS shortage_requests (
    shortage_id     INTEGER PRIMARY KEY AUTOINCREMENT,
    drug_id         INTEGER REFERENCES drugs(id),
    custom_name     TEXT,
    requested_at    TEXT DEFAULT (datetime('now', 'localtime')),
    is_ordered      INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS daily_expenses (
    expense_id      INTEGER PRIMARY KEY AUTOINCREMENT,
    description     TEXT NOT NULL,
    amount_egp      REAL NOT NULL,
    created_at      TEXT DEFAULT (datetime('now', 'localtime'))
);

CREATE TABLE IF NOT EXISTS shift_notes (
    note_id         INTEGER PRIMARY KEY AUTOINCREMENT,
    note_text       TEXT NOT NULL,
    updated_at      TEXT DEFAULT (datetime('now', 'localtime'))
);

CREATE TABLE IF NOT EXISTS search_aliases (
    query_norm      TEXT NOT NULL,
    drug_id         INTEGER NOT NULL REFERENCES drugs(id),
    hit_count       INTEGER NOT NULL DEFAULT 1,
    PRIMARY KEY (query_norm, drug_id)
);

CREATE TABLE IF NOT EXISTS app_settings (
    setting_key     TEXT PRIMARY KEY,
    setting_value   TEXT NOT NULL
);
```

---

## 2. Screen-by-Screen Blueprint

### 2.1 `F1` — الكاشير والبيع السريع (`PosSaleView` — Default Home)
- **Top Self-Adapting Quick Bar:**
  - Row A: **الأصناف السريعة الدائمة** (auto-promoted at `>= 15` sales in 30 days, weighted by current shift window `صباحي/مسائي`, plus manual right-click Pin/Unpin).
  - Row B: **آخر المبيعات** (last 8–10 sold items) + **تجميعات سريعة** (1-click OTC bundles like *غيار جرح*, *طقم حقن*) + **خدمات** (**قياس ضغط**, **قياس سكر**, **حقنة**).
- **Search & Scan Strip (`RtlUiFactory.CreateRtlToolbar`):**
  - Barcode/Search input (auto-normalizes Eastern Arabic digits `٠-٩` → `0-9`; `Enter` adds exact barcode or top FTS5/learned-alias match and refocuses).
  - Dropdown/autocomplete popup showing `الاسم بالعربي`, `الرف`, `سعر العلبة`, `المخزون`, and `❄️ ثلاجة` / `📦 علبة مفتوحة` badges.
  - Quick button: **بيع بالمبلغ** (enter budget in EGP → auto-calculates max strips/tablets).
- **Clinical Safety & Companion Strip:**
  - Yellow/Red banner if 2+ cart items share an `active_ingredients` (**تحذير: تكرار المادة الفعالة**).
  - One-click **Companion Item Chips** (`+ سرنجة`, `+ ماء حقن`) when `sale_items` co-occurrence >= 5.
- **Cart `DataGridView`:**
  - Columns: `الصنف` | `الرف` | `الوضع` (`علبة` / `شريط` / `وحدة`, `Space` cycles) | `الكمية` (`+`/`-`) | `سعر الوحدة` | `الإجمالي` | `المخزون` | **`بديل`** button | **`حذف`** button.
  - Clicking **`بديل`** opens a compact modal of in-stock same-active alternatives (default filtered by **نفس التركيز والشكل فقط**, sorted by local sales acceptance then price) and swaps the row in place.
  - Displays subtle `كان: X ج ← الآن: Y ج` if `old_price_egp` changed recently, and `📦 علبة مفتوحة` when `total_stock_units % total_pack_qty != 0`.
- **Bottom Checkout Card:**
  - Left: **الإجمالي الكلي** (large 18pt bold), **المدفوع كاش** (`F12`), **الباقي** (auto-computed), optional **ربط بمريض / ترحيل للآجل**.
  - Right: **تعليق الفاتورة (`F11`)** | **استرجاع فاتورة معلقة** | **إعادة طباعة آخر فاتورة** | **إتمام وطباعة (`F12`)**.

### 2.2 `F2` & `F3` — صرف روشتة / تكرار آخر علاج (`PrescriptionView`)
- **Patient Selection Bar:** Search by name, nickname, or any phone number in `patient_phones` (`+ إضافة مريض سريع`).
- **Medical Alert Banner:** Bright red banner displaying `patients.notes` whenever non-empty (e.g., `حساسية بنسلين` / `حامل`).
- **`F3` Repeat Last Visit:** 1-click loads the patient's latest chronic/OTC items, marking any out-of-stock item with an inline **`بديل`** button.
- **Prescription Details & Photo:** `اسم الطبيب`, `التشخيص`, `دواء مزمن` checkbox, `إرفاق صورة الروشتة` (saved to `rx_images/{rx_id}.jpg`), plus per-drug dosage (`الجرعة`, `التوقيت`, `المدة`).
- **Print Options:** Print thermal receipt + **Visual Arabic Dosage Stickers** (bold item numbers `1، 2، 3` + `☀️ صباحاً / 🕛 ظهراً / 🌙 مساءً / 🍽️ قبل أو بعد الأكل`).

### 2.3 `F4` — البحث والبدائل والمثائل (`AlternativesView`)
- **Top Toolbar (`CreateRtlToolbar`):** `بحث:` (Name/API/Barcode) + Checkbox **`نفس التركيز والشكل فقط`** (checked by default) + **`أضف للكاشير`** + **`سجّل في النواقص`**.
- **Two Balanced Grids (`SplitContainer`, horizontal, `Fill` mode with `AllowUserToResizeColumns = true`):**
  - Top Grid (Search Results) & Bottom Grid (Alternatives ranked by **in-stock + local sales count + lowest price**).
  - Exact 10+1 clean columns (no underscores): `الاسم بالعربي`, `الاسم بالإنجليزي`, `الباركود`, `المادة الفعالة`, `الشركة`, `الرف`, `عدد الشرائط`, `عدد الأقراص`, `سعر الشريط`, `سعر العلبة`, `المخزون`.

### 2.4 `F6` — المرضى والروشتات (`PatientManagerView`)
- **`SplitContainer` (`Dock = Fill`, `RightToLeft = Yes`, `Panel1MinSize = 320`, `Panel2MinSize = 500`):**
  - **Right Panel:** Search by name/nickname/phone + grid (`الاسم`, `اللقب`, `الهاتف`, `آجل`).
  - **Left Panel:**
    - Top Card (`CreateRtlFormGrid`): Full patient details (`الاسم`, `اللقب`, `السن`, `النوع`, `ملاحظات طبية`, `رصيد الآجل`) + `DynamicFieldsPanel` (`custom_fields`) + **أرقام الهواتف** sub-grid (`رقم الهاتف`, `صلة القرابة`) + **حفظ** / **مريض جديد**.
    - Bottom Card: **سجل الروشتات والأدوية السابقة** (lists past visits; clicking a visit shows all prescribed drugs + **تكرار في الكاشير** + **عرض صورة الروشتة**).

### 2.5 `F8` — استلام فاتورة مشتريات بالباركود (`StockReceivingView`)
- **Top Invoice Header (`CreateRtlToolbar`):** `المورد` (`ComboBox`), `رقم الفاتورة` (optional), `الخصم الافتراضي %` (e.g., `20`), `دفع للمورد` (`نقدي` / `آجل`).
- **Barcode Quick-Entry Strip:**
  - `امسح الباركود أو ابحث بالاسم` (focused on open; normalizes `٠-٩` → `0-9`).
  - Once matched, displays `الاسم` + `سعر الجمهور` + `المخزون الحالي`, and focuses `عدد العلب` (default `1`), `بونص` (default `0`), `الخصم %` (auto-computes `سعر التكلفة للعلبة`), `الصلاحية (MM/YYYY)` (supports typing `1227` → `12/2027`, defaults `+24 months`), and optional `رقم التشغيلة`.
  - Pressing `Enter` adds the line to the **Invoice Staging Grid**, clears the scan box, and refocuses the barcode input immediately.
- **Invoice Staging Grid & Save:**
  - Columns: `الصنف`, `الباركود`, `العلب`, `بونص`, `الخصم %`, `تكلفة العلبة`, `الصلاحية`, `الإجمالي`, `حذف`.
  - Footer: `إجمالي الفاتورة` + **`حفظ الفاتورة وإضافة للمخزون`** (commits all batches in one `SQLiteTransaction`).

### 2.6 `F5`, `F7`, `F9`, `F10`, `PriceSyncView`, `CustomFieldsView`
- **`F5` (المرتجع):** Invoice lookup; blocks returning `❄️ ثلاجة` items or partial/cut strips unless overridden by **Owner PIN**.
- **`F7` (دفتر الآجل):** Lists debtors sorted by unpaid balance + **`متأخر منذ X يوم`** / **`ملتزم`** badge, partial payment collection, and 1-click **طباعة كشف حساب المريض**.
- **`F9` (النواقص والصلاحية):** 4 clean tabs: **قريب الانتهاء (≤ 90 يوم)** | **النواقص (حد الطلب الذكي + طلبات `سجّل في النواقص`)** | **الأصناف الراكدة (90–180 يوم)** | **مواعيد الأدوية المزمنة**.
- **`F10` (تقفيل الوردية والنسخ الاحتياطي):** Cash/Credit/Returns summary, **تسجيل مصروف يومي**, **حاسبة عد الفلوس (فئات 200/100/50/20/10/5)**, Owner-PIN-gated **صافي الربح**, and **نسخ احتياطي على الفلاشة** + `AutoBackupService` (startup, every 2h, and exit snapshots).
