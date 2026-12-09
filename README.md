# RuralPharmacyPOS — Offline Arabic RTL Pharmacy Management System

**RuralPharmacyPOS** (**صيدلية دكتور سمير طنطاوي**) is a 100% offline, single-machine desktop POS and pharmacy management application built for **Windows 7 Pro SP1+** (and Windows 10/11) on low-spec hardware. It combines sub-15ms FTS5/FTS4 drug search across 27,000+ Egyptian drug records, O(1) barcode scanning, FEFO batch inventory, Arabic RTL WinForms UI, prescription & chronic refill tracking, credit ledger management, and smart GZip-compressed SQLite backups.

---

## Tech Stack & Target Runtime

| Component | Choice | Notes |
| :--- | :--- | :--- |
| **Framework** | .NET Framework 4.8 (`x86`, `Prefer32Bit`) | Native Windows 7 SP1+ compatibility, zero external runtime overhead |
| **UI Layer** | Windows Forms (`RightToLeft.Yes`) | Custom RTL factory (`RtlUiFactory`), zero third-party UI libraries |
| **Database** | SQLite (`System.Data.SQLite.Core` v1.0.118) | WAL mode, `PRAGMA synchronous = NORMAL`, FTS5 with automatic FTS4 fallback |
| **Backups** | `SQLiteConnection.BackupDatabase` + `GZipStream` | WAL-safe hot snapshots, 7-daily + 4-weekly retention, USB mirroring |
| **Testing** | xUnit (`RuralPharmacyPOS.Tests`) | Integration tests covering FTS5 latency, FEFO, credit math, backups, & velocity |

---

## Solution Structure

```text
Pharmacy system/
├── RuralPharmacyPOS.sln
├── RuralPharmacyPOS/
│   ├── AppContext.cs                  # Composition root: repositories, services, and DB path wiring
│   ├── Program.cs                     # WinForms entry point, schema init, and AutoBackupService lifecycle
│   ├── RuralPharmacyPOS.csproj
│   ├── Controls/
│   │   └── DynamicFieldsPanel.cs      # Runtime-rendered custom fields (TEXT, NUMBER, YES_NO, DROPDOWN)
│   ├── Data/
│   │   ├── ArabicTextNormalizer.cs    # Alef/Teh Marbuta/diacritics normalization + Eastern Arabic digits
│   │   ├── DbConnectionFactory.cs     # SQLite connection pooling, WAL & foreign-key pragmas
│   │   ├── SchemaInitializer.cs       # DDL, FTS5/FTS4 virtual tables & triggers, migrations
│   │   ├── Models.cs                  # Domain DTOs (DrugInfo, BatchInfo, PatientInfo, CartItem, etc.)
│   │   ├── DrugRepository.cs          # FTS search, barcode/exact lookup, alternatives by active ingredient
│   │   ├── BatchRepository.cs         # Supplier invoices, batch insertion, near-expiry & min-stock queries
│   │   ├── PatientRepository.cs       # Multi-phone patient search (ID/Name/Phone), credit ledger payments
│   │   ├── PrescriptionRepository.cs  # Rx persistence, chronic refill history
│   │   ├── SalesRepository.cs         # Transactional FEFO deduction, zero-stock override, returns, shift summary
│   │   ├── Phase2Repository.cs        # Parked carts, quick bar, aliases, companions, shortages, expenses, velocity
│   │   └── CustomFieldRepository.cs   # EAV custom field definitions and values
│   ├── Services/
│   │   ├── AuditService.cs            # Immutable audit_logs writer (returns, credit edits, stock edits)
│   │   ├── AutoBackupService.cs       # 2-hour timer checking PRAGMA data_version before snapshotting
│   │   ├── BackupService.cs           # GZip snapshot creation, retention policy, USB copy, safe restore
│   │   ├── BarcodeCacheService.cs     # In-memory Dictionary<string, long> for O(1) barcode resolution
│   │   ├── DosageLabelService.cs      # Arabic dosage label formatting
│   │   ├── PriceSyncService.cs        # CSV price list parser & batch updater (preserves old_price_egp)
│   │   └── ReceiptPrinterService.cs   # Thermal/text receipt formatting and printing
│   └── UI/
│       ├── RtlUiFactory.cs            # Palette, Segoe UI fonts, RTL form/grid/toolbar builders
│       ├── MainShellForm.cs           # Navigation rail, top status pills, Owner PIN gate, F1–F12 hotkey router
│       ├── PosSaleView.cs             # F1: POS checkout, quick bar, companions, parked carts, credit
│       ├── PrescriptionView.cs        # F2/F3: Rx entry, allergy banner, auto-repeat, image attachment
│       ├── QuickAddPatientDialog.cs   # Modal full-info patient creator reusable from F1 & F2
│       ├── AlternativesView.cs        # F4: Drug search & same-ingredient/strength alternatives
│       ├── ReturnSaleView.cs          # F5: Owner-PIN-gated invoice return & stock restoration
│       ├── PatientManagerView.cs      # F6: Patient CRUD, #ID display, PIN-gated credit editing, Rx history
│       ├── CreditCollectionView.cs    # F7: Debtor ledger & partial/full credit collection
│       ├── StockReceivingView.cs      # F8: Supplier invoice staging (boxes, bonus, discount, MM/YYYY expiry)
│       ├── ExpiryAndShortagesView.cs  # F9: 5-tab alerts (expiry, shortages, dead stock, chronic, velocity)
│       ├── ShiftCloseAndBackupView.cs # F10: Denomination counter, variance, expenses, backup & restore
│       ├── PriceSyncView.cs           # CSV price sync UI
│       └── CustomFieldsView.cs        # Dynamic custom field configurator UI
└── RuralPharmacyPOS.Tests/
    └── IntegrationTests.cs            # Automated xUnit suite
```

---

## Database Schema Overview

Initialized automatically on startup via `SchemaInitializer.EnsureInitialized(factory)`:

- **Catalog & Search:**
  - `drugs`: Master drug catalog (`trade_name_en`, `trade_name_ar`, `search_ar_norm`, `active_ingredients`, `concentration`, `dosage_form`, `total_pack_qty`, `strips_per_box`, `units_per_strip`, `price_egp`, `old_price_egp`, `barcode`, `min_stock_units`, `quick_sale_pinned`).
  - `drugs_fts`: FTS5 virtual table (with automatic FTS4 fallback for older SQLite builds) kept in sync via `INSERT`/`UPDATE`/`DELETE` triggers.
  - `search_aliases`: Maps learned pharmacist search terms to `drug_id` weighted by `hit_count`.
- **Inventory & Suppliers:**
  - `suppliers`: Supplier directory.
  - `batches`: Lot-level stock (`drug_id`, `supplier_id`, `batch_number`, `expiry_date`, `cost_per_box_egp`, `qty_base_units`).
- **Patients & Prescriptions:**
  - `patients`: Patient master (`patient_id` primary key, `full_name`, `full_name_norm`, `nickname`, `age`, `gender`, `notes`, `credit_balance_egp`).
  - `patient_phones`: 1-to-many phone numbers with `owner_label` (e.g., personal, son, spouse).
  - `prescriptions` & `prescription_items`: Visit records, optional doctor/diagnosis, `is_chronic` flag, and dosage/duration lines.
- **POS, Credit & Operations:**
  - `sales` & `sale_items`: Sale headers (`OTC` / `CREDIT`) and line items recording `sell_mode` (`BOX`/`STRIP`/`UNIT`), `qty_sold`, `base_units_deducted`, and `batch_id`.
  - `credit_payments`: Credit collection history.
  - `parked_carts`: Serialized JSON carts (`F11`).
  - `shortage_requests`: Manual and velocity-flagged shortage requests.
  - `daily_expenses`, `shift_notes`, `app_settings`, `audit_logs`, `custom_fields`, `custom_field_values`.

---

## Key Technical Implementations

### 1. Arabic Normalization & O(1) Barcode Lookup
- `ArabicTextNormalizer.Normalize(string)` strips Arabic diacritics (tashkeel), unifies Alef forms (`أ إ آ -> ا`), Teh Marbuta (`ة -> ه`), and Alef Maksura (`ى -> ي`), and converts Eastern Arabic digits (`٠-٩`) to ASCII (`0-9`).
- `BarcodeCacheService` preloads all non-empty barcodes into a `Dictionary<string, long>` at startup and refreshes after `PriceSyncService` updates, resolving scanner input in O(1) time.

### 2. FEFO Deduction & Zero-Stock POS Override
- `SalesRepository.CompleteSale(...)` executes inside a single SQLite transaction:
  - Deducts `base_units_deducted` from `batches` ordered by `expiry_date ASC` (First-Expired, First-Out).
  - Supports **zero-stock override**: if a drug currently has `0` total stock in `batches` (e.g., an unlogged invoice), the sale completes and records `base_units_deducted = 0` without corrupting batch quantities into negative numbers. If positive stock exists but is insufficient for the requested quantity, the transaction throws `InvalidOperationException` and rolls back.

### 3. Patient ID (`#patient_id`) Search & Multi-Phone Resolution
- `PatientRepository.Search(string query)` parses numeric queries (including Eastern Arabic digits) to match `p.patient_id = @pid` with priority ordering (`ORDER BY (@pid > 0 AND p.patient_id = @pid) DESC`), alongside `full_name_norm`, `nickname`, and `patient_phones.phone_number`.
- `PatientManagerView` and `CreditCollectionView` display `PatientId` and `PhonesSummary`, while `PatientManagerView` hydrates full `PatientPhone` records via `GetById()` on selection and locks `credit_balance_egp` behind `MainShellForm.RequireOwnerPin(...)`.

### 4. Fast-Moving Low-Stock Velocity (`F9`)
- `Phase2Repository.GetVelocityLowStockDrugs(minSales30d: 5, maxDaysRemaining: 7.0)` aggregates 30-day sales velocity per drug and flags active items whose `current_stock * 30.0 / units_sold_30d < 7.0` (or `current_stock == 0`), allowing 1-click shortage logging directly from `ExpiryAndShortagesView`.

### 5. Compressed Backup, Smart Retention & Safe Restore
- `BackupService` uses `SQLiteConnection.BackupDatabase(...)` into a temporary file, then compresses it via `GZipStream (CompressionLevel.Optimal)` into:
  - Daily snapshots: `auto_yyyyMMdd.db.gz` (retains latest **7** daily files).
  - Weekly snapshots: `weekly_yyyyWww.db.gz` (retains latest **4** weekly files).
  - Automatically cleans up legacy uncompressed `auto_*.db` files.
- `AutoBackupService` checks `PRAGMA data_version` every 2 hours and skips writing a new snapshot if no database mutations occurred since the last backup.
- `BackupService.RestoreBackup(string path)` decompresses `.db.gz` (or reads `.db`), validates the `drugs` table, and restores into the live database via `BackupDatabase(...)` (gated by Owner PIN in `ShiftCloseAndBackupView`).

---

## Build, Run & Test (Windows)

Run from the root folder containing `RuralPharmacyPOS.sln` in PowerShell:

```powershell
# 1. Restore NuGet packages and build Release|x86
$msbuild = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe | Select-Object -First 1
& $msbuild RuralPharmacyPOS.sln /t:Restore,Build /p:Configuration=Release /p:Platform=x86

# 2. Launch the application
.\RuralPharmacyPOS\bin\x86\Release\RuralPharmacyPOS.exe

# 3. Run the integration test suite
dotnet test RuralPharmacyPOS.Tests\RuralPharmacyPOS.Tests.csproj -c Release -p:Platform=x86
```

---

## Security & Auditability
- **Owner PIN Gate:** Destructive or sensitive operations (invoice returns in `F5`, manual credit balance edits in `F6`, profit summary & backup restore in `F10`) require `MainShellForm.RequireOwnerPin(...)` validated against `app_settings["owner_pin"]`.
- **Audit Log:** `AuditService` records `RETURN`, `CREDIT_EDIT`, `STOCK_RECEIPT`, and `STOCK_EDIT` events with timestamps and entity IDs in `audit_logs`.
