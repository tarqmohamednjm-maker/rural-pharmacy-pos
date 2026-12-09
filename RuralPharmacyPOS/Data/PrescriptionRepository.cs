using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace RuralPharmacyPOS.Data
{
    public sealed class PrescriptionRepository
    {
        private readonly DbConnectionFactory _factory;

        public PrescriptionRepository(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public long SavePrescription(PrescriptionRecord rx, Dictionary<long, string> customFieldValues = null)
        {
            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                long rxId;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        INSERT INTO prescriptions (patient_id, doctor_name, diagnosis_note, is_chronic)
                        VALUES (@pid, @doc, @diag, @chronic);
                        SELECT last_insert_rowid();";
                    cmd.Parameters.AddWithValue("@pid", rx.PatientId);
                    cmd.Parameters.AddWithValue("@doc", (object)rx.DoctorName ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@diag", (object)rx.DiagnosisNote ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@chronic", rx.IsChronic ? 1 : 0);
                    rxId = Convert.ToInt64(cmd.ExecuteScalar());
                }

                foreach (var item in rx.Items)
                {
                    using (var icmd = conn.CreateCommand())
                    {
                        icmd.Transaction = tx;
                        icmd.CommandText = @"
                            INSERT INTO prescription_items (rx_id, drug_id, dose_frequency, meal_timing, duration_days)
                            VALUES (@rxId, @drugId, @freq, @meal, @days);";
                        icmd.Parameters.AddWithValue("@rxId", rxId);
                        icmd.Parameters.AddWithValue("@drugId", item.DrugId);
                        icmd.Parameters.AddWithValue("@freq", (object)item.DoseFrequency ?? DBNull.Value);
                        icmd.Parameters.AddWithValue("@meal", (object)item.MealTiming ?? DBNull.Value);
                        icmd.Parameters.AddWithValue("@days", item.DurationDays);
                        icmd.ExecuteNonQuery();
                    }
                }

                if (customFieldValues != null && customFieldValues.Count > 0)
                {
                    CustomFieldRepository.SaveValuesInTx(conn, tx, "PRESCRIPTION", rxId, customFieldValues);
                }

                tx.Commit();
                return rxId;
            }
        }

        public List<PrescriptionRecord> GetForPatient(long patientId)
        {
            var records = new List<PrescriptionRecord>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"SELECT rx_id, patient_id, doctor_name, visit_date, diagnosis_note, is_chronic
                    FROM prescriptions WHERE patient_id = @pid ORDER BY visit_date DESC, rx_id DESC;";
                cmd.Parameters.AddWithValue("@pid", patientId);
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                        records.Add(new PrescriptionRecord
                        {
                            RxId = r.GetInt64(0), PatientId = r.GetInt64(1),
                            DoctorName = r.IsDBNull(2) ? "" : r.GetString(2),
                            VisitDate = r.GetString(3), DiagnosisNote = r.IsDBNull(4) ? "" : r.GetString(4),
                            IsChronic = r.GetInt32(5) == 1
                        });
                foreach (var record in records)
                    record.Items = GetItems(conn, record.RxId);
            }
            return records;
        }

        public PrescriptionRecord GetById(long rxId)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"SELECT rx_id, patient_id, doctor_name, visit_date, diagnosis_note, is_chronic
                    FROM prescriptions WHERE rx_id = @id;";
                cmd.Parameters.AddWithValue("@id", rxId);
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    var record = new PrescriptionRecord
                    {
                        RxId = r.GetInt64(0), PatientId = r.GetInt64(1),
                        DoctorName = r.IsDBNull(2) ? "" : r.GetString(2),
                        VisitDate = r.GetString(3), DiagnosisNote = r.IsDBNull(4) ? "" : r.GetString(4),
                        IsChronic = r.GetInt32(5) == 1
                    };
                    r.Close();
                    record.Items = GetItems(conn, record.RxId);
                    return record;
                }
            }
        }

        public void UpdatePrescription(PrescriptionRecord rx, Dictionary<long, string> customFieldValues = null)
        {
            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"UPDATE prescriptions SET doctor_name = @doc, diagnosis_note = @diag, is_chronic = @chronic
                        WHERE rx_id = @id AND patient_id = @pid;";
                    cmd.Parameters.AddWithValue("@doc", (object)rx.DoctorName ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@diag", (object)rx.DiagnosisNote ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@chronic", rx.IsChronic ? 1 : 0);
                    cmd.Parameters.AddWithValue("@id", rx.RxId);
                    cmd.Parameters.AddWithValue("@pid", rx.PatientId);
                    if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("تعذر العثور على الروشتة المطلوب تعديلها.");
                }
                using (var del = conn.CreateCommand())
                {
                    del.Transaction = tx;
                    del.CommandText = "DELETE FROM prescription_items WHERE rx_id = @id;";
                    del.Parameters.AddWithValue("@id", rx.RxId);
                    del.ExecuteNonQuery();
                }
                InsertItems(conn, tx, rx.RxId, rx.Items);
                if (customFieldValues != null && customFieldValues.Count > 0)
                    CustomFieldRepository.SaveValuesInTx(conn, tx, "PRESCRIPTION", rx.RxId, customFieldValues);
                tx.Commit();
            }
        }

        private static void InsertItems(SQLiteConnection conn, SQLiteTransaction tx, long rxId, IEnumerable<PrescriptionItemInput> items)
        {
            foreach (var item in items)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"INSERT INTO prescription_items (rx_id, drug_id, dose_frequency, meal_timing, duration_days)
                        VALUES (@rxId, @drugId, @freq, @meal, @days);";
                    cmd.Parameters.AddWithValue("@rxId", rxId);
                    cmd.Parameters.AddWithValue("@drugId", item.DrugId);
                    cmd.Parameters.AddWithValue("@freq", (object)item.DoseFrequency ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@meal", (object)item.MealTiming ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@days", item.DurationDays);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static List<PrescriptionItemInput> GetItems(SQLiteConnection conn, long rxId)
        {
            var items = new List<PrescriptionItemInput>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"SELECT pi.drug_id, d.trade_name_en, d.trade_name_ar, pi.dose_frequency,
                    pi.meal_timing, pi.duration_days, COALESCE(SUM(b.qty_base_units), 0)
                    FROM prescription_items pi JOIN drugs d ON d.id = pi.drug_id
                    LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                    WHERE pi.rx_id = @id GROUP BY pi.rx_item_id;";
                cmd.Parameters.AddWithValue("@id", rxId);
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) items.Add(new PrescriptionItemInput
                    {
                        DrugId = r.GetInt64(0), TradeNameEn = r.GetString(1),
                        TradeNameAr = r.IsDBNull(2) ? "" : r.GetString(2),
                        DoseFrequency = r.IsDBNull(3) ? "" : r.GetString(3),
                        MealTiming = r.IsDBNull(4) ? "" : r.GetString(4),
                        DurationDays = r.IsDBNull(5) ? 0 : r.GetInt32(5),
                        AvailableStockUnits = r.GetInt32(6)
                    });
            }
            return items;
        }

        public PrescriptionRecord GetLatestForPatient(long patientId)
        {
            using (var conn = _factory.OpenConnection())
            {
                PrescriptionRecord rx = null;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT rx_id, patient_id, doctor_name, visit_date, diagnosis_note, is_chronic
                        FROM prescriptions
                        WHERE patient_id = @pid
                        ORDER BY is_chronic DESC, visit_date DESC, rx_id DESC
                        LIMIT 1;";
                    cmd.Parameters.AddWithValue("@pid", patientId);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            rx = new PrescriptionRecord
                            {
                                RxId = r.GetInt64(0),
                                PatientId = r.GetInt64(1),
                                DoctorName = r.IsDBNull(2) ? "" : r.GetString(2),
                                VisitDate = r.GetString(3),
                                DiagnosisNote = r.IsDBNull(4) ? "" : r.GetString(4),
                                IsChronic = r.GetInt32(5) == 1
                            };
                        }
                    }
                }

                if (rx != null)
                {
                    using (var icmd = conn.CreateCommand())
                    {
                        icmd.CommandText = @"
                            SELECT pi.drug_id, d.trade_name_en, d.trade_name_ar,
                                   pi.dose_frequency, pi.meal_timing, pi.duration_days,
                                   COALESCE(SUM(b.qty_base_units), 0) AS stock_units
                            FROM prescription_items pi
                            JOIN drugs d ON d.id = pi.drug_id
                            LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                            WHERE pi.rx_id = @rxId
                            GROUP BY pi.rx_item_id;";
                        icmd.Parameters.AddWithValue("@rxId", rx.RxId);
                        using (var r = icmd.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                rx.Items.Add(new PrescriptionItemInput
                                {
                                    DrugId = r.GetInt64(0),
                                    TradeNameEn = r.GetString(1),
                                    TradeNameAr = r.IsDBNull(2) ? "" : r.GetString(2),
                                    DoseFrequency = r.IsDBNull(3) ? "" : r.GetString(3),
                                    MealTiming = r.IsDBNull(4) ? "" : r.GetString(4),
                                    DurationDays = r.IsDBNull(5) ? 0 : r.GetInt32(5),
                                    AvailableStockUnits = r.GetInt32(6)
                                });
                            }
                        }
                    }
                    return rx;
                }

                // Fallback: if no prescription exists, pull items from the patient's latest sale
                using (var scmd = conn.CreateCommand())
                {
                    scmd.CommandText = @"
                        SELECT s.sale_id, s.created_at
                        FROM sales s
                        WHERE s.patient_id = @pid AND s.sale_type != 'RETURN'
                        ORDER BY s.sale_id DESC
                        LIMIT 1;";
                    scmd.Parameters.AddWithValue("@pid", patientId);
                    using (var sr = scmd.ExecuteReader())
                    {
                        if (!sr.Read()) return null;
                        long lastSaleId = sr.GetInt64(0);
                        rx = new PrescriptionRecord
                        {
                            PatientId = patientId,
                            VisitDate = sr.GetString(1),
                            DiagnosisNote = "تكرار آخر فاتورة"
                        };

                        using (var sicmd = conn.CreateCommand())
                        {
                            sicmd.CommandText = @"
                                SELECT si.drug_id, d.trade_name_en, d.trade_name_ar,
                                       COALESCE(SUM(b.qty_base_units), 0) AS stock_units
                                FROM sale_items si
                                JOIN drugs d ON d.id = si.drug_id
                                LEFT JOIN batches b ON b.drug_id = d.id AND b.qty_base_units > 0
                                WHERE si.sale_id = @saleId
                                GROUP BY si.drug_id;";
                            sicmd.Parameters.AddWithValue("@saleId", lastSaleId);
                            using (var ir = sicmd.ExecuteReader())
                            {
                                while (ir.Read())
                                {
                                    rx.Items.Add(new PrescriptionItemInput
                                    {
                                        DrugId = ir.GetInt64(0),
                                        TradeNameEn = ir.GetString(1),
                                        TradeNameAr = ir.IsDBNull(2) ? "" : ir.GetString(2),
                                        DoseFrequency = "1x1",
                                        MealTiming = "بعد الأكل",
                                        DurationDays = 7,
                                        AvailableStockUnits = ir.GetInt32(3)
                                    });
                                }
                            }
                        }
                        return rx;
                    }
                }
            }
        }
    }
}
