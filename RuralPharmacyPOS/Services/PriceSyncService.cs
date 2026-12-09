using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.Services
{
    public class PriceUpdateRecord
    {
        public string Barcode { get; set; }
        public string TradeNameEn { get; set; }
        public double NewPriceEgp { get; set; }
    }

    public class PriceSyncResult
    {
        public int UpdatedCount { get; set; }
        public int UnchangedCount { get; set; }
        public string SummaryArabic => $"تم تحديث سعر {UpdatedCount} صنف — لم يتغير {UnchangedCount} صنف";
    }

    public interface IPriceSourceAdapter
    {
        Task<List<PriceUpdateRecord>> FetchUpdatesAsync(string queryOrPath);
    }

    public sealed class EgDrugsApiProvider : IPriceSourceAdapter
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        public async Task<List<PriceUpdateRecord>> FetchUpdatesAsync(string query)
        {
            var list = new List<PriceUpdateRecord>();
            string url = $"https://eg-drugs-api.mahmoudfalous.workers.dev/v1/search?q={Uri.EscapeDataString(query ?? "")}";
            string json = await Http.GetStringAsync(url);
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var root = serializer.Deserialize<Dictionary<string, object>>(json);

            object dataObj = null;
            if (root != null && (root.TryGetValue("data", out dataObj) || root.TryGetValue("results", out dataObj)))
            {
                if (dataObj is object[] arr)
                {
                    foreach (var item in arr)
                    {
                        if (item is Dictionary<string, object> dict)
                        {
                            string name = dict.ContainsKey("name") ? Convert.ToString(dict["name"]) : "";
                            string bc = dict.ContainsKey("barcode") ? Convert.ToString(dict["barcode"]) : "";
                            double price = 0;
                            if (dict.ContainsKey("price"))
                                double.TryParse(Convert.ToString(dict["price"]), NumberStyles.Any, CultureInfo.InvariantCulture, out price);
                            if (price > 0)
                                list.Add(new PriceUpdateRecord { Barcode = bc, TradeNameEn = name, NewPriceEgp = price });
                        }
                    }
                }
            }
            return list;
        }
    }

    public sealed class PriceSyncService
    {
        private readonly DbConnectionFactory _factory;

        public PriceSyncService(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public List<PriceUpdateRecord> ParseFile(string filePath)
        {
            string ext = Path.GetExtension(filePath)?.ToLowerInvariant();
            if (ext == ".json")
                return ParseJson(filePath);
            return ParseCsv(filePath);
        }

        private static List<PriceUpdateRecord> ParseJson(string filePath)
        {
            var list = new List<PriceUpdateRecord>();
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var arr = serializer.Deserialize<List<Dictionary<string, object>>>(json);
            if (arr == null) return list;

            foreach (var d in arr)
            {
                string bc = d.ContainsKey("barcode") ? Convert.ToString(d["barcode"]) : null;
                string name = d.ContainsKey("name") ? Convert.ToString(d["name"])
                    : (d.ContainsKey("commercial_name_en") ? Convert.ToString(d["commercial_name_en"]) : null);
                string pStr = d.ContainsKey("price") ? Convert.ToString(d["price"])
                    : (d.ContainsKey("price_egp") ? Convert.ToString(d["price_egp"]) : "0");

                if (double.TryParse(pStr, NumberStyles.Any, CultureInfo.InvariantCulture, out double price) && price > 0)
                    list.Add(new PriceUpdateRecord { Barcode = bc, TradeNameEn = name, NewPriceEgp = price });
            }
            return list;
        }

        private static List<PriceUpdateRecord> ParseCsv(string filePath)
        {
            var list = new List<PriceUpdateRecord>();
            using (var reader = new StreamReader(filePath, Encoding.UTF8, true))
            {
                string headerLine = reader.ReadLine();
                if (string.IsNullOrEmpty(headerLine)) return list;

                var headers = SplitCsvLine(headerLine);
                int idxBarcode = FindCol(headers, "barcode");
                int idxName = FindCol(headers, "name", "commercial_name_en", "trade_name_en");
                int idxPrice = FindCol(headers, "price", "price_egp");
                if (idxPrice < 0) return list;

                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var cols = SplitCsvLine(line);
                    if (idxPrice >= cols.Count) continue;

                    if (double.TryParse(cols[idxPrice].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double price) && price > 0)
                    {
                        string bc = (idxBarcode >= 0 && idxBarcode < cols.Count) ? cols[idxBarcode].Trim() : null;
                        string name = (idxName >= 0 && idxName < cols.Count) ? cols[idxName].Trim() : null;
                        list.Add(new PriceUpdateRecord { Barcode = bc, TradeNameEn = name, NewPriceEgp = price });
                    }
                }
            }
            return list;
        }

        private static int FindCol(List<string> headers, params string[] candidates)
        {
            for (int i = 0; i < headers.Count; i++)
            {
                string h = headers[i].Trim().Trim('"').ToLowerInvariant();
                foreach (var c in candidates)
                    if (h == c) return i;
            }
            return -1;
        }

        private static List<string> SplitCsvLine(string line)
        {
            var cols = new List<string>();
            var sb = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                }
                else if (ch == ',' && !inQuotes)
                {
                    cols.Add(sb.ToString());
                    sb.Clear();
                }
                else
                {
                    sb.Append(ch);
                }
            }
            cols.Add(sb.ToString());
            return cols;
        }

        public PriceSyncResult ApplyUpdates(IReadOnlyList<PriceUpdateRecord> records)
        {
            var result = new PriceSyncResult();
            if (records == null || records.Count == 0) return result;

            using (var conn = _factory.OpenConnection())
            using (var tx = conn.BeginTransaction())
            {
                using (var byBarcode = conn.CreateCommand())
                using (var byName = conn.CreateCommand())
                {
                    byBarcode.Transaction = tx;
                    byBarcode.CommandText = @"
                        UPDATE drugs
                        SET old_price_egp = price_egp,
                            price_egp = @newPrice,
                            updated_at = datetime('now', 'localtime')
                        WHERE barcode = @barcode AND ABS(price_egp - @newPrice) > 0.01;";
                    var pBcPrice = byBarcode.Parameters.Add("@newPrice", System.Data.DbType.Double);
                    var pBcCode = byBarcode.Parameters.Add("@barcode", System.Data.DbType.String);
                    byBarcode.Prepare();

                    byName.Transaction = tx;
                    byName.CommandText = @"
                        UPDATE drugs
                        SET old_price_egp = price_egp,
                            price_egp = @newPrice,
                            updated_at = datetime('now', 'localtime')
                        WHERE LOWER(trade_name_en) = LOWER(@name) AND ABS(price_egp - @newPrice) > 0.01;";
                    var pNmPrice = byName.Parameters.Add("@newPrice", System.Data.DbType.Double);
                    var pNmName = byName.Parameters.Add("@name", System.Data.DbType.String);
                    byName.Prepare();

                    foreach (var rec in records)
                    {
                        int affected = 0;
                        if (!string.IsNullOrWhiteSpace(rec.Barcode))
                        {
                            pBcPrice.Value = rec.NewPriceEgp;
                            pBcCode.Value = rec.Barcode.Trim();
                            affected = byBarcode.ExecuteNonQuery();
                        }

                        if (affected == 0 && !string.IsNullOrWhiteSpace(rec.TradeNameEn))
                        {
                            pNmPrice.Value = rec.NewPriceEgp;
                            pNmName.Value = rec.TradeNameEn.Trim();
                            affected = byName.ExecuteNonQuery();
                        }

                        if (affected > 0)
                            result.UpdatedCount += affected;
                        else
                            result.UnchangedCount++;
                    }
                }

                tx.Commit();
            }

            return result;
        }
    }
}
