# 01 — Project Architecture, Stack & Deployment (Windows 7 Pro / Offline Arabic Pharmacy)

## 1. Target Environment & Constraints
This specification is designed for an AI coding agent to build a complete, production-ready, **100% offline** desktop pharmacy management system with a **native Arabic RTL interface** for a non-technical ("naive") user.

| Constraint | Decision | Rationale |
| :--- | :--- | :--- |
| **OS** | Windows 7 Pro SP1 (32-bit or 64-bit) | Target `.NET Framework 4.8` (`x86` or `AnyCPU` with `Prefer 32-bit`)—natively supported on Win 7 SP1 without modern runtime issues. |
| **Hardware** | Very weak PC (2–4 GB RAM, HDD, dual-core CPU) | Native **WinForms** (~25–40 MB RAM) + **embedded SQLite** (zero separate DB server process). Avoid Electron, web servers, or heavy ORMs. |
| **Network** | Air-gapped / no outer web access | All data, search, printing, and backups run locally. Price updates work via **USB CSV/JSON import** (and optional local/temporary internet sync). |
| **Language & UI** | Native Arabic (`RightToLeft = Yes`) | Built-in `Segoe UI` / `Tahoma` fonts (pre-installed on Win 7), large buttons, keyboard hotkeys (`F1`–`F10`), zero SQL/technical jargon. |
| **Database** | `System.Data.SQLite.Core` (v1.0.118+) | Includes SQLite 3 with **FTS5** full-text search and **WAL** crash recovery in a single `.db` file. |

## 2. Project Directory Structure

Create a Visual Studio / MSBuild solution targeting `.NET Framework 4.8` (`WinExe`):

```text
RuralPharmacyPOS/
├── RuralPharmacyPOS.sln
├── RuralPharmacyPOS/
│   ├── Program.cs                        # Entry point, global exception handler, DB init
│   ├── App.config                        # Connection string, printer width (58mm/80mm), backup path
│   ├── RuralPharmacyPOS.csproj
│   │
│   ├── Data/
│   │   ├── DbConnectionFactory.cs        # Opens SQLite with WAL, PRAGMA tuning, busy_timeout
│   │   ├── SchemaInitializer.cs          # Creates tables, FTS5 virtual table, triggers, indexes
│   │   ├── ArabicTextNormalizer.cs       # Normalizes أ/إ/آ -> ا, ة -> ه, ى -> ي, strips diacritics
│   │   ├── DrugRepository.cs             # Prepared statements + in-memory barcode Dictionary cache
│   │   ├── BatchRepository.cs            # FEFO (First-Expired, First-Out) stock queries & deductions
│   │   ├── PatientRepository.cs          # Patient CRUD, multi-phone lookup, credit ledger
│   │   ├── PrescriptionRepository.cs     # Rx records, items, and "Repeat Last Visit" loader
│   │   ├── SalesRepository.cs            # Atomic POS checkout, returns, shift totals
│   │   └── CustomFieldRepository.cs      # Dynamic form metadata & values CRUD
│   │
│   ├── Services/
│   │   ├── BarcodeCacheService.cs        # O(1) Dictionary<string, long> barcode -> drug_id
│   │   ├── DosageLabelService.cs         # Generates large-print Arabic + icon dosage stickers
│   │   ├── ReceiptPrinterService.cs      # Raw/GDI+ thermal printing (58mm / 80mm / A4)
│   │   ├── PriceSyncService.cs           # Bulk price updater (USB CSV/JSON + optional API/DrugEye)
│   │   ├── BackupService.cs              # Safe SQLite online backup API -> local + USB drive
│   │   └── AuditService.cs               # Logs price overrides, returns, stock edits, deletions
│   │
│   ├── Forms/                            # All WinForms with RightToLeft=Yes, RightToLeftLayout=True
│   │   ├── MainDashboardForm.cs          # Big-button Arabic home + F1-F10 hotkey bar
│   │   ├── PosSaleForm.cs                # F1: Quick OTC & Box/Strip POS
│   │   ├── PrescriptionForm.cs           # F2: Patient Rx entry + F3 Repeat Last Visit
│   │   ├── AlternativesForm.cs           # F4: Same active ingredient sorted by stock & price
│   │   ├── ReturnSaleForm.cs             # F5: Invoice lookup & return to batch
│   │   ├── PatientManagerForm.cs         # F6: Patient profile, multiple phones, credit balance
│   │   ├── CreditCollectionForm.cs       # F7: Collect "آجل" partial/full payments
│   │   ├── StockReceivingForm.cs         # F8: Supplier invoice + batch/expiry entry
│   │   ├── ExpiryAndShortagesForm.cs     # F9: Near-expiry (90d) & low-stock alerts
│   │   ├── ShiftCloseAndBackupForm.cs    # F10: Daily cash/credit summary + 1-click USB backup
│   │   ├── PriceSyncForm.cs              # USB CSV/JSON import or optional API price refresh
│   │   └── CustomFieldsSettingsForm.cs   # Add/hide/reorder customizable form fields
│   │
│   └── Controls/
│       └── DynamicFieldsPanel.cs         # Renders custom_fields dynamically on Patient/Drug/Rx forms
│
└── Tools/
    └── SeedDatabase/                     # Console tool / Python script to build initial pharmacy.db
        └── build_seed_db.py              # Parses eg_drugs.csv / egyptian-drugs.csv into pharmacy.db
```

## 3. Core Architecture & Design Rules for the AI Agent

1. **Zero Business Logic in UI Code-Behind:** Every WinForm calls `Services/` and `Data/` repositories. All multi-step writes (e.g., completing a sale, deducting FEFO batches, updating `credit_balance`, writing `audit_logs`) **must** execute inside a single `SQLiteTransaction`.
2. **Prepared Statements Everywhere:** All `DrugRepository` and `SalesRepository` queries must use parameterized `SQLiteCommand` objects (never string concatenation) to prevent SQL injection and eliminate query re-parsing overhead.
3. **Atomic Base-Unit Inventory:** Never store fractional boxes (`1.5` boxes). Store all stock in integer base units (`qty_base_units`, e.g., total tablets, capsules, ampoules, or ml) and convert to/from boxes and strips using `strips_per_box` and `units_per_strip`.
4. **Crash-Safe Backups:** Never copy the `.db` file with `File.Copy()` while the app has an open connection (it can miss `-wal` frames). Always use `SQLiteConnection.BackupDatabase(...)` to create a clean, single-file snapshot onto the USB drive.
5. **Global Error Handling:** Catch unhandled UI/thread exceptions in `Program.cs`, log them to `logs/error_YYYYMMDD.txt`, and show a friendly Arabic message (`حدث خطأ غير متوقع، يرجى إعادة المحاولة أو استعادة النسخة الاحتياطية`) without losing unsaved cart state where possible.
