using System;

namespace SyncFrame.Services
{
    public struct Quat4
    {
        public double X, Y, Z, W;
        public Quat4(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }
        public static Quat4 Identity { get { return new Quat4(0, 0, 0, 1); } }
        public Quat4 Normalized()
        {
            double m = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
            return m < 1e-12 ? Identity : new Quat4(X / m, Y / m, Z / m, W / m);
        }
        public Quat4 Conjugate() { return new Quat4(-X, -Y, -Z, W); }
        public static Quat4 Multiply(Quat4 a, Quat4 b)
        {
            return new Quat4(
                a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
                a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
                a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
                a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
        }
        public void RotateForwardUnitZ(out double rx, out double ry, out double rz)
        {
            rx = 2.0 * (X * Z + W * Y);
            ry = 2.0 * (Y * Z - W * X);
            rz = 1.0 - 2.0 * (X * X + Y * Y);
        }
    }

    /// <summary>
    /// 5-Point Projective Homography Air-Mouse Solver (C# 5.0 WPF mirror of .NET 10 MagicInputHomography):
    /// Maps phone GAME_ROTATION_VECTOR quaternions directly onto monitor coordinates [0..1]
    /// with One-Euro smoothing and zero offscreen windup when leaving monitor bounds!
    /// </summary>
    public sealed class MagicHomographySolver
    {
        private Quat4 _centerRef = Quat4.Identity;
        private double[] _h = new double[] { 1, 0, 0.5, 0, 1, 0.5, 0, 0, 1 };
        private readonly Quat4[] _samples = new Quat4[5];
        private double _prevX, _prevDx, _prevY, _prevDy;
        private bool _initX, _initY;

        public bool IsCalibrated { get; private set; }
        public bool Enabled { get; set; }
        public int WizardStep { get; private set; }
        public Quat4 LastQuat { get; set; }

        public MagicHomographySolver()
        {
            WizardStep = -1;
            LastQuat = Quat4.Identity;
        }

        public void StartWizard() { WizardStep = 0; }
        public void CancelWizard() { WizardStep = -1; }

        public bool CaptureWizardPoint(Quat4 q)
        {
            if (WizardStep < 0 || WizardStep > 4) return false;
            _samples[WizardStep] = q.Normalized();
            WizardStep++;
            if (WizardStep >= 5)
            {
                WizardStep = -1;
                bool ok = Calibrate5Points(_samples[0], _samples[1], _samples[2], _samples[3], _samples[4]);
                if (ok) Enabled = true;
                return ok;
            }
            return false;
        }

        public void Recenter(Quat4 q)
        {
            _centerRef = q.Normalized();
            _initX = false;
            _initY = false;
        }

        public bool Calibrate5Points(Quat4 qCenter, Quat4 qTL, Quat4 qTR, Quat4 qBR, Quat4 qBL)
        {
            _centerRef = qCenter.Normalized();
            Quat4 inv = _centerRef.Conjugate();
            double u0, v0, u1, v1, u2, v2, u3, v3, uc, vc;
            if (!TryProject(inv, qTL, out u0, out v0)) return false;
            if (!TryProject(inv, qTR, out u1, out v1)) return false;
            if (!TryProject(inv, qBR, out u2, out v2)) return false;
            if (!TryProject(inv, qBL, out u3, out v3)) return false;
            if (!TryProject(inv, qCenter, out uc, out vc)) return false;

            double[,] pts = new double[,]
            {
                { u0, v0, 0.0, 0.0 },
                { u1, v1, 1.0, 0.0 },
                { u2, v2, 1.0, 1.0 },
                { u3, v3, 0.0, 1.0 },
                { uc, vc, 0.5, 0.5 }
            };
            double[] solved;
            if (!SolveHomography(pts, out solved)) return false;
            _h = solved;
            _initX = false;
            _initY = false;
            IsCalibrated = true;
            return true;
        }

        public bool MapToScreenNormalized(Quat4 qCur, double dtSec, out double normX, out double normY)
        {
            normX = 0.5; normY = 0.5;
            if (!IsCalibrated) return false;
            double u, v;
            if (!TryProject(_centerRef.Conjugate(), qCur, out u, out v)) return false;
            double denom = _h[6] * u + _h[7] * v + _h[8];
            if (Math.Abs(denom) < 1e-9) return false;

            double rawX = (_h[0] * u + _h[1] * v + _h[2]) / denom;
            double rawY = (_h[3] * u + _h[4] * v + _h[5]) / denom;

            if (rawX < 0.0 || rawX > 1.0)
            {
                normX = Math.Max(0.0, Math.Min(1.0, rawX));
                _prevX = normX; _prevDx = 0.0; _initX = true;
            }
            else normX = Math.Max(0.0, Math.Min(1.0, FilterAxis(rawX, dtSec, ref _prevX, ref _prevDx, ref _initX)));

            if (rawY < 0.0 || rawY > 1.0)
            {
                normY = Math.Max(0.0, Math.Min(1.0, rawY));
                _prevY = normY; _prevDy = 0.0; _initY = true;
            }
            else normY = Math.Max(0.0, Math.Min(1.0, FilterAxis(rawY, dtSec, ref _prevY, ref _prevDy, ref _initY)));
            return true;
        }

        private static double FilterAxis(double val, double dtSec, ref double prev, ref double prevD, ref bool init)
        {
            double dt = Math.Max(0.004, Math.Min(0.10, dtSec));
            if (!init) { init = true; prev = val; prevD = 0.0; return val; }
            double d = (val - prev) / dt;
            double aD = 1.0 / (1.0 + (1.0 / (2.0 * Math.PI * 1.0)) / dt);
            double ed = aD * d + (1.0 - aD) * prevD;
            double cutoff = 1.45 + 0.06 * Math.Abs(ed);
            double a = 1.0 / (1.0 + (1.0 / (2.0 * Math.PI * cutoff)) / dt);
            double f = a * val + (1.0 - a) * prev;
            prev = f; prevD = ed;
            return f;
        }

        private static bool TryProject(Quat4 invC, Quat4 s, out double u, out double v)
        {
            Quat4 rel = Quat4.Multiply(invC, s.Normalized());
            double rx, ry, rz;
            rel.RotateForwardUnitZ(out rx, out ry, out rz);
            if (rz <= 0.10) { u = 0; v = 0; return false; }
            u = rx / rz; v = ry / rz;
            return true;
        }

        private static bool SolveHomography(double[,] pts, out double[] h)
        {
            double[,] ata = new double[8, 8];
            double[] atb = new double[8];
            for (int k = 0; k < 5; k++)
            {
                double u = pts[k, 0], v = pts[k, 1], x = pts[k, 2], y = pts[k, 3];
                double[] r1 = new double[] { u, v, 1, 0, 0, 0, -x * u, -x * v };
                double[] r2 = new double[] { 0, 0, 0, u, v, 1, -y * u, -y * v };
                for (int i = 0; i < 8; i++)
                {
                    atb[i] += r1[i] * x + r2[i] * y;
                    for (int j = 0; j < 8; j++) ata[i, j] += r1[i] * r1[j] + r2[i] * r2[j];
                }
            }
            double[,] m = new double[8, 9];
            for (int i = 0; i < 8; i++) { for (int j = 0; j < 8; j++) m[i, j] = ata[i, j]; m[i, 8] = atb[i]; }
            for (int col = 0; col < 8; col++)
            {
                int piv = col; double mx = Math.Abs(m[col, col]);
                for (int r = col + 1; r < 8; r++) { double val = Math.Abs(m[r, col]); if (val > mx) { mx = val; piv = r; } }
                if (mx < 1e-12) { h = new double[] { 1, 0, 0.5, 0, 1, 0.5, 0, 0, 1 }; return false; }
                if (piv != col) { for (int c = col; c <= 8; c++) { double tmp = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = tmp; } }
                double diag = m[col, col];
                for (int c = col; c <= 8; c++) m[col, c] /= diag;
                for (int r = 0; r < 8; r++)
                {
                    if (r == col) continue;
                    double f = m[r, col];
                    for (int c = col; c <= 8; c++) m[r, c] -= f * m[col, c];
                }
            }
            h = new double[] { m[0, 8], m[1, 8], m[2, 8], m[3, 8], m[4, 8], m[5, 8], m[6, 8], m[7, 8], 1.0 };
            return true;
        }
    }
}
