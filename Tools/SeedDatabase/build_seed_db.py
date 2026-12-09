#!/usr/bin/env python3
"""
Builds the initial pre-populated pharmacy.db for RuralPharmacyPOS from:
1. mahmoudfalous/eg-drugs (data/eg_drugs.csv)
2. karem505/egyptian-drug-database (data/egyptian-drugs.csv) for route cross-matching
"""
import csv
import os
import re
import sqlite3
import sys
import urllib.request

EG_DRUGS_URL = "https://raw.githubusercontent.com/mahmoudfalous/eg-drugs/main/data/eg_drugs.csv"
KAREM_DRUGS_URL = "https://raw.githubusercontent.com/karem505/egyptian-drug-database/main/data/egyptian-drugs.csv"

CONC_RE = re.compile(r"(\d+(?:\.\d+)?(?:/\d+(?:\.\d+)?)?\s*(?:mg|gm|g|mcg|iu|ml|%))", re.IGNORECASE)
PACK_RE = re.compile(r"(\d+)\s*(?:f\.?c\.?\s*)?(tabs?|tablets?|caps?|capsules?|amp|ampoules?|vials?|sachets?|ml)\b", re.IGNORECASE)
TASHKEEL_RE = re.compile(r"[\u064B-\u065F\u0640]")


def normalize_arabic(text: str) -> str:
    if not text:
        return ""
    text = TASHKEEL_RE.sub("", text)
    text = text.replace("أ", "ا").replace("إ", "ا").replace("آ", "ا")
    text = text.replace("ة", "ه").replace("ى", "ي")
    return text.strip()


def infer_dosage_form_and_unit(name: str):
    low = (name or "").lower()
    if "tab" in low:
        return "tablet", "tab"
    if "cap" in low:
        return "capsule", "cap"
    if "amp" in low or "vial" in low:
        return "ampoule", "amp"
    if "syrup" in low or "susp" in low or "drops" in low or "ml" in low:
        return "syrup", "ml"
    if "sachet" in low:
        return "sachet", "sachet"
    if "cream" in low or "oint" in low or "gel" in low:
        return "cream", "tube"
    return "tablet", "tab"


def download_if_missing(url: str, local_path: str):
    if os.path.exists(local_path) and os.path.getsize(local_path) > 1000:
        print(f"Using cached {local_path}")
        return
    print(f"Downloading {url} -> {local_path} ...")
    req = urllib.request.Request(url, headers={"User-Agent": "RuralPharmacyPOS-Seeder/1.0"})
    with urllib.request.urlopen(req, timeout=60) as resp, open(local_path, "wb") as out:
        out.write(resp.read())
    print(f"Downloaded {os.path.getsize(local_path)} bytes.")


def create_schema(conn: sqlite3.Connection):
    conn.executescript("""
        PRAGMA journal_mode = WAL;
        PRAGMA synchronous = NORMAL;
        PRAGMA temp_store = MEMORY;
        PRAGMA foreign_keys = ON;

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
        );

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
        END;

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
    """)


def build_db(script_dir: str, output_db: str):
    eg_csv = os.path.join(script_dir, "eg_drugs.csv")
    karem_csv = os.path.join(script_dir, "egyptian-drugs.csv")

    download_if_missing(EG_DRUGS_URL, eg_csv)
    try:
        download_if_missing(KAREM_DRUGS_URL, karem_csv)
    except Exception as exc:
        print(f"Warning: could not download secondary dataset ({exc}); continuing with primary.")

    route_map = {}
    if os.path.exists(karem_csv):
        with open(karem_csv, "r", encoding="utf-8-sig", errors="replace") as f:
            reader = csv.DictReader(f)
            for row in reader:
                cname = (row.get("commercial_name_en") or "").strip().lower()
                route = (row.get("route") or "").strip()
                if cname and route and cname not in route_map:
                    route_map[cname] = route

    if os.path.exists(output_db):
        os.remove(output_db)

    conn = sqlite3.connect(output_db)
    create_schema(conn)

    insert_sql = """
        INSERT INTO drugs (
            trade_name_en, trade_name_ar, search_ar_norm, active_ingredients,
            concentration, dosage_form, route, total_pack_qty, strips_per_box,
            units_per_strip, pack_unit, drug_class, uses_ar, manufacturer,
            price_egp, old_price_egp, barcode, min_stock_units, is_active
        ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, 1)
    """

    rows_inserted = 0
    with conn:
        cur = conn.cursor()
        with open(eg_csv, "r", encoding="utf-8-sig", errors="replace") as f:
            reader = csv.DictReader(f)
            for row in reader:
                name_en = (row.get("name") or "").strip()
                if not name_en:
                    continue
                name_ar = (row.get("arabic") or "").strip()
                search_ar_norm = normalize_arabic(name_ar)
                active = (row.get("active") or "").strip()

                conc_m = CONC_RE.search(name_en)
                concentration = conc_m.group(1).strip() if conc_m else ""

                pack_m = PACK_RE.search(name_en)
                total_pack_qty = int(pack_m.group(1)) if pack_m else 1
                if total_pack_qty < 1:
                    total_pack_qty = 1

                try:
                    raw_units = int(float((row.get("units") or "1").strip() or "1"))
                except ValueError:
                    raw_units = 1
                strips_per_box = raw_units if raw_units >= 1 else 1

                if total_pack_qty >= strips_per_box and total_pack_qty % strips_per_box == 0:
                    units_per_strip = total_pack_qty // strips_per_box
                else:
                    strips_per_box = 1
                    units_per_strip = total_pack_qty

                dosage_form, pack_unit = infer_dosage_form_and_unit(name_en)
                route = route_map.get(name_en.lower(), "")

                try:
                    price = float((row.get("price") or "0").strip() or "0")
                except ValueError:
                    price = 0.0
                try:
                    old_price_str = (row.get("oldprice") or "").strip()
                    old_price = float(old_price_str) if old_price_str else None
                except ValueError:
                    old_price = None

                barcode = (row.get("barcode") or "").strip() or None
                drug_class = (row.get("description") or "").strip()
                uses_ar = (row.get("uses") or "").strip()
                manufacturer = (row.get("company") or "").strip()

                cur.execute(insert_sql, (
                    name_en, name_ar, search_ar_norm, active,
                    concentration, dosage_form, route, total_pack_qty, strips_per_box,
                    units_per_strip, pack_unit, drug_class, uses_ar, manufacturer,
                    price, old_price, barcode
                ))
                rows_inserted += 1

    conn.close()
    print(f"Successfully built {output_db} with {rows_inserted} drugs.")


if __name__ == "__main__":
    s_dir = os.path.dirname(os.path.abspath(__file__))
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.abspath(os.path.join(s_dir, "..", "..", "pharmacy.db"))
    build_db(s_dir, out)
