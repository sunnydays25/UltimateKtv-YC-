using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UltimateKtv;

namespace UltimateKtv;

public class HttpServer : IDisposable
{
	/// <summary>手機指令對主程式的操作 (切到 UI 執行緒)；伺服器啟動前設定。</summary>
	public RemoteControl Remote = null!;
	private MainWindow? _mainWindow;

	private IWebHost? _webHost;
	private readonly string _ipAddress;
	private readonly int _port;
	private readonly Dictionary<string, ApiEndpoint> _api;

	// SSE (Server-Sent Events) support for real-time notifications
	private static readonly List<HttpResponse> _sseClients = new List<HttpResponse>();
	private static readonly object _sseClientsLock = new object();

	// Singleton instance for broadcasting events
	public static HttpServer? Instance { get; private set; }

	/// <summary>
	/// Gets the server URL for external access
	/// </summary>
	public string ServerUrl
	{
		get
		{
			string localIp = GetLocalIPAddress();
			return $"http://{(_ipAddress == "0.0.0.0" || _ipAddress == "127.0.0.1" ? localIp : _ipAddress)}:{_port}";
		}
	}

	public HttpServer(string ipAddress, int port)
	{
		_ipAddress = ipAddress;
		_port = port;
		_api = CreateApi();
	}

	/// <summary>
	/// The port actually bound by the running server (may differ from settings if the configured port was in use)
	/// </summary>
	public int Port => _port;

	/// <summary>
	/// The port to show to users: the running server's port, or the configured port if no server is running
	/// </summary>
	public static int CurrentPort => Instance?.Port ?? SettingsManager.Instance.CurrentSettings.HttpServerPort;

	/// <summary>
	/// Broadcasts an event to all connected SSE clients
	/// </summary>
	public static void BroadcastEvent(string eventType, object? data = null)
	{
		var message = $"event: {eventType}\ndata: {JsonConvert.SerializeObject(data ?? new { })}\n\n";
		var bytes = Encoding.UTF8.GetBytes(message);

		lock (_sseClientsLock)
		{
			var disconnectedClients = new List<HttpResponse>();
			foreach (var client in _sseClients)
			{
				try
				{
					client.Body.WriteAsync(bytes, 0, bytes.Length);
					client.Body.FlushAsync();
				}
				catch
				{
					disconnectedClients.Add(client);
				}
			}
			// Remove disconnected clients
			foreach (var client in disconnectedClients)
			{
				_sseClients.Remove(client);
			}
		}
		
		if(eventType != "YoutubeProgress")
			System.Diagnostics.Debug.WriteLine($"[SSE] Broadcast '{eventType}' to {_sseClients.Count} clients");
	}

	public void Start()
	{
		_webHost = new WebHostBuilder()
			.UseKestrel(options =>
			{
				options.Listen(System.Net.IPAddress.Parse(_ipAddress), _port);
			})
			.Configure(app =>
			{
				app.Run(async context =>
				{
					await HandleRequest(context);
				});
			})
			.Build();

		try
		{
			_webHost.Start();
			Instance = this;  // Only publish once the port is actually bound
		}
		catch
		{
			// Release the partially-built host so a retry can bind cleanly
			_webHost.Dispose();
			_webHost = null;
			throw;
		}
	}

	public void Stop()
	{
		if (_webHost == null) return;
		try
		{
			// Clear SSE clients first to prevent new writes during shutdown
			lock (_sseClientsLock)
			{
				_sseClients.Clear();
			}

			// Try to stop gracefully for 2 seconds, then force stop
			using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
			{
				_webHost.StopAsync(cts.Token).GetAwaiter().GetResult();
				System.Diagnostics.Debug.WriteLine($"_webHost.StopAsync success");
			}
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"[HttpServer] Error stopping web host: {ex.Message}");
		}
		finally
		{
			// IMPORTANT: Dispose releases the socket/port binding
			_webHost?.Dispose();
			_webHost = null;
			Instance = null;
		}
	}

	private async Task HandleRequest(HttpContext context)
	{
		try
		{
			var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
			var path = context.Request.Path.Value;
			var query = context.Request.QueryString.Value;
            
            bool isSingerPhoto = (path != null && path.Contains("singerphoto")) || (query != null && query.Contains("singerphoto"));
            bool isEvents = query != null && query.Contains("queryType=events");

            if (!isSingerPhoto)
            {
			    System.Diagnostics.Debug.WriteLine($"[{timestamp}] HTTP {context.Request.Method} {path}{query}");
            }
			
			if (context.Request.Method == "POST")
			{
				await HandlePost(context);
			}
			else if (context.Request.Method == "GET")
			{
				await HandleGet(context);
			}
			else
			{
				context.Response.StatusCode = 405;
				await context.Response.WriteAsync("Method Not Allowed");
			}

            if (context.Response.StatusCode >= 400 && !isEvents && !isSingerPhoto)
            {
                AppLogger.Log($"[Network] Failed Request: {context.Request.Method} {path}{query} - Status: {context.Response.StatusCode}");
            }
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"[HTTP ERROR] {ex.Message}");
			System.Diagnostics.Debug.WriteLine($"[HTTP ERROR] StackTrace: {ex.StackTrace}");
			AppLogger.LogError($"[Network] HTTP ERROR during {context.Request.Method} {context.Request.Path.Value}", ex);
			context.Response.StatusCode = 500;
			await context.Response.WriteAsync($"Internal Server Error: {ex.Message}");
		}
	}

	private async Task HandlePost(HttpContext context)
	{
		var queryParams = context.Request.Query.ToDictionary(x => x.Key, x => x.Value.ToString());
		string queryType = queryParams.TryGetValue("queryType", out var qt) ? qt : "";

		if (queryType == "submitlyrics")
		{
			string videoId = queryParams.TryGetValue("videoId", out var qv) ? qv : "";
			string lyrics = queryParams.TryGetValue("lyrics", out var ql) ? ql : "";

			string contentType = context.Request.ContentType ?? "";
			if (contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
			{
				using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
				string body = await reader.ReadToEndAsync();
				if (!string.IsNullOrWhiteSpace(body))
				{
					try
					{
						var json = JObject.Parse(body);
						if (string.IsNullOrEmpty(videoId)) videoId = json["videoId"]?.ToString() ?? "";
						if (string.IsNullOrEmpty(lyrics)) lyrics = json["lyrics"]?.ToString() ?? "";
					}
					catch { }
				}
			}
			else if (context.Request.HasFormContentType)
			{
				var postForm = await context.Request.ReadFormAsync();
				if (string.IsNullOrEmpty(videoId)) videoId = postForm["videoId"].ToString();
				if (string.IsNullOrEmpty(lyrics)) lyrics = postForm["lyrics"].ToString();
			}

			string resultJson = HandleSubmitLyrics(videoId, lyrics);
			context.Response.StatusCode = 200;
			context.Response.ContentType = "application/json; charset=UTF-8";
			context.Response.Headers["Server"] = "UltimateKTV-Remote-Server";
			await context.Response.WriteAsync(resultJson, Encoding.UTF8);
			return;
		}

		var form = await context.Request.ReadFormAsync();
		var paramsStr = string.Join(";", form.Select(x => $"{x.Key}={x.Value}"));
		
		System.Diagnostics.Debug.WriteLine($"[HTTP POST] {paramsStr}");
		string responseText = $"OnPost: {paramsStr}";

		context.Response.StatusCode = 200;
		context.Response.ContentType = "text/html; charset=UTF-8";
		context.Response.Headers["Server"] = "UltimateKTV-Remote-Server";
		
		await context.Response.WriteAsync(responseText, Encoding.UTF8);
	}

	private async Task HandleGet(HttpContext context)
	{
		string url = context.Request.Path.Value ?? "";
		var queryParams = context.Request.Query.ToDictionary(x => x.Key, x => x.Value.ToString());
		string queryType = queryParams.ContainsKey("queryType") ? queryParams["queryType"] : "";

		if (string.IsNullOrEmpty(queryType) && url.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
		{
			string apiName = url.Substring(5).Trim('/').ToLowerInvariant();
			if (apiName is "getpracticestate" or "setplaybackrate" or "previewpracticemode" or "previewmodelwizard")
			{
				queryType = apiName;
			}
		}

		// 網頁文字與回應訊息依裝置語言 (瀏覽器的 Accept-Language)；只在這個請求的非同步流程內有效
		Loc.WebCulture = Loc.ResolveWebCulture(context.Request.Headers["Accept-Language"].ToString());

		// Handle SSE endpoint for real-time notifications
		if (queryType == "events")
		{
			await HandleSSE(context);
			return;
		}

		// Loopback-only QA preview trigger endpoints
		if (queryType == "previewpitchfx" || queryType == "previewscoresummary" || queryType == "previewpracticemode" || queryType == "previewmodelwizard")
		{
			var remoteIp = context.Connection.RemoteIpAddress;
			var normalizedIp = remoteIp != null && remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp;
			if (normalizedIp == null || !System.Net.IPAddress.IsLoopback(normalizedIp))
			{
				context.Response.StatusCode = 403;
				context.Response.ContentType = "application/json; charset=UTF-8";
				await context.Response.WriteAsync(JsonConvert.SerializeObject(new { ok = false, error = "loopback only" }), Encoding.UTF8);
				return;
			}

			var mw = _mainWindow;
			if (mw == null)
			{
				context.Response.StatusCode = 503;
				context.Response.ContentType = "application/json; charset=UTF-8";
				await context.Response.WriteAsync(JsonConvert.SerializeObject(new { ok = false, error = "main window unavailable" }), Encoding.UTF8);
				return;
			}

			if (queryType == "previewpitchfx")
			{
				mw.Dispatcher.Invoke(() => mw.TriggerPreviewPitchFx());
			}
			else if (queryType == "previewscoresummary")
			{
				mw.Dispatcher.Invoke(() => mw.TriggerPreviewScoreSummary());
			}
			else if (queryType == "previewpracticemode")
			{
				mw.Dispatcher.Invoke(() => mw.TriggerPreviewPracticeMode());
			}
			else
			{
				mw.Dispatcher.Invoke(() =>
				{
					var wizard = new AiModelWizardWindow { Owner = mw };
					wizard.Show();
					wizard.Activate();
				});
			}

			context.Response.StatusCode = 200;
			context.Response.ContentType = "application/json; charset=UTF-8";
			context.Response.Headers["Server"] = "UltimateKTV-Remote-Server";
			await context.Response.WriteAsync(JsonConvert.SerializeObject(new { ok = true }), Encoding.UTF8);
			return;
		}

		// If no query parameters and not mapped from /api/, show welcome page
		if (queryParams.Count == 0 && string.IsNullOrEmpty(queryType))
		{
			await ShowWelcomePage(context);
			return;
		}

		string responseJson;

		if (!_api.TryGetValue(queryType, out var endpoint))
		{
			responseJson = JsonConvert.SerializeObject(new JArray());
		}
		else
		{
			var request = new ApiRequest(context, queryParams);

			// Log user parameter for debugging
			if (!string.IsNullOrEmpty(request.User))
			{
				System.Diagnostics.Debug.WriteLine($"[HTTP] User parameter: {request.User}");
			}

			// Debug logging - skip for high frequency singerphoto query types
            if (queryType != "singerphoto")
            {
			    System.Diagnostics.Debug.WriteLine($"[HTTP] Query: {queryType}, Lang: {request.Lang}, Singer: {request.Singer}");
			    System.Diagnostics.Debug.WriteLine($"[HTTP] SongData loaded: {SongDatas.SongData?.Count ?? 0} songs");
                
                // Only log actionable or search queries to AppLogger (filter out periodic polling)
                if (!endpoint.Silent) 
                {
                    string userLog = string.IsNullOrEmpty(request.User) ? "" : $"User: {request.User}, ";
                    AppLogger.Log($"[Network API] Action: {queryType}, {userLog}Value: {request.Value}");
                }
            }

			responseJson = await endpoint.Handle(request);
			
            if (queryType != "singerphoto")
            {
			    System.Diagnostics.Debug.WriteLine($"[HTTP] Response length: {responseJson.Length}");
            }
		}

        // If it was an image request, the response was already handled by HandleSingerPhoto
        if (queryType == "singerphoto") return;

		context.Response.StatusCode = 200;
		context.Response.ContentType = "application/json; charset=UTF-8";
		context.Response.Headers["Server"] = "UltimateKTV-Remote-Server";
		
		await context.Response.WriteAsync(responseJson, Encoding.UTF8);
	}

	/// <summary>一個手機 API (queryType)。Silent = 網頁定時輪詢的查詢，不寫進 AppLogger。</summary>
	private sealed record ApiEndpoint(bool Silent, Func<ApiRequest, Task<string>> Handle);

	/// <summary>手機 API 請求的參數；沒有帶的參數為空字串。</summary>
	private sealed record ApiRequest(HttpContext Context, Dictionary<string, string> Params)
	{
		public string Get(string key) => Params.TryGetValue(key, out var v) ? v : string.Empty;
		public string Value => Get("value");
		public string Lang => Get("lang");
		public string Singer => Get("singer");
		public string Page => Get("page");
		public string Rows => Get("rows");
		public string User => Get("user");
		public string Type => Get("type");
		public string Id => Get("id");
		public string VideoId => Get("videoId");
		public string Lyrics => Get("lyrics");
		public string NewName => Get("newName");
	}

	/// <summary>
	/// 所有手機 API。queryType 不在表中時回傳空陣列；播放控制指令 (切歌、音量…) 來自 <see cref="RemoteCommands"/>。
	/// events (SSE) 在查表前另外處理。
	/// </summary>
	private Dictionary<string, ApiEndpoint> CreateApi()
	{
		static ApiEndpoint Query(Func<ApiRequest, string> handle) => new(false, r => Task.FromResult(handle(r)));
		static ApiEndpoint Poll(Func<ApiRequest, string> handle) => new(true, r => Task.FromResult(handle(r)));

		var api = new Dictionary<string, ApiEndpoint>
		{
			["querysong"] = Query(_ => HttpServerHelper.OutdatedPage()),
			["searchsong"] = Query(r => HttpServerHelper.SearchSongs(r.Value, r.Lang, r.Page, r.Rows)),
			["ranking"] = Query(r => HttpServerHelper.QueryRanking(r.Value, r.Page, r.Rows)),
			["singersong"] = Query(r => HttpServerHelper.QuerySingerSongs(r.Singer, r.Page, r.Rows)),
			["songbyid"] = Query(r => HttpServerHelper.QuerySongById(r.Value)),
			["querynewsong"] = Query(r => HttpServerHelper.QueryNewSong(r.Lang, r.Page, r.Rows)),
			["querysinger"] = Query(_ => HttpServerHelper.OutdatedPage()),
			["singerlist"] = Query(r => HttpServerHelper.QuerySingerList(r.Type, r.Value, r.Page, r.Rows)),
			["favoriteuser"] = Query(r => HttpServerHelper.FavoriteUser(r.Page, r.Rows)),
			["favoritelogin"] = Query(r => HttpServerHelper.FavoriteLogin(r.User)),
			["favoritesong"] = Query(r => HttpServerHelper.FavoriteSong(r.User, r.Page, r.Rows)),
			["ordersong"] = Query(r => HttpServerHelper.OrderSong(r.Value, r.User, Remote)),
			["queryplayerstate"] = Poll(_ => HttpServerHelper.QueryPlayerState(Remote)),
			["queryhostserverinfo"] = Poll(_ => HttpServerHelper.QueryHostServerInfo()),
			["queryplaylist"] = Poll(r => HttpServerHelper.QueryPlaylist(r.Value, Remote)),
			["queuedflags"] = Query(r => HttpServerHelper.QueuedFlags(r.Value, Remote)),
			["querygeneration"] = Query(r => HttpServerHelper.QueryGeneration(r.Value, r.Page, r.Rows)),
			["debug"] = Poll(_ => GetDebugInfo()),
			["singerphoto"] = new(true, r => HandleSingerPhoto(r.Context, r.Params)),
			["youtubesearch"] = new(false, r => HttpServerHelper.SearchYoutubeAsync(r.Value)),
			["orderyoutube"] = new(false, r => HttpServerHelper.OrderYoutubeAsync(r.Value, r.User, Remote)),
			["orderyoutubehistory"] = Query(r => HttpServerHelper.OrderYoutubeHistory(r.Value, r.User, Remote)),
			["orderyoutubefavorite"] = Query(r => HttpServerHelper.OrderYoutubeFavorite(r.Value, r.User, Remote)),
			["queryyoutubehistory"] = Poll(r => HttpServerHelper.QueryYoutubeHistory(r.Page, r.Rows)),
			["submitlyrics"] = Query(r => HandleSubmitLyrics(r.VideoId, r.Lyrics)),
			["deleteyoutubehistory"] = Query(r => HandleDeleteYoutubeHistory(r.Id, r.VideoId)),
			["renameyoutubehistory"] = Query(r => HandleRenameYoutubeHistory(r.Id, r.VideoId, r.NewName)),
			["checknewyoutube"] = new(true, _ => HttpServerHelper.CheckNewYoutubeAsync(Remote)),
			["importnewyoutube"] = new(false, _ => HttpServerHelper.ImportNewYoutubeAsync(Remote)),
			["queryyoutubequeue"] = Poll(_ => HttpServerHelper.QueryYoutubeQueue(Remote)),
			["getduetstate"] = Poll(_ => HandleGetDuetState()),
			["setduetrole"] = Query(r => HandleSetDuetRole(r.Value)),
			["adjustsubdelay"] = Query(r => HandleAdjustSubDelay(r.Value)),
			["getpracticestate"] = Poll(_ => HandleGetPracticeState()),
			["setplaybackrate"] = Query(r => HandleSetPlaybackRate(!string.IsNullOrEmpty(r.Get("rate")) ? r.Get("rate") : r.Value)),
			["uistrings"] = Poll(_ => JsonConvert.SerializeObject(new { culture = Loc.WebCulture ?? Loc.CurrentCulture, strings = Loc.GetWebStrings() })),
		};

		foreach (var name in RemoteCommands.Names)
		{
			api.Add(name, Query(r =>
			{
				RemoteCommands.TryRun(name, r.Value, Remote, key => Loc.T(key), out var json);
				return json;
			}));
		}
		return api;
	}

	/// <summary>
	/// Handles Server-Sent Events (SSE) connection for real-time notifications
	/// </summary>
	private async Task HandleSSE(HttpContext context)
	{
		context.Response.Headers["Content-Type"] = "text/event-stream";
		context.Response.Headers["Cache-Control"] = "no-cache";
		context.Response.Headers["Connection"] = "keep-alive";
		context.Response.Headers["Access-Control-Allow-Origin"] = "*";

		// Send initial connection message
		var connectMsg = "event: connected\ndata: {\"status\":\"connected\"}\n\n";
		await context.Response.WriteAsync(connectMsg, Encoding.UTF8);
		await context.Response.Body.FlushAsync();

		// Add to SSE clients list
		lock (_sseClientsLock)
		{
			_sseClients.Add(context.Response);
		}
		System.Diagnostics.Debug.WriteLine($"[SSE] Client connected. Total clients: {_sseClients.Count}");
		AppLogger.Log($"[Network] SSE Client connected. Total clients: {_sseClients.Count}");

		// Keep connection alive until client disconnects
		try
		{
			while (!context.RequestAborted.IsCancellationRequested)
			{
				await Task.Delay(30000, context.RequestAborted); // Send keepalive every 30s
				await context.Response.WriteAsync(": keepalive\n\n", Encoding.UTF8);
				await context.Response.Body.FlushAsync();
			}
		}
		catch (OperationCanceledException)
		{
			// Client disconnected
		}
		finally
		{
			lock (_sseClientsLock)
			{
				_sseClients.Remove(context.Response);
			}
			System.Diagnostics.Debug.WriteLine($"[SSE] Client disconnected. Total clients: {_sseClients.Count}");
			AppLogger.Log($"[Network] SSE Client disconnected. Total clients: {_sseClients.Count}");
		}
	}

	private async Task ShowWelcomePage(HttpContext context)
	{
		// Use application directory instead of current working directory
		string appDir = AppDomain.CurrentDomain.BaseDirectory;
		string htmlPath = Path.Combine(appDir, "wwwroot", "index.html");
		
		if (!File.Exists(htmlPath))
		{
			context.Response.StatusCode = 500;
			await context.Response.WriteAsync($"Error: index.html not found at {htmlPath}", Encoding.UTF8);
			return;
		}
		
		var html = File.ReadAllText(htmlPath);
		context.Response.StatusCode = 200;
		context.Response.ContentType = "text/html; charset=UTF-8";
		context.Response.Headers["Server"] = "UltimateKTV-Remote-Server";
		await context.Response.WriteAsync(html, Encoding.UTF8);
	}

	private static string HandleSubmitLyrics(string videoId, string lyrics)
	{
		if (string.IsNullOrWhiteSpace(videoId) || string.IsNullOrWhiteSpace(lyrics))
		{
			return JsonConvert.SerializeObject(new { success = false, message = "請提供影片 ID 與歌詞內容" });
		}

		try
		{
			var record = SongDatas.GetYoutubeHistoryByVideoId(videoId) ?? SongDatas.GetYoutubeHistoryById(videoId);
			string? fileName = record?["FileName"]?.ToString();
			string title = record?["Name"]?.ToString() ?? videoId;
			string? singer = record?["Singer"]?.ToString();

			string? videoPath = null;
			string ytDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "YoutubeDownloads");

			if (!string.IsNullOrWhiteSpace(fileName))
			{
				videoPath = Path.IsPathRooted(fileName) ? fileName : Path.Combine(ytDir, fileName);
			}

			if (string.IsNullOrEmpty(videoPath) || !File.Exists(videoPath))
			{
				if (Directory.Exists(ytDir))
				{
					videoPath = Directory.EnumerateFiles(ytDir, $"*_{videoId}.mp4").FirstOrDefault()
						?? Directory.EnumerateFiles(ytDir, $"*{videoId}*.mp4").FirstOrDefault();
				}
			}

			if (string.IsNullOrEmpty(videoPath) || !File.Exists(videoPath))
			{
				return JsonConvert.SerializeObject(new { success = false, message = "找不到對應的本機影片檔案，請先下載該歌曲" });
			}

			string videoDir = Path.GetDirectoryName(videoPath) ?? ytDir;
			string videoBase = Path.Combine(videoDir, Path.GetFileNameWithoutExtension(videoPath));
			bool isLrc = System.Text.RegularExpressions.Regex.IsMatch(lyrics, @"\[\d{1,2}:\d{2}(\.\d{1,3})?\]");

			string targetPath = isLrc ? videoBase + ".lrc" : videoBase + ".txt";
			string alternatePath = isLrc ? videoBase + ".txt" : videoBase + ".lrc";

			File.WriteAllText(targetPath, lyrics.Trim(), new UTF8Encoding(false));
			try { if (File.Exists(alternatePath)) File.Delete(alternatePath); } catch { }

			string[] stalePaths = { videoBase + ".ai.json", videoBase + ".ass", videoPath + ".ai.json", videoPath + ".ass" };
			foreach (var stale in stalePaths)
			{
				try { if (File.Exists(stale)) File.Delete(stale); } catch { }
			}

			Infrastructure.AiSidecarClient.Instance.EnqueueSong(videoPath, title, singer);
			AppLogger.Log($"[Web Lyrics] Saved manual {(isLrc ? "LRC" : "TXT")} lyrics for {videoId} ({Path.GetFileName(targetPath)}) and enqueued AI regeneration.");

			return JsonConvert.SerializeObject(new
			{
				success = true,
				format = isLrc ? "lrc" : "txt",
				message = "歌詞已儲存，正在重新生成字幕..."
			});
		}
		catch (Exception ex)
		{
			AppLogger.LogError($"[Web Lyrics] Failed to submit lyrics for {videoId}", ex);
			return JsonConvert.SerializeObject(new { success = false, message = $"儲存失敗：{ex.Message}" });
		}
	}

	private static string HandleDeleteYoutubeHistory(string id, string videoId)
	{
		if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(videoId))
		{
			return JsonConvert.SerializeObject(new { success = false, message = "缺少歌曲 ID 或影片 ID" });
		}

		bool deleted = SongLibrary.DeleteYoutubeHistory(id, videoId);
		return JsonConvert.SerializeObject(new
		{
			success = deleted,
			message = deleted ? "已刪除點播記錄" : "刪除失敗或記錄已不存在"
		});
	}

	private static string HandleRenameYoutubeHistory(string id, string videoId, string newName)
	{
		if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(videoId) || string.IsNullOrWhiteSpace(newName))
		{
			return JsonConvert.SerializeObject(new { success = false, message = "缺少歌曲 ID、影片 ID 或新名稱" });
		}

		bool renamed = SongLibrary.RenameYoutubeHistory(id, videoId, newName, out string err);
		return JsonConvert.SerializeObject(new
		{
			success = renamed,
			message = renamed ? "已更新歌曲名稱" : (string.IsNullOrEmpty(err) ? "更名失敗" : err)
		});
	}

	private string HandleGetDuetState()
	{
		var mw = _mainWindow;
		if (mw == null)
		{
			return JsonConvert.SerializeObject(new
			{
				isDuet = false,
				roleALabel = "男聲",
				roleBLabel = "女聲",
				selectedRole = "all"
			});
		}

		return mw.Dispatcher.Invoke(() => JsonConvert.SerializeObject(new
		{
			isDuet = mw.IsCurrentSongDuet,
			roleALabel = mw.CurrentDuetRoleALabel,
			roleBLabel = mw.CurrentDuetRoleBLabel,
			selectedRole = mw.CurrentDuetSelectionKey
		}));
	}

	private string HandleSetDuetRole(string value)
	{
		var mw = _mainWindow;
		if (mw == null)
		{
			return JsonConvert.SerializeObject(new
			{
				ok = false,
				isDuet = false,
				roleALabel = "男聲",
				roleBLabel = "女聲",
				selectedRole = "all"
			});
		}

		return mw.Dispatcher.Invoke(() =>
		{
			mw.SetDuetRoleFromRemote(value);
			return JsonConvert.SerializeObject(new
			{
				ok = true,
				isDuet = mw.IsCurrentSongDuet,
				roleALabel = mw.CurrentDuetRoleALabel,
				roleBLabel = mw.CurrentDuetRoleBLabel,
				selectedRole = mw.CurrentDuetSelectionKey
			});
		});
	}

	private string HandleAdjustSubDelay(string value)
	{
		var mw = _mainWindow;
		if (mw == null)
		{
			return JsonConvert.SerializeObject(new { ok = false, delaySeconds = 0.0, error = "main window unavailable" });
		}

		string raw = (value ?? string.Empty).Trim().ToLowerInvariant();
		double delta;
		if (string.IsNullOrEmpty(raw) || raw == "0" || raw == "reset")
		{
			delta = 0.0;
		}
		else if (double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed))
		{
			delta = Math.Clamp(parsed, -5.0, 5.0);
		}
		else
		{
			return JsonConvert.SerializeObject(new { ok = false, error = "invalid value" });
		}

		double newDelay = mw.Dispatcher.Invoke(() => mw.AdjustSubtitleDelay(delta));
		return JsonConvert.SerializeObject(new { ok = true, delaySeconds = Math.Round(newDelay, 2) });
	}

	private string HandleGetPracticeState()
	{
		var mw = _mainWindow;
		if (mw == null)
		{
			return JsonConvert.SerializeObject(new
			{
				isOpen = false,
				songTitle = "",
				mediaPath = (string?)null,
				engine = "Unknown",
				supportsSpeed = false,
				speed = 1.0,
				loopPhraseIndex = (int?)null,
				phraseCount = 0,
				currentPhraseText = ""
			});
		}

		return mw.Dispatcher.Invoke(() => JsonConvert.SerializeObject(mw.GetPracticeState()));
	}

	private string HandleSetPlaybackRate(string rawRate)
	{
		var mw = _mainWindow;
		if (mw == null)
		{
			return JsonConvert.SerializeObject(new { ok = false, speed = 1.0, supportsSpeed = false, error = "main window unavailable" });
		}

		if (!double.TryParse((rawRate ?? string.Empty).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed) ||
			double.IsNaN(parsed) || double.IsInfinity(parsed))
		{
			return JsonConvert.SerializeObject(new { ok = false, error = "invalid rate" });
		}

		return mw.Dispatcher.Invoke(() =>
		{
			double applied = mw.SetPlaybackRateFromRemote(parsed);
			var state = JObject.FromObject(mw.GetPracticeState());
			bool supportsSpeed = state["supportsSpeed"]?.Value<bool>() ?? false;
			return JsonConvert.SerializeObject(new
			{
				ok = true,
				speed = applied,
				supportsSpeed,
				engine = state["engine"]?.ToString() ?? "Unknown"
			});
		});
	}

	private string GetDebugInfo()
	{
		var settings = SettingsManager.Instance.CurrentSettings;
		var info = new JObject
		{
			{ "SongDataCount", SongDatas.SongData?.Count ?? 0 },
			{ "SingerDataCount", SongDatas.SingerData?.Count ?? 0 },
			{ "WaitingListCount", Remote.GetPlayerState().WaitingCount },
			{ "FavoriteUserDataCount", SongDatas.FavoriteUserData?.Rows.Count ?? 0 },
			{ "FavoriteSongDataCount", SongDatas.FavoriteSongData?.Count ?? 0 },
			{ "SongLangList", SongDatas.SongLangList != null ? string.Join(", ", SongDatas.SongLangList) : "null" },
			{ "NetworkRemoteSongUsername", settings.NetworkRemoteSongUsername },
			{ "WebDefaultNumOrder", settings.WebDefaultNumOrder },
            { "VisualSingerStyle", settings.VisualSingerStyle },
            { "IsVisualSingerStyleEffective", SingerPhotoManager.HasAnyPhotos() && settings.VisualSingerStyle }
		};
		return JsonConvert.SerializeObject(info, Formatting.Indented);
	}

    private async Task<string> HandleSingerPhoto(HttpContext context, Dictionary<string, string> queryParams)
    {
        string name = queryParams.ContainsKey("name") ? queryParams["name"] : string.Empty;
        if (string.IsNullOrEmpty(name))
        {
            context.Response.StatusCode = 400;
            return string.Empty;
        }

        string? localPath = SingerPhotoManager.GetPhotoLocalPath(name);
        if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath))
        {
            context.Response.StatusCode = 404;
            return string.Empty;
        }

        try
        {
            string ext = Path.GetExtension(localPath).ToLower();
            string contentType = HttpServerHelper.MimeTypeMap.ContainsKey(ext) 
                ? HttpServerHelper.MimeTypeMap[ext] 
                : "image/jpeg";

            context.Response.StatusCode = 200;
            context.Response.ContentType = contentType;
            
            // Serve file directly to response body asynchronously
            using (var fs = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true))
            {
                await fs.CopyToAsync(context.Response.Body);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[HttpServer] Error serving singer photo: {ex.Message}");
            context.Response.StatusCode = 500;
        }

        return string.Empty; // Response already handled
    }

	public void Dispose()
	{
		Stop();  // Stop() now handles dispose internally
	}

	/// <summary>
	/// Starts the HTTP server for remote control
	/// </summary>
	public static HttpServer? StartHttpServer(MainWindow mainWindow, Action<string> debugLog)
	{
		try
		{
			var settings = SettingsManager.Instance.CurrentSettings;
			
			if (!settings.EnableHttpServer)
			{
				AppLogger.Log("HTTP server is disabled in settings.");
				return null;
			}

			string ipAddress = settings.HttpServerIp ?? "0.0.0.0";
			int port = settings.HttpServerPort;

			// Try the configured port first, retrying briefly in case a previous instance
			// is still shutting down. Only fall back to another port if it stays occupied.
			var httpServer = TryStartOnPort(mainWindow, ipAddress, port, PortBindRetryCount, debugLog);
			if (httpServer == null)
			{
				AppLogger.Log($"Port {port} is in use, finding alternative...");
				for (int candidate = 8080; candidate <= 8099 && httpServer == null; candidate++)
				{
					if (candidate == port || !IsPortAvailable(candidate)) continue;
					httpServer = TryStartOnPort(mainWindow, ipAddress, candidate, 1, debugLog);
					if (httpServer != null) port = candidate;
				}
				if (httpServer == null)
				{
					AppLogger.LogError("No available ports found for HTTP server.");
					return null;
				}
				AppLogger.Log($"Using alternative port: {port}");
			}
			debugLog("HTTP server started successfully");

			string localIp = GetLocalIPAddress();
			string serverUrl = $"http://{(ipAddress == "0.0.0.0" ? localIp : ipAddress)}:{port}";
			string startupMessage = Loc.T("Http.Started", serverUrl);
			
			AppLogger.Log(startupMessage);
			debugLog(startupMessage);
			debugLog($"Server listening on: http://{ipAddress}:{port}");
			debugLog($"Access from browser: {serverUrl}");
			debugLog($"SongData count: {SongDatas.SongData?.Count ?? 0}");

			return httpServer;
		}
		catch (Exception ex)
		{
			AppLogger.LogError("Failed to start HTTP server", ex);
			debugLog($"HTTP server error: {ex.Message}");
			return null;
		}
	}

	private const int PortBindRetryCount = 6;
	private const int PortBindRetryDelayMs = 500;

	/// <summary>
	/// Attempts to start the server on the given port, retrying while the address is in use.
	/// Returns null if the port could not be bound after all attempts.
	/// </summary>
	private static HttpServer? TryStartOnPort(MainWindow mainWindow, string ipAddress, int port, int attempts, Action<string> debugLog)
	{
		for (int attempt = 1; attempt <= attempts; attempt++)
		{
			debugLog($"Starting HTTP server on {ipAddress}:{port} (attempt {attempt}/{attempts})...");
			var httpServer = new HttpServer(ipAddress, port);
			httpServer._mainWindow = mainWindow;
			httpServer.Remote = new RemoteControl(mainWindow);
			try
			{
				httpServer.Start();
				return httpServer;
			}
			catch (Exception ex) when (IsAddressInUse(ex))
			{
				debugLog($"Port {port} is in use: {ex.Message}");
				if (attempt < attempts)
					Thread.Sleep(PortBindRetryDelayMs);
			}
		}
		return null;
	}

	/// <summary>
	/// Kestrel wraps bind failures (IOException / AddressInUseException); look for the socket error underneath.
	/// </summary>
	private static bool IsAddressInUse(Exception ex)
	{
		for (Exception? e = ex; e != null; e = e.InnerException)
		{
			if (e is System.Net.Sockets.SocketException se && se.SocketErrorCode == System.Net.Sockets.SocketError.AddressAlreadyInUse)
				return true;
			if (e.GetType().Name == "AddressInUseException")
				return true;
		}
		return false;
	}

	/// <summary>
	/// Checks if a port is available (TIME_WAIT connections are ignored since they don't block a new listener)
	/// </summary>
	private static bool IsPortAvailable(int port)
	{
		try
		{
			var usedPort = HttpServerHelper.GetAvailablePort(port, port, System.Net.IPAddress.Parse("0.0.0.0"), true);
			return usedPort == port;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// Gets the best LAN IPv4 address for external devices (phones on the same Wi-Fi/Ethernet).
	/// Prefers active Ethernet/Wi-Fi adapters with an IPv4 default gateway and RFC1918 private IPs,
	/// and deprioritizes CGNAT (100.64.0.0/10, e.g. Tailscale) and virtual/VPN adapters.
	/// </summary>
	public static string GetLocalIPAddress()
	{
		try
		{
			string? bestIp = null;
			int bestScore = int.MinValue;

			foreach (var item in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
			{
				if (item.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up)
					continue;
				if (item.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback ||
					item.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel)
					continue;

				var ipProps = item.GetIPProperties();
				bool hasIpv4Gateway = ipProps.GatewayAddresses.Any(g =>
					g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
					!g.Address.Equals(System.Net.IPAddress.Any));

				bool isPhysicalLanType =
					item.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Ethernet ||
					item.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211 ||
					item.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.GigabitEthernet;

				string adapterInfo = $"{item.Name} {item.Description}".ToLowerInvariant();
				bool isVirtualOrVpn =
					adapterInfo.Contains("tailscale") ||
					adapterInfo.Contains("zerotier") ||
					adapterInfo.Contains("wireguard") ||
					adapterInfo.Contains("wintun") ||
					adapterInfo.Contains("vpn") ||
					adapterInfo.Contains("vethernet") ||
					adapterInfo.Contains("hyper-v") ||
					adapterInfo.Contains("vmware") ||
					adapterInfo.Contains("virtualbox") ||
					adapterInfo.Contains("vbox") ||
					adapterInfo.Contains("docker") ||
					adapterInfo.Contains("wsl") ||
					adapterInfo.Contains("hamachi") ||
					adapterInfo.Contains("radmin") ||
					adapterInfo.Contains("nordlynx") ||
					adapterInfo.Contains("tap-") ||
					adapterInfo.Contains("loopback");

				foreach (var unicast in ipProps.UnicastAddresses)
				{
					if (unicast.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
						continue;

					byte[] bytes = unicast.Address.GetAddressBytes();
					// Skip loopback (127.0.0.0/8) and link-local (169.254.0.0/16)
					if (bytes[0] == 127 || (bytes[0] == 169 && bytes[1] == 254))
						continue;

					int score = 0;
					if (hasIpv4Gateway) score += 100;
					if (isPhysicalLanType) score += 50;
					if (isVirtualOrVpn) score -= 80;

					bool isCgnat = bytes[0] == 100 && (bytes[1] & 0xC0) == 64; // 100.64.0.0/10 (Tailscale/CGNAT)
					bool isVboxHostOnly = bytes[0] == 192 && bytes[1] == 168 && bytes[2] == 56;
					bool isPrivateLan =
						(bytes[0] == 192 && bytes[1] == 168 && !isVboxHostOnly) ||
						(bytes[0] == 10) ||
						(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31);

					if (isCgnat) score -= 80;
					else if (isVboxHostOnly) score -= 40;
					else if (isPrivateLan) score += 30;

					if (score > bestScore)
					{
						bestScore = score;
						bestIp = unicast.Address.ToString();
					}
				}
			}

			return bestIp ?? "127.0.0.1";
		}
		catch
		{
			return "127.0.0.1";
		}
	}

	/// <summary>
	/// Gets the public IP address by querying external services
	/// </summary>
	private static string? _cachedPublicIP;

	/// <summary>
	/// Gets the public IP address by querying external services asynchronously
	/// </summary>
	public static async Task<string> GetPublicIPAddressAsync()
	{
		if (!string.IsNullOrEmpty(_cachedPublicIP))
		{
			return _cachedPublicIP;
		}

		try
		{
			using (var client = new System.Net.Http.HttpClient())
			{
				client.Timeout = TimeSpan.FromSeconds(5);
				// Try multiple services in case one is down
				string[] services = {
					"https://api.ipify.org",
					"https://icanhazip.com",
					"https://checkip.amazonaws.com"
				};
				
				foreach (var service in services)
				{
					try
					{
						var response = await client.GetStringAsync(service);
						var ip = response.Trim();
						if (!string.IsNullOrEmpty(ip) && System.Net.IPAddress.TryParse(ip, out _))
						{
							_cachedPublicIP = ip;
							return ip;
						}
					}
					catch
					{
						continue;
					}
				}
			}
		}
		catch (Exception ex)
		{
			AppLogger.LogError("Failed to get public IP address", ex);
		}
		return "Unable to get public IP";
	}

	/// <summary>
	/// Gets the public IP address by querying external services
	/// </summary>
	public static string GetPublicIPAddress()
	{
		if (!string.IsNullOrEmpty(_cachedPublicIP))
		{
			return _cachedPublicIP;
		}

		try
		{
			// For backward compatibility, run the async method synchronously
			// Note: This might still block, but it's better to use the async version everywhere
			return Task.Run(async () => await GetPublicIPAddressAsync()).Result;
		}
		catch (Exception ex)
		{
			AppLogger.LogError("Failed to get public IP address synchronously", ex);
		}
		return "Unable to get public IP";
	}

}
