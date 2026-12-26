using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;


namespace CrazyKTV_SongMgr
{
    public partial class MainForm : Form
    {

        #region --- SongQuery 控制項事件 ---

        private void SongQuery_QueryType_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (SongQuery_QueryType_ComboBox.SelectedValue.ToString())
            {
                case "1":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.OnHalf;
                    SongQuery_QueryValue_TextBox.Text = "";
                    SongQuery_QueryValue_TextBox.Enabled = true;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = true;
                    SongQuery_Clear_Button.Enabled = true;
                    SongQuery_QueryValue_TextBox.Focus();
                    break;
                case "2":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.OnHalf;
                    SongQuery_QueryValue_TextBox.Text = "";
                    SongQuery_QueryValue_TextBox.Enabled = true;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = true;
                    SongQuery_Clear_Button.Enabled = true;
                    SongQuery_QueryValue_TextBox.Focus();
                    break;
                case "3":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "";
                    SongQuery_QueryValue_TextBox.Enabled = true;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;
                    SongQuery_QueryValue_TextBox.Focus();
                    break;
                case "4":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "*";
                    SongQuery_QueryValue_TextBox.Enabled = false;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;
                    SongQuery_Query_Button.PerformClick();
                    break;
                case "5":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "100";
                    SongQuery_QueryValue_TextBox.Enabled = true;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;
                    SongQuery_Query_Button.PerformClick();
                    break;
                case "6":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "*";
                    SongQuery_QueryValue_TextBox.Enabled = false;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;
                    SongQuery_Query_Button.PerformClick();
                    break;
                case "7":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "";
                    SongQuery_QueryValue_TextBox.Enabled = false;
                    SongQuery_QueryValue_TextBox.Visible = false;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;
                    
                    SongQuery_QueryValue_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SongType", false, false);
                    SongQuery_QueryValue_ComboBox.DisplayMember = "Display";
                    SongQuery_QueryValue_ComboBox.ValueMember = "Value";
                    SongQuery_QueryValue_ComboBox.SelectedValue = 1;

                    SongQuery_QueryValue_ComboBox.Visible = true;
                    SongQuery_QueryValue_ComboBox.Focus();
                    break;
                case "8":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "";
                    SongQuery_QueryValue_TextBox.Enabled = false;
                    SongQuery_QueryValue_TextBox.Visible = false;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;

                    SongQuery_QueryValue_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SingerType", false, false);
                    SongQuery_QueryValue_ComboBox.DisplayMember = "Display";
                    SongQuery_QueryValue_ComboBox.ValueMember = "Value";
                    SongQuery_QueryValue_ComboBox.SelectedValue = 1;

                    SongQuery_QueryValue_ComboBox.Visible = true;
                    SongQuery_QueryValue_ComboBox.Focus();
                    break;
                case "9":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "";
                    SongQuery_QueryValue_TextBox.Enabled = false;
                    SongQuery_QueryValue_TextBox.Visible = false;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;

                    SongQuery_QueryValue_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SongTrack", false, false);
                    SongQuery_QueryValue_ComboBox.DisplayMember = "Display";
                    SongQuery_QueryValue_ComboBox.ValueMember = "Value";
                    SongQuery_QueryValue_ComboBox.SelectedValue = 0;

                    SongQuery_QueryValue_ComboBox.Visible = true;
                    SongQuery_QueryValue_ComboBox.Focus();
                    break;
                case "10":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.Close;
                    SongQuery_QueryValue_TextBox.Text = "*";
                    SongQuery_QueryValue_TextBox.Enabled = false;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = false;
                    SongQuery_Clear_Button.Enabled = false;
                    SongQuery_Query_Button.PerformClick();
                    break;
                case "11":
                    SongQuery_QueryValue_TextBox.ImeMode = ImeMode.OnHalf;
                    SongQuery_QueryValue_TextBox.Text = "";
                    SongQuery_QueryValue_TextBox.Enabled = true;
                    SongQuery_QueryValue_ComboBox.Visible = false;
                    SongQuery_QueryValue_TextBox.Visible = true;
                    SongQuery_Paste_Button.Enabled = true;
                    SongQuery_Clear_Button.Enabled = true;
                    SongQuery_Query_Button.PerformClick();
                    SongQuery_QueryValue_TextBox.Focus();
                    break;
            }
        }

        private void SongQuery_QueryFilter_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (SongQuery_QueryFilter_ComboBox.SelectedValue.ToString() != "System.Data.DataRowView")
            {
                Global.SongQueryFilter = SongQuery_QueryFilter_ComboBox.Text;
            }
        }

        private void SongQuery_QueryValue_TextBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            switch (SongQuery_QueryType_ComboBox.SelectedValue.ToString())
            {
                case "3":
                case "5":
                    if (((int)e.KeyChar < 48 | (int)e.KeyChar > 57) & (int)e.KeyChar != 8 & (int)e.KeyChar != 13)
                    {
                        e.Handled = true;
                    }
                    break;
            }
            if ((int)e.KeyChar == 13)
            {
                SongQuery_Query_Button_Click(new Button(), new EventArgs());
            }
        }

        private void SongQuery_Paste_Button_Click(object sender, EventArgs e)
        {
            SongQuery_QueryValue_TextBox.Text = Clipboard.GetText();
        }

        private void SongQuery_Clear_Button_Click(object sender, EventArgs e)
        {
            SongQuery_QueryValue_TextBox.Text = "";
        }

        private void SongQuery_SynonymousQuery_CheckBox_CheckedChanged(object sender, EventArgs e)
        {
            Global.SongQuerySynonymousQuery = SongQuery_SynonymousQuery_CheckBox.Checked;
        }

        private void SongQuery_FuzzyQuery_CheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (SongQuery_FuzzyQuery_CheckBox.Checked == true)
            {
                Global.SongQueryFuzzyQuery = "True";
            }
            else
            {
                Global.SongQueryFuzzyQuery = "False";
            }
        }

        private void SongQuery_CommonFilter_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (((ComboBox)sender).Focused)
            {
                if (((ComboBox)sender).Name == "SongQuery_LangFilter_ComboBox")
                {
                    List<int> WordCountFilterList = new List<int>();
                    ((DataTable)SongQuery_DataGridView.DataSource).DefaultView.RowFilter = "";

                    using (DataTable dt = (DataTable)SongQuery_DataGridView.DataSource)
                    {
                        using (DataTable WordCountDistinctDT = dt.DefaultView.ToTable(true, "Song_Lang", "Song_WordCount"))
                        {
                            if (WordCountDistinctDT.Rows.Count > 0)
                            {
                                foreach (DataRow row in WordCountDistinctDT.AsEnumerable())
                                {
                                    if (row["Song_Lang"].ToString() == SongQuery_LangFilter_ComboBox.Text)
                                    {
                                        WordCountFilterList.Add(Convert.ToInt32(row["Song_WordCount"].ToString()));
                                    }
                                    else if (SongQuery_LangFilter_ComboBox.Text == "全部")
                                    {
                                        if (WordCountFilterList.IndexOf(Convert.ToInt32(row["Song_WordCount"].ToString())) <= 0)
                                        {
                                            WordCountFilterList.Add(Convert.ToInt32(row["Song_WordCount"].ToString()));
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (WordCountFilterList.Count > 0)
                    {
                        WordCountFilterList.Sort();
                        SongQuery_WordCountFilter_ComboBox.Enabled = true;
                        SongQuery_WordCountFilter_ComboBox.DataSource = SongQuery.GetSongQueryFilterList(WordCountFilterList.ConvertAll(i => i.ToString()));
                        SongQuery_WordCountFilter_ComboBox.DisplayMember = "Display";
                        SongQuery_WordCountFilter_ComboBox.ValueMember = "Value";
                        WordCountFilterList.Clear();
                    }
                }

                string FilterStr = "";
                if (SongQuery_LangFilter_ComboBox.Text != "全部" && SongQuery_LangFilter_ComboBox.Text != "") FilterStr = "Song_Lang = '" + SongQuery_LangFilter_ComboBox.Text + "'";
                if (SongQuery_WordCountFilter_ComboBox.Text != "全部" && SongQuery_WordCountFilter_ComboBox.Text != "") FilterStr += (FilterStr != "") ? " and Song_WordCount = '" + SongQuery_WordCountFilter_ComboBox.Text + "'" : "Song_WordCount = '" + SongQuery_WordCountFilter_ComboBox.Text + "'";
                ((DataTable)SongQuery_DataGridView.DataSource).DefaultView.RowFilter = FilterStr;

                string SongFullPath = string.Empty;
                for (int i = 0; i < SongQuery_DataGridView.Rows.Count; i++)
                {
                    SongFullPath = SongQuery_DataGridView.Rows[i].Cells["Song_Path"].Value.ToString() + SongQuery_DataGridView.Rows[i].Cells["Song_FileName"].Value.ToString();
                    SongQuery_DataGridView.Rows[i].Cells["Song_FullPath"].Value = SongFullPath;
                }
            }
        }

        #endregion

        #region --- SongQuery 查詢歌曲 ---

        private void SongQuery_Query_Button_Click(object sender, EventArgs e)
        {
            if (Global.CrazyktvDatabaseStatus)
            {
                if (SongQuery_IsYoutubeMode && SongQuery_EditMode_CheckBox.Checked) SongQuery_EditMode_CheckBox.Checked = false;

                if (SongQuery_QueryType_ComboBox.SelectedValue.ToString() == "11")
                {
                    SongQuery.QuerySameFileSong = false;
                    Global.SongQueryQueryType = "SongQuery";
                    SongQuery_YoutubeQuery(SongQuery_QueryValue_TextBox.Text);
                    if (SongQuery_DataGridView.Rows.Count > 0) SongQuery_DataGridView.Focus();
                    return;
                }

                SongQuery.QuerySameFileSong = false;
                Global.SongQueryQueryType = "SongQuery";

                string QueryText = SongQuery_QueryValue_TextBox.Text;
                SongSearchKind Kind;
                string SongQueryValue = QueryText;
                string SongQueryStatusText;

                switch (SongQuery_QueryType_ComboBox.SelectedValue.ToString())
                {
                    case "1":
                        Kind = SongSearchKind.SongName;
                        SongQueryStatusText = QueryText;
                        SongQuery_QueryStatus_Label.Text = "正在查詢歌曲名稱為『" + SongQueryStatusText + "』的相關歌曲,請稍待...";
                        break;
                    case "2":
                        Kind = SongSearchKind.SingerName;
                        SongQueryStatusText = QueryText;
                        SongQuery_QueryStatus_Label.Text = "正在查詢歌手名稱為『" + SongQueryStatusText + "』的相關歌曲,請稍待...";
                        break;
                    case "3":
                        Kind = SongSearchKind.SongId;
                        SongQueryStatusText = "歌曲編號中包含 " + QueryText;
                        SongQuery_QueryStatus_Label.Text = "正在查詢『" + SongQueryStatusText + "』的相關歌曲,請稍待...";
                        break;
                    case "4":
                        Kind = SongSearchKind.AllSongs;
                        SongQueryStatusText = "全部歌曲";
                        SongQuery_QueryStatus_Label.Text = "正在查詢" + SongQueryStatusText + ",請稍待...";
                        break;
                    case "5":
                        Kind = SongSearchKind.NewSongs;
                        SongQueryStatusText = "新進歌曲";
                        SongQuery_QueryStatus_Label.Text = "正在查詢" + SongQueryStatusText + ",請稍待...";
                        break;
                    case "6":
                        Kind = SongSearchKind.ChorusSongs;
                        SongQueryStatusText = "合唱歌曲";
                        SongQuery_QueryStatus_Label.Text = "正在查詢" + SongQueryStatusText + ",請稍待...";
                        break;
                    case "7":
                        Kind = SongSearchKind.SongType;
                        SongQueryValue = (SongQuery_QueryValue_ComboBox.Text == "無類別") ? "" : SongQuery_QueryValue_ComboBox.Text;
                        SongQueryStatusText = "歌曲類別為" + SongQuery_QueryValue_ComboBox.Text;
                        SongQuery_QueryStatus_Label.Text = "正在查詢『" + SongQueryStatusText + "』的相關歌曲,請稍待...";
                        break;
                    case "8":
                        Kind = SongSearchKind.SingerType;
                        SongQueryValue = Global.CrazyktvSingerTypeList.IndexOf(SongQuery_QueryValue_ComboBox.Text).ToString();
                        SongQueryStatusText = "歌手類別為" + SongQuery_QueryValue_ComboBox.Text;
                        SongQuery_QueryStatus_Label.Text = "正在查詢『" + SongQueryStatusText + "』的相關歌曲,請稍待...";
                        break;
                    case "9":
                        Kind = SongSearchKind.SongTrack;
                        SongQueryValue = SongQuery_QueryValue_ComboBox.SelectedValue.ToString();
                        SongQueryStatusText = "歌曲聲道為" + SongQuery_QueryValue_ComboBox.Text;
                        SongQuery_QueryStatus_Label.Text = "正在查詢『" + SongQueryStatusText + "』的相關歌曲,請稍待...";
                        break;
                    case "10":
                        Kind = SongSearchKind.CashboxId;
                        SongQueryStatusText = "使用錢櫃編號";
                        SongQuery_QueryStatus_Label.Text = "正在查詢『" + SongQueryStatusText + "』的相關歌曲,請稍待...";
                        break;
                    default:
                        return;
                }

                // 必須輸入查詢條件: the kinds that read the text box need some text.
                bool ReadsText = Kind == SongSearchKind.SongName || Kind == SongSearchKind.SingerName || Kind == SongSearchKind.SongId || Kind == SongSearchKind.NewSongs;
                if (ReadsText && QueryText == "")
                {
                    SongQuery_DataGridView.DataSource = null;
                    if (SongQuery_DataGridView.Columns.Contains("Song_FullPath")) SongQuery_DataGridView.Columns.Remove("Song_FullPath");
                    SongQuery_ShowNoResult("必須輸入查詢條件才能查詢...");
                    return;
                }

                var Criteria = new SongSearchCriteria(Kind, SongQueryValue, Global.SongQueryFilter, Global.SongQueryFuzzyQuery == "True", Global.SongQuerySynonymousQuery);

                SongQuery_RunSearch(Criteria,
                    "查無『" + SongQueryStatusText + "』的相關歌曲,請重新查詢...",
                    Count => "總共查詢到 " + Count + " 筆有關『" + SongQueryStatusText + "』的歌曲。",
                    true, true, SongQuery_QueryType_ComboBox, SongQuery_QueryType_ComboBox_SelectedIndexChanged);
            }
        }

        /// <summary>
        /// Runs a 歌庫查詢 in the background with the UI locked, then shows the songs found.
        /// <paramref name="trigger"/>, when given, stops raising <paramref name="triggerHandler"/> while the search runs.
        /// </summary>
        private void SongQuery_RunSearch(SongSearchCriteria criteria, string noResultText, Func<int, string> resultText, bool allowEdit, bool keepStatusOnce, ComboBox trigger, EventHandler triggerHandler)
        {
            if (trigger != null) trigger.SelectedIndexChanged -= triggerHandler;

            SongQuery_Query_Button.Enabled = false;
            Common_SwitchSetUI(false);

            SongQuery_Search(criteria, noResultText, resultText, allowEdit, keepStatusOnce, () =>
            {
                if (trigger != null) trigger.SelectedIndexChanged += triggerHandler;
                Common_SwitchSetUI(true);
                SongQuery_Query_Button.Enabled = true;
                if (SongQuery_DataGridView.Rows.Count > 0) SongQuery_DataGridView.Focus();
            });
        }

        /// <summary>Empties the 歌庫查詢 list, runs the 歌庫查詢 in the background, shows what it found, then calls <paramref name="whenShown"/> on the UI thread.</summary>
        private void SongQuery_Search(SongSearchCriteria criteria, string noResultText, Func<int, string> resultText, bool allowEdit, bool keepStatusOnce, Action whenShown = null)
        {
            SongQuery_DataGridView.DataSource = null;
            if (SongQuery_DataGridView.Columns.Contains("Song_FullPath")) SongQuery_DataGridView.Columns.Remove("Song_FullPath");
            GC.Collect();

            Task.Factory.StartNew(() =>
            {
                Thread.CurrentThread.Priority = ThreadPriority.Lowest;
                DataTable dt = null;
                try
                {
                    SongSearchReference reference = SongSearchReference.Capture(criteria.Kind);
                    dt = SongSearch.Run(criteria, reference, Global.CrazyktvDatabaseFile).Songs;
                }
                catch
                {
                    dt = null;
                }

                this.BeginInvoke((Action)delegate()
                {
                    if (dt == null) SongQuery_ShowNoResult("查詢條件輸入錯誤,請重新輸入...");
                    else if (dt.Rows.Count == 0) SongQuery_ShowNoResult(noResultText);
                    else SongQuery_ShowResult(dt, resultText(dt.Rows.Count), allowEdit, keepStatusOnce);
                    whenShown?.Invoke();
                });
            });
        }

        private void SongQuery_ShowNoResult(string statusText)
        {
            SongQuery_EditMode_CheckBox.Enabled = false;
            SongQuery_LangFilter_ComboBox.Enabled = false;
            SongQuery_WordCountFilter_ComboBox.Enabled = false;
            SongQuery_QueryStatus_Label.Text = statusText;
        }

        /// <summary>Binds the songs found to the 歌庫查詢 list, with the 語系 and 字數 filters and the 檔案路徑 column.</summary>
        /// <param name="keepStatusOnce">Honour SongQuery.QueryStatusLabel: another tab that starts a 歌庫查詢 clears it to keep its own status text once.</param>
        private void SongQuery_ShowResult(DataTable dt, string statusText, bool allowEdit, bool keepStatusOnce)
        {
            SongQuery_EditMode_CheckBox.Enabled = allowEdit;

            if (keepStatusOnce && !SongQuery.QueryStatusLabel) SongQuery.QueryStatusLabel = true;
            else SongQuery_QueryStatus_Label.Text = statusText;

            SongQuery_DataGridView.DataSource = dt;

            List<string> LangFilterList = dt.AsEnumerable().Select(row => row["Song_Lang"].ToString()).Distinct().ToList();
            List<int> WordCountFilterList = dt.AsEnumerable().Select(row => Convert.ToInt32(row["Song_WordCount"].ToString())).Distinct().OrderBy(i => i).ToList();

            if (LangFilterList.Count > 0)
            {
                SongQuery_LangFilter_ComboBox.Enabled = true;
                SongQuery_LangFilter_ComboBox.DataSource = SongQuery.GetSongQueryFilterList(LangFilterList);
                SongQuery_LangFilter_ComboBox.DisplayMember = "Display";
                SongQuery_LangFilter_ComboBox.ValueMember = "Value";
            }

            if (WordCountFilterList.Count > 0)
            {
                SongQuery_WordCountFilter_ComboBox.Enabled = true;
                SongQuery_WordCountFilter_ComboBox.DataSource = SongQuery.GetSongQueryFilterList(WordCountFilterList.ConvertAll(i => i.ToString()));
                SongQuery_WordCountFilter_ComboBox.DisplayMember = "Display";
                SongQuery_WordCountFilter_ComboBox.ValueMember = "Value";
            }

            for (int i = 0; i < SongQuery_DataGridView.ColumnCount; i++)
            {
                List<string> DataGridViewColumnName = SongQuery.GetDataGridViewColumnSet(SongQuery_DataGridView.Columns[i].Name);
                SongQuery_DataGridView.Columns[i].HeaderText = DataGridViewColumnName[0];

                if (DataGridViewColumnName[1].ToString() == "0")
                {
                    SongQuery_DataGridView.Columns[i].Visible = false;
                }

                if (DataGridViewColumnName[2].ToString() != "none")
                {
                    ((DataGridViewTextBoxColumn)SongQuery_DataGridView.Columns[i]).MaxInputLength = int.Parse(DataGridViewColumnName[2]);
                }

                SongQuery_DataGridView.Columns[i].Width = int.Parse(DataGridViewColumnName[1]);
            }

            SongQuery_DataGridView.Columns.Add("Song_FullPath", "檔案路徑");

            int ColumnWidth_640 = Convert.ToInt32(640 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor);
            SongQuery_DataGridView.Columns["Song_FullPath"].Width = ColumnWidth_640;
            SongQuery_DataGridView.Columns["Song_FullPath"].MinimumWidth = ColumnWidth_640;
            SongQuery_DataGridView.Columns["Song_FullPath"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            for (int i = 0; i < SongQuery_DataGridView.Rows.Count; i++)
            {
                SongQuery_DataGridView.Rows[i].Cells["Song_FullPath"].Value = SongQuery_DataGridView.Rows[i].Cells["Song_Path"].Value.ToString() + SongQuery_DataGridView.Rows[i].Cells["Song_FileName"].Value.ToString();
            }
        }

        #endregion

        #region --- SongQuery 編輯模式切換 ---

        private void SongQuery_EditMode_CheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (SongQuery_IsYoutubeMode)
            {
                SongQuery_YoutubeEditModeChanged();
                return;
            }

            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                SongQuery_DataGridView.Size = new Size(Convert.ToInt32(952 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor), Convert.ToInt32(270 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor));
                SongQuery_DataGridView.Location = new Point(Convert.ToInt32(22 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor), Convert.ToInt32(22 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor));
                SongQuery_Edit_GroupBox.Visible = true;
                SongQuery_TabControl.Visible = false;
                SongQuery_QueryFilter_GroupBox.Visible = false;
                SongQuery_Statistics_GroupBox.Visible = false;

                Global.SongQueryMultiEdit = false;
                SongQuery_InitializeEditControl();

                SongQuery_DataGridView_SelectionChanged(new object(), new EventArgs());
                SongQuery_QueryStatus_Label.Text = "已進入編輯模式...";
            }
            else
            {
                SongQuery_DataGridView.Size = new Size(Convert.ToInt32(952 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor), Convert.ToInt32(296 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor));
                SongQuery_DataGridView.Location = new Point(Convert.ToInt32(22 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor), Convert.ToInt32(365 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor));
                SongQuery_EditMode_CheckBox.Enabled = (SongQuery_DataGridView.RowCount == 0) ? false : true;
                SongQuery_Edit_GroupBox.Visible = false;
                SongQuery_TabControl.Visible = true;
                SongQuery_QueryFilter_GroupBox.Visible = true;
                SongQuery_Statistics_GroupBox.Visible = true;

                SongQuery_QueryStatus_Label.Text = "已進入檢視模式...";
            }
            SongQuery_DataGridView.Focus();
        }

        #endregion

        #region --- SongQuery 更新歌曲 ---

        private void SongQuery_SongUpdate(List<SongRecord> UpdateList, DataTable UpdateDT, bool RefreshStatistics = true)
        {
            if (UpdateList.Count <= 0) return;

            List<SongRecord> SongUpdateValueList = new List<SongRecord>();

            foreach (SongRecord update in UpdateList)
            {
                string UpdateStr = update.ToLogString();

                string OldSongId = update.OldId;
                string SongId = update.Id;
                string SongLang = update.Lang;
                int SongSingerType = update.SingerTypeValue;
                string SongSinger = update.Singer;
                string SongSongName = update.SongName;
                int SongTrack = update.TrackValue;
                string SongSongType = update.SongType;
                string SongFileName = update.FileName;
                string SongPath = update.Path;

                string DupSongData = "";
                bool DuplicateSongStatus = false;
                bool MoveError = false;

                // SingerName bug
                bool SingerNameisEmpty = false;
                if (SongSinger == "")
                {
                    SingerNameisEmpty = true;

                    Global.SongLog.Add("【歌庫查詢】歌手名稱空白: 階段1 [" + UpdateStr + "]");
                }

                // 重複歌曲判斷: another song of the 歌庫 with the same 重複歌曲 key (the song itself does not count).
                if (SongQuery.SongDataLowCaseList.Count > 0)
                {
                    int DupIndex = DuplicateSongKey.Index.For(SongQuery.SongDataLowCaseList).Find(SongLang, SongSinger, SongSongName, SongSongType)
                                                         .FirstOrDefault(i => SongQuery.SongDataIdList[i] != OldSongId, -1);
                    if (DupIndex >= 0)
                    {
                        DupSongData = SongQuery.SongDataIdList[DupIndex] + "|" + SongQuery.SongDataList[DupIndex];
                        DuplicateSongStatus = true;
                    }
                }

                if (DuplicateSongStatus)
                {
                    Global.SongLog.Add("【歌庫查詢】已有重複歌曲: " + DupSongData);

                    lock(LockThis) { Global.TotalList[1]++; }

                    this.BeginInvoke((Action)delegate()
                    {
                        SongQuery_QueryStatus_Label.Text = "已成功更新 " + Global.TotalList[0] + " 首歌曲,忽略重複歌曲 " + Global.TotalList[1] + " 首,失敗 " + Global.TotalList[2] + " 首...";
                    });
                }

                // SingerName bug
                if (SongSinger == "")
                {
                    SingerNameisEmpty = true;

                    Global.SongLog.Add("【歌庫查詢】歌手名稱空白: 階段2 [" + UpdateStr + "]");

                    lock (LockThis) { Global.TotalList[2]++; }

                    this.BeginInvoke((Action)delegate()
                    {
                        SongQuery_QueryStatus_Label.Text = "已成功更新 " + Global.TotalList[0] + " 首歌曲,忽略重複歌曲 " + Global.TotalList[1] + " 首,失敗 " + Global.TotalList[2] + " 首...";
                    });
                }

                if (!DuplicateSongStatus && !SingerNameisEmpty)
                {
                    if (LibraryPlacement.MovesFiles)
                    {
                        string SongSrcPath = Path.Combine(SongPath, SongFileName);
                        SongRecord song = new SongRecord
                        {
                            Id = SongId, Lang = SongLang, SingerType = SongSingerType.ToString(), Singer = SongSinger, SongName = SongSongName,
                            Track = SongTrack.ToString(), SongType = SongSongType, FileName = SongFileName, Path = SongPath,
                        };
                        string SongDestPath = LibraryPlacement.Destination(song, PlacementPurpose.Relocate);
                        SongPath = Path.GetDirectoryName(SongDestPath) + @"\";
                        SongFileName = Path.GetFileName(SongDestPath);

                        string FailReason = null;
                        switch (LibraryPlacement.Relocate(SongSrcPath, SongDestPath))
                        {
                            case PlacementOutcome.SourceMissing: FailReason = " (來源檔案不存在)"; break;
                            case PlacementOutcome.DestinationOccupied: FailReason = " (歌庫裡已存在該首歌曲的檔案)"; break;
                            case PlacementOutcome.FileLocked: FailReason = " (檔案唯讀或正在使用)"; break;
                        }

                        if (FailReason != null)
                        {
                            MoveError = true;
                            Global.SongLog.Add("【歌庫查詢】異動檔案時發生錯誤: " + SongSrcPath + FailReason);

                            lock (LockThis) { Global.TotalList[2]++; }

                            this.BeginInvoke((Action)delegate()
                            {
                                SongQuery_QueryStatus_Label.Text = "已成功更新 " + Global.TotalList[0] + " 首歌曲,忽略重複歌曲 " + Global.TotalList[1] + " 首,失敗 " + Global.TotalList[2] + " 首...";
                            });
                        }
                    }
                }

                if (MoveError || DuplicateSongStatus || SingerNameisEmpty)
                {
                    this.BeginInvoke((Action)delegate()
                    {
                        foreach (SongRecord restore in Global.SongQueryDataGridViewSelectList)
                        {
                            if (restore.Id == OldSongId)
                            {
                                List<string> SongSongTypeList = new List<string>(Global.SongMgrSongType.Split(','));
                                Global.SongQueryDataGridViewRestoreSelectList.Add(restore.Id);

                                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;
                                if (SelectedRowsCount == 1)
                                {
                                    SongQuery_EditSongId_TextBox.Text = restore.Id;
                                    SongQuery_EditSongLang_ComboBox.SelectedValue = Global.CrazyktvSongLangList.IndexOf(restore.Lang) + 1;
                                    SongQuery_EditSongCreatDate_DateTimePicker.Value = DateTime.Parse(restore.CreatDate);
                                    SongQuery_EditSongSinger_TextBox.Text = restore.Singer;
                                    string SongSingerTypeStr = CommonFunc.GetSingerTypeStr(restore.SingerTypeValue, 1, "null");
                                    SongQuery_EditSongSingerType_ComboBox.SelectedValue = Convert.ToInt32(CommonFunc.GetSingerTypeStr(0, 3, SongSingerTypeStr)) + 1;
                                    SongQuery_EditSongSongName_TextBox.Text = restore.SongName;
                                    SongQuery_EditSongSongType_ComboBox.SelectedValue = (SongSongType == "") ? 1 : SongSongTypeList.IndexOf(restore.SongType) + 2;
                                    SongQuery_EditSongSpell_TextBox.Text = restore.Spell;
                                    SongQuery_EditSongWordCount_TextBox.Text = restore.WordCount;
                                    SongQuery_EditSongSrcPath_TextBox.Text = restore.SrcPath;
                                    SongQuery_EditSongTrack_ComboBox.SelectedValue = restore.Track;
                                    SongQuery_EditSongVolume_TextBox.Text = restore.Volume;
                                    SongQuery_EditSongPlayCount_TextBox.Text = restore.PlayCount;
                                }
                                break;
                            }
                        }
                    });
                }
                else
                {
                    SongRecord updated = update.Clone();
                    updated.SingerType = SongSingerType.ToString();
                    updated.Track = SongTrack.ToString();
                    updated.FileName = SongFileName;
                    updated.Path = SongPath;
                    SongUpdateValueList.Add(updated);
                }
            }

            using (SongLibraryStore store = SongLibraryStore.Open())
            {
                foreach (SongRecord song in SongUpdateValueList)
                {
                    string str = song.ToLogString();

                    try
                    {
                        store.UpdateSong(song, SongColumns.AllButReplayGain);
                        Global.TotalList[0]++;

                        this.BeginInvoke((Action)delegate()
                        {
                            Global.SongQueryDataGridViewRestoreSelectList.Add(song.Id);

                            var query = from row in UpdateDT.AsEnumerable()
                                        where row["Song_Id"].ToString() == song.OldId
                                        select row;

                            foreach (DataRow row in query)
                            {
                                song.WriteTo(row, false);
                            }

                            SongQuery_QueryStatus_Label.Text = "已成功更新 " + Global.TotalList[0] + " 首歌曲,忽略重複歌曲 " + Global.TotalList[1] + " 首,失敗 " + Global.TotalList[2] + " 首...";
                        });

                    }
                    catch
                    {
                        Global.TotalList[2]++;
                        Global.SongLog.Add("【歌庫查詢】更新資料庫時發生錯誤: " + str);

                        this.BeginInvoke((Action)delegate()
                        {
                            SongQuery_QueryStatus_Label.Text = "已成功更新 " + Global.TotalList[0] + " 首歌曲,忽略重複歌曲 " + Global.TotalList[1] + " 首,失敗 " + Global.TotalList[2] + " 首...";
                        });
                    }

                    if (SongQuery.FavoriteDataIdList.IndexOf(song.OldId) >= 0)
                    {
                        store.RenumberFavorite(song.OldId, song.Id);
                    }
                }
            }

            var tasks = new List<Task>();

            if (RefreshStatistics)
            {
                tasks.Add(Task.Factory.StartNew(() => Common_GetSongStatisticsTask()));
            }

            this.BeginInvoke((Action)delegate()
            {
                if (Global.SongLog.Count > 0)
                {
                    SongLog_TabPage.Text = "操作記錄 (" + Global.SongLog.Count + ")";
                }

                if (SongQuery_QueryStatus_Label.Text == "") SongQuery_QueryStatus_Label.Text = (Global.SongMgrSongAddMode != SongAddMode.InPlace) ? "已成功更新所選歌曲資料及檔案!" : "已成功更新所選歌曲資料!";
            });
        }

        #endregion

        #region --- SongQuery 移除歌曲 ---

        private List<string> SongQuery_SongRemove(List<string> SongIdlist, List<string> SongFilelist)
        {
            List<string> RemoveSongIdlist = new List<string>();
            using (SongLibraryStore store = SongLibraryStore.Open())
            {
                foreach (string SongId in SongIdlist)
                {
                    int i = SongIdlist.IndexOf(SongId);
                    bool RemoveError = false;

                    string str = SongFilelist[i];

                    if (Global.SongMgrSongAddMode != SongAddMode.InPlace && !SongQuery.QuerySameFileSong)
                    {
                        if (!LibraryPlacement.Remove(str, Global.SongMgrBackupRemoveSong))
                        {
                            RemoveError = true;
                            Global.SongLog.Add("【歌庫查詢】異動檔案時發生錯誤: " + str + " (唯讀或使用中)");
                            this.BeginInvoke((Action)delegate()
                            {
                                SongQuery_QueryStatus_Label.Text = "異動檔案時發生錯誤,請參考操作記錄裡的內容!";
                            });
                        }
                    }

                    if (!RemoveError)
                    {
                        store.DeleteSong(SongIdlist[i]);
                        RemoveSongIdlist.Add(SongIdlist[i]);

                        if (SongQuery.FavoriteDataIdList.IndexOf(SongIdlist[i]) >= 0)
                        {
                            store.DeleteFavorite(SongIdlist[i]);
                        }

                        this.BeginInvoke((Action)delegate()
                        {
                            SongQuery_QueryStatus_Label.Text = (Global.SongMgrSongAddMode != SongAddMode.InPlace) ? "已成功移除所選歌曲資料及檔案!" : "已成功移除所選歌曲資料!";
                        });
                    }
                }
            }

            Task.Factory.StartNew(() => Common_GetSongStatisticsTask());
            return RemoveSongIdlist;
        }

        #endregion

        #region --- SongQuery 異常查詢 --

        private void SongQuery_ExceptionalQuery_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (Global.CrazyktvDatabaseStatus && SongQuery_ExceptionalQuery_ComboBox.SelectedValue.ToString() != "System.Data.DataRowView")
            {
                SongSearchKind Kind;
                string SongQueryStatusText = SongQuery_ExceptionalQuery_ComboBox.Text;

                switch (SongQuery_ExceptionalQuery_ComboBox.SelectedValue.ToString())
                {
                    case "1": Kind = SongSearchKind.MissingFile; SongQueryStatusText = "檔案不存在"; break;
                    case "2": Kind = SongSearchKind.SameFile; SongQueryStatusText = "使用相同檔案"; break;
                    case "3": Kind = SongSearchKind.Duplicate; break;
                    case "4": Kind = SongSearchKind.DuplicateIgnoreSongType; break;
                    case "5": Kind = SongSearchKind.DuplicateIgnoreBrackets; break;
                    case "6": Kind = SongSearchKind.DuplicateIgnoreSinger; break;
                    case "7": Kind = SongSearchKind.DuplicateChorus; break;
                    case "8": Kind = SongSearchKind.TrackNotInFileName; break;
                    case "9": Kind = SongSearchKind.SingerNotInLibrary; break;
                    case "10": Kind = SongSearchKind.SingerTypeMismatch; break;
                    case "11": Kind = SongSearchKind.LangMismatch; break;
                    case "12": Kind = SongSearchKind.SameNameIgnoreBrackets; break;
                    default: return;
                }

                SongQuery.QuerySameFileSong = (Kind == SongSearchKind.SameFile);
                Global.SongQueryQueryType = "SongQuery";
                SongQuery_QueryStatus_Label.Text = (Kind == SongSearchKind.MissingFile || Kind == SongSearchKind.SameFile)
                    ? "正在查詢『" + SongQueryStatusText + "』的異常歌曲,請稍待..."
                    : "正在查詢有關『" + SongQueryStatusText + "』的異常歌曲,請稍待...";

                SongQuery_RunSearch(new SongSearchCriteria(Kind),
                    "查無異常歌曲,請重新查詢...",
                    Count => "總共查詢到 " + Count + " 筆有關『" + SongQueryStatusText + "』的異常歌曲。",
                    true, false, SongQuery_ExceptionalQuery_ComboBox, SongQuery_ExceptionalQuery_ComboBox_SelectedIndexChanged);
            }
        }

        #endregion

        #region --- SongQuery 我的最愛 ---

        private void SongQuery_GetFavoriteUserList()
        {
            SongQuery_FavoriteQuery_ComboBox.DataSource = CommonFunc.GetFavoriteUserList(0);
            SongQuery_FavoriteQuery_ComboBox.DisplayMember = "Display";
            SongQuery_FavoriteQuery_ComboBox.ValueMember = "Value";
            SongQuery_FavoriteQuery_ComboBox.SelectedValue = 1;
        }

        private void SongQuery_FavoriteQuery_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (MainTabControl.SelectedTab.Name == "SongQuery_TabPage")
            {
                if (SongQuery_FavoriteQuery_ComboBox.Focused && SongQuery_FavoriteQuery_ComboBox.Text != "System.Data.DataRowView" && SongQuery_FavoriteQuery_ComboBox.Text != "無最愛用戶")
                {
                    Global.SongQueryQueryType = "FavoriteQuery";
                    SongQuery_EditMode_CheckBox.Checked = false;
                    SongQuery_EditMode_CheckBox.Enabled = false;
                    SongQuery_Query_Button.Enabled = false;

                    string UserId = "";

                    var query = from row in Global.FavoriteUserDT.AsEnumerable()
                                where row.Field<string>("User_Name").Equals(SongQuery_FavoriteQuery_ComboBox.Text)
                                select row;

                    if (query.Count<DataRow>() > 0)
                    {
                        foreach (DataRow row in query)
                        {
                            UserId = row["User_Id"].ToString();
                            break;
                        }
                    }

                    string UserName = SongQuery_FavoriteQuery_ComboBox.Text;
                    SongQuery_QueryStatus_Label.Text = "查詢中,請稍待...";
                    SongQuery_RunSearch(new SongSearchCriteria(SongSearchKind.Favorite, UserId),
                        "查無最愛歌曲,請重新查詢...",
                        Count => "總共查詢到 " + Count + " 筆屬於『" + UserName + "』的最愛歌曲。",
                        true, false, null, null);
                }
            }
        }

        private void SongQuery_FavoriteRemove(List<string> SongIdlist, List<string> VideoIdlist, string UserId)
        {
            using (SongLibraryStore store = SongLibraryStore.Open())
            {
                if (SongIdlist.Count > 0) store.RemoveFavorites(UserId, SongIdlist);
                if (VideoIdlist.Count > 0) store.RemoveYoutubeFavorites(UserId, VideoIdlist);
            }
        }

        private void SongQuery_FavoriteAdd(object SongIdlist, object UserId)
        {
            using (SongLibraryStore store = SongLibraryStore.Open())
            {
                store.AddFavorites((string)UserId, (List<string>)SongIdlist);
            }
        }

        #endregion

        #region --- SongQuery 歌曲編輯 ---

        private void SongQuery_EditSongLang_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (SongQuery_EditSongLang_ComboBox.SelectedValue.ToString() != "System.Data.DataRowView")
                {
                    if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                    int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                    if (SelectedRowsCount > 1)
                    {
                        Global.SongQueryMultiEditUpdateList[0] = (SongQuery_EditSongLang_ComboBox.Text != "不變更") ? true : false;
                    }
                    else if (SelectedRowsCount == 1)
                    {
                        SongRecord selected = Global.SongQueryDataGridViewSelectList[0];

                        string SongLang = ((DataRowView)SongQuery_EditSongLang_ComboBox.SelectedItem)[0].ToString();
                        SongQuery_EditSongId_TextBox.Text = (selected.Lang != SongLang) ? SongIdAllocator.FromLibrary().Peek(SongLang) : selected.Id;
                        if (LibraryPlacement.MovesFiles) SongQuery_RefreshSongSrcPathTextBox();
                    }
                }
            }
        }

        private void SongQuery_EditSongCreatDate_DateTimePicker_ValueChanged(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    Global.SongQueryMultiEditUpdateList[1] = true;
                }
            }
        }

        private void SongQuery_EditSongSinger_TextBox_Validated(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    Global.SongQueryMultiEditUpdateList[2] = (SongQuery_EditSongSinger_TextBox.Text != "") ? true : false;
                }
                else if (SelectedRowsCount == 1)
                {
                    if (LibraryPlacement.MovesFiles) SongQuery_RefreshSongSrcPathTextBox();
                }
            }
        }

        private void SongQuery_EditSongSingerType_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (SongQuery_EditSongSingerType_ComboBox.SelectedValue.ToString() != "System.Data.DataRowView")
                {
                    if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                    int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                    if (SelectedRowsCount > 1)
                    {
                        Global.SongQueryMultiEditUpdateList[3] = (SongQuery_EditSongSingerType_ComboBox.Text != "不變更") ? true : false;
                    }
                    else if (SelectedRowsCount == 1)
                    {
                        if (LibraryPlacement.MovesFiles) SongQuery_RefreshSongSrcPathTextBox();
                    }
                }
            }
        }

        private void SongQuery_EditSongSongName_TextBox_Validated(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount == 1)
                {
                    string SongSongName = SongQuery_EditSongSongName_TextBox.Text;
                    // 計算歌曲字數
                    List<string> SongWordCountList = CommonFunc.GetSongWordCount(SongSongName);
                    SongQuery_EditSongWordCount_TextBox.Text = SongWordCountList[0];

                    // 取得歌曲拼音
                    List<string> SongSpellList = CommonFunc.GetSongNameSpell(SongSongName);
                    SongQuery_EditSongSpell_TextBox.Text = SongSpellList[0];

                    if (LibraryPlacement.MovesFiles) SongQuery_RefreshSongSrcPathTextBox();
                }
            }
        }

        private void SongQuery_EditSongSongType_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (SongQuery_EditSongSongType_ComboBox.SelectedValue.ToString() != "System.Data.DataRowView")
                {
                    if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                    int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                    if (SelectedRowsCount > 1)
                    {
                        Global.SongQueryMultiEditUpdateList[4] = (SongQuery_EditSongSongType_ComboBox.Text != "不變更") ? true : false;
                    }
                    else if (SelectedRowsCount == 1)
                    {
                        if (LibraryPlacement.MovesFiles) SongQuery_RefreshSongSrcPathTextBox();
                    }
                }
            }
        }

        private void SongQuery_EditSongTrack_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (SongQuery_EditSongTrack_ComboBox.SelectedValue.ToString() != "System.Data.DataRowView")
                {
                    if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                    int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                    if (SelectedRowsCount > 1)
                    {
                        Global.SongQueryMultiEditUpdateList[5] = (SongQuery_EditSongTrack_ComboBox.Text != "不變更") ? true : false;
                    }
                    else if (SelectedRowsCount == 1)
                    {
                        if (LibraryPlacement.MovesFiles) SongQuery_RefreshSongSrcPathTextBox();
                    }
                }
            }
        }

        private void SongQuery_EditSongTrack_Button_Click(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount == 1)
                {
                    SongRecord selected = Global.SongQueryDataGridViewSelectList[0];

                    string SongFilePath = selected.SrcPath;
                    if (!File.Exists(SongFilePath))
                    {
                        SongQuery_QueryStatus_Label.Text = "檔案不存在...";
                    }
                    else
                    {
                        PlayerRequest request = new PlayerRequest
                        {
                            Song = new SongRecord
                            {
                                Id = SongQuery_EditSongId_TextBox.Text,
                                Lang = ((DataRowView)SongQuery_EditSongLang_ComboBox.SelectedItem)[0].ToString(),
                                Singer = SongQuery_EditSongSinger_TextBox.Text,
                                SongName = SongQuery_EditSongSongName_TextBox.Text,
                                Track = SongQuery_EditSongTrack_ComboBox.SelectedValue.ToString(),
                                Volume = SongQuery_EditSongVolume_TextBox.Text,
                                ReplayGain = selected.ReplayGain,
                            },
                            FilePath = SongFilePath,
                            // Into the edit fields only: the user saves them with the rest of the edit.
                            TrackSaved = track => SongQuery_EditSongTrack_ComboBox.SelectedValue = track,
                            VolumeSaved = volume => SongQuery_EditSongVolume_TextBox.Text = volume,
                        };
                        SongPlayer.Open(this, request);
                    }
                }
            }
        }

        private void SongQuery_EditSongVolume_TextBox_Validated(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    Global.SongQueryMultiEditUpdateList[6] = (SongQuery_EditSongVolume_TextBox.Text != "") ? true : false;
                }
            }
        }

        private void SongQuery_EditSongPlayCount_TextBox_Validated(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    Global.SongQueryMultiEditUpdateList[7] = (SongQuery_EditSongPlayCount_TextBox.Text != "") ? true : false;
                }
            }
        }

        private void SongQuery_EditApplyChanges_Button_Click(object sender, EventArgs e)
        {
            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (Global.SongQueryDataGridViewSelectList.Count <= 0) return;
                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;
                List<SongRecord> UpdateList = new List<SongRecord>();

                SongQuery_QueryStatus_Label.Text = "正在更新歌曲資料,請稍待...";
                Common_SwitchSetUI(false);

                string OldSongId;
                string OldSongLang;
                string SongId;
                string SongLang;
                string SongSingerType;
                string SongSinger;
                string SongSongName;
                string SongTrack;
                string SongSongType;
                string SongVolume;
                string SongWordCount;
                string SongPlayCount;
                string SongMB;
                string SongCreatDate;
                string SongFileName;
                string SongPath;
                string SongSpell;
                string SongSpellNum;
                string SongSongStroke;
                string SongPenStyle;
                string SongPlayState;
                string CurrentRowSongId = "";
                SongIdAllocator songIds = null;

                if (SelectedRowsCount > 1)
                {
                    foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
                    {
                        OldSongId = row.Cells["Song_Id"].Value.ToString();
                        OldSongLang = row.Cells["Song_Lang"].Value.ToString();
                        SongId = OldSongId;
                        SongLang = OldSongLang;
                        SongSingerType = row.Cells["Song_SingerType"].Value.ToString();
                        SongSinger = row.Cells["Song_Singer"].Value.ToString();
                        SongSongName = row.Cells["Song_SongName"].Value.ToString();
                        SongTrack = row.Cells["Song_Track"].Value.ToString();
                        SongSongType = row.Cells["Song_SongType"].Value.ToString();
                        SongVolume = row.Cells["Song_Volume"].Value.ToString();
                        SongWordCount = row.Cells["Song_WordCount"].Value.ToString();
                        SongPlayCount = row.Cells["Song_PlayCount"].Value.ToString();
                        SongMB = row.Cells["Song_MB"].Value.ToString();
                        SongCreatDate = row.Cells["Song_CreatDate"].Value.ToString();
                        SongFileName = row.Cells["Song_FileName"].Value.ToString();
                        SongPath = row.Cells["Song_Path"].Value.ToString();
                        SongSpell = row.Cells["Song_Spell"].Value.ToString();
                        SongSpellNum = row.Cells["Song_SpellNum"].Value.ToString();
                        SongSongStroke = row.Cells["Song_SongStroke"].Value.ToString();
                        SongPenStyle = row.Cells["Song_PenStyle"].Value.ToString();
                        SongPlayState = row.Cells["Song_PlayState"].Value.ToString();

                        if (Global.SongQueryMultiEditUpdateList[0])
                        {
                            SongLang = ((DataRowView)SongQuery_EditSongLang_ComboBox.SelectedItem)[0].ToString();
                            if (OldSongLang != SongLang)
                            {
                                songIds ??= SongIdAllocator.FromLibrary();
                                SongId = songIds.Take(SongLang);
                            }
                        }

                        if (Global.SongQueryMultiEditUpdateList[1])
                        {
                            SongCreatDate = SongQuery_EditSongCreatDate_DateTimePicker.Value.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
                        }

                        if (Global.SongQueryMultiEditUpdateList[2])
                        {
                            SongSinger = SongQuery_EditSongSinger_TextBox.Text;
                        }

                        if (Global.SongQueryMultiEditUpdateList[3])
                        {
                            string SongSingerTypeStr = ((DataRowView)SongQuery_EditSongSingerType_ComboBox.SelectedItem)[0].ToString();
                            SongSingerType = CommonFunc.GetSingerTypeStr(0, 1, SongSingerTypeStr);
                        }

                        if (Global.SongQueryMultiEditUpdateList[4])
                        {
                            string SongSongTypeStr = ((DataRowView)SongQuery_EditSongSongType_ComboBox.SelectedItem)[0].ToString();
                            SongSongType = (SongSongTypeStr != "無類別") ? SongSongTypeStr : "";
                        }

                        if (Global.SongQueryMultiEditUpdateList[5])
                        {
                            SongTrack = ((int)SongQuery_EditSongTrack_ComboBox.SelectedValue - 1).ToString();
                            
                            // 自動偵測歌曲聲道
                            if (SongTrack == "6")
                            {
                                string FilePath = Path.Combine(SongPath, SongFileName);
                                var task = Task.Factory.StartNew(() => MediaProbe.DetectTrack(FilePath));
                                SongTrack = task.Result;
                            }
                        }

                        if (Global.SongQueryMultiEditUpdateList[6])
                        {
                            SongVolume = SongQuery_EditSongVolume_TextBox.Text;
                        }

                        if (Global.SongQueryMultiEditUpdateList[7])
                        {
                            SongPlayCount = SongQuery_EditSongPlayCount_TextBox.Text;
                        }

                        if (SongQuery_DataGridView.Rows.IndexOf(row) == SongQuery_DataGridView.CurrentRow.Index)
                        {
                            CurrentRowSongId = SongId;
                        }

                        UpdateList.Add(new SongRecord
                        {
                            Id = SongId, Lang = SongLang, SingerType = SongSingerType, Singer = SongSinger, SongName = SongSongName,
                            Track = SongTrack, SongType = SongSongType, Volume = SongVolume, WordCount = SongWordCount, PlayCount = SongPlayCount,
                            MB = SongMB, CreatDate = SongCreatDate, FileName = SongFileName, Path = SongPath, Spell = SongSpell,
                            SpellNum = SongSpellNum, SongStroke = SongSongStroke, PenStyle = SongPenStyle, PlayState = SongPlayState,
                            OldId = OldSongId,
                        });
                    }
                }
                else if (SelectedRowsCount == 1)
                {
                    foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
                    {
                        OldSongId = row.Cells["Song_Id"].Value.ToString();
                        SongId = SongQuery_EditSongId_TextBox.Text;
                        SongLang = ((DataRowView)SongQuery_EditSongLang_ComboBox.SelectedItem)[0].ToString();
                        CurrentRowSongId = SongId;

                        string SongSingerTypeStr = ((DataRowView)SongQuery_EditSongSingerType_ComboBox.SelectedItem)[0].ToString();
                        SongSingerType = CommonFunc.GetSingerTypeStr(0, 1, SongSingerTypeStr);

                        SongSinger = SongQuery_EditSongSinger_TextBox.Text;
                        SongSongName = SongQuery_EditSongSongName_TextBox.Text;

                        SongTrack = SongQuery_EditSongTrack_ComboBox.SelectedValue.ToString();

                        string SongSongTypeStr = ((DataRowView)SongQuery_EditSongSongType_ComboBox.SelectedItem)[0].ToString();
                        SongSongType = (SongSongTypeStr != "無類別") ? SongSongTypeStr : "";

                        SongVolume = SongQuery_EditSongVolume_TextBox.Text;

                        // 計算歌曲字數
                        List<string> SongWordCountList = new List<string>();
                        SongWordCountList = CommonFunc.GetSongWordCount(SongSongName);
                        SongWordCount = SongWordCountList[0];

                        SongPlayCount = SongQuery_EditSongPlayCount_TextBox.Text;
                        SongMB = row.Cells["Song_MB"].Value.ToString();
                        SongCreatDate = SongQuery_EditSongCreatDate_DateTimePicker.Value.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
                        SongFileName = row.Cells["Song_FileName"].Value.ToString();
                        SongPath = row.Cells["Song_Path"].Value.ToString();

                        // 自動偵測歌曲聲道
                        if (SongTrack == "6")
                        {
                            string FilePath = Path.Combine(SongPath, SongFileName);
                            var task = Task.Factory.StartNew(() => MediaProbe.DetectTrack(FilePath));
                            SongTrack = task.Result;
                        }

                        // 取得歌曲拼音
                        List<string> SongSpellList = new List<string>();
                        SongSpellList = CommonFunc.GetSongNameSpell(SongSongName);
                        if (SongSpellList[2] == "") SongSpellList[2] = "0";

                        SongSpell = SongSpellList[0];
                        SongSpellNum = SongSpellList[1];
                        SongSongStroke = SongSpellList[2];
                        SongPenStyle = SongSpellList[3];
                        SongPlayState = row.Cells["Song_PlayState"].Value.ToString();

                        UpdateList.Add(new SongRecord
                        {
                            Id = SongId, Lang = SongLang, SingerType = SongSingerType, Singer = SongSinger, SongName = SongSongName,
                            Track = SongTrack, SongType = SongSongType, Volume = SongVolume, WordCount = SongWordCount, PlayCount = SongPlayCount,
                            MB = SongMB, CreatDate = SongCreatDate, FileName = SongFileName, Path = SongPath, Spell = SongSpell,
                            SpellNum = SongSpellNum, SongStroke = SongSongStroke, PenStyle = SongPenStyle, PlayState = SongPlayState,
                            OldId = OldSongId,
                        });
                    }
                }

                Global.TotalList = new List<int>() { 0, 0, 0, 0 };
                Global.SongQueryDataGridViewRestoreSelectList = new List<string>();
                Global.SongQueryDataGridViewRestoreCurrentRow = CurrentRowSongId;
                SongQuery_DataGridView.Sorted -= new EventHandler(SongQuery_DataGridView_Sorted);

                using (DataTable UpdateDT = (DataTable)SongQuery_DataGridView.DataSource)
                {
                    var tasks = new List<Task>()
                    {
                        Task.Factory.StartNew(() =>
                        {
                            // 讀整個歌庫 (重複歌曲判斷) off the UI thread, so the window does not freeze meanwhile.
                            SongQuery.CreateSongDataTable();
                            SongQuery_SongUpdate(UpdateList, UpdateDT);
                        })
                    };

                    Task.Factory.ContinueWhenAll(tasks.ToArray(), EndTask =>
                    {
                        this.BeginInvoke((Action)delegate()
                        {
                            SongQuery_DataGridView.Sorted += new EventHandler(SongQuery_DataGridView_Sorted);
                            SongQuery_DataGridView_Sorted(new object(), new EventArgs());

                            SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                            if (SelectedRowsCount > 1)
                            {
                                Global.SongQueryDataGridViewSelectList = new List<SongRecord>();

                                foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
                                {
                                    Global.SongQueryDataGridViewSelectList.Add(SongRecord.FromQueryGridRow(row));
                                }
                            }
                            SongQuery_QueryStatus_Label.Text = "總共更新 " + Global.TotalList[0] + " 首歌曲,忽略重複歌曲 " + Global.TotalList[1] + " 首,失敗 " + Global.TotalList[2] + " 首。";
                            Common_SwitchSetUI(true);
                        });
                        UpdateList.Clear();
                        SongQuery.DisposeSongDataTable();
                    });
                }
            }
        }

        private void SongQuery_InitializeEditControl()
        {
            SongQuery_EditSongId_TextBox.Text = "";
            SongQuery_EditSongLang_ComboBox.SelectedValue = 1;
            SongQuery_EditSongCreatDate_DateTimePicker.Value = DateTime.Now;
            SongQuery_EditSongSinger_TextBox.Text = "";
            SongQuery_EditSongSingerType_ComboBox.SelectedValue = 1;
            SongQuery_EditSongSongName_TextBox.Text = "";
            SongQuery_EditSongSongType_ComboBox.SelectedValue = 1;
            SongQuery_EditSongSpell_TextBox.Text = "";
            SongQuery_EditSongWordCount_TextBox.Text = "";
            SongQuery_EditSongSrcPath_TextBox.Text = "";
            SongQuery_EditSongTrack_ComboBox.SelectedValue = 1;
            SongQuery_EditSongVolume_TextBox.Text = "";
            SongQuery_EditSongPlayCount_TextBox.Text = "";

            SongQuery_EditSongId_TextBox.Enabled = false;
            SongQuery_EditSongLang_ComboBox.Enabled = false;
            SongQuery_EditSongCreatDate_DateTimePicker.Enabled = false;
            SongQuery_EditSongSinger_TextBox.Enabled = false;
            SongQuery_EditSongSingerType_ComboBox.Enabled = false;
            SongQuery_EditSongSongName_TextBox.Enabled = false;
            SongQuery_EditSongSongType_ComboBox.Enabled = false;
            SongQuery_EditSongSpell_TextBox.Enabled = false;
            SongQuery_EditSongWordCount_TextBox.Enabled = false;
            SongQuery_EditSongSrcPath_TextBox.Enabled = false;
            SongQuery_EditSongTrack_ComboBox.Enabled = false;
            SongQuery_EditSongTrack_Button.Enabled = false;
            SongQuery_EditSongVolume_TextBox.Enabled = false;
            SongQuery_EditSongPlayCount_TextBox.Enabled = false;
            SongQuery_EditApplyChanges_Button.Enabled = false;
        }

        private void SongQuery_GetSongEditComboBoxList(bool MultiEdit)
        {
            Global.SongQueryMultiEdit = MultiEdit;
            SongQuery_EditSongLang_ComboBox.DataSource = SongQuery.GetEditSongLangList(MultiEdit);
            SongQuery_EditSongLang_ComboBox.DisplayMember = "Display";
            SongQuery_EditSongLang_ComboBox.ValueMember = "Value";

            SongQuery_EditSongSingerType_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SingerType", MultiEdit, false);
            SongQuery_EditSongSingerType_ComboBox.DisplayMember = "Display";
            SongQuery_EditSongSingerType_ComboBox.ValueMember = "Value";

            SongQuery_EditSongSongType_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SongType", MultiEdit, false);
            SongQuery_EditSongSongType_ComboBox.DisplayMember = "Display";
            SongQuery_EditSongSongType_ComboBox.ValueMember = "Value";

            SongQuery_EditSongTrack_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SongTrack", MultiEdit, true);
            SongQuery_EditSongTrack_ComboBox.DisplayMember = "Display";
            SongQuery_EditSongTrack_ComboBox.ValueMember = "Value";
        }

        private void SongQuery_RefreshSongSrcPathTextBox()
        {
            string SongSingerTypeStr = CommonFunc.GetSingerTypeStr(Convert.ToInt32(SongQuery_EditSongSingerType_ComboBox.SelectedValue) - 1, 3, "null");
            string SongSongType = ((DataRowView)SongQuery_EditSongSongType_ComboBox.SelectedItem)[0].ToString();

            SongRecord song = new SongRecord
            {
                Id = SongQuery_EditSongId_TextBox.Text,
                Lang = ((DataRowView)SongQuery_EditSongLang_ComboBox.SelectedItem)[0].ToString(),
                SingerType = Convert.ToInt32(CommonFunc.GetSingerTypeStr(0, 1, SongSingerTypeStr)).ToString(),
                Singer = SongQuery_EditSongSinger_TextBox.Text,
                SongName = SongQuery_EditSongSongName_TextBox.Text,
                Track = Convert.ToInt32(SongQuery_EditSongTrack_ComboBox.SelectedValue).ToString(),
                SongType = (SongSongType != "無類別") ? SongSongType : "",
                FileName = SongQuery_DataGridView.CurrentRow.Cells["Song_FileName"].Value.ToString(),
                Path = SongQuery_DataGridView.CurrentRow.Cells["Song_Path"].Value.ToString(),
            };
            SongQuery_EditSongSrcPath_TextBox.Text = LibraryPlacement.Destination(song, PlacementPurpose.Relocate);
        }





        #endregion

    }



    class SongQuery
    {
        public static bool QueryStatusLabel = true;
        public static bool QuerySameFileSong = false;

        #region --- SongQuery 建立資料表 ---

        public static List<string> SongDataIdList;
        public static List<string> SongDataList;
        public static List<string> SongDataLowCaseList;
        public static List<string> FavoriteDataIdList;

        public static void CreateSongDataTable()
        {
            SongDataIdList = new List<string>();
            SongDataList = new List<string>();
            SongDataLowCaseList = new List<string>();

            string SongDataSqlStr = "select Song_Id, Song_Lang, Song_SingerType, Song_Singer, Song_SongName, Song_Track, Song_SongType, Song_Volume, Song_WordCount, Song_PlayCount, Song_MB, Song_CreatDate, Song_FileName, Song_Path, Song_Spell, Song_SpellNum, Song_SongStroke, Song_PenStyle, Song_PlayState from ktv_Song order by Song_Id";
            using (DataTable dt = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongDataSqlStr, ""))
            {
                foreach (DataRow row in dt.AsEnumerable())
                {
                    SongDataIdList.Add(row["Song_Id"].ToString());
                    SongDataList.Add(row["Song_Lang"].ToString() + "|" + row["Song_Singer"].ToString() + "|" + row["Song_SongName"].ToString() + "|" + row["Song_SongType"].ToString());
                    SongDataLowCaseList.Add(row["Song_Lang"].ToString() + "|" + row["Song_Singer"].ToString().ToLower() + "|" + row["Song_SongName"].ToString().ToLower() + "|" + row["Song_SongType"].ToString().ToLower());
                }
            }

            FavoriteDataIdList = new List<string>();
            string FavoriteSqlStr = "select User_Id, Song_Id from ktv_Favorite";
            using (DataTable dt = Db.GetDataTable(Global.CrazyktvDatabaseFile, FavoriteSqlStr, ""))
            {
                foreach (DataRow row in dt.AsEnumerable())
                {
                    if (FavoriteDataIdList.IndexOf(row["Song_Id"].ToString()) < 0)
                    {
                        FavoriteDataIdList.Add(row["Song_Id"].ToString());
                    }
                }
            }
        }

        public static void DisposeSongDataTable()
        {
            SongDataIdList.Clear();
            SongDataList.Clear();
            SongDataLowCaseList.Clear();
            FavoriteDataIdList.Clear();
            GC.Collect();
        }

        #endregion

        #region --- SongQuery 歌曲查詢下拉清單 ---

        public static DataTable GetSongQueryTypeList()
        {
            using (DataTable list = new DataTable())
            {
                list.Columns.Add(new DataColumn("Display", typeof(string)));
                list.Columns.Add(new DataColumn("Value", typeof(int)));

                List<string> ItemList = new List<string>() { "歌曲名稱", "歌手名稱", "歌曲編號", "全部歌曲", "新進歌曲", "合唱歌曲", "歌曲類別", "歌手類別", "歌曲聲道", "錢櫃編號", "YouTube 歌曲" };

                foreach (string str in ItemList)
                {
                    list.Rows.Add(list.NewRow());
                    list.Rows[list.Rows.Count - 1][0] = str;
                    list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                }
                ItemList.Clear();
                return list;
            }
        }

        public static DataTable GetSongQueryValueList(string ValueType, bool MultiEdit, bool AutoDetectSongTrack)
        {
            using (DataTable list = new DataTable())
            {
                list.Columns.Add(new DataColumn("Display", typeof(string)));
                list.Columns.Add(new DataColumn("Value", typeof(int)));

                if (MultiEdit)
                {
                    list.Rows.Add(list.NewRow());
                    list.Rows[list.Rows.Count - 1][0] = "不變更";
                    list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                }

                switch (ValueType)
                {
                    case "SongType":
                        string str;
                        if (Global.SongMgrSongType != "") { str = "無類別," + Global.SongMgrSongType; } else { str = "無類別"; }

                        List<string> valuelist = new List<string>(str.Split(','));
                        foreach (string value in valuelist)
                        {
                            list.Rows.Add(list.NewRow());
                            list.Rows[list.Rows.Count - 1][0] = value;
                            list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                        }
                        valuelist.Clear();
                        break;
                    case "SingerType":
                        foreach (string SingerTypeStr in Global.CrazyktvSingerTypeList)
                        {
                            if (SingerTypeStr != "未使用")
                            {
                                list.Rows.Add(list.NewRow());
                                list.Rows[list.Rows.Count - 1][0] = SingerTypeStr;
                                list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                            }
                        }
                        break;
                    case "SongTrack":
                        foreach (string value in Global.CrazyktvSongTrackWordList)
                        {
                            list.Rows.Add(list.NewRow());
                            list.Rows[list.Rows.Count - 1][0] = value;
                            list.Rows[list.Rows.Count - 1][1] = list.Rows.Count - 1;
                        }

                        if (AutoDetectSongTrack)
                        {
                            list.Rows.Add(list.NewRow());
                            list.Rows[list.Rows.Count - 1][0] = "自動偵測";
                            list.Rows[list.Rows.Count - 1][1] = list.Rows.Count - 1;
                        }
                        break;
                }
                return list;
            }
        }

        public static DataTable GetSongQueryFilterList(List<string> FilterList)
        {
            using (DataTable list = new DataTable())
            {
                list.Columns.Add(new DataColumn("Display", typeof(string)));
                list.Columns.Add(new DataColumn("Value", typeof(int)));
                list.Rows.Add(list.NewRow());
                list.Rows[0][0] = "全部";
                list.Rows[0][1] = 1;

                foreach (string str in FilterList)
                {
                    list.Rows.Add(list.NewRow());
                    list.Rows[list.Rows.Count - 1][0] = str;
                    list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                }
                return list;
            }
        }

        public static DataTable GetSongQueryExceptionalList()
        {
            using (DataTable list = new DataTable())
            {
                list.Columns.Add(new DataColumn("Display", typeof(string)));
                list.Columns.Add(new DataColumn("Value", typeof(int)));

                List<string> ItemList = new List<string>() { "無檔案歌曲", "同檔案歌曲", "重複歌曲", "重複歌曲 (忽略歌曲類別)", "重複歌曲 (忽略括號及歌曲類別)", "重複歌曲 (忽略歌手及歌曲類別)", "重複歌曲 (合唱歌曲)", "檔名不符 (歌曲聲道)", "歌手未在資料庫", "歌手類別不符", "語系類別不符 (錢櫃)", "同名歌曲 (忽略括號及歌曲類別)" };

                foreach (string str in ItemList)
                {
                    list.Rows.Add(list.NewRow());
                    list.Rows[list.Rows.Count - 1][0] = str;
                    list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                }
                ItemList.Clear();
                return list;
            }
        }

        #endregion

        #region --- SongQuery 歌曲編輯下拉清單 ---

        public static DataTable GetEditSongLangList(bool MultiEdit)
        {
            using (DataTable list = new DataTable())
            {
                list.Columns.Add(new DataColumn("Display", typeof(string)));
                list.Columns.Add(new DataColumn("Value", typeof(int)));

                if (MultiEdit)
                {
                    list.Rows.Add(list.NewRow());
                    list.Rows[list.Rows.Count - 1][0] = "不變更";
                    list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                }

                foreach (string str in Global.CrazyktvSongLangList)
                {
                    list.Rows.Add(list.NewRow());
                    list.Rows[list.Rows.Count - 1][0] = str;
                    list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                }
                return list;
            }
        }

        #endregion

        #region --- SongQuery 歌曲列表欄位設定 ---

        public static List<string> GetDataGridViewColumnSet(string ColumnName)
        {
            List<string> list = new List<string>();

            string ColumnWidth_120 = Convert.ToInt32((120 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor)).ToString();
            string ColumnWidth_140 = Convert.ToInt32((140 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor)).ToString();
            string ColumnWidth_160 = Convert.ToInt32((160 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor)).ToString();
            string ColumnWidth_270 = Convert.ToInt32((270 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor)).ToString();

            // List<string>() { "欄位名稱", "欄位寬度", "欄位字數" };
            switch (ColumnName)
            {
                case "Song_Id":
                    list = new List<string>() { "歌曲編號", ColumnWidth_120, "6" };
                    break;
                case "Song_Lang":
                    list = new List<string>() { "語系類別", ColumnWidth_120, "none" };
                    break;
                case "Song_SingerType":
                    list = new List<string>() { "歌手類別", ColumnWidth_120, "none" };
                    break;
                case "Song_Singer":
                    list = new List<string>() { "歌手名稱", ColumnWidth_160, "none" };
                    break;
                case "Song_SongName":
                    list = new List<string>() { "歌曲名稱", ColumnWidth_270, "none" };
                    break;
                case "Song_Track":
                    list = new List<string>() { "歌曲聲道", ColumnWidth_140, "none" };
                    break;
                case "Song_SongType":
                    list = new List<string>() { "歌曲類別", ColumnWidth_120, "none" };
                    break;
                case "Song_Volume":
                    list = new List<string>() { "歌曲音量", ColumnWidth_120, "3" };
                    break;
                case "Song_WordCount":
                    list = new List<string>() { "歌曲字數", ColumnWidth_120, "2" };
                    break;
                case "Song_PlayCount":
                    list = new List<string>() { "點播次數", ColumnWidth_120, "9" };
                    break;
                case "Song_MB":
                    list = new List<string>() { "歌曲大小", ColumnWidth_120, "7" };
                    break;
                case "Song_CreatDate":
                    list = new List<string>() { "加歌日期", ColumnWidth_140, "none" };
                    break;
                case "Song_FileName":
                    list = new List<string>() { "檔案名稱", "0", "none" };
                    break;
                case "Song_Path":
                    list = new List<string>() { "歌曲路徑", "0", "none" };
                    break;
                case "Song_Spell":
                    list = new List<string>() { "歌曲拼音", "0", "none" };
                    break;
                case "Song_SpellNum":
                    list = new List<string>() { "手機輸入", "0", "none" };
                    break;
                case "Song_SongStroke":
                    list = new List<string>() { "歌曲筆劃", "0", "none" };
                    break;
                case "Song_PenStyle":
                    list = new List<string>() { "筆形順序", "0", "none" };
                    break;
                case "Song_PlayState":
                    list = new List<string>() { "播放狀態", "0", "none" };
                    break;
                case "Song_SrcPath":
                    list = new List<string>() { "來源檔案路徑", "0", "none" };
                    break;
                case "Song_SortIndex":
                    list = new List<string>() { "排序索引", "0", "none" };
                    break;
                case "Song_AddStatus":
                    list = new List<string>() { "加歌狀況", "0", "none" };
                    break;
                case "Song_ReplayGain":
                    list = new List<string>() { "播放增益", "0", "none" };
                    break;
            }
            return list;
        }

        #endregion

        #region --- SongQuery 取得歌曲類別字串 ---

        public static string GetSongTypeStr(int SongType)
        {
            List<string> list = new List<string>(Global.SongMgrSongType.Split(','));
            string Str = list[SongType];
            list.Clear();
            return Str;
        }

        #endregion

        #region --- SongQuery 取得右鍵功能表字串 ---

        public static string GetContextMenuStr(int ContextMenu, int ListType, bool ReturnCount)
        {
            List<string> list;

            switch (ListType)
            {
                case 1:
                    list = new List<string>() { "開啟資料夾", "播放檔案", "刪除資料列" };
                    break;
                case 2:
                    list = new List<string>() { "開啟資料夾", "播放檔案", "查詢此歌手所有歌曲" };
                    break;
                case 3:
                    list = new List<string>() { "開啟資料夾", "播放檔案", "查詢此歌手所有歌曲", "從我的最愛移除" };
                    break;
                default:
                    list = new List<string>() { "刪除資料列" };
                    break;
            }
            string Str = list[ContextMenu];
            if (ReturnCount) Str = list.Count.ToString();
            list.Clear();
            return Str;
        }

        #endregion

    }
}
