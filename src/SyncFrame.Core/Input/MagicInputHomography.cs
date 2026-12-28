using System.Text.Json;

namespace SyncFrame.Core;

public readonly record struct QuaternionD(double X, double Y, double Z, double W)
{
    public static QuaternionD Identity => new(0, 0, 0, 1);

    public QuaternionD Normalized()
    {
        double mag = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
        return mag < 1e-12 ? Identity : new QuaternionD(X / mag, Y / mag, Z / mag, W / mag);
    }

    public static QuaternionD Multiply(QuaternionD a, QuaternionD b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    public static QuaternionD FromAxisAngle(double ax, double ay, double az, double rad)
    {
        double l = Math.Sqrt(ax * ax + ay * ay + az * az);
        if (l < 1e-12) return Identity;
        double s = Math.Sin(rad * 0.5), c = Math.Cos(rad * 0.5);
        return new QuaternionD((ax / l) * s, (ay / l) * s, (az / l) * s, c).Normalized();
    }

    public static QuaternionD FromYawPitchRoll(double yawRightRad, double pitchDownRad, double rollWristRad = 0.0)
    {
        var qYaw = FromAxisAngle(0, 0, 1, -yawRightRad);
        var qPitch = FromAxisAngle(1, 0, 0, -pitchDownRad);
        var qRoll = FromAxisAngle(0, 1, 0, rollWristRad);
        return Multiply(Multiply(qYaw, qPitch), qRoll).Normalized();
    }

    public static QuaternionD FromYawPitch(double yawRightRad, double pitchDownRad)
        => FromYawPitchRoll(yawRightRad, pitchDownRad, 0.0);

    public (double Rx, double Ry, double Rz) RotatePointingUnitY()
    {
        var q = Normalized();
        return (
            2.0 * (q.X * q.Y - q.W * q.Z),
            1.0 - 2.0 * (q.X * q.X + q.Z * q.Z),
            2.0 * (q.Y * q.Z + q.W * q.X));
    }
}

public sealed record MonitorCalibrationProfile(
    string MonitorKey,
    double EzX, double EzY, double EzZ,
    double ExX, double ExY, double ExZ,
    double EyX, double EyY, double EyZ,
    double LeftSpan, double RightSpan, double TopSpan, double BottomSpan,
    DateTime SavedUtc);

public sealed class OneEuroFilterD
{
    private readonly double _minCutoff, _beta, _dCutoff;
    private double _prevVal, _prevDeriv;
    private bool _initialized;

    public OneEuroFilterD(double minCutoff = 0.42, double beta = 0.04, double dCutoff = 1.0)
    {
        _minCutoff = minCutoff; _beta = beta; _dCutoff = dCutoff;
    }

    public void Reset() => _initialized = false;
    public void SnapTo(double value) { _initialized = true; _prevVal = value; _prevDeriv = 0.0; }

    public double Filter(double value, double dtSec)
    {
        double dt = Math.Clamp(dtSec, 0.004, 0.12);
        if (!_initialized) { _initialized = true; _prevVal = value; _prevDeriv = 0.0; return value; }
        double rawDeriv = (value - _prevVal) / dt;
        double aD = Alpha(dt, _dCutoff);
        double ed = aD * rawDeriv + (1.0 - aD) * _prevDeriv;
        double a = Alpha(dt, _minCutoff + _beta * Math.Abs(ed));
        double f = a * value + (1.0 - a) * _prevVal;
        _prevVal = f; _prevDeriv = ed;
        return f;
    }

    private static double Alpha(double dt, double cutoff)
        => 1.0 / (1.0 + (1.0 / (2.0 * Math.PI * cutoff)) / dt);
}

/// <summary>
/// Gravity-Leveled +Y 5-Point Air-Mouse Engine + Per-Monitor Persistent Calibration + Click-Freeze (30ms) + Presenter Director!
/// </summary>
public sealed class MagicInputHomography
{
    private (double X, double Y, double Z) _ez = (0, 1, 0);
    private (double X, double Y, double Z) _ex = (1, 0, 0);
    private (double X, double Y, double Z) _eyDown = (0, 0, -1);
    private double _leftSpan = 0.32, _rightSpan = 0.32, _topSpan = 0.20, _bottomSpan = 0.20;

    private readonly OneEuroFilterD _fx = new(0.42, 0.04, 1.0);
    private readonly OneEuroFilterD _fy = new(0.42, 0.04, 1.0);
    private readonly QuaternionD?[] _wizardSamples = new QuaternionD?[5];
    private readonly Dictionary<string, MonitorCalibrationProfile> _monitorProfiles = new(StringComparer.OrdinalIgnoreCase);

    private double _lastOutX = 0.5, _lastOutY = 0.5;
    private bool _hasLastOut;
    private long _lastSensorTsMs;
    private long _clickFreezeUntilMs;

    public const double SoftDeadzoneRadius = 0.0014;
    public const int ClickFreezeDurationMs = 30;

    public bool IsCalibrated { get; private set; }
    public bool Enabled { get; set; }
    public bool LiveInkActive { get; set; }
    public bool SpotlightDimmerActive { get; set; }
    public int WizardStep { get; private set; } = -1;
    public string ActiveMonitorKey { get; private set; } = "1920x1080";

    public void TriggerClickFreeze(long? nowMs = null)
    {
        long t = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _clickFreezeUntilMs = t + ClickFreezeDurationMs;
    }

    public bool IsClickFrozen(long? nowMs = null)
        => (nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) < _clickFreezeUntilMs;

    public void StartCalibrationWizard(string monitorKey = "1920x1080")
    {
        ActiveMonitorKey = string.IsNullOrWhiteSpace(monitorKey) ? "1920x1080" : monitorKey;
        Array.Clear(_wizardSamples);
        WizardStep = 0;
    }

    public void CancelCalibrationWizard() => WizardStep = -1;

    public bool CaptureWizardPoint(QuaternionD qSample)
    {
        if (WizardStep is < 0 or > 4) return false;
        _wizardSamples[WizardStep] = qSample.Normalized();
        WizardStep++;
        if (WizardStep >= 5)
        {
            WizardStep = -1;
            bool ok = Calibrate5Points(_wizardSamples[0]!.Value, _wizardSamples[1]!.Value, _wizardSamples[2]!.Value, _wizardSamples[3]!.Value, _wizardSamples[4]!.Value, ActiveMonitorKey);
            if (ok) Enabled = true;
            return ok;
        }
        return false;
    }

    public bool Calibrate5Points(QuaternionD qCenter, QuaternionD qTL, QuaternionD qTR, QuaternionD qBR, QuaternionD qBL, string monitorKey = "1920x1080")
    {
        if (!BuildGravityLeveledBasis(qCenter.RotatePointingUnitY())) return false;
        var (txTL, tyTL) = ComputeScreenAngles(qTL);
        var (txTR, tyTR) = ComputeScreenAngles(qTR);
        var (txBR, tyBR) = ComputeScreenAngles(qBR);
        var (txBL, tyBL) = ComputeScreenAngles(qBL);

        double leftMean = 0.5 * (txTL + txBL);
        double rightMean = 0.5 * (txTR + txBR);
        double topMean = 0.5 * (tyTL + tyTR);
        double bottomMean = 0.5 * (tyBL + tyBR);

        const double minSpan = 0.052;
        double hFb = Math.Max(minSpan, 0.5 * (Math.Abs(leftMean) + Math.Abs(rightMean)));
        double vFb = Math.Max(minSpan, 0.5 * (Math.Abs(topMean) + Math.Abs(bottomMean)));

        _leftSpan = leftMean < -minSpan ? Math.Abs(leftMean) : hFb;
        _rightSpan = rightMean > minSpan ? Math.Abs(rightMean) : hFb;
        _topSpan = topMean < -minSpan ? Math.Abs(topMean) : vFb;
        _bottomSpan = bottomMean > minSpan ? Math.Abs(bottomMean) : vFb;

        ActiveMonitorKey = string.IsNullOrWhiteSpace(monitorKey) ? "1920x1080" : monitorKey;
        _monitorProfiles[ActiveMonitorKey] = ExportProfile(ActiveMonitorKey);
        ResetFilterState();
        IsCalibrated = true;
        return true;
    }

    public MonitorCalibrationProfile ExportProfile(string monitorKey) => new(
        monitorKey, _ez.X, _ez.Y, _ez.Z, _ex.X, _ex.Y, _ex.Z, _eyDown.X, _eyDown.Y, _eyDown.Z,
        _leftSpan, _rightSpan, _topSpan, _bottomSpan, DateTime.UtcNow);

    public bool LoadProfile(MonitorCalibrationProfile profile)
    {
        if (profile.LeftSpan <= 0.02 || profile.RightSpan <= 0.02 || profile.TopSpan <= 0.02 || profile.BottomSpan <= 0.02)
            return false;
        _ez = (profile.EzX, profile.EzY, profile.EzZ);
        _ex = (profile.ExX, profile.ExY, profile.ExZ);
        _eyDown = (profile.EyX, profile.EyY, profile.EyZ);
        _leftSpan = profile.LeftSpan; _rightSpan = profile.RightSpan;
        _topSpan = profile.TopSpan; _bottomSpan = profile.BottomSpan;
        ActiveMonitorKey = profile.MonitorKey;
        _monitorProfiles[profile.MonitorKey] = profile;
        ResetFilterState();
        IsCalibrated = true;
        return true;
    }

    public string SerializeProfilesJson() => JsonSerializer.Serialize(_monitorProfiles.Values);

    public int LoadProfilesJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return 0;
        var list = JsonSerializer.Deserialize<List<MonitorCalibrationProfile>>(json);
        if (list is null) return 0;
        int n = 0;
        foreach (var p in list)
        {
            _monitorProfiles[p.MonitorKey] = p;
            n++;
        }
        if (list.Count > 0 && !IsCalibrated) LoadProfile(list[^1]);
        return n;
    }

    public void Recenter(QuaternionD newCenter)
    {
        if (BuildGravityLeveledBasis(newCenter.RotatePointingUnitY()))
        {
            _monitorProfiles[ActiveMonitorKey] = ExportProfile(ActiveMonitorKey);
            ResetFilterState();
        }
    }

    public bool MapToScreenNormalized(QuaternionD qCurrent, double dtSec, out double normX, out double normY, out bool isOutOfBounds, long sensorTimestampMs = 0)
    {
        normX = _lastOutX; normY = _lastOutY; isOutOfBounds = false;
        if (!IsCalibrated) return false;

        // 30ms Click-Freeze: prevents pointer drift while pressing Left Click on small UI buttons!
        if (_hasLastOut && IsClickFrozen(sensorTimestampMs > 0 ? sensorTimestampMs : null))
            return true;

        double effDt = dtSec;
        if (sensorTimestampMs > 0)
        {
            if (_lastSensorTsMs > 0 && sensorTimestampMs > _lastSensorTsMs)
                effDt = Math.Clamp((sensorTimestampMs - _lastSensorTsMs) / 1000.0, 0.004, 0.12);
            _lastSensorTsMs = sensorTimestampMs;
        }

        var (tx, ty) = ComputeScreenAngles(qCurrent);
        double rawX = tx < 0.0 ? 0.5 + 0.5 * (tx / _leftSpan) : 0.5 + 0.5 * (tx / _rightSpan);
        double rawY = ty < 0.0 ? 0.5 + 0.5 * (ty / _topSpan) : 0.5 + 0.5 * (ty / _bottomSpan);

        bool oobX = rawX < 0.0 || rawX > 1.0;
        bool oobY = rawY < 0.0 || rawY > 1.0;
        isOutOfBounds = oobX || oobY;

        double candX = oobX ? SnapAxis(_fx, Math.Clamp(rawX, 0.0, 1.0)) : Math.Clamp(_fx.Filter(rawX, effDt), 0.0, 1.0);
        double candY = oobY ? SnapAxis(_fy, Math.Clamp(rawY, 0.0, 1.0)) : Math.Clamp(_fy.Filter(rawY, effDt), 0.0, 1.0);

        if (_hasLastOut && !isOutOfBounds)
        {
            double dx = candX - _lastOutX, dy = candY - _lastOutY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < SoftDeadzoneRadius) { normX = _lastOutX; normY = _lastOutY; return true; }
            if (dist < SoftDeadzoneRadius * 2.5)
            {
                double blend = (dist - SoftDeadzoneRadius) / (SoftDeadzoneRadius * 1.5);
                candX = _lastOutX + dx * blend;
                candY = _lastOutY + dy * blend;
            }
        }

        _lastOutX = candX; _lastOutY = candY; _hasLastOut = true;
        normX = candX; normY = candY;
        return true;
    }

    private static double SnapAxis(OneEuroFilterD f, double v) { f.SnapTo(v); return v; }
    private void ResetFilterState() { _fx.Reset(); _fy.Reset(); _hasLastOut = false; _lastSensorTsMs = 0; }

    private bool BuildGravityLeveledBasis((double X, double Y, double Z) centerRay)
    {
        var ez = Norm(centerRay);
        if (Math.Abs(ez.Z) > 0.96) return false;
        var ex = Norm(Cross(ez, (0.0, 0.0, 1.0)));
        var eyDown = Norm(Cross(ez, ex));
        _ez = ez; _ex = ex; _eyDown = eyDown;
        return true;
    }

    private (double Tx, double Ty) ComputeScreenAngles(QuaternionD q)
    {
        var p = Norm(q.RotatePointingUnitY());
        double fwd = Dot(p, _ez);
        return (Math.Atan2(Dot(p, _ex), fwd), Math.Atan2(Dot(p, _eyDown), fwd));
    }

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        => (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static (double X, double Y, double Z) Norm((double X, double Y, double Z) v)
    {
        double m = Math.Sqrt(Dot(v, v));
        return m < 1e-12 ? (0, 1, 0) : (v.X / m, v.Y / m, v.Z / m);
    }
}
