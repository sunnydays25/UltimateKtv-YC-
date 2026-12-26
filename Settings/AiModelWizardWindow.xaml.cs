using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UltimateKtv
{
    /// <summary>
    /// 一鍵下載 / 驗證本地 AI 模型的精靈視窗。
    /// </summary>
    public partial class AiModelWizardWindow : Window
    {
        private CancellationTokenSource? _whisperCts;
        private CancellationTokenSource? _demucsCts;
        private bool _isClosing;
        private bool _isInitializingUrl = true;
        private string _initialDemucsUrl = string.Empty;

        private static readonly Brush InstalledBg = CreateFrozenBrush(0x1B, 0x2F, 0x1E);
        private static readonly Brush InstalledBorder = CreateFrozenBrush(0x4C, 0xAF, 0x50);
        private static readonly Brush InstalledText = CreateFrozenBrush(0x81, 0xC7, 0x84);

        private static readonly Brush MissingBg = CreateFrozenBrush(0x2F, 0x29, 0x18);
        private static readonly Brush MissingBorder = CreateFrozenBrush(0xFF, 0xA0, 0x00);
        private static readonly Brush MissingText = CreateFrozenBrush(0xFF, 0xD5, 0x4F);

        private static readonly Brush ErrorBg = CreateFrozenBrush(0x33, 0x1D, 0x1D);
        private static readonly Brush ErrorBorder = CreateFrozenBrush(0xEF, 0x53, 0x50);
        private static readonly Brush ErrorText = CreateFrozenBrush(0xFF, 0x8A, 0x80);

        private static readonly Brush AdviceGoodBg = CreateFrozenBrush(0x1B, 0x2C, 0x1F);
        private static readonly Brush AdviceGoodBorder = CreateFrozenBrush(0x38, 0x8E, 0x3C);
        private static readonly Brush AdviceGoodText = CreateFrozenBrush(0xA5, 0xD6, 0xA7);

        private static readonly Brush AdviceWarnBg = CreateFrozenBrush(0x2B, 0x25, 0x16);
        private static readonly Brush AdviceWarnBorder = CreateFrozenBrush(0x8D, 0x6E, 0x16);
        private static readonly Brush AdviceWarnText = CreateFrozenBrush(0xFF, 0xE0, 0x82);

        private static readonly Brush HintDefaultText = CreateFrozenBrush(0x94, 0xA3, 0xB8);

        public AiModelWizardWindow()
        {
            InitializeComponent();

            try
            {
                double maxAllowedHeight = SystemParameters.WorkArea.Height - 40;
                if (maxAllowedHeight > MinHeight)
                {
                    MaxHeight = maxAllowedHeight;
                    if (Height > maxAllowedHeight)
                        Height = maxAllowedHeight;
                }
            }
            catch
            {
                // 無法讀取 WorkArea 時沿用 XAML 預設高度
            }

            string modelsDir = AiModelCatalog.GetModelsDirectory();
            ModelsDirText.Text = modelsDir;

            string savedUrl = SettingsManager.Instance.CurrentSettings.HtDemucsModelUrl ?? string.Empty;
            _initialDemucsUrl = savedUrl.Trim();
            DemucsUrlTextBox.Text = savedUrl;
            _isInitializingUrl = false;
            UpdateDemucsUrlHint();
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await RefreshAllAsync();
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            _isClosing = true;
            _whisperCts?.Cancel();
            _demucsCts?.Cancel();
            PersistDemucsUrlIfChanged();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await RefreshAllAsync();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async Task RefreshAllAsync()
        {
            RefreshButton.IsEnabled = false;
            try
            {
                var hardware = await Task.Run(AiModelDownloader.DetectHardware);
                if (_isClosing) return;

                HardwareTotalRamText.Text = hardware.TotalRamGb > 0 ? $"{hardware.TotalRamGb:F1} GB" : "未知";
                HardwareAvailRamText.Text = hardware.AvailableRamGb > 0 ? $"{hardware.AvailableRamGb:F1} GB" : "未知";
                HardwareGpuText.Text = hardware.GpuName;
                HardwareAdviceText.Text = AiModelDownloader.BuildHardwareAdvice(hardware);

                bool canRunBoth = hardware.TotalRamGb >= 7.5;
                HardwareAdviceBorder.Background = canRunBoth ? AdviceGoodBg : AdviceWarnBg;
                HardwareAdviceBorder.BorderBrush = canRunBoth ? AdviceGoodBorder : AdviceWarnBorder;
                HardwareAdviceText.Foreground = canRunBoth ? AdviceGoodText : AdviceWarnText;

                RefreshInstalledBadge(AiModelCatalog.WhisperSmallQ5_1, WhisperStatusBadge, WhisperStatusText);
                RefreshInstalledBadge(AiModelCatalog.HtDemucsOnnx, DemucsStatusBadge, DemucsStatusText);
                UpdateDemucsUrlHint();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("AiModelWizardWindow.RefreshAllAsync failed", ex);
            }
            finally
            {
                if (!_isClosing)
                    RefreshButton.IsEnabled = true;
            }
        }

        private static void RefreshInstalledBadge(AiModelDescriptor model, Border badge, TextBlock text)
        {
            string path = AiModelCatalog.GetModelPath(model);
            if (File.Exists(path))
            {
                try
                {
                    long bytes = new FileInfo(path).Length;
                    badge.Background = InstalledBg;
                    badge.BorderBrush = InstalledBorder;
                    text.Foreground = InstalledText;
                    text.Text = $"✅ 已安裝 ({AiModelCatalog.FormatBytes(bytes)})";
                    return;
                }
                catch
                {
                    // 讀取檔案資訊失敗則顯示異常
                }
            }

            badge.Background = MissingBg;
            badge.BorderBrush = MissingBorder;
            text.Foreground = MissingText;
            text.Text = "⚠️ 尚未安裝";
        }

        private void DemucsUrlTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializingUrl) return;
            UpdateDemucsUrlHint();
        }

        private void UpdateDemucsUrlHint()
        {
            string customUrl = DemucsUrlTextBox.Text.Trim();
            string? envUrl = Environment.GetEnvironmentVariable(AiModelCatalog.HtDemucsEnvVar);

            if (string.IsNullOrEmpty(customUrl) && !string.IsNullOrWhiteSpace(envUrl))
            {
                DemucsUrlHintText.Text = "偵測到環境變數 KTV_HTDEMUCS_URL 已設定，將作為預設下載來源；也可直接貼上自訂網址覆蓋。";
                DemucsUrlHintText.Foreground = MissingText;
            }
            else
            {
                DemucsUrlHintText.Text = "支援環境變數 KTV_HTDEMUCS_URL 或自行貼上 ONNX 下載網址，也可點「開啟資料夾」手動放入 AiSidecar\\Models\\。";
                DemucsUrlHintText.Foreground = HintDefaultText;
            }
        }

        private void PersistDemucsUrlIfChanged()
        {
            string current = DemucsUrlTextBox.Text.Trim();
            if (string.Equals(current, _initialDemucsUrl, StringComparison.Ordinal))
                return;

            try
            {
                SettingsManager.Instance.CurrentSettings.HtDemucsModelUrl = current;
                SettingsManager.Instance.SaveSettings();
                _initialDemucsUrl = current;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Failed to persist HtDemucsModelUrl", ex);
            }
        }

        private async void WhisperDownloadButton_Click(object sender, RoutedEventArgs e)
        {
            var model = AiModelCatalog.WhisperSmallQ5_1;
            string url = AiModelCatalog.ResolveEffectiveUrl(model);
            await StartDownloadAsync(
                model,
                url,
                WhisperDownloadButton,
                WhisperCancelButton,
                WhisperVerifyButton,
                WhisperProgressBar,
                WhisperProgressText,
                WhisperStatusBadge,
                WhisperStatusText,
                () => _whisperCts,
                cts => _whisperCts = cts);
        }

        private void WhisperCancelButton_Click(object sender, RoutedEventArgs e)
        {
            _whisperCts?.Cancel();
            WhisperCancelButton.IsEnabled = false;
            WhisperProgressText.Text = "正在取消下載並清除暫存檔...";
        }

        private async void WhisperVerifyButton_Click(object sender, RoutedEventArgs e)
        {
            await VerifyModelAsync(
                AiModelCatalog.WhisperSmallQ5_1,
                WhisperVerifyButton,
                WhisperDownloadButton,
                WhisperProgressBar,
                WhisperProgressText,
                WhisperStatusBadge,
                WhisperStatusText);
        }

        private async void DemucsDownloadButton_Click(object sender, RoutedEventArgs e)
        {
            var model = AiModelCatalog.HtDemucsOnnx;
            string customUrl = DemucsUrlTextBox.Text.Trim();
            string effectiveUrl = AiModelCatalog.ResolveEffectiveUrl(model, customUrl);

            if (string.IsNullOrWhiteSpace(effectiveUrl))
            {
                DemucsProgressText.Text = "尚未設定 HT-Demucs 下載網址，請貼上 HTTPS 連結或手動放入資料夾。";
                MessageBox.Show(
                    "尚未設定 HT-Demucs (htdemucs.onnx) 的下載網址。\n\n請於輸入框貼上已驗證的 HTTPS ONNX 下載連結，或設定環境變數 KTV_HTDEMUCS_URL；也可點擊「開啟資料夾」手動放入 AiSidecar\\Models\\htdemucs.onnx。",
                    "需要下載網址",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (!AiModelDownloader.IsValidHttpsUrl(effectiveUrl, out _, out var urlError))
            {
                DemucsProgressText.Text = urlError ?? "無效的下載網址。";
                MessageBox.Show(urlError ?? "請輸入有效的 https:// 下載網址。", "網址無效", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            PersistDemucsUrlIfChanged();

            await StartDownloadAsync(
                model,
                effectiveUrl,
                DemucsDownloadButton,
                DemucsCancelButton,
                DemucsVerifyButton,
                DemucsProgressBar,
                DemucsProgressText,
                DemucsStatusBadge,
                DemucsStatusText,
                () => _demucsCts,
                cts => _demucsCts = cts);
        }

        private void DemucsCancelButton_Click(object sender, RoutedEventArgs e)
        {
            _demucsCts?.Cancel();
            DemucsCancelButton.IsEnabled = false;
            DemucsProgressText.Text = "正在取消下載並清除暫存檔...";
        }

        private async void DemucsVerifyButton_Click(object sender, RoutedEventArgs e)
        {
            await VerifyModelAsync(
                AiModelCatalog.HtDemucsOnnx,
                DemucsVerifyButton,
                DemucsDownloadButton,
                DemucsProgressBar,
                DemucsProgressText,
                DemucsStatusBadge,
                DemucsStatusText);
        }

        private async Task StartDownloadAsync(
            AiModelDescriptor model,
            string url,
            Button downloadButton,
            Button cancelButton,
            Button verifyButton,
            ProgressBar progressBar,
            TextBlock progressText,
            Border statusBadge,
            TextBlock statusText,
            Func<CancellationTokenSource?> getCts,
            Action<CancellationTokenSource?> setCts)
        {
            if (getCts() != null) return;

            var cts = new CancellationTokenSource();
            setCts(cts);

            downloadButton.IsEnabled = false;
            verifyButton.IsEnabled = false;
            cancelButton.Visibility = Visibility.Visible;
            cancelButton.IsEnabled = true;
            progressBar.IsIndeterminate = false;
            progressBar.Value = 0;
            progressText.Text = "準備連線...";

            var progress = new Progress<AiModelDownloadProgress>(p =>
            {
                if (_isClosing) return;

                if (p.Percentage.HasValue)
                {
                    progressBar.IsIndeterminate = false;
                    progressBar.Value = p.Percentage.Value;
                }
                else
                {
                    progressBar.IsIndeterminate = true;
                }

                if (p.Stage == "下載中")
                {
                    string received = AiModelCatalog.FormatBytes(p.BytesReceived);
                    string total = p.TotalBytes.HasValue && p.TotalBytes.Value > 0
                        ? AiModelCatalog.FormatBytes(p.TotalBytes.Value)
                        : "未知大小";
                    string pctText = p.Percentage.HasValue ? $"{p.Percentage.Value:F0}%" : "";
                    string speedText = p.SpeedBytesPerSecond > 0
                        ? $"{p.SpeedBytesPerSecond / (1024.0 * 1024.0):F1} MB/s"
                        : "計算中";
                    progressText.Text = string.IsNullOrEmpty(pctText)
                        ? $"下載中 · {received} / {total} · {speedText}"
                        : $"下載中 {pctText} · {received} / {total} · {speedText}";
                }
                else
                {
                    progressText.Text = p.Stage;
                }
            });

            try
            {
                string destDir = AiModelCatalog.GetModelsDirectory();
                string finalPath = await AiModelDownloader.DownloadModelAsync(model, url, destDir, progress, cts.Token);
                if (_isClosing) return;

                progressBar.IsIndeterminate = false;
                progressBar.Value = 100;
                progressText.Text = $"下載與驗證完成：{Path.GetFileName(finalPath)}";
                RefreshInstalledBadge(model, statusBadge, statusText);
                AppLogger.Log($"AI model downloaded successfully: {model.FileName}");
            }
            catch (OperationCanceledException)
            {
                if (_isClosing) return;
                progressBar.IsIndeterminate = false;
                progressBar.Value = 0;
                progressText.Text = "已取消下載（暫存檔已清除）";
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"AI model download failed ({model.FileName})", ex);
                if (_isClosing) return;

                progressBar.IsIndeterminate = false;
                progressText.Text = $"下載失敗：{ex.Message}";
                statusBadge.Background = ErrorBg;
                statusBadge.BorderBrush = ErrorBorder;
                statusText.Foreground = ErrorText;
                statusText.Text = "❌ 下載失敗";
                MessageBox.Show($"下載 {model.DisplayName} 失敗：\n{ex.Message}", "下載失敗", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                cts.Dispose();
                setCts(null);

                if (!_isClosing)
                {
                    downloadButton.IsEnabled = true;
                    verifyButton.IsEnabled = true;
                    cancelButton.Visibility = Visibility.Collapsed;
                    cancelButton.IsEnabled = true;
                }
            }
        }

        private async Task VerifyModelAsync(
            AiModelDescriptor model,
            Button verifyButton,
            Button downloadButton,
            ProgressBar progressBar,
            TextBlock progressText,
            Border statusBadge,
            TextBlock statusText)
        {
            verifyButton.IsEnabled = false;
            downloadButton.IsEnabled = false;
            progressBar.IsIndeterminate = true;
            progressText.Text = "正在計算 SHA256 驗證碼...";

            try
            {
                string filePath = AiModelCatalog.GetModelPath(model);
                var result = await AiModelDownloader.VerifyFileSha256Async(filePath, model.ExpectedSha256, CancellationToken.None);
                if (_isClosing) return;

                progressBar.IsIndeterminate = false;

                if (!result.Exists)
                {
                    progressBar.Value = 0;
                    progressText.Text = "尚未找到模型檔案，請先下載安裝或手動放入資料夾。";
                    RefreshInstalledBadge(model, statusBadge, statusText);
                    return;
                }

                string shortHash = result.ActualSha256.Length > 16
                    ? result.ActualSha256.Substring(0, 16) + "..."
                    : result.ActualSha256;

                if (result.HashMatched)
                {
                    progressBar.Value = 100;
                    statusBadge.Background = InstalledBg;
                    statusBadge.BorderBrush = InstalledBorder;
                    statusText.Foreground = InstalledText;
                    statusText.Text = $"✅ 已安裝 ({AiModelCatalog.FormatBytes(result.SizeBytes)})";

                    progressText.Text = string.IsNullOrWhiteSpace(model.ExpectedSha256)
                        ? $"檔案存在且可讀取（{AiModelCatalog.FormatBytes(result.SizeBytes)}，無內建雜湊基準）· SHA256: {shortHash}"
                        : $"SHA256 完整性驗證通過（{AiModelCatalog.FormatBytes(result.SizeBytes)}）· {shortHash}";
                }
                else
                {
                    progressBar.Value = 0;
                    statusBadge.Background = ErrorBg;
                    statusBadge.BorderBrush = ErrorBorder;
                    statusText.Foreground = ErrorText;
                    statusText.Text = "❌ 雜湊不符";
                    progressText.Text = $"完整性驗證失敗！檔案可能已損毀（實際：{shortHash}），建議重新下載。";
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"AI model verify failed ({model.FileName})", ex);
                if (!_isClosing)
                {
                    progressBar.IsIndeterminate = false;
                    progressText.Text = $"驗證時發生錯誤：{ex.Message}";
                }
            }
            finally
            {
                if (!_isClosing)
                {
                    verifyButton.IsEnabled = true;
                    downloadButton.IsEnabled = true;
                }
            }
        }

        private void OpenModelsFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string dir = AiModelCatalog.GetModelsDirectory();
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Failed to open AI Models directory", ex);
                MessageBox.Show($"無法開啟模型資料夾：{ex.Message}", "開啟失敗", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
