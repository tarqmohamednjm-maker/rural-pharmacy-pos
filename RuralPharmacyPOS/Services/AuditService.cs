using System;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.Services
{
    public sealed class AuditService
    {
        private readonly DbConnectionFactory _factory;

        public AuditService(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public void Log(string actionType, string entityName, long? entityId, string details)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT INTO audit_logs (action_type, entity_name, entity_id, details)
                    VALUES (@type, @entity, @eid, @details);";
                cmd.Parameters.AddWithValue("@type", actionType);
                cmd.Parameters.AddWithValue("@entity", entityName);
                cmd.Parameters.AddWithValue("@eid", (object)entityId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@details", (object)details ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
        }
    }
}
