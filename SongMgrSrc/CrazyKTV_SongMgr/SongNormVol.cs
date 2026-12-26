using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Data;
using System.Data.Common;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CrazyKTV_SongMgr
{
    // ─────────────────────────────────────────────────────────────────────────
    //  SongNormVol – 音量正規化 tab
    //  Uses Global.SongMaintenanceReplayGainVolume as the base ("基準音量").
    //  Writes the suggested volume to DB (Song_Volume field), NOT to the file.
    // ─────────────────────────────────────────────────────────────────────────
    public partial class MainForm : Form
    {
        // ── Controls (created by InitSongNormVolTab) ──────────────────────────
        private NormVolView  NormVol_View;
        private TabPage      NormVol_TabPage;
        private TextBox      NormVol_Singer_TextBox;
        private Button       NormVol_Search_Button;
        private TextBox      NormVol_BaseVol_TextBox;    // 基準音量, shared with SongMaintenance_ReplayGain_TextBox
        private CheckBox     NormVol_FastMode_CheckBox;  // 快速分析 option
        private ComboBox     NormVol_SearchType_ComboBox;
        private DataGridView NormVol_DataGridView;
        private RichTextBox  NormVol_Log_TextBox;
        private Button       NormVol_Start_Button;
        private Button       NormVol_Cancel_Button;
        private Button       NormVol_Write_Button;
        private Label        NormVol_Status_Label;

        // ── State ─────────────────────────────────────────────────────────────
        private CancellationTokenSource NormVol_CTS;
        private ManualResetEventSlim    NormVol_PauseEvent = new ManualResetEventSlim(true);

        // ── Column name constants ─────────────────────────────────────────────
        internal const string NV_COL_LANG      = "NormVol_Lang";
        internal const string NV_COL_NAME      = "NormVol_SongName";
        internal const string NV_COL_SINGER    = "NormVol_Singer";
        internal const string NV_COL_TRACKDISP = "NormVol_TrackDisp";   // visible: 音軌
        internal const string NV_COL_ORIGVOL   = "NormVol_OrigVol";
        internal const string NV_COL_SUGVOL    = "NormVol_SugVol";
        // hidden helper columns
        internal const string NV_COL_SONGID    = "NormVol_SongId";
        internal const string NV_COL_PATH      = "NormVol_Path";
        internal const string NV_COL_FILE      = "NormVol_File";
        internal const string NV_COL_TRACK     = "NormVol_Track";       // hidden: raw int for FFmpeg
        internal const string NV_COL_RGAIN     = "NormVol_ReplayGain";

        // ─────────────────────────────────────────────────────────────────────
        //  Construction / initialisation
        // ─────────────────────────────────────────────────────────────────────
        public void InitSongNormVolTab()
        {
            NormVolView view = new NormVolView(Global.SongMaintenanceReplayGainVolume);
            NormVol_View                = view;
            NormVol_TabPage             = view.Page;
            NormVol_SearchType_ComboBox = view.SearchType;
            NormVol_Singer_TextBox      = view.Keyword;
            NormVol_Search_Button       = view.Search;
            NormVol_BaseVol_TextBox     = view.BaseVol;
            NormVol_FastMode_CheckBox   = view.FastMode;
            NormVol_Status_Label        = view.Status;
            NormVol_DataGridView        = view.Grid;
            NormVol_Log_TextBox         = view.Log;
            NormVol_Start_Button        = view.Start;
            NormVol_Cancel_Button       = view.Cancel;
            NormVol_Write_Button        = view.Write;

            NormVol_Singer_TextBox.KeyPress       += NormVol_Singer_TextBox_KeyPress;
            NormVol_BaseVol_TextBox.KeyPress      += NormVol_BaseVol_TextBox_KeyPress;
            NormVol_BaseVol_TextBox.Validating    += NormVol_BaseVol_TextBox_Validating;
            NormVol_BaseVol_TextBox.Validated     += NormVol_BaseVol_TextBox_Validated;
            NormVol_Search_Button.Click           += NormVol_Search_Button_Click;
            NormVol_DataGridView.CellDoubleClick  += NormVol_DataGridView_CellDoubleClick;
            NormVol_Start_Button.Click            += NormVol_Start_Button_Click;
            NormVol_Cancel_Button.Click           += NormVol_Cancel_Button_Click;
            NormVol_Write_Button.Click            += NormVol_Write_Button_Click;

            MainTabControl.TabPages.Add(NormVol_TabPage);
        }

        private void NormVol_AppendLog(string text, Color? color = null)
        {
            Console.WriteLine(text);
            if (NormVol_Log_TextBox == null) return;
            if (NormVol_Log_TextBox.InvokeRequired)
            {
                NormVol_Log_TextBox.Invoke((Action)(() => NormVol_AppendLog(text, color)));
                return;
            }

            string timestamp = DateTime.Now.ToString("HH:mm:ss");
            Color textColor = color ?? ((text.Contains("失敗") || text.Contains("錯誤")) ? Color.Red : Color.LightGreen);

            NormVol_Log_TextBox.SelectionStart = NormVol_Log_TextBox.TextLength;
            NormVol_Log_TextBox.SelectionLength = 0;
            NormVol_Log_TextBox.SelectionColor = textColor;
            NormVol_Log_TextBox.AppendText(string.Format("[{0}] {1}\r\n", timestamp, text));
            NormVol_Log_TextBox.SelectionColor = NormVol_Log_TextBox.ForeColor;
            NormVol_Log_TextBox.SelectionStart = NormVol_Log_TextBox.Text.Length;
            NormVol_Log_TextBox.ScrollToCaret();
        }

        // Called when the tab becomes visible so the box reflects any change saved in the SongMaintenance tab.
        // While an analysis runs the box is locked and keeps showing the value that analysis uses.
        internal void NormVol_RefreshBaseVol()
        {
            if (NormVol_BaseVol_TextBox != null && NormVol_BaseVol_TextBox.Enabled)
            {
                NormVol_BaseVol_TextBox.Text = Global.SongMaintenanceReplayGainVolume;
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        //  基準音量 – 1 ~ 100, saved as soon as it is valid
        // ─────────────────────────────────────────────────────────────────────
        internal const int NormVol_BaseVolMin = 1;
        internal const int NormVol_BaseVolMax = 100;
        internal const int NormVol_BaseVolDefault = 50;
        private const string NormVol_BaseVolRangeMsg = "基準音量只能輸入 1 ~ 100 的值!";
        private const string NormVol_BaseVolDigitsMsg = "基準音量只能輸入數字!";

        /// <summary>
        /// The 基準音量 setting as a number. A value outside 1 ~ 100 (an old 設定檔 could hold 0, which 歌庫維護 used to
        /// accept) is replaced by the default and saved, so every tab shows and uses the same value.
        /// </summary>
        internal static int NormVol_EnsureValidBaseVol()
        {
            int value;
            if (int.TryParse(Global.SongMaintenanceReplayGainVolume, out value) &&
                value >= NormVol_BaseVolMin && value <= NormVol_BaseVolMax)
            {
                return value;
            }
            Global.SongMaintenanceReplayGainVolume = NormVol_BaseVolDefault.ToString();
            SongMgrSettings.Save("SongMaintenanceReplayGainVolume");
            return NormVol_BaseVolDefault;
        }

        private void NormVol_BaseVol_TextBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == (char)13)
            {
                e.Handled = true;
                NormVol_Singer_TextBox.Focus();   // leaving the box validates and saves it
                return;
            }
            if (!char.IsDigit(e.KeyChar) && e.KeyChar != (char)8 && e.KeyChar != (char)27)
            {
                e.Handled = true;
                NormVol_Status_Label.Text = NormVol_BaseVolDigitsMsg;
            }
        }

        private void NormVol_BaseVol_TextBox_Validating(object sender, System.ComponentModel.CancelEventArgs e)
        {
            int value;
            if (!int.TryParse(NormVol_BaseVol_TextBox.Text.Trim(), out value) ||
                value < NormVol_BaseVolMin || value > NormVol_BaseVolMax)
            {
                NormVol_Status_Label.Text = NormVol_BaseVolRangeMsg;
                e.Cancel = true;
                return;
            }
            NormVol_BaseVol_TextBox.Text = value.ToString();   // drops leading zeros and blanks
            if (NormVol_Status_Label.Text == NormVol_BaseVolRangeMsg || NormVol_Status_Label.Text == NormVol_BaseVolDigitsMsg)
            {
                NormVol_Status_Label.Text = "";
            }
        }

        private void NormVol_BaseVol_TextBox_Validated(object sender, EventArgs e)
        {
            string value = NormVol_BaseVol_TextBox.Text;
            if (value == Global.SongMaintenanceReplayGainVolume) return;

            Global.SongMaintenanceReplayGainVolume = value;
            SongMgrSettings.Save("SongMaintenanceReplayGainVolume");
            SongMaintenance_ReplayGain_TextBox.Text = value;
            NormVol_Status_Label.Text = string.Format("基準音量已設為 {0} (歌庫維護的音量平衡與加歌音量分析也會使用此值)。", value);
        }

        // ─────────────────────────────────────────────────────────────────────
        //  Search
        // ─────────────────────────────────────────────────────────────────────
        private void NormVol_Singer_TextBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            if ((int)e.KeyChar == 13) NormVol_Search_Button_Click(sender, EventArgs.Empty);
        }

        private void NormVol_Search_Button_Click(object sender, EventArgs e)
        {
            string keyword = NormVol_Singer_TextBox.Text.Trim();
            var searchType = (NormVolSearch.SearchType)NormVol_SearchType_ComboBox.SelectedIndex;

            if (NormVolSearch.NeedsKeyword(searchType) && string.IsNullOrEmpty(keyword))
            {
                NormVol_Status_Label.Text = "請輸入搜尋關鍵字。";
                return;
            }

            if (!Global.CrazyktvDatabaseStatus)
            {
                NormVol_Status_Label.Text = "資料庫尚未連線。";
                return;
            }

            NormVol_RefreshBaseVol();
            NormVol_DataGridView.Rows.Clear();
            NormVol_Status_Label.Text     = "正在搜尋...";
            NormVol_Start_Button.Enabled  = false;
            NormVol_Write_Button.Enabled  = false;
            NormVol_Cancel_Button.Enabled = false;

            Task.Factory.StartNew(() =>
            {
                DataTable dt = null;
                try
                {
                    dt = NormVolSearch.Run(searchType, keyword, Global.CrazyktvDatabaseFile);
                }
                catch (Exception ex)
                {
                    this.BeginInvoke((Action)delegate ()
                    {
                        NormVol_Status_Label.Text = "搜尋失敗: " + ex.Message;
                    });
                    return;
                }

                if (dt != null)
                {
                    this.BeginInvoke((Action)delegate ()
                    {
                        NormVol_View.ShowSongs(dt);

                        NormVol_Status_Label.Text = string.Format("搜尋完成，共 {0} 首歌曲。", dt.Rows.Count);
                        NormVol_Start_Button.Enabled = (dt.Rows.Count > 0);
                    });
                }
            });
        }

        // ─────────────────────────────────────────────────────────────────────
        //  Row double-click → play via DShowForm
        // ─────────────────────────────────────────────────────────────────────
        private void NormVol_DataGridView_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;

            DataGridViewRow row = NormVol_DataGridView.Rows[e.RowIndex];
            string songPath = row.Cells[NV_COL_PATH].Value?.ToString() ?? "";
            string songFile = row.Cells[NV_COL_FILE].Value?.ToString() ?? "";
            string filePath = Path.Combine(songPath, songFile);

            if (!File.Exists(filePath))
            {
                string msg = "【" + songFile + "】檔案不存在。";
                NormVol_Status_Label.Text = msg;
                NormVol_AppendLog(string.Format("播放失敗: {0} ({1})", msg, filePath));
                return;
            }

            string songId     = row.Cells[NV_COL_SONGID].Value?.ToString() ?? "";
            string songLang   = row.Cells[NV_COL_LANG].Value?.ToString()   ?? "";
            string singer     = row.Cells[NV_COL_SINGER].Value?.ToString()  ?? "";
            string songName   = row.Cells[NV_COL_NAME].Value?.ToString()    ?? "";
            string track      = row.Cells[NV_COL_TRACK].Value?.ToString()   ?? "1";
            string volume     = row.Cells[NV_COL_ORIGVOL].Value?.ToString() ?? "100";
            string replayGain = row.Cells[NV_COL_RGAIN].Value?.ToString()   ?? "";

            var playerInfo = new PlayerRequest
            {
                Song = new SongRecord
                {
                    Id = songId, Lang = songLang, Singer = singer, SongName = songName,
                    Track = track, Volume = volume, ReplayGain = replayGain,
                },
                FilePath = filePath,
                TrackSaved = newTrack => NormVol_SaveTrack(row, songId, newTrack),
                VolumeSaved = newVolume => NormVol_SaveVolume(row, songId, newVolume),
            };
            SongPlayer.Open(this, playerInfo);
        }

        private void NormVol_SaveVolume(DataGridViewRow row, string songId, string volume)
        {
            using (SongLibraryStore store = SongLibraryStore.OpenOrThrow())
            {
                store.UpdateSong(new SongRecord { Id = songId, Volume = volume }, SongColumns.Volume);
            }

            // The row is gone once the list was searched again.
            if (row.DataGridView != null) row.Cells[NV_COL_ORIGVOL].Value = volume;
        }

        /// <summary>
        /// Saves the 伴唱 track; when 加歌模式 moves files, the file is renamed or moved to where the 歌庫結構
        /// puts the new track, as a 歌庫查詢 edit does.
        /// </summary>
        private void NormVol_SaveTrack(DataGridViewRow row, string songId, string track)
        {
            SongRecord song = NormVol_ReadPlacement(songId);
            if (song == null) throw new InvalidOperationException("歌庫中找不到歌曲編號 " + songId);
            song.Track = track;

            if (LibraryPlacement.MovesFiles)
            {
                string src = Path.Combine(song.Path, song.FileName);
                string dest = LibraryPlacement.Destination(song, PlacementPurpose.Relocate);
                switch (LibraryPlacement.Relocate(src, dest))
                {
                    case PlacementOutcome.SourceMissing: throw new IOException("來源檔案不存在: " + src);
                    case PlacementOutcome.DestinationOccupied: throw new IOException("歌庫裡已存在該首歌曲的檔案: " + dest);
                    case PlacementOutcome.FileLocked: throw new IOException("檔案唯讀或正在使用: " + src);
                }
                song.Path = Path.GetDirectoryName(dest) + @"\";
                song.FileName = Path.GetFileName(dest);
            }

            using (SongLibraryStore store = SongLibraryStore.OpenOrThrow())
            {
                store.UpdateSong(song, SongColumns.Track | SongColumns.Path | SongColumns.FileName);
            }

            if (row.DataGridView != null)
            {
                row.Cells[NV_COL_TRACKDISP].Value = track;
                row.Cells[NV_COL_TRACK].Value = track;
                row.Cells[NV_COL_PATH].Value = song.Path;
                row.Cells[NV_COL_FILE].Value = song.FileName;
            }
            NormVol_AppendLog(string.Format("已更新音軌: {0} → {1}", songId, track));
        }

        /// <summary>The fields <see cref="LibraryPlacement.Destination"/> uses, read from the 歌庫; null if the song is gone.</summary>
        private static SongRecord NormVol_ReadPlacement(string songId)
        {
            const string sql =
                "SELECT Song_Id, Song_Lang, Song_SingerType, Song_Singer, Song_SongName, Song_SongType, Song_Path, Song_FileName " +
                "FROM ktv_Song WHERE Song_Id = @SongId";

            DataTable dt = new DataTable();
            using (DbConnection conn = Db.Open(Global.CrazyktvDatabaseFile))
            using (DbCommand cmd = Db.Command(sql, conn))
            {
                cmd.Parameters.AddWithValue("@SongId", songId);
                Db.Adapter(cmd).Fill(dt);
            }
            if (dt.Rows.Count == 0) return null;

            DataRow r = dt.Rows[0];
            return new SongRecord
            {
                Id = r["Song_Id"].ToString(),
                Lang = r["Song_Lang"].ToString(),
                SingerType = Convert.ToInt32(r["Song_SingerType"]).ToString(),
                Singer = r["Song_Singer"].ToString(),
                SongName = r["Song_SongName"].ToString(),
                SongType = r["Song_SongType"].ToString(),
                Path = r["Song_Path"].ToString(),
                FileName = r["Song_FileName"].ToString(),
            };
        }

        // ─────────────────────────────────────────────────────────────────────
        //  開始 – run FFmpeg replaygain; suggested volume uses 基準音量 from Global
        // ─────────────────────────────────────────────────────────────────────
        private void NormVol_Start_Button_Click(object sender, EventArgs e)
        {
            if (NormVol_Start_Button.Text == "停止分析")
            {
                NormVol_CTS?.Cancel();
                NormVol_PauseEvent.Set(); // Resume if paused so it can see the cancellation
                NormVol_Start_Button.Enabled = false;
                return;
            }

            if (NormVol_DataGridView.Rows.Count == 0) return;

            // Read base volume from Global (same value as SongMaintenance_ReplayGain_TextBox)
            int baseVolume = NormVol_EnsureValidBaseVol();
            NormVol_BaseVol_TextBox.Text    = baseVolume.ToString();
            NormVol_BaseVol_TextBox.Enabled = false;   // the analysis uses this value until it ends

            NormVol_CTS = new CancellationTokenSource();
            CancellationToken ct = NormVol_CTS.Token;
            NormVol_PauseEvent.Set(); // Reset to running state

            NormVol_Start_Button.Text     = "停止分析";
            NormVol_Start_Button.Enabled  = true;
            NormVol_Cancel_Button.Text    = "暫停分析";
            NormVol_Cancel_Button.Enabled = true;
            NormVol_Write_Button.Enabled  = false;
            NormVol_Status_Label.Text     = string.Format("正在分析音量 (基準音量={0})，請稍待...", baseVolume);

            NormVol_Log_TextBox.Clear();
            NormVol_AppendLog(string.Format("=== 開始音量分析 (基準音量: {0}) ===", baseVolume), Color.Cyan);

            // Snapshot row data
            bool fastMode = NormVol_FastMode_CheckBox.Checked;
            var rows = new List<(int idx, string lang, string name, string singer, string path, string file, int track)>();
            foreach (DataGridViewRow row in NormVol_DataGridView.Rows)
            {
                int t;
                if (!int.TryParse(row.Cells[NV_COL_TRACK].Value?.ToString(), out t) || t < 1)
                    t = 1;

                rows.Add((
                    row.Index,
                    row.Cells[NV_COL_LANG].Value?.ToString()   ?? "",
                    row.Cells[NV_COL_NAME].Value?.ToString()   ?? "",
                    row.Cells[NV_COL_SINGER].Value?.ToString() ?? "",
                    row.Cells[NV_COL_PATH].Value?.ToString()   ?? "",
                    row.Cells[NV_COL_FILE].Value?.ToString()   ?? "",
                    t
                ));
            }

            Task.Factory.StartNew(() =>
            {
                int done  = 0;
                int total = rows.Count;

                foreach (var r in rows)
                {
                    // Wait(ct) throws once 停止分析 cancels; leave the loop so the end of the analysis still runs.
                    try
                    {
                        NormVol_PauseEvent.Wait(ct);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    if (ct.IsCancellationRequested) break;

                    Stopwatch sw = Stopwatch.StartNew();
                    string sugVol   = "";
                    string filePath = Path.Combine(r.path, r.file);
                    string errorMsg = "";

                    if (!File.Exists(filePath))
                    {
                        errorMsg = "檔案不存在 (" + filePath + ")";
                    }
                    else
                    {
                        // Compute seekArgs in background to avoid UI hang
                        string seekArgs;
                        int audioStreams = -1;   // fast mode leaves the count to MeasureGain
                        if (fastMode)
                        {
                            seekArgs = "-ss 30 -t 60";
                        }
                        else
                        {
                            // One ffprobe run for the length and the stream count MeasureGain needs.
                            var probe = MediaProbe.StreamsAndDuration(filePath);
                            audioStreams = probe.AudioStreams;
                            double dur = probe.Duration;
                            seekArgs = (dur > 15)
                                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "-ss 5 -t {0:F2}", Math.Max(dur - 10, 1))
                                : "";
                        }

                        try
                        {
                            // Use Song_Track + seek args (fast/full mode)
                            MediaProbe.SongVolumeValue sv = MediaProbe.MeasureGain(filePath, r.track, seekArgs, audioStreams);
                            if (sv.Success)
                            {
                                sugVol = MediaProbe.SongVolume(baseVolume, sv.GainDB, VolumeRange.Normalize);
                            }
                            else
                            {
                                errorMsg = string.IsNullOrEmpty(sv.ErrorMessage) ? "分析失敗" : sv.ErrorMessage;
                            }
                        }
                        catch (Exception ex)
                        {
                            errorMsg = "分析失敗: " + ex.Message;
                            sugVol = "";
                        }
                    }
                    sw.Stop();

                    int    rowIdx        = r.idx;
                    string sugVolCapture = sugVol;
                    done++;
                    int doneCapture = done;

                    string logMsg;
                    if (!string.IsNullOrEmpty(errorMsg))
                    {
                        logMsg = string.Format(
                            "[{0}] {1} ({2}) | 音軌:{3} | 失敗: {4}",
                            r.lang, r.name, r.singer, r.track, errorMsg);
                    }
                    else
                    {
                        logMsg = string.Format(
                            "[{0}] {1} ({2}) | 音軌:{3} | 建議:{4} | 耗時:{5:F2}s",
                            r.lang, r.name, r.singer, r.track,
                            sugVolCapture,
                            sw.Elapsed.TotalSeconds);
                    }

                    this.BeginInvoke((Action)delegate ()
                    {
                        if (rowIdx < NormVol_DataGridView.Rows.Count)
                            NormVol_DataGridView.Rows[rowIdx].Cells[NV_COL_SUGVOL].Value = sugVolCapture;
                        NormVol_Status_Label.Text = string.Format("已分析 {0} / {1} 首...", doneCapture, total);
                        NormVol_AppendLog(logMsg);
                    });
                }

                bool cancelled = ct.IsCancellationRequested;
                this.BeginInvoke((Action)delegate ()
                {
                    NormVol_Start_Button.Text     = "開始分析";
                    NormVol_Start_Button.Enabled  = true;
                    NormVol_BaseVol_TextBox.Enabled = true;
                    // 歌庫維護 may have saved a new value while the box was locked; show it so the box never
                    // writes the analysis's old value back when the user leaves it.
                    NormVol_RefreshBaseVol();
                    NormVol_Cancel_Button.Text    = "取消";
                    NormVol_Cancel_Button.Enabled = false;
                    NormVol_Write_Button.Enabled  = !cancelled;
                    NormVol_Status_Label.Text = cancelled
                        ? "已取消分析。"
                        : string.Format("分析完成，共 {0} 首，按「寫入資料庫」可將建議音量存入資料庫。", total);
                });
            });   // no token here: a task cancelled before it starts would skip the end above and leave the tab locked
        }

        // ─────────────────────────────────────────────────────────────────────
        //  取消
        // ─────────────────────────────────────────────────────────────────────
        private void NormVol_Cancel_Button_Click(object sender, EventArgs e)
        {
            if (NormVol_Cancel_Button.Text == "暫停分析")
            {
                NormVol_PauseEvent.Reset();
                NormVol_Cancel_Button.Text = "繼續分析";
                NormVol_Status_Label.Text  = "分析已暫停。";
                return;
            }
            if (NormVol_Cancel_Button.Text == "繼續分析")
            {
                NormVol_PauseEvent.Set();
                NormVol_Cancel_Button.Text = "暫停分析";
                NormVol_Status_Label.Text  = "正在分析音量...";
                return;
            }

            // Fallback for "取消" or manual cancel
            NormVol_CTS?.Cancel();
            NormVol_PauseEvent.Set(); // Resume if paused so it can cancel
            NormVol_Cancel_Button.Enabled = false;
            NormVol_Status_Label.Text = "正在取消...";
        }

        // ─────────────────────────────────────────────────────────────────────
        //  寫入 – save SUGGESTED volume to DB (Song_Volume field), not the file
        // ─────────────────────────────────────────────────────────────────────
        private void NormVol_Write_Button_Click(object sender, EventArgs e)
        {
            if (NormVol_DataGridView.Rows.Count == 0) return;

            // Collect rows that have a non-empty suggested volume
            var updateList = new List<(string songId, string sugVol)>();
            foreach (DataGridViewRow row in NormVol_DataGridView.Rows)
            {
                string sug = row.Cells[NV_COL_SUGVOL].Value?.ToString() ?? "";
                if (!string.IsNullOrEmpty(sug))
                    updateList.Add((row.Cells[NV_COL_SONGID].Value?.ToString() ?? "", sug));
            }

            if (updateList.Count == 0)
            {
                NormVol_Status_Label.Text = "尚無建議音量可寫入，請先按「開始」分析。";
                return;
            }

            if (MessageBox.Show(
                    string.Format("確定要將 {0} 首歌曲的建議音量寫入資料庫嗎?", updateList.Count),
                    "確認寫入", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            NormVol_Write_Button.Enabled  = false;
            NormVol_Start_Button.Enabled  = false;
            NormVol_Status_Label.Text     = "正在寫入資料庫...";

            Task.Factory.StartNew(() =>
            {
                int success = 0, fail = 0;
                try
                {
                    using (SongLibraryStore store = SongLibraryStore.OpenOrThrow())
                    {
                        foreach (var item in updateList)
                        {
                            try { store.UpdateSong(new SongRecord { Id = item.songId, Volume = item.sugVol }, SongColumns.Volume); success++; }
                            catch { fail++; }
                        }
                    }
                }
                catch (Exception ex)
                {
                    this.BeginInvoke((Action)delegate ()
                    {
                        NormVol_Status_Label.Text    = "寫入失敗: " + ex.Message;
                        NormVol_Write_Button.Enabled = true;
                        NormVol_Start_Button.Enabled = true;
                    });
                    return;
                }

                this.BeginInvoke((Action)delegate ()
                {
                    // Sync the 原始音量 column so the grid reflects the saved values
                    foreach (DataGridViewRow row in NormVol_DataGridView.Rows)
                    {
                        string sug = row.Cells[NV_COL_SUGVOL].Value?.ToString() ?? "";
                        if (!string.IsNullOrEmpty(sug))
                        {
                            row.Cells[NV_COL_ORIGVOL].Value = sug;
                            row.Cells[NV_COL_SUGVOL].Value  = "";
                        }
                    }
                    NormVol_Status_Label.Text    = string.Format("寫入完成，成功 {0} 首，失敗 {1} 首。", success, fail);
                    NormVol_Start_Button.Enabled = true;
                });
            });
        }
    }
}
