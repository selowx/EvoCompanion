namespace EvoCompanion.Modules.Tcu.Logic;

/// <summary>
/// Automatically distinguishes race-class vehicles (GT3, GT4, GT2, Cup, Challenge, TCR, Formula, LMP)
/// from road / supercar / hypercar vehicles (Golf GTI, BMW M5, AMG GT 63, 911 GT3 RS, Daytona SP3)
/// so TCU can auto-disable in dedicated race cars without requiring per-car manual setup.
/// </summary>
public static class CarCategoryClassifier
{
    private static readonly char[] TokenSeparators = ['_', '-', ' ', '/', '.', '(', ')', '[', ']'];

    private static readonly HashSet<string> AlwaysRaceTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "gt2", "gte", "gtc", "tcr", "lms", "lmp", "lmp1", "lmp2", "lmp3", "lmh", "lmdh",
        "f1", "f2", "f3", "f4", "sf25", "f2004", "f2002", "f138", "gp2", "gp3", "indycar",
        "formula", "cup", "challenge", "trofeo", "dtm", "academy", "prototype", "supercars", "v8sc",
        "wrc", "rally", "rally1", "rally2", "nascar", "racing", "race", "rsr", "gt3r",
        "fxx", "supercup", "gtwc", "touring"
    };

    private static readonly HashSet<string> SingleSpeedEvTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "elettrica", "a290", "a290b"
    };

    private static readonly HashSet<string> RaceQualifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "cup", "r", "rsr", "gt3r", "race", "racing", "challenge", "trofeo", "lms", "evo",
        "clubsport", "gtwc", "endurance", "sprint"
    };

    public static bool IsRaceCar(string? carId, string? carDisplayName)
    {
        if (string.IsNullOrWhiteSpace(carId) && string.IsNullOrWhiteSpace(carDisplayName))
        {
            return false;
        }

        var combined = string.Concat(carId ?? string.Empty, " ", carDisplayName ?? string.Empty);
        if (combined.Contains("sf-25", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("huracan_st", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("huracan st", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("super trofeo", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("super_trofeo", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var tokens = combined.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);
        var hasGt3 = false;
        var hasGt4 = false;
        var hasPorscheStreetCue = false;
        var hasRs = false;
        var hasRaceQualifier = false;

        for (var i = 0; i < tokens.Length; i++)
        {
            var tok = tokens[i];
            if (AlwaysRaceTokens.Contains(tok))
            {
                return true;
            }

            if (tok.Equals("gt3", StringComparison.OrdinalIgnoreCase))
            {
                hasGt3 = true;
            }
            else if (tok.Equals("gt4", StringComparison.OrdinalIgnoreCase))
            {
                hasGt4 = true;
            }
            else if (tok.Equals("911", StringComparison.OrdinalIgnoreCase) ||
                     tok.Equals("992", StringComparison.OrdinalIgnoreCase) ||
                     tok.Equals("991", StringComparison.OrdinalIgnoreCase) ||
                     tok.Equals("cayman", StringComparison.OrdinalIgnoreCase) ||
                     tok.Equals("718", StringComparison.OrdinalIgnoreCase))
            {
                hasPorscheStreetCue = true;
            }
            else if (tok.Equals("rs", StringComparison.OrdinalIgnoreCase))
            {
                hasRs = true;
            }

            if (RaceQualifiers.Contains(tok))
            {
                hasRaceQualifier = true;
            }
        }

        if (hasGt3)
        {
            // Street Porsche 911 GT3 / 911 GT3 RS are road cars; GT3 Cup, GT3 R, 296 GT3, M4 GT3, AMG GT3 are race cars.
            var isStreet911Gt3 = (hasPorscheStreetCue || hasRs) && !hasRaceQualifier;
            return !isStreet911Gt3;
        }

        if (hasGt4)
        {
            // Street Porsche 718 Cayman GT4 / GT4 RS are road cars; GT4 Clubsport / AMG GT4 / Camaro GT4 are race cars.
            var isStreetCaymanGt4 = hasPorscheStreetCue && !hasRaceQualifier;
            return !isStreetCaymanGt4;
        }

        return false;
    }

    public static bool IsSingleSpeedEv(string? carId, string? carDisplayName)
    {
        if (string.IsNullOrWhiteSpace(carId) && string.IsNullOrWhiteSpace(carDisplayName))
        {
            return false;
        }

        var combined = string.Concat(carId ?? string.Empty, " ", carDisplayName ?? string.Empty);
        if (combined.Contains("a290_", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("a290 β", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var tokens = combined.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            if (SingleSpeedEvTokens.Contains(tokens[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static bool ShouldEnableTcu(CarTcuPolicy policy, string? carId, string? carDisplayName, int? sessionMaxGear = null) => policy switch
    {
        CarTcuPolicy.AlwaysEnable => true,
        CarTcuPolicy.AlwaysDisable => false,
        _ => sessionMaxGear != 1 && !IsSingleSpeedEv(carId, carDisplayName) && !IsRaceCar(carId, carDisplayName)
    };
}
