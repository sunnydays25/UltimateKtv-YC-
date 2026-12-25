using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace UltimateKtv.Infrastructure
{
    public sealed record AiSongReadyResult(
        string VideoPath,
        string? AssPath,
        string? PitchPath,
        bool Completed,
        bool TimedOut);

    /// <summary>
    /// 主程式與 UltimateKtv.AiSidecar.exe 的輕量級橋接器。
    /// 採延遲啟動、單一背景進程、stdin JSON-Lines 通訊；任何失敗皆靜默紀錄，絕不影響點歌主流程。
    /// </summary>
    public sealed class AiSidecarClient : IDisposable
    {
        public static readonly TimeSpan DefaultWaitTimeout = TimeSpan.FromSeconds(45);

        public static AiSidecarClient Instance { get; } = new();

        /// <summary>當歌曲 AI 處理完成時觸發 (videoPath, assPath?)，供主程式於下次播放或即時重載字幕。</summary>
        public event Action<string, string?>? SongCompleted;

        /// <summary>當歌曲參考音高 (.pitch) 處理完成時觸發 (videoPath, pitchPath)，供主程式即時載入音準導引帶。</summary>
        public event Action<string, string?>? PitchCompleted;

        private readonly object _gate = new();
        private readonly HashSet<string> _enqueuedPaths = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<TaskCompletionSource<AiSongReadyResult>>> _waiters = new(StringComparer.OrdinalIgnoreCase);
        private Process? _process;
        private StreamWriter? _stdin;

        private AiSidecarClient() { }

        public async Task<AiSongReadyResult> EnqueueAndWaitAsync(
            string videoPath,
            string title,
            string? artist = null,
            double? durationSeconds = null,
            TimeSpan? timeout = null)
        {
            if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
            {
                return new AiSongReadyResult(videoPath ?? string.Empty, null, null, false, false);
            }

            string assPath = Path.ChangeExtension(videoPath, ".ass");
            string pitchPath = Path.ChangeExtension(videoPath, ".pitch");
            string metaPath = Path.ChangeExtension(videoPath, ".ai.json");
            // 僅當 .ai.json 與 .ass 皆已存在時才直接跳過；若缺少 .ass（例如前次逾時或查無歌詞）則重新觸發 AI
            if (File.Exists(metaPath) && File.Exists(assPath))
            {
                return new AiSongReadyResult(
                    videoPath,
                    assPath,
                    File.Exists(pitchPath) ? pitchPath : null,
                    Completed: true,
                    TimedOut: false);
            }

            TaskCompletionSource<AiSongReadyResult> tcs;
            bool enqueuedOrAlreadyPending = false;
            try
            {
                lock (_gate)
                {
                    // 若背景 Sidecar 進程已意外結束，清除過期的排隊紀錄以便重新啟動並補送任務
                    if (_process is { HasExited: true })
                    {
                        _enqueuedPaths.Clear();
                        _process.Dispose();
                        _process = null;
                        _stdin = null;
                    }

                    tcs = new TaskCompletionSource<AiSongReadyResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                    if (!_waiters.TryGetValue(videoPath, out var list))
                    {
                        list = new List<TaskCompletionSource<AiSongReadyResult>>();
                        _waiters[videoPath] = list;
                    }
                    list.Add(tcs);

                    if (_enqueuedPaths.Add(videoPath))
                    {
                        if (!EnsureStartedLocked())
                        {
                            _enqueuedPaths.Remove(videoPath);
                            list.Remove(tcs);
                            if (list.Count == 0) _waiters.Remove(videoPath);
                            return new AiSongReadyResult(
                                videoPath,
                                File.Exists(assPath) ? assPath : null,
                                File.Exists(pitchPath) ? pitchPath : null,
                                Completed: false,
                                TimedOut: false);
                        }

                        var payload = JsonConvert.SerializeObject(new
                        {
                            VideoPath = videoPath,
                            Title = title,
                            Artist = artist,
                            DurationSeconds = durationSeconds,
                            GenerateLyrics = true,
                            GenerateAccompaniment = false,
                            GeneratePitch = true,
                            ForceOverwriteAss = false
                        });

                        _stdin?.WriteLine(payload);
                        _stdin?.Flush();
                    }
                    enqueuedOrAlreadyPending = true;
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"AiSidecarClient: failed to enqueue '{title}'", ex);
                return new AiSongReadyResult(
                    videoPath,
                    File.Exists(assPath) ? assPath : null,
                    File.Exists(pitchPath) ? pitchPath : null,
                    Completed: false,
                    TimedOut: false);
            }

            if (!enqueuedOrAlreadyPending)
            {
                return new AiSongReadyResult(videoPath, null, null, false, false);
            }

            var waitTimeout = timeout ?? DefaultWaitTimeout;
            using var cts = new CancellationTokenSource(waitTimeout);
            var completedTask = await Task.WhenAny(tcs.Task, Task.Delay(Timeout.Infinite, cts.Token)).ConfigureAwait(false);
            if (completedTask == tcs.Task)
            {
                return await tcs.Task.ConfigureAwait(false);
            }

            lock (_gate)
            {
                if (_waiters.TryGetValue(videoPath, out var list))
                {
                    list.Remove(tcs);
                    if (list.Count == 0) _waiters.Remove(videoPath);
                }
            }

            AppLogger.LogInfo($"[AiSidecar] EnqueueAndWaitAsync timed out after {waitTimeout.TotalSeconds:F0}s for '{title}'; proceeding with playback.");
            return new AiSongReadyResult(
                videoPath,
                File.Exists(assPath) ? assPath : null,
                File.Exists(pitchPath) ? pitchPath : null,
                Completed: false,
                TimedOut: true);
        }

        public void EnqueueSong(string videoPath, string title, string? artist = null, double? durationSeconds = null)
        {
            if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return;

            // 僅當 .ai.json 與 .ass 皆已存在時才不重複排隊；缺少 .ass 時重新補跑 AI 產生字幕
            string assPath = Path.ChangeExtension(videoPath, ".ass");
            string metaPath = Path.ChangeExtension(videoPath, ".ai.json");
            if (File.Exists(metaPath) && File.Exists(assPath)) return;

            try
            {
                lock (_gate)
                {
                    if (_process is { HasExited: true })
                    {
                        _enqueuedPaths.Clear();
                        _process.Dispose();
                        _process = null;
                        _stdin = null;
                    }

                    if (!_enqueuedPaths.Add(videoPath)) return;
                    if (!EnsureStartedLocked())
                    {
                        _enqueuedPaths.Remove(videoPath);
                        return;
                    }

                    var payload = JsonConvert.SerializeObject(new
                    {
                        VideoPath = videoPath,
                        Title = title,
                        Artist = artist,
                        DurationSeconds = durationSeconds,
                        GenerateLyrics = true,
                        GenerateAccompaniment = true,
                        GeneratePitch = true,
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

            _process.EnableRaisingEvents = true;
            _process.Exited += (_, _) =>
            {
                List<KeyValuePair<string, List<TaskCompletionSource<AiSongReadyResult>>>> pending;
                lock (_gate)
                {
                    _enqueuedPaths.Clear();
                    pending = new List<KeyValuePair<string, List<TaskCompletionSource<AiSongReadyResult>>>>(_waiters);
                    _waiters.Clear();
                    _stdin = null;
                }
                foreach (var kv in pending)
                {
                    var res = new AiSongReadyResult(kv.Key, null, null, Completed: false, TimedOut: false);
                    foreach (var w in kv.Value) w.TrySetResult(res);
                }
                AppLogger.LogInfo("[AiSidecar] Sidecar process exited; cleared pending queue for auto-respawn.");
            };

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
                string? type = obj["type"]?.ToString();
                string? videoPath = obj["videoPath"]?.ToString();
                if (string.IsNullOrWhiteSpace(videoPath)) return;

                if (string.Equals(type, "completed", StringComparison.OrdinalIgnoreCase))
                {
                    string? assPath = obj["assPath"]?.ToString();
                    string? pitchPath = obj["pitchPath"]?.ToString();
                    bool lyricsGenerated = obj["lyricsGenerated"]?.Value<bool>() ?? false;
                    if (lyricsGenerated && !string.IsNullOrWhiteSpace(assPath))
                    {
                        AppLogger.LogInfo($"[AiSidecar] Lyrics ready for reload/next play: video='{videoPath}', ass='{assPath}'");
                    }
                    SongCompleted?.Invoke(videoPath, assPath);

                    if (!string.IsNullOrWhiteSpace(pitchPath) && File.Exists(pitchPath))
                    {
                        AppLogger.LogInfo($"[AiSidecar] Pitch track ready: video='{videoPath}', pitch='{pitchPath}'");
                        PitchCompleted?.Invoke(videoPath, pitchPath);
                    }
                }
                else if (string.Equals(type, "job_done", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(type, "failed", StringComparison.OrdinalIgnoreCase))
                {
                    string? assPath = obj["assPath"]?.ToString();
                    string? pitchPath = obj["pitchPath"]?.ToString();
                    bool completed = string.Equals(type, "job_done", StringComparison.OrdinalIgnoreCase);

                    List<TaskCompletionSource<AiSongReadyResult>>? waiters = null;
                    lock (_gate)
                    {
                        _enqueuedPaths.Remove(videoPath);
                        if (_waiters.TryGetValue(videoPath, out var list))
                        {
                            waiters = list;
                            _waiters.Remove(videoPath);
                        }
                    }

                    if (waiters is not null)
                    {
                        var result = new AiSongReadyResult(
                            videoPath,
                            !string.IsNullOrWhiteSpace(assPath) && File.Exists(assPath) ? assPath : null,
                            !string.IsNullOrWhiteSpace(pitchPath) && File.Exists(pitchPath) ? pitchPath : null,
                            Completed: completed,
                            TimedOut: false);
                        foreach (var tcs in waiters)
                        {
                            tcs.TrySetResult(result);
                        }
                    }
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
