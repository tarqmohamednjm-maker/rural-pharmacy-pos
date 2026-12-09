# 05 — Pharmacist-First UX & Rural Pharmacy Operational Upgrades

This specification captures real-world improvements from the perspective of an Egyptian rural community pharmacist operating **صيدلية دكتور سمير طنطاوي** on an offline Windows 7 Pro PC. An AI coding agent can implement these incrementally on top of specs `01`–`04`.

## 1. Counter Speed & POS Workflow Upgrades

1. **POS-First Home Screen (`F1` as Default Workspace):**

   * Open directly into `PosSaleForm` (`F1`) on launch, with `F2`–`F10` + Settings docked as a slim top/side navigation bar so staff can scan barcodes immediately without extra clicks.

2. **Hold / Park Multiple Invoices (`تعليق الفاتورة` — `F11`):**

   * Allow parking an in-progress cart (with an optional customer note like *"سيدة بملابس سوداء"* or *"حساب محمد"*) so the cashier can serve waiting customers and resume the parked cart in one click.

   * Store parked carts in memory (or a lightweight `parked_carts` table so they survive an accidental close/power cut).

3. **Inline "Swap to Alternative" (`بديل`) Inside `F1` & `F2`:**

   * Add a **بديل** button directly on every cart/prescription row. Clicking it opens a compact popup of in-stock drugs with the same `active_ingredients` sorted by lowest price, swapping the row in place without leaving the sale.

4. **Keyboard-Only Counter Controls:**

   * `Enter`: add scanned/selected drug and refocus search box.

   * `+` / `-`: increment/decrement quantity.

   * `Space` (when row focused): cycle `علبة` → `شريط` → `وحدة`.

   * `F12`: jump straight to **المدفوع** (Paid Cash), show **الباقي** (Change), and complete + print.

5. **Non-Drug Items & Quick Pharmacy Services (`خدمات وأصناف أخرى`):**

   * Support non-drug inventory (baby formula, diapers, cosmetics) and quick 1-click service buttons on the counter: **قياس ضغط**, **قياس سكر**, **حقنة** (tracked in `sales` without deducting drug stock).

## 2. Clinical Safety & Low-Literacy Rural Patient Aids

1. **Duplicate Active Ingredient Warning (`تكرار المادة الفعالة`):**

   * Rural patients frequently combine prescriptions from two clinics or add OTC cold/pain meds on top of an Rx. If two items in the cart share an active ingredient (e.g., *Paracetamol* in both *Panadol* and *Congestal*), display a bright yellow/red warning banner before checkout.

2. **Patient Allergy & Condition Red Banner (`تنبيه طبي للمريض`):**

   * Whenever a patient is selected in `F2` or `F3` and `patients.notes` is non-empty (e.g., *"حساسية بنسلين"*, *"حامل"*, *"أنيميا الفول"*), show a high-contrast red alert banner at the top of the screen.

3. **Numbered Box Stickers for Illiterate Patients (`ترقيم العلب`):**

   * In addition to visual Arabic dosage icons (`☀️ صباحاً`, `🕛 ظهراً`, `🌙 مساءً`, `🍽️ قبل/بعد الأكل`), print a bold **رقم الصنف (1، 2، 3...)** on each dosage sticker so the pharmacist can write `1`, `2`, `3` with a marker on the boxes for patients who cannot read at all.

4. **Fridge & Controlled Item Badges (`❄️ ثلاجة` / `⚠️ جدول`):**

   * Add `storage_type` (`NORMAL` | `FRIDGE` | `CONTROLLED`) to `drugs`. Display a bright `❄️ ثلاجة` badge in `F1`/`F2` for insulin, suppositories, and vaccines so staff remember to fetch them from the refrigerator.

5. **Chronic Refill Due-Soon List (`مواعيد الأدوية المزمنة`):**

   * For prescriptions marked `is_chronic = 1`, compute `next_refill_date = visit_date + duration_days` and show a simple tab in `F9` listing chronic patients due for refills this week (with their phone numbers).

## 3. Inventory, Shortages (`النواقص`) & Wholesaler (`المخزن`) Management

1. **1-Click "Add to Shortages" (`سجّل في النواقص`) from `F1` & `F4`:**

   * `F9` only catches items you already stock that fell low. Add a **سجّل في النواقص** button right in `F4` and `F1` so when a patient asks for an out-of-stock or unstocked drug, one click adds it to a `shortage_requests` table for the nightly wholesaler order.

2. **Shelf / Cabinet Location (`رقم الرف`):**

   * Add a `shelf_location` column directly to `drugs` and display it in `F1`, `F2`, and `F4` search results so new or non-technical staff find boxes immediately.

3. **Wholesaler Discount % & Bonus (`نسبة الخصم والبونص`) in `F8`:**

   * Egyptian wholesalers (*مخازن الأدوية*) bill by `public_price * (1 - discount_pct / 100)` plus bonus boxes (e.g., `10 + 1`). Computing `cost_per_base_unit` automatically from `discount_pct` and `bonus_qty` gives accurate real profit in `F10`.

4. **Dead Stock / Slow-Moving Report (`الأصناف الراكدة`):**

   * Add a filter in `F9` showing batches with `qty_base_units > 0` and zero sales in the last 90–180 days so the pharmacy can return them to the wholesaler before they expire.

5. **Quick Barcode Shelf Audit (`جرد سريع`):**

   * Scan a shelf continuously, compare counted boxes/strips against `SUM(qty_base_units)`, and log any adjustment to `audit_logs`.

## 4. Owner Control, Expenses & Financial Accuracy

1. **Simple 2-Level PIN (`كاشير` vs. `صاحب الصيدلية`):**

   * Keep daily `F1`–`F4` sales frictionless with no login wall, but prompt for a 4-digit **Owner PIN** before:

     * Overriding a drug's official price

     * Processing a return (`F5`) or deleting a record

     * Viewing cost prices and net profit margins (`F8` / `F10`)

2. **Daily Petty Cash / Expenses (`المصروفات اليومية`):**

   * Add a quick **تسجيل مصروف** button (electricity, delivery, supplies) in `F10` so `صافي درج الكاش` (Expected Cash in Drawer) matches the actual physical cash at shift close.

3. **Wholesaler / Supplier Credit Ledger (`حسابات المخازن`):**

   * Track unpaid purchase invoices (`F8`) and payments made to wholesalers alongside customer `آجل` (`F7`).

4. **Reprint Last Receipt (`إعادة طباعة آخر فاتورة`):**

   * 1-click button in `F1` in case the thermal printer jammed or ran out of paper mid-receipt.

## 5. Exhausted-Pharmacist Sanity Savers (Zero-Mental-Effort Features)

1. **Same-Strength & Form Filter on Alternatives (`نفس التركيز والشكل فقط`):**

   * In `F4` and inline `بديل` popups, add a default-checked filter **`نفس التركيز والشكل فقط`** so exhausted staff aren't flooded with syrups or `500mg` packs when replacing a `1gm` tablet—showing only true 1-to-1 substitutes first.

2. **Open-Box Strip Tracker (`علبة مفتوحة`):**

   * Automatically compute when a drug's remaining stock isn't a full box (`total_stock_units % total_pack_qty != 0`) and display a subtle badge (`📦 علبة مفتوحة: متبقي X شريط/قرص`) so staff grab the already-opened box before breaking a sealed one.

3. **Sell by Customer Budget (`بيع بالمبلغ — معاك كام؟`):**

   * Rural patients often say *"معايا 20 جنيه، اديني على قدهم"*. A quick **بيع بالمبلغ** input lets you type `20` EGP and automatically calculates the exact number of strips/tablets/ampoules that fit, deducting base units cleanly.

4. **1-Click OTC & Dressing Bundles (`تجميعات سريعة جاهزة`):**

   * Let the pharmacist save reusable multi-item bundles (e.g., *غيار جرح: شاش + بيتادين + بلاستر* or *طقم حقن*) as 1-click buttons on `F1` so common 3–4 item requests drop into the cart together.

5. **Banknote Cash-Drawer Counter (`حاسبة عد الفلوس` in `F10`):**

   * At the end of a 12-hour shift, prevent manual counting mistakes with a simple denomination grid (`200 × [ ]`, `100 × [ ]`, `50 × [ ]`, `20 × [ ]`, `10 × [ ]`, `5 × [ ]`, `فكة`) that auto-sums physical cash and highlights any `عجز / زيادة` against `صافي درج الكاش`.

6. **Optional Prescription Photo / Webcam Snapshot (`صورة الروشتة` in `F2`):**

   * Allow attaching an image (from a basic USB webcam or file) saved locally as `rx_images/{rx_id}.jpg` so unreadable doctor handwriting can be re-checked on future refills or disputes without re-deciphering from memory.

## 6. Real-World Rural Egyptian Edge Cases

1. **Old-Price vs. New-Price Display (`تغير السعر`):**

   * When `old_price_egp` differs from `price_egp` (for 30 days after a `PriceSyncService` update), show a subtle note (`كان: X ج ← الآن: Y ج`) on `F1`/`F4` so staff can immediately explain recent price increases to surprised customers.

2. **Safe Return Guard (`حماية المرتجع` in `F5`):**

   * Block returning `❄️ ثلاجة` (cold-chain) items or opened/partial strips unless overridden with the **Owner PIN**, preventing spoiled insulin or cut strips from re-entering sellable inventory.

3. **Printable Patient Credit Statement (`كشف حساب آجل مختصر` in `F7`):**

   * One-click thermal/A4 printout listing each `آجل` invoice date, items taken, payments collected, and remaining balance—eliminating end-of-month disputes when families come to settle their tab.

4. **Shift Handover Sticky Note (`ملاحظة للوردية الجاية`):**

   * A small persistent note box on the dashboard/status bar (stored in a `shift_notes` table) for quick reminders between shifts (e.g., *"المخزن هييجي الساعة 10"* or *"الحاجة أم محمد هتبعت تاخد الأنسولين"*) so off-duty pharmacists aren't woken up by phone calls.

## 7. Smart Self-Adapting Quick Bar (Zero-Search Repeat Sales)

1. **Recently Sold Strip (`الأكثر مبيعاً الآن / آخر المبيعات`):**

   * Display a compact horizontal bar of the last **8–10 recently sold items** at the top of `PosSaleForm` (`F1`) so if three customers in a row ask for the same seasonal syrup or painkiller, you tap it once instead of typing or scanning.

2. **Auto-Promoted Permanent Quick-Sale Buttons (`الأصناف الدائمة السريعة`):**

   * Track sale frequency per drug (`SELECT COUNT(*) FROM sale_items WHERE drug_id = @id` or a lightweight `quick_sale_score` counter).

   * Once an item crosses a configurable threshold (e.g., **15 sales in 30 days**, or pinned manually), automatically promote it to a permanent **Quick Sale** button bar (`الأدوية السريعة الثابتة`)—and allow right-clicking any button to pin or unpin it manually.

## 8. Self-Adapting & Pattern-Learning Features (Zero-Config Intelligence)

All of these run 100% locally using lightweight SQLite counters—no internet or manual setup required:

1. **Auto-Learned "Default Sell Mode" per Drug (`الوضع الافتراضي الذكي`):**
   - Track which `sell_mode` (`BOX`, `STRIP`, or `UNIT`) is chosen most often for each `drug_id` across its last 20 sales. If 80%+ of customers buy a 3-strip box by the single **شريط**, scanning that barcode automatically pre-selects **شريط** (still 1 tap to switch).

2. **Auto-Learned Companion Items (`تُباع معاً غالباً`):**
   - Query `sale_items` co-occurrence so when an injectable vial or wound item is scanned, a tiny 1-click chip (`+ سرنجة` / `+ ماء حقن` / `+ شاش`) appears under the cart whenever those items were sold together 5+ times—preventing forgotten accessories when tired.

3. **Dynamic Seasonal Reorder Threshold (`حد الطلب الذكي` in `F9`):**
   - Instead of relying only on a static `min_stock_units`, compute `dynamic_min = CEIL(units_sold_last_14_days * 0.5)`. Winter cold syrups automatically get a higher safety buffer during peak season and drop back down in summer.

4. **Alternatives Ranked by Local Acceptance (`البديل الأكثر مبيعاً هنا`):**
   - In `F4` and inline `بديل` popups, rank in-stock alternatives by **how often this pharmacy actually sells them** (with price right beside it), floating trusted, locally accepted brands to the top instead of obscure generics.

5. **Learned Search Shorthand (`اختصارات البحث المتعلمة`):**
   - Record `(normalized_query, drug_id)` when the pharmacist searches a shorthand (e.g., `"اوج 1"` or `"بنادول ا"`) and selects the same drug 3+ times. Next time that shorthand is typed, that drug pins to row #1 immediately.

6. **Shift-Aware Quick Bar Weighting (`أدوية الوردية`):**
   - Slightly weight the `Quick Bar` by time-of-day (`صباحي` 8 AM–4 PM vs. `مسائي` 4 PM–midnight) so morning chronic/infant items and late-night fever/pain items naturally surface when they are most needed.

7. **Credit Reliability Indicator (`مؤشر التزام السداد` in `F7`):**
   - Automatically flag `آجل` patients with no payment in >30 days (`متأخر منذ X يوم`) at the top of `F7`, while marking regulars who pay consistently with a green `ملتزم` badge so staff know immediately when extending credit.