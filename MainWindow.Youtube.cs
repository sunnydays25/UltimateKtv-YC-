using System;
using UltimateKtv.Playback;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YoutubeExplode;
using YoutubeExplode.Videos.Streams;

namespace UltimateKtv
{
    public partial class MainWindow
    {
        private CancellationTokenSource? _youtubePreviewCts;
        private static readonly ConcurrentDictionary<string, string> _youtubeStreamUrlCache = new();
        private YoutubeDownloadQueue? _youtubeQueue;
        private YoutubeDownloadJob? _youtubeShownJob;
        private bool _isAiProcessingYoutube;
        private int _lastTvLoadingPercent = -1;
        private string _lastTvLoadingStatus = string.Empty;

        /// <summary>YouTube 下載佇列；第一次使用時建立 (一定在 UI 執行緒，事件也回到 UI 執行緒)。</summary>
        private YoutubeDownloadQueue YoutubeQueue => _youtubeQueue ??= CreateYoutubeQueue();

        private YoutubeDownloadQueue CreateYoutubeQueue()
        {
            string cacheDir = YoutubeCacheDir();
            _ = Task.Run(() => CleanupOrphanYoutubeTempFiles(cacheDir));

            var queue = new YoutubeDownloadQueue(new YtDlpDownloader(_youtube), YoutubeCacheDir);
            queue.Changed += (_, _) => YoutubeQueue_Changed();
            queue.Progress += YoutubeQueue_Progress;
            queue.Completed += YoutubeQueue_Completed;
            queue.Failed += YoutubeQueue_Failed;
            queue.Cancelled += YoutubeQueue_Cancelled;
            return queue;
        }

        /// <summary>YouTube 下載快取資料夾 (設定的 YoutubeDownloadDir，相對路徑以程式目錄為準)。</summary>
        internal static string YoutubeCacheDir()
        {
            string cacheDir = SettingsManager.Instance.CurrentSettings.YoutubeDownloadDir;
            return Path.IsPathRooted(cacheDir) ? cacheDir : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, cacheDir);
        }

        private static readonly string[] OrphanYoutubeTempPatterns = { "*.part", "*.ytdl", "*.tmp.m4a" };
        private static readonly TimeSpan OrphanYoutubeTempMaxAge = TimeSpan.FromMinutes(10);

        /// <summary>清除 YouTube 下載目錄中超過 10 分鐘未更新的孤兒暫存檔 (*.part, *.ytdl, *.tmp.m4a)，略過使用中或鎖定檔案。</summary>
        internal static void CleanupOrphanYoutubeTempFiles(string? targetDir = null)
        {
            try
            {
                string cacheDir = string.IsNullOrWhiteSpace(targetDir) ? YoutubeCacheDir() : targetDir;
                if (string.IsNullOrWhiteSpace(cacheDir) || !Directory.Exists(cacheDir))
                    return;

                DateTime cutoffUtc = DateTime.UtcNow - OrphanYoutubeTempMaxAge;
                int deleted = 0;

                foreach (string pattern in OrphanYoutubeTempPatterns)
                {
                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(cacheDir, pattern, SearchOption.TopDirectoryOnly);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (string file in files)
                    {
                        try
                        {
                            if (File.GetLastWriteTimeUtc(file) < cutoffUtc)
                            {
                                File.Delete(file);
                                deleted++;
                            }
                        }
                        catch
                        {
                            // 略過使用中／被鎖定的檔案，避免影響進行中的下載或轉檔
                        }
                    }
                }

                if (deleted > 0)
                {
                    AppLogger.Log($"YouTube: Cleaned up {deleted} orphan temp file(s) from '{cacheDir}'.");
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("YouTube: Failed to clean up orphan temp files", ex);
            }
        }

        public object GetYoutubeDownloadQueueStatus()
        {
            return new { count = YoutubeQueue.WaitingCount, isDownloading = YoutubeQueue.IsDownloading };
        }

        internal static string FormatShortSongTitle(string? title, int maxLength = 20)
        {
            string cleaned = (title ?? string.Empty).Trim();
            if (cleaned.Length == 0) return "《未命名歌曲》";
            if (cleaned.Length > maxLength)
            {
                cleaned = cleaned.Substring(0, maxLength - 1) + "…";
            }
            return $"《{cleaned}》";
        }

        private void UpdateYoutubeDownloadQueueUI()
        {
            int remaining = YoutubeQueue.WaitingCount;
            HttpServer.BroadcastEvent("YoutubeQueueUpdate", new { count = remaining, isDownloading = IsDownloadingYoutube });

            if (YoutubeStatusText != null)
            {
                string currentTitle = FormatShortSongTitle(YoutubeQueue.Current?.Title ?? _youtubeShownJob?.Title);
                if (remaining > 0)
                {
                    YoutubeStatusText.Text = $" ⏳ 下載中：{currentTitle}（排隊 {remaining} 首）";
                    YoutubeStatusText.Visibility = Visibility.Visible;
                }
                else if (IsDownloadingYoutube)
                {
                    YoutubeStatusText.Text = $" ⏳ 下載中：{currentTitle}";
                    YoutubeStatusText.Visibility = Visibility.Visible;
                }
            }
        }

        /// <summary>
        /// 點 YouTube 影片：已在待播清單或下載佇列中 (以影片 ID 判斷) 時回傳 false。
        /// tappedOnScreen：在主控台點的 (不是手機)，下載完點歌時歌名從點的位置飛出，與一般點歌相同。
        /// insertFirst：插播，下載完 (或快取已有) 時排到待播清單第一首。
        /// </summary>
        internal bool DownloadYoutubeVideo(SongDisplayItem song, bool tappedOnScreen = false, bool insertFirst = false)
        {
            string videoId = YoutubeVideoId.Resolve(song.YoutubeId, song.SongId, song.FilePath);
            if (IsInWaitingList(song) || !YoutubeQueue.Enqueue(videoId, song.SongName, song.FilePath, song, insertFirst))
            {
                AppLogger.Log($"YouTube: '{song.SongName}' ({videoId}) is already in the waiting list or download queue, skipped.");
                // 主控台點的才提示 (手機由 API 回應處理)；插播時也是這裡，否則按了沒反應
                if (tappedOnScreen)
                    MarqueeAPI.ShowText(Loc.T("Youtube.AlreadyQueued", song.SongName), UltimateKtv.Enums.MarqueeDisplayDevice.ConsoleScreen);
                return false;
            }
            if (tappedOnScreen) RememberYoutubeOrderOrigin(videoId);
            return true;
        }

        private void YoutubeQueue_Changed()
        {
            IsDownloadingYoutube = YoutubeQueue.IsDownloading;
            if (!IsDownloadingYoutube)
            {
                _youtubeShownJob = null;
                CleanupDownloadUI();
                return;
            }

            // 開始下載新的一部：進度歸零並顯示進度
            var current = YoutubeQueue.Current;
            if (current != null && !ReferenceEquals(current, _youtubeShownJob))
            {
                _youtubeShownJob = current;
                YoutubeDownloadPercentage = 0;
                _lastTvLoadingPercent = 0;
                _lastTvLoadingStatus = string.Empty;
                if (YoutubeDownloadText != null) YoutubeDownloadText.Visibility = Visibility.Visible;
                // 下載狀態只顯示在 YouTube 頁上方；從其他頁點的 (例如我的最愛) 看不到，改用主控台跑馬燈提示
                if (YoutubeStatusPanel?.Visibility != Visibility.Visible)
                    MarqueeAPI.ShowText(Loc.T("Youtube.DownloadStarted", current.Title), UltimateKtv.Enums.MarqueeDisplayDevice.ConsoleScreen);
                if (string.IsNullOrEmpty(PlayingFilePath))
                {
                    string shortTitle = FormatShortSongTitle(current.Title);
                    _videoDisplayWindow?.ShowLoadingBanner($"⏳ 下載中：{shortTitle}", current.Title, 0);
                }
                DebugLog($"YouTube Download: Starting for {current.Title} ({current.VideoId})");
            }
            UpdateYoutubeDownloadQueueUI();
        }

        private void YoutubeQueue_Progress(object? sender, YoutubeDownloadProgressEventArgs e)
        {
            YoutubeDownloadPercentage = e.Percentage;

            int pct = (int)Math.Round(e.Percentage);
            string shortTitle = FormatShortSongTitle(e.Job.Title);
            string status = e.Status.Length > 0 ? e.Status : Loc.T("Youtube.DownloadingEllipsis");
            if (YoutubeStatusText != null)
            {
                int remaining = YoutubeQueue.WaitingCount;
                YoutubeStatusText.Text = remaining > 0
                    ? $" ⏳ 下載中：{shortTitle} {pct}%（排隊 {remaining} 首）"
                    : $" ⏳ 下載中：{shortTitle} {pct}%";
                YoutubeStatusText.Visibility = Visibility.Visible;
            }
            if (string.IsNullOrEmpty(PlayingFilePath))
            {
                if (pct != _lastTvLoadingPercent || !string.Equals(status, _lastTvLoadingStatus, StringComparison.Ordinal))
                {
                    _lastTvLoadingPercent = pct;
                    _lastTvLoadingStatus = status;
                    _videoDisplayWindow?.ShowLoadingBanner($"⏳ 下載中：{shortTitle} {pct}%", $"{e.Job.Title}\n{status}", e.Percentage);
                }
            }
            HttpServer.BroadcastEvent("YoutubeProgress", new { videoId = e.Job.VideoId, percentage = e.Percentage, status });
        }

        private void SearchWords_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter && YoutubeSearchBtn.Visibility == Visibility.Visible)
            {
                e.Handled = true;
                YoutubeSearchBtn_Click(sender, new RoutedEventArgs());
            }
        }

        private async void YoutubeQueue_Completed(object? sender, YoutubeDownloadCompletedEventArgs e)
        {
            if (e.Job.Tag is not SongDisplayItem song) return;
            try
            {
                song.FilePath = e.Job.FilePath;
                string recordId = SongLibrary.RecordYoutubeSong(e.Job.VideoId, song.SongName, e.Job.FilePath, song.Language, song.Volume,
                    VocalSwitch.YoutubeDefaultChannel(SettingsManager.Instance.CurrentSettings.YoutubeDefaultNoVocal));
                MarkYoutubeInHistory(e.Job.VideoId);

                int lengthSeconds = 0;
                if (!e.WasCached)
                {
                    DebugLog($"YouTube Download: Completed! Path: {e.Job.FilePath}");
                    HttpServer.BroadcastEvent("YoutubeComplete", new { videoId = e.Job.VideoId });

                    // 下載完就寫入長度，點唱紀錄列表不必等到播放才有長度
                    lengthSeconds = await YtDlpHelper.GetMediaDurationSecondsAsync(e.Job.FilePath);
                    if (lengthSeconds > 0 && !string.IsNullOrEmpty(recordId))
                    {
                        SongLibrary.UpdateYoutubeSongLength(recordId, lengthSeconds);
                        RefreshYoutubeSongLengthInLists(song.SongId, lengthSeconds);
                    }
                }
                else
                {
                    DebugLog($"YouTube: File already exists in cache: {e.Job.FilePath}");
                }

                // 待播清單的歌手欄顯示影片長度 (QueuedSong.Duration)：手機點歌沒有長度，下載完量的、或快取檔量的。
                // 複本：Tag 可能就是列表上的項目，不能改到列表的顯示
                if (lengthSeconds <= 0) lengthSeconds = YoutubeDuration.ParseSeconds(song.Duration);
                if (lengthSeconds <= 0 && e.WasCached) lengthSeconds = await YtDlpHelper.GetMediaDurationSecondsAsync(e.Job.FilePath);
                var ordered = song.Clone();
                ordered.Duration = YoutubeDuration.Format(lengthSeconds);

                // 依使用者體驗原則：
                // - 沒有正在播歌（閒置）：等 LRCLIB 歌詞 + 音準分析（最多 35 秒，絕不卡在 5 分鐘 Whisper）即盡快開播，全程顯示進度
                // - 正在播歌中：已有歌在播，可從容等背景 AI 完成（最多 3 分鐘）再排入待播清單
                bool isCurrentlyPlaying = !string.IsNullOrEmpty(PlayingFilePath);
                TimeSpan aiWaitTimeout = isCurrentlyPlaying ? TimeSpan.FromMinutes(3) : TimeSpan.FromSeconds(35);
                string shortTitle = FormatShortSongTitle(song.SongName);
                string aiProcessingStatus = isCurrentlyPlaying
                    ? $"⏳ 背景 AI 處理中：{shortTitle}（歌詞與音準，不影響目前播放）..."
                    : $"⏳ AI 處理中：{shortTitle}（搜尋歌詞與分析音準，約 15 秒）...";

                HttpServer.BroadcastEvent("YoutubeProgress", new { videoId = e.Job.VideoId, percentage = 99, status = aiProcessingStatus });
                if (YoutubeStatusText != null)
                {
                    YoutubeStatusText.Text = $" {aiProcessingStatus}";
                    YoutubeStatusText.Visibility = Visibility.Visible;
                }
                _isAiProcessingYoutube = true;
                if (!isCurrentlyPlaying)
                {
                    _videoDisplayWindow?.ShowLoadingBanner($"⏳ AI 處理中：{shortTitle}", $"{song.SongName}\n{aiProcessingStatus}", null);
                }

                try
                {
                    await Infrastructure.AiSidecarClient.Instance.EnqueueAndWaitAsync(
                        e.Job.FilePath,
                        song.SongName,
                        null,
                        lengthSeconds > 0 ? lengthSeconds : null,
                        aiWaitTimeout);
                }
                finally
                {
                    _isAiProcessingYoutube = false;
                    _videoDisplayWindow?.HideLoadingBanner();
                    if (YoutubeStatusText != null)
                    {
                        YoutubeStatusText.Text = string.Empty;
                        YoutubeStatusText.Visibility = Visibility.Collapsed;
                    }
                    UpdateYoutubeDownloadQueueUI();
                }

                _ = OrderSongAsync(ordered, OrderSource.YouTube, insertFirst: e.Job.InsertFirst,
                    origin: TakeYoutubeOrderOrigin(e.Job.VideoId));

                if (!e.WasCached && _currentQuickMethod == QuickMethod.YoutubeHistory)
                {
                    UpdateSearchWords(true, resetPage: false);
                }

                string cacheDir = YoutubeCacheDir();
                _ = Task.Run(() => CleanupOrphanYoutubeTempFiles(cacheDir));
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"YouTube: failed to order downloaded song '{song.SongName}'", ex);
            }
        }

        private void YoutubeQueue_Failed(object? sender, YoutubeDownloadFailedEventArgs e)
        {
            DebugLog($"YouTube Download: Error: {e.Error.Message}");
            if (!_isAiProcessingYoutube) _videoDisplayWindow?.HideLoadingBanner();
            HttpServer.BroadcastEvent("YoutubeError", new { videoId = e.Job.VideoId, message = e.Error.Message });
            TakeYoutubeOrderOrigin(e.Job.VideoId);
            if (e.Job.Tag is not SongDisplayItem song) return;

            // 對話框排到之後顯示，不擋住佇列下載下一部
            Dispatcher.BeginInvoke(() =>
            {
                // 空間不足不是影片的問題，不問要不要刪紀錄
                if (e.Error is LowDiskSpaceException)
                {
                    MessageBox.Show(e.Error.Message, Loc.T("Youtube.DownloadErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 點唱紀錄的編號 (Y0017)；我的最愛的 SongId 是影片 ID，可能也是 Y 開頭。
                // 紀錄可能已被刪除、編號又補給別部影片，所以要確認仍是這部影片的紀錄才問要不要刪
                if (YoutubeRecordId.IsValid(song.SongId) && SongLibrary.IsYoutubeHistoryOf(song.SongId, song.YoutubeId))
                {
                    var result = MessageBox.Show(Loc.T("Youtube.DownloadFailedRemove", e.Error.Message), Loc.T("Youtube.DownloadErrorTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (result == MessageBoxResult.Yes)
                    {
                        SongLibrary.DeleteYoutubeHistory(song.SongId, song.YoutubeId);
                        if (_currentQuickMethod == QuickMethod.YoutubeHistory)
                        {
                            UpdateSearchWords(true, resetPage: false);
                        }
                    }
                }
                else
                {
                    MessageBox.Show(Loc.T("Youtube.DownloadFailed", e.Error.Message), Loc.T("Common.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });
        }

        private void YoutubeQueue_Cancelled(object? sender, YoutubeDownloadJob job)
        {
            DebugLog("YouTube Download: Cancelled by user. Clearing queue.");
            if (!_isAiProcessingYoutube) _videoDisplayWindow?.HideLoadingBanner();
            _youtubeOrderOrigins.Clear();
            HttpServer.BroadcastEvent("YoutubeError", new { videoId = job.VideoId, message = Loc.T("Youtube.UserCancelled") });
        }

        /// <summary>
        /// Updates the "歌曲時間" cell (SingerName) of a YouTube history song in the cached results and the visible page.
        /// songId may be the history Id (e.g. "Y0017") or the video ID.
        /// </summary>
        private void RefreshYoutubeSongLengthInLists(string songId, int lengthSeconds)
        {
            if (string.IsNullOrEmpty(songId) || lengthSeconds <= 0) return;
            string lengthText = TimeSpan.FromSeconds(lengthSeconds).ToString(@"hh\:mm\:ss");
            string durationText = YoutubeDuration.Format(lengthSeconds);

            bool Matches(SongDisplayItem s) => s.IsYoutube && (s.SongId == songId || s.YoutubeId == songId);

            if (_quickMethodResultsCache.TryGetValue(QuickMethod.YoutubeHistory, out var cached) && cached != null)
            {
                foreach (var item in cached.Where(Matches)) { item.SingerName = lengthText; item.Duration = durationText; }
            }
            foreach (var item in _quickSongListPageItems.Where(Matches)) { item.SingerName = lengthText; item.Duration = durationText; }
        }

        /// <summary>剛記入點唱紀錄的影片：搜尋結果 (含目前這頁的縮圖格) 改成「點過」的框線，不必重新搜尋。</summary>
        private void MarkYoutubeInHistory(string videoId)
        {
            if (string.IsNullOrEmpty(videoId)) return;
            foreach (var item in _youtubeSearchResults.Concat(_youtubeGridPageItems).Where(s => s.IsYoutube && s.SongId == videoId))
                item.IsInYoutubeHistory = true;
        }

        /// <summary>刪除 YouTube 點唱紀錄與本機快取影片/AI 檔案（若正在播放會先切歌釋放檔案鎖，若在待播清單則一併移除）。</summary>
        private async void YoutubeHistoryDeleteButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if ((sender as FrameworkElement)?.DataContext is not SongDisplayItem songItem || string.IsNullOrEmpty(songItem.SongId))
                return;

            var result = MessageBox.Show(
                $"確定要刪除 YouTube 點唱紀錄「{songItem.SongName}」以及本機快取影片與 AI 檔案嗎？",
                "刪除確認",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
            {
                ClearSongGridsSelection();
                return;
            }

            string targetVideoId = YoutubeVideoId.Resolve(songItem.YoutubeId, songItem.SongId, songItem.FilePath);
            string targetFullPath = string.Empty;
            if (!string.IsNullOrWhiteSpace(songItem.FilePath))
            {
                try
                {
                    targetFullPath = Path.IsPathRooted(songItem.FilePath)
                        ? Path.GetFullPath(songItem.FilePath)
                        : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "YoutubeDownloads", songItem.FilePath));
                }
                catch { }
            }

            bool MatchesSong(string? songId, string? filePath)
            {
                if (!string.IsNullOrEmpty(targetVideoId) && !string.IsNullOrEmpty(songId) &&
                    string.Equals(songId, targetVideoId, StringComparison.OrdinalIgnoreCase))
                    return true;

                if (!string.IsNullOrWhiteSpace(filePath))
                {
                    if (!string.IsNullOrEmpty(targetFullPath))
                    {
                        try
                        {
                            if (string.Equals(Path.GetFullPath(filePath), targetFullPath, StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                        catch { }
                    }
                    if (!string.IsNullOrEmpty(targetVideoId) &&
                        filePath.IndexOf($"_{targetVideoId}.", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
                return false;
            }

            bool isCurrentlyPlaying =
                (_playback?.Current != null && MatchesSong(_playback.Current.SongId, _playback.Current.FilePath)) ||
                (!string.IsNullOrWhiteSpace(PlayingFilePath) && MatchesSong(null, PlayingFilePath));

            // 先從待播清單移除所有符合的項目
            if (_playback != null)
            {
                var queuedMatches = _playback.Snapshot.Where(q => MatchesSong(q.SongId, q.FilePath)).ToList();
                foreach (var q in queuedMatches)
                    RemoveSongFromList(q.Id, OrderSource.User);
            }

            AppLogger.Log($"User action: Delete YouTube history '{songItem.SongName}' (Id={songItem.SongId}, YoutubeId={songItem.YoutubeId}, isPlaying={isCurrentlyPlaying})");

            if (isCurrentlyPlaying)
            {
                // 先切歌/停止播放以釋放 Windows 對 .mp4 的檔案鎖
                SkipCurrentSong();
                await Task.Delay(250);
            }

            SongLibrary.DeleteYoutubeHistory(songItem.SongId, songItem.YoutubeId);

            if (_currentQuickMethod == QuickMethod.YoutubeHistory)
            {
                UpdateSearchWords(true, resetPage: false);
            }
            RefreshQueuedMarks();
            ClearSongGridsSelection();

            if (isCurrentlyPlaying)
            {
                MessageBox.Show(
                    $"已刪除「{songItem.SongName}」並切換至下一首。",
                    "刪除完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        /// <summary>重新命名 YouTube 點唱紀錄（同步更新資料庫與本機 .mp4 及所有衍生檔案）。</summary>
        private void YoutubeHistoryRenameButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if ((sender as FrameworkElement)?.DataContext is not SongDisplayItem songItem || string.IsNullOrEmpty(songItem.SongId))
                return;

            string? newName = ShowSimpleInputDialog("重新命名歌曲", "請輸入新的歌曲名稱：", songItem.SongName);
            if (string.IsNullOrWhiteSpace(newName) || string.Equals(newName.Trim(), songItem.SongName, StringComparison.Ordinal))
            {
                ClearSongGridsSelection();
                return;
            }

            AppLogger.Log($"User action: Rename YouTube history '{songItem.SongName}' -> '{newName.Trim()}' (Id={songItem.SongId}, YoutubeId={songItem.YoutubeId})");
            if (!SongLibrary.RenameYoutubeHistory(songItem.SongId, songItem.YoutubeId, newName.Trim(), out string err))
            {
                MessageBox.Show($"更名失敗：{err}", "更名失敗", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else if (_currentQuickMethod == QuickMethod.YoutubeHistory)
            {
                UpdateSearchWords(true, resetPage: false);
            }
            ClearSongGridsSelection();
        }

        private string? ShowSimpleInputDialog(string title, string prompt, string defaultValue)
        {
            var dialog = new Window
            {
                Title = title,
                Width = 560,
                MinWidth = 520,
                Height = 220,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
                Background = System.Windows.Media.Brushes.White
            };

            var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = prompt,
                FontSize = 15,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var textBox = new System.Windows.Controls.TextBox
            {
                Text = defaultValue ?? string.Empty,
                FontSize = 15,
                Height = 36,
                Padding = new Thickness(8, 6, 8, 6),
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 0, 0, 16)
            };
            textBox.SelectAll();
            panel.Children.Add(textBox);

            var btnPanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var okBtn = new System.Windows.Controls.Button
            {
                Content = "確定",
                MinWidth = 90,
                Height = 36,
                Padding = new Thickness(16, 4, 16, 4),
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsDefault = true,
                Margin = new Thickness(0, 0, 10, 0)
            };
            okBtn.Click += (_, _) => { dialog.DialogResult = true; dialog.Close(); };

            var cancelBtn = new System.Windows.Controls.Button
            {
                Content = "取消",
                MinWidth = 90,
                Height = 36,
                Padding = new Thickness(16, 4, 16, 4),
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsCancel = true
            };

            btnPanel.Children.Add(okBtn);
            btnPanel.Children.Add(cancelBtn);
            panel.Children.Add(btnPanel);

            dialog.Content = panel;
            dialog.Loaded += (_, _) => { textBox.Focus(); textBox.SelectAll(); };

            return dialog.ShowDialog() == true ? textBox.Text : null;
        }

        /// <summary>取消下載：停止目前這首並清空下載佇列。</summary>
        private void YoutubeCancelDownloadBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!IsDownloadingYoutube) return;
            AppLogger.Log($"User action: Cancel YouTube download (queued: {YoutubeQueue.WaitingCount})");
            YoutubeQueue.Cancel();
        }

        private void CleanupDownloadUI()
        {
            IsDownloadingYoutube = false;
            YoutubeDownloadPercentage = 0;
            _lastTvLoadingPercent = -1;
            _lastTvLoadingStatus = string.Empty;
            if (YoutubeDownloadText != null) YoutubeDownloadText.Visibility = Visibility.Collapsed;
            if (YoutubeStatusText != null) YoutubeStatusText.Visibility = Visibility.Collapsed;
            if (!_isAiProcessingYoutube) _videoDisplayWindow?.HideLoadingBanner();
            UpdateYoutubeDownloadQueueUI();
        }


        private void YoutubeThumbnail_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not SongDisplayItem song) return;

            // Single click orders it (Clone: 縮圖格是固定格子，換頁時內容會被改掉)
            DownloadYoutubeVideo(song.Clone(), tappedOnScreen: true);
        }

        private void YoutubeThumbnail_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not SongDisplayItem song) return;

            try
            {
                // Trigger preview via helper (Clone: 固定格子換頁時內容會被改掉)
                StartYoutubePreview(btn, song.Clone(), immediate: false);
            }
            catch (Exception ex)
            {
                DebugLog($"YouTube Preview Error for {song.SongId}: {ex.Message}");
            }
        }

        private async void StartYoutubePreview(Button btn, SongDisplayItem song, bool immediate)
        {
            _youtubePreviewCts?.Cancel();
            _youtubePreviewCts = new CancellationTokenSource();
            var token = _youtubePreviewCts.Token;

            try
            {
                if (!immediate)
                {
                    // Wait 0.3 seconds for hover
                    await Task.Delay(300);
                    if (token.IsCancellationRequested) return;
                }

                string streamUrl = string.Empty;

                if (_youtubeStreamUrlCache.TryGetValue(song.SongId, out var cachedUrl))
                {
                    streamUrl = cachedUrl;
                 }
                else
                {
                    string previewVideoId = YoutubeVideoId.Resolve(song.YoutubeId, song.SongId, song.FilePath);

                    // Primary engine: yt-dlp
                    if (!token.IsCancellationRequested)
                    {
                        streamUrl = await YtDlpHelper.GetPreviewStreamUrlAsync(previewVideoId, token) ?? string.Empty;
                    }

                    // Fallback engine: YoutubeExplode
                    if (string.IsNullOrEmpty(streamUrl) && !token.IsCancellationRequested && YoutubeVideoId.IsValid(previewVideoId))
                    {
                        try
                        {
                            var streamManifest = await _youtube.Videos.Streams.GetManifestAsync(previewVideoId);
                            var streamInfo = streamManifest.GetMuxedStreams()
                                .OrderBy(s => s.VideoResolution.Height)
                                .FirstOrDefault();

                            if (streamInfo != null)
                            {
                                streamUrl = streamInfo.Url;
                            }
                        }
                        catch { }
                    }

                    if (!string.IsNullOrEmpty(streamUrl) && !token.IsCancellationRequested)
                    {
                        if (_youtubeStreamUrlCache.Count > 100) _youtubeStreamUrlCache.Clear();
                        _youtubeStreamUrlCache[song.SongId] = streamUrl;
                    }
                }

                if (!string.IsNullOrEmpty(streamUrl))
                {
                    // Find the MediaElement and Image inside the button's template (refresh if needed or pass in)
                    var previewPlayer = btn.Template.FindName("PreviewPlayer", btn) as MediaElement;
                    var thumbnailImage = btn.Template.FindName("ThumbnailImage", btn) as Image;
                    var titleBorder = btn.Template.FindName("TitleBorder", btn) as Border;

                    if (previewPlayer != null)
                    {                        
                        // Hook up an event handler just once to catch MediaFailed errors from MediaElement
                        previewPlayer.MediaFailed -= PreviewPlayer_MediaFailed;
                        previewPlayer.MediaFailed += PreviewPlayer_MediaFailed;
                        previewPlayer.MediaOpened -= PreviewPlayer_MediaOpened;
                        previewPlayer.MediaOpened += PreviewPlayer_MediaOpened;

                        // Note: WPF MediaElement inherently has some buffering delay when playing HTTP streams
                        previewPlayer.Source = new Uri(streamUrl);
                        if (thumbnailImage != null) thumbnailImage.Visibility = Visibility.Collapsed;
                        if (titleBorder != null) titleBorder.Visibility = Visibility.Collapsed;
                        previewPlayer.Visibility = Visibility.Visible;
                        previewPlayer.Play();
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                DebugLog($"YouTube Preview Error for {song.SongId}: {ex.Message}");
            }
        }

        private void PreviewPlayer_MediaFailed(object? sender, ExceptionRoutedEventArgs e)
        {
            DebugLog($"PreviewPlayer_MediaFailed: {e.ErrorException?.Message}");
        }

        private void PreviewPlayer_MediaOpened(object sender, RoutedEventArgs e)
        {
            DebugLog($"PreviewPlayer_MediaOpened: Preview successfully opened and playing.");
        }

        private void YoutubeThumbnail_MouseLeave(object sender, MouseEventArgs e)
        {
            _youtubePreviewCts?.Cancel();
            if (sender is Button btn) StopYoutubePreview(btn);
        }

        /// <summary>
        /// 停止所有縮圖格的預覽影片。縮圖格是固定格子，換頁時要先停掉，否則新的一頁會留著上一頁的預覽。
        /// </summary>
        private void StopAllYoutubePreviews()
        {
            _youtubePreviewCts?.Cancel();
            foreach (var btn in FindVisualChildren<Button>(YoutubeThumbnailGrid))
            {
                if (btn.Template?.FindName("PreviewPlayer", btn) is MediaElement { Visibility: Visibility.Visible })
                {
                    StopYoutubePreview(btn);
                }
            }
        }

        private void StopYoutubePreview(Button btn)
        {
            var previewPlayer = btn.Template.FindName("PreviewPlayer", btn) as MediaElement;
            var thumbnailImage = btn.Template.FindName("ThumbnailImage", btn) as Image;
            var titleBorder = btn.Template.FindName("TitleBorder", btn) as Border;
            
            if (previewPlayer != null)
            {
                try
                {
                    // Call Close() first to properly instruct the underlying DirectShow/WMF graph 
                    // to release the HTTP stream instead of just nullifying it which causes SocketExceptions
                    previewPlayer.Stop();
                    previewPlayer.Close();
                    previewPlayer.Source = null;
                }
                catch (Exception)
                {
                    // Ignore background teardown errors
                }
                finally
                {
                    previewPlayer.Visibility = Visibility.Collapsed;
                    // Unhook events to prevent leaks
                    previewPlayer.MediaFailed -= PreviewPlayer_MediaFailed;
                    previewPlayer.MediaOpened -= PreviewPlayer_MediaOpened;
                }
            }
            
            if (thumbnailImage != null) thumbnailImage.Visibility = Visibility.Visible;
            if (titleBorder != null) titleBorder.Visibility = Visibility.Visible;
        }
    }
}
