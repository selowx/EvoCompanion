namespace EvoCompanion.Modules.Ffb.Logic;

public sealed record GainRecommendation(
    float CurrentGainPct,
    float RecommendedGainPct,
    float Multiplier,
    float Confidence,
    double AcceptedSeconds,
    float RejectedGatedShare,
    float RejectedImpactShare,
    float RejectedSpikeShare);
