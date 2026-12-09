---
name: build-and-test-gate
description: Requires compiling the .NET 4.8 solution cleanly and running automated SQLite integration tests before reporting any milestone complete.
---
# Build & Automated Verification Gate

## Mandatory Verification Steps
1. **Clean Build:** Run `msbuild RuralPharmacyPOS.sln /p:Configuration=Release /p:Platform=x86` (or `Any CPU`) and confirm **0 errors** before moving to the next module or reporting completion.
2. **Automated Integration Tests:** Maintain a test project (`RuralPharmacyPOS.Tests`) that runs against a temporary SQLite file and verifies:
   - `ArabicTextNormalizer` + `drugs_fts` prefix search returns results in `< 15 ms` on 25,000+ rows.
   - `BarcodeCacheService` resolves barcodes in `O(1)`.
   - `SalesRepository` FEFO deduction deducts `units_per_strip` from the earliest-expiring batch first and rolls back cleanly if stock is insufficient.
   - `CreditCollectionForm` / `PatientRepository` accurately updates `credit_balance_egp` on partial-payment sales and collections.
   - `CustomFieldRepository` saves and reloads dynamic fields for `PATIENT`, `DRUG`, and `PRESCRIPTION`.
   - `PriceSyncService` updates `price_egp` and preserves `old_price_egp` in a single transaction.
3. **No Unverified Claims:** Never state that a feature works or tests pass unless you executed the build and test command and observed the passing output.
