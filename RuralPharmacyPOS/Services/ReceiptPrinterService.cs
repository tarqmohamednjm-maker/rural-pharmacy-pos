using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Text;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.Services
{
    public sealed class ReceiptPrinterService
    {
        public string PharmacyName { get; set; } = "صيدلية دكتور سمير طنطاوي";

        public string BuildSaleReceiptText(
            long saleId,
            IReadOnlyList<CartItem> items,
            double totalEgp,
            double paidCashEgp,
            double creditAddedEgp,
            string patientName = null,
            IEnumerable<string> dosageStickers = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"        {PharmacyName}");
            sb.AppendLine("================================");
            sb.AppendLine($"فاتورة رقم: {saleId}");
            sb.AppendLine($"التاريخ: {DateTime.Now:yyyy-MM-dd HH:mm}");
            if (!string.IsNullOrWhiteSpace(patientName))
                sb.AppendLine($"المريض: {patientName}");
            sb.AppendLine("--------------------------------");

            foreach (var item in items)
            {
                string modeAr = item.SellMode == "STRIP" ? "شريط" : item.SellMode == "UNIT" ? "وحدة" : "علبة";
                sb.AppendLine($"{item.Drug.DisplayName}");
                sb.AppendLine($"  {item.QtySold} {modeAr} × {item.UnitPriceEgp:F2} = {item.LineTotalEgp:F2} ج.م");
            }

            sb.AppendLine("--------------------------------");
            sb.AppendLine($"الإجمالي: {totalEgp:F2} ج.م");
            sb.AppendLine($"المدفوع كاش: {paidCashEgp:F2} ج.م");
            if (creditAddedEgp > 0)
                sb.AppendLine($"المتبقي آجل: {creditAddedEgp:F2} ج.م");

            if (dosageStickers != null)
            {
                sb.AppendLine("================================");
                sb.AppendLine("ملصقات الجرعات:");
                foreach (var sticker in dosageStickers)
                    sb.AppendLine($"* {sticker}");
            }

            sb.AppendLine("================================");
            sb.AppendLine("   نتمنى لكم الشفاء العاجل");
            return sb.ToString();
        }

        public void PrintText(string content)
        {
            var pd = new PrintDocument();
            pd.PrintPage += (sender, e) =>
            {
                using (var font = new Font("Segoe UI", 10F, FontStyle.Regular))
                {
                    var fmt = new StringFormat(StringFormatFlags.DirectionRightToLeft);
                    e.Graphics.DrawString(content, font, Brushes.Black, e.MarginBounds, fmt);
                }
            };
            pd.Print();
        }
    }
}
