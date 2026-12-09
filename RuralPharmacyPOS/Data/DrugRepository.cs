using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace RuralPharmacyPOS.Data
{
    public sealed class DrugRepository
    {
        private readonly DbConnectionFactory _factory;

        public DrugRepository(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public List<DrugInfo> SearchFts(string query, int limit = 30, bool inStockOnly = false)
        {
            var results = new List<DrugInfo>();
            string ftsQuery = ArabicTextNormalizer.ToFtsPrefixQuery(query);
            if (string.IsNullOrEmpty(ftsQuery))
                return results;

            string havingClause = inStockOnly ? "HAVING COALESCE(SUM(b.qty_base_units), 0) > 0" : string.Empty;

            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT d.id, d.trade_name_en, d.trade_name_ar, d.active_ingredients,
                           d.concentration, d.dosage_form, d.route, d.total_pack_qty,
                           d.strips_per_box, d.units_per_strip, d.pack_unit, d.drug_class,
                           d.uses_ar, d.manufacturer, d.price_egp, d.old_price_egp,
                           d.barcode, d.min_stock_units,
                           COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units
                    FROM drugs_fts f
                    JOIN drugs d ON d.id = f.rowid
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE drugs_fts MATCH @ftsQuery AND d.is_active = 1
                    GROUP BY d.id
                    {havingClause}
                    ORDER BY (total_stock_units > 0) DESC, d.trade_name_en ASC
                    LIMIT @limit;";
                cmd.Parameters.AddWithValue("@ftsQuery", ftsQuery);
                cmd.Parameters.AddWithValue("@limit", limit);
                try
                {
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                            results.Add(ReadDrug(reader));
                    }
                }
                catch (SQLiteException ex) when (ex.Message.Contains("no such module: fts5"))
                {
                    string norm = ArabicTextNormalizer.Normalize(query);
                    using (var fallback = conn.CreateCommand())
                    {
                        fallback.CommandText = $@"
                            SELECT d.id, d.trade_name_en, d.trade_name_ar, d.active_ingredients,
                                   d.concentration, d.dosage_form, d.route, d.total_pack_qty,
                                   d.strips_per_box, d.units_per_strip, d.pack_unit, d.drug_class,
                                   d.uses_ar, d.manufacturer, d.price_egp, d.old_price_egp,
                                   d.barcode, d.min_stock_units,
                                   COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units
                            FROM drugs d
                            LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                            WHERE (d.search_ar_norm LIKE @likeQ OR d.trade_name_en LIKE @likeRaw OR d.active_ingredients LIKE @likeRaw)
                              AND d.is_active = 1
                            GROUP BY d.id
                            {havingClause}
                            ORDER BY (total_stock_units > 0) DESC, d.trade_name_en ASC
                            LIMIT @limit;";
                        fallback.Parameters.AddWithValue("@likeQ", "%" + norm + "%");
                        fallback.Parameters.AddWithValue("@likeRaw", "%" + query.Trim() + "%");
                        fallback.Parameters.AddWithValue("@limit", limit);
                        using (var r = fallback.ExecuteReader())
                        {
                            while (r.Read())
                                results.Add(ReadDrug(r));
                        }
                    }
                }
            }
            return results;
        }

        public DrugInfo GetById(long id)
        {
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
                    WHERE d.id = @id
                    GROUP BY d.id;";
                cmd.Parameters.AddWithValue("@id", id);
                cmd.Prepare();

                using (var reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                        return ReadDrug(reader);
                }
            }
            return null;
        }

        public List<DrugInfo> SearchDrugs(string query, bool inStockOnly, int limit = 30)
        {
            if (!string.IsNullOrWhiteSpace(query))
                return SearchFts(query, limit, inStockOnly);

            var results = new List<DrugInfo>();
            string havingClause = inStockOnly ? "HAVING COALESCE(SUM(b.qty_base_units), 0) > 0" : string.Empty;
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT d.id, d.trade_name_en, d.trade_name_ar, d.active_ingredients,
                           d.concentration, d.dosage_form, d.route, d.total_pack_qty,
                           d.strips_per_box, d.units_per_strip, d.pack_unit, d.drug_class,
                           d.uses_ar, d.manufacturer, d.price_egp, d.old_price_egp,
                           d.barcode, d.min_stock_units,
                           COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units
                    FROM drugs d
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE d.is_active = 1
                    GROUP BY d.id
                    {havingClause}
                    ORDER BY (total_stock_units > 0) DESC, d.trade_name_en ASC
                    LIMIT @limit;";
                cmd.Parameters.AddWithValue("@limit", limit);
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                        results.Add(ReadDrug(reader));
                }
            }
            return results;
        }

        public List<DrugInfo> GetAlternatives(string activeIngredients, long excludeDrugId, bool inStockOnly = false)
        {
            var results = new List<DrugInfo>();
            if (string.IsNullOrWhiteSpace(activeIngredients))
                return results;

            string havingClause = inStockOnly ? "HAVING COALESCE(SUM(b.qty_base_units), 0) > 0" : string.Empty;

            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT d.id, d.trade_name_en, d.trade_name_ar, d.active_ingredients,
                           d.concentration, d.dosage_form, d.route, d.total_pack_qty,
                           d.strips_per_box, d.units_per_strip, d.pack_unit, d.drug_class,
                           d.uses_ar, d.manufacturer, d.price_egp, d.old_price_egp,
                           d.barcode, d.min_stock_units,
                           COALESCE(SUM(b.qty_base_units), 0) AS total_stock_units
                    FROM drugs d
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE d.active_ingredients = @active AND d.id != @currentId AND d.is_active = 1
                    GROUP BY d.id
                    {havingClause}
                    ORDER BY (total_stock_units > 0) DESC, d.price_egp ASC;";
                cmd.Parameters.AddWithValue("@active", activeIngredients);
                cmd.Parameters.AddWithValue("@currentId", excludeDrugId);
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                        results.Add(ReadDrug(reader));
                }
            }
            return results;
        }

        public Dictionary<string, long> LoadBarcodeMap()
        {
            var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id, barcode FROM drugs WHERE barcode IS NOT NULL AND barcode != '' AND is_active = 1;";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        long id = reader.GetInt64(0);
                        string bc = reader.GetString(1).Trim();
                        if (!string.IsNullOrEmpty(bc) && !map.ContainsKey(bc))
                            map[bc] = id;
                    }
                }
            }
            return map;
        }

        public void UpdatePrice(long drugId, double newPriceEgp, string reason = null)
        {
            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        UPDATE drugs
                        SET old_price_egp = price_egp,
                            price_egp = @newPrice,
                            updated_at = datetime('now', 'localtime')
                        WHERE id = @id;";
                    cmd.Parameters.AddWithValue("@newPrice", newPriceEgp);
                    cmd.Parameters.AddWithValue("@id", drugId);
                    cmd.ExecuteNonQuery();
                }

                using (var audit = conn.CreateCommand())
                {
                    audit.Transaction = tx;
                    audit.CommandText = @"
                        INSERT INTO audit_logs (action_type, entity_name, entity_id, details)
                        VALUES ('PRICE_OVERRIDE', 'drugs', @id, @details);";
                    audit.Parameters.AddWithValue("@id", drugId);
                    audit.Parameters.AddWithValue("@details", $"New price: {newPriceEgp:F2} EGP. {reason ?? ""}");
                    audit.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static DrugInfo ReadDrug(SQLiteDataReader r)
        {
            return new DrugInfo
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
            };
        }
    }
}
