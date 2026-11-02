using System.Globalization;
using System.Text;

namespace GameTranslationLauncher.Application.Catalog;

/// <summary>
/// So khớp ô tìm game: không phân biệt hoa thường, dấu tiếng Việt, khoảng trắng và ký tự đặc biệt,
/// đồng thời cho phép gõ tắt theo chữ cái đầu (ví dụ "pz2" → "Planet Zoo 2", "rdr2" → "Red Dead Redemption 2").
/// </summary>
public static class GameSearchMatcher
{
    public static bool Matches(string query, params string[] candidates)
    {
        var needle = Normalize(query);
        if (needle.Length == 0)
        {
            return true;
        }

        foreach (var candidate in candidates)
        {
            if (Normalize(candidate).Contains(needle, StringComparison.Ordinal)
                || Initials(candidate).StartsWith(needle, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lowercase letters and digits only, with diacritics removed ("Đ" → "d").</summary>
    private static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var lower = char.ToLowerInvariant(c == 'Đ' || c == 'đ' ? 'd' : c);
            if (char.IsLetterOrDigit(lower))
            {
                builder.Append(lower);
            }
        }

        return builder.ToString();
    }

    /// <summary>First letter of each word plus whole numbers: "Planet Zoo 2" → "pz2".</summary>
    private static string Initials(string? text)
    {
        var builder = new StringBuilder();
        foreach (var word in (text ?? string.Empty).Split([' ', '-', ':', '_', '.'], StringSplitOptions.RemoveEmptyEntries))
        {
            var normalized = Normalize(word);
            if (normalized.Length == 0)
            {
                continue;
            }

            builder.Append(normalized.All(char.IsDigit) ? normalized : normalized[..1]);
        }

        return builder.ToString();
    }
}
