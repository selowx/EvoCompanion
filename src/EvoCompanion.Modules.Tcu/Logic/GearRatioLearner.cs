using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Util;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class GearRatioLearner
{
    public const int MaxSupportedGear = 12;
    private const double RatioTau = 1.0;
    private const double MinValidDuration = 1.0;
    private const double MaxCv = 0.03;
    private const double MinTimeAfterGearChange = 0.5;

    private readonly GearSlot[] _slots = new GearSlot[MaxSupportedGear + 1];
    private int _lastGear = int.MinValue;
    private double _lastGearChangeTime = -10.0;
    private int? _sessionMaxGear;
    private int? _learnedMaxGear;

    public GearRatioLearner()
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i] = new GearSlot();
        }
    }

    public int MaxGear => _sessionMaxGear ?? _learnedMaxGear ?? MaxSupportedGear;
    public int? LearnedMaxGear => _learnedMaxGear;

    public void SetSessionMaxGear(int? maxGear)
    {
        _sessionMaxGear = maxGear is > 0 and <= MaxSupportedGear ? maxGear : null;
    }

    public void LearnMaxGear(int maxGear)
    {
        if (maxGear >= 1 && maxGear <= MaxSupportedGear)
        {
            _learnedMaxGear = maxGear;
        }
    }

    public void LoadPersisted(IReadOnlyDictionary<int, float>? persisted)
    {
        if (persisted is null)
        {
            return;
        }

        foreach (var kvp in persisted)
        {
            if (kvp.Key >= 1 && kvp.Key <= MaxSupportedGear && kvp.Value > 0.1f)
            {
                _slots[kvp.Key].LoadPersisted(kvp.Value);
            }
        }
    }

    public bool Update(in TelemetryFrame frame, float rpmDot, bool slipActive, double time, double dt)
    {
        if (frame.Gear != _lastGear)
        {
            _lastGear = frame.Gear;
            _lastGearChangeTime = time;
        }

        var g = frame.Gear;
        if (g < 1 || g > MaxSupportedGear)
        {
            return false;
        }

        if (frame.SpeedKmh <= 15f ||
            frame.Clutch >= 0.05f ||
            slipActive ||
            time - _lastGearChangeTime < MinTimeAfterGearChange ||
            Math.Abs(rpmDot) >= 1500f ||
            frame.Rpm <= 100f ||
            dt <= 0.0)
        {
            return false;
        }

        var kSample = frame.Rpm / frame.SpeedKmh;
        var slot = _slots[g];
        var wasValid = slot.IsValid;
        slot.AddSample(kSample, dt);
        return !wasValid && slot.IsValid;
    }

    public bool TryGetValidRatio(int gear, out float ratio)
    {
        if (gear >= 1 && gear <= MaxSupportedGear && _slots[gear].IsValid)
        {
            ratio = (float)_slots[gear].Ratio;
            return true;
        }

        ratio = 0f;
        return false;
    }

    public float ProjectRpmRatio(
        int currentGear,
        int targetGear,
        float currentRpm,
        float speedKmh,
        float maxRpm,
        float rho = 0.78f)
    {
        if (maxRpm <= 1f)
        {
            return 0f;
        }

        if (TryGetValidRatio(targetGear, out var kTarget))
        {
            return (kTarget * speedKmh) / maxRpm;
        }

        var steps = targetGear - currentGear;
        if (TryGetValidRatio(currentGear, out var kCurrent))
        {
            var estK = kCurrent * MathF.Pow(rho, steps);
            return (estK * speedKmh) / maxRpm;
        }

        var estRpm = currentRpm * MathF.Pow(rho, steps);
        return estRpm / maxRpm;
    }

    public Dictionary<int, float> ExportValidRatios()
    {
        var map = new Dictionary<int, float>();
        for (var g = 1; g <= MaxSupportedGear; g++)
        {
            if (_slots[g].IsValid)
            {
                map[g] = (float)_slots[g].Ratio;
            }
        }

        return map;
    }

    public IReadOnlyDictionary<int, (float K, bool Valid)> Snapshot()
    {
        var map = new Dictionary<int, (float, bool)>(MaxSupportedGear);
        for (var g = 1; g <= MaxSupportedGear; g++)
        {
            if (_slots[g].HasSamples || _slots[g].IsValid)
            {
                map[g] = ((float)_slots[g].Ratio, _slots[g].IsValid);
            }
        }

        return map;
    }

    public void Reset()
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i].Reset();
        }

        _lastGear = int.MinValue;
        _lastGearChangeTime = -10.0;
        _sessionMaxGear = null;
        _learnedMaxGear = null;
    }

    private sealed class GearSlot
    {
        private readonly Ema _ema = new(RatioTau);
        private readonly Ema _varEma = new(RatioTau);
        private double _accumulatedSeconds;
        private bool _persistedValid;

        public bool HasSamples => _ema.IsInitialized;
        public double Ratio => _ema.Value;

        public bool IsValid
        {
            get
            {
                if (_persistedValid && _accumulatedSeconds < MinValidDuration)
                {
                    return true;
                }

                if (!_ema.IsInitialized || _accumulatedSeconds < MinValidDuration || _ema.Value <= 1e-3)
                {
                    return false;
                }

                var std = Math.Sqrt(Math.Max(0.0, _varEma.Value));
                var cv = std / _ema.Value;
                return cv < MaxCv;
            }
        }

        public void LoadPersisted(float k)
        {
            _ema.Reset();
            _ema.Update(k, 0.01);
            _varEma.Reset();
            _varEma.Update(0.0, 0.01);
            _accumulatedSeconds = 0.0;
            _persistedValid = true;
        }

        public void AddSample(double k, double dt)
        {
            var prevMean = _ema.IsInitialized ? _ema.Value : k;
            var newMean = _ema.Update(k, dt);
            var diff = k - prevMean;
            var sq = diff * diff;
            if (!_varEma.IsInitialized)
            {
                _varEma.Update(0.0, dt);
            }
            else
            {
                _varEma.Update(sq, dt);
            }

            _accumulatedSeconds += dt;
            if (_accumulatedSeconds >= MinValidDuration)
            {
                _persistedValid = false;
            }
        }

        public void Reset()
        {
            _ema.Reset();
            _varEma.Reset();
            _accumulatedSeconds = 0.0;
            _persistedValid = false;
        }
    }
}
