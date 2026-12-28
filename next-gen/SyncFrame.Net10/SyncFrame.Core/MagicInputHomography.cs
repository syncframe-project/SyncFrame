namespace SyncFrame.Core;

public readonly record struct QuaternionD(double X, double Y, double Z, double W)
{
    public static QuaternionD Identity => new(0, 0, 0, 1);

    public QuaternionD Normalized()
    {
        double mag = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
        return mag < 1e-12 ? Identity : new QuaternionD(X / mag, Y / mag, Z / mag, W / mag);
    }

    public QuaternionD Conjugate() => new(-X, -Y, -Z, W);

    public static QuaternionD Multiply(QuaternionD a, QuaternionD b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    public static QuaternionD FromAxisAngle(double ax, double ay, double az, double rad)
    {
        double l = Math.Sqrt(ax * ax + ay * ay + az * az);
        if (l < 1e-12) return Identity;
        double s = Math.Sin(rad * 0.5);
        double c = Math.Cos(rad * 0.5);
        return new QuaternionD((ax / l) * s, (ay / l) * s, (az / l) * s, c).Normalized();
    }

    /// <summary>
    /// Simulates an Android GAME_ROTATION_VECTOR quaternion pointing phone top-edge (+Y) toward a monitor:
    /// +yawRightRad rotates right (around world -Z), +pitchDownRad tilts downward (around phone -X),
    /// and rollWristRad twists the wrist around the phone's pointing axis (+Y).
    /// </summary>
    public static QuaternionD FromYawPitchRoll(double yawRightRad, double pitchDownRad, double rollWristRad = 0.0)
    {
        var qYaw = FromAxisAngle(0, 0, 1, -yawRightRad);
        var qPitch = FromAxisAngle(1, 0, 0, -pitchDownRad);
        var qRoll = FromAxisAngle(0, 1, 0, rollWristRad);
        return Multiply(Multiply(qYaw, qPitch), qRoll).Normalized();
    }

    public static QuaternionD FromYawPitch(double yawRightRad, double pitchDownRad)
        => FromYawPitchRoll(yawRightRad, pitchDownRad, 0.0);

    /// <summary>
    /// Rotates Android device pointing vector (0, 1, 0) (top edge of phone) into gravity-aligned world coordinates.
    /// </summary>
    public (double Rx, double Ry, double Rz) RotatePointingUnitY()
    {
        var q = Normalized();
        double rx = 2.0 * (q.X * q.Y - q.W * q.Z);
        double ry = 1.0 - 2.0 * (q.X * q.X + q.Z * q.Z);
        double rz = 2.0 * (q.Y * q.Z + q.W * q.X);
        return (rx, ry, rz);
    }
}

public sealed class OneEuroFilterD
{
    private readonly double _minCutoff;
    private readonly double _beta;
    private readonly double _dCutoff;
    private double _prevVal;
    private double _prevDeriv;
    private bool _initialized;

    public OneEuroFilterD(double minCutoff = 0.42, double beta = 0.04, double dCutoff = 1.0)
    {
        _minCutoff = minCutoff;
        _beta = beta;
        _dCutoff = dCutoff;
    }

    public void Reset() => _initialized = false;

    public void SnapTo(double value)
    {
        _initialized = true;
        _prevVal = value;
        _prevDeriv = 0.0;
    }

    public double Filter(double value, double dtSec)
    {
        double dt = Math.Clamp(dtSec, 0.004, 0.12);
        if (!_initialized)
        {
            _initialized = true;
            _prevVal = value;
            _prevDeriv = 0.0;
            return value;
        }
        double rawDeriv = (value - _prevVal) / dt;
        double aD = Alpha(dt, _dCutoff);
        double ed = aD * rawDeriv + (1.0 - aD) * _prevDeriv;
        double cutoff = _minCutoff + _beta * Math.Abs(ed);
        double a = Alpha(dt, cutoff);
        double filtered = a * value + (1.0 - a) * _prevVal;
        _prevVal = filtered;
        _prevDeriv = ed;
        return filtered;
    }

    private static double Alpha(double dt, double cutoff)
    {
        double tau = 1.0 / (2.0 * Math.PI * cutoff);
        return 1.0 / (1.0 + tau / dt);
    }
}

/// <summary>
/// Next-Gen Gravity-Leveled +Y Axis 5-Point Absolute Air-Mouse Engine (.NET 10):
/// - Uses phone top-edge pointing vector `+Y` rotated into Android's gravity-aligned world frame (`GAME_ROTATION_VECTOR`).
/// - Builds an orthonormal gravity-leveled screen frame (ez = center ray, ex = ez × worldUp, eyDown = ez × ex),
///   making cursor aiming 100% immune to wrist roll!
/// - Maps (thetaX, thetaY) linearly across 4 calibrated angular bounds (Left/Right/Top/Bottom around Center=(0,0)).
/// - Leaving monitor bounds clamps output to [0..1] WITHOUT ever mutating the calibrated basis or bounds —
///   returning to monitor center ALWAYS lands accurately at (0.5, 0.5)!
/// - Combines real-dt Adaptive One-Euro Filter (0.42 Hz) + Soft Radial Hysteresis Deadzone (0.0014) for rock-steady clicks.
/// </summary>
public sealed class MagicInputHomography
{
    private (double X, double Y, double Z) _ez = (0, 1, 0);
    private (double X, double Y, double Z) _ex = (1, 0, 0);
    private (double X, double Y, double Z) _eyDown = (0, 0, -1);

    private double _leftSpan = 0.32;
    private double _rightSpan = 0.32;
    private double _topSpan = 0.20;
    private double _bottomSpan = 0.20;

    private readonly OneEuroFilterD _fx = new(minCutoff: 0.42, beta: 0.04, dCutoff: 1.0);
    private readonly OneEuroFilterD _fy = new(minCutoff: 0.42, beta: 0.04, dCutoff: 1.0);
    private readonly QuaternionD?[] _wizardSamples = new QuaternionD?[5];

    private double _lastOutX = 0.5;
    private double _lastOutY = 0.5;
    private bool _hasLastOut;
    private long _lastSensorTsMs;

    public const double SoftDeadzoneRadius = 0.0014; // ~2.5px stability lock on 1080p!

    public bool IsCalibrated { get; private set; }
    public bool Enabled { get; set; }
    public int WizardStep { get; private set; } = -1;

    public void StartCalibrationWizard()
    {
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
            bool ok = Calibrate5Points(
                _wizardSamples[0]!.Value,
                _wizardSamples[1]!.Value,
                _wizardSamples[2]!.Value,
                _wizardSamples[3]!.Value,
                _wizardSamples[4]!.Value);
            if (ok) Enabled = true;
            return ok;
        }
        return false;
    }

    public bool Calibrate5Points(
        QuaternionD qCenter,
        QuaternionD qTopLeft,
        QuaternionD qTopRight,
        QuaternionD qBottomRight,
        QuaternionD qBottomLeft)
    {
        if (!BuildGravityLeveledBasis(qCenter.RotatePointingUnitY())) return false;

        var (txTL, tyTL) = ComputeScreenAngles(qTopLeft);
        var (txTR, tyTR) = ComputeScreenAngles(qTopRight);
        var (txBR, tyBR) = ComputeScreenAngles(qBottomRight);
        var (txBL, tyBL) = ComputeScreenAngles(qBottomLeft);

        double leftMean = 0.5 * (txTL + txBL);
        double rightMean = 0.5 * (txTR + txBR);
        double topMean = 0.5 * (tyTL + tyTR);
        double bottomMean = 0.5 * (tyBL + tyBR);

        // Enforce sane minimum angular span (>= 3 degrees) so accidental double-taps cannot explode sensitivity
        const double minSpan = 0.052;
        double horizFallback = Math.Max(minSpan, 0.5 * (Math.Abs(leftMean) + Math.Abs(rightMean)));
        double vertFallback = Math.Max(minSpan, 0.5 * (Math.Abs(topMean) + Math.Abs(bottomMean)));

        _leftSpan = leftMean < -minSpan ? Math.Abs(leftMean) : horizFallback;
        _rightSpan = rightMean > minSpan ? Math.Abs(rightMean) : horizFallback;
        _topSpan = topMean < -minSpan ? Math.Abs(topMean) : vertFallback;
        _bottomSpan = bottomMean > minSpan ? Math.Abs(bottomMean) : vertFallback;

        ResetFilterState();
        IsCalibrated = true;
        return true;
    }

    public void Recenter(QuaternionD newCenter)
    {
        if (BuildGravityLeveledBasis(newCenter.RotatePointingUnitY()))
        {
            ResetFilterState();
        }
    }

    public bool MapToScreenNormalized(
        QuaternionD qCurrent,
        double dtSec,
        out double normX,
        out double normY,
        out bool isOutOfBounds,
        long sensorTimestampMs = 0)
    {
        normX = 0.5;
        normY = 0.5;
        isOutOfBounds = false;
        if (!IsCalibrated) return false;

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

        double candX;
        if (oobX) { candX = Math.Clamp(rawX, 0.0, 1.0); _fx.SnapTo(candX); }
        else { candX = Math.Clamp(_fx.Filter(rawX, effDt), 0.0, 1.0); }

        double candY;
        if (oobY) { candY = Math.Clamp(rawY, 0.0, 1.0); _fy.SnapTo(candY); }
        else { candY = Math.Clamp(_fy.Filter(rawY, effDt), 0.0, 1.0); }

        // Soft Radial Hysteresis Deadzone: eliminates micro hand-tremor when hovering over small UI targets!
        if (_hasLastOut && !isOutOfBounds)
        {
            double dx = candX - _lastOutX;
            double dy = candY - _lastOutY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < SoftDeadzoneRadius)
            {
                normX = _lastOutX;
                normY = _lastOutY;
                return true;
            }
            if (dist < SoftDeadzoneRadius * 2.5)
            {
                double blend = (dist - SoftDeadzoneRadius) / (SoftDeadzoneRadius * 1.5);
                candX = _lastOutX + dx * blend;
                candY = _lastOutY + dy * blend;
            }
        }

        _lastOutX = candX;
        _lastOutY = candY;
        _hasLastOut = true;
        normX = candX;
        normY = candY;
        return true;
    }

    private void ResetFilterState()
    {
        _fx.Reset();
        _fy.Reset();
        _hasLastOut = false;
        _lastSensorTsMs = 0;
    }

    private bool BuildGravityLeveledBasis((double X, double Y, double Z) centerRay)
    {
        var ez = Norm(centerRay);
        if (Math.Abs(ez.Z) > 0.96) return false; // Phone pointing straight vertically at ceiling/floor
        var worldUp = (0.0, 0.0, 1.0);
        var ex = Norm(Cross(ez, worldUp));
        var eyDown = Norm(Cross(ez, ex));
        _ez = ez;
        _ex = ex;
        _eyDown = eyDown;
        return true;
    }

    private (double Tx, double Ty) ComputeScreenAngles(QuaternionD q)
    {
        var p = Norm(q.RotatePointingUnitY());
        double fwd = Dot(p, _ez);
        double right = Dot(p, _ex);
        double down = Dot(p, _eyDown);
        return (Math.Atan2(right, fwd), Math.Atan2(down, fwd));
    }

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        => (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static (double X, double Y, double Z) Norm((double X, double Y, double Z) v)
    {
        double m = Math.Sqrt(Dot(v, v));
        return m < 1e-12 ? (0, 1, 0) : (v.X / m, v.Y / m, v.Z / m);
    }
}
