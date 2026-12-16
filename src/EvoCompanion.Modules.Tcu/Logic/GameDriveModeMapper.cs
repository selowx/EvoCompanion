namespace EvoCompanion.Modules.Tcu.Logic;

public static class GameDriveModeMapper
{
    private static readonly char[] TokenSeparators = [' ', '\t', '-', '_', '/', '(', ')', '[', ']', ',', ':', '.'];

    // Weather, Eco, and explicit Individual/Comfort compound overrides evaluated FIRST so
    // modes like "ECO PRO", "PTM Wet", or "RS Individual" are never hijacked by Track/Sport keywords.
    private static readonly string[] SafetyComfortPhrases =
    [
        "eco pro", "all weather", "all-weather", "advanced efficiency", "ptm wet",
        "rs individual", "rs comfort", "rs auto", "m comfort", "my mode"
    ];

    private static readonly HashSet<string> SafetyComfortTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "eco", "wet", "rain", "pioggia", "snow", "neve", "ice", "slippery", "slip", "weather"
    };

    private static readonly string[] TrackPhrases =
    [
        "sport plus", "gt plus", "rs perf", "rs performance", "torque rear", "rs torque",
        "trq rear", "torq rear", "esc off", "esp off", "dsc off", "psm off", "ct off", "cst off",
        "tc off", "vsc off", "trac off", "all off", "m track", "type r", "r mode", "r-mode",
        "n mode", "n custom", "n grin", "drag strip", "sport sharp", "z mode", "z-mode", "time attack"
    ];

    private static readonly HashSet<string> TrackTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "track", "trk", "trck", "race", "racing", "corsa", "pista", "trofeo",
        "perf", "performance", "rs2", "sport+", "gt+", "competizione", "comp",
        "quali", "qual", "qualifying", "cup", "attack", "pro", "master", "drift", "drft",
        "2wd", "rwd", "+r", "r+", "s#", "special", "nurb", "nurburgring", "nürburgring",
        "nordschleife", "drag", "hotlap", "push", "extreme", "aggressive", "circuit", "clubsport"
    };

    private static readonly string[] SportPhrases =
    [
        "m dynamic", "awd sport", "4wd sport", "esc sport", "esp sport", "psm sport", "tc sport", "sport response"
    ];

    private static readonly HashSet<string> SportTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "sport", "sports", "spt", "dynamic", "dyn", "dyna", "mdm", "rs1",
        "power", "fast", "veloce", "sto", "advanced", "gravel", "sabbia", "medium"
    };

    private static readonly string[] ComfortPhrases =
    [
        "e drive", "e-drive", "e mode", "e-mode"
    ];

    private static readonly HashSet<string> ComfortTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "comfort", "comf", "cmf", "efficient", "efficiency", "eff", "effic",
        "individual", "indiv", "auto", "ego", "custom", "mymode",
        "strada", "autostrada", "citta", "città", "city", "natural", "normal", "norm",
        "standard", "std", "balanced", "street", "road", "urban", "tour", "touring",
        "allroad", "quiet", "calm", "soft", "daily", "cruise", "hybrid", "hyb",
        "recharge", "rech", "electric", "edrive", "emode", "ev", "range", "save",
        "gt", "awd", "4wd", "basic", "terra", "intelligent"
    };

    public static bool TryMapByName(string? modeName, out TcuMode mapped)
    {
        if (!string.IsNullOrWhiteSpace(modeName))
        {
            var n = modeName.Trim();
            var tokens = n.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);

            // 1. Weather, Eco, and explicit Comfort compound overrides first
            if (ContainsAnyPhrase(n, SafetyComfortPhrases) || ContainsAnyToken(tokens, SafetyComfortTokens))
            {
                mapped = TcuMode.Comfort;
                return true;
            }

            // 2. Track / Race / Corsa / Trofeo / PERF / RS2 / Torque Rear / Sport+ / Stability-Off / +R / RWD
            if (ContainsAnyPhrase(n, TrackPhrases) || ContainsAnyToken(tokens, TrackTokens))
            {
                mapped = TcuMode.Track;
                return true;
            }

            // 3. Sport / Dynamic / MDM / RS1 / STO / ESC Sport
            if (ContainsAnyPhrase(n, SportPhrases) || ContainsAnyToken(tokens, SportTokens))
            {
                mapped = TcuMode.Sport;
                return true;
            }

            // 4. Comfort / Individual / Auto / Strada / Città / Natural / Normal / GT / Hybrid / EV / AWD
            if (ContainsAnyPhrase(n, ComfortPhrases) || ContainsAnyToken(tokens, ComfortTokens))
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

    private static bool ContainsAnyPhrase(string text, string[] phrases)
    {
        for (var i = 0; i < phrases.Length; i++)
        {
            if (text.Contains(phrases[i], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsAnyToken(string[] tokens, HashSet<string> keywords)
    {
        for (var i = 0; i < tokens.Length; i++)
        {
            if (keywords.Contains(tokens[i]))
            {
                return true;
            }
        }

        return false;
    }
}
