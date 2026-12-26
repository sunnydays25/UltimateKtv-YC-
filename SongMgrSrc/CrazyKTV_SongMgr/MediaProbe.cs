using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace CrazyKTV_SongMgr
{
    /// <summary>The 歌曲音量 range a feature accepts; values outside are pulled to the nearest end.</summary>
    struct VolumeRange
    {
        public int Min { get; }
        public int Max { get; }

        public VolumeRange(int min, int max) { Min = min; Max = max; }

        /// <summary>加歌 音量偵測 and 歌庫維護 音量平衡.</summary>
        public static readonly VolumeRange Library = new VolumeRange(10, 100);

        /// <summary>音量正規化 suggestions.</summary>
        public static readonly VolumeRange Normalize = new VolumeRange(5, 100);
    }

    /// <summary>
    /// Media probe: everything the program asks ffprobe / ffmpeg about a song file — how many audio
    /// streams it has, which 聲道 is the 伴唱, how long it is, its 重播增益 per track, and whether it decodes
    /// cleanly — plus the 歌曲音量 that follows from a 重播增益. Process start-up and output parsing live here only.
    /// </summary>
    static class MediaProbe
    {
        private static string FFmpegPath => Application.StartupPath + @"\Tools\ffmpeg.exe";
        private static string FFprobePath => Application.StartupPath + @"\Tools\ffprobe.exe";

        public class SongVolumeValue
        {
            public double GainDB { get; set; }
            public bool Success { get; set; }
            public string ErrorMessage { get; set; }
        }

        #region --- Running the tools ---

        /// <summary>Runs a tool to completion and returns the lines it wrote to stdout (or stderr), or null when it is missing.</summary>
        private static List<string> Run(string exe, string arguments, bool readStandardError)
        {
            if (!File.Exists(exe)) return null;

            using (Process p = new Process())
            {
                p.StartInfo.FileName = exe;
                p.StartInfo.Arguments = arguments;
                p.StartInfo.UseShellExecute = false;
                p.StartInfo.CreateNoWindow = true;
                p.StartInfo.RedirectStandardOutput = !readStandardError;
                p.StartInfo.RedirectStandardError = readStandardError;
                if (readStandardError) p.StartInfo.StandardErrorEncoding = Encoding.UTF8; else p.StartInfo.StandardOutputEncoding = Encoding.UTF8;
                p.Start();

                StreamReader reader = readStandardError ? p.StandardError : p.StandardOutput;
                List<string> lines = new List<string>();
                string line;
                while ((line = reader.ReadLine()) != null) lines.Add(line);
                p.WaitForExit();
                return lines;
            }
        }

        #endregion

        #region --- Streams, 聲道, duration ---

        /// <summary>Number of audio streams in the file (0 when ffprobe is missing or cannot read it).</summary>
        public static int AudioStreamCount(string file)
        {
            List<string> lines = Run(FFprobePath, (char)34 + file + (char)34 + " -show_entries stream=index,codec_type -of compact=p=0 -v 0", false);
            if (lines == null) return 0;

            int AudioCount = 0;
            Regex r = new Regex(@"\w+=audio");
            foreach (string line in lines)
            {
                if (r.IsMatch(line)) AudioCount += 1;
            }
            return AudioCount;
        }

        /// <summary>
        /// The 歌曲聲道 to store for the file: 1 stream → 1, 2 streams → 1 (or 2 with 雙音軌 track mode),
        /// 3 streams → 3, otherwise 0.
        /// </summary>
        public static string DetectTrack(string file) => TrackForStreams(AudioStreamCount(file));

        /// <summary>The 歌曲聲道 <see cref="DetectTrack"/> stores for a file with <paramref name="audioStreams"/> audio streams.</summary>
        public static string TrackForStreams(int audioStreams)
        {
            switch (audioStreams)
            {
                case 1:
                    return "1";
                case 2:
                    return Global.SongMgrSongTrackMode ? "2" : "1";
                case 3:
                    return "3";
                default:
                    return "0";
            }
        }

        /// <summary>Returns file duration in seconds via ffprobe, or 0 on failure.</summary>
        public static double Duration(string file)
        {
            double duration = 0;
            string args = string.Format("-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{0}\"", file);
            List<string> lines = Run(FFprobePath, args, false);
            if (lines != null)
            {
                double.TryParse(string.Join("\n", lines).Trim(),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out duration);
            }
            return duration;
        }

        /// <summary>
        /// <see cref="AudioStreamCount"/> and <see cref="Duration"/> from one ffprobe run, for a caller that needs both
        /// (each ffprobe start costs about 50 ms, more when the 歌庫 is on a network drive). AudioStreams is -1 when
        /// ffprobe is missing.
        /// </summary>
        public static (int AudioStreams, double Duration) StreamsAndDuration(string file)
        {
            List<string> lines = Run(FFprobePath, (char)34 + file + (char)34 + " -show_entries stream=index,codec_type:format=duration -of compact=p=0 -v 0", false);
            if (lines == null) return (-1, 0);   // ffprobe missing: unknown, so MeasureGain counts again and says why it cannot

            int audio = 0;
            double duration = 0;
            Regex r = new Regex(@"\w+=audio");
            foreach (string line in lines)
            {
                if (r.IsMatch(line))
                {
                    audio += 1;
                }
                else if (line.StartsWith("duration="))
                {
                    double.TryParse(line.Substring("duration=".Length).Trim(),
                        System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out duration);
                }
            }
            return (audio, duration);
        }

        /// <summary>True when ffmpeg decodes the whole file without reporting an error.</summary>
        public static bool VerifyFile(string file)
        {
            List<string> lines = Run(FFmpegPath, string.Format("-y -i \"{0}\" -v error -f null /dev/null", file), true);
            if (lines == null) return true;
            foreach (string line in lines)
            {
                if (!string.IsNullOrEmpty(line)) return false;
            }
            return true;
        }

        #endregion

        #region --- 重播增益 and 歌曲音量 ---

        /// <summary>What ffmpeg measures for a 伴唱: its -map argument and audio filter, or why it cannot.</summary>
        internal struct GainSource
        {
            public string Map;
            public string Filter;
            public string Error;
        }

        /// <summary>
        /// The stream / channel the player plays for 伴唱 <paramref name="track"/> of a file with
        /// <paramref name="audioStreams"/> audio streams (see <see cref="MeasureGain"/>).
        /// </summary>
        internal static GainSource PickGainSource(int audioStreams, int track, bool trackMode)
        {
            if (audioStreams <= 0)
            {
                return new GainSource { Error = "檔案沒有音軌或無法讀取" };
            }

            if (audioStreams <= 2 && (track < 1 || track > 2) || audioStreams >= 3 && (track < 1 || track > audioStreams))
            {
                return new GainSource { Error = string.Format("伴唱設為第 {0} 軌, 但檔案只有 {1} 條音軌", track, audioStreams) };
            }

            switch (audioStreams)
            {
                case 1:
                    // One stream carries 伴唱 and 原唱 on its two channels: left for track 1, right for track 2.
                    return new GainSource { Map = "-map 0:a:0", Filter = track == 1 ? "pan=mono|c0=c0,replaygain" : "pan=mono|c0=c1,replaygain" };
                case 2:
                    bool firstStream = (track == 1) == trackMode;
                    return new GainSource { Map = firstStream ? "-map 0:a:0" : "-map 0:a:1", Filter = "replaygain" };
                default:
                    return new GainSource { Map = string.Format("-map 0:a:{0}", track - 1), Filter = "replaygain" };
            }
        }

        /// <summary>Why ffmpeg gave no 重播增益: the last error it reported, or a hint when it reported none.</summary>
        static string FFmpegFailure(List<string> lines)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                string line = lines[i].Trim();
                if (line.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("matches no streams", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("No such file", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return "FFmpeg 無法分析音量: " + line;
                }
            }
            return "FFmpeg 沒有量出音量 (分析的片段可能沒有聲音)";
        }

        /// <summary>
        /// 重播增益 of the 伴唱 for <paramref name="track"/>, picking the stream / channel the player would play:
        ///   1 stream  – Track 1 left ch, Track 2 right ch (SongMgrSongTrackMode has no effect)
        ///   2 streams – Track 1: stream[1] normal / stream[0] TrackMode=True
        ///               Track 2: stream[0] normal / stream[1] TrackMode=True
        ///   ≥3 streams – audio stream SongTrack - 1 (player uses AudioTrack = SongTrack)
        /// A track the file does not have, a file without audio and an ffmpeg failure each say so in ErrorMessage.
        /// <paramref name="seekArgs"/>: optional input-seek args, e.g. "-ss 30 -t 60" for fast mode.
        /// <paramref name="audioStreams"/>: the file's audio stream count when the caller already has it from ffprobe;
        /// otherwise (-1) it is counted here, which costs one more ffprobe run.
        /// </summary>
        public static SongVolumeValue MeasureGain(string file, int track = 1, string seekArgs = "", int audioStreams = -1)
        {
            SongVolumeValue result = new SongVolumeValue { GainDB = 0, Success = false, ErrorMessage = "" };

            if (!File.Exists(FFmpegPath))
            {
                result.ErrorMessage = "找不到 FFmpeg 執行檔";
                return result;
            }

            if (audioStreams < 0 && !File.Exists(FFprobePath))
            {
                result.ErrorMessage = "找不到 FFprobe 執行檔";
                return result;
            }

            try
            {
                if (audioStreams < 0) audioStreams = AudioStreamCount(file);
                GainSource source = PickGainSource(audioStreams, track, Global.SongMgrSongTrackMode);
                if (source.Error != null)
                {
                    result.ErrorMessage = source.Error;
                    return result;
                }

                // seekArgs go BEFORE -i for fast input seeking (e.g. "-ss 30 -t 60")
                string args = string.Format(
                    "-hide_banner -nostats {0} -i \"{1}\" {2} -af \"{3}\" -vn -sn -dn -f null /dev/null",
                    seekArgs, file, source.Map, source.Filter);

                List<string> lines = Run(FFmpegPath, args, true);
                if (lines == null)
                {
                    result.ErrorMessage = "FFmpeg 執行失敗";
                    return result;
                }

                double GainDB = 0;
                bool matched = false;
                Regex gainline = new Regex(@"\[Parsed_replaygain_\d+.+?\] track_gain =");
                foreach (string line in lines)
                {
                    if (gainline.IsMatch(line))
                    {
                        GainDB = Convert.ToDouble(Regex.Replace(line, @"\[.+?\]|track_gain =|dB|/s", ""));
                        matched = true;
                    }
                }

                if (matched)
                {
                    result.GainDB = Math.Round(GainDB, 2);
                    result.Success = true;
                }
                else
                {
                    result.ErrorMessage = FFmpegFailure(lines);
                }
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.ErrorMessage = ex.Message;
            }
            return result;
        }

        /// <summary>The 歌曲音量 that brings a song with this 重播增益 to <paramref name="baseVolume"/> (not clamped).</summary>
        public static string SongVolume(int baseVolume, double gainDB)
        {
            return Convert.ToInt32(baseVolume * Math.Pow(10, gainDB / 20)).ToString();
        }

        /// <summary><see cref="SongVolume(int, double)"/> pulled into <paramref name="range"/>.</summary>
        public static string SongVolume(int baseVolume, double gainDB, VolumeRange range)
        {
            return Clamp(Convert.ToInt32(SongVolume(baseVolume, gainDB)), range).ToString();
        }

        public static int Clamp(int volume, VolumeRange range)
        {
            return Math.Max(range.Min, Math.Min(range.Max, volume));
        }

        #endregion
    }
}
