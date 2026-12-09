using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Linq;

namespace RuralPharmacyPOS.Data
{
    public sealed class BatchRepository
    {
        private readonly DbConnectionFactory _factory;

        public BatchRepository(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public long EnsureSupplier(string name, string phone = null)
        {
            using (var conn = _factory.OpenConnection())
            {
                using (var find = conn.CreateCommand())
                {
                    find.CommandText = "SELECT supplier_id FROM suppliers WHERE name = @name LIMIT 1;";
                    find.Parameters.AddWithValue("@name", name.Trim());
                    var existing = find.ExecuteScalar();
                    if (existing != null && existing != DBNull.Value)
                        return Convert.ToInt64(existing);
                }

                using (var ins = conn.CreateCommand())
                {
                    ins.CommandText = "INSERT INTO suppliers (name, phone) VALUES (@name, @phone); SELECT last_insert_rowid();";
                    ins.Parameters.AddWithValue("@name", name.Trim());
                    ins.Parameters.AddWithValue("@phone", (object)phone ?? DBNull.Value);
                    return Convert.ToInt64(ins.ExecuteScalar());
                }
            }
        }

        public List<string> GetSupplierNames()
        {
            var names = new List<string>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT name FROM suppliers ORDER BY name COLLATE NOCASE;";
                using (var reader = cmd.ExecuteReader())
                    while (reader.Read()) names.Add(reader.GetString(0));
            }
            return names;
        }

        public void ReceiveInvoice(string supplierName, string invoiceNumber, IList<StockReceiptLine> lines)
        {
            if (string.IsNullOrWhiteSpace(supplierName)) throw new ArgumentException("يرجى اختيار المورد.");
            if (lines == null || lines.Count == 0) throw new ArgumentException("الفاتورة لا تحتوي على أصناف.");
            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                long supplierId;
                using (var find = conn.CreateCommand())
                {
                    find.Transaction = tx;
                    find.CommandText = "SELECT supplier_id FROM suppliers WHERE name = @name LIMIT 1;";
                    find.Parameters.AddWithValue("@name", supplierName.Trim());
                    object existing = find.ExecuteScalar();
                    if (existing != null && existing != DBNull.Value) supplierId = Convert.ToInt64(existing);
                    else
                    {
                        using (var add = conn.CreateCommand())
                        {
                            add.Transaction = tx;
                            add.CommandText = "INSERT INTO suppliers(name) VALUES(@name); SELECT last_insert_rowid();";
                            add.Parameters.AddWithValue("@name", supplierName.Trim());
                            supplierId = Convert.ToInt64(add.ExecuteScalar());
                        }
                    }
                }

                foreach (var line in lines)
                {
                    if (line.Boxes < 1 || line.Bonus < 0 || line.TotalBaseUnits <= 0 || line.CostPerBoxEgp < 0)
                        throw new ArgumentException("تأكد من كمية وتكلفة كل صنف في الفاتورة.");
                    using (var addBatch = conn.CreateCommand())
                    {
                        addBatch.Transaction = tx;
                        addBatch.CommandText = @"INSERT INTO batches (drug_id, supplier_id, batch_number, expiry_date, cost_per_box_egp, qty_base_units)
                            VALUES (@drugId, @supplierId, @batchNo, @expiry, @cost, @units);";
                        addBatch.Parameters.AddWithValue("@drugId", line.DrugId);
                        addBatch.Parameters.AddWithValue("@supplierId", supplierId);
                        addBatch.Parameters.AddWithValue("@batchNo", (object)line.BatchNumber ?? DBNull.Value);
                        addBatch.Parameters.AddWithValue("@expiry", line.ExpiryDateIso);
                        addBatch.Parameters.AddWithValue("@cost", line.CostPerBoxEgp);
                        addBatch.Parameters.AddWithValue("@units", line.TotalBaseUnits);
                        addBatch.ExecuteNonQuery();
                    }
                }

                using (var audit = conn.CreateCommand())
                {
                    audit.Transaction = tx;
                    audit.CommandText = @"INSERT INTO audit_logs(action_type, entity_name, entity_id, details)
                        VALUES('STOCK_RECEIPT', 'supplier_invoice', @supplierId, @details);";
                    audit.Parameters.AddWithValue("@supplierId", supplierId);
                    audit.Parameters.AddWithValue("@details", $"Invoice {invoiceNumber}; supplier {supplierName}; lines {lines.Count}; total {lines.Sum(x => x.LineTotalEgp):F2} EGP");
                    audit.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        public long AddBatch(long drugId, long? supplierId, string batchNumber, string expiryDateIso, double costPerBoxEgp, int qtyBaseUnits)
        {
            if (qtyBaseUnits <= 0)
                throw new ArgumentException("الكمية يجب أن تكون أكبر من صفر.");

            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                long batchId;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        INSERT INTO batches (drug_id, supplier_id, batch_number, expiry_date, cost_per_box_egp, qty_base_units)
                        VALUES (@drugId, @supplierId, @batchNum, @expiry, @cost, @qty);
                        SELECT last_insert_rowid();";
                    cmd.Parameters.AddWithValue("@drugId", drugId);
                    cmd.Parameters.AddWithValue("@supplierId", (object)supplierId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@batchNum", (object)batchNumber ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@expiry", expiryDateIso);
                    cmd.Parameters.AddWithValue("@cost", costPerBoxEgp);
                    cmd.Parameters.AddWithValue("@qty", qtyBaseUnits);
                    batchId = Convert.ToInt64(cmd.ExecuteScalar());
                }

                using (var audit = conn.CreateCommand())
                {
                    audit.Transaction = tx;
                    audit.CommandText = @"
                        INSERT INTO audit_logs (action_type, entity_name, entity_id, details)
                        VALUES ('STOCK_EDIT', 'batches', @id, @details);";
                    audit.Parameters.AddWithValue("@id", batchId);
                    audit.Parameters.AddWithValue("@details", $"Received {qtyBaseUnits} units for drug {drugId}, exp {expiryDateIso}");
                    audit.ExecuteNonQuery();
                }

                tx.Commit();
                return batchId;
            }
        }

        public List<BatchInfo> GetExpiringBatches(int withinDays = 90)
        {
            var list = new List<BatchInfo>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT b.batch_id, b.drug_id, d.trade_name_en, d.trade_name_ar,
                           b.supplier_id, b.batch_number, b.expiry_date, b.cost_per_box_egp,
                           b.qty_base_units,
                           CAST(julianday(b.expiry_date) - julianday(date('now','localtime')) AS INTEGER) AS days_left
                    FROM batches b
                    JOIN drugs d ON d.id = b.drug_id
                    WHERE b.qty_base_units > 0
                      AND julianday(b.expiry_date) - julianday(date('now','localtime')) <= @days
                    ORDER BY b.expiry_date ASC;";
                cmd.Parameters.AddWithValue("@days", withinDays);
                cmd.Prepare();

                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new BatchInfo
                        {
                            BatchId = r.GetInt64(0),
                            DrugId = r.GetInt64(1),
                            TradeNameEn = r.GetString(2),
                            TradeNameAr = r.IsDBNull(3) ? "" : r.GetString(3),
                            SupplierId = r.IsDBNull(4) ? (long?)null : r.GetInt64(4),
                            BatchNumber = r.IsDBNull(5) ? "" : r.GetString(5),
                            ExpiryDate = r.GetString(6),
                            CostPerBoxEgp = r.GetDouble(7),
                            QtyBaseUnits = r.GetInt32(8),
                            DaysUntilExpiry = r.GetInt32(9)
                        });
                    }
                }
            }
            return list;
        }

        public List<DrugInfo> GetShortageDrugs()
        {
            var list = new List<DrugInfo>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT d.id, d.trade_name_en, d.trade_name_ar, d.active_ingredients,
                           d.concentration, d.dosage_form, d.route, d.total_pack_qty,
                           d.strips_per_box, d.units_per_strip, d.pack_unit, d.drug_class,
                           d.uses_ar, d.manufacturer, d.price_egp, d.old_price_egp,
                           d.barcode, d.min_stock_units,
                           COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units
                    FROM drugs d
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE d.is_active = 1 AND d.min_stock_units > 0
                    GROUP BY d.id
                    HAVING total_stock_units <= d.min_stock_units
                    ORDER BY total_stock_units ASC, d.trade_name_en ASC;";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new DrugInfo
                        {
                            Id = r.GetInt64(0),
                            TradeNameEn = r.GetString(1),
                            TradeNameAr = r.IsDBNull(2) ? "" : r.GetString(2),
                            ActiveIngredients = r.IsDBNull(3) ? "" : r.GetString(3),
                            Concentration = r.IsDBNull(4) ? "" : r.GetString(4),
                            DosageForm = r.IsDBNull(5) ? "" : r.GetString(5),
                            Route = r.IsDBNull(6) ? "" : r.GetString(6),
                            TotalPackQty = r.GetInt32(7),
                            StripsPerBox = r.GetInt32(8),
                            UnitsPerStrip = r.GetInt32(9),
                            PackUnit = r.IsDBNull(10) ? "tab" : r.GetString(10),
                            DrugClass = r.IsDBNull(11) ? "" : r.GetString(11),
                            UsesAr = r.IsDBNull(12) ? "" : r.GetString(12),
                            Manufacturer = r.IsDBNull(13) ? "" : r.GetString(13),
                            PriceEgp = r.GetDouble(14),
                            OldPriceEgp = r.IsDBNull(15) ? (double?)null : r.GetDouble(15),
                            Barcode = r.IsDBNull(16) ? null : r.GetString(16),
                            MinStockUnits = r.GetInt32(17),
                            TotalStockUnits = r.GetInt32(18)
                        });
                    }
                }
            }
            return list;
        }

        public (int expiringCount, int shortageCount) GetAlertCounts()
        {
            using (var conn = _factory.OpenConnection())
            {
                int exp = 0;
                int sh = 0;
                using (var c1 = conn.CreateCommand())
                {
                    c1.CommandText = @"
                        SELECT COUNT(*) FROM batches
                        WHERE qty_base_units > 0
                          AND julianday(expiry_date) - julianday(date('now','localtime')) <= 90;";
                    exp = Convert.ToInt32(c1.ExecuteScalar());
                }
                using (var c2 = conn.CreateCommand())
                {
                    c2.CommandText = @"
                        SELECT COUNT(*) FROM (
                            SELECT d.id, COALESCE(SUM(b.qty_base_units), 0) AS stk, d.min_stock_units
                            FROM drugs d
                            LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                            WHERE d.is_active = 1 AND d.min_stock_units > 0
                            GROUP BY d.id
                            HAVING stk <= d.min_stock_units
                        );";
                    sh = Convert.ToInt32(c2.ExecuteScalar());
                }
                return (exp, sh);
            }
        }
    }
}
