using System;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Scrcpy
{
    public static class EncoderProfiles
    {
        // MediaTek (MTK/Dimensity) VBR QP-capped H.264 options to prevent Sticky QP blur & CBR crashes
        public const string MtkAvcEncoderArgs =
            "--video-codec=h264 --video-encoder=c2.mtk.avc.encoder " +
            "--video-codec-options=profile=1,max-bframes=0,i-frame-interval=5,priority=0,bitrate-mode=1,video-qp-max=32";

        public static StreamQualityPlan Resolve(AppConfig cfg, DeviceCapabilities dev, ScrcpyCapabilities sc, string mode)
        {
            if (cfg == null) cfg = new AppConfig();
            if (dev == null) dev = new DeviceCapabilities();
            if (sc == null) sc = new ScrcpyCapabilities();

            StreamQualityPlan plan = new StreamQualityPlan();
            plan.RttMs = dev.ProbeRttMs;

            string picked = cfg.Quality;
            if (string.Equals(picked, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                if (dev.ProbeRttMs > 0)
                {
                    if (dev.ProbeRttMs <= 160) picked = "High";
                    else if (dev.ProbeRttMs <= 340) picked = "Balanced";
                    else picked = "Low";
                }
                else
                {
                    picked = "Balanced";
                }
            }
            plan.Preset = picked;

            string bitrateFps;
            if (picked == "Low")
            {
                bitrateFps = mode == "Mirror" ? "--video-bit-rate=3M --max-fps=30 --max-size=1280" : "--video-bit-rate=3M --max-fps=30";
            }
            else if (picked == "High")
            {
                bitrateFps = mode == "Desktop" ? "--video-bit-rate=16M --max-fps=60" : "--video-bit-rate=14M --max-fps=60";
            }
            else
            {
                bitrateFps = mode == "Desktop" ? "--video-bit-rate=10M --max-fps=60" : "--video-bit-rate=8M --max-fps=60";
            }

            bool applyMtk = cfg.MtkAutoFix && dev.IsMediaTek;
            bool useH265 = !applyMtk && cfg.UseH265 && sc.HasH265;
            plan.UsedMtkProfile = applyMtk;

            if (applyMtk)
            {
                plan.PrimaryVideoArgs = bitrateFps + " " + MtkAvcEncoderArgs;
                plan.Label = picked + " (MTK VBR H.264)";
            }
            else if (useH265)
            {
                plan.PrimaryVideoArgs = bitrateFps + " --video-codec=h265";
                plan.Label = picked + " (H.265)";
            }
            else
            {
                plan.PrimaryVideoArgs = bitrateFps + " --video-codec=h264";
                plan.Label = picked + " (H.264)";
            }

            plan.SafeH264Args = bitrateFps + " --video-codec=h264";
            plan.Rescue720Args = "--video-bit-rate=4M --max-fps=60 --video-codec=h264";
            if (cfg.Quality == "Auto" && dev.ProbeRttMs > 0)
            {
                plan.Label = "Auto -> " + plan.Label + " (" + dev.ProbeRttMs + "ms)";
            }
            return plan;
        }
    }
}
