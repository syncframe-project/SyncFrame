using System;
using SyncFrame.Core.Models;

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
        public void RotatePointingUnitY(out double rx, out double ry, out double rz)
        {
            Quat4 q = Normalized();
            rx = 2.0 * (q.X * q.Y - q.W * q.Z);
            ry = 1.0 - 2.0 * (q.X * q.X + q.Z * q.Z);
            rz = 2.0 * (q.Y * q.Z + q.W * q.X);
        }
    }

    /// <summary>
    /// Gravity-Leveled +Y Axis 5-Point Absolute Air-Mouse Solver (C# 5.0 WPF mirror of .NET 10 MagicInputHomography):
    /// - Immune to wrist roll (locks screen horizontal/vertical axes to gravity worldUp).
    /// - Piecewise bounded angular mapping around exact center (0,0) -> leaving monitor bounds NEVER shifts center!
    /// - Adaptive 0.42Hz One-Euro Filter + Soft Radial Deadzone (0.0014) -> rock-steady pointer!
    /// </summary>
    public sealed class MagicHomographySolver
    {
        private double _ezX = 0, _ezY = 1, _ezZ = 0;
        private double _exX = 1, _exY = 0, _exZ = 0;
        private double _eyX = 0, _eyY = 0, _eyZ = -1;

        private double _leftSpan = 0.32, _rightSpan = 0.32, _topSpan = 0.20, _bottomSpan = 0.20;
        private readonly Quat4[] _samples = new Quat4[5];
        private double _prevX, _prevDx, _prevY, _prevDy;
        private bool _initX, _initY;
        private double _lastOutX = 0.5, _lastOutY = 0.5;
        private bool _hasLastOut;
        private long _lastSensorTsMs;
        private long _clickFreezeUntilMs;
        public const long ClickFreezeDurationMs = 30;

        public const double SoftDeadzoneRadius = 0.0014;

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

        public void TriggerClickFreeze(long nowMs = 0)
        {
            long t = nowMs > 0 ? nowMs : Environment.TickCount;
            _clickFreezeUntilMs = t + ClickFreezeDurationMs;
        }

        public MonitorCalibrationEntry ExportCalibrationEntry(string monitorKey)
        {
            if (!IsCalibrated) return null;
            return new MonitorCalibrationEntry
            {
                MonitorKey = string.IsNullOrWhiteSpace(monitorKey) ? "PRIMARY" : monitorKey,
                EzX = _ezX, EzY = _ezY, EzZ = _ezZ,
                ExX = _exX, ExY = _exY, ExZ = _exZ,
                EyX = _eyX, EyY = _eyY, EyZ = _eyZ,
                LeftSpan = _leftSpan, RightSpan = _rightSpan,
                TopSpan = _topSpan, BottomSpan = _bottomSpan
            };
        }

        public bool ImportCalibrationEntry(MonitorCalibrationEntry entry)
        {
            if (entry == null || entry.LeftSpan <= 0.01 || entry.RightSpan <= 0.01 || entry.TopSpan <= 0.01 || entry.BottomSpan <= 0.01) return false;
            _ezX = entry.EzX; _ezY = entry.EzY; _ezZ = entry.EzZ;
            _exX = entry.ExX; _exY = entry.ExY; _exZ = entry.ExZ;
            _eyX = entry.EyX; _eyY = entry.EyY; _eyZ = entry.EyZ;
            _leftSpan = entry.LeftSpan; _rightSpan = entry.RightSpan;
            _topSpan = entry.TopSpan; _bottomSpan = entry.BottomSpan;
            IsCalibrated = true;
            ResetFilters();
            return true;
        }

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
            double rx, ry, rz;
            q.RotatePointingUnitY(out rx, out ry, out rz);
            if (BuildGravityBasis(rx, ry, rz)) ResetFilters();
        }

        public bool Calibrate5Points(Quat4 qCenter, Quat4 qTL, Quat4 qTR, Quat4 qBR, Quat4 qBL)
        {
            double cx, cy, cz;
            qCenter.RotatePointingUnitY(out cx, out cy, out cz);
            if (!BuildGravityBasis(cx, cy, cz)) return false;

            double txTL, tyTL, txTR, tyTR, txBR, tyBR, txBL, tyBL;
            ComputeAngles(qTL, out txTL, out tyTL);
            ComputeAngles(qTR, out txTR, out tyTR);
            ComputeAngles(qBR, out txBR, out tyBR);
            ComputeAngles(qBL, out txBL, out tyBL);

            double leftMean = 0.5 * (txTL + txBL);
            double rightMean = 0.5 * (txTR + txBR);
            double topMean = 0.5 * (tyTL + tyTR);
            double botMean = 0.5 * (tyBL + tyBR);

            const double minSpan = 0.052;
            double hFb = Math.Max(minSpan, 0.5 * (Math.Abs(leftMean) + Math.Abs(rightMean)));
            double vFb = Math.Max(minSpan, 0.5 * (Math.Abs(topMean) + Math.Abs(botMean)));

            _leftSpan = leftMean < -minSpan ? Math.Abs(leftMean) : hFb;
            _rightSpan = rightMean > minSpan ? Math.Abs(rightMean) : hFb;
            _topSpan = topMean < -minSpan ? Math.Abs(topMean) : vFb;
            _bottomSpan = botMean > minSpan ? Math.Abs(botMean) : vFb;

            ResetFilters();
            IsCalibrated = true;
            return true;
        }

        public bool MapToScreenNormalized(Quat4 qCur, double dtSec, out double normX, out double normY, long sensorTsMs = 0, double sensitivity = 1.0)
        {
            normX = 0.5; normY = 0.5;
            if (!IsCalibrated) return false;
            long nowTick = sensorTsMs > 0 ? sensorTsMs : Environment.TickCount;
            if (_hasLastOut && _clickFreezeUntilMs > 0 && nowTick < _clickFreezeUntilMs)
            {
                normX = _lastOutX;
                normY = _lastOutY;
                return true;
            }

            double effDt = dtSec;
            if (sensorTsMs > 0)
            {
                if (_lastSensorTsMs > 0 && sensorTsMs > _lastSensorTsMs)
                    effDt = Math.Max(0.004, Math.Min(0.12, (sensorTsMs - _lastSensorTsMs) / 1000.0));
                _lastSensorTsMs = sensorTsMs;
            }

            double tx, ty;
            ComputeAngles(qCur, out tx, out ty);

            double effSens = Math.Max(0.4, Math.Min(2.5, sensitivity <= 0.0 ? 1.0 : sensitivity));
            double rawX = tx < 0.0 ? 0.5 + 0.5 * (tx / _leftSpan) * effSens : 0.5 + 0.5 * (tx / _rightSpan) * effSens;
            double rawY = ty < 0.0 ? 0.5 + 0.5 * (ty / _topSpan) * effSens : 0.5 + 0.5 * (ty / _bottomSpan) * effSens;

            // Surgical edge-snap fix: clamp BEFORE FilterAxis so edges stay smooth (exact Unified-v2 speed & curve untouched!)
            double clampedX = Math.Max(0.0, Math.Min(1.0, rawX));
            double clampedY = Math.Max(0.0, Math.Min(1.0, rawY));

            double candX = Math.Max(0.0, Math.Min(1.0, FilterAxis(clampedX, effDt, ref _prevX, ref _prevDx, ref _initX)));
            double candY = Math.Max(0.0, Math.Min(1.0, FilterAxis(clampedY, effDt, ref _prevY, ref _prevDy, ref _initY)));

            if (_hasLastOut)
            {
                double dx = candX - _lastOutX;
                double dy = candY - _lastOutY;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < SoftDeadzoneRadius) { normX = _lastOutX; normY = _lastOutY; return true; }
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

        private void ResetFilters()
        {
            _initX = false; _initY = false; _hasLastOut = false; _lastSensorTsMs = 0;
        }

        private bool BuildGravityBasis(double cx, double cy, double cz)
        {
            Normalize3(ref cx, ref cy, ref cz);
            if (Math.Abs(cz) > 0.96) return false;
            // ex = norm(ez x worldUp(0,0,1)) = norm(cy, -cx, 0)
            double ex = cy, ey = -cx, ez = 0.0;
            Normalize3(ref ex, ref ey, ref ez);
            // eyDown = norm(ez x ex)
            double dx = cy * ez - cz * ey;
            double dy = cz * ex - cx * ez;
            double dz = cx * ey - cy * ex;
            Normalize3(ref dx, ref dy, ref dz);

            _ezX = cx; _ezY = cy; _ezZ = cz;
            _exX = ex; _exY = ey; _exZ = ez;
            _eyX = dx; _eyY = dy; _eyZ = dz;
            return true;
        }

        private void ComputeAngles(Quat4 q, out double tx, out double ty)
        {
            double px, py, pz;
            q.RotatePointingUnitY(out px, out py, out pz);
            Normalize3(ref px, ref py, ref pz);
            double fwd = px * _ezX + py * _ezY + pz * _ezZ;
            double right = px * _exX + py * _exY + pz * _exZ;
            double down = px * _eyX + py * _eyY + pz * _eyZ;
            tx = Math.Atan2(right, fwd);
            ty = Math.Atan2(down, fwd);
        }

        private static void Normalize3(ref double x, ref double y, ref double z)
        {
            double m = Math.Sqrt(x * x + y * y + z * z);
            if (m < 1e-12) { x = 0; y = 1; z = 0; }
            else { x /= m; y /= m; z /= m; }
        }

        private static double FilterAxis(double val, double dtSec, ref double prev, ref double prevD, ref bool init)
        {
            double dt = Math.Max(0.004, Math.Min(0.12, dtSec));
            if (!init) { init = true; prev = val; prevD = 0.0; return val; }
            double d = (val - prev) / dt;
            double aD = 1.0 / (1.0 + (1.0 / (2.0 * Math.PI * 1.0)) / dt);
            double ed = aD * d + (1.0 - aD) * prevD;
            double cutoff = 0.42 + 0.04 * Math.Abs(ed);
            double a = 1.0 / (1.0 + (1.0 / (2.0 * Math.PI * cutoff)) / dt);
            double f = a * val + (1.0 - a) * prev;
            prev = f; prevD = ed;
            return f;
        }
    }
}
