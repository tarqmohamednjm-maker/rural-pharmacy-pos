using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace RuralPharmacyPOS.Data
{
    public sealed class CustomFieldRepository
    {
        private readonly DbConnectionFactory _factory;

        public CustomFieldRepository(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public List<CustomFieldDef> GetFields(string entityType, bool visibleOnly = false)
        {
            var list = new List<CustomFieldDef>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT field_id, entity_type, field_label_ar, field_type, dropdown_options, is_visible, sort_order
                    FROM custom_fields
                    WHERE entity_type = @type " + (visibleOnly ? "AND is_visible = 1 " : "") + @"
                    ORDER BY sort_order ASC, field_id ASC;";
                cmd.Parameters.AddWithValue("@type", entityType);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new CustomFieldDef
                        {
                            FieldId = r.GetInt64(0),
                            EntityType = r.GetString(1),
                            FieldLabelAr = r.GetString(2),
                            FieldType = r.GetString(3),
                            DropdownOptions = r.IsDBNull(4) ? "" : r.GetString(4),
                            IsVisible = r.GetInt32(5) == 1,
                            SortOrder = r.GetInt32(6)
                        });
                    }
                }
            }
            return list;
        }

        public long AddField(CustomFieldDef def)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT INTO custom_fields (entity_type, field_label_ar, field_type, dropdown_options, is_visible, sort_order)
                    VALUES (@type, @label, @ftype, @opts, @vis, @ord);
                    SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@type", def.EntityType);
                cmd.Parameters.AddWithValue("@label", def.FieldLabelAr.Trim());
                cmd.Parameters.AddWithValue("@ftype", def.FieldType);
                cmd.Parameters.AddWithValue("@opts", (object)def.DropdownOptions ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@vis", def.IsVisible ? 1 : 0);
                cmd.Parameters.AddWithValue("@ord", def.SortOrder);
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }

        public void SetFieldVisibility(long fieldId, bool isVisible)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE custom_fields SET is_visible = @vis WHERE field_id = @id;";
                cmd.Parameters.AddWithValue("@vis", isVisible ? 1 : 0);
                cmd.Parameters.AddWithValue("@id", fieldId);
                cmd.ExecuteNonQuery();
            }
        }

        public Dictionary<long, string> GetValues(string entityType, long recordId)
        {
            var dict = new Dictionary<long, string>();
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT field_id, field_value
                    FROM custom_field_values
                    WHERE entity_type = @type AND record_id = @rid;";
                cmd.Parameters.AddWithValue("@type", entityType);
                cmd.Parameters.AddWithValue("@rid", recordId);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                        dict[r.GetInt64(0)] = r.IsDBNull(1) ? "" : r.GetString(1);
                }
            }
            return dict;
        }

        public void SaveValues(string entityType, long recordId, Dictionary<long, string> values)
        {
            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                SaveValuesInTx(conn, tx, entityType, recordId, values);
                tx.Commit();
            }
        }

        public static void SaveValuesInTx(
            SQLiteConnection conn,
            SQLiteTransaction tx,
            string entityType,
            long recordId,
            Dictionary<long, string> values)
        {
            foreach (var kv in values)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        INSERT INTO custom_field_values (entity_type, record_id, field_id, field_value)
                        VALUES (@type, @rid, @fid, @val)
                        ON CONFLICT(entity_type, record_id, field_id)
                        DO UPDATE SET field_value = excluded.field_value;";
                    cmd.Parameters.AddWithValue("@type", entityType);
                    cmd.Parameters.AddWithValue("@rid", recordId);
                    cmd.Parameters.AddWithValue("@fid", kv.Key);
                    cmd.Parameters.AddWithValue("@val", (object)kv.Value ?? "");
                    cmd.ExecuteNonQuery();
                }
            }
        }
    }
}
