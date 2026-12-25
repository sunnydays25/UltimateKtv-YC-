using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UltimateKtv.AiSidecar.Models;
using UltimateKtv.AiSidecar.Services;

namespace UltimateKtv.AiSidecar;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = Encoding.UTF8;
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        string ffmpegPath = args.Length > 0 && File.Exists(args[0])
            ? args[0]
            : Path.Combine(AppContext.BaseDirectory, "Tools", "ffmpeg.exe");

        using var worker = new AiPipelineWorker(ffmpegPath);
        var workerTask = worker.RunAsync(line => Console.WriteLine(line), cts.Token);

        // 透過 stdin 接收主程式傳來的 JSON-Lines 任務（每行一個 AiJobRequest）
        while (!cts.IsCancellationRequested)
        {
            string? line = await Console.In.ReadLineAsync(cts.Token);
            if (line is null) break;
            if (string.IsNullOrWhiteSpace(line)) continue;

            try
            {
                var req = JsonConvert.DeserializeObject<AiJobRequest>(line);
                if (req is not null)
                {
                    worker.Enqueue(req);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(JsonConvert.SerializeObject(new { type = "parse_error", error = ex.Message }));
            }
        }

        cts.Cancel();
        try { await workerTask; } catch (OperationCanceledException) { }
        return 0;
    }
}
