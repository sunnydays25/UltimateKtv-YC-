# UltimateKtv

**繁體中文** | [English](README.en.md)

UltimateKtv 是一套針對 Windows 平台開發的專業 KTV 點歌與播放系統，支援雙螢幕獨立顯示、手機網頁端遠端點歌、YouTube 線上影音搜索播放以及硬體加速解碼等多項進階功能，為家庭娛樂提供完整的解決方案。

> 本倉庫 (**UltimateKtv-YC-**) 為 **[JordanChiang/UltimateKtv](https://github.com/JordanChiang/UltimateKtv)** 的分支強化版，整合 AI 逐字歌詞對齊、即時音準導引與計分、對唱選角與純淨舞台主題等功能，並已達成 **100% 自託管、單一壓縮檔解壓即唱**：`SongMgrSrc/`（GPL-2.0）、`deps-libmpv` 與 Whisper 離線模型 `deps-ai-models` 皆已納入本倉庫或本倉庫 Releases，執行期與 CI 不再依賴外部上游倉庫。主程式維持 MIT 授權（見 [LICENSE](LICENSE)），`SongMgrSrc/` 維持 [GPL-2.0](SongMgrSrc/LICENSE)。

## 功能簡介 (Features)

- **雙螢幕播放**：主控台點歌與電視畫面 (第二螢幕) 分開顯示，主控台可同步預覽播放畫面；也支援單螢幕模式。
- **多種點歌方式**：歌星 (可顯示歌星照片)、我的最愛、編號、語系 (可複選)、新進、排行、搜尋 (注音 / 筆劃 / 英數 / 編號 / 鍵盤)。我的最愛清單裡的歌曲可以直接從最愛刪除。
- **待播清單**：插播、順延、刪除；切歌、暫停、重播、單曲循環。已在待播清單的歌，在各歌曲列表 (含手機網頁) 的歌名前會顯示待播圖示 (YouTube 縮圖在右上角)；正在播放的歌不顯示。
- **人聲 / 伴唱**：一鍵切換，多音軌循環切換，可把目前聲道記為伴唱或固定聲道播放。
- **音量與音調**：每首歌記住最後音量、鎖定音量、升降調、男調/女調與固定音調。
- **手機網頁遠端點歌**：掃描 QR Code 即可用手機點歌與控制播放，可記名顯示點歌者。
- **YouTube 即時消除人聲**：任何 YouTube 原唱 MV 都能當伴唱帶唱，播放時即時消去人聲，不需另找 KTV 版；線上搜尋、下載至歌庫 (預設高畫質優先)，下載完自動點歌。
- **隨機播放**：待播清單沒歌時，自動從排行、新進或我的最愛挑歌。
- **跑馬燈與歌詞**：電視畫面顯示播放資訊與點歌提示。歌詞依序取用：歌曲旁同檔名的字幕檔 (`.ass` > `.ssa` > `.srt`，`.ass` 的樣式與逐字變色照檔案呈現)、影片內嵌的預設字幕軌、同檔名的 `.lrc` 檔，一次只顯示一種；YouTube 下載的影片也一樣。
- **錄音**：播放時把麥克風與播放的聲音混成 MP3 (320kbps)；隨機播放的歌不錄，開始錄音時錄音資料夾所在磁碟剩餘空間不到 10 GB 則該首不錄。
- **兩種播放引擎**：libmpv (預設) 或 DirectShow，皆支援硬體解碼。使用 DirectShow 時，播放中電視畫面的跑馬燈每秒只更新約 30 次 (依影片幀率而定)，開啟動態效果時更新的間隔還會不均勻，看起來會跳動 (關閉動態效果可改善)；libmpv 跟著螢幕更新率，沒有這個問題。
- **動態效果**：背景流動光暈 (切換分類換色、播放時呼吸、暫停時變暗、切歌時掃光)、玻璃質感半透明面板、點歌時歌名飛入待播清單；可用 `themesettings.json` 的 `VisualEffects` 一次關閉 (改了要重新啟動)。
- **歌庫**：Access (`CrazySong.mdb`) 或 SQLite (`CrazySong.db`)。執行目錄有 `CrazySong.db` 時優先使用 SQLite；`CrazySong.db` 由 CrazyKTV 加歌程式 (SongMgr) 的「匯出 SQLite 資料庫」產生。
- **配色與多國語言**：可自訂配色 (`SampleSettings/` 有範本，`StyleSimulator.exe` 可即時預覽)；介面語言檔放在 `Languages/`，可自行新增。
- **自動更新**：從本倉庫 (`sunnydays25/UltimateKtv-YC-`) GitHub Release 檢查並套用新版本。Release 附一份 `update.json` 清單，把發佈檔案分成主程式 (`App`)、解碼器 (`Codec` / `Codec_x86`)、工具 (`Tools`)、AI 背景服務 (`AiSidecar`)、AI 離線模型 (`AiModels`) 與加歌程式 (`SongMgr`) 等元件；更新時依檔案 SHA256 比對，只下載有變動的元件 (例如只改主程式時不必重抓解碼器、工具、Whisper 模型或 SongMgr)；歌庫、SongMgr 的歌庫/自訂語系會保留不覆蓋；使用者可能自行更新的工具 (`yt-dlp`/`yt-dlp_x86`/`ffmpeg`) 採「沒動過才更新」——與上次安裝的版本相同 (沒改過) 才更新成新版，被你 `yt-dlp -U` 或手動換過就保留、不蓋回 (基準記在執行目錄的 `update-baseline.json`)；Codec/Codec_x86 與 `ffplay`/`ffprobe` 維持雜湊同步。也可直接執行 `UltimateKtv.Updater.exe` 手動檢查 (x64 / x86 放在同一個資料夾時，依作業系統位元選擇要更新與啟動的主程式)。

### AI 歡唱強化功能 (AI Karaoke Features)

- **AI 雙行逐字動態歌詞與即時同步微調**：自動產出 `.ass` 雙行卡拉 OK 逐字變色字幕；內建繁簡雙向智慧檢索（LRCLIB 雲端快車道秒級匹配 + Whisper 本地 AI 背景慢車道轉錄對齊），具備中日英韓多語系防誤轉保護，支援手動補歌詞／重新抓取，並可由手機網頁端一鍵微調歌詞時間偏移（`±0.5s` 與一鍵歸零，電視畫面同步顯示偏移提示）。
- **AI 伴奏分離安全管線 (HT-Demucs)**：背景 Sidecar 整合 `VocalSeparator`（HT-Demucs ONNX），於模型就緒且系統可用記憶體充裕時自動分離高品質純伴奏音軌並提供乾淨人聲供音高萃取；內建硬體記憶體安全門檻（低記憶體環境自動鎖定 CPU 模式或安全退回即時分頻消人聲與原音分析），絕不阻斷點歌播放。
- **對唱／合唱多色歌詞與雙端互動選角**：智慧辨識男女對唱、合唱及任意雙歌手名稱標記（如歌手 A / 歌手 B / 合唱），以專屬雙色與合唱色區分歌詞段落；除電視畫面開場互動選角外，手機網頁遙控端亦會於對唱曲目自動浮現合唱選角列（全部伴唱／指定角色），隨時切換並自動聯動原唱／伴唱輔助。
- **YouTube 純淨舞台主題與檔案管理強化**：支援 YouTube 純淨背景模式（隱藏原片內嵌字幕／雜訊干擾，凸顯動態歌詞）並內建三款高質感**平滑漸層舞台背景**（`dark` 深邃純黑、`starry` 星海夜空、`concert` 演唱會微光，無硬邊色帶）即時切換；具備啟動載入點播紀錄、更名與刪除連帶清理衍生檔，以及中斷殘留暫存檔（`*.part` / `*.ytdl` / `*.tmp.m4a`）自動清理機制。
- **一鍵 AI 模型管理精靈 (v2.2.0)**：於「設定 → AI 模型管理」內建下載精靈，自動偵測本機記憶體與顯示卡並給予模型建議；支援 Whisper (`ggml-small-q5_1.bin`) 一鍵 HTTPS 斷點清理式安全下載與 SHA256 校驗（`htdemucs.onnx` 維持選擇性並支援自訂 HTTPS URL 或環境變數 `KTV_HTDEMUCS_URL`）。
- **「03 練唱」獨立練唱模式 (v2.2.0)**：主控台新增 `練唱` 按鈕，提供 MicNook 風格的非模態練唱視窗：支援樂句選取與區間循環（自動防震盪回跳）、保留音高的播放變速（`0.5x` – `1.5x`，手機網頁同步提供 `0.75x / 1.0x / 1.25x` 速控）、麥克風樂句錄音與「聽自己／聽原唱」即時回放對比，以及每首歌專屬本機練唱筆記（`*.practice.json`）。
- **即時音準導引、演唱音名徽章與 3D 樂句熱力圖結算卡**：電視畫面即時繪製膠囊式參考音高導引帶與演唱游標，右上角破框 3D 霓虹玻璃計分牌即時顯示「你的音」目前演唱音名徽章（如 `A3`、`C4`）並搭配動態評語爆發特效（`PERFECT!!` / `GREAT!` / `GOOD` / `COMBO` 連擊粒子）；曲終呈現大型 3D 總結算等級卡（`SSS` ~ `C`、音準、完成度、最高連擊），內建水平**樂句音準熱力圖 (Phrase Heatmap)** 與**最弱樂句時間點教練建議**。

### 一鍵安裝與完整性說明 (One-Zip All-in-One & Completeness)

- **單一壓縮檔解壓即唱 (v2.3.0+)**：只要到本倉庫 [Releases](https://github.com/sunnydays25/UltimateKtv-YC-/releases) 下載 **1 個**完整包 `UltimateKtv_2.3.0.0.zip`（需先安裝 .NET 8 Desktop Runtime），解壓即可直接使用，內含：
  - 主程式 **x64 + x86** (`UltimateKtv.exe` / `UltimateKtv_x86.exe`)、`Updater`、`StyleSimulator`
  - **加歌程式 SongMgr** (`CrazyKTV_SongMgr.exe`、`SQLite.Interop.dll`、`SongMgr\`)，亦可直接從「設定 → 加歌程式管理」一鍵開啟
  - **AI 背景服務 `AiSidecar`** (x64，已排除 `DirectML.Debug.*` 與 `*.pdb`)
  - **Whisper 離線語音辨識模型 (`AiSidecar\Models\ggml-small-q5_1.bin`)** — 已內建於完整包，離線即可轉錄對齊逐字歌詞！
  - **`libmpv-2.dll`** (x64 / x86)、**LAV Filters** (`Codec\` / `Codec_x86\`)、**`yt-dlp` / `ffmpeg`** (`Tools\`)
- **完全自託管 (Self-Contained)**：`SongMgrSrc/`（GPL-2.0）已內建於本倉庫並在 CI 直接建置；`deps-libmpv` 與 `deps-ai-models` 皆鏡像託管於本倉庫 Releases，執行期與 CI 不再依賴 `JordanChiang/UltimateKtv` 或 `JordanChiang/SongMgr`。
- **AI 模型說明**：
  - Whisper 模型 (`ggml-small-q5_1.bin`) 隨完整包內建，並獨立打包為 `UltimateKtv_AiModels_<版本>.zip` 元件供差異更新；如需重新下載，「設定 → AI 模型管理」預設會從本倉庫 `deps-ai-models` 下載並執行 SHA256 校驗（上游備援為 Hugging Face `ggerganov/whisper.cpp`）。
  - **HT-Demucs 人聲分離模型 (`htdemucs.onnx`)** 仍為**選擇性**元件（建議 **8 GB 以上記憶體 / GPU** 電腦使用），不隨倉庫或發行包散布；未提供模型或記憶體低於安全門檻時，自動退回即時分頻消人聲（L−R）與原音音準分析，不影響點歌播放。如需啟用可自行放入 `AiSidecar\Models\` 或設定環境變數 `KTV_HTDEMUCS_URL`。
- **加歌程式 SongMgr 注意事項**：與 `CrazySong.db` SQLite 歌庫完全相容（若直接在 SongMgr 內更名／刪除 YouTube 歌曲，不會同步清理 `.ass` / `.pitch` / `.ai.json` / `.inst.m4a` 等 AI 衍生檔，建議於 UltimateKtv 內操作）。
- **已知限制 / 未來可強化項目**：CI 自動測試目前針對 x64 執行主程式與 AI 單元測試（已另外納入 x86 編譯檢查）；`htdemucs.onnx` 因無統一官方單檔載點，需由使用者自行提供或透過模型精靈填入自訂 HTTPS 網址。

---

## 畫面截圖 (Screenshots)

### 主控台點歌
![主控台點歌](Docs/Host.jpg)

### 手機網頁點歌
<img src="Docs/web.jpg" alt="手機網頁點歌" width="320">

### StyleSimulator 配色預覽
![StyleSimulator 配色預覽](Docs/StyleSimulator1.jpg)

---

## 使用說明 (User Guide)

### 設定視窗

**系統控制**
- **退出程式**：完全關閉 UltimateKtv。
- **介面語言**：切換程式介面語言，對應 `Languages/` 目錄下的語言檔。

**顯示與操作**
- **點播螢幕顯示**：開啟時主控台同步顯示播放畫面預覽；關閉可節省系統資源。
- **保持全螢幕播放**：開啟時影片拉伸填滿螢幕；關閉則維持原始長寬比 (可能出現黑邊)。
- **限制游標於主螢幕**：把滑鼠游標限制在主控台螢幕內，避免移到電視畫面干擾播放。

**點歌與歌庫**
- **新進歌曲天數**：歌曲加入後幾天內算「新進歌曲」。
- **歌曲排序方式**：點播次數 (依熱門程度)、加歌日期 (新歌在前)、字數。
- **語系點歌複選**：語系點歌時可同時選多個語系。
- **舊版聲道定義**：以相容舊版點歌系統的方式判定人聲/伴唱音軌。
- **點播次數更新**：播放進度超過多少百分比才計入一次點播次數 (10% - 90%)。
- **播放記錄自動保存次數**：保留最近幾次的播放記錄 (1 - 10)。
- **網路點播使用者記名**：手機點歌時記錄並顯示點歌者名稱。
- **更換歌庫磁碟代號**：歌曲檔案搬到其他磁碟或磁碟代號改變時，指定新的歌庫路徑。
- **YouTube 下載目錄**：YouTube 影片存放的資料夾 (預設為程式目錄的 `YoutubeDownloads/`)，可改到其他資料夾 (例如空間較大的磁碟)。原目錄已下載的影片不會自動搬移，要沿用請自行把檔案搬到新目錄，否則再點時會重新下載。
- **隨機播放**：待播清單沒有歌時，自動從指定類別 (國語排行、台語排行、新進歌曲、全部排行、我的最愛) 隨機挑歌，並可指定預設用「人聲」或「伴唱」。

**播放效能**
- **預先讀取**：提早把待播清單的下一首載入記憶體。歌曲放在 NAS 或較慢的裝置上時，開啟可減少換歌延遲。
- **APP記錄檔**：記錄詳細的運作日誌 `UltimateKtv_Log.txt`，供除錯使用，一般保持預設即可。

**影音硬體**
- **音響增益值**：全域音量增益 (100 - 500)，整體音量偏小時可調高。
- **播放引擎**：libmpv (預設) 或 DirectShow。找不到 `libmpv-2.dll` 時自動改用 DirectShow；變更後需重新啟動。DirectShow 播放中電視畫面的跑馬燈每秒只更新約 30 次，開啟動態效果時還會跳動，建議使用 libmpv (或關閉動態效果)。
- **視訊渲染器** (DirectShow)：VMR9 相容性較佳；EVR 效能與畫質較佳，Windows 10/11 建議使用。
- **音訊輸出裝置**：有多個音效輸出時，選擇接擴大機或喇叭的裝置。
- **啟用硬體解碼**：用顯示卡協助解碼，降低 CPU 使用率。主要對 CPU 較弱的電腦，或 HEVC、4K 等解碼量大的影片有幫助；較新的 CPU 播一般 1080p KTV 影片時，軟體解碼的負擔本來就低，開不開差異不大。
- **硬體解碼方式**：自動偵測、NVIDIA、Intel、DXVA2、D3D11，建議用自動偵測。

**錄音**
- **啟用錄音功能**、**錄音輸入裝置**、**錄音檔存放路徑**：開啟後播放歌曲時同步錄音，存到指定目錄。

**網路服務**
- **遠端點歌伺服器**：開啟區網內的手機點歌服務，畫面會顯示區網 QR Code。
- **公網IP連線**：設定對外連線的埠號。路由器設好轉發後，可用這個埠號產生 QR Code 讓外部網路的朋友連線點歌。

### YouTube 點歌與即時消除人聲
網路上找得到的歌，幾乎都能直接拿來唱：在主畫面的「Youtube」或手機網頁的「YouTube 點歌」搜尋影片並點歌，程式會下載到歌庫 (預設 `YoutubeDownloads/`，可在設定視窗更換)，下載完成自動加入待播清單。之後點過的影片會留在點播記錄，再點不必重新下載。

- **即時消除人聲**：播放時即時以分頻方式消去混在正中央的主唱人聲，保留伴奏。只在人聲頻段 (約 200 Hz – 12 kHz) 把左右聲道相減 (L−R)，低於此頻段的大鼓、貝斯與高於此頻段的鈸照原曲保留，不會像全頻相減那樣聲音變薄。原唱 MV、現場版、沒有 KTV 版本的冷門歌，都能當伴唱帶唱。
- **預設就是伴唱**：`YoutubeDefaultNoVocal` 預設開啟，YouTube 歌曲一開播就是消人聲狀態。個別影片的開播聲道記在點唱紀錄 (`YoutubeSongList.Track`：0=立體聲、1=左、2=右、3=消人聲)，可用 SongMgr 修改；新下載的影片依此設定寫入。
- **人聲/伴唱隨時切換**：按「人聲」聽原唱 (立體聲)，按「伴唱」回到消人聲；手機網頁的人聲/伴唱按鈕同樣有效。
- **兩種播放引擎效果一致**：DirectShow 與 libmpv 使用相同的消人聲處理。
- **高畫質下載**：`HighQualityYoutube` 開啟時優先下載 1080p / 720p。
- **剩餘空間**：影片長度與檔案大小不限，但下載目錄所在磁碟剩餘空間不到 10 GB 時不下載，主畫面會跳出提示 (手機網頁也會顯示下載失敗)；已下載過的影片照常播放。
- **我的最愛與插播**：點播記錄與我的最愛裡的影片和一般歌曲一樣能插播 (主畫面)；按 ♥ 加入我的最愛 (搜尋結果在縮圖左上角，點播記錄也可長按歌曲)；我的最愛清單裡的影片在主畫面與手機網頁都能直接點，還沒下載過的會先下載。插播在下載完成後才排到第一首。
- **播放紀錄**：YouTube 歌曲也會記入今日點唱與每次開機的點唱紀錄；待播清單的歌手欄顯示影片長度。

> 消人聲的原理是消去左右聲道相同的聲音，主唱放在正中央的歌曲效果最好；和聲、殘響或錄成單聲道的影片可能會留下部分人聲。

### 主畫面進階操作
- **人聲按鈕 (點擊)**：切換人聲；多音軌的歌曲會循環切換音軌。
- **人聲按鈕 (長按或右鍵)**：開啟進階選單
  - **設定此聲道為伴唱**：把目前聲道記為這首歌的伴唱，寫入歌庫。
  - **固定此聲道播放**：鎖定全系統的聲道輸出 (例如只輸出左聲道)，換歌也維持，直到再按人聲/伴唱解除。
- **音量**：每首歌最後播放的音量會自動記住並寫入歌庫；可鎖定音量讓每首歌都用同一音量。

### 手機網頁點歌
用手機掃描 QR Code 或輸入網址進入網頁版點歌。

- **點歌選單**
  - **搜尋歌曲**：輸入歌名或歌手搜尋，可依語言 (國/台/粵/英/日/韓) 篩選。
  - **歌星點歌**：依類別 (男/女/團體/外國) 瀏覽歌手並顯示歌星照片，沒有歌曲的歌星自動隱藏。
  - **新進點歌**：瀏覽最新加入的歌曲。
  - **排行點歌**：熱門點播排行，「單曲」與「合唱」分開排行。
  - **我的最愛**：點自己收藏的歌曲 (含 YouTube 影片)。
  - **YouTube 點歌**：線上搜尋 YouTube 影片並下載至歌庫，播放時即時消除人聲；可查看點播記錄。
  - **編號點歌**：直接輸入 5 或 6 位數編號點歌。
- **播放控制**
  - **點播清單**：查看已點歌曲，可插播 (移到第一首)、順延 (往後一位) 與刪除。
  - **切歌**、**人聲/伴唱**切換。
  - **合唱選角**：播放對唱／合唱歌曲時自動顯示選角列，可遠端切換全部伴唱或指定演唱角色。
  - **歌詞微調**：一鍵調整字幕時間偏移 (`-0.5s` / `歸零` / `+0.5s`)，即時修正歌詞快慢不同步。
  - **設定選單**：音量 +/-、固定音量；升調、降調、原調；遠端結束程式。
- **其他**
  - **使用者記名**：設定開啟記名時，點播清單會顯示每首歌是誰點的。

### settings.json 進階設定
執行目錄的 `settings.json` 是所有設定的存放處，每一項都附有說明。下列設定只能在這裡修改 (改完重新啟動程式)：

| 設定 | 說明 |
| :--- | :--- |
| `ConsoleScreen` / `PlayerScreen` | 主控台與電視畫面使用的螢幕編號 |
| `SoundCurve` / `SoundCurveExponent` | 音量曲線 (線性 / 指數 / 對數) 與指數曲線形狀 |
| `HttpServerIp` / `HttpServerPort` | 遠端點歌伺服器監聽的 IP 與埠號 (預設 `0.0.0.0:8080`，埠號被占用時自動換) |
| `WebDefaultNumOrder` | 手機網頁開啟時直接進入「編號點歌」 |
| `VisualSingerStyle` / `SingerPhotoPath` / `VisualSingerNameFontSize` | 歌星照片顯示、照片目錄與歌星姓名字體大小 |
| `HighQualityYoutube` / `YoutubeDefaultNoVocal` | YouTube 優先下載高畫質、預設消除人聲 |
| `YoutubePureBackgroundMode` / `YoutubeStageTheme` | YouTube 純淨舞台背景模式與主題 (`dark` 深邃純黑 / `starry` 星海夜空 / `concert` 演唱會微光) |
| `YoutubeSearchCount` / `YoutubeDownloadDir` | YouTube 搜尋筆數 (10 - 100) 與下載目錄 |
| `GitHubRepoUrl` | 檢查更新使用的 GitHub 倉庫 (格式: `Owner/Repo`，預設 `sunnydays25/UltimateKtv-YC-`) |

**跑馬燈與提示**

A. 播放中歌曲跑馬燈 (滾動式)
- `MarqueeTextString1`：點播歌曲且待播清單有歌時的文字範本
- `MarqueeTextString2`：點播歌曲且待播清單沒歌時的文字範本
- `MarqueeTextString3`：隨機播放且待播清單沒歌時的文字範本
- `MarqueeTextStartup`：啟動時在電視畫面顯示的文字範本
- 範本參數：`{0}`=目前歌名、`{1}`=目前歌手、`{2}`=下首歌名、`{3}`=下首歌手、`{4}`=區網網址、`{5}`=外網網址、`{6}`=點歌人、`{7}`=下首點歌人 (`{2}` `{3}` `{7}` 只在 `MarqueeTextString1` 有效)
- 樣式：`MarqueeTextFontFamily` (預設 微軟正黑體)、`MarqueeTextFontWeight` (預設 Bold)、`MarqueeTextFontSize` (12 - 128，預設 46)、`MarqueeTextFontStrokeThickness` (0 - 32，預設 8)、`MarqueeTextFillColor` (預設 `#FFFFFF`)、`MarqueeTextStrokeColor` (預設 `#000000`)
- 動畫：`MarqueeTextTimeHold` (單趟結束後停留毫秒，預設 1000)、`MarqueeTextTimeDuration` (速度 像素/秒，100 - 1000，預設 200)、`MarqueeTextPlayCount` (重複次數 0 - 10，0 為不顯示，預設 2)

B. 點播成功提示
- `MarqueeSongAddedString`：點歌成功時的文字範本 (`{0}`=歌名、`{1}`=歌手、`{4}`=區網網址、`{5}`=外網網址、`{6}`=網路點歌者，預設 `點播歌曲：{1} - {0}`)
- `MarqueeSongAddedFontFamily` (預設 微軟正黑體)、`MarqueeSongAddedFontSize` (12 - 128，預設 46)、`MarqueeSongAddedFillColor` (預設 `#90EE90`)、`MarqueeSongAddedTimeDuration` (顯示秒數 0 - 60，0 為不顯示，預設 3)

C. 系統廣播 (音量 / 音調 / 聲道 / 狀態) 提示
- `MarqueeBroadcastFontFamily` (預設 微軟正黑體)、`MarqueeBroadcastFontSize` (12 - 128，預設 48)、`MarqueeBroadcastFillColor` (預設 `#FFD700`)、`MarqueeBroadcastTimeDuration` (顯示秒數 0 - 60，0 為不顯示，預設 3)

---

## 系統建置環境 (Build Environment)

| 項目 | 說明 |
| :--- | :--- |
| **作業系統 (OS)** | Windows 10 / 11 |
| **開發框架 (Framework)** | .NET 8.0 (`net8.0-windows`) |
| **使用者介面 (UI)** | WPF (Windows Presentation Foundation) |
| **目標平台 (Platform)** | x86 / x64 |
| **開發工具 (IDE)** | Visual Studio 2022 |
| **核心套件 (NuGet)** | <ul><li>`MaterialDesignThemes` / `MaterialDesignColors` (UI 視覺框架)</li><li>`Microsoft.AspNetCore.Server.Kestrel` (內建網頁伺服器)</li><li>`JetDatabaseWriter` (Access 歌庫存取，純 managed、不需 Access 引擎)；`System.Data.SQLite` + `SQLitePCLRaw.lib.e_sqlite3` (SQLite 歌庫)</li><li>`YoutubeExplode` (YouTube 解析，yt-dlp 失敗時的退路)</li><li>`NAudio` (錄音)</li><li>`Newtonsoft.Json` (網頁點歌 API、更新檢查)</li><li>`QRCoder` (網頁點歌 QR Code 產生)</li></ul> |
| **播放引擎 (DirectShow)** | `CrazyKTV_MediaKit`、`DirectShowLib-2005`、LAV Filters (分離/影像/音訊解碼)、`SoundTouchDS` (升降調)、`AudioMixerDS` (消人聲、增益、限制器)，放在 `Codec/` (x64) 與 `Codec_x86/` (x86) |
| **播放引擎 (libmpv，預設)** | `libmpv-2.dll` 超過 GitHub 檔案上限不在 repo 中，建置時由 `Tools/Get-Libmpv.ps1` 自動下載 (x86 固定 20260412 版) |
| **外部工具** | `Tools/yt-dlp.exe` (x64 版用) 與 `Tools/yt-dlp_x86.exe` (x86 版用，32 位元 Windows 也能執行) 下載 YouTube、`Tools/ffmpeg.exe` (影像與音訊合併) |
| **執行需求** | 需安裝 .NET 8 Desktop Runtime (x64 版用 x64、x86 版用 x86 的 Runtime)；Access 歌庫 (`CrazySong.mdb`) 與 SQLite 歌庫都不需另外安裝 Microsoft Access Database Engine |
| **測試** | xUnit (`Tests/UltimateKtv.Tests`) |

**建置與測試**
```bash
# 需建置整個方案 (Updater、StyleSimulator、Tests 會連結主程式的部分原始檔)；平台只有 x86 / x64
dotnet build UltimateKtv.sln -p:Platform=x64

# 單元測試 (略過需連網的 YouTube 測試與需本機音效裝置的硬體測試)
dotnet test Tests/UltimateKtv.Tests/UltimateKtv.Tests.csproj -p:Platform=x64 --filter "Category!=Network&Category!=Hardware"
```
x64 輸出 `UltimateKtv.exe`，x86 輸出 `UltimateKtv_x86.exe`；相依 DLL 會在建置後搬到輸出目錄的 `libs\`。

**發佈 (Publish)**

發佈設定 (`Properties/PublishProfiles/FolderProfile.pubxml`) 為單一檔案 (`PublishSingleFile`)、framework-dependent、ReadyToRun。x64 與 x86 各發佈一次，可以發佈到同一個資料夾，兩者互不覆蓋：

```
UltimateKtv.exe / UltimateKtv_x86.exe       主程式 (受控 DLL 大多已包進 exe)
Codec\ / Codec_x86\                         各自的播放引擎 (不包進 exe，MediaKit 需以實體檔存在)
runtimes\win-x64\ / win-x86\                各自的 SQLite 原生檔 (e_sqlite3.dll)
libs\win-x64\ / win-x86\                    各自未包進 exe 的相依 DLL (目前為 MaterialDesign)
Tools\  Languages\  wwwroot\                兩者共用
```

`Images\`、`UltimateKtv.Updater.exe` (`Updater/` 另外發佈)、`StyleSimulator.exe` 等不在主程式的發佈輸出中，打包時需另外放入。舊版安裝資料夾留下的 `UltimateKtv.dll`、`*.deps.json`、`*.runtimeconfig.json`、`*.dll.config`，以及 `libs\` 根目錄的 DLL 不會被新版讀取，可保留或刪除 (`libs\win-x64\`、`libs\win-x86\` 是新版使用的，不可刪)。

**產生 Release 附檔**

把 x64、x86 與執行期資產都放進同一個發佈資料夾後，執行 `scripts/pack-release.ps1` 產生要上傳到 GitHub Release 的附檔：

```bash
powershell -ExecutionPolicy Bypass -File scripts\pack-release.ps1 -PublishDir <發佈資料夾>
```

會輸出 `update.json` (更新清單)、各元件 zip (`UltimateKtv_App_*`、`Codec_*`、`Codec_x86_*`、`Tools_*`、`AiSidecar_*`、`AiModels_*`、`SongMgr_*`) 與完整安裝包 (`UltimateKtv_<版本>.zip`)。

> **完全整合發行**：CI (`release.yml`) 會自動由本倉庫 `SongMgrSrc/` 建置 SongMgr、並由本倉庫 `deps-libmpv` / `deps-ai-models` 預發行版下載 `libmpv-2.dll` 與 `ggml-small-q5_1.bin` 併入同一個 `UltimateKtv_<版本>.zip` 完整包（同時維持獨立元件 zip 供差異更新）。與上一版清單相同的元件不會重新打包、直接沿用舊 Release 的下載網址；也因此**舊 Release 的附檔不能刪除**。建立 tag 為版本號的 Release 時，`update.json` 與完整包一定要上傳。

---

## 專案結構 (Project Structure)

原始碼依功能分資料夾，根目錄只放程式外殼 (`App`、`StartupSplash`、`MainWindow.xaml` 與依功能拆開的 `MainWindow.*.cs`)。

| 資料夾 | 內容 |
| :--- | :--- |
| `Playback/` | 播放場次、待播清單與練唱控制器 `PracticeController` (不依賴 WPF，可單元測試) |
| `Player/` | 播放引擎 (DirectShow / libmpv)、電視畫面視窗、錄音 |
| `Library/` | 資料庫存取與歌庫 (歌曲查詢與寫入) |
| `Settings/` | 設定檔與設定視窗 |
| `Themes/` | 配色、字型與按鈕樣式 |
| `Localization/` | 介面多國語言 (語言檔在 `Languages/`) |
| `Remote/` | 手機網頁遠端點歌的 HTTP 伺服器 (網頁在 `wwwroot/`) |
| `Youtube/` | YouTube 搜尋、下載佇列與縮圖快取 |
| `Marquee/` | 跑馬燈 |
| `Lyrics/` | 歌詞來源規則 (字幕檔 / 內嵌字幕軌 / LRC)、LRC 解析 |
| `AiSidecar/` | AI 歌詞轉錄對齊、HT-Demucs 伴奏分離與音高萃取背景服務 |
| `Singers/` | 歌星照片與歌星清單 |
| `Update/` | 檢查與下載更新 (套用更新的 `Updater/` 是獨立程式) |
| `Infrastructure/` | 記錄檔、資源監控、電源管理等共用元件 |
| `Tests/` | 單元測試 (xUnit) |
| `StyleSimulator/` | 獨立的配色預覽工具 (讀寫自己所在資料夾的 `settings.json` / `themesettings.json`，與主程式放在同一個資料夾使用，或用「選擇 UltimateKtv 程式目錄」指定) |

`Codec*`、`Images`、`Languages`、`Tools`、`wwwroot`、`SampleSettings` 與歌庫 `CrazySong.mdb` / `CrazySong.db` 是執行時使用的資料與範本，保留在根目錄。

---

## 記錄檔資源使用紀錄 (Resource Usage Log)

程式執行目錄下的 `UltimateKtv_Log.txt` 會記錄程式的資源使用情況，用於追查記憶體洩漏或長時間執行後變慢的問題。

**記錄時機**
- 程式啟動時 (`Startup`)
- 之後每 5 分鐘一筆 (`Periodic`)
- 每首歌曲開始播放時 (`Song started`)
- 程式關閉時 (`Shutdown`)

**格式範例**
```
[21:05:00.123] [INFO] [Resource] Song started: WorkingSet=412MB (Peak=455MB), Private=520MB, ManagedHeap=85MB, GCCommitted=110MB, GC0/1/2=120/40/8, GCPause=95ms, CPU=6.3%, Threads=42, Handles=1180, GDI=210, USER=95, Uptime=1.25h
```

| 欄位 | 說明 |
| :--- | :--- |
| **WorkingSet / Peak** | 目前與最高的實體記憶體用量 |
| **Private** | 程式自己佔用的記憶體，持續上升通常代表記憶體洩漏 |
| **ManagedHeap / GCCommitted** | .NET 物件用掉的記憶體 |
| **GC0/1/2、GCPause** | 記憶體回收的累計次數與累計暫停時間 |
| **CPU** | 與上一筆之間的平均 CPU 使用率 (已除以核心數) |
| **Threads / Handles** | 執行緒數量、系統資源代號數量 |
| **GDI / USER** | 視窗繪圖物件數量，各有 10000 的上限，到了就會畫不出來或當掉 |
| **Uptime** | 程式已執行的時數 |

長時間使用後，比較各筆的 Private、Handles、GDI 是否持續上升，即可判斷是否有資源洩漏。記錄間隔可修改 `ResourceMonitor.Interval` (`Infrastructure/ResourceMonitor.cs`)。

---

## 授權 (License)

- **UltimateKtv 主程式與 AI 功能原始碼**：以 [MIT License](LICENSE) 授權 (`Copyright (c) 2026 JordanChiang`)。
- **加歌程式 `SongMgrSrc/`**：自上游 [JordanChiang/SongMgr](https://github.com/JordanChiang/SongMgr) 納入本倉庫並於 CI 建置，依原專案 **[GPL-2.0](SongMgrSrc/LICENSE)** 條款授權（獨立授權文件見 `SongMgrSrc/LICENSE`）。
- **其他第三方元件**：`Codec/`、`Codec_x86/`、`Tools/`、NuGet 套件、自託管鏡像之 `deps-libmpv` 與 `ggml-small-q5_1.bin` 各依其授權條款散布，完整清單與說明請見 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)（例如 LAV Filters 為 GPL-2.0，見 `Codec/COPYING`）。
