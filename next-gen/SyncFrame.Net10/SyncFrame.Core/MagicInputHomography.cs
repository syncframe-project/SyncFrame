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

    public static QuaternionD FromYawPitch(double yawRad, double pitchRad)
    {
        double cy = Math.Cos(yawRad * 0.5), sy = Math.Sin(yawRad * 0.5);
        double cp = Math.Cos(pitchRad * 0.5), sp = Math.Sin(pitchRad * 0.5);
        // Yaw around +Y, Pitch around +X
        return new QuaternionD(sp * cy, cp * sy, -sp * sy, cp * cy).Normalized();
    }

    public (double Rx, double Ry, double Rz) RotateForwardUnitZ()
    {
        // Rotate vector (0, 0, 1) by unit quaternion q
        double rx = 2.0 * (X * Z + W * Y);
        double ry = 2.0 * (Y * Z - W * X);
        double rz = 1.0 - 2.0 * (X * X + Y * Y);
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

    public OneEuroFilterD(double minCutoff = 1.35, double beta = 0.05, double dCutoff = 1.0)
    {
        _minCutoff = minCutoff;
        _beta = beta;
        _dCutoff = dCutoff;
    }

    public void Reset() => _initialized = false;

    public double Filter(double value, double dtSec)
    {
        double dt = Math.Clamp(dtSec, 0.004, 0.10);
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
/// 5-Point Absolute Air-Mouse Screen Calibration Engine (.NET 10):
/// Uses `GAME_ROTATION_VECTOR` quaternions (no magnetometer interference from laptop metal!)
/// and solves a 3x3 Projective Homography from 5 screen targets (Center + 4 Corners).
/// Moving the phone outside the monitor clamps output to [0..1] WITHOUT ever mutating
/// the reference quaternion or homography — returning to monitor center ALWAYS lands at (0.5, 0.5)!
/// </summary>
public sealed class MagicInputHomography
{
    private QuaternionD _centerRef = QuaternionD.Identity;
    private double[] _h = [1, 0, 0.5, 0, 1, 0.5, 0, 0, 1];
    private readonly OneEuroFilterD _fx = new();
    private readonly OneEuroFilterD _fy = new();

    public bool IsCalibrated { get; private set; }
    public bool Enabled { get; set; }

    public bool Calibrate5Points(
        QuaternionD qCenter,
        QuaternionD qTopLeft,
        QuaternionD qTopRight,
        QuaternionD qBottomRight,
        QuaternionD qBottomLeft)
    {
        _centerRef = qCenter.Normalized();
        var invCenter = _centerRef.Conjugate();

        if (!TryProjectTangent(invCenter, qTopLeft, out double u0, out double v0)) return false;
        if (!TryProjectTangent(invCenter, qTopRight, out double u1, out double v1)) return false;
        if (!TryProjectTangent(invCenter, qBottomRight, out double u2, out double v2)) return false;
        if (!TryProjectTangent(invCenter, qBottomLeft, out double u3, out double v3)) return false;
        if (!TryProjectTangent(invCenter, qCenter, out double uc, out double vc)) return false;

        // Solve 5-point least-squares DLT projective homography H * [u, v, 1]^T ~ [x, y, 1]^T
        (double u, double v, double x, double y)[] pts =
        [
            (u0, v0, 0.0, 0.0),
            (u1, v1, 1.0, 0.0),
            (u2, v2, 1.0, 1.0),
            (u3, v3, 0.0, 1.0),
            (uc, vc, 0.5, 0.5),
        ];

        if (!SolveHomographyLeastSquares(pts, out double[] hSolved))
            return false;

        _h = hSolved;
        _fx.Reset();
        _fy.Reset();
        IsCalibrated = true;
        return true;
    }

    public void Recenter(QuaternionD newCenter)
    {
        _centerRef = newCenter.Normalized();
        _fx.Reset();
        _fy.Reset();
    }

    public bool MapToScreenNormalized(
        QuaternionD qCurrent,
        double dtSec,
        out double normX,
        out double normY,
        out bool isOutOfBounds)
    {
        normX = 0.5;
        normY = 0.5;
        isOutOfBounds = false;
        if (!IsCalibrated) return false;

        var invCenter = _centerRef.Conjugate();
        if (!TryProjectTangent(invCenter, qCurrent, out double u, out double v))
        {
            isOutOfBounds = true;
            return false;
        }

        double denom = _h[6] * u + _h[7] * v + _h[8];
        if (Math.Abs(denom) < 1e-9) { isOutOfBounds = true; return false; }

        double rawX = (_h[0] * u + _h[1] * v + _h[2]) / denom;
        double rawY = (_h[3] * u + _h[4] * v + _h[5]) / denom;

        isOutOfBounds = rawX < 0.0 || rawX > 1.0 || rawY < 0.0 || rawY > 1.0;

        // Smooth unclamped coordinates, then clamp ONLY the final cursor output!
        // Thus leaving monitor bounds NEVER corrupts calibration upon re-entry!
        double smX = _fx.Filter(rawX, dtSec);
        double smY = _fy.Filter(rawY, dtSec);
        normX = Math.Clamp(smX, 0.0, 1.0);
        normY = Math.Clamp(smY, 0.0, 1.0);
        return true;
    }

    private static bool TryProjectTangent(QuaternionD invCenter, QuaternionD sample, out double u, out double v)
    {
        var qRel = QuaternionD.Multiply(invCenter, sample.Normalized());
        var (rx, ry, rz) = qRel.RotateForwardUnitZ();
        if (rz <= 0.10) { u = 0; v = 0; return false; }
        u = rx / rz;
        v = ry / rz;
        return true;
    }

    private static bool SolveHomographyLeastSquares((double u, double v, double x, double y)[] pts, out double[] h)
    {
        // Build normal equations (A^T A) * p = A^T b for 8 unknowns (h8 = 1)
        double[,] ata = new double[8, 8];
        double[] atb = new double[8];

        foreach (var (u, v, x, y) in pts)
        {
            double[] r1 = [u, v, 1, 0, 0, 0, -x * u, -x * v];
            double[] r2 = [0, 0, 0, u, v, 1, -y * u, -y * v];
            AccumulateRow(ata, atb, r1, x);
            AccumulateRow(ata, atb, r2, y);
        }

        if (!SolveLinearSystem8x8(ata, atb, out double[] p))
        {
            h = [1, 0, 0.5, 0, 1, 0.5, 0, 0, 1];
            return false;
        }
        h = [p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], 1.0];
        return true;
    }

    private static void AccumulateRow(double[,] ata, double[] atb, double[] row, double rhs)
    {
        for (int i = 0; i < 8; i++)
        {
            atb[i] += row[i] * rhs;
            for (int j = 0; j < 8; j++) ata[i, j] += row[i] * row[j];
        }
    }

    private static bool SolveLinearSystem8x8(double[,] a, double[] b, out double[] x)
    {
        const int n = 8;
        double[,] m = new double[n, n + 1];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++) m[i, j] = a[i, j];
            m[i, n] = b[i];
        }

        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            double maxAbs = Math.Abs(m[col, col]);
            for (int r = col + 1; r < n; r++)
            {
                double val = Math.Abs(m[r, col]);
                if (val > maxAbs) { maxAbs = val; pivot = r; }
            }
            if (maxAbs < 1e-12) { x = new double[n]; return false; }

            if (pivot != col)
            {
                for (int c = col; c <= n; c++) (m[col, c], m[pivot, c]) = (m[pivot, c], m[col, c]);
            }

            double diag = m[col, col];
            for (int c = col; c <= n; c++) m[col, c] /= diag;

            for (int r = 0; r < n; r++)
            {
                if (r == col) continue;
                double f = m[r, col];
                for (int c = col; c <= n; c++) m[r, c] -= f * m[col, c];
            }
        }

        x = new double[n];
        for (int i = 0; i < n; i++) x[i] = m[i, n];
        return true;
    }
}
