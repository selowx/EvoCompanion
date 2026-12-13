using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public readonly record struct ScenarioInput(
    float Throttle = 0f,
    float Brake = 0f,
    float Clutch = 0f,
    float Curvature = 0f,
    float? SteerDegrees = null,
    float FfbSpike = 0f,
    float LatGBonus = 0f,
    float LongGBonus = 0f,
    float VertGBonus = 0f,
    float SpeedDropMs = 0f,
    float WheelspinRpmBonus = 0f,
    bool AbsActive = false,
    bool InPit = false,
    GameStatus Status = GameStatus.Live,
    MockGameCommand? Command = null);
