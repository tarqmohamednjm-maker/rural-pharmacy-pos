---
name: sqlite-fts5-pos
description: Enforces embedded System.Data.SQLite.Core with WAL mode, FTS5 full-text search, atomic transactions, FEFO batch deduction, and safe USB backups.
---
# SQLite + FTS5 + FEFO Transaction Standard

## Mandatory Database Rules
1. **Driver:** Use `System.Data.SQLite.Core` (v1.0.118+). Never introduce an external database server (SQL Server, MySQL, PostgreSQL).
2. **Connection Initialization (`DbConnectionFactory`):** Every opened `SQLiteConnection` MUST execute:
   - `PRAGMA journal_mode = WAL;`
   - `PRAGMA synchronous = NORMAL;`
   - `PRAGMA temp_store = MEMORY;`
   - `PRAGMA cache_size = -16000;`
   - `PRAGMA mmap_size = 67108864;`
   - `PRAGMA foreign_keys = ON;`
   - `PRAGMA busy_timeout = 3000;`
3. **FTS5 Synchronization:** Use external-content `drugs_fts` (`content='drugs', content_rowid='id', tokenize='unicode61 remove_diacritics 2'`) with `AFTER INSERT`, `AFTER UPDATE`, and `AFTER DELETE` triggers. Never query `LIKE '%term%'` on 27K+ drug rows for live search.
4. **Prepared & Parameterized Queries:** All SQL must use `@param` parameters. Never concatenate user input into SQL strings.
5. **Atomic Transactions:** Every sale, return, stock receipt, credit collection, and price sync MUST run inside `using (var tx = conn.BeginTransaction())` with `tx.Commit()` at the end and automatic rollback on exception.
6. **FEFO Batch Deduction:** Deduct stock from `batches` ordered by `expiry_date ASC` where `qty_base_units > 0`. Block expired batches (`expiry_date < date('now','localtime')`) from normal POS sale.
7. **Crash-Safe Backup:** Use `conn.BackupDatabase(destConn, "main", "main", -1, null, 0)` to export `.db` snapshots to USB drives. Never use `File.Copy()` on an active WAL database.
