---
name: spec-checklist-traceability
description: Enforces 1-to-1 traceability against the 01-04 project specification Markdown files using an explicit implementation checklist.
---
# Spec-Driven Traceability

## Workflow
1. Before writing code, read all four specification files (`01_PROJECT_ARCHITECTURE_AND_STACK.md`, `02_DATABASE_SCHEMA_AND_PERFORMANCE.md`, `03_ARABIC_UI_CANNED_TRANSACTIONS_AND_FORMS.md`, `04_DATA_INGESTION_AND_PRICE_SYNC.md`) completely.
2. Create an implementation checklist covering every:
   - Table, FTS5 virtual table, trigger, and B-Tree index in `02`
   - Repository & Service class in `01`
   - `F1`–`F10` form, `PriceSyncForm`, and `CustomFieldsSettingsForm` in `03`
   - Seed script & Price Sync mode in `04`
3. Check off items only after the code is written, wired end-to-end, compiled, and tested.
4. Do not invent unrequested web servers, cloud sync, or external dependencies that violate the offline Windows 7 Pro single-PC architecture.
