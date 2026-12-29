using System;
using System.Collections.Generic;

namespace SyncFrame.Audio
{
    public class AudioTrack
    {
        public string FileName { get; set; }
        public string FullRemotePath { get; set; }
        public string LocalCachePath { get; set; }
        public string FolderPath { get; set; }
        public string FolderName { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string Format { get; set; }
        public long DurationMs { get; set; }
        public long SizeBytes { get; set; }
        public string RemoteLrcPath { get; set; }
        public string SidecarCoverPath { get; set; }
        public bool HasLrc { get { return !string.IsNullOrEmpty(RemoteLrcPath); } }

        public AudioTrack()
        {
            FileName = "";
            FullRemotePath = "";
            LocalCachePath = "";
            FolderPath = "";
            FolderName = "";
            Title = "";
            Artist = "";
            Album = "";
            Format = "";
            RemoteLrcPath = "";
            SidecarCoverPath = "";
        }
    }

    public class AudioFolder
    {
        public string FolderPath { get; set; }
        public string DisplayName { get; set; }
        public int TrackCount { get; set; }
    }

    public class LrcWordSpan
    {
        public double TimeSec { get; set; }
        public string Text { get; set; }
    }

    public class LrcLine
    {
        public double TimeSec { get; set; }
        public string PrimaryText { get; set; }
        public string SecondaryText { get; set; }
        public List<LrcWordSpan> WordSpans { get; set; }
    }

    public class AudioTagMetadata
    {
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public byte[] CoverBytes { get; set; }
        public string DominantAccentHex { get; set; }
        public string EmbeddedLyrics { get; set; }
        public int BitrateKbps { get; set; }
        public int SampleRateHz { get; set; }
        public int BitDepth { get; set; }
        public double DurationSec { get; set; }

        public string BuildSpecsDisplay(string format)
        {
            System.Collections.Generic.List<string> parts = new System.Collections.Generic.List<string>();
            parts.Add(string.IsNullOrEmpty(format) ? "AUDIO" : format.ToUpperInvariant());
            if (BitrateKbps > 0) parts.Add(BitrateKbps + " kbps");
            if (SampleRateHz > 0) parts.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.#} kHz", SampleRateHz / 1000.0));
            if (BitDepth > 0) parts.Add(BitDepth + "-bit");
            if (parts.Count == 1) parts.Add("HI-RES");
            return string.Join(" • ", parts.ToArray());
        }
    }

    public class PhoneNowPlaying
    {
        public bool Active { get; set; }
        public bool IsPlaying { get; set; }
        public string PackageName { get; set; }
        public string ServiceLabel { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string ArtUrl { get; set; }
        public string MediaId { get; set; }
        public long PositionMs { get; set; }
        public long DurationMs { get; set; }

        public PhoneNowPlaying()
        {
            PackageName = "";
            ServiceLabel = "PHONE";
            Title = "";
            Artist = "";
            Album = "";
            ArtUrl = "";
            MediaId = "";
        }
    }

    public class AudioPlayerChoice
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string PathOrPackage { get; set; }
        public bool IsPhoneApp { get; set; }
    }
}
