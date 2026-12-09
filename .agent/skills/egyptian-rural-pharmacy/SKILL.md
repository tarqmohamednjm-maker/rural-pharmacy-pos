---
name: egyptian-rural-pharmacy
description: Encodes Egyptian rural pharmacy domain rules: atomic Box/Strip/Unit math, Arabic normalization, multi-phone patient records, credit ledger (آجل), and visual dosage labels.
---
# Egyptian Rural Pharmacy Domain Rules

## 1. Atomic Unit & Packaging Math
- Never store fractional boxes (`1.5`) in `batches`. Store `qty_base_units` as `INTEGER` (tablets, capsules, ampoules, ml, sachets).
- Box sale deducts `total_pack_qty` base units at `price_egp`.
- Strip sale deducts `units_per_strip` base units at `Math.Round(price_egp / strips_per_box, 2)`.
- Unit sale deducts `1` base unit at `Math.Round(price_egp / total_pack_qty, 2)`.

## 2. Arabic Text Normalization (`ArabicTextNormalizer`)
- Before indexing or querying `search_ar_norm` and `full_name_norm`, normalize:
  - `أ`, `إ`, `آ` -> `ا`
  - `ة` -> `ه`
  - `ى` -> `ي`
  - Remove Arabic diacritics (`\u064B`–`\u065F`) and tatweel (`\u0640`).

## 3. Rural Patient & Low-Literacy Workflows
- **Multi-Phone Lookup:** Patients can have multiple numbers in `patient_phones` (personal, son, wife, relative) with `owner_label`. Searching any phone number resolves the patient.
- **Repeat Last Visit (`F3`):** Pulls the patient's latest chronic prescription or last OTC sale into the cart in one click, flagging out-of-stock items with a 1-click **اختر بديل** (Alternatives) button.
- **Visual Dosage Stickers (`DosageLabelService`):** Print large-font Arabic dosage labels using clear cues (`☀️ صباحاً`, `🕛 ظهراً`, `🌙 مساءً`, `🍽️ قبل الأكل` / `بعد الأكل`).
- **Credit Ledger ("آجل"):** Allow partial cash payment when a patient is selected; add the unpaid remainder to `sales.credit_added_egp` and `patients.credit_balance_egp` inside the sale transaction.
