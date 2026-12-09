using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace RuralPharmacyPOS.Data
{
    public sealed class SalesRepository
    {
        private readonly DbConnectionFactory _factory;

        public SalesRepository(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public long CompleteSale(
            IReadOnlyList<CartItem> items,
            long? patientId,
            long? rxId,
            string saleType,
            double paidCashEgp)
        {
            if (items == null || items.Count == 0)
                throw new InvalidOperationException("سلة المبيعات فارغة.");

            double totalEgp = 0;
            foreach (var it in items)
                totalEgp += it.LineTotalEgp;
            totalEgp = Math.Round(totalEgp, 2);

            double creditAdded = Math.Round(Math.Max(0, totalEgp - paidCashEgp), 2);
            if (creditAdded > 0 && !patientId.HasValue)
                throw new InvalidOperationException("يجب اختيار المريض لتسجيل مبلغ آجل.");

            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                long saleId;
                using (var scmd = conn.CreateCommand())
                {
                    scmd.Transaction = tx;
                    scmd.CommandText = @"
                        INSERT INTO sales (patient_id, rx_id, sale_type, total_egp, paid_cash_egp, credit_added_egp)
                        VALUES (@pid, @rxId, @type, @total, @cash, @credit);
                        SELECT last_insert_rowid();";
                    scmd.Parameters.AddWithValue("@pid", (object)patientId ?? DBNull.Value);
                    scmd.Parameters.AddWithValue("@rxId", (object)rxId ?? DBNull.Value);
                    scmd.Parameters.AddWithValue("@type", saleType);
                    scmd.Parameters.AddWithValue("@total", totalEgp);
                    scmd.Parameters.AddWithValue("@cash", Math.Round(paidCashEgp, 2));
                    scmd.Parameters.AddWithValue("@credit", creditAdded);
                    saleId = Convert.ToInt64(scmd.ExecuteScalar());
                }

                foreach (var item in items)
                {
                    int needed = item.BaseUnitsNeeded;
                    var allocations = new List<(long batchId, int take)>();

                    using (var bcmd = conn.CreateCommand())
                    {
                        bcmd.Transaction = tx;
                        bcmd.CommandText = @"
                            SELECT batch_id, qty_base_units
                            FROM batches
                            WHERE drug_id = @drugId
                              AND qty_base_units > 0
                              AND expiry_date >= date('now', 'localtime')
                            ORDER BY expiry_date ASC;";
                        bcmd.Parameters.AddWithValue("@drugId", item.Drug.Id);

                        int remaining = needed;
                        using (var r = bcmd.ExecuteReader())
                        {
                            while (r.Read() && remaining > 0)
                            {
                                long bid = r.GetInt64(0);
                                int avail = r.GetInt32(1);
                                int take = Math.Min(avail, remaining);
                                allocations.Add((bid, take));
                                remaining -= take;
                            }
                        }

                        if (remaining > 0 && allocations.Count > 0)
                        {
                            throw new InvalidOperationException(
                                $"الرصيد الصالح غير كافٍ للصنف: {item.Drug.DisplayName} (المطلوب: {needed} وحدة).");
                        }
                    }

                    int actuallyDeducted = 0;
                    foreach (var alloc in allocations)
                    {
                        actuallyDeducted += alloc.take;
                        using (var upd = conn.CreateCommand())
                        {
                            upd.Transaction = tx;
                            upd.CommandText = @"
                                UPDATE batches
                                SET qty_base_units = qty_base_units - @take
                                WHERE batch_id = @bid;";
                            upd.Parameters.AddWithValue("@take", alloc.take);
                            upd.Parameters.AddWithValue("@bid", alloc.batchId);
                            upd.ExecuteNonQuery();
                        }
                    }

                    long? primaryBatchId = allocations.Count > 0 ? allocations[0].batchId : (long?)null;
                    using (var icmd = conn.CreateCommand())
                    {
                        icmd.Transaction = tx;
                        icmd.CommandText = @"
                            INSERT INTO sale_items
                                (sale_id, drug_id, batch_id, sell_mode, qty_sold, base_units_deducted, unit_price_egp, line_total_egp)
                            VALUES
                                (@saleId, @drugId, @batchId, @mode, @qty, @deducted, @uPrice, @lineTotal);";
                        icmd.Parameters.AddWithValue("@saleId", saleId);
                        icmd.Parameters.AddWithValue("@drugId", item.Drug.Id);
                        icmd.Parameters.AddWithValue("@batchId", (object)primaryBatchId ?? DBNull.Value);
                        icmd.Parameters.AddWithValue("@mode", item.SellMode);
                        icmd.Parameters.AddWithValue("@qty", item.QtySold);
                        icmd.Parameters.AddWithValue("@deducted", actuallyDeducted);
                        icmd.Parameters.AddWithValue("@uPrice", item.UnitPriceEgp);
                        icmd.Parameters.AddWithValue("@lineTotal", item.LineTotalEgp);
                        icmd.ExecuteNonQuery();
                    }

                    if (actuallyDeducted == 0)
                    {
                        using (var acmd = conn.CreateCommand())
                        {
                            acmd.Transaction = tx;
                            acmd.CommandText = @"
                                INSERT INTO audit_logs (action_type, entity_name, entity_id, details)
                                VALUES ('ZERO_STOCK_SALE', 'sales', @sid, @det);";
                            acmd.Parameters.AddWithValue("@sid", saleId);
                            acmd.Parameters.AddWithValue("@det", $"بيع بدون رصيد للصنف #{item.Drug.Id} ({item.Drug.DisplayName})");
                            acmd.ExecuteNonQuery();
                        }
                    }
                }

                if (creditAdded > 0 && patientId.HasValue)
                {
                    using (var pcmd = conn.CreateCommand())
                    {
                        pcmd.Transaction = tx;
                        pcmd.CommandText = @"
                            UPDATE patients
                            SET credit_balance_egp = ROUND(credit_balance_egp + @credit, 2)
                            WHERE patient_id = @pid;";
                        pcmd.Parameters.AddWithValue("@credit", creditAdded);
                        pcmd.Parameters.AddWithValue("@pid", patientId.Value);
                        pcmd.ExecuteNonQuery();
                    }
                }

                tx.Commit();
                return saleId;
            }
        }

        public SaleSummary GetSaleById(long saleId)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT s.sale_id, s.patient_id, COALESCE(p.full_name, 'عميل نقدي'),
                           s.sale_type, s.total_egp, s.paid_cash_egp, s.credit_added_egp, s.created_at
                    FROM sales s
                    LEFT JOIN patients p ON p.patient_id = s.patient_id
                    WHERE s.sale_id = @id;";
                cmd.Parameters.AddWithValue("@id", saleId);
                using (var r = cmd.ExecuteReader())
                {
                    if (r.Read())
                    {
                        return new SaleSummary
                        {
                            SaleId = r.GetInt64(0),
                            PatientId = r.IsDBNull(1) ? (long?)null : r.GetInt64(1),
                            PatientName = r.GetString(2),
                            SaleType = r.GetString(3),
                            TotalEgp = r.GetDouble(4),
                            PaidCashEgp = r.GetDouble(5),
                            CreditAddedEgp = r.GetDouble(6),
                            CreatedAt = r.GetString(7)
                        };
                    }
                }
            }
            return null;
        }

        public List<SaleItemDetail> GetSaleItems(long saleId)
        {
            var list = new List<SaleItemDetail>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT si.sale_item_id, si.sale_id, si.drug_id,
                           COALESCE(NULLIF(d.trade_name_ar, ''), d.trade_name_en),
                           si.batch_id, si.sell_mode, si.qty_sold, si.base_units_deducted,
                           si.unit_price_egp, si.line_total_egp
                    FROM sale_items si
                    JOIN drugs d ON d.id = si.drug_id
                    WHERE si.sale_id = @saleId;";
                cmd.Parameters.AddWithValue("@saleId", saleId);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new SaleItemDetail
                        {
                            SaleItemId = r.GetInt64(0),
                            SaleId = r.GetInt64(1),
                            DrugId = r.GetInt64(2),
                            DrugName = r.GetString(3),
                            BatchId = r.IsDBNull(4) ? (long?)null : r.GetInt64(4),
                            SellMode = r.GetString(5),
                            QtySold = r.GetInt32(6),
                            BaseUnitsDeducted = r.GetInt32(7),
                            UnitPriceEgp = r.GetDouble(8),
                            LineTotalEgp = r.GetDouble(9)
                        });
                    }
                }
            }
            return list;
        }

        public long ReturnSaleItem(long originalSaleId, SaleItemDetail item)
        {
            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                long returnSaleId;
                using (var scmd = conn.CreateCommand())
                {
                    scmd.Transaction = tx;
                    scmd.CommandText = @"
                        INSERT INTO sales (sale_type, total_egp, paid_cash_egp, credit_added_egp)
                        VALUES ('RETURN', @total, @total, 0);
                        SELECT last_insert_rowid();";
                    scmd.Parameters.AddWithValue("@total", item.LineTotalEgp);
                    returnSaleId = Convert.ToInt64(scmd.ExecuteScalar());
                }

                if (item.BatchId.HasValue)
                {
                    using (var bcmd = conn.CreateCommand())
                    {
                        bcmd.Transaction = tx;
                        bcmd.CommandText = @"
                            UPDATE batches
                            SET qty_base_units = qty_base_units + @units
                            WHERE batch_id = @bid;";
                        bcmd.Parameters.AddWithValue("@units", item.BaseUnitsDeducted);
                        bcmd.Parameters.AddWithValue("@bid", item.BatchId.Value);
                        bcmd.ExecuteNonQuery();
                    }
                }

                using (var audit = conn.CreateCommand())
                {
                    audit.Transaction = tx;
                    audit.CommandText = @"
                        INSERT INTO audit_logs (action_type, entity_name, entity_id, details)
                        VALUES ('RETURN', 'sales', @origId, @details);";
                    audit.Parameters.AddWithValue("@origId", originalSaleId);
                    audit.Parameters.AddWithValue("@details", $"Returned {item.DrugName} ({item.BaseUnitsDeducted} units), {item.LineTotalEgp:F2} EGP");
                    audit.ExecuteNonQuery();
                }

                tx.Commit();
                return returnSaleId;
            }
        }

        public ShiftSummary GetTodayShiftSummary()
        {
            var summary = new ShiftSummary();
            using (var conn = _factory.OpenConnection())
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT
                            COALESCE(SUM(CASE WHEN sale_type != 'RETURN' THEN paid_cash_egp ELSE 0 END), 0),
                            COALESCE(SUM(CASE WHEN sale_type != 'RETURN' THEN credit_added_egp ELSE 0 END), 0),
                            COALESCE(SUM(CASE WHEN sale_type = 'RETURN' THEN total_egp ELSE 0 END), 0),
                            COUNT(CASE WHEN sale_type != 'RETURN' THEN 1 END)
                        FROM sales
                        WHERE date(created_at) = date('now', 'localtime');";
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            summary.TotalCashSalesEgp = r.GetDouble(0);
                            summary.TotalCreditAddedEgp = r.GetDouble(1);
                            summary.TotalReturnsEgp = r.GetDouble(2);
                            summary.SalesCount = r.GetInt32(3);
                        }
                    }
                }

                using (var ccmd = conn.CreateCommand())
                {
                    ccmd.CommandText = @"
                        SELECT COALESCE(SUM(amount_egp), 0)
                        FROM credit_payments
                        WHERE date(paid_at) = date('now', 'localtime');";
                    summary.TotalCreditCollectionsEgp = Convert.ToDouble(ccmd.ExecuteScalar());
                }
            }
            return summary;
        }
    }
}
