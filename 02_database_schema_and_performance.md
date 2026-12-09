# 02 — Database Schema, Indexing & High-Speed Operations (SQLite + FTS5)

## 1. Connection-Level Performance Tuning (Windows 7 Weak PC)
Execute these `PRAGMA` statements immediately whenever `DbConnectionFactory` opens a connection:

```sql
PRAGMA journal_mode = WAL;          -- Crash-safe + fast non-blocking reads/writes
PRAGMA synchronous = NORMAL;        -- Safe with WAL, ~5x faster inserts/updates on HDD
PRAGMA temp_store = MEMORY;         -- Sort/join temp tables in RAM
PRAGMA cache_size = -16000;         -- 16 MB page cache (safe for 2-4 GB RAM PCs)
PRAGMA mmap_size = 67108864;        -- 64 MB memory-mapped I/O for fast reads
PRAGMA foreign_keys = ON;           -- Enforce referential integrity
PRAGMA busy_timeout = 3000;         -- Prevent transient lock errors
```

---

## 2. Complete SQLite DDL

### 2.1 Drug Catalog & Full-Text Search (FTS5)
```sql
CREATE TABLE IF NOT EXISTS drugs (
    id                  INTEGER PRIMARY KEY AUTOINCREMENT,
    trade_name_en       TEXT NOT NULL,
    trade_name_ar       TEXT,
    search_ar_norm      TEXT,               -- Normalized Arabic (أ/إ/آ->ا, ة->ه, ى->ي, no tashkeel)
    active_ingredients  TEXT,
    concentration       TEXT,               -- e.g., "10/25mg", "1gm"
    dosage_form         TEXT,               -- e.g., "tablet", "capsule", "syrup", "ampoule"
    route               TEXT,               -- e.g., "ORAL.SOLID", "TOPICAL"
    total_pack_qty      INTEGER NOT NULL DEFAULT 1, -- Total tablets/capsules/ampoules or ml
    strips_per_box      INTEGER NOT NULL DEFAULT 1, -- Number of strips/units per box
    units_per_strip     INTEGER NOT NULL DEFAULT 1, -- Derived or edited: total_pack_qty / strips_per_box
    pack_unit           TEXT DEFAULT 'tab', -- 'tab', 'cap', 'amp', 'ml', 'sachet', 'tube'
    drug_class          TEXT,
    uses_ar             TEXT,
    manufacturer        TEXT,
    price_egp           REAL NOT NULL DEFAULT 0.0,
    old_price_egp       REAL,
    barcode             TEXT,
    min_stock_units     INTEGER NOT NULL DEFAULT 0, -- Reorder threshold in base units
    is_active           INTEGER NOT NULL DEFAULT 1,
    updated_at          TEXT DEFAULT (datetime('now', 'localtime'))
);

-- External-content FTS5 table: zero text duplication, sub-10ms prefix search
CREATE VIRTUAL TABLE IF NOT EXISTS drugs_fts USING fts5(
    trade_name_en,
    search_ar_norm,
    active_ingredients,
    content='drugs',
    content_rowid='id',
    tokenize='unicode61 remove_diacritics 2'
);

-- Keep FTS5 synchronized on INSERT, UPDATE, DELETE
CREATE TRIGGER IF NOT EXISTS drugs_ai AFTER INSERT ON drugs BEGIN
    INSERT INTO drugs_fts(rowid, trade_name_en, search_ar_norm, active_ingredients)
    VALUES (new.id, new.trade_name_en, new.search_ar_norm, new.active_ingredients);
END;

CREATE TRIGGER IF NOT EXISTS drugs_ad AFTER DELETE ON drugs BEGIN
    INSERT INTO drugs_fts(drugs_fts, rowid, trade_name_en, search_ar_norm, active_ingredients)
    VALUES ('delete', old.id, old.trade_name_en, old.search_ar_norm, old.active_ingredients);
END;

CREATE TRIGGER IF NOT EXISTS drugs_au AFTER UPDATE ON drugs BEGIN
    INSERT INTO drugs_fts(drugs_fts, rowid, trade_name_en, search_ar_norm, active_ingredients)
    VALUES ('delete', old.id, old.trade_name_en, old.search_ar_norm, old.active_ingredients);
    INSERT INTO drugs_fts(rowid, trade_name_en, search_ar_norm, active_ingredients)
    VALUES (new.id, new.trade_name_en, new.search_ar_norm, new.active_ingredients);
END;
```

### 2.2 Inventory Batches (FEFO Expiry Tracking) & Suppliers
```sql
CREATE TABLE IF NOT EXISTS suppliers (
    supplier_id         INTEGER PRIMARY KEY AUTOINCREMENT,
    name                TEXT NOT NULL,
    phone               TEXT,
    notes               TEXT
);

CREATE TABLE IF NOT EXISTS batches (
    batch_id            INTEGER PRIMARY KEY AUTOINCREMENT,
    drug_id             INTEGER NOT NULL REFERENCES drugs(id),
    supplier_id         INTEGER REFERENCES suppliers(supplier_id),
    batch_number        TEXT,
    expiry_date         TEXT NOT NULL,      -- ISO 'YYYY-MM-DD' for fast range sorting
    cost_per_box_egp    REAL DEFAULT 0.0,
    qty_base_units      INTEGER NOT NULL DEFAULT 0, -- Atomic units (tablets/ampoules/ml)
    received_at         TEXT DEFAULT (datetime('now', 'localtime'))
);
```

### 2.3 Patients, Multiple Phones & Prescriptions (Rural-Adapted)
```sql
CREATE TABLE IF NOT EXISTS patients (
    patient_id          INTEGER PRIMARY KEY AUTOINCREMENT,
    full_name           TEXT NOT NULL,
    full_name_norm      TEXT NOT NULL,      -- Normalized Arabic for fast search
    nickname            TEXT,               -- Rural family/village nickname
    age                 INTEGER,
    gender              TEXT,               -- 'ذكر' / 'أنثى'
    notes               TEXT,               -- Allergies, chronic illnesses, "أمي / تواصل مع الابن"
    credit_balance_egp  REAL NOT NULL DEFAULT 0.0, -- Running "آجل" owed
    created_at          TEXT DEFAULT (datetime('now', 'localtime'))
);

CREATE TABLE IF NOT EXISTS patient_phones (
    phone_id            INTEGER PRIMARY KEY AUTOINCREMENT,
    patient_id          INTEGER NOT NULL REFERENCES patients(patient_id) ON DELETE CASCADE,
    phone_number        TEXT NOT NULL,
    owner_label         TEXT                -- e.g., "شخصي", "الابن أحمد", "الزوجة"
);

CREATE TABLE IF NOT EXISTS prescriptions (
    rx_id               INTEGER PRIMARY KEY AUTOINCREMENT,
    patient_id          INTEGER NOT NULL REFERENCES patients(patient_id),
    doctor_name         TEXT,
    visit_date          TEXT NOT NULL DEFAULT (date('now', 'localtime')),
    diagnosis_note      TEXT,
    is_chronic          INTEGER NOT NULL DEFAULT 0 -- 1 = appears in "Repeat Last Visit"
);

CREATE TABLE IF NOT EXISTS prescription_items (
    rx_item_id          INTEGER PRIMARY KEY AUTOINCREMENT,
    rx_id               INTEGER NOT NULL REFERENCES prescriptions(rx_id) ON DELETE CASCADE,
    drug_id             INTEGER NOT NULL REFERENCES drugs(id),
    dose_frequency      TEXT,               -- e.g., "1x3", "1x2", "1x1"
    meal_timing         TEXT,               -- "قبل الأكل" / "بعد الأكل" / "قبل النوم"
    duration_days       INTEGER
);
```

### 2.4 Sales, Returns, Credit Payments & Audit Log
```sql
CREATE TABLE IF NOT EXISTS sales (
    sale_id             INTEGER PRIMARY KEY AUTOINCREMENT,
    patient_id          INTEGER REFERENCES patients(patient_id),
    rx_id               INTEGER REFERENCES prescriptions(rx_id),
    sale_type           TEXT NOT NULL,      -- 'OTC' | 'RX' | 'RETURN'
    total_egp           REAL NOT NULL,
    paid_cash_egp       REAL NOT NULL DEFAULT 0.0,
    credit_added_egp    REAL NOT NULL DEFAULT 0.0,
    created_at          TEXT DEFAULT (datetime('now', 'localtime'))
);

CREATE TABLE IF NOT EXISTS sale_items (
    sale_item_id        INTEGER PRIMARY KEY AUTOINCREMENT,
    sale_id             INTEGER NOT NULL REFERENCES sales(sale_id) ON DELETE CASCADE,
    drug_id             INTEGER NOT NULL REFERENCES drugs(id),
    batch_id            INTEGER REFERENCES batches(batch_id),
    sell_mode           TEXT NOT NULL,      -- 'BOX' | 'STRIP' | 'UNIT'
    qty_sold            INTEGER NOT NULL,   -- Quantity in sell_mode
    base_units_deducted INTEGER NOT NULL,   -- Exact atomic units deducted
    unit_price_egp      REAL NOT NULL,
    line_total_egp      REAL NOT NULL
);

CREATE TABLE IF NOT EXISTS credit_payments (
    payment_id          INTEGER PRIMARY KEY AUTOINCREMENT,
    patient_id          INTEGER NOT NULL REFERENCES patients(patient_id),
    amount_egp          REAL NOT NULL,
    notes               TEXT,
    paid_at             TEXT DEFAULT (datetime('now', 'localtime'))
);

CREATE TABLE IF NOT EXISTS audit_logs (
    log_id              INTEGER PRIMARY KEY AUTOINCREMENT,
    action_type         TEXT NOT NULL,      -- 'PRICE_OVERRIDE' | 'RETURN' | 'STOCK_EDIT' | 'DELETE'
    entity_name         TEXT NOT NULL,
    entity_id           INTEGER,
    details             TEXT,
    created_at          TEXT DEFAULT (datetime('now', 'localtime'))
);
```

### 2.5 Customizable Forms Metadata
```sql
CREATE TABLE IF NOT EXISTS custom_fields (
    field_id            INTEGER PRIMARY KEY AUTOINCREMENT,
    entity_type         TEXT NOT NULL,      -- 'PATIENT' | 'DRUG' | 'PRESCRIPTION'
    field_label_ar      TEXT NOT NULL,
    field_type          TEXT NOT NULL,      -- 'TEXT' | 'NUMBER' | 'YES_NO' | 'DROPDOWN'
    dropdown_options    TEXT,               -- Comma-separated if DROPDOWN
    is_visible          INTEGER NOT NULL DEFAULT 1,
    sort_order          INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS custom_field_values (
    entity_type         TEXT NOT NULL,
    record_id           INTEGER NOT NULL,
    field_id            INTEGER NOT NULL REFERENCES custom_fields(field_id) ON DELETE CASCADE,
    field_value         TEXT,
    PRIMARY KEY (entity_type, record_id, field_id)
);
```

---

## 3. B-Tree Indexes for Fast Search, Insert, Update & Delete

```sql
CREATE INDEX IF NOT EXISTS idx_drugs_barcode        ON drugs(barcode) WHERE barcode IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_drugs_active         ON drugs(active_ingredients);
CREATE INDEX IF NOT EXISTS idx_batches_fefo         ON batches(drug_id, expiry_date ASC) WHERE qty_base_units > 0;
CREATE INDEX IF NOT EXISTS idx_patients_name_norm   ON patients(full_name_norm);
CREATE INDEX IF NOT EXISTS idx_patients_credit      ON patients(credit_balance_egp) WHERE credit_balance_egp > 0;
CREATE INDEX IF NOT EXISTS idx_patient_phones_num   ON patient_phones(phone_number);
CREATE INDEX IF NOT EXISTS idx_rx_patient_date      ON prescriptions(patient_id, visit_date DESC);
CREATE INDEX IF NOT EXISTS idx_sales_created_at     ON sales(created_at DESC);
```

---

## 4. Sub-10ms Search, Insert, Update & Delete Patterns

### 4.1 In-Memory Barcode Cache (`BarcodeCacheService`)
On startup, load `SELECT id, barcode FROM drugs WHERE barcode IS NOT NULL` (~27K rows takes <25 ms and ~2 MB RAM) into a `Dictionary<string, long>`. Barcode scans resolve in **$O(1)$** (~0.01 ms) before touching SQLite.

### 4.2 Fast Drug & Alternative Search (`FTS5`)
1. Normalize user input in C# (`ArabicTextNormalizer.Normalize(query)`):
   - Replace `أ`, `إ`, `آ` → `ا`; `ة` → `ه`; `ى` → `ي`; remove Arabic diacritics (`\u064B-\u065F`).
2. Append `*` to each token for instant prefix matching:
   ```sql
   SELECT d.id, d.trade_name_en, d.trade_name_ar, d.concentration, d.price_egp,
          COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units
   FROM drugs_fts f
   JOIN drugs d ON d.id = f.rowid
   LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
   WHERE drugs_fts MATCH @ftsQuery AND d.is_active = 1
   GROUP BY d.id
   ORDER BY (total_stock_units > 0) DESC, d.trade_name_en ASC
   LIMIT 30;
   ```
3. **Same-Active Alternatives Query (`F4`):**
   ```sql
   SELECT d.id, d.trade_name_en, d.trade_name_ar, d.price_egp,
          COALESCE(SUM(b.qty_base_units), 0) AS stock_units
   FROM drugs d
   LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
   WHERE d.active_ingredients = @active AND d.id != @currentId AND d.is_active = 1
   GROUP BY d.id
   ORDER BY (stock_units > 0) DESC, d.price_egp ASC;
   ```

### 4.3 Fast Bulk Insert / Update (10,000+ rows in < 1 second)
Never commit row-by-row. Always wrap bulk operations (initial seed, supplier invoice, price sync) in a single `SQLiteTransaction` with a **reused prepared `SQLiteCommand`** where parameters are mutated in a loop.

### 4.4 Safe Delete Policy
- **Drugs & Patients with history:** Use soft-delete (`UPDATE drugs SET is_active = 0 WHERE id = @id`) so historical invoices and prescriptions never break foreign keys.
- **Draft/Unused records:** Hard-delete inside a transaction, and let `ON DELETE CASCADE` + FTS5 triggers clean up child rows automatically.
