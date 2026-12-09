# 03 — Arabic RTL UI, Canned Transactions & Customizable Forms

## 1. UI Design Principles for a Naive User (Windows 7 Pro)
1. **100% Native Arabic RTL:** Every `Form` must set `RightToLeft = RightToLeft.Yes` and `RightToLeftLayout = true`. Use `Segoe UI` (11pt–14pt) for crisp Arabic rendering on Windows 7.
2. **Zero Technical Terms:** Never show IDs, SQL errors, or English database terms. Use clear Egyptian pharmacy terms: *صنف، علبة، شريط، بديل، آجل، نواقص، صلاحية*.
3. **Large Touch/Click Targets + Function Keys:** The Main Dashboard displays 10 large color-coded buttons mapped to `F1`–`F10` so staff can work with either mouse or keyboard.
4. **Prevent Human Error:** Block selling expired batches (`expiry_date < today`), warn when `qty_sold` exceeds available stock, and require confirmation before deleting or overriding prices (logged to `audit_logs`).

---

## 2. Main Dashboard (`MainDashboardForm.cs`)
Top bar shows: **اسم الصيدلية** | **تاريخ اليوم** | **تنبيهات النواقص والصلاحية** (badge count).

| Hotkey | Arabic Button Label | Target Form | Purpose |
| :--- | :--- | :--- | :--- |
| `F1` | **بيع سريع (بدون روشتة / كاشير)** | `PosSaleForm` | Fast OTC / barcode sale by Box or Strip |
| `F2` | **صرف روشتة مريض** | `PrescriptionForm` | Link sale to Patient + Doctor + Dosage labels |
| `F3` | **تكرار آخر علاج لمريض** | `PrescriptionForm` (Repeat Mode) | Pull last chronic/OTC meds for returning rural patients |
| `F4` | **بحث عن دواء / البدائل والمثائل** | `AlternativesForm` | Price check & same-active cheaper/in-stock alternatives |
| `F5` | **مرتجع فاتورة** | `ReturnSaleForm` | Return unopened Box/Strip to original batch |
| `F6` | **المرضى والروشتات** | `PatientManagerForm` | Add/edit patient, multiple phones, notes, history |
| `F7` | **دفتر الآجل (تحصيل الديون)** | `CreditCollectionForm` | View debtors & collect partial/full payments |
| `F8` | **استلام فاتورة مشتريات (إضافة مخزون)** | `StockReceivingForm` | Add supplier stock with Batch & Expiry date |
| `F9` | **النواقص والقريب من الانتهاء** | `ExpiryAndShortagesForm` | Items expiring ≤ 90 days or below `min_stock_units` |
| `F10` | **تقفيل الوردية والنسخ الاحتياطي** | `ShiftCloseAndBackupForm` | Daily cash/credit summary + 1-click USB `.db` backup |

Bottom/Settings strip: **تحديث الأسعار (USB / API)** (`PriceSyncForm`) | **تخصيص حقول النماذج** (`CustomFieldsSettingsForm`).

---

## 3. Detailed Canned Transaction Workflows

### 3.1 Quick Sale (`F1`) & Box/Strip Dispensing Math
1. **Scan Barcode or Type Name:** Focus stays in the search box (`امسح الباركود أو اكتب اسم الدواء`).
2. **Select Unit Mode:** Radio/toggle buttons: **علبة (Box)** | **شريط (Strip)** | **وحدة (Unit)**.
   - Price calculation:
     - `BOX`: `price_egp` (deducts `total_pack_qty` base units)
     - `STRIP`: `ROUND(price_egp / strips_per_box, 2)` (deducts `units_per_strip` base units)
     - `UNIT`: `ROUND(price_egp / total_pack_qty, 2)` (deducts `1` base unit)
3. **FEFO Deduction:** On **إتمام البيع (Complete Sale)**, `SalesRepository` queries `batches` ordered by `expiry_date ASC` and deducts `base_units_deducted` across batches inside one `SQLiteTransaction`.
4. **Split Payment:** Enter **المدفوع كاش**; if less than `total_egp` and a Patient is selected, the remainder automatically posts to `credit_added_egp` and increments `patients.credit_balance_egp`.

### 3.2 Patient & Prescription Workflow (`F2` & `F3`) — Rural & Low-Literacy Aids
- **Multi-Phone Lookup:** Searching `"010..."` matches `patient_phones.phone_number` even if the phone belongs to a son, daughter, or spouse (`owner_label`).
- **Repeat Last Visit (`F3`):** Queries the patient's most recent `prescriptions` (or last `sales` if OTC) and loads all items into the cart with one click, highlighting any item that is out of stock with an **اختر بديل** button.
- **Large-Print Visual Dosage Stickers (`DosageLabelService`):**
  Prints a 58mm/80mm sticker or receipt section in large bold Arabic with clear visual symbols:
  - `☀️ صباحاً` / `🕛 ظهراً` / `🌙 مساءً`
  - `🍽️ قبل الأكل` / `🍽️ بعد الأكل`
  - Example output: **`أوجمنتين 1 جم — قرص واحد ☀️ صباحاً و 🌙 مساءً (بعد الأكل) لمدة 7 أيام`**

### 3.3 Supplier Receiving (`F8`) & Expiry Alerts (`F9`)
- Every incoming item requires `expiry_date` (`MM/YYYY` input converted to last day of month `YYYY-MM-DD`).
- `ExpiryAndShortagesForm` (`F9`) has two tabs:
  1. **أدوية قريبة الانتهاء / منتهية:** Color-coded red (`<= 0 days`), orange (`1–30 days`), yellow (`31–90 days`).
  2. **النواقص:** Drugs where `SUM(qty_base_units) <= min_stock_units` or recent sales depleted stock.

### 3.4 Shift Close & 1-Click USB Backup (`F10`)
- Displays: **إجمالي المبيعات الكاش** | **إجمالي الآجل المضاف** | **تحصيلات الآجل** | **المرتجعات** | **صافي درج الكاش**.
- **نسخ احتياطي على الفلاشة (Backup to USB):** Auto-detects removable drives (`DriveType.Removable`), calls `SQLiteConnection.BackupDatabase`, and saves `pharmacy_backup_YYYYMMDD_HHMM.db` with a green confirmation (`تم حفظ النسخة الاحتياطية بنجاح`).

---

## 4. Customizable Forms Engine (`CustomFieldsSettingsForm` + `DynamicFieldsPanel`)

1. **How it works for the naive user:**
   - In **تخصيص النماذج**, the user picks a screen: **بيانات المريض** (`PATIENT`), **بيانات الدواء** (`DRUG`), or **الروشتة** (`PRESCRIPTION`).
   - They can **إظهار / إخفاء** (show/hide) optional fields or click **إضافة حقل جديد** (enter Arabic label, choose type: نص / رقم / نعم-لا / قائمة منسدلة).
2. **How `DynamicFieldsPanel.cs` renders it:**
   - On form load, `CustomFieldRepository.GetVisibleFields(entityType)` fetches active fields ordered by `sort_order`.
   - `DynamicFieldsPanel` dynamically generates `Label` + `TextBox` / `NumericUpDown` / `CheckBox` / `ComboBox` controls in a `TableLayoutPanel` (`RightToLeft = Yes`).
   - On Save, `CustomFieldRepository.SaveValues(entityType, recordId, values)` upserts into `custom_field_values` inside the same transaction as the parent record.
