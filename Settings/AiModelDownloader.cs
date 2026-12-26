using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace UltimateKtv
{
    /// <summary>本機硬體資訊摘要。</summary>
    public sealed record SystemHardwareInfo(
        double TotalRamGb,
        double AvailableRamGb,
        string GpuName);

    /// <summary>模型下載進度資訊。</summary>
    public sealed record AiModelDownloadProgress(
        long BytesReceived,
        long? TotalBytes,
        double SpeedBytesPerSecond,
        double? Percentage,
        string Stage);

    /// <summary>
    /// AI 模型硬體偵測、HTTPS 串流下載與 SHA256 完整性驗證服務。
    /// 無 WPF 相依性，可供單元測試專案直接連結使用。
    /// </summary>
    public static class AiModelDownloader
    {
        private const string DisplayAdapterRegistryPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
        private const double BytesPerGb = 1024.0 * 1024.0 * 1024.0;
        private const int StreamBufferSize = 81_920;
        private const int ProgressReportIntervalMs = 150;

        private static readonly HttpClient SharedHttpClient = CreateDefaultHttpClient();

        private static HttpClient CreateDefaultHttpClient()
        {
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 10,
                AutomaticDecompression = System.Net.DecompressionMethods.None,
                PooledConnectionLifetime = TimeSpan.FromMinutes(10)
            };
            var client = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UltimateKtv-ModelWizard/2.2");
            return client;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        /// <summary>
        /// 偵測本機記憶體與顯示卡名稱（使用 Win32 GlobalMemoryStatusEx 與登錄檔查詢，不需額外 WMI 套件）。
        /// </summary>
        public static SystemHardwareInfo DetectHardware()
        {
            double totalRamGb = 0;
            double availableRamGb = 0;

            try
            {
                var status = new MEMORYSTATUSEX
                {
                    dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>()
                };
                if (GlobalMemoryStatusEx(ref status))
                {
                    totalRamGb = Math.Round(status.ullTotalPhys / BytesPerGb, 2);
                    availableRamGb = Math.Round(status.ullAvailPhys / BytesPerGb, 2);
                }
            }
            catch
            {
                // 忽略偵測失敗，維持 0 供介面提示
            }

            string gpuName = DetectGpuName();
            return new SystemHardwareInfo(totalRamGb, availableRamGb, gpuName);
        }

        /// <summary>依本機記憶體回傳模型執行建議文字。</summary>
        public static string BuildHardwareAdvice(SystemHardwareInfo hardware)
        {
            ArgumentNullException.ThrowIfNull(hardware);

            if (hardware.TotalRamGb <= 0)
                return "無法取得系統記憶體資訊，請手動確認硬體規格。";

            // 實體 8 GB 在 Windows 上常見可用總量約 7.7~7.9 GB；實體 4 GB 約 3.7~3.9 GB
            if (hardware.TotalRamGb >= 7.5)
                return "系統建議：適合執行 Whisper 語音轉錄與 HT-Demucs AI 人聲分離。";

            if (hardware.TotalRamGb >= 3.5)
                return "系統建議：適合 Whisper 語音轉錄；記憶體低於 8GB，不建議執行 HT-Demucs。";

            return "系統建議：記憶體低於 4GB，執行 AI 模型可能會較吃力。";
        }

        private static string DetectGpuName()
        {
            try
            {
                using var baseKey = Registry.LocalMachine.OpenSubKey(DisplayAdapterRegistryPath, writable: false);
                if (baseKey == null)
                    return "未知顯示卡";

                var dedicatedOrPrimary = new List<string>();
                var basicAdapters = new List<string>();

                foreach (string subKeyName in baseKey.GetSubKeyNames())
                {
                    // 只讀取 4 位數子機碼 (0000, 0001...)，略過 Properties 等無權限機碼
                    if (subKeyName.Length != 4)
                        continue;
                    bool allDigits = true;
                    foreach (char c in subKeyName)
                    {
                        if (!char.IsDigit(c))
                        {
                            allDigits = false;
                            break;
                        }
                    }
                    if (!allDigits)
                        continue;

                    try
                    {
                        using var adapterKey = baseKey.OpenSubKey(subKeyName, writable: false);
                        string? desc = adapterKey?.GetValue("DriverDesc") as string;
                        if (string.IsNullOrWhiteSpace(desc))
                            continue;

                        desc = desc.Trim();
                        if (desc.Contains("Basic Display Adapter", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!basicAdapters.Contains(desc, StringComparer.OrdinalIgnoreCase))
                                basicAdapters.Add(desc);
                        }
                        else
                        {
                            if (!dedicatedOrPrimary.Contains(desc, StringComparer.OrdinalIgnoreCase))
                                dedicatedOrPrimary.Add(desc);
                        }
                    }
                    catch
                    {
                        // 單一子機碼無法讀取時繼續偵測其他介面卡
                    }
                }

                if (dedicatedOrPrimary.Count > 0)
                    return string.Join(" / ", dedicatedOrPrimary);

                if (basicAdapters.Count > 0)
                    return string.Join(" / ", basicAdapters);
            }
            catch
            {
                // 權限不足或登錄檔異常時安全回退
            }

            return "未知顯示卡";
        }

        /// <summary>驗證下載網址是否為有效的 HTTPS URL。</summary>
        public static bool IsValidHttpsUrl(string? url, out Uri? uri, out string? errorMessage)
        {
            uri = null;
            if (string.IsNullOrWhiteSpace(url))
            {
                errorMessage = "下載網址不可為空。";
                return false;
            }

            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed) || string.IsNullOrWhiteSpace(parsed.Host))
            {
                errorMessage = "下載網址格式不正確，請輸入完整的 https:// 網址。";
                return false;
            }

            if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "基於安全性考量，僅允許使用 https:// 下載網址。";
                return false;
            }

            uri = parsed;
            errorMessage = null;
            return true;
        }

        /// <summary>
        /// 透過 HTTPS 串流下載模型檔案至 &lt;dest&gt;.tmp，驗證 SHA256 後原子替換目標檔案；失敗或取消時自動刪除暫存檔。
        /// </summary>
        public static Task<string> DownloadModelAsync(
            AiModelDescriptor model,
            string url,
            string destDir,
            IProgress<AiModelDownloadProgress>? progress,
            CancellationToken ct)
            => DownloadModelAsync(model, url, destDir, progress, ct, httpClient: null);

        /// <summary>
        /// 支援注入自訂 HttpClient 的下載多載（供單元測試離線驗證下載、雜湊比對與暫存檔清理）。
        /// </summary>
        public static async Task<string> DownloadModelAsync(
            AiModelDescriptor model,
            string url,
            string destDir,
            IProgress<AiModelDownloadProgress>? progress,
            CancellationToken ct,
            HttpClient? httpClient)
        {
            ArgumentNullException.ThrowIfNull(model);
            if (string.IsNullOrWhiteSpace(destDir))
                throw new ArgumentException("目標資料夾路徑不可為空。", nameof(destDir));

            if (string.IsNullOrWhiteSpace(model.FileName) ||
                !string.Equals(Path.GetFileName(model.FileName), model.FileName, StringComparison.Ordinal))
            {
                throw new ArgumentException("模型檔案名稱不合法。", nameof(model));
            }

            if (!IsValidHttpsUrl(url, out var targetUri, out var urlError) || targetUri == null)
                throw new ArgumentException(urlError ?? "無效的下載網址。", nameof(url));

            Directory.CreateDirectory(destDir);
            string finalPath = Path.Combine(destDir, model.FileName);
            string tmpPath = finalPath + ".tmp";

            var client = httpClient ?? SharedHttpClient;
            TryDeleteFile(tmpPath);

            try
            {
                progress?.Report(new AiModelDownloadProgress(0, model.ExpectedBytes > 0 ? model.ExpectedBytes : null, 0, 0, "連線中..."));

                using var request = new HttpRequestMessage(HttpMethod.Get, targetUri);
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

                if (response.RequestMessage?.RequestUri != null &&
                    !string.Equals(response.RequestMessage.RequestUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("下載網址被重新導向至非 HTTPS 位址，已中止下載。");
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"伺服器回應錯誤：HTTP {(int)response.StatusCode} ({response.ReasonPhrase})");
                }

                long? totalBytes = response.Content.Headers.ContentLength;
                if (!totalBytes.HasValue && model.ExpectedBytes > 0)
                    totalBytes = model.ExpectedBytes;

                long bytesReceived = 0;
                string actualSha256;
                var stopwatch = Stopwatch.StartNew();
                long lastReportMs = -ProgressReportIntervalMs;

                using (var incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                await using (var responseStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                await using (var fileStream = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, StreamBufferSize, useAsync: true))
                {
                    byte[] buffer = new byte[StreamBufferSize];
                    int read;
                    while ((read = await responseStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                    {
                        await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                        incrementalHash.AppendData(buffer, 0, read);
                        bytesReceived += read;

                        long elapsedMs = stopwatch.ElapsedMilliseconds;
                        if (elapsedMs - lastReportMs >= ProgressReportIntervalMs)
                        {
                            lastReportMs = elapsedMs;
                            double speed = elapsedMs > 0 ? bytesReceived / (elapsedMs / 1000.0) : 0;
                            double? pct = totalBytes.HasValue && totalBytes.Value > 0
                                ? Math.Min(100.0, bytesReceived * 100.0 / totalBytes.Value)
                                : null;
                            progress?.Report(new AiModelDownloadProgress(bytesReceived, totalBytes, speed, pct, "下載中"));
                        }
                    }

                    await fileStream.FlushAsync(ct).ConfigureAwait(false);
                    byte[] hashBytes = incrementalHash.GetHashAndReset();
                    actualSha256 = Convert.ToHexString(hashBytes).ToLowerInvariant();
                }

                ct.ThrowIfCancellationRequested();

                progress?.Report(new AiModelDownloadProgress(bytesReceived, totalBytes ?? bytesReceived, 0, 100.0, "驗證完整性中..."));

                if (!string.IsNullOrWhiteSpace(model.ExpectedSha256))
                {
                    string expected = model.ExpectedSha256.Trim().ToLowerInvariant();
                    if (!string.Equals(actualSha256, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        TryDeleteFile(tmpPath);
                        throw new InvalidDataException(
                            $"模型檔案 SHA256 驗證失敗，已刪除暫存檔。\n預期：{expected}\n實際：{actualSha256}");
                    }
                }
                else if (bytesReceived <= 0)
                {
                    TryDeleteFile(tmpPath);
                    throw new InvalidDataException("下載的模型檔案大小為 0 位元組，已刪除暫存檔。");
                }

                File.Move(tmpPath, finalPath, overwrite: true);
                progress?.Report(new AiModelDownloadProgress(bytesReceived, bytesReceived, 0, 100.0, "下載完成"));
                return finalPath;
            }
            catch
            {
                TryDeleteFile(tmpPath);
                throw;
            }
        }

        /// <summary>
        /// 計算本機檔案大小與 SHA256，並與預期雜湊比對。
        /// 若 expectedSha256 為空，只要檔案存在即回傳 HashMatched = true。
        /// </summary>
        public static async Task<(bool Exists, long SizeBytes, string ActualSha256, bool HashMatched)> VerifyFileSha256Async(
            string filePath,
            string? expectedSha256,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return (false, 0L, string.Empty, false);

            long sizeBytes;
            string actualSha256;

            await using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, StreamBufferSize, useAsync: true))
            {
                sizeBytes = fs.Length;
                byte[] hashBytes = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
                actualSha256 = Convert.ToHexString(hashBytes).ToLowerInvariant();
            }

            bool hashMatched = string.IsNullOrWhiteSpace(expectedSha256) ||
                               string.Equals(actualSha256, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);

            return (true, sizeBytes, actualSha256, hashMatched);
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // 清理暫存檔失敗時不蓋掉原始例外
            }
        }
    }
}
