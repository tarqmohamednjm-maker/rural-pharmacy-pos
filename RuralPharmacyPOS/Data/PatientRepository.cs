using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace RuralPharmacyPOS.Data
{
    public sealed class PatientRepository
    {
        private readonly DbConnectionFactory _factory;

        public PatientRepository(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public List<PatientInfo> Search(string query, int limit = 50)
        {
            var list = new List<PatientInfo>();
            string raw = (query ?? string.Empty).Trim();
            string norm = ArabicTextNormalizer.Normalize(raw);
            long numericId = long.TryParse(ArabicTextNormalizer.NormalizeDigits(raw), out long parsedId) && parsedId > 0 ? parsedId : -1;

            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT DISTINCT p.patient_id, p.full_name, p.nickname, p.age, p.gender,
                           p.notes, p.credit_balance_egp,
                           COALESCE(GROUP_CONCAT(pp.phone_number || COALESCE(' (' || pp.owner_label || ')', ''), ' | '), '') AS phones
                    FROM patients p
                    LEFT JOIN patient_phones pp ON pp.patient_id = p.patient_id
                    WHERE (@q = '' OR (@pid > 0 AND p.patient_id = @pid) OR p.full_name_norm LIKE @likeQ OR p.nickname LIKE @likeQ OR pp.phone_number LIKE @likeRaw)
                    GROUP BY p.patient_id
                    ORDER BY (@pid > 0 AND p.patient_id = @pid) DESC, p.full_name ASC
                    LIMIT @limit;";
                cmd.Parameters.AddWithValue("@q", norm);
                cmd.Parameters.AddWithValue("@pid", numericId);
                cmd.Parameters.AddWithValue("@likeQ", "%" + norm + "%");
                cmd.Parameters.AddWithValue("@likeRaw", "%" + ArabicTextNormalizer.NormalizeDigits(raw) + "%");
                cmd.Parameters.AddWithValue("@limit", limit);
                cmd.Prepare();

                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new PatientInfo
                        {
                            PatientId = r.GetInt64(0),
                            FullName = r.GetString(1),
                            Nickname = r.IsDBNull(2) ? "" : r.GetString(2),
                            Age = r.IsDBNull(3) ? (int?)null : r.GetInt32(3),
                            Gender = r.IsDBNull(4) ? "" : r.GetString(4),
                            Notes = r.IsDBNull(5) ? "" : r.GetString(5),
                            CreditBalanceEgp = r.GetDouble(6),
                            PhonesSummary = r.IsDBNull(7) ? "" : r.GetString(7)
                        });
                    }
                }
            }
            return list;
        }

        public PatientInfo GetById(long patientId)
        {
            using (var conn = _factory.OpenConnection())
            {
                PatientInfo p = null;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT patient_id, full_name, nickname, age, gender, notes, credit_balance_egp
                        FROM patients WHERE patient_id = @id;";
                    cmd.Parameters.AddWithValue("@id", patientId);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            p = new PatientInfo
                            {
                                PatientId = r.GetInt64(0),
                                FullName = r.GetString(1),
                                Nickname = r.IsDBNull(2) ? "" : r.GetString(2),
                                Age = r.IsDBNull(3) ? (int?)null : r.GetInt32(3),
                                Gender = r.IsDBNull(4) ? "" : r.GetString(4),
                                Notes = r.IsDBNull(5) ? "" : r.GetString(5),
                                CreditBalanceEgp = r.GetDouble(6)
                            };
                        }
                    }
                }

                if (p == null) return null;

                using (var pCmd = conn.CreateCommand())
                {
                    pCmd.CommandText = "SELECT phone_id, patient_id, phone_number, owner_label FROM patient_phones WHERE patient_id = @id ORDER BY phone_id;";
                    pCmd.Parameters.AddWithValue("@id", patientId);
                    using (var r = pCmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            p.Phones.Add(new PatientPhone
                            {
                                PhoneId = r.GetInt64(0),
                                PatientId = r.GetInt64(1),
                                PhoneNumber = r.GetString(2),
                                OwnerLabel = r.IsDBNull(3) ? "" : r.GetString(3)
                            });
                        }
                    }
                }
                return p;
            }
        }

        public long SavePatient(PatientInfo patient, Dictionary<long, string> customFieldValues = null)
        {
            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                long id = patient.PatientId;
                string norm = ArabicTextNormalizer.Normalize(patient.FullName);

                if (id == 0)
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = @"
                            INSERT INTO patients (full_name, full_name_norm, nickname, age, gender, notes, credit_balance_egp)
                            VALUES (@name, @norm, @nick, @age, @gender, @notes, @credit);
                            SELECT last_insert_rowid();";
                        cmd.Parameters.AddWithValue("@name", patient.FullName.Trim());
                        cmd.Parameters.AddWithValue("@norm", norm);
                        cmd.Parameters.AddWithValue("@nick", (object)patient.Nickname ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@age", (object)patient.Age ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@gender", (object)patient.Gender ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@notes", (object)patient.Notes ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@credit", patient.CreditBalanceEgp);
                        id = Convert.ToInt64(cmd.ExecuteScalar());
                    }
                }
                else
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = @"
                            UPDATE patients
                            SET full_name = @name, full_name_norm = @norm, nickname = @nick,
                                age = @age, gender = @gender, notes = @notes, credit_balance_egp = @credit
                            WHERE patient_id = @id;";
                        cmd.Parameters.AddWithValue("@name", patient.FullName.Trim());
                        cmd.Parameters.AddWithValue("@norm", norm);
                        cmd.Parameters.AddWithValue("@nick", (object)patient.Nickname ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@age", (object)patient.Age ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@gender", (object)patient.Gender ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@notes", (object)patient.Notes ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@credit", patient.CreditBalanceEgp);
                        cmd.Parameters.AddWithValue("@id", id);
                        cmd.ExecuteNonQuery();
                    }
                }

                using (var delPhones = conn.CreateCommand())
                {
                    delPhones.Transaction = tx;
                    delPhones.CommandText = "DELETE FROM patient_phones WHERE patient_id = @id;";
                    delPhones.Parameters.AddWithValue("@id", id);
                    delPhones.ExecuteNonQuery();
                }

                foreach (var ph in patient.Phones)
                {
                    if (string.IsNullOrWhiteSpace(ph.PhoneNumber)) continue;
                    using (var insPh = conn.CreateCommand())
                    {
                        insPh.Transaction = tx;
                        insPh.CommandText = @"
                            INSERT INTO patient_phones (patient_id, phone_number, owner_label)
                            VALUES (@pid, @num, @lbl);";
                        insPh.Parameters.AddWithValue("@pid", id);
                        insPh.Parameters.AddWithValue("@num", ph.PhoneNumber.Trim());
                        insPh.Parameters.AddWithValue("@lbl", (object)ph.OwnerLabel ?? DBNull.Value);
                        insPh.ExecuteNonQuery();
                    }
                }

                if (customFieldValues != null && customFieldValues.Count > 0)
                {
                    CustomFieldRepository.SaveValuesInTx(conn, tx, "PATIENT", id, customFieldValues);
                }

                tx.Commit();
                return id;
            }
        }

        public List<PatientInfo> GetDebtors()
        {
            var list = new List<PatientInfo>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT p.patient_id, p.full_name, p.nickname, p.credit_balance_egp,
                           COALESCE(GROUP_CONCAT(pp.phone_number, ' | '), '') AS phones
                    FROM patients p
                    LEFT JOIN patient_phones pp ON pp.patient_id = p.patient_id
                    WHERE p.credit_balance_egp > 0.01
                    GROUP BY p.patient_id
                    ORDER BY p.credit_balance_egp DESC;";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new PatientInfo
                        {
                            PatientId = r.GetInt64(0),
                            FullName = r.GetString(1),
                            Nickname = r.IsDBNull(2) ? "" : r.GetString(2),
                            CreditBalanceEgp = r.GetDouble(3),
                            PhonesSummary = r.IsDBNull(4) ? "" : r.GetString(4)
                        });
                    }
                }
            }
            return list;
        }

        public void CollectCreditPayment(long patientId, double amountEgp, string notes = null)
        {
            if (amountEgp <= 0)
                throw new ArgumentException("المبلغ المحصل يجب أن يكون أكبر من صفر.");

            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        UPDATE patients
                        SET credit_balance_egp = MAX(0, ROUND(credit_balance_egp - @amt, 2))
                        WHERE patient_id = @pid;";
                    cmd.Parameters.AddWithValue("@amt", amountEgp);
                    cmd.Parameters.AddWithValue("@pid", patientId);
                    cmd.ExecuteNonQuery();
                }

                using (var pay = conn.CreateCommand())
                {
                    pay.Transaction = tx;
                    pay.CommandText = @"
                        INSERT INTO credit_payments (patient_id, amount_egp, notes)
                        VALUES (@pid, @amt, @notes);";
                    pay.Parameters.AddWithValue("@pid", patientId);
                    pay.Parameters.AddWithValue("@amt", amountEgp);
                    pay.Parameters.AddWithValue("@notes", (object)notes ?? DBNull.Value);
                    pay.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }
    }
}
