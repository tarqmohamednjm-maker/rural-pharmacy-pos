using System.Text;

namespace RuralPharmacyPOS.Data
{
    public static class ArabicTextNormalizer
    {
        public static string NormalizeDigits(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            var chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '\u0660' && chars[i] <= '\u0669')
                    chars[i] = (char)('0' + chars[i] - '\u0660');
                else if (chars[i] >= '\u06F0' && chars[i] <= '\u06F9')
                    chars[i] = (char)('0' + chars[i] - '\u06F0');
            }
            return new string(chars);
        }

        public static string Normalize(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            var sb = new StringBuilder(input.Length);
            foreach (char ch in input.Trim())
            {
                if ((ch >= '\u064B' && ch <= '\u065F') || ch == '\u0640')
                    continue;

                switch (ch)
                {
                    case 'أ':
                    case 'إ':
                    case 'آ':
                        sb.Append('ا');
                        break;
                    case 'ة':
                        sb.Append('ه');
                        break;
                    case 'ى':
                        sb.Append('ي');
                        break;
                    default:
                        sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string ToFtsPrefixQuery(string rawQuery)
        {
            string norm = Normalize(rawQuery);
            if (string.IsNullOrEmpty(norm))
                return string.Empty;

            var tokens = norm.Split(new[] { ' ', '\t', '-', '/', '+', '(', ')' }, System.StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            foreach (var tok in tokens)
            {
                string clean = tok.Replace("\"", "").Replace("*", "");
                if (clean.Length == 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append('"').Append(clean).Append("\"*");
            }
            return sb.ToString();
        }
    }
}
