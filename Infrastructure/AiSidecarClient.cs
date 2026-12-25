using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace UltimateKtv.Infrastructure
{
    /// <summary>
    /// 主程式與 UltimateKtv.AiSidecar.exe 的輕量級橋接器。
    /// 採延遲啟動、單一背景進程、stdin JSON-Lines 通訊；任何失敗皆靜默紀錄，絕不影響點歌主流程。
    /// </summary>
    public sealed class AiSidecarClient : IDisposable
    {
        public static AiSidecarClient Instance { get; } = new();

        /// <summary>當歌曲 AI 處理完成時觸發 (videoPath, assPath?)，供主程式於下次播放或即時重載字幕。</summary>
        public event Action<string, string?>? SongCompleted;

        private readonly object _gate = new();
        private Process? _process;
        private StreamWriter? _stdin;

        private AiSidecarClient() { }

        public void EnqueueSong(string videoPath, string title, string? artist = null, double? durationSeconds = null)
        {
            if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return;

            // 若已有 .ai.json 紀錄則不重複排隊
            string metaPath = Path.ChangeExtension(videoPath, ".ai.json");
            if (File.Exists(metaPath)) return;

            try
            {
                lock (_gate)
                {
                    if (!EnsureStartedLocked()) return;

                    var payload = JsonConvert.SerializeObject(new
                    {
                        VideoPath = videoPath,
                        Title = title,
                        Artist = artist,
                        DurationSeconds = durationSeconds,
                        GenerateLyrics = true,
                        GenerateAccompaniment = false,
                        GeneratePitch = false,
                        ForceOverwriteAss = false
                    });

                    _stdin?.WriteLine(payload);
                    _stdin?.Flush();
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"AiSidecarClient: failed to enqueue '{title}'", ex);
            }
        }

        private bool EnsureStartedLocked()
        {
            if (_process is { HasExited: false } && _stdin is not null) return true;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string sidecarExe = Path.Combine(baseDir, "AiSidecar", "UltimateKtv.AiSidecar.exe");
            if (!File.Exists(sidecarExe))
            {
                return false;
            }

            string ffmpegPath = Path.Combine(baseDir, "Tools", "ffmpeg.exe");
            var psi = new ProcessStartInfo
            {
                FileName = sidecarExe,
                Arguments = File.Exists(ffmpegPath) ? $"\"{ffmpegPath}\"" : string.Empty,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            _process = Process.Start(psi);
            if (_process is null) return false;

            _stdin = _process.StandardInput;
            _process.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    AppLogger.LogInfo($"[AiSidecar] {e.Data}");
                    HandleSidecarEvent(e.Data);
                }
            };
            _process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    AppLogger.LogError($"[AiSidecar STDERR] {e.Data}");
                }
            };
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
            return true;
        }

        private void HandleSidecarEvent(string jsonLine)
        {
            try
            {
                var obj = JObject.Parse(jsonLine);
                if (!string.Equals(obj["type"]?.ToString(), "completed", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                string? videoPath = obj["videoPath"]?.ToString();
                string? assPath = obj["assPath"]?.ToString();
                bool lyricsGenerated = obj["lyricsGenerated"]?.Value<bool>() ?? false;
                if (!string.IsNullOrWhiteSpace(videoPath))
                {
                    if (lyricsGenerated && !string.IsNullOrWhiteSpace(assPath))
                    {
                        AppLogger.LogInfo($"[AiSidecar] Lyrics ready for reload/next play: video='{videoPath}', ass='{assPath}'");
                    }
                    SongCompleted?.Invoke(videoPath, assPath);
                }
            }
            catch
            {
                // 非預期 JSON 格式靜默忽略，不影響主程式
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                try { _stdin?.Close(); } catch { }
                try
                {
                    if (_process is { HasExited: false })
                    {
                        _process.Kill(entireProcessTree: true);
                    }
                }
                catch { }
                _process?.Dispose();
                _process = null;
                _stdin = null;
            }
        }
    }
}
