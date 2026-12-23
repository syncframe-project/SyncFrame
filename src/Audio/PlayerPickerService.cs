using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;

namespace SyncFrame.Audio
{
    public static class PlayerPickerService
    {
        public static List<AudioPlayerChoice> DetectPcPlayers()
        {
            List<AudioPlayerChoice> list = new List<AudioPlayerChoice>();
            list.Add(new AudioPlayerChoice { Id = "BuiltIn", Name = "SyncFrame Native FLAC Engine", PathOrPackage = "BuiltIn", IsPhoneApp = false });

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            string[,] cands = new string[,]
            {
                { "foobar2000",   Path.Combine(pf, "foobar2000\\foobar2000.exe") },
                { "foobar2000",   Path.Combine(pf86, "foobar2000\\foobar2000.exe") },
                { "MusicBee",     Path.Combine(pf86, "MusicBee\\MusicBee.exe") },
                { "MusicBee",     Path.Combine(pf, "MusicBee\\MusicBee.exe") },
                { "AIMP",         Path.Combine(pf86, "AIMP\\AIMP.exe") },
                { "AIMP",         Path.Combine(pf, "AIMP\\AIMP.exe") },
                { "PotPlayer",    Path.Combine(pf, "DAUM\\PotPlayer\\PotPlayerMini64.exe") },
                { "VLC Media Player", Path.Combine(pf, "VideoLAN\\VLC\\vlc.exe") },
                { "VLC Media Player", Path.Combine(pf86, "VideoLAN\\VLC\\vlc.exe") },
                { "MediaMonkey",  Path.Combine(pf86, "MediaMonkey 5\\MediaMonkey.exe") },
                { "MPV Player",   Path.Combine(local, "Programs\\mpv\\mpv.exe") }
            };

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cands.GetLength(0); i++)
            {
                string name = cands[i, 0];
                string path = cands[i, 1];
                if (File.Exists(path) && seen.Add(name))
                {
                    list.Add(new AudioPlayerChoice { Id = path, Name = name, PathOrPackage = path, IsPhoneApp = false });
                }
            }
            return list;
        }

        public static List<AudioPlayerChoice> DetectPhoneMusicApps(AdbRunner adb, string target)
        {
            List<AudioPlayerChoice> list = new List<AudioPlayerChoice>();
            if (adb == null || string.IsNullOrWhiteSpace(target)) return list;

            AdbResult r = adb.Shell(target, "pm list packages -3 2>/dev/null", 3000);
            if (!r.Success || string.IsNullOrWhiteSpace(r.Output)) return list;
            string raw = r.Output;

            string[,] known = new string[,]
            {
                { "Flick Player",   "flick" },
                { "PurePlayer",     "pureplayer" },
                { "Poweramp",       "com.maxmpz.audioplayer" },
                { "Musicolet",      "in.krosbits.musicolet" },
                { "Salt Player",    "com.salt.music" },
                { "Oto Music",      "com.piyush.music" },
                { "Symfonium",      "app.symfonik.music.player" },
                { "Neutron Player", "com.neutroncode.mp" },
                { "UAPP (USB DAC)", "com.extreamsd.usbaudioplayerpro" },
                { "Hiby Music",     "com.hiby.music" },
                { "FiiO Music",     "com.fiio.music" },
                { "Spotify",        "com.spotify.music" },
                { "YouTube Music",  "com.google.android.apps.youtube.music" },
                { "AIMP Mobile",    "com.aimp.player" },
                { "VLC Mobile",     "org.videolan.vlc" },
                { "Namida",         "com.msobhy.namida" },
                { "Auxio",          "org.oxycblt.auxio" },
                { "Retro Music",    "code.name.monkey.retromusic" }
            };

            string[] pkgs = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int p = 0; p < pkgs.Length; p++)
            {
                string pkg = pkgs[p].Trim();
                if (pkg.StartsWith("package:", StringComparison.OrdinalIgnoreCase)) pkg = pkg.Substring(8).Trim();
                if (string.IsNullOrEmpty(pkg)) continue;

                for (int k = 0; k < known.GetLength(0); k++)
                {
                    if (pkg.IndexOf(known[k, 1], StringComparison.OrdinalIgnoreCase) >= 0 && added.Add(pkg))
                    {
                        list.Add(new AudioPlayerChoice { Id = "PHONE:" + pkg, Name = known[k, 0], PathOrPackage = pkg, IsPhoneApp = true });
                        break;
                    }
                }
            }
            return list;
        }

        public static bool LaunchExternalPcPlayer(string exePath, string localAudioFile)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath) || string.IsNullOrEmpty(localAudioFile)) return false;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = exePath, Arguments = "\"" + localAudioFile + "\"", UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }
    }
}
