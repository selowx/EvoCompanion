namespace EvoCompanion.Core.Config;

public static class CarIdNormalizer
{
    private static readonly HashSet<char> InvalidChars = CreateInvalidCharSet();

    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "unknown";
        }

        var trimmed = raw.Trim().ToLowerInvariant();
        Span<char> buffer = trimmed.Length <= 256 ? stackalloc char[trimmed.Length] : new char[trimmed.Length];
        var hasValid = false;

        for (var i = 0; i < trimmed.Length; i++)
        {
            var ch = trimmed[i];
            if (InvalidChars.Contains(ch) || char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                buffer[i] = '_';
            }
            else
            {
                buffer[i] = ch;
                hasValid = true;
            }
        }

        if (!hasValid)
        {
            return "unknown";
        }

        var result = new string(buffer).Trim('_');
        return string.IsNullOrEmpty(result) ? "unknown" : result;
    }

    private static HashSet<char> CreateInvalidCharSet()
    {
        var set = new HashSet<char>(Path.GetInvalidFileNameChars());
        set.Add('/');
        set.Add('\\');
        set.Add(':');
        set.Add('*');
        set.Add('?');
        set.Add('"');
        set.Add('<');
        set.Add('>');
        set.Add('|');
        return set;
    }
}
