using System;
using System.Data.SQLite;

namespace RuralPharmacyPOS.Data
{
    public static class SchemaInitializer
    {
        public static void EnsureInitialized(DbConnectionFactory factory)
        {
            using (var conn = factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS drugs (
                        id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                        trade_name_en       TEXT NOT NULL,
                        trade_name_ar       TEXT,
                        search_ar_norm      TEXT,
                        active_ingredients  TEXT,
                        concentration       TEXT,
                        dosage_form         TEXT,
                        route               TEXT,
                        total_pack_qty      INTEGER NOT NULL DEFAULT 1,
                        strips_per_box      INTEGER NOT NULL DEFAULT 1,
                        units_per_strip     INTEGER NOT NULL DEFAULT 1,
                        pack_unit           TEXT DEFAULT 'tab',
                        drug_class          TEXT,
                        uses_ar             TEXT,
                        manufacturer        TEXT,
                        price_egp           REAL NOT NULL DEFAULT 0.0,
                        old_price_egp       REAL,
                        barcode             TEXT,
                        min_stock_units     INTEGER NOT NULL DEFAULT 0,
                        is_active           INTEGER NOT NULL DEFAULT 1,
                        updated_at          TEXT DEFAULT (datetime('now', 'localtime'))
                    );";
                cmd.ExecuteNonQuery();

                try
                {
                    cmd.CommandText = @"
                        CREATE VIRTUAL TABLE IF NOT EXISTS drugs_fts USING fts5(
                            trade_name_en,
                            search_ar_norm,
                            active_ingredients,
                            content='drugs',
                            content_rowid='id',
                            tokenize='unicode61 remove_diacritics 2'
                        );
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
                        END;";
                    cmd.ExecuteNonQuery();
                }
                catch (SQLiteException ex) when (ex.Message.Contains("no such module: fts5"))
                {
                    cmd.CommandText = @"
                        CREATE VIRTUAL TABLE IF NOT EXISTS drugs_fts USING fts4(
                            trade_name_en,
                            search_ar_norm,
                            active_ingredients
                        );
                        CREATE TRIGGER IF NOT EXISTS drugs_ai AFTER INSERT ON drugs BEGIN
                            INSERT INTO drugs_fts(docid, trade_name_en, search_ar_norm, active_ingredients)
                            VALUES (new.id, new.trade_name_en, new.search_ar_norm, new.active_ingredients);
                        END;
                        CREATE TRIGGER IF NOT EXISTS drugs_ad AFTER DELETE ON drugs BEGIN
                            DELETE FROM drugs_fts WHERE docid = old.id;
                        END;
                        CREATE TRIGGER IF NOT EXISTS drugs_au AFTER UPDATE ON drugs BEGIN
                            DELETE FROM drugs_fts WHERE docid = old.id;
                            INSERT INTO drugs_fts(docid, trade_name_en, search_ar_norm, active_ingredients)
                            VALUES (new.id, new.trade_name_en, new.search_ar_norm, new.active_ingredients);
                        END;";
                    cmd.ExecuteNonQuery();
                }

                cmd.CommandText = @"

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
                        expiry_date         TEXT NOT NULL,
                        cost_per_box_egp    REAL DEFAULT 0.0,
                        qty_base_units      INTEGER NOT NULL DEFAULT 0,
                        received_at         TEXT DEFAULT (datetime('now', 'localtime'))
                    );

                    CREATE TABLE IF NOT EXISTS patients (
                        patient_id          INTEGER PRIMARY KEY AUTOINCREMENT,
                        full_name           TEXT NOT NULL,
                        full_name_norm      TEXT NOT NULL,
                        nickname            TEXT,
                        age                 INTEGER,
                        gender              TEXT,
                        notes               TEXT,
                        credit_balance_egp  REAL NOT NULL DEFAULT 0.0,
                        created_at          TEXT DEFAULT (datetime('now', 'localtime'))
                    );

                    CREATE TABLE IF NOT EXISTS patient_phones (
                        phone_id            INTEGER PRIMARY KEY AUTOINCREMENT,
                        patient_id          INTEGER NOT NULL REFERENCES patients(patient_id) ON DELETE CASCADE,
                        phone_number        TEXT NOT NULL,
                        owner_label         TEXT
                    );

                    CREATE TABLE IF NOT EXISTS prescriptions (
                        rx_id               INTEGER PRIMARY KEY AUTOINCREMENT,
                        patient_id          INTEGER NOT NULL REFERENCES patients(patient_id),
                        doctor_name         TEXT,
                        visit_date          TEXT NOT NULL DEFAULT (date('now', 'localtime')),
                        diagnosis_note      TEXT,
                        is_chronic          INTEGER NOT NULL DEFAULT 0
                    );

                    CREATE TABLE IF NOT EXISTS prescription_items (
                        rx_item_id          INTEGER PRIMARY KEY AUTOINCREMENT,
                        rx_id               INTEGER NOT NULL REFERENCES prescriptions(rx_id) ON DELETE CASCADE,
                        drug_id             INTEGER NOT NULL REFERENCES drugs(id),
                        dose_frequency      TEXT,
                        meal_timing         TEXT,
                        duration_days       INTEGER
                    );

                    CREATE TABLE IF NOT EXISTS sales (
                        sale_id             INTEGER PRIMARY KEY AUTOINCREMENT,
                        patient_id          INTEGER REFERENCES patients(patient_id),
                        rx_id               INTEGER REFERENCES prescriptions(rx_id),
                        sale_type           TEXT NOT NULL,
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
                        sell_mode           TEXT NOT NULL,
                        qty_sold            INTEGER NOT NULL,
                        base_units_deducted INTEGER NOT NULL,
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
                        action_type         TEXT NOT NULL,
                        entity_name         TEXT NOT NULL,
                        entity_id           INTEGER,
                        details             TEXT,
                        created_at          TEXT DEFAULT (datetime('now', 'localtime'))
                    );

                    CREATE TABLE IF NOT EXISTS custom_fields (
                        field_id            INTEGER PRIMARY KEY AUTOINCREMENT,
                        entity_type         TEXT NOT NULL,
                        field_label_ar      TEXT NOT NULL,
                        field_type          TEXT NOT NULL,
                        dropdown_options    TEXT,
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

                    CREATE INDEX IF NOT EXISTS idx_drugs_barcode        ON drugs(barcode) WHERE barcode IS NOT NULL;
                    CREATE INDEX IF NOT EXISTS idx_drugs_active         ON drugs(active_ingredients);
                    CREATE INDEX IF NOT EXISTS idx_batches_fefo         ON batches(drug_id, expiry_date ASC) WHERE qty_base_units > 0;
                    CREATE INDEX IF NOT EXISTS idx_patients_name_norm   ON patients(full_name_norm);
                    CREATE INDEX IF NOT EXISTS idx_patients_credit      ON patients(credit_balance_egp) WHERE credit_balance_egp > 0;
                    CREATE INDEX IF NOT EXISTS idx_patient_phones_num   ON patient_phones(phone_number);
                    CREATE INDEX IF NOT EXISTS idx_rx_patient_date      ON prescriptions(patient_id, visit_date DESC);
                    CREATE INDEX IF NOT EXISTS idx_sales_created_at     ON sales(created_at DESC);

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
                    );";
                cmd.ExecuteNonQuery();

                EnsureColumnExists(conn, "drugs", "shelf_location", "TEXT");
                EnsureColumnExists(conn, "drugs", "storage_type", "TEXT NOT NULL DEFAULT 'NORMAL'");
                EnsureColumnExists(conn, "drugs", "quick_sale_pinned", "INTEGER NOT NULL DEFAULT 0");
                EnsureColumnExists(conn, "batches", "discount_pct", "REAL NOT NULL DEFAULT 0.0");
                EnsureColumnExists(conn, "batches", "bonus_qty", "INTEGER NOT NULL DEFAULT 0");
                EnsureColumnExists(conn, "prescriptions", "image_path", "TEXT");
            }
        }

        private static void EnsureColumnExists(SQLiteConnection conn, string tableName, string columnName, string columnDef)
        {
            using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.CommandText = $"PRAGMA table_info({tableName});";
                using (var reader = checkCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (string.Equals(reader["name"].ToString(), columnName, StringComparison.OrdinalIgnoreCase))
                            return;
                    }
                }
            }

            using (var alterCmd = conn.CreateCommand())
            {
                alterCmd.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDef};";
                alterCmd.ExecuteNonQuery();
            }
        }
    }
}
