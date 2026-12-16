namespace EvoCompanion.Modules.Tcu.Logic;

public static class GameDriveModeMapper
{
    public static bool TryMapByName(string? modeName, out TcuMode mapped)
    {
        if (!string.IsNullOrWhiteSpace(modeName))
        {
            var n = modeName.Trim();

            // Track / Race / Corsa / Pista / RS2 / Sport+ / ESC Off
            if (ContainsAny(n, "track", "race", "corsa", "pista", "rs2", "sport+", "sport plus", "gt+", "gt plus", "competizione", "quali", "cup", "attack", "pro", "drift", "esc off", "ct off"))
            {
                mapped = TcuMode.Track;
                return true;
            }

            // Sport / Dynamic / RS1 / Auto / Performance
            if (ContainsAny(n, "sport", "dynamic", "rs1", "rs", "performance", "power", "auto", "fast"))
            {
                mapped = TcuMode.Sport;
                return true;
            }

            // Comfort / Eco / Wet / Strada / Città / Normal / Road / Street / Hybrid / EV
            if (ContainsAny(n, "comfort", "eco", "wet", "rain", "strada", "citta", "città", "city", "efficiency", "normal", "street", "road", "urban", "tour", "allroad", "snow", "ice", "slippery", "quiet", "hybrid", "recharge", "electric", "range", "save"))
            {
                mapped = TcuMode.Comfort;
                return true;
            }
        }

        mapped = TcuMode.Comfort;
        return false;
    }

    public static bool TryMap(string? modeName, int? modeIndex, int? modeMax, out TcuMode mapped, bool reverseIndexOrder = false)
    {
        if (TryMapByName(modeName, out mapped))
        {
            return true;
        }

        if (modeIndex.HasValue && modeMax.HasValue && modeMax.Value > 0)
        {
            var frac = (float)Math.Clamp(modeIndex.Value, 0, modeMax.Value) / modeMax.Value;
            if (reverseIndexOrder)
            {
                frac = 1.0f - frac;
            }

            mapped = frac >= 0.75f
                ? TcuMode.Track
                : frac >= 0.35f
                    ? TcuMode.Sport
                    : TcuMode.Comfort;
            return true;
        }

        mapped = TcuMode.Comfort;
        return false;
    }

    private static bool ContainsAny(string text, params string[] keywords)
    {
        for (var i = 0; i < keywords.Length; i++)
        {
            if (text.Contains(keywords[i], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
