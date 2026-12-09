using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace RuralPharmacyPOS.Data
{
    public sealed class ParkedCartRecord
    {
        public long ParkId { get; set; }
        public string CustomerLabel { get; set; }
        public string CartJson { get; set; }
        public string CreatedAt { get; set; }
    }

    public sealed class ShortageRequestRecord
    {
        public long ShortageId { get; set; }
        public long? DrugId { get; set; }
        public string DrugName { get; set; }
        public string RequestedAt { get; set; }
        public bool IsOrdered { get; set; }
    }

    public sealed class DailyExpenseRecord
    {
        public long ExpenseId { get; set; }
        public string Description { get; set; }
        public decimal AmountEgp { get; set; }
        public string CreatedAt { get; set; }
    }

    public sealed class DeadStockRecord
    {
        public long BatchId { get; set; }
        public long DrugId { get; set; }
        public string TradeNameAr { get; set; }
        public string TradeNameEn { get; set; }
        public string ExpiryDate { get; set; }
        public int QtyBaseUnits { get; set; }
        public decimal CostPerBoxEgp { get; set; }
    }

    public sealed class ChronicRefillRecord
    {
        public long RxId { get; set; }
        public long PatientId { get; set; }
        public string PatientName { get; set; }
        public string Phone { get; set; }
        public string VisitDate { get; set; }
        public int DurationDays { get; set; }
        public string NextRefillDate { get; set; }
    }

    public sealed class VelocityLowStockRecord
    {
        public long DrugId { get; set; }
        public string TradeNameAr { get; set; }
        public string TradeNameEn { get; set; }
        public int SoldLast30Days { get; set; }
        public int UnitsSold30Days { get; set; }
        public int CurrentStockUnits { get; set; }
        public double EstimatedDaysLeft { get; set; }
    }

    public sealed class Phase2Repository
    {
        private readonly DbConnectionFactory _factory;

        public Phase2Repository(DbConnectionFactory factory)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        // --- Parked Carts (F11) ---
        public long ParkCart(string customerLabel, string cartJson)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO parked_carts (customer_label, cart_json) VALUES (@lbl, @json); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@lbl", string.IsNullOrWhiteSpace(customerLabel) ? "عميل منتظر" : customerLabel.Trim());
                cmd.Parameters.AddWithValue("@json", cartJson ?? "[]");
                return (long)cmd.ExecuteScalar();
            }
        }

        public List<ParkedCartRecord> GetParkedCarts()
        {
            var list = new List<ParkedCartRecord>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT park_id, customer_label, cart_json, created_at FROM parked_carts ORDER BY park_id DESC;";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new ParkedCartRecord
                        {
                            ParkId = Convert.ToInt64(r["park_id"]),
                            CustomerLabel = r["customer_label"].ToString(),
                            CartJson = r["cart_json"].ToString(),
                            CreatedAt = r["created_at"].ToString()
                        });
                    }
                }
            }
            return list;
        }

        public void DeleteParkedCart(long parkId)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM parked_carts WHERE park_id = @id;";
                cmd.Parameters.AddWithValue("@id", parkId);
                cmd.ExecuteNonQuery();
            }
        }

        // --- Self-Adapting Quick Bar ---
        public List<DrugInfo> GetQuickBarDrugs(bool isEveningShift, int limit = 10)
        {
            var list = new List<DrugInfo>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                string shiftFilter = isEveningShift
                    ? "CAST(strftime('%H', s.created_at) AS INTEGER) >= 15"
                    : "CAST(strftime('%H', s.created_at) AS INTEGER) < 15";

                cmd.CommandText = $@"
                    SELECT d.*, COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units,
                           (SELECT COUNT(*) FROM sale_items si JOIN sales s ON s.sale_id = si.sale_id
                            WHERE si.drug_id = d.id AND s.created_at >= datetime('now', 'localtime', '-30 days')) AS total_30d,
                           (SELECT COUNT(*) FROM sale_items si JOIN sales s ON s.sale_id = si.sale_id
                            WHERE si.drug_id = d.id AND s.created_at >= datetime('now', 'localtime', '-30 days') AND {shiftFilter}) AS shift_30d
                    FROM drugs d
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE d.is_active = 1
                      AND (d.quick_sale_pinned = 1 OR (SELECT COUNT(*) FROM sale_items si JOIN sales s ON s.sale_id = si.sale_id
                           WHERE si.drug_id = d.id AND s.created_at >= datetime('now', 'localtime', '-30 days')) >= 15)
                    GROUP BY d.id
                    ORDER BY d.quick_sale_pinned DESC, shift_30d DESC, total_30d DESC
                    LIMIT @lim;";
                cmd.Parameters.AddWithValue("@lim", limit);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                        list.Add(MapDrug(r));
                }
            }
            return list;
        }

        public List<DrugInfo> GetRecentSoldDrugs(int limit = 8)
        {
            var list = new List<DrugInfo>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT d.*, COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units, MAX(s.sale_id) AS last_sale_id
                    FROM sale_items si
                    JOIN sales s ON s.sale_id = si.sale_id
                    JOIN drugs d ON d.id = si.drug_id
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE d.is_active = 1
                    GROUP BY d.id
                    ORDER BY last_sale_id DESC
                    LIMIT @lim;";
                cmd.Parameters.AddWithValue("@lim", limit);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                        list.Add(MapDrug(r));
                }
            }
            return list;
        }

        public void TogglePinDrug(long drugId, bool pinned)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE drugs SET quick_sale_pinned = @pin WHERE id = @id;";
                cmd.Parameters.AddWithValue("@pin", pinned ? 1 : 0);
                cmd.Parameters.AddWithValue("@id", drugId);
                cmd.ExecuteNonQuery();
            }
        }

        public string GetPreferredSellMode(long drugId)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT sell_mode FROM sale_items
                    WHERE drug_id = @id
                    GROUP BY sell_mode
                    ORDER BY COUNT(*) DESC
                    LIMIT 1;";
                cmd.Parameters.AddWithValue("@id", drugId);
                var res = cmd.ExecuteScalar();
                return res == null || res == DBNull.Value ? "BOX" : res.ToString();
            }
        }

        // --- Learned Search Aliases ---
        public void RecordSearchAlias(string queryNorm, long drugId)
        {
            if (string.IsNullOrWhiteSpace(queryNorm)) return;
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT INTO search_aliases (query_norm, drug_id, hit_count) VALUES (@q, @id, 1)
                    ON CONFLICT(query_norm, drug_id) DO UPDATE SET hit_count = hit_count + 1;";
                cmd.Parameters.AddWithValue("@q", queryNorm.Trim());
                cmd.Parameters.AddWithValue("@id", drugId);
                cmd.ExecuteNonQuery();
            }
        }

        public List<long> GetAliasDrugIds(string queryNorm, int limit = 3)
        {
            var ids = new List<long>();
            if (string.IsNullOrWhiteSpace(queryNorm)) return ids;
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT drug_id FROM search_aliases
                    WHERE query_norm = @q
                    ORDER BY hit_count DESC
                    LIMIT @lim;";
                cmd.Parameters.AddWithValue("@q", queryNorm.Trim());
                cmd.Parameters.AddWithValue("@lim", limit);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                        ids.Add(Convert.ToInt64(r["drug_id"]));
                }
            }
            return ids;
        }

        // --- Companion Items ---
        public List<DrugInfo> GetCompanionDrugs(IEnumerable<long> cartDrugIds, int minCoOccurrence = 5)
        {
            var list = new List<DrugInfo>();
            var idList = new List<long>(cartDrugIds);
            if (idList.Count == 0) return list;

            string inClause = string.Join(",", idList);
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT d.*, COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units, COUNT(*) AS co_cnt
                    FROM sale_items si1
                    JOIN sale_items si2 ON si1.sale_id = si2.sale_id AND si1.drug_id != si2.drug_id
                    JOIN drugs d ON d.id = si2.drug_id
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE si1.drug_id IN ({inClause})
                      AND si2.drug_id NOT IN ({inClause})
                      AND d.is_active = 1
                    GROUP BY d.id
                    HAVING co_cnt >= @minCnt
                    ORDER BY co_cnt DESC
                    LIMIT 4;";
                cmd.Parameters.AddWithValue("@minCnt", minCoOccurrence);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                        list.Add(MapDrug(r));
                }
            }
            return list;
        }

        // --- Shortage Requests ---
        public long AddShortageRequest(long? drugId, string customName)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO shortage_requests (drug_id, custom_name) VALUES (@did, @name); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@did", drugId.HasValue ? (object)drugId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@name", string.IsNullOrWhiteSpace(customName) ? (object)DBNull.Value : customName.Trim());
                return (long)cmd.ExecuteScalar();
            }
        }

        public List<ShortageRequestRecord> GetShortageRequests()
        {
            var list = new List<ShortageRequestRecord>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT sr.shortage_id, sr.drug_id,
                           COALESCE(NULLIF(d.trade_name_ar, ''), d.trade_name_en, sr.custom_name, 'صنف غير مسمى') AS drug_name,
                           sr.requested_at, sr.is_ordered
                    FROM shortage_requests sr
                    LEFT JOIN drugs d ON d.id = sr.drug_id
                    ORDER BY sr.is_ordered ASC, sr.shortage_id DESC;";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new ShortageRequestRecord
                        {
                            ShortageId = Convert.ToInt64(r["shortage_id"]),
                            DrugId = r["drug_id"] == DBNull.Value ? (long?)null : Convert.ToInt64(r["drug_id"]),
                            DrugName = r["drug_name"].ToString(),
                            RequestedAt = r["requested_at"].ToString(),
                            IsOrdered = Convert.ToInt32(r["is_ordered"]) == 1
                        });
                    }
                }
            }
            return list;
        }

        public void MarkShortageOrdered(long shortageId)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE shortage_requests SET is_ordered = 1 WHERE shortage_id = @id;";
                cmd.Parameters.AddWithValue("@id", shortageId);
                cmd.ExecuteNonQuery();
            }
        }

        // --- Daily Expenses (F10) ---
        public long AddDailyExpense(string description, decimal amountEgp)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO daily_expenses (description, amount_egp) VALUES (@d, @a); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@d", description?.Trim() ?? "مصروف");
                cmd.Parameters.AddWithValue("@a", amountEgp);
                return (long)cmd.ExecuteScalar();
            }
        }

        public List<DailyExpenseRecord> GetTodayExpenses()
        {
            var list = new List<DailyExpenseRecord>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT expense_id, description, amount_egp, created_at
                    FROM daily_expenses
                    WHERE date(created_at) = date('now', 'localtime')
                    ORDER BY expense_id DESC;";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new DailyExpenseRecord
                        {
                            ExpenseId = Convert.ToInt64(r["expense_id"]),
                            Description = r["description"].ToString(),
                            AmountEgp = Convert.ToDecimal(r["amount_egp"]),
                            CreatedAt = r["created_at"].ToString()
                        });
                    }
                }
            }
            return list;
        }

        public decimal GetTodayExpensesTotal()
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COALESCE(SUM(amount_egp), 0) FROM daily_expenses WHERE date(created_at) = date('now', 'localtime');";
                return Convert.ToDecimal(cmd.ExecuteScalar());
            }
        }

        // --- Shift Notes ---
        public string GetLatestShiftNote()
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT note_text FROM shift_notes ORDER BY note_id DESC LIMIT 1;";
                var res = cmd.ExecuteScalar();
                return res == null || res == DBNull.Value ? string.Empty : res.ToString();
            }
        }

        public void SaveShiftNote(string noteText)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO shift_notes (note_text) VALUES (@t);";
                cmd.Parameters.AddWithValue("@t", noteText?.Trim() ?? string.Empty);
                cmd.ExecuteNonQuery();
            }
        }

        // --- App Settings & Owner PIN ---
        public string GetSetting(string key, string defaultValue = "")
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT setting_value FROM app_settings WHERE setting_key = @k;";
                cmd.Parameters.AddWithValue("@k", key);
                var res = cmd.ExecuteScalar();
                return res == null || res == DBNull.Value ? defaultValue : res.ToString();
            }
        }

        public void SetSetting(string key, string value)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT INTO app_settings (setting_key, setting_value) VALUES (@k, @v)
                    ON CONFLICT(setting_key) DO UPDATE SET setting_value = @v;";
                cmd.Parameters.AddWithValue("@k", key);
                cmd.Parameters.AddWithValue("@v", value ?? string.Empty);
                cmd.ExecuteNonQuery();
            }
        }

        public bool VerifyOwnerPin(string pin)
        {
            string saved = GetSetting("owner_pin", "1234");
            return string.Equals(saved, pin?.Trim(), StringComparison.Ordinal);
        }

        // --- Live Alert Counts ---
        public int GetNearExpiryCount(int days = 90)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT COUNT(*) FROM batches
                    WHERE qty_base_units > 0
                      AND date(expiry_date) <= date('now', 'localtime', '+' || @d || ' days');";
                cmd.Parameters.AddWithValue("@d", days);
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }

        public int GetLowStockCount()
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT COUNT(*) FROM (
                        SELECT d.id, d.min_stock_units, COALESCE(SUM(b.qty_base_units), 0) AS stock
                        FROM drugs d
                        LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                        WHERE d.is_active = 1 AND d.min_stock_units > 0
                        GROUP BY d.id
                        HAVING stock <= d.min_stock_units
                    );";
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }

        // --- Dead Stock (90-180 days) ---
        public List<DeadStockRecord> GetDeadStock(int days = 90)
        {
            var list = new List<DeadStockRecord>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT b.batch_id, b.drug_id, d.trade_name_ar, d.trade_name_en, b.expiry_date, b.qty_base_units, b.cost_per_box_egp
                    FROM batches b
                    JOIN drugs d ON d.id = b.drug_id
                    WHERE b.qty_base_units > 0
                      AND NOT EXISTS (
                          SELECT 1 FROM sale_items si
                          JOIN sales s ON s.sale_id = si.sale_id
                          WHERE si.drug_id = b.drug_id
                            AND s.created_at >= datetime('now', 'localtime', '-' || @d || ' days')
                      )
                    ORDER BY b.expiry_date ASC
                    LIMIT 200;";
                cmd.Parameters.AddWithValue("@d", days);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new DeadStockRecord
                        {
                            BatchId = Convert.ToInt64(r["batch_id"]),
                            DrugId = Convert.ToInt64(r["drug_id"]),
                            TradeNameAr = r["trade_name_ar"]?.ToString() ?? string.Empty,
                            TradeNameEn = r["trade_name_en"]?.ToString() ?? string.Empty,
                            ExpiryDate = r["expiry_date"].ToString(),
                            QtyBaseUnits = Convert.ToInt32(r["qty_base_units"]),
                            CostPerBoxEgp = Convert.ToDecimal(r["cost_per_box_egp"])
                        });
                    }
                }
            }
            return list;
        }

        // --- Chronic Refills Due ---
        public List<ChronicRefillRecord> GetChronicRefillsDue(int withinDays = 7)
        {
            var list = new List<ChronicRefillRecord>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT rx.rx_id, rx.patient_id, p.full_name,
                           (SELECT phone_number FROM patient_phones pp WHERE pp.patient_id = p.patient_id LIMIT 1) AS phone,
                           rx.visit_date,
                           COALESCE(MAX(ri.duration_days), 30) AS duration_days,
                           date(rx.visit_date, '+' || COALESCE(MAX(ri.duration_days), 30) || ' days') AS next_refill
                    FROM prescriptions rx
                    JOIN patients p ON p.patient_id = rx.patient_id
                    LEFT JOIN prescription_items ri ON ri.rx_id = rx.rx_id
                    WHERE rx.is_chronic = 1
                    GROUP BY rx.rx_id
                    HAVING date(next_refill) <= date('now', 'localtime', '+' || @d || ' days')
                    ORDER BY next_refill ASC
                    LIMIT 100;";
                cmd.Parameters.AddWithValue("@d", withinDays);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new ChronicRefillRecord
                        {
                            RxId = Convert.ToInt64(r["rx_id"]),
                            PatientId = Convert.ToInt64(r["patient_id"]),
                            PatientName = r["full_name"].ToString(),
                            Phone = r["phone"] == DBNull.Value ? string.Empty : r["phone"].ToString(),
                            VisitDate = r["visit_date"].ToString(),
                            DurationDays = Convert.ToInt32(r["duration_days"]),
                            NextRefillDate = r["next_refill"].ToString()
                        });
                    }
                }
            }
            return list;
        }

        // --- Fast-Moving Low-Stock Velocity (F9) ---
        public List<VelocityLowStockRecord> GetVelocityLowStockDrugs(int minSales30d = 5, double maxDaysRemaining = 7.0)
        {
            var list = new List<VelocityLowStockRecord>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT d.id, d.trade_name_ar, d.trade_name_en,
                           COUNT(si.sale_item_id) AS sales_count,
                           COALESCE(SUM(CASE WHEN si.base_units_deducted > 0 THEN si.base_units_deducted ELSE si.qty_sold END), 0) AS units_sold_30d,
                           COALESCE((SELECT SUM(b.qty_base_units) FROM batches b WHERE b.drug_id = d.id AND b.qty_base_units > 0), 0) AS current_stock
                    FROM sale_items si
                    JOIN sales s ON s.sale_id = si.sale_id
                    JOIN drugs d ON d.id = si.drug_id
                    WHERE d.is_active = 1
                      AND s.created_at >= datetime('now', 'localtime', '-30 days')
                    GROUP BY d.id
                    HAVING sales_count >= @minSales
                       AND (current_stock = 0 OR (units_sold_30d > 0 AND (current_stock * 30.0 / units_sold_30d) < @maxDays))
                    ORDER BY current_stock ASC, sales_count DESC
                    LIMIT 100;";
                cmd.Parameters.AddWithValue("@minSales", minSales30d);
                cmd.Parameters.AddWithValue("@maxDays", maxDaysRemaining);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        int unitsSold = Convert.ToInt32(r["units_sold_30d"]);
                        int currentStock = Convert.ToInt32(r["current_stock"]);
                        double daysLeft = unitsSold > 0 ? Math.Round(currentStock * 30.0 / unitsSold, 1) : 0.0;
                        list.Add(new VelocityLowStockRecord
                        {
                            DrugId = Convert.ToInt64(r["id"]),
                            TradeNameAr = r["trade_name_ar"]?.ToString() ?? string.Empty,
                            TradeNameEn = r["trade_name_en"]?.ToString() ?? string.Empty,
                            SoldLast30Days = Convert.ToInt32(r["sales_count"]),
                            UnitsSold30Days = unitsSold,
                            CurrentStockUnits = currentStock,
                            EstimatedDaysLeft = daysLeft
                        });
                    }
                }
            }
            return list;
        }

        private static DrugInfo MapDrug(SQLiteDataReader r)
        {
            return new DrugInfo
            {
                Id = Convert.ToInt64(r["id"]),
                TradeNameEn = r["trade_name_en"].ToString(),
                TradeNameAr = r["trade_name_ar"]?.ToString() ?? string.Empty,
                ActiveIngredients = r["active_ingredients"]?.ToString() ?? string.Empty,
                Concentration = r["concentration"]?.ToString() ?? string.Empty,
                DosageForm = r["dosage_form"]?.ToString() ?? string.Empty,
                TotalPackQty = Convert.ToInt32(r["total_pack_qty"]),
                StripsPerBox = Convert.ToInt32(r["strips_per_box"]),
                UnitsPerStrip = Convert.ToInt32(r["units_per_strip"]),
                Manufacturer = r["manufacturer"]?.ToString() ?? string.Empty,
                PriceEgp = Convert.ToDouble(r["price_egp"]),
                OldPriceEgp = r["old_price_egp"] == DBNull.Value ? (double?)null : Convert.ToDouble(r["old_price_egp"]),
                Barcode = r["barcode"]?.ToString() ?? string.Empty,
                MinStockUnits = Convert.ToInt32(r["min_stock_units"]),
                TotalStockUnits = Convert.ToInt32(r["total_stock_units"])
            };
        }
    }
}

