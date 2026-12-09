---
name: no-placeholders-or-stubs
description: Strictly forbids TODO comments, NotImplementedException, elided code, mock data, and unwired UI controls.
---
# Zero Placeholders, Stubs, or Partial Implementations

## Strict Rules
1. **Zero Stubs:** NEVER write `// TODO`, `// FIXME`, `throw new NotImplementedException()`, `// ... rest of code`, or empty event handlers.
2. **Every Control Wired:** Every button (`F1`–`F10`), menu item, search box, and grid action defined in the UI specs MUST be wired to a real `Service` and `Repository` method that reads/writes SQLite.
3. **No Fake Mock Data in Production Paths:** Never hardcode dummy drug lists or fake patients in `Forms/` or `Repositories/`. Populate real data via `Tools/SeedDatabase/build_seed_db.py` and `PriceSyncService`.
4. **Complete Error Handling:** Every database or file-I/O call must handle failure gracefully with a clear Arabic user message and log entry—never swallow exceptions silently with empty `catch {}` blocks.
5. **Customizable Forms Fully Dynamic:** `DynamicFieldsPanel` must genuinely render `TEXT`, `NUMBER`, `YES_NO`, and `DROPDOWN` fields from `custom_fields` and persist values to `custom_field_values`—do not leave it as a static placeholder panel.
