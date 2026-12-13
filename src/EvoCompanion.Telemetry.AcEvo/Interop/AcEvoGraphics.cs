using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

/// <summary>
/// SPageFileGraphicEvo from docs/acevo/acevo_shared_memory_wrapper.hpp (#pragma pack(4)).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct AcEvoGraphics
{
    public int PacketId;
    public int Status;

    public ulong FocusedCarIdA;
    public ulong FocusedCarIdB;
    public ulong PlayerCarIdA;
    public ulong PlayerCarIdB;

    public ushort Rpm;
    public byte IsRpmLimiterOn;
    public byte IsChangeUpRpm;
    public byte IsChangeDownRpm;
    public byte TcActive;
    public byte AbsActive;
    public byte EscActive;
    public byte LaunchActive;
    public byte IsIgnitionOn;
    public byte IsEngineRunning;
    public byte KersIsCharging;
    public byte IsWrongWay;
    public byte IsDrsAvailable;
    public byte BatteryIsCharging;
    public byte IsMaxKjPerLapReached;
    public byte IsMaxChargeKjPerLapReached;

    public short DisplaySpeedKmh;
    public short DisplaySpeedMph;
    public short DisplaySpeedMs;

    public float PitSpeedingDelta;
    public short GearInt;

    public float RpmPercent;
    public float GasPercent;
    public float BrakePercent;
    public float HandbrakePercent;
    public float ClutchPercent;
    public float SteeringPercent;

    public float FfbStrength;
    public float CarFfbMultiplier;

    public float WaterTemperaturePercent;
    public float WaterPressureBar;
    public float FuelPressureBar;

    public sbyte WaterTemperatureC;
    public sbyte AirTemperatureC;
    public float OilTemperatureC;
    public float OilPressureBar;
    public float ExhaustTemperatureC;

    public float GForcesX;
    public float GForcesY;
    public float GForcesZ;

    public float TurboBoost;
    public float TurboBoostLevel;
    public float TurboBoostPerc;

    public int SteerDegrees;
    public float CurrentKm;
    public uint TotalKm;
    public uint TotalDrivingTimeS;

    public int TimeOfDayHours;
    public int TimeOfDayMinutes;
    public int TimeOfDaySeconds;

    public int DeltaTimeMs;
    public int CurrentLapTimeMs;
    public int PredictedLapTimeMs;

    public float FuelLiterCurrentQuantity;
    public float FuelLiterCurrentQuantityPercent;
    public float FuelLiterPerKm;
    public float KmPerFuelLiter;

    public float CurrentTorque;
    public int CurrentBhp;

    public SmEvoTyreState TyreLF;
    public SmEvoTyreState TyreRF;
    public SmEvoTyreState TyreLR;
    public SmEvoTyreState TyreRR;

    public float Npos;
    public float KersChargePerc;
    public float KersCurrentPerc;
    public float ControlLockTime;

    public SmEvoDamageState CarDamage;
    public int CarLocation;
    public SmEvoPitInfo PitInfo;

    public float FuelLiterUsed;
    public float FuelLiterPerLap;
    public float LapsPossibleWithFuel;

    public float BatteryTemperature;
    public float BatteryVoltage;

    public float InstantaneousFuelLiterPerKm;
    public float InstantaneousKmPerFuelLiter;
    public float GearRpmWindow;

    public SmEvoInstrumentation Instrumentation;
    public SmEvoInstrumentation InstrumentationMinLimit;
    public SmEvoInstrumentation InstrumentationMaxLimit;

    public SmEvoElectronics Electronics;
    public SmEvoElectronics ElectronicsMinLimit;
    public SmEvoElectronics ElectronicsMaxLimit;
    public SmEvoElectronics ElectronicsIsModifiable;

    public int TotalLapCount;
    public uint CurrentPos;
    public uint TotalDrivers;

    public int LastLaptimeMs;
    public int BestLaptimeMs;

    public int Flag;
    public int GlobalFlag;

    public uint MaxGears;
    public int EngineType;
    public byte HasKers;
    public byte IsLastLap;

    public fixed byte PerformanceModeName[33];
    public float DiffCoastRawValue;
    public float DiffPowerRawValue;

    public int RaceCutGainedTimeMs;
    public int DistanceToDeadline;
    public float RaceCutCurrentDelta;

    public SmEvoSessionState SessionState;
    public SmEvoTimingState TimingState;

    public int PlayerPing;
    public int PlayerLatency;
    public int PlayerCpuUsage;
    public int PlayerCpuUsageAvg;
    public int PlayerQos;
    public int PlayerQosAvg;
    public int PlayerFps;
    public int PlayerFpsAvg;

    public fixed byte DriverName[33];
    public fixed byte DriverSurname[33];
    public fixed byte CarModel[33];

    public byte IsInPitBox;
    public byte IsInPitLane;
    public byte IsValidLap;

    public fixed float CarCoordinates[180];

    public float GapAhead;
    public float GapBehind;

    public byte ActiveCars;
    public float FuelPerLap;
    public float FuelEstimatedLaps;

    public SmEvoAssistsState AssistsState;

    public float MaxFuel;
    public float MaxTurboBoost;
    public byte UseSingleCompound;

    public fixed ulong CarIds[120];
}
