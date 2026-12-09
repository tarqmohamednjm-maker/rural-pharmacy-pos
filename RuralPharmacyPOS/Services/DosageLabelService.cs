using System.Text;

namespace RuralPharmacyPOS.Services
{
    public sealed class DosageLabelService
    {
        public string PharmacyName { get; set; } = "صيدلية دكتور سمير طنطاوي";

        public string FormatVisualSticker(string drugName, string doseFrequency, string mealTiming, int durationDays)
        {
            var sb = new StringBuilder();
            sb.Append(PharmacyName).AppendLine();
            sb.Append(drugName);
            sb.Append(" — ");

            switch ((doseFrequency ?? "").Trim())
            {
                case "1x3":
                    sb.Append("قرص واحد ☀️ صباحاً و 🕛 ظهراً و 🌙 مساءً");
                    break;
                case "1x2":
                    sb.Append("قرص واحد ☀️ صباحاً و 🌙 مساءً");
                    break;
                case "1x1":
                    sb.Append("قرص واحد ☀️ صباحاً");
                    break;
                case "1x1_night":
                    sb.Append("قرص واحد 🌙 مساءً قبل النوم");
                    break;
                default:
                    sb.Append(string.IsNullOrWhiteSpace(doseFrequency) ? "حسب إرشاد الطبيب" : doseFrequency);
                    break;
            }

            if (!string.IsNullOrWhiteSpace(mealTiming))
            {
                sb.Append(" (🍽️ ").Append(mealTiming.Trim()).Append(")");
            }

            if (durationDays > 0)
            {
                sb.Append($" لمدة {durationDays} أيام");
            }

            return sb.ToString();
        }
    }
}
