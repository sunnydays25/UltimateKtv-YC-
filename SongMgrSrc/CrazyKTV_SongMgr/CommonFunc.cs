using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using System.Xml.XPath;

namespace CrazyKTV_SongMgr
{
    public static class ControlExtentions
    {
        public static void MakeDoubleBuffered(this Control control, bool setting)
        {
            Type controlType = control.GetType();
            PropertyInfo pi = controlType.GetProperty("DoubleBuffered",
            BindingFlags.Instance | BindingFlags.NonPublic);
            pi.SetValue(control, setting, null);
        }
    }

    public partial class MainForm : Form
    {
        private static object LockThis = new object();

        #region --- SongLog 清除操作記錄 ---

        private void SongLog_ClearLog_Button_Click(object sender, EventArgs e)
        {
            SongLog_ListBox.DataSource = null;
            SongLog_ListBox.Items.Clear();
            Global.SongLog.Clear();
            SongLog_TabPage.Text = "操作記錄";
            GC.Collect();
        }

        #endregion

        #region --- Common TextBox 控制項共用事件 ---

        private void Common_NumericOnly_TextBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            Label[] Tooltip_Label =
            {
                SongQuery_QueryStatus_Label,
                SongAdd_Tooltip_Label,
                SingerMgr_Tooltip_Label,
                SongMgrCfg_Tooltip_Label,
                SongMaintenance_Tooltip_Label,
                MainCfg_Tooltip_Label
            };

            int i;

            switch (((TextBox)sender).Name)
            {
                case "SongQuery_EditSongVolume_TextBox":
                case "SongQuery_EditSongPlayCount_TextBox":
                    i = 0;
                    break;
                case "SongAdd_DefaultSongVolume_TextBox":
                case "SongAdd_EditSongVolume_TextBox":
                case "SongAdd_EditSongPlayCount_TextBox":
                    i = 1;
                    break;
                case "SongMaintenance_VolumeChange_TextBox":
                case "SongMaintenance_ReplayGain_TextBox":
                    i = 4;
                    break;
                case "MainCfg_UIScale_TextBox":
                case "MainCfg_PlayerDefaultVolume_TextBox":
                    i = 5;
                    break;
                default:
                    i = 3;
                    break;
            }

            if (((int)e.KeyChar < 48 | (int)e.KeyChar > 57) & (int)e.KeyChar != 8 & (int)e.KeyChar != 13 & (int)e.KeyChar != 27)
            {
                e.Handled = true;
                Tooltip_Label[i].Text = "此項目只能輸入數字!";
            }
            else
            {
                if (Tooltip_Label[i].Text == "此項目只能輸入數字!") Tooltip_Label[i].Text = "";
            }

            if ((int)e.KeyChar == 13)
            {
                SendKeys.Send("{tab}");
            }
        }

        private void Common_TextBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            if ((int)e.KeyChar == 13)
            {
                SendKeys.Send("{tab}");
            }
        }

        private void Common_IsNullOrEmpty_TextBox_Validating(object sender, CancelEventArgs e)
        {
            Label[] Tooltip_Label =
            {
                SongQuery_QueryStatus_Label,
                SongAdd_Tooltip_Label,
                SingerMgr_Tooltip_Label,
                SongMgrCfg_Tooltip_Label,
                SongMaintenance_Tooltip_Label,
                Cashbox_QueryStatus_Label,
                MainCfg_Tooltip_Label
            };

            bool MultiEdit = false;
            int i = 4;

            switch (((TextBox)sender).Name)
            {
                case "SongQuery_EditSongSinger_TextBox":
                case "SongQuery_EditSongSongName_TextBox":
                case "SongQuery_EditSongVolume_TextBox":
                case "SongQuery_EditSongPlayCount_TextBox":
                    if (SongQuery_EditMode_CheckBox.Checked && Global.SongQueryMultiEdit) MultiEdit = true;
                    i = 0;
                    break;
                case "SongAdd_DefaultSongVolume_TextBox":
                case "SongAdd_EditSongSinger_TextBox":
                case "SongAdd_EditSongSongName_TextBox":
                case "SongAdd_EditSongVolume_TextBox":
                case "SongAdd_EditSongPlayCount_TextBox":
                    if (SongAdd_Save_Button.Text == "取消加入" && Global.SongAddMultiEdit) MultiEdit = true;
                    i = 1;
                    break;
                case "SingerMgr_EditSingerName_TextBox":
                    i = 2;
                    break;
                case "Cashbox_EditSongSinger_TextBox":
                case "Cashbox_EditSongSongName_TextBox":
                    #if DEBUG
                    if (Cashbox_EditMode_CheckBox.Checked && Global.CashboxMultiEdit) MultiEdit = true;
                    #endif
                    i = 5;
                    break;
                case "MainCfg_UIScale_TextBox":
                case "MainCfg_PlayerDefaultVolume_TextBox":
                    i = 6;
                    break;
                default:
                    i = 4;
                    break;
            }

            if (string.IsNullOrEmpty(((TextBox)sender).Text))
            {
                if (!MultiEdit)
                {
                    Tooltip_Label[i].Text = "此項目的值不能為空白!";
                    e.Cancel = true;
                }
            }
            else
            {
                ((TextBox)sender).Text = Regex.Replace(((TextBox)sender).Text, @"^\s*|\s*$", ""); //去除頭尾空白

                if (Tooltip_Label[i].Text == "此項目的值不能為空白!") Tooltip_Label[i].Text = "";
                Regex r = new Regex(@"[\\/:*?<>|" + '"' + "]");
                if (r.IsMatch(((TextBox)sender).Text))
                {
                    e.Cancel = true;
                    Tooltip_Label[i].Text = "此項目的值含有非法字元!";
                }
                else
                {
                    if (Tooltip_Label[i].Text == "此項目的值含有非法字元!") Tooltip_Label[i].Text = "";
                }

                switch (((TextBox)sender).Name)
                {
                    case "SongQuery_EditSongVolume_TextBox":
                    case "SongAdd_DefaultSongVolume_TextBox":
                    case "SongMaintenance_VolumeChange_TextBox":
                    case "SongAdd_EditSongVolume_TextBox":
                    case "MainCfg_PlayerDefaultVolume_TextBox":
                        if (int.Parse(((TextBox)sender).Text) > 100)
                        {
                            Tooltip_Label[i].Text = "此項目只能輸入 0 ~ 100 的值!";
                            e.Cancel = true;
                        }
                        else
                        {
                            Tooltip_Label[i].Text = "";
                        }
                        break;
                    case "SongMaintenance_ReplayGain_TextBox":
                        // 基準音量, shared with the 音量正規化 tab: 0 would turn every song down to the lowest volume.
                        if (int.Parse(((TextBox)sender).Text) > NormVol_BaseVolMax || int.Parse(((TextBox)sender).Text) < NormVol_BaseVolMin)
                        {
                            Tooltip_Label[i].Text = "此項目只能輸入 1 ~ 100 的值!";
                            e.Cancel = true;
                        }
                        else
                        {
                            Tooltip_Label[i].Text = "";
                        }
                        break;
                    case "MainCfg_UIScale_TextBox":
                        if (int.Parse(((TextBox)sender).Text) > 200 || int.Parse(((TextBox)sender).Text) < 50)
                        {
                            Tooltip_Label[i].Text = "此項目只能輸入 50 ~ 200 的值!";
                            e.Cancel = true;
                        }
                        else
                        {
                            Tooltip_Label[i].Text = "";
                        }
                        break;
                }

                switch (((TextBox)sender).Name)
                {
                    case "SongQuery_EditSongVolume_TextBox":
                    case "SongQuery_EditSongPlayCount_TextBox":
                    case "SongAdd_DefaultSongVolume_TextBox":
                    case "SongMaintenance_VolumeChange_TextBox":
                    case "SongMaintenance_ReplayGain_TextBox":
                    case "SongAdd_EditSongVolume_TextBox":
                    case "SongAdd_EditSongPlayCount_TextBox":
                    case "MainCfg_UIScale_TextBox":
                    case "MainCfg_PlayerDefaultVolume_TextBox":
                        if (int.Parse(((TextBox)sender).Text) > 0)
                        {
                            ((TextBox)sender).Text = ((TextBox)sender).Text.TrimStart('0');
                        }
                        else if (int.Parse(((TextBox)sender).Text) == 0)
                        {
                            ((TextBox)sender).Text = "0";
                        }
                        break;
                }
            }
        }

        private void Common_HasInvalidChar_TextBox_Validating(object sender, CancelEventArgs e)
        {
            Regex r = new Regex(@"[\\/:*?<>|" + '"' + "]");
            if (r.IsMatch(((TextBox)sender).Text))
            {
                e.Cancel = true;
                switch (((TextBox)sender).Name)
                {
                    case "SongAdd_SpecialStr_TextBox":
                        SongAdd_Tooltip_Label.Text = "此項目的值含有非法字元!";
                        break;
                    case "SingerMgr_SingerAddName_TextBox":
                        SingerMgr_Tooltip_Label.Text = "此項目的值含有非法字元!";
                        break;
                    case "SongMgrCfg_SongType_TextBox":
                    case "SongMgrCfg_SingerGroup_TextBox":
                        SongMgrCfg_Tooltip_Label.Text = "此項目的值含有非法字元!";
                        break;
                }
            }
            else
            {
                switch (((TextBox)sender).Name)
                {
                    case "SongAdd_SpecialStr_TextBox":
                        if (SongAdd_Tooltip_Label.Text == "此項目的值含有非法字元!") SongAdd_Tooltip_Label.Text = "";
                        break;
                    case "SingerMgr_SingerAddName_TextBox":
                        if (SingerMgr_Tooltip_Label.Text == "此項目的值含有非法字元!") SingerMgr_Tooltip_Label.Text = "";
                        break;
                    case "SongMgrCfg_SongType_TextBox":
                    case "SongMgrCfg_SingerGroup_TextBox":
                        if (SongMgrCfg_Tooltip_Label.Text == "此項目的值含有非法字元!") SongMgrCfg_Tooltip_Label.Text = "";
                        break;
                }
            }
        }

        #endregion

        #region --- Common ListBox 記錄複製 ---

        private void Common_ListBox_DoubleClick(object sender, EventArgs e)
        {
            string str = "";
            ListBox lbox = ((ListBox)sender);

            if (lbox.Items.Count > 0)
            {
                DataTable dt = (DataTable)lbox.DataSource;
                foreach (DataRow row in dt.Rows)
                {
                    str += row["Display"] + Environment.NewLine;
                }
                
                try
                {
                    Clipboard.SetData(DataFormats.UnicodeText, str);
                }
                catch
                {
                    // 剪貼簿被別的程式占用
                    Global.SongLog.Add("【複製到剪貼簿】無法完成複製到剪貼簿,因剪貼簿已被占用。");
                }
            }
        }

        #endregion

        #region --- Common 介面鎖定切換 ---

        private void Common_SwitchDBVerErrorUI(bool status)
        {
            SongQuery_TabControl.Enabled = status;
            SongQuery_QueryFilter_GroupBox.Enabled = status;
            SongQuery_Statistics_GroupBox.Enabled = status;
            SongQuery_DataGridView.Enabled = status;
            SongQuery_Edit_GroupBox.Enabled = status;
            SongAdd_DefaultSongInfo_GroupBox.Enabled = status;
            SongAdd_SpecialStr_GroupBox.Enabled = status;
            SongAdd_SongAddCfg_GroupBox.Enabled = status;
            SongAdd_Save_Button.Enabled = status;
            SongAdd_DataGridView.Enabled = status;
            SongAdd_DragDrop_Label.Enabled = status;
            SongAdd_Edit_GroupBox.Enabled = status;
            SongMgrCfg_UpdateStructure_Button.Enabled = status;
            SongMaintenance_SpellCorrect_GroupBox.Enabled = status;
            SongMaintenance_CodeConv_GroupBox.Enabled = (Global.CrazyktvDatabaseMaxDigitCode) ? status : true;
            SongMaintenance_TrackExchange_GroupBox.Enabled = status;
            SongMaintenance_VolumeChange_GroupBox.Enabled = status;
            SongMaintenance_TabControl.Enabled = status;
            SongMaintenance_PlayCount_GroupBox.Enabled = status;
            SongMaintenance_SongPathChange_GroupBox.Enabled = status;
            SongMaintenance_Save_Button.Enabled = status;
            SingerMgr_Query_GroupBox.Enabled = status;
            SingerMgr_OtherQuery_GroupBox.Enabled = status;
            SingerMgr_Statistics_GroupBox.Enabled = status;
            SingerMgr_SingerAdd_GroupBox.Enabled = status;
            SingerMgr_Manager_GroupBox.Enabled = status;
            SingerMgr_DataGridView.Enabled = status;
            SingerMgr_Edit_GroupBox.Enabled = status;
            Cashbox_TabControl.Enabled = status;
            Cashbox_QueryFilter_GroupBox.Enabled = status;
            Cashbox_UpdDate_GroupBox.Enabled = status;
            Cashbox_Maintenance_GroupBox.Enabled = status;
            Cashbox_DataGridView.Enabled = status;
            Cashbox_Edit_GroupBox.Enabled = status;
            MainCfg_GroupBox.Enabled = status;
        }
        
        // 背景工作的執行者; Common_SwitchSetUI(false) 鎖定介面期間 Jobs.IsBusy 為 true (加歌、歌庫維護等會寫入資料庫)
        private BackgroundJobRunner jobs;
        private BackgroundJobRunner Jobs => jobs ??= new BackgroundJobRunner(
            locked => Common_SwitchSetUI(!locked),
            action => { if (!IsDisposed && IsHandleCreated) BeginInvoke(action); });

        private void Common_SwitchSetUI(bool status)
        {
            if (!status) Jobs.SetBusy(true);

            if (!status)
            {
                SongLog_ListBox.DataSource = null;
                SongLog_ListBox.Items.Clear();

                SongAddResult_DuplicateSong_ListBox.DataSource = null;
                SongAddResult_DuplicateSong_ListBox.Items.Clear();

                SongAddResult_FailureSong_ListBox.DataSource = null;
                SongAddResult_FailureSong_ListBox.Items.Clear();
            }

            SongQuery_TabControl.Enabled = status;
            SongQuery_QueryFilter_GroupBox.Enabled = status;
            SongQuery_Statistics_GroupBox.Enabled = status;
            SongQuery_DataGridView.Enabled = status;
            SongQuery_Edit_GroupBox.Enabled = status;
            SongAdd_DefaultSongInfo_GroupBox.Enabled = status;
            SongAdd_SpecialStr_GroupBox.Enabled = status;
            SongAdd_SongAddCfg_GroupBox.Enabled = status;
            SongAdd_Save_Button.Enabled = status;
            SongAdd_DataGridView.Enabled = status;
            SongAdd_DragDrop_Label.Enabled = status;
            SongAdd_Edit_GroupBox.Enabled = status;
            SongMgrCfg_General_GroupBox.Enabled = status;
            SongMgrCfg_SongID_GroupBox.Enabled = status;
            SongMgrCfg_TabControl.Enabled = status;
            SongMgrCfg_UpdateStructure_Button.Enabled = status;
            SongMgrCfg_Save_Button.Enabled = status;
            SongMaintenance_SpellCorrect_GroupBox.Enabled = status;
            SongMaintenance_CodeConv_GroupBox.Enabled = status;
            SongMaintenance_TrackExchange_GroupBox.Enabled = status;
            SongMaintenance_VolumeChange_GroupBox.Enabled = status;
            SongMaintenance_TabControl.Enabled = status;
            SongMaintenance_PlayCount_GroupBox.Enabled = status;
            SongMaintenance_SongPathChange_GroupBox.Enabled = status;
            SongMaintenance_Save_Button.Enabled = status;
            SingerMgr_Query_GroupBox.Enabled = status;
            SingerMgr_OtherQuery_GroupBox.Enabled = status;
            SingerMgr_Statistics_GroupBox.Enabled = status;
            SingerMgr_SingerAdd_GroupBox.Enabled = status;
            SingerMgr_Manager_GroupBox.Enabled = status;
            SingerMgr_DataGridView.Enabled = status;
            SingerMgr_Edit_GroupBox.Enabled = status;
            Cashbox_TabControl.Enabled = status;
            Cashbox_QueryFilter_GroupBox.Enabled = status;
            Cashbox_UpdDate_GroupBox.Enabled = status;
            Cashbox_Maintenance_GroupBox.Enabled = status;
            Cashbox_DataGridView.Enabled = status;
            Cashbox_Edit_GroupBox.Enabled = status;
            MainCfg_GroupBox.Enabled = status;

            if (Global.SongLog.Count > 0)
            {
                if (status)
                {
                    SongLog_ListBox.DataSource = Global.SongLog.Table;
                    SongLog_ListBox.DisplayMember = "Display";
                    SongLog_ListBox.ValueMember = "Value";

                    if (MainTabControl.TabPages.IndexOf(SongLog_TabPage) < 0)
                    {
                        MainCfg_HideSongLogTab_CheckBox.Checked = false;
                    }
                }
                SongLog_TabPage.Text = "操作記錄 (" + Global.SongLog.Count + ")";
            }
            else
            {
                SongLog_TabPage.Text = "操作記錄";
            }

            if (Global.DuplicateSongLog.Count > 0)
            {
                if (status)
                {
                    SongAddResult_DuplicateSong_ListBox.DataSource = Global.DuplicateSongLog.Table;
                    SongAddResult_DuplicateSong_ListBox.DisplayMember = "Display";
                    SongAddResult_DuplicateSong_ListBox.ValueMember = "Value";
                }
            }

            if (Global.FailureSongLog.Count > 0)
            {
                if (status)
                {
                    SongAddResult_FailureSong_ListBox.DataSource = Global.FailureSongLog.Table;
                    SongAddResult_FailureSong_ListBox.DisplayMember = "Display";
                    SongAddResult_FailureSong_ListBox.ValueMember = "Value";
                }
            }

            if (Global.DuplicateSongLog.Count > 0 | Global.FailureSongLog.Count > 0)
            {
                if (status)
                {
                    if (MainTabControl.TabPages.IndexOf(SongAddResult_TabPage) < 0)
                    {
                        MainCfg_HideSongAddResultTab_CheckBox.Checked = false;
                    }
                }
            }

            if (status) Jobs.SetBusy(false);
        }

        #endregion

        #region --- Common 初始化歌曲資料 ---

        private void Common_InitializeSongData(bool WaitDatabaseUpdate, bool InitPhonetics, bool InitCashbox, bool InitSpecialStr, bool InitSingerGroup, bool InitCashboxHaveSong)
        {
            if (File.Exists(Global.CrazyktvSongMgrDatabaseFile) && !Global.SongMgrDatabaseError)
            {
                Global.InitializeSongData = false;

                this.BeginInvoke((Action)delegate()
                {
                    SongQuery_QueryStatus_Label.Text = "正在等待資料初始化完成,請稍待...";
                    SongAdd_Tooltip_Label.Text = SongQuery_QueryStatus_Label.Text;
                    SongMgrCfg_Tooltip_Label.Text = SongQuery_QueryStatus_Label.Text;
                });

                var tasks = new List<Task>();

                if (WaitDatabaseUpdate)
                {
                    SpinWait.SpinUntil(() => Global.DatabaseUpdateFinished == true);
                }

                if (InitPhonetics)
                {
                    tasks.Add(Task.Factory.StartNew(() =>
                    {
                        Global.PhoneticsWordList = new List<string>();
                        Global.PhoneticsSpellList = new List<string>();
                        Global.PhoneticsStrokesList = new List<string>();
                        Global.PhoneticsPenStyleList = new List<string>();

                        string SongPhoneticsQuerySqlStr = "select * from ktv_Phonetics";

                        using (DataTable PhoneticsDT = Db.GetDataTable(Global.CrazyktvSongMgrDatabaseFile, SongPhoneticsQuerySqlStr, ""))
                        {
                            var query = from row in PhoneticsDT.AsEnumerable()
                                        where Convert.ToInt32(row["SortIdx"]) < 2
                                        select row;

                            foreach (DataRow row in query)
                            {
                                Global.PhoneticsWordList.Add(row["Word"].ToString());
                                Global.PhoneticsSpellList.Add((row["Spell"].ToString()).Substring(0, 1));
                                Global.PhoneticsStrokesList.Add(row["Strokes"].ToString());
                                Global.PhoneticsPenStyleList.Add((row["PenStyle"].ToString()).Substring(0, 1));
                            }
                        }
                    }));
                }

                if (InitCashbox)
                {
                    tasks.Add(Task.Factory.StartNew(() =>
                    {
                        Global.CashboxSongDataFullList = new List<string>();
                        Global.CashboxSongDataLangList = new List<string>();
                        Global.CashboxSongDataLowCaseList = new List<string>();
                        Global.CashboxSongDataFuzzyList = new List<string>();
                        Global.CashboxFullMatchSongList = new List<string>();
                        Global.CashboxFullAnalysisSongList = new List<string>();

                        string SongQuerySqlStr = "select Song_Lang, Song_Singer, Song_SongName from ktv_Cashbox order by Song_Lang";
                        using (DataTable dt = Db.GetDataTable(Global.CrazyktvSongMgrDatabaseFile, SongQuerySqlStr, ""))
                        {
                            foreach (DataRow row in dt.Rows)
                            {
                                string SongLang = row["Song_Lang"].ToString();
                                string SongSinger = row["Song_Singer"].ToString().ToLower();
                                string SongSongName = row["Song_SongName"].ToString().ToLower();
                                Global.CashboxSongDataFullList.Add(SongLang + "|" + SongSinger + "|" + SongSongName);
                                Global.CashboxSongDataLangList.Add(SongLang);
                                Global.CashboxSongDataLowCaseList.Add(SongSinger + "|" + SongSongName);
                            }

                            Regex HasWideChar = new Regex("[\x21-\x7E\xFF01-\xFF5E]");
                            Dictionary<string, int> lowCaseLookup = new Dictionary<string, int>();
                            for (int i = 0; i < Global.CashboxSongDataLowCaseList.Count; i++)
                            {
                                string key = Global.CashboxSongDataLowCaseList[i];
                                if (!lowCaseLookup.ContainsKey(key)) lowCaseLookup.Add(key, i);
                            }

                            for (int idx = 0; idx < Global.CashboxSongDataLowCaseList.Count; idx++)
                            {
                                string SongData = Global.CashboxSongDataLowCaseList[idx];
                                string SongLang = Global.CashboxSongDataLangList[idx];
                                
                                string[] parts = SongData.Split('|');
                                string SongSingerFuzzyStr = Regex.Replace(parts[0], @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
                                string SongSongNameFuzzyStr = Regex.Replace(parts[1], @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
                                if (HasWideChar.IsMatch(SongSongNameFuzzyStr)) SongSongNameFuzzyStr = CommonFunc.ConvToNarrow(SongSongNameFuzzyStr);

                                string FuzzyStr = SongSingerFuzzyStr + "|" + SongSongNameFuzzyStr;

                                MatchCollection BracketMatches = Regex.Matches(parts[1], @"[\{\(\[｛（［【].+?[】］）｝\]\)\}]", RegexOptions.IgnoreCase);
                                if (BracketMatches.Count > 0)
                                {
                                    string nameWithoutBrackets = Regex.Replace(parts[1], @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?", "");
                                    string lookupKey = parts[0] + "|" + nameWithoutBrackets;
                                    if (lowCaseLookup.TryGetValue(lookupKey, out int matchedIdx))
                                    {
                                        if (Global.CashboxSongDataLangList[matchedIdx] == SongLang)
                                        {
                                            Global.CashboxFullMatchSongList.Add(SongLang + "|" + Regex.Replace(SongData, @"\s", ""));
                                            Global.CashboxFullMatchSongList.Add(SongLang + "|" + Regex.Replace(Global.CashboxSongDataLowCaseList[matchedIdx], @"\s", ""));
                                            FuzzyStr = SongSingerFuzzyStr + "|" + Regex.Replace(parts[1], @"\s", "");
                                            Global.CashboxFullAnalysisSongList.Add(Regex.Replace(SongData, @"\s", ""));
                                            Global.CashboxFullAnalysisSongList.Add(Regex.Replace(Global.CashboxSongDataLowCaseList[matchedIdx], @"\s", ""));
                                        }
                                    }
                                }
                                Global.CashboxSongDataFuzzyList.Add(FuzzyStr);
                            }
                        }
                    }));
                }

                if (InitSpecialStr)
                {
                    tasks.Add(Task.Factory.StartNew(() =>
                    {
                        string SongQuerySqlStr = "select * from ktv_SongMgr where Config_Type = 'SpecialStr' order by Config_Value";
                        using (DataTable dt = Db.GetDataTable(Global.CrazyktvSongMgrDatabaseFile, SongQuerySqlStr, ""))
                        {
                            HashSet<string> specialStrLowCaseSet = new HashSet<string>(Global.SongAddSpecialStr.ToLower().Split('|'), StringComparer.OrdinalIgnoreCase);
                            string SongAddSpecialStr = "";

                            foreach (DataRow row in dt.AsEnumerable())
                            {
                                string val = row["Config_Value"].ToString();
                                if (!specialStrLowCaseSet.Contains(val))
                                {
                                    SongAddSpecialStr += val + "|";
                                }
                            }
                            Global.SongAddSpecialStr = (Global.SongAddSpecialStr == "") ? SongAddSpecialStr : SongAddSpecialStr + Global.SongAddSpecialStr;
                            Global.SongAddSpecialStr = Regex.Replace(Global.SongAddSpecialStr, @"\|$", "");
                        }
                    }));
                }

                if (InitSingerGroup)
                {
                    tasks.Add(Task.Factory.StartNew(() =>
                    {
                        Global.SingerGroupList = new List<string>();
                        Global.GroupSingerIdList = new List<int>();
                        Global.GroupSingerLowCaseList = new List<string>();
                        Dictionary<string, int> groupSingerLookup = new Dictionary<string, int>();

                        if (Global.SongMgrSingerGroup != "")
                        {
                            string[] singerGroups = Regex.Split(Global.SongMgrSingerGroup, @"\|", RegexOptions.IgnoreCase);
                            foreach (string SingerGroup in singerGroups)
                            {
                                int currentGroupIdx = Global.SingerGroupList.Count;
                                Global.SingerGroupList.Add(SingerGroup);

                                string[] Singers = SingerGroup.Split(',');
                                foreach (string singer in Singers)
                                {
                                    string lowSinger = singer.ToLower();
                                    if (!string.IsNullOrEmpty(lowSinger) && !groupSingerLookup.ContainsKey(lowSinger))
                                    {
                                        groupSingerLookup.Add(lowSinger, currentGroupIdx);
                                        Global.GroupSingerIdList.Add(currentGroupIdx);
                                        Global.GroupSingerLowCaseList.Add(lowSinger);
                                    }
                                }
                            }
                        }

                        string SongQuerySqlStr = "select * from ktv_SongMgr where Config_Type = 'SingerGroup' order by Config_Value";
                        using (DataTable dt = Db.GetDataTable(Global.CrazyktvSongMgrDatabaseFile, SongQuerySqlStr, ""))
                        {
                            foreach (DataRow row in dt.AsEnumerable())
                            {
                                string SingerGroup = row["Config_Value"].ToString();
                                string[] Singers = SingerGroup.Split(',');

                                bool AddSingerGroup = true;
                                int AppendIndex = -1;
                                foreach (string singer in Singers)
                                {
                                    string lowSinger = singer.ToLower();
                                    if (!string.IsNullOrEmpty(lowSinger) && groupSingerLookup.TryGetValue(lowSinger, out int existingIndex))
                                    {
                                        AddSingerGroup = false;
                                        AppendIndex = existingIndex;
                                        break;
                                    }
                                }

                                if (AddSingerGroup)
                                {
                                    int currentGroupIdx = Global.SingerGroupList.Count;
                                    Global.SingerGroupList.Add(SingerGroup);

                                    foreach (string singer in Singers)
                                    {
                                        string lowSinger = singer.ToLower();
                                        if (!string.IsNullOrEmpty(lowSinger) && !groupSingerLookup.ContainsKey(lowSinger))
                                        {
                                            groupSingerLookup.Add(lowSinger, currentGroupIdx);
                                            Global.GroupSingerIdList.Add(currentGroupIdx);
                                            Global.GroupSingerLowCaseList.Add(lowSinger);
                                        }
                                    }
                                }
                                else
                                {
                                    foreach (string singer in Singers)
                                    {
                                        string lowSinger = singer.ToLower();
                                        if (!string.IsNullOrEmpty(lowSinger) && !groupSingerLookup.ContainsKey(lowSinger))
                                        {
                                            string currentGroup = Global.SingerGroupList[AppendIndex];
                                            if (!currentGroup.ToLower().Split(',').Contains(lowSinger))
                                            {
                                                Global.SingerGroupList[AppendIndex] += "," + singer;
                                                groupSingerLookup.Add(lowSinger, AppendIndex);
                                                Global.GroupSingerIdList.Add(AppendIndex);
                                                Global.GroupSingerLowCaseList.Add(lowSinger);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }));
                }

                if (InitCashboxHaveSong)
                {
                    tasks.Add(Task.Factory.StartNew(() =>
                    {
                        Global.CashboxHaveSongList = new List<string>();
                        string CashboxLogFile = Application.StartupPath + @"\SongMgr\CashboxLog.txt";
                        if (File.Exists(CashboxLogFile))
                        {
                            using (StreamReader sr = new StreamReader(Application.StartupPath + @"\SongMgr\CashboxLog.txt", Encoding.UTF8))
                            {
                                while (!sr.EndOfStream)
                                {
                                    Global.CashboxHaveSongList.Add(sr.ReadLine());
                                }
                            }
                        }
                    }));
                }

                bool TaskFinished = false;
                Task.Factory.ContinueWhenAll(tasks.ToArray(), EndTask =>
                {
                    TaskFinished = true;
                });
                SpinWait.SpinUntil(() => TaskFinished == true);
                GC.Collect();
                Global.InitializeSongData = true;
                this.BeginInvoke((Action)delegate()
                {
                    // 歌庫無法使用時不顯示完成訊息, 改顯示錯誤原因
                    SongQuery_QueryStatus_Label.Text = (Global.CrazyktvDatabaseStatus) ? "資料初始化已完成。" : "";
                    SongAdd_Tooltip_Label.Text = SongQuery_QueryStatus_Label.Text;
                    SongMgrCfg_Tooltip_Label.Text = SongQuery_QueryStatus_Label.Text;
                    Common_SwitchDBVerErrorUI(Global.SongMgrDBVerErrorUIStatus);
                    if (!Global.CrazyktvDatabaseStatus) MainTabControl_SelectedIndexChanged(new TabControl(), new EventArgs());
                });
            }
        }

        #endregion

        #region --- Common 取得歌曲統計資料 ---

        private void Common_GetSongStatisticsTask()
        {
            if (Global.CrazyktvDatabaseStatus)
            {
                List<int> SongLangCount = new List<int>();

                Label[] SongQuery_Statistics_Label =
                {
                    SongQuery_Statistics2_Label,
                    SongQuery_Statistics3_Label,
                    SongQuery_Statistics4_Label,
                    SongQuery_Statistics5_Label,
                    SongQuery_Statistics6_Label,
                    SongQuery_Statistics7_Label,
                    SongQuery_Statistics8_Label,
                    SongQuery_Statistics9_Label,
                    SongQuery_Statistics10_Label,
                    SongQuery_Statistics11_Label
                };

                this.BeginInvoke((Action)delegate()
                {
                    for (int i = 0; i < SongQuery_Statistics_Label.Count<Label>(); i++)
                    {
                        SongQuery_Statistics_Label[i].Text = Global.CrazyktvSongLangList[i] + ":";
                    }
                });

                Label[] SongQuery_StatisticsValue_Label =
                {
                    SongQuery_Statistics2Value_Label,
                    SongQuery_Statistics3Value_Label,
                    SongQuery_Statistics4Value_Label,
                    SongQuery_Statistics5Value_Label,
                    SongQuery_Statistics6Value_Label,
                    SongQuery_Statistics7Value_Label,
                    SongQuery_Statistics8Value_Label,
                    SongQuery_Statistics9Value_Label,
                    SongQuery_Statistics10Value_Label,
                    SongQuery_Statistics11Value_Label,
                    SongQuery_Statistics1Value_Label,
                    SongQuery_Statistics12Value_Label
                };

                TextBox[] SongMaintenance_Lang_TextBox =
                {
                    SongMaintenance_Lang1_TextBox,
                    SongMaintenance_Lang2_TextBox,
                    SongMaintenance_Lang3_TextBox,
                    SongMaintenance_Lang4_TextBox,
                    SongMaintenance_Lang5_TextBox,
                    SongMaintenance_Lang6_TextBox,
                    SongMaintenance_Lang7_TextBox,
                    SongMaintenance_Lang8_TextBox,
                    SongMaintenance_Lang9_TextBox,
                    SongMaintenance_Lang10_TextBox
                };

                string SongQuerySqlStr = "select Song_Lang from ktv_Song";
                using (DataTable SongStatisticsDT = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongQuerySqlStr, ""))
                {
                    SongLangCount = CommonFunc.GetSongLangCount(SongStatisticsDT);
                    this.BeginInvoke((Action)delegate()
                    {
                        for (int i = 0; i < SongLangCount.Count; i++)
                        {
                            SongQuery_StatisticsValue_Label[i].Text = SongLangCount[i].ToString() + " 首";
                            if (i < 10)
                            {
                                SongMaintenance_Lang_TextBox[i].Enabled = (SongLangCount[i] > 0) ? false : true;
                            }
                        }
                        SongLangCount.Clear();
                    });
                }

                if (!Global.MainCfgAutoSongFileCount)
                {
                    this.BeginInvoke((Action)delegate()
                    {
                        SongQuery_Statistics12Value_Label.Text = SongFileCountClickText;
                    });
                }
                else
                {
                    Common_GetSongFileCountTask();
                }
            }
        }

        private const string SongFileCountClickText = "點此統計";
        private int SongFileCountRunning = 0;

        /// <summary>統計歌庫裡實際存在的歌曲檔案數,顯示在「歌庫檔案」。</summary>
        private void Common_GetSongFileCountTask()
        {
            if (!Global.CrazyktvDatabaseStatus) return;
            if (Interlocked.Exchange(ref SongFileCountRunning, 1) == 1) return;

            string ResultText = SongFileCountClickText;
            this.BeginInvoke((Action)delegate()
            {
                SongFileCount_StartAnimation();
            });

            try
            {
                string SongQuerySqlStr = "select Song_Path, Song_FileName from ktv_Song";
                using (DataTable SongFileDT = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongQuerySqlStr, ""))
                {
                    ResultText = CommonFunc.GetSongFileCount(SongFileDT).ToString() + " 個";
                }
            }
            finally
            {
                this.BeginInvoke((Action)delegate()
                {
                    SongFileCount_StopAnimation(ResultText);
                });
                Interlocked.Exchange(ref SongFileCountRunning, 0);
            }
        }

        // 「統計中」動畫: 三個圓點輪流亮起,表示仍在處理中
        private static readonly string[] SongFileCountAnimFrames = { "統計中 ●○○", "統計中 ○●○", "統計中 ○○●" };
        private System.Windows.Forms.Timer SongFileCountAnimTimer;
        private int SongFileCountAnimFrame = 0;

        private void SongFileCount_StartAnimation()
        {
            if (SongFileCountAnimTimer == null)
            {
                SongFileCountAnimTimer = new System.Windows.Forms.Timer() { Interval = 300 };
                SongFileCountAnimTimer.Tick += (s, e) =>
                {
                    SongFileCountAnimFrame = (SongFileCountAnimFrame + 1) % SongFileCountAnimFrames.Length;
                    SongQuery_Statistics12Value_Label.Text = SongFileCountAnimFrames[SongFileCountAnimFrame];
                };
            }
            SongFileCountAnimFrame = 0;
            SongQuery_Statistics12Value_Label.Text = SongFileCountAnimFrames[0];
            SongFileCountAnimTimer.Start();
        }

        private void SongFileCount_StopAnimation(string ResultText)
        {
            if (SongFileCountAnimTimer != null) SongFileCountAnimTimer.Stop();
            SongQuery_Statistics12Value_Label.Text = ResultText;
        }

        private void SongQuery_StatisticsSongFile_Label_Click(object sender, EventArgs e)
        {
            if (!Global.CrazyktvDatabaseStatus) return;
            Task.Factory.StartNew(() => Common_GetSongFileCountTask());
        }

        #endregion

        #region --- Common 取得歌手統計資料 ---

        private void Common_GetSingerStatisticsTask()
        {
            if (Global.CrazyktvDatabaseStatus)
            {
                SingerMgr.CreateSongDataTable();
                List<int> SingerTypeCount = new List<int>();
                List<string> SingerTypeList = new List<string>();

                foreach (string str in Global.CrazyktvSingerTypeList)
                {
                    if (str != "未使用")
                    {
                        SingerTypeList.Add(str);
                    }
                }

                Label[] SingerMgr_Statistics_Label =
                {
                    SingerMgr_Statistics2_Label,
                    SingerMgr_Statistics3_Label,
                    SingerMgr_Statistics4_Label,
                    SingerMgr_Statistics5_Label,
                    SingerMgr_Statistics6_Label,
                    SingerMgr_Statistics7_Label,
                    SingerMgr_Statistics8_Label,
                    SingerMgr_Statistics9_Label,
                    SingerMgr_Statistics10_Label
                };

                this.BeginInvoke((Action)delegate()
                {
                    for (int i = 0; i < SingerMgr_Statistics_Label.Count<Label>(); i++)
                    {
                        SingerMgr_Statistics_Label[i].Text = SingerTypeList[i] + ":";
                    }
                    SingerTypeList.Clear();
                });

                Label[] SingerMgr_StatisticsValue_Label =
                {
                    SingerMgr_Statistics2Value_Label,
                    SingerMgr_Statistics3Value_Label,
                    SingerMgr_Statistics4Value_Label,
                    SingerMgr_Statistics5Value_Label,
                    SingerMgr_Statistics6Value_Label,
                    SingerMgr_Statistics7Value_Label,
                    SingerMgr_Statistics8Value_Label,
                    SingerMgr_Statistics9Value_Label,
                    SingerMgr_Statistics10Value_Label,
                    SingerMgr_Statistics1Value_Label
                };

                var task = Task<List<int>>.Factory.StartNew(CommonFunc.GetSingerTypeCount);

                SingerTypeCount = task.Result;
                this.BeginInvoke((Action)delegate()
                {
                    for (int i = 0; i < SingerTypeCount.Count; i++)
                    {
                        SingerMgr_StatisticsValue_Label[i].Text = SingerTypeCount[i].ToString() + " 位";
                    }
                    SingerTypeCount.Clear();
                    SingerMgr.DisposeSongDataTable();
                });
            }
        }

        #endregion

        #region --- Common 檢查資料庫語系資料 ---

        private void Common_CheckSongLang()
        {
            if (Global.CrazyktvDatabaseStatus)
            {
                bool UpdateLang = false;

                List<string> LangNamelist = new List<string>();
                List<string> LangKeyWordlist = new List<string>();

                string SongQuerySqlStr = "select Langauage_Id, Langauage_Name, Langauage_KeyWord from ktv_Langauage";
                using (DataTable dt = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongQuerySqlStr, ""))
                {
                    if (dt.Rows.Count > 0)
                    {
                        foreach (DataRow row in dt.AsEnumerable())
                        {
                            int i = Convert.ToInt32(row["Langauage_Id"]);
                            if (i < 10)
                            {
                                if (row["Langauage_Name"].ToString() != Global.CrazyktvSongLangList[i]) UpdateLang = true;
                                LangNamelist.Add(row["Langauage_Name"].ToString());

                                if (row["Langauage_KeyWord"].ToString() == "")
                                {
                                    UpdateLang = true;
                                    LangKeyWordlist.Add(Global.CrazyktvSongLangKeyWordList[i]);
                                }
                                else
                                {
                                    if (row["Langauage_KeyWord"].ToString() != Global.CrazyktvSongLangKeyWordList[i]) UpdateLang = true;
                                    LangKeyWordlist.Add(row["Langauage_KeyWord"].ToString());
                                }
                            }
                        }

                        if (UpdateLang)
                        {
                            Global.CrazyktvSongLangList = LangNamelist;
                            Global.CrazyktvSongLangKeyWordList = LangKeyWordlist;
                            Global.TotalList = new List<int>() { 0, 0, 0, 0 };

                            SongMgrSettings.Save("CrazyktvSongLangStr", "CrazyktvSongLangKeyWord");

                            var tasks = new List<Task>()
                            {
                                Task.Factory.StartNew(() => SongMaintenance_SongLangUpdateTask())
                            };

                            Task.Factory.ContinueWhenAll(tasks.ToArray(), EndTask =>
                            {
                                this.BeginInvoke((Action)delegate()
                                {
                                    Common_RefreshSongLang();
                                });
                            });
                        }
                    }
                }
            }
        }

        #endregion

        #region --- Common 更新語系相關控件 ---

        private void Common_RefreshSongLang()
        {
            string SongLangStr = "";
            int SelectedValue = 1;
            int SelectedRowsCount;

            SongQuery_QueryFilter_ComboBox.DataSource = SongQuery.GetSongQueryFilterList(Global.CrazyktvSongLangList);
            SongQuery_QueryFilter_ComboBox.DisplayMember = "Display";
            SongQuery_QueryFilter_ComboBox.ValueMember = "Value";
            SongQuery_QueryFilter_ComboBox.SelectedValue = SelectedValue;

            SongLangStr = ((DataRowView)SongAdd_DefaultSongLang_ComboBox.SelectedItem)[0].ToString();
            SelectedValue = 1;

            SongAdd_DefaultSongLang_ComboBox.DataSource = SongAdd.GetDefaultSongInfo("DefaultSongLang", false, false);
            SongAdd_DefaultSongLang_ComboBox.DisplayMember = "Display";
            SongAdd_DefaultSongLang_ComboBox.ValueMember = "Value";

            var langquery = from row in ((DataTable)SongAdd_DefaultSongLang_ComboBox.DataSource).AsEnumerable()
                            where row.Field<string>("Display").Equals(SongLangStr)
                            select row;

            if (langquery.Count<DataRow>() > 0)
            {
                foreach (DataRow row in langquery)
                {
                    SelectedValue = Convert.ToInt32(row["Value"]);
                    break;
                }
            }
            SongAdd_DefaultSongLang_ComboBox.SelectedValue = SelectedValue;

            if (SongQuery_EditMode_CheckBox.Checked)
            {
                SongLangStr = ((DataRowView)SongQuery_EditSongLang_ComboBox.SelectedItem)[0].ToString();
                SelectedValue = 1;
                SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    SongQuery_EditSongLang_ComboBox.DataSource = SongQuery.GetEditSongLangList(true);
                    SongQuery_EditSongLang_ComboBox.DisplayMember = "Display";
                    SongQuery_EditSongLang_ComboBox.ValueMember = "Value";
                }
                else if (SelectedRowsCount == 1)
                {
                    SongQuery_EditSongLang_ComboBox.DataSource = SongQuery.GetEditSongLangList(false);
                    SongQuery_EditSongLang_ComboBox.DisplayMember = "Display";
                    SongQuery_EditSongLang_ComboBox.ValueMember = "Value";
                }

                var query = from row in ((DataTable)SongQuery_EditSongLang_ComboBox.DataSource).AsEnumerable()
                            where row.Field<string>("Display").Equals(SongLangStr)
                            select row;

                if (query.Count<DataRow>() > 0)
                {
                    foreach (DataRow row in query)
                    {
                        SelectedValue = Convert.ToInt32(row["Value"]);
                        break;
                    }
                }
                SongQuery_EditSongLang_ComboBox.SelectedValue = SelectedValue;
            }

            if (SongAdd_Save_Button.Text == "取消加入")
            {
                SongLangStr = ((DataRowView)SongAdd_EditSongLang_ComboBox.SelectedItem)[0].ToString();
                SelectedValue = 1;
                SelectedRowsCount = SongAdd_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    SongAdd_EditSongLang_ComboBox.DataSource = SongAdd.GetEditSongLangList(true);
                    SongAdd_EditSongLang_ComboBox.DisplayMember = "Display";
                    SongAdd_EditSongLang_ComboBox.ValueMember = "Value";
                }
                else if (SelectedRowsCount == 1)
                {
                    SongAdd_EditSongLang_ComboBox.DataSource = SongAdd.GetEditSongLangList(false);
                    SongAdd_EditSongLang_ComboBox.DisplayMember = "Display";
                    SongAdd_EditSongLang_ComboBox.ValueMember = "Value";
                }

                var query = from row in ((DataTable)SongAdd_EditSongLang_ComboBox.DataSource).AsEnumerable()
                            where row.Field<string>("Display").Equals(SongLangStr)
                            select row;

                if (query.Count<DataRow>() > 0)
                {
                    foreach (DataRow row in query)
                    {
                        SelectedValue = Convert.ToInt32(row["Value"]);
                        break;
                    }
                }
                SongAdd_EditSongLang_ComboBox.SelectedValue = SelectedValue;
            }
            SongMgrCfg_SetLangLB();
            SongMaintenance_SetCustomLangControl();
        }

        #endregion

        #region --- Common 更新歌曲類型相關控件 ---

        private void Common_RefreshSongType()
        {
            string SongTypeStr = "";
            int SelectedValue = 1;
            int SelectedRowsCount;

            if (SongQuery_QueryType_ComboBox.SelectedValue.ToString() == "7")
            {
                SongQuery_QueryValue_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SongType", false, false);
                SongQuery_QueryValue_ComboBox.DisplayMember = "Display";
                SongQuery_QueryValue_ComboBox.ValueMember = "Value";
                SongQuery_QueryValue_ComboBox.SelectedValue = SelectedValue;
            }

            SongTypeStr = ((DataRowView)SongAdd_DefaultSongType_ComboBox.SelectedItem)[0].ToString();
            SelectedValue = 1;

            SongAdd_DefaultSongType_ComboBox.DataSource = SongAdd.GetDefaultSongInfo("DefaultSongType", false, false);
            SongAdd_DefaultSongType_ComboBox.DisplayMember = "Display";
            SongAdd_DefaultSongType_ComboBox.ValueMember = "Value";

            var typequery = from row in ((DataTable)SongAdd_DefaultSongType_ComboBox.DataSource).AsEnumerable()
                            where row.Field<string>("Display").Equals(SongTypeStr)
                            select row;

            if (typequery.Count<DataRow>() > 0)
            {
                foreach (DataRow row in typequery)
                {
                    SelectedValue = Convert.ToInt32(row["Value"]);
                    break;
                }
            }
            SongAdd_DefaultSongType_ComboBox.SelectedValue = SelectedValue;

            if (SongQuery_EditMode_CheckBox.Checked)
            {
                SongTypeStr = ((DataRowView)SongQuery_EditSongSongType_ComboBox.SelectedItem)[0].ToString();
                SelectedValue = 1;
                SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    SongQuery_EditSongSongType_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SongType", true, false);
                    SongQuery_EditSongSongType_ComboBox.DisplayMember = "Display";
                    SongQuery_EditSongSongType_ComboBox.ValueMember = "Value";

                    var query = from row in ((DataTable)SongQuery_EditSongSongType_ComboBox.DataSource).AsEnumerable()
                                where row.Field<string>("Display").Equals(SongTypeStr)
                                select row;

                    if (query.Count<DataRow>() > 0)
                    {
                        foreach (DataRow row in query)
                        {
                            SelectedValue = Convert.ToInt32(row["Value"]);
                            break;
                        }
                    }
                    SongQuery_EditSongSongType_ComboBox.SelectedValue = SelectedValue;
                }
                else if (SelectedRowsCount == 1)
                {
                    SongQuery_EditSongSongType_ComboBox.DataSource = SongQuery.GetSongQueryValueList("SongType", false, false);
                    SongQuery_EditSongSongType_ComboBox.DisplayMember = "Display";
                    SongQuery_EditSongSongType_ComboBox.ValueMember = "Value";

                    var query = from row in ((DataTable)SongQuery_EditSongSongType_ComboBox.DataSource).AsEnumerable()
                                where row.Field<string>("Display").Equals(SongTypeStr)
                                select row;

                    if (query.Count<DataRow>() > 0)
                    {
                        foreach (DataRow row in query)
                        {
                            SelectedValue = Convert.ToInt32(row["Value"]);
                            break;
                        }
                    }
                    SongQuery_EditSongSongType_ComboBox.SelectedValue = SelectedValue;
                }
            }

            if (SongAdd_Save_Button.Text == "取消加入")
            {
                SongTypeStr = ((DataRowView)SongAdd_EditSongSongType_ComboBox.SelectedItem)[0].ToString();
                SelectedValue = 1;
                SelectedRowsCount = SongAdd_DataGridView.SelectedRows.Count;

                if (SelectedRowsCount > 1)
                {
                    SongAdd_EditSongSongType_ComboBox.DataSource = SongAdd.GetDefaultSongInfo("DefaultSongType", true, true);
                    SongAdd_EditSongSongType_ComboBox.DisplayMember = "Display";
                    SongAdd_EditSongSongType_ComboBox.ValueMember = "Value";

                    var query = from row in ((DataTable)SongAdd_EditSongSongType_ComboBox.DataSource).AsEnumerable()
                                    where row.Field<string>("Display").Equals(SongTypeStr)
                                    select row;

                    if (query.Count<DataRow>() > 0)
                    {
                        foreach (DataRow row in query)
                        {
                            SelectedValue = Convert.ToInt32(row["Value"]);
                            break;
                        }
                    }
                    SongAdd_EditSongSongType_ComboBox.SelectedValue = SelectedValue;
                }
                else if (SelectedRowsCount == 1)
                {
                    SongAdd_EditSongSongType_ComboBox.DataSource = SongAdd.GetDefaultSongInfo("DefaultSongType", false, true);
                    SongAdd_EditSongSongType_ComboBox.DisplayMember = "Display";
                    SongAdd_EditSongSongType_ComboBox.ValueMember = "Value";

                    var query = from row in ((DataTable)SongAdd_EditSongSongType_ComboBox.DataSource).AsEnumerable()
                                    where row.Field<string>("Display").Equals(SongTypeStr)
                                    select row;

                    if (query.Count<DataRow>() > 0)
                    {
                        foreach (DataRow row in query)
                        {
                            SelectedValue = Convert.ToInt32(row["Value"]);
                            break;
                        }
                    }
                    SongAdd_EditSongSongType_ComboBox.SelectedValue = SelectedValue;
                }
            }
        }

        #endregion

        #region --- Common 重建歌庫歌手 ---

        private void Common_RebuildSingerDataTask(string TooltipName)
        {
            Thread.CurrentThread.Priority = ThreadPriority.Lowest;

            // 重建前的歌手類別, 供操作記錄寫出「由…更正為…」
            Dictionary<string, string> OldSingerTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (DataTable OldSingerDT = Db.GetDataTable(Global.CrazyktvDatabaseFile, "select Singer_Name, Singer_Type from ktv_Singer", ""))
            {
                foreach (DataRow row in OldSingerDT.AsEnumerable()) OldSingerTypes[row["Singer_Name"].ToString()] = row["Singer_Type"].ToString();
            }

            using (SongLibraryStore store = SongLibraryStore.Open())
            {
                store.DeleteAllSingers(SingerTable.Library);
            }

            int MaxSingerId = CommonFunc.GetMaxSingerId("ktv_Singer", Global.CrazyktvDatabaseFile) + 1;
            List<string> UnusedSingerId = CommonFunc.GetUnusedSingerId("ktv_Singer", Global.CrazyktvDatabaseFile);

            // 同一位歌手的歌曲類別不一致時 (例如先以合唱加入為「其他」, 之後的單曲為「女歌星」), 優先採用明確的類別;
            // 歌手得到明確類別時, 其仍為暫定類別 (其他 / 新進歌星) 的單曲一併更正
            Dictionary<string, List<KeyValuePair<string, int>>> SongTypeCounts = ProvisionalSingerType.SongTypeCounts(Global.CrazyktvDatabaseFile);
            List<KeyValuePair<string, string>> SongTypeCorrections = new List<KeyValuePair<string, string>>();

            string SingerQuerySqlStr = "SELECT First(Song_Singer) AS Song_Singer, First(Song_SingerType) AS Song_SingerType, Count(Song_Singer) AS Song_SingerCount FROM ktv_Song GROUP BY Song_Singer HAVING First(Song_SingerType)<=10 AND First(Song_SingerType)<>8 AND First(Song_SingerType)<>9 AND Count(Song_Singer)>0 ORDER BY First(Song_SingerType), First(Song_Singer)";
            using (DataTable dt = Db.GetDataTable(Global.CrazyktvDatabaseFile, SingerQuerySqlStr, ""))
            {
                if (dt.Rows.Count > 0)
                {
                    string SingerId = "";
                    string SingerName = "";
                    string SingerType = "";

                    List<string> list = new List<string>();
                    List<string> Addlist = new List<string>();
                    List<string> spelllist = new List<string>();
                    List<string> ChorusSingerList = new List<string>();
                    List<string> SpecialStrlist = new List<string>(Regex.Split(Global.SongAddSpecialStr, @"\|", RegexOptions.IgnoreCase));

                    foreach (DataRow row in dt.AsEnumerable())
                    {
                        SingerName = row["Song_Singer"].ToString();
                        SingerType = row["Song_SingerType"].ToString();
                        string SongSingerName = SingerName;
                        SongTypeCounts.TryGetValue(SongSingerName, out List<KeyValuePair<string, int>> SingerSongTypes);
                        string ChosenSingerType = SingerSongTypes == null ? null : ProvisionalSingerType.ChooseForSinger(SingerSongTypes);
                        if (ChosenSingerType != null) SingerType = ChosenSingerType;

                        if (SingerType == "3")
                        {
                            List<string> SingerList = CommonFunc.GetChorusSingerList(SingerName);

                            foreach (string str in SingerList)
                            {
                                if (ChorusSingerList.ConvertAll(x => x.ToLower()).IndexOf(str.ToLower()) < 0)
                                {
                                    ChorusSingerList.Add(str);
                                }
                            }
                            SingerList.Clear();
                            SingerList = null;
                        }
                        else
                        {
                            switch (TooltipName)
                            {
                                case "SongMaintenance":
                                    if (Global.AllSingerLowCaseList.IndexOf(SingerName.ToLower()) >= 0)
                                    {
                                        SingerName = Global.AllSingerList[Global.AllSingerLowCaseList.IndexOf(SingerName.ToLower())];
                                        SingerType = Global.AllSingerTypeList[Global.AllSingerLowCaseList.IndexOf(SingerName.ToLower())];
                                    }
                                    break;
                                case "SingerMgr":
                                    if (SingerMgr.AllSingerLowCaseList.IndexOf(SingerName.ToLower()) >= 0)
                                    {
                                        SingerName = SingerMgr.AllSingerList[SingerMgr.AllSingerLowCaseList.IndexOf(SingerName.ToLower())];
                                        SingerType = SingerMgr.AllSingerTypeList[SingerMgr.AllSingerLowCaseList.IndexOf(SingerName.ToLower())];
                                    }
                                    break;
                            }

                            if (ProvisionalSingerType.IsDefinite(SingerType) && SingerSongTypes != null && ProvisionalSingerType.HasProvisional(SingerSongTypes))
                            {
                                SongTypeCorrections.Add(new KeyValuePair<string, string>(SongSingerName, SingerType));
                            }

                            if (UnusedSingerId.Count > 0)
                            {
                                SingerId = UnusedSingerId[0];
                                UnusedSingerId.RemoveAt(0);
                            }
                            else
                            {
                                SingerId = MaxSingerId.ToString();
                                MaxSingerId++;
                            }

                            spelllist = new List<string>();
                            spelllist = CommonFunc.GetSongNameSpell(SingerName);
                            Addlist.Add("ktv_Singer" + "|" + SingerId + "|" + SingerName + "|" + SingerType + "|" + spelllist[0] + "|" + spelllist[2] + "|" + spelllist[1] + "|" + spelllist[3]);
                        }

                        this.BeginInvoke((Action)delegate ()
                        {
                            switch (TooltipName)
                            {
                                case "SongMaintenance":
                                    SongMaintenance_Tooltip_Label.Text = "正在解析第 " + SingerId + " 位歌手資料,請稍待...";
                                    break;
                                case "SingerMgr":
                                    SingerMgr_Tooltip_Label.Text = "正在解析第 " + SingerId + " 位歌手資料,請稍待...";
                                    break;
                            }
                        });
                    }

                    using (SongLibraryStore store = SongLibraryStore.Open())
                    {
                        foreach (string AddStr in Addlist)
                        {
                            list = new List<string>(AddStr.Split('|'));
                            switch (list[0])
                            {
                                case "ktv_Singer":
                                    store.InsertSinger(SingerTable.Library, list[1], list[2], list[3], new NameSpell(spell: list[4], strokes: list[5], spellNum: list[6], penStyle: list[7]));
                                    lock (LockThis)
                                    {
                                        Global.TotalList[0]++;
                                    }
                                    break;
                            }
                            this.BeginInvoke((Action)delegate ()
                            {
                                switch (TooltipName)
                                {
                                    case "SongMaintenance":
                                        SongMaintenance_Tooltip_Label.Text = "正在重建第 " + Global.TotalList[0] + " 位歌手資料,請稍待...";
                                        break;
                                    case "SingerMgr":
                                        SingerMgr_Tooltip_Label.Text = "正在重建第 " + Global.TotalList[0] + " 位歌手資料,請稍待...";
                                        break;
                                }
                            });
                        }
                        Addlist.Clear();
                        Addlist = null;

                        string LogPrefix = ((TooltipName == "SingerMgr") ? "【歌手管理】" : "【歌庫維護】") + "重建歌庫歌手: ";
                        int CorrectedSingerCount = 0, CorrectedSongCount = 0;
                        foreach (KeyValuePair<string, string> correction in SongTypeCorrections)
                        {
                            var CorrectedSongs = store.UpdateProvisionalSongSingerType(correction.Key, correction.Value);
                            if (CorrectedSongs.Count == 0) continue;
                            CorrectedSingerCount++;
                            CorrectedSongCount += CorrectedSongs.Count;
                            OldSingerTypes.TryGetValue(correction.Key, out string OldSingerType);
                            foreach (string line in ProvisionalSingerType.CorrectionLog(LogPrefix, correction.Key, OldSingerType, correction.Value, CorrectedSongs))
                            {
                                Global.SongLog.Add(line);
                            }
                        }
                        if (CorrectedSongCount > 0)
                        {
                            Global.SongLog.Add(LogPrefix + "共更正 " + CorrectedSingerCount + " 位歌手、" + CorrectedSongCount + " 首歌曲的暫定歌手類別 (其他 / 新進歌星)");
                        }
                    }

                    switch (TooltipName)
                    {
                        case "SongMaintenance":
                            Global.SingerList = new List<string>();
                            Global.SingerLowCaseList = new List<string>();
                            Global.SingerTypeList = new List<string>();
                            break;
                        case "SingerMgr":
                            SingerMgr.SingerList = new List<string>();
                            SingerMgr.SingerLowCaseList = new List<string>();
                            SingerMgr.SingerTypeList = new List<string>();
                            break;
                    }

                    string SongSingerQuerySqlStr = "select Singer_Name, Singer_Type from ktv_Singer";
                    using (DataTable SingerDT = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongSingerQuerySqlStr, ""))
                    {
                        foreach (DataRow row in SingerDT.AsEnumerable())
                        {
                            switch (TooltipName)
                            {
                                case "SongMaintenance":
                                    Global.SingerList.Add(row["Singer_Name"].ToString());
                                    Global.SingerLowCaseList.Add(row["Singer_Name"].ToString().ToLower());
                                    Global.SingerTypeList.Add(row["Singer_Type"].ToString());
                                    break;
                                case "SingerMgr":
                                    SingerMgr.SingerList.Add(row["Singer_Name"].ToString());
                                    SingerMgr.SingerLowCaseList.Add(row["Singer_Name"].ToString().ToLower());
                                    SingerMgr.SingerTypeList.Add(row["Singer_Type"].ToString());
                                    break;
                            }
                        }
                    }

                    Addlist = new List<string>();

                    // 判斷是否要加入合唱歌手資料至歌庫歌手資料庫

                    foreach (string ChorusSinger in ChorusSingerList)
                    {
                        string ChorusSingerName = Regex.Replace(ChorusSinger, @"^\s*|\s*$", ""); //去除頭尾空白
                        bool AddChorusSinger = false;

                        // 查找資料庫歌手資料表
                        switch (TooltipName)
                        {
                            case "SongMaintenance":
                                if (Global.SingerLowCaseList.IndexOf(ChorusSingerName.ToLower()) < 0)
                                {
                                    if (Global.AllSingerLowCaseList.IndexOf(ChorusSingerName.ToLower()) >= 0)
                                    {
                                        SingerName = Global.AllSingerList[Global.AllSingerLowCaseList.IndexOf(ChorusSingerName.ToLower())];
                                        SingerType = Global.AllSingerTypeList[Global.AllSingerLowCaseList.IndexOf(ChorusSingerName.ToLower())];
                                    }
                                    else
                                    {
                                        SingerName = ChorusSingerName;
                                        SingerType = "10";
                                    }
                                    AddChorusSinger = true;
                                }
                                break;
                            case "SingerMgr":
                                if (SingerMgr.SingerLowCaseList.IndexOf(ChorusSingerName.ToLower()) < 0)
                                {
                                    if (SingerMgr.AllSingerLowCaseList.IndexOf(ChorusSingerName.ToLower()) >= 0)
                                    {
                                        SingerName = SingerMgr.AllSingerList[SingerMgr.AllSingerLowCaseList.IndexOf(ChorusSingerName.ToLower())];
                                        SingerType = SingerMgr.AllSingerTypeList[SingerMgr.AllSingerLowCaseList.IndexOf(ChorusSingerName.ToLower())];
                                    }
                                    else
                                    {
                                        SingerName = ChorusSingerName;
                                        SingerType = "10";
                                    }
                                    AddChorusSinger = true;
                                }
                                break;
                        }

                        if (AddChorusSinger)
                        {
                            if (UnusedSingerId.Count > 0)
                            {
                                SingerId = UnusedSingerId[0];
                                UnusedSingerId.RemoveAt(0);
                            }
                            else
                            {
                                SingerId = MaxSingerId.ToString();
                                MaxSingerId++;
                            }

                            spelllist = new List<string>();
                            spelllist = CommonFunc.GetSongNameSpell(SingerName);
                            Addlist.Add("ktv_Singer" + "|" + SingerId + "|" + SingerName + "|" + SingerType + "|" + spelllist[0] + "|" + spelllist[2] + "|" + spelllist[1] + "|" + spelllist[3]);
                        }

                        this.BeginInvoke((Action)delegate ()
                        {
                            switch (TooltipName)
                            {
                                case "SongMaintenance":
                                    SongMaintenance_Tooltip_Label.Text = "正在從第 " + ChorusSingerList.IndexOf(ChorusSinger) + " 組合唱歌手解析歌手資料,請稍待...";
                                    break;
                                case "SingerMgr":
                                    SingerMgr_Tooltip_Label.Text = "正在從第 " + ChorusSingerList.IndexOf(ChorusSinger) + " 組合唱歌手解析歌手資料,請稍待...";
                                    break;
                            }
                        });
                    }

                    using (SongLibraryStore store = SongLibraryStore.Open())
                    {
                        foreach (string AddStr in Addlist)
                        {
                            list = new List<string>(AddStr.Split('|'));

                            switch (list[0])
                            {
                                case "ktv_Singer":
                                    store.InsertSinger(SingerTable.Library, list[1], list[2], list[3], new NameSpell(spell: list[4], strokes: list[5], spellNum: list[6], penStyle: list[7]));
                                    lock (LockThis) { Global.TotalList[0]++; }
                                    break;
                            }
                            this.BeginInvoke((Action)delegate ()
                            {
                                switch (TooltipName)
                                {
                                    case "SongMaintenance":
                                        SongMaintenance_Tooltip_Label.Text = "正在從合唱歌手重建第 " + Global.TotalList[0] + " 位歌手資料,請稍待...";
                                        break;
                                    case "SingerMgr":
                                        SingerMgr_Tooltip_Label.Text = "正在從合唱歌手重建第 " + Global.TotalList[0] + " 位歌手資料,請稍待...";
                                        break;
                                }
                            });
                        }
                    }
                    Addlist.Clear();
                    Addlist = null;
                    ChorusSingerList.Clear();
                    ChorusSingerList = null;
                }
            }
        }

        #endregion

        #region --- Common 檢查移除歌曲備份期限 ---

        private void Common_CheckBackupRemoveSongTask()
        {
            Thread.CurrentThread.Priority = ThreadPriority.Lowest;
            if (Global.SongMgrBackupRemoveSong)
            {
                if (Directory.Exists(LibraryPlacement.RemoveSongFolder))
                {
                    List<string> RemoveFileList = new List<string>();
                    List<string> SupportFormat = new List<string>();
                    SupportFormat = new List<string>(Global.SongMgrSupportFormat.Split(';'));
                    
                    DirectoryInfo dir = new DirectoryInfo(LibraryPlacement.RemoveSongFolder);
                    FileInfo[] Files = dir.GetFiles("*", SearchOption.AllDirectories).Where(p => SupportFormat.Contains(p.Extension.ToLower())).ToArray();

                    foreach (FileInfo fi in Files)
                    {
                        if ((int)(DateTime.Now - fi.CreationTime).TotalDays > Convert.ToInt32(Global.MainCfgBackupRemoveSongDays))
                        {
                            if ((fi.Attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                            {
                                fi.Attributes &= ~FileAttributes.ReadOnly;
                            }
                            RemoveFileList.Add(fi.FullName);
                        }
                    }

                    foreach (string FilePath in RemoveFileList)
                    {
                        try
                        {
                            File.Delete(FilePath);
                        }
                        catch
                        {
                            Global.SongLog.Add("【刪除備份移除歌曲】無法完成刪除,因檔案已被占用。");
                        }
                    }
                    RemoveFileList.Clear();
                    SupportFormat.Clear();
                }
            }
        }

        #endregion

        #region --- Common 清除所有列表資料 ---

        private void Common_ClearDataGridView()
        {
            Global.SongQueryQueryType = "SongQuery";
            SongQuery_DataGridView.DataSource = null;
            if (SongQuery_DataGridView.Columns.Count > 0) SongQuery_DataGridView.Columns.Remove("Song_FullPath");
            SongQuery_EditMode_CheckBox.Checked = false;
            SongQuery_EditMode_CheckBox.Enabled = false;
            SongQuery_QueryStatus_Label.Text = "";

            SongAdd_DataGridView.DataSource = null;
            SongAdd_Add_Button.Text = "加入歌庫";
            SongAdd_Save_Button.Text = "儲存設定";
            SongAdd_DataGridView.Size = new Size(Convert.ToInt32(952 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor), Convert.ToInt32(296 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor));
            SongAdd_DataGridView.Location = new Point(Convert.ToInt32(22 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor), Convert.ToInt32(365 * Global.DPIScalingFactor * MainUIScale.UIScalingFactor));
            SongAdd_DataGridView.DataSource = null;
            SongAdd_DataGridView.Enabled = true;
            SongAdd_Edit_GroupBox.Visible = false;
            SongAdd_SongAddCfg_GroupBox.Visible = true;
            SongAdd_SpecialStr_GroupBox.Visible = true;
            SongAdd_DefaultSongInfo_GroupBox.Visible = true;
            SongAdd_Add_Button.Enabled = false;
            SongAdd_Tooltip_Label.Text = "";
            SongAdd_DragDrop_Label.Visible = (Global.SongMgrSongAddMode != SongAddMode.Monitor) ? true : false;


            SingerMgr_DataGridView.DataSource = null;
            SingerMgr_EditMode_CheckBox.Checked = false;
            SingerMgr_EditMode_CheckBox.Enabled = false;
            SingerMgr_Tooltip_Label.Text = "";
            GC.Collect();
        }

        #endregion

        #region --- Common 自動更新後重新啟動 ---

        // 由更新批次檔重新啟動: 把視窗帶到最上層; 覆蓋檔案失敗時告知使用者
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            bool alwaysOnTop = Global.MainCfgAlwaysOnTop;

            if (AppUpdater.LaunchedAfterUpdate)
            {
                AppUpdater.BringToFront(this, alwaysOnTop);
            }
            else if (AppUpdater.LaunchedAfterFailedUpdate)
            {
                AppUpdater.BringToFront(this, alwaysOnTop);
                Common_ShowUpdateFailed();
            }
        }

        private void Common_ShowUpdateFailed()
        {
            string msg;
            if (Directory.Exists(AppUpdater.BackupDir))
            {
                msg = "自動更新時無法覆蓋程式檔案, 也無法還原原本的檔案。" + Environment.NewLine +
                      "原本的檔案備份在:" + Environment.NewLine + AppUpdater.BackupDir + Environment.NewLine + Environment.NewLine +
                      "請把備份資料夾裡的檔案複製回程式資料夾, 或開啟下載頁面重新下載。" + Environment.NewLine +
                      "要開啟下載頁面嗎?";
            }
            else
            {
                msg = "自動更新時無法覆蓋程式檔案, 已還原為原本的版本。" + Environment.NewLine +
                      "可能是程式檔案被其他程式 (例如防毒軟體) 鎖定, 請稍後再試, 或開啟下載頁面手動更新。" + Environment.NewLine + Environment.NewLine +
                      "要開啟下載頁面嗎?";
            }
            if (MessageBox.Show(this, msg, "自動更新失敗", MessageBoxButtons.YesNo, MessageBoxIcon.Error) == DialogResult.Yes)
            {
                AppUpdater.OpenPage(AppUpdater.ReleasesPage);
            }
        }

        #endregion

        #region --- Common 檢查 SongMgr 版本 ---

        // 背景向 GitHub Releases 查詢新版, 不阻塞啟動
        private void Common_CheckSongMgrVer()
        {
            if (!Global.MainCfgEnableAutoUpdate) return;

            Task.Run(() =>
            {
                AppUpdater.ReleaseInfo release = AppUpdater.GetLatestRelease();
                if (!AppUpdater.IsNewer(release, AppUpdater.CurrentVersion())) return;

                // 比對本機檔案, 只下載有變動的元件
                AppUpdater.UpdatePlan plan = AppUpdater.GetUpdatePlan(release, Application.StartupPath);
                if (plan == null) return;

                if (IsDisposed || !IsHandleCreated) return;
                // 有背景工作 (例如加歌) 時, 等工作完成才詢問, 避免更新時中斷資料庫寫入
                BeginInvoke((Action)(() => Jobs.RunWhenIdle(() => Common_UpdateSongMgr(plan))));
            });
        }

        private void Common_UpdateSongMgr(AppUpdater.UpdatePlan plan)
        {
            AppUpdater.ReleaseInfo release = plan.Release;
            string items = string.Join(Environment.NewLine, plan.Components.Select(c => "　・" + c.DisplayName + (c.Size > 0 ? " (" + AppUpdater.FormatMB(c.Size) + ")" : "")));
            string msg = "偵測到 CrazyKTV 加歌程式新版本 " + release.Tag + Environment.NewLine +
                         "目前版本: " + AppUpdater.CurrentVersionText() + Environment.NewLine + Environment.NewLine +
                         "需要下載:" + Environment.NewLine + items + Environment.NewLine +
                         (plan.Components.Count > 1 && plan.TotalSize > 0 ? "　共 " + AppUpdater.FormatMB(plan.TotalSize) + Environment.NewLine : "") + Environment.NewLine +
                         "要立即下載並更新嗎? 更新完成後程式會自動重新啟動。";
            if (MessageBox.Show(this, msg, "偵測到 CrazyKTV 加歌程式更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            string appDir = Application.StartupPath;
            if (!AppUpdater.CanWrite(appDir))
            {
                MessageBox.Show(this, "程式資料夾沒有寫入權限, 無法自動更新。" + Environment.NewLine + "將開啟下載頁面, 請手動下載並解壓縮覆蓋。",
                    "無法自動更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                AppUpdater.OpenPage(release.PageUrl);
                return;
            }

            string packageRoot;
            using (AppUpdateProgressForm form = new AppUpdateProgressForm(plan, appDir))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                {
                    if (form.Error != null && !(form.Error is OperationCanceledException))
                    {
                        if (MessageBox.Show(this, "下載更新檔失敗: " + form.Error.Message + Environment.NewLine + Environment.NewLine + "要開啟下載頁面手動更新嗎?",
                            "自動更新失敗", MessageBoxButtons.YesNo, MessageBoxIcon.Error) == DialogResult.Yes)
                        {
                            AppUpdater.OpenPage(release.PageUrl);
                        }
                    }
                    return;
                }
                packageRoot = form.PackageRoot;
            }

            // 下載期間若有背景工作開始 (例如歌庫監視), 等它完成才關閉程式
            if (Jobs.IsBusy)
            {
                MessageBox.Show(this, "更新檔已下載完成, 目前有工作正在進行。" + Environment.NewLine + "工作完成後程式會自動關閉並更新。",
                    "自動更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            Jobs.RunWhenIdle(() => Common_ReplaceAndClose(packageRoot, appDir));
        }

        private void Common_ReplaceAndClose(string packageRoot, string appDir)
        {
            try
            {
                AppUpdater.LaunchReplace(packageRoot, appDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "無法啟動更新程序: " + ex.Message, "自動更新失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 正常關閉 (FormClosing 會壓縮資料庫), 批次檔等程式結束後覆蓋檔案並重新啟動
            Close();
        }

        #endregion

        #region --- Common 重整 SongMgr 資料 ---

        private void Common_RefreshSongMgr(bool InitializeSongData)
        {
            // 清除歌曲查詢、歌手查詢、加歌頁面的相關歌曲、歌手列表
            Common_ClearDataGridView();

            // 重設資料庫檢查旗標, 否則會沿用啟動時的結果而不等待背景檢查完成
            Global.DatabaseUpdateFinished = false;

            // 檢查資料庫檔案是否為舊版資料庫
            SongDBUpdate_CheckDatabaseFile();

            Common_SwitchDBVerErrorUI(Global.SongMgrDBVerErrorUIStatus);
            MainTabControl_SelectedIndexChanged(new TabControl(), new EventArgs());

            Task.Factory.StartNew(() =>
            {
                // 等待背景資料庫檢查完成後, 依最新狀態重新切換介面
                SpinWait.SpinUntil(() => Global.DatabaseUpdateFinished == true);
                this.BeginInvoke((Action)delegate()
                {
                    Common_SwitchDBVerErrorUI(Global.SongMgrDBVerErrorUIStatus);
                    MainTabControl_SelectedIndexChanged(new TabControl(), new EventArgs());
                });

                if (InitializeSongData)
                {
                    // 初始化所需資料
                    Common_InitializeSongData(true, false, false, true, true, false);
                }
            });
        }

        #endregion

        #region --- Common 取得 DPI 大小 ---

        private float Common_GetDPIScalingFactor()
        {
            using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
            {
                float DpiX = graphics.DpiX;
                float DpiY = graphics.DpiY;
                float ScalingFactor = (float)DpiX / 96;
                return ScalingFactor;
            }
        }

        #endregion

        #region --- Common 查詢加入歌曲 ---

        private void Common_QueryAddSong(int SongCount)
        {
            if (Global.CrazyktvDatabaseStatus)
            {
                Global.SongQueryQueryType = "SongQuery";

                SongQuery.QueryStatusLabel = false;
                SongQuery_EditMode_CheckBox.Checked = false;
                SongQuery_QueryFilter_ComboBox.SelectedValue = 1;

                var Criteria = new SongSearchCriteria(SongSearchKind.NewSongs, SongCount.ToString(), Global.SongQueryFilter);
                SongQuery_Search(Criteria, "查無『新進歌曲』的相關歌曲,請重新查詢...", Count => "總共查詢到 " + Count + " 筆有關『新進歌曲』的歌曲。", true, true);
            }
        }

        #endregion

        #region --- Common 縮放界面 ---

        private void Common_ScalingUI()
        {
            Global.MainCfgUIScale = MainCfg_UIScale_ComboBox.SelectedValue.ToString();
            Global.MainCfgUIFont = ((DataRowView)MainCfg_UIFont_ComboBox.SelectedItem)[0].ToString();
            Global.MainCfgUICustomScale = MainCfg_UIScale_TextBox.Text;

            float ScalingFactor = 0;
            float CustomScale = float.Parse(Global.MainCfgUICustomScale);
            switch (Global.MainCfgUIScale)
            {
                case "1":
                    ScalingFactor = (float)96 / 144;
                    break;
                case "2":
                    ScalingFactor = (float)96 / 120;
                    break;
                case "3":
                    ScalingFactor = (float)96 / 96;
                    break;
                case "4":
                    ScalingFactor = (float)120 / 96;
                    break;
                case "5":
                    ScalingFactor = (float)144 / 96;
                    break;
                case "6":
                    ScalingFactor = (float)96 * CustomScale / 100 / 96;
                    break;
            }

            if (Global.MainCfgEnableUIScale && ScalingFactor != 0)
            {
                MainUIScale_UIScale(ScalingFactor, Global.MainCfgUIFont);
            }
            else
            {
                CustomScale = 1 / Global.DPIScalingFactor;
                double screenWidth = System.Windows.SystemParameters.WorkArea.Size.Width;
                double screenHeight = System.Windows.SystemParameters.WorkArea.Size.Height;

                if (screenWidth < this.Width || screenHeight < this.Height)
                {
                    if (CustomScale < 1) MainUIScale_UIScale(CustomScale, Global.MainCfgUIFont);
                }
            }
        }

        #endregion

    }


    class CommonFunc
    {
        private static object LockThis = new object();

        #region --- CommonFunc 讀寫設定檔 ---

        public static void CreateConfigXmlFile(string ConfigFile)
        {
            XDocument xmldoc = new XDocument
                (
                    new XDeclaration("1.0", "utf-16", null),
                    new XElement("Configeruation")
                );
            xmldoc.Save(ConfigFile);
        }

        public static string LoadConfigXmlFile(string ConfigFile, string ConfigName, Stream stream, bool isStream)
        {
            SettingsFile file = isStream ? SettingsFile.Load(stream, ConfigFile) : SettingsFile.Load(ConfigFile);
            return file[ConfigName];
        }

        public static void SaveConfigXmlFile(string ConfigFile, string ConfigName, string ConfigValue)
        {
            XDocument xmldoc = XDocument.Load(ConfigFile);
            XElement rootElement = xmldoc.XPathSelectElement("Configeruation");
            
            var Query =from childNode in rootElement.Elements("setting")
                       where (string)childNode.Attribute("Name") == ConfigName
                       select childNode;

            if (Query.ToList().Count > 0)
            {
                foreach (XElement childNode in Query)
                {
                    childNode.Element("Value").Value = ConfigValue;
                }
            }
            else
            {
                XElement AddNode = new XElement("setting", new XAttribute("Name", ConfigName), new XElement("Value",  ConfigValue));
                rootElement.Add(AddNode);
            }
            xmldoc.Save(ConfigFile);
        }

        public static void RemoveConfigXmlFile(string ConfigFile, string ConfigName)
        {
            XDocument xmldoc = XDocument.Load(ConfigFile);
            XElement rootElement = xmldoc.XPathSelectElement("Configeruation");

            var Query = from childNode in rootElement.Elements("setting")
                        where (string)childNode.Attribute("Name") == ConfigName
                        select childNode;

            if (Query.ToList().Count > 0)
            {
                foreach (XElement childNode in Query)
                {
                    childNode.Remove();
                }
            }
            xmldoc.Save(ConfigFile);
        }

        #endregion

        #region --- CommonFunc 壓縮資料庫 ---

        public static void CompactAccessDB(string connectionString, string mdwfilename)
        {
            object[] oParams;
            object objJRO = Activator.CreateInstance(Type.GetTypeFromProgID("JRO.JetEngine"));

            oParams = new object[]
            {
                connectionString,
                "Provider=Microsoft.Jet.OLEDB.4.0;Data Source=" + mdwfilename + ".tmp;Jet OLEDB:Engine Type=5"
            };

            try
            {
                objJRO.GetType().InvokeMember("CompactDatabase", System.Reflection.BindingFlags.InvokeMethod, null, objJRO, oParams);
                File.Copy(mdwfilename + ".tmp", mdwfilename, true);
            }
            catch
            {
                Global.SongLog.Add("【壓縮並修復資料庫】無法完成資料庫壓縮並修復,因資料庫已由其它使用者開啟。");
            }
            finally
            {
                File.Delete(mdwfilename + ".tmp");
                System.Runtime.InteropServices.Marshal.ReleaseComObject(objJRO);
                objJRO = null;
            }
        }

        #endregion

        #region --- CommonFunc 判斷是否為歌曲編號 ---

        public static bool IsSongId(String str)
        {
            Regex r = new Regex(@"^(?:\d{5})?$|^(?:\d{6})?$");
            return r.IsMatch(str);
        }

        #endregion

        #region --- CommonFunc 取得歌曲語系字串 ---

        public static string GetSongLangStr(int SongLang, int ListType, string IndexOfList)
        {
            string Str;
            List<string> list = new List<string>();
            if (SongLang < 0) SongLang = 0;

            foreach (string langstr in Global.CrazyktvSongLangList)
            {
                list.Add(langstr);
            }
            list.Add("未知");

            if (IndexOfList == "null")
            {
                Str = list[SongLang];
            }
            else
            {
                int Value = list.IndexOf(IndexOfList);
                Str = Value.ToString();
            }
            return Str;
        }

        #endregion

        #region --- CommonFunc 取得歌手類別字串 ---

        public static string GetSingerTypeStr(int SingerType, int ListType, string IndexOfList)
        {
            string Str;
            List<string> list;
            if (SingerType < 0) SingerType = 0;

            switch (ListType)
            {
                case 1:
                    list = new List<string>() { "男歌星", "女歌星", "團體", "合唱", "外國男", "外國女", "外國團體", "其他", "歌星姓氏", "全部歌星", "新進歌星" };
                    break;
                case 2:
                    list = Global.SongMgrCustomSingerTypeStructureList;
                    break;
                case 3:
                    list = new List<string>() { "男歌星", "女歌星", "團體", "合唱", "外國男", "外國女", "外國團體", "其他", "新進歌星" };
                    break;
                default:
                    list = new List<string>() { "男歌星", "女歌星", "團體", "外國男", "外國女", "外國團體", "其他", "新進歌星" };
                    break;
            }
            
            if (IndexOfList == "null")
            {
                Str = list[SingerType];
            }
            else
            {
                int Value = list.IndexOf(IndexOfList);
                Str = Value.ToString();
            }
            return Str;
        }

        #endregion

        #region --- CommonFunc 取得歌曲聲道字串 ---

        public static string GetSongTrackStr(int SongTrack, int ListType, string IndexOfList)
        {
            string Str;
            List<string> list;
            if (SongTrack < 0 || SongTrack > 5) SongTrack = 0;

            switch (ListType)
            {
                case 1:
                    list = Global.CrazyktvSongTrackList;
                    break;
                default:
                    list = Global.CrazyktvSongTrackWordList;
                    break;
            }

            if (IndexOfList == "null")
            {
                Str = list[SongTrack];
            }
            else
            {
                int Value = list.IndexOf(IndexOfList);
                Str = Value.ToString();
            }
            return Str;
        }

        #endregion

        #region --- CommonFunc 取得歌手最大編號及缺號 ---

        public static int GetMaxSingerId(string TableName, string DatabaseFile)
        {
            int i = 0;

            string SongQuerySqlStr = "select Singer_Id from " + TableName + " order by Singer_Id";
            using (DataTable dt = Db.GetDataTable(DatabaseFile, SongQuerySqlStr, ""))
            {
                if (dt.Rows.Count > 0)
                {
                    var query = from row in dt.AsEnumerable()
                                where Convert.ToInt32(row["Singer_Id"]) > 0
                                orderby Convert.ToInt32(row["Singer_Id"]) descending
                                select row;

                    foreach (DataRow row in query)
                    {
                        i = Convert.ToInt32(row["Singer_Id"]);
                        break;
                    }
                }
            }
            return i;
        }

        public static List<string> GetUnusedSingerId(string TableName, string DatabaseFile)
        {
            List<string> list = new List<string>();
            List<int> UsedIdlist = new List<int>();

            string SongQuerySqlStr = "select Singer_Id from " + TableName + " order by Singer_Id";
            using (DataTable dt = Db.GetDataTable(DatabaseFile, SongQuerySqlStr, ""))
            {
                if (dt.Rows.Count > 0)
                {
                    var query = from row in dt.AsEnumerable()
                                where Convert.ToInt32(row["Singer_Id"]) > 0
                                orderby Convert.ToInt32(row["Singer_Id"])
                                select row;

                    if (query.Count<DataRow>() > 0)
                    {
                        foreach (DataRow row in query)
                        {
                            UsedIdlist.Add(Convert.ToInt32(row["Singer_Id"]));
                        }

                        if (UsedIdlist.Count > 0)
                        {
                            // 缺號 lowest first: callers hand out list[0] first
                            HashSet<int> used = new HashSet<int>(UsedIdlist);
                            int iMax = UsedIdlist[UsedIdlist.Count - 1];
                            for (int i = 1; i < iMax; i++)
                            {
                                if (!used.Contains(i)) list.Add(i.ToString());
                            }
                        }
                    }
                }
            }
            return list;
        }

        #endregion

        #region --- CommonFunc 取得字數資料 ---

        public static List<string> GetSongWordCount(string SongStr)
        {
            List<string> WordCountList = new List<string>() { "0", "False" };
            if (string.IsNullOrEmpty(SongStr)) return WordCountList;

            SongStr = Regex.Replace(SongStr, @"[\{\(\[｛（［【].+?[】］）｝\]\)\}]", ""); // 排除計算括號字數

            MatchCollection CJKCharMatches = Regex.Matches(SongStr, @"([\u2E80-\u2FFF]|[\u3040-\u33FF]|[\u4E00-\u9FCC\u3400-\u4DB5\uFA0E\uFA0F\uFA11\uFA13\uFA14\uFA1F\uFA21\uFA23\uFA24\uFA27-\uFA29]|[\ud840-\ud868][\udc00-\udfff]|\ud869[\udc00-\uded6\udf00-\udfff]|[\ud86a-\ud86c][\udc00-\udfff]|\ud86d[\udc00-\udf34\udf40-\udfff]|\ud86e[\udc00-\udc1d]|[\uac00-\ud7ff])");
            MatchCollection HEngNumMatches = Regex.Matches(SongStr, @"([0-9]|[A-Za-z][A-Za-z']*)");
            MatchCollection FEngNumMatches = Regex.Matches(SongStr, @"([\uFF10-\uFF19]|[\uFF21-\uFF3A](?![\uFF41-\uFF5A]+)|[\uFF21-\uFF3A][\uFF41-\uFF5A]+|[\uFF41-\uFF5A])");
            MatchCollection SymbolMatches = Regex.Matches(SongStr, @"([\u0026\u2260\uFF06\uFF0B\uFF1D])");

            int CharCount = CJKCharMatches.Count + HEngNumMatches.Count + FEngNumMatches.Count + SymbolMatches.Count;
            WordCountList[0] = CharCount.ToString();
            if (CJKCharMatches.Count == 0 && FEngNumMatches.Count == 0) { WordCountList[1] = "True"; }
            return WordCountList;
        }

        #endregion

        #region --- CommonFunc 取得拼音資料 ---

        public static List<string> GetSongNameSpell(string SongStr)
        {
            List<string> SpellList = new List<string>() { "", "", "0", "" };
            if (string.IsNullOrEmpty(SongStr)) return SpellList;

            if (Global.PhoneticsWordList.Count == 0)
            {
                // 歌曲分析 runs in parallel: load the 注音 table once, and publish the lists only when complete.
                lock (LockThis)
                {
                    if (Global.PhoneticsWordList.Count == 0)
                    {
                        List<string> WordList = new List<string>();
                        List<string> SpellList_ = new List<string>();
                        List<string> StrokesList = new List<string>();
                        List<string> PenStyleList = new List<string>();

                        string SongPhoneticsQuerySqlStr = "select * from ktv_Phonetics";

                        using (DataTable PhoneticsDT = Db.GetDataTable(Global.CrazyktvSongMgrDatabaseFile, SongPhoneticsQuerySqlStr, ""))
                        {
                            var query = from row in PhoneticsDT.AsEnumerable()
                                        where Convert.ToInt32(row["SortIdx"]) < 2
                                        select row;

                            foreach (DataRow row in query)
                            {
                                WordList.Add(row["Word"].ToString());
                                SpellList_.Add((row["Spell"].ToString()).Substring(0, 1));
                                StrokesList.Add(row["Strokes"].ToString());
                                PenStyleList.Add((row["PenStyle"].ToString()).Substring(0, 1));
                            }
                        }

                        Global.PhoneticsSpellList = SpellList_;
                        Global.PhoneticsStrokesList = StrokesList;
                        Global.PhoneticsPenStyleList = PenStyleList;
                        Global.PhoneticsWordList = WordList;
                    }
                }
            }

            using (DataTable dt = new DataTable())
            {
                dt.Columns.Add("SortIndex", typeof(string));
                dt.Columns.Add("Spell", typeof(string));
                dt.Columns.Add("SpellNum", typeof(string));
                dt.Columns.Add("Stroke", typeof(string));
                dt.Columns.Add("PenStyle", typeof(string));

                SongStr = Regex.Replace(SongStr, @"[\{\(\[｛（［【].+?[】］）｝\]\)\}]", ""); // 排除解析括號字串
                SongStr = Regex.Replace(SongStr, @"([\u2E80-\u33FF]|[\u4E00-\u9FCC\u3400-\u4DB5\uFA0E\uFA0F\uFA11\uFA13\uFA14\uFA1F\uFA21\uFA23\uFA24\uFA27-\uFA29]|[\ud840-\ud868][\udc00-\udfff]|\ud869[\udc00-\uded6\udf00-\udfff]|[\ud86a-\ud86c][\udc00-\udfff]|\ud86d[\udc00-\udf34\udf40-\udfff]|\ud86e[\udc00-\udc1d])", @" $1 "); // 以空格隔開中英字串
                SongStr = Regex.Replace(SongStr, @"^\s*|\s*$", ""); //去除頭尾空白

                if (SongStr != "")
                {
                    List<string> list = new List<string>(Regex.Split(SongStr, @"[\s]+", RegexOptions.None));
                    foreach (string str in list)
                    {
                        DataRow dtrow = dt.NewRow();
                        dtrow["SortIndex"] = list.IndexOf(str);

                        Regex r = new Regex("^[A-Za-z0-9]");
                        if (r.IsMatch(str))
                        {
                            r = new Regex("^[A-Za-z]");
                            if (r.IsMatch(str))
                            {
                                dtrow["Spell"] = str.Substring(0, 1).ToUpper(); // 拼音
                                switch (str.Substring(0, 1).ToUpper())
                                {
                                    case "A":
                                    case "B":
                                    case "C":
                                        dtrow["SpellNum"] = "2"; // 手機輸入
                                        break;
                                    case "D":
                                    case "E":
                                    case "F":
                                        dtrow["SpellNum"] = "3";
                                        break;
                                    case "G":
                                    case "H":
                                    case "I":
                                        dtrow["SpellNum"] = "4";
                                        break;
                                    case "J":
                                    case "K":
                                    case "L":
                                        dtrow["SpellNum"] = "5";
                                        break;
                                    case "M":
                                    case "N":
                                    case "O":
                                        dtrow["SpellNum"] = "6";
                                        break;
                                    case "P":
                                    case "Q":
                                    case "R":
                                    case "S":
                                        dtrow["SpellNum"] = "7";
                                        break;
                                    case "T":
                                    case "U":
                                    case "V":
                                        dtrow["SpellNum"] = "8";
                                        break;
                                    case "W":
                                    case "X":
                                    case "Y":
                                    case "Z":
                                        dtrow["SpellNum"] = "9";
                                        break;
                                }
                            }
                            else
                            {
                                r = new Regex(@"([\u2E80-\u33FF]|[\u4E00-\u9FCC\u3400-\u4DB5\uFA0E\uFA0F\uFA11\uFA13\uFA14\uFA1F\uFA21\uFA23\uFA24\uFA27-\uFA29]|[\ud840-\ud868][\udc00-\udfff]|\ud869[\udc00-\uded6\udf00-\udfff]|[\ud86a-\ud86c][\udc00-\udfff]|\ud86d[\udc00-\udf34\udf40-\udfff]|\ud86e[\udc00-\udc1d])");
                                if (r.IsMatch(SongStr))
                                {
                                    for (int i = 0; i < str.Length; i++)
                                    {
                                        switch (str.Substring(i, 1))
                                        {
                                            case "0":
                                            case "6":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄌ"; // 拼音
                                                break;
                                            case "1":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄧ";
                                                break;
                                            case "2":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄦ";
                                                break;
                                            case "3":
                                            case "4":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄙ";
                                                break;
                                            case "5":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄨ";
                                                break;
                                            case "7":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄑ";
                                                break;
                                            case "8":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄅ";
                                                break;
                                            case "9":
                                                dtrow["Spell"] = dtrow["Spell"] + "ㄐ";
                                                break;
                                        }
                                        dtrow["SpellNum"] = dtrow["SpellNum"] + str.Substring(i, 1); // 手機輸入
                                    }
                                }
                                else
                                {
                                    for (int i = 0; i < str.Length; i++)
                                    {
                                        dtrow["Spell"] = dtrow["Spell"] + str.Substring(i, 1); // 拼音
                                        dtrow["SpellNum"] = dtrow["SpellNum"] + str.Substring(i, 1); // 手機輸入
                                    }
                                }
                            }

                            if (list.IndexOf(str) == 0) dtrow["Stroke"] = "1"; // 筆劃
                            dtrow["PenStyle"] = ""; // 筆形順序
                        }
                        else
                        {
                            if (Global.PhoneticsWordList.IndexOf(str) >= 0)
                            {
                                dtrow["Spell"] = Global.PhoneticsSpellList[Global.PhoneticsWordList.IndexOf(str)]; // 拼音

                                switch (dtrow["Spell"].ToString())
                                {
                                    case "ㄅ":
                                    case "ㄆ":
                                    case "ㄇ":
                                    case "ㄈ":
                                        dtrow["SpellNum"] = "1"; // 手機輸入
                                        break;
                                    case "ㄉ":
                                    case "ㄊ":
                                    case "ㄋ":
                                    case "ㄌ":
                                        dtrow["SpellNum"] = "2";
                                        break;
                                    case "ㄍ":
                                    case "ㄎ":
                                    case "ㄏ":
                                        dtrow["SpellNum"] = "3";
                                        break;
                                    case "ㄐ":
                                    case "ㄑ":
                                    case "ㄒ":
                                        dtrow["SpellNum"] = "4";
                                        break;
                                    case "ㄓ":
                                    case "ㄔ":
                                    case "ㄕ":
                                    case "ㄖ":
                                        dtrow["SpellNum"] = "5";
                                        break;
                                    case "ㄗ":
                                    case "ㄘ":
                                    case "ㄙ":
                                        dtrow["SpellNum"] = "6";
                                        break;
                                    case "ㄚ":
                                    case "ㄛ":
                                    case "ㄜ":
                                    case "ㄝ":
                                        dtrow["SpellNum"] = "7";
                                        break;
                                    case "ㄞ":
                                    case "ㄟ":
                                    case "ㄠ":
                                    case "ㄡ":
                                        dtrow["SpellNum"] = "8";
                                        break;
                                    case "ㄢ":
                                    case "ㄣ":
                                    case "ㄤ":
                                    case "ㄥ":
                                    case "ㄦ":
                                        dtrow["SpellNum"] = "9";
                                        break;
                                    case "ㄧ":
                                    case "ㄨ":
                                    case "ㄩ":
                                        dtrow["SpellNum"] = "0";
                                        break;
                                }

                                if (list.IndexOf(str) == 0) dtrow["Stroke"] = Global.PhoneticsStrokesList[Global.PhoneticsWordList.IndexOf(str)]; // 筆劃
                                dtrow["PenStyle"] = Global.PhoneticsPenStyleList[Global.PhoneticsWordList.IndexOf(str)]; // 筆形順序
                            }
                        }
                        dt.Rows.Add(dtrow);
                    }
                    list.Clear();
                }

                dt.DefaultView.Sort = "SortIndex DESC";
                foreach (DataRow row in dt.AsEnumerable())
                {
                    SpellList[0] = SpellList[0] + row["Spell"].ToString();
                    SpellList[1] = SpellList[1] + row["SpellNum"].ToString();
                    if (row["Stroke"].ToString() != "") SpellList[2] = row["Stroke"].ToString();
                    SpellList[3] = SpellList[3] + row["PenStyle"].ToString();
                }
            }
            if (SpellList[2] == "") SpellList[2] = "0";
            return SpellList;
        }

        #endregion

        #region --- CommonFunc 判斷是否為最愛用戶編號 ---

        public static bool IsUserId(String str)
        {
            Regex r = new Regex(@"^\d{4}$");
            return r.IsMatch(str);
        }

        #endregion

        #region --- CommonFunc 取得最愛用戶列表 ---

        public static DataTable GetFavoriteUserList(int ListTpye)
        {
            Global.FavoriteUserDT = new DataTable();
            DataTable list = new DataTable();
            list.Columns.Add(new DataColumn("Display", typeof(string)));
            list.Columns.Add(new DataColumn("Value", typeof(int)));

            if (Global.CrazyktvDatabaseStatus)
            {
                DataTable dt = new DataTable();
                string SongQuerySqlStr = "select User_Id, User_Name from ktv_User";
                dt = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongQuerySqlStr, "");

                // 上次播放 (####) and 今日播放 (****) are play records, not lists people keep. 9999 is a real list:
                // CrazySongEmpty.mdb ships it named by a date and UltimateKtv shows it among the 我的最愛.
                List<string> removelist = new List<string>() { "####", "****" };
                List<int> RemoveRowsIdxlist = new List<int>();

                var query = from row in dt.AsEnumerable()
                            where removelist.Contains(row.Field<string>("User_Id"))
                            select row;

                if (query.Count<DataRow>() > 0)
                {
                    foreach (DataRow row in query)
                    {
                        RemoveRowsIdxlist.Add(dt.Rows.IndexOf(row));
                    }

                    if (RemoveRowsIdxlist.Count > 0)
                    {
                        for (int i = RemoveRowsIdxlist.Count - 1; i >= 0; i--)
                        {
                            dt.Rows.RemoveAt(RemoveRowsIdxlist[i]);
                        }
                    }
                }


                if (dt.Rows.Count > 0)
                {
                    Global.FavoriteUserDT = dt;
                    foreach (DataRow row in dt.AsEnumerable())
                    {
                        list.Rows.Add(list.NewRow());
                        list.Rows[list.Rows.Count - 1][0] = row["User_Name"].ToString();
                        list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                    }
                }
                else
                {
                    if (ListTpye == 0)
                    {
                        list.Rows.Add(list.NewRow());
                        list.Rows[list.Rows.Count - 1][0] = "無最愛用戶";
                        list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                    }
                }
                dt.Dispose();
            }
            else
            {
                if (ListTpye == 0)
                {
                    list.Rows.Add(list.NewRow());
                    list.Rows[list.Rows.Count - 1][0] = "無最愛用戶";
                    list.Rows[list.Rows.Count - 1][1] = list.Rows.Count;
                }
            }
            return list;
        }

        #endregion

        #region --- CommonFunc 設定檔案屬性 ---

        public static FileAttributes RemoveAttribute(FileAttributes attributes, FileAttributes attributesToRemove)
        {
            return attributes & ~attributesToRemove;
        }

        public static void SetFileTime(string Path, DateTime Time)
        {
            File.SetCreationTime(Path, Time);
            File.SetLastWriteTime(Path, Time);
            File.SetLastAccessTime(Path, Time);
        }

        #endregion

        #region --- CommonFunc 歌曲/歌手統計 ---

        public static List<int> GetSongLangCount(DataTable SongStatisticsDT)
        {
            List<int> SongLangCount = new List<int>() { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

            Parallel.ForEach(Global.CrazyktvSongLangList, (langstr, loopState) =>
            {
                var query = from row in SongStatisticsDT.AsEnumerable()
                            where row.Field<string>("Song_Lang").Equals(langstr)
                            select row;
                if (query.Count<DataRow>() > 0)
                {
                    SongLangCount[Global.CrazyktvSongLangList.IndexOf(langstr)] = query.Count<DataRow>();
                }
                else
                {
                    SongLangCount[Global.CrazyktvSongLangList.IndexOf(langstr)] = 0;
                }
            });

            for (int i = 0; i < 10; i++)
            {
                SongLangCount[10] += SongLangCount[i];
            }
            return SongLangCount;
        }


        /// <summary>
        /// 計算歌庫裡實際存在的歌曲檔案數。
        /// 依資料夾分組,每個資料夾只列舉一次檔案,不對每首歌各呼叫一次 File.Exists (網路磁碟上差很多)。
        /// </summary>
        public static int GetSongFileCount(DataTable SongStatisticsDT)
        {
            Dictionary<string, List<string>> FolderFiles = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            List<string> UncheckedFiles = new List<string>();

            foreach (DataRow row in SongStatisticsDT.Rows)
            {
                string SongFilePath = Path.Combine(row["Song_Path"].ToString(), row["Song_FileName"].ToString());
                string FolderPath, FileName;
                try
                {
                    FolderPath = Path.GetDirectoryName(SongFilePath);
                    FileName = Path.GetFileName(SongFilePath);
                }
                catch
                {
                    UncheckedFiles.Add(SongFilePath);
                    continue;
                }

                if (string.IsNullOrEmpty(FolderPath) || string.IsNullOrEmpty(FileName))
                {
                    UncheckedFiles.Add(SongFilePath);
                    continue;
                }

                if (!FolderFiles.TryGetValue(FolderPath, out List<string> list))
                {
                    list = new List<string>();
                    FolderFiles.Add(FolderPath, list);
                }
                list.Add(FileName);
            }

            int SongFileCount = 0;

            Parallel.ForEach(FolderFiles, (folder, loopState) =>
            {
                int count = 0;
                try
                {
                    if (Directory.Exists(folder.Key))
                    {
                        HashSet<string> ExistFiles = new HashSet<string>(Directory.EnumerateFiles(folder.Key).Select(f => Path.GetFileName(f)), StringComparer.OrdinalIgnoreCase);
                        count = folder.Value.Count(f => ExistFiles.Contains(f));
                    }
                }
                catch
                {
                    // 資料夾無法列舉時,改為逐一檢查
                    count = folder.Value.Count(f => File.Exists(Path.Combine(folder.Key, f)));
                }
                Interlocked.Add(ref SongFileCount, count);
            });

            foreach (string SongFilePath in UncheckedFiles)
            {
                if (File.Exists(SongFilePath)) SongFileCount++;
            }
            return SongFileCount;
        }

        public static List<int> GetSingerTypeCount()
        {
            List<int> SingerTypeCount = new List<int>() { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
            List<int> SingerTypeList = new List<int>();

            foreach (string str in Global.CrazyktvSingerTypeList)
            {
                if (str != "未使用")
                {
                    SingerTypeList.Add(Global.CrazyktvSingerTypeList.IndexOf(str));
                }
            }

            Parallel.ForEach(SingerTypeList, (SingerTypeValue, loopState) =>
            {
                SingerTypeCount[SingerTypeList.IndexOf(SingerTypeValue)] = (SingerTable.Default.IsLibrary) ? SingerMgr.SingerTypeList.Count(x => x == SingerTypeValue.ToString()) : SingerMgr.AllSingerTypeList.Count(x => x == SingerTypeValue.ToString());
            });

            for (int i = 0; i < SingerTypeCount.Count - 1; i++)
            {
                SingerTypeCount[9] += SingerTypeCount[i];
            }
            return SingerTypeCount;
        }

        #endregion

        #region --- CommonFunc 取得 Unicode 編碼 ---

        public static string GetWordUnicode(string word)
        {
            string Unicode;
            byte[] UnicodeByte = Encoding.UTF32.GetBytes(word);
            if (UnicodeByte[2] != 00)
            {
                Unicode = String.Format("{0:X}", UnicodeByte[2]) + String.Format("{0:X2}", UnicodeByte[1]) + String.Format("{0:X2}", UnicodeByte[0]);
            }
            else
            {
                Unicode = String.Format("{0:X2}", UnicodeByte[1]) + String.Format("{0:X2}", UnicodeByte[0]);
            }
            return Unicode;
        }

        #endregion

        #region --- CommonFunc 字寬轉換 ---

        public static string ConvToWide(string input)
        {
            char[] c = input.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] < 127) { c[i] = (char)(c[i] + 65248); }
            }
            return new string(c);
        }

        public static string ConvToNarrow(string input)
        {
            char[] c = input.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] > 65280 && c[i] < 65375) { c[i] = (char)(c[i] - 65248); }
            }
            return new string(c);
        }

        #endregion

        #region --- CommonFunc 取得同義字歌曲列表 ---

        public static List<string> GetSynonymousSongNameList(string SongQueryValue)
        {
            List<string> SynonymousSongNameList = new List<string>();

            string SynonymousWord = string.Join("|", Global.SynonymousWordList);
            List<string> SynonymousWordList = new List<string>(SynonymousWord.Split('|'));

            MatchCollection matches = Regex.Matches(SongQueryValue, @"([\u2E80-\u33FF]|[\u4E00-\u9FCC\u3400-\u4DB5\uFA0E\uFA0F\uFA11\uFA13\uFA14\uFA1F\uFA21\uFA23\uFA24\uFA27-\uFA29]|[\ud840-\ud868][\udc00-\udfff]|\ud869[\udc00-\uded6\udf00-\udfff]|[\ud86a-\ud86c][\udc00-\udfff]|\ud86d[\udc00-\udf34\udf40-\udfff]|\ud86e[\udc00-\udc1d]|[\uac00-\ud7ff])");
            if (matches.Count > 0)
            {
                foreach (Match match in matches)
                {
                    if (SynonymousWordList.IndexOf((match.Value)) >= 0)
                    {
                        foreach (string str in Global.SynonymousWordList)
                        {
                            if (str.Contains(match.Value))
                            {
                                List<string> list = new List<string>(str.Split('|'));
                                foreach (string wordstr in list)
                                {
                                    string SongName = Regex.Replace(SongQueryValue, match.Value, wordstr, RegexOptions.IgnoreCase);
                                    if (SynonymousSongNameList.IndexOf(SongName) < 0 && SongName != SongQueryValue)
                                    {
                                        SynonymousSongNameList.Add(SongName);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return SynonymousSongNameList;
        }

        #endregion

        #region --- CommonFunc 下載檔案 ---

        private static readonly HttpClient SharedHttpClient = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All
        });

        public static MemoryStream Download(string Url)
        {
            MemoryStream mStream = new MemoryStream();

            try
            {
                using (HttpResponseMessage Response = SharedHttpClient.Send(new HttpRequestMessage(HttpMethod.Get, Url), HttpCompletionOption.ResponseHeadersRead))
                {
                    Response.EnsureSuccessStatusCode();

                    using (Stream DataStream = Response.Content.ReadAsStream())
                    {
                        byte[] Databuffer = new byte[8192];
                        int CompletedLength = 0;
                        long TotalDLByte = 0;

                        while ((CompletedLength = DataStream.Read(Databuffer, 0, 8192)) > 0)
                        {
                            TotalDLByte += CompletedLength;
                            mStream.Write(Databuffer, 0, CompletedLength);
                        }
                    }
                }
            }
            catch { }
            return mStream;
        }

        public class CashboxPostData
        {
            public string m { get; set; }
            public string lang { get; set; }
            public string date { get; set; }
        }

        public static string DownloadCashboxData(string Url, string PostStr)
        {
            // Accept-Encoding 由 HttpClientHandler.AutomaticDecompression 自動加入並解壓
            HttpRequestMessage Request = new HttpRequestMessage(HttpMethod.Post, Url);
            Request.Headers.Host = "www.cashboxparty.com";
            Request.Headers.Referrer = new Uri("https://www.cashboxparty.com/Music/KTVMusic.aspx");
            Request.Headers.TryAddWithoutValidation("Origin", "https://www.cashboxparty.com");
            Request.Headers.TryAddWithoutValidation("Accept-Language", "zh-TW,zh;q=0.8,en-US;q=0.5,en;q=0.3");
            Request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
            Request.Headers.TryAddWithoutValidation("Accept", "application/json, text/javascript, */*; q=0.01");
            Request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:83.0) Gecko/20100101 Firefox/83.0");
            Request.Content = new StringContent(PostStr, Encoding.UTF8, "application/x-www-form-urlencoded");

            string result = string.Empty;
            try
            {
                using (Request)
                using (HttpResponseMessage Response = SharedHttpClient.Send(Request))
                {
                    Response.EnsureSuccessStatusCode();

                    using (StreamReader sr = new StreamReader(Response.Content.ReadAsStream()))
                    {
                        result = sr.ReadToEnd();
                    }
                }
            }
            catch { }
            return result;
        }

        #endregion

        #region --- CommonFunc 轉換字串為繁體中文 ---

        public static string ConvToTraditionalChinese(string strSource)
        {
            if (string.IsNullOrEmpty(strSource)) return strSource;

            int LocaleSystemDefault = 0x0800;
            int LcmapTraditionalChinese = 0x04000000;

            byte[] strSourceByte = Encoding.GetEncoding(950).GetBytes(strSource);
            int Result = ChEncAutoDetector.Analyze(strSourceByte);
            if (Result == -1)
            {
                byte[] strDestByte = Encoding.Convert(Encoding.GetEncoding(936), Encoding.UTF8, strSourceByte);
                strSource = Encoding.UTF8.GetString(strDestByte);
            }
            
            var strDest = new StringBuilder(strSource.Length + 1);
            NativeMethods.LCMapString(LocaleSystemDefault, LcmapTraditionalChinese, strSource, -1, strDest, strDest.Capacity);
            return strDest.ToString();
        }

        #endregion

        #region --- CommonFunc 繁簡編碼快篩 ---
        // BIG5 GB2312 繁簡編碼快篩 https://github.com/darkthread/CEAD
        public class ChEncAutoDetector
        {
            /// <summary>
            /// 分析報告
            /// </summary>
            class Report
            {
                //統計解讀為ASCII、符號、常用字、次常用字及亂碼(非有效字元)字數
                public int Ascii, Symbol, Common, Rare, Unknow;
                /// <summary>
                /// 亂碼指標(數值愈大，不是該編碼的機率愈高)
                /// </summary>
                public float BadSmell
                {
                    get
                    {
                        int total = Ascii + Symbol + Common + Rare + Unknow;
                        if (total == 0) return 0;
                        return (float)(Rare + Unknow * 3) / total;
                    }
                }
            }

            //將00-01-02-03格式轉為byte[]
            public static byte[] ParseHexStr(string hex)
            {
                if (string.IsNullOrEmpty(hex)) return new byte[] { };
                var l = (hex.Length + 1) / 3;
                byte[] b = new byte[l];
                int i = 0;
                foreach (string h in hex.Split('-'))
                    b[i++] = Convert.ToByte(h, 16);
                return b;
            }

            /// <summary>
            /// 分析二進位資料為繁體或是簡體
            /// </summary>
            /// <param name="data">二進位內容</param>
            /// <returns>1表示較可能為繁體, -1表示較可能為簡體, 0表無法識別</returns>
            public static int Analyze(byte[] data)
            {
                var resBig5 = AnalyzeBig5(data);
                var resGB = AnalyzeGB2312(data);
                if (resBig5.BadSmell < resGB.BadSmell)
                    return 1;
                else if (resBig5.BadSmell > resGB.BadSmell)
                    return -1;
                else
                    return 0;
            }
            //試著解析成BIG5編碼，取得分析報告
            private static Report AnalyzeBig5(byte[] data)
            {
                Report res = new Report();
                bool isDblBytes = false;
                byte dblByteHi = 0;
                foreach (byte b in data)
                {
                    if (isDblBytes)
                    {
                        if (b >= 0x40 && b <= 0x7e || b >= 0xa1 && b <= 0xfe)
                        {
                            int c = dblByteHi * 0x100 + b;
                            if (c >= 0xa140 && c <= 0xa3bf)
                                res.Symbol++; //符號
                            else if (c >= 0xa440 && c <= 0xc67e)
                                res.Common++; //常用字
                            else if (c >= 0xc940 && c <= 0xf9d5)
                                res.Rare++; //次常用字
                            else
                                res.Unknow++; //無效字元
                        }
                        else
                            res.Unknow++;
                        isDblBytes = false;
                    }
                    else if (b >= 0x80 && b <= 0xfe)
                    {
                        isDblBytes = true;
                        dblByteHi = b;
                    }
                    else if (b < 0x80)
                        res.Ascii++;
                }
                return res;
            }
            //試著解析成GB2312，取得分析報告
            private static Report AnalyzeGB2312(byte[] data)
            {
                Report res = new Report();
                bool isDblBytes = false;
                byte dblByteHi = 0;
                foreach (byte b in data)
                {
                    if (isDblBytes)
                    {
                        if (b >= 0xa1 && b <= 0xfe)
                        {
                            if (dblByteHi >= 0xa1 && dblByteHi <= 0xa9)
                                res.Symbol++; //符號
                            else if (dblByteHi >= 0xb0 && dblByteHi <= 0xd7)
                                res.Common++; //一級漢字(常用字)
                            else if (dblByteHi >= 0xd8 && dblByteHi <= 0xf7)
                                res.Rare++; //二級漢字(次常用字)
                            else
                                res.Unknow++; //無效字元
                        }
                        else
                            res.Unknow++; //無效字元
                        isDblBytes = false;
                    }
                    else if (b >= 0xa1 && b <= 0xf7)
                    {
                        isDblBytes = true;
                        dblByteHi = b;
                    }
                    else if (b < 0x80)
                        res.Ascii++;
                }
                return res;
            }
        }

        #endregion

        #region --- CommonFunc 檢查管理員身份 ---

        public static bool IsAdministrator()
        {
            WindowsIdentity identity = WindowsIdentity.GetCurrent();
            WindowsPrincipal principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }

        #endregion

        #region --- CommonFunc 比對錢櫃歌曲 ---

        public static string GetFuzzyMatchResult(string MatchType, string MatchData, List<string> MatchList)
        {
            string result = string.Empty;
            List<string> FindResultList = new List<string>();

            switch (MatchType)
            {
                case "UserSong":
                case "CashboxLang":
                    FindResultList = MatchList.FindAll(SongInfo => MatchData.Contains(SongInfo));
                    if (FindResultList.Count > 0)
                    {
                        MatchCollection matches;
                        foreach (string FindResult in FindResultList)
                        {
                            matches = Regex.Matches(FindResult, @"[\{\(\[｛（［【].+?[】］）｝\]\)\}]", RegexOptions.IgnoreCase);
                            if (matches.Count > 0)
                            {
                                int i = MatchList.IndexOf(FindResultList[FindResultList.IndexOf(FindResult)]);
                                string RemoveStr = MatchData.Replace(MatchList[i], "");
                                result = (RemoveStr != "") ? MatchData.Replace(RemoveStr, "") : MatchData;
                                break;
                            }
                        }
                    }
                    break;
                case "CashboxSong":
                    FindResultList = MatchList.FindAll(SongInfo => MatchData.Equals(SongInfo));
                    if (FindResultList.Count > 0)
                    {
                        MatchCollection matches;
                        foreach (string FindResult in FindResultList)
                        {
                            matches = Regex.Matches(FindResult, @"[\{\(\[｛（［【].+?[】］）｝\]\)\}]", RegexOptions.IgnoreCase);
                            if (matches.Count > 0)
                            {
                                result = MatchData;
                                break;
                            }
                        }
                    }
                    break;
            }
            FindResultList.Clear();
            return result;
        }

        public static string GetFuzzyMatchStr(string MatchType, string SongLang, string SongSinger, string SongSongName, bool MatchGroupSinger, string MatchSinger)
        {
            string result = string.Empty;
            string findresult = string.Empty;
            string SongData;
            Regex HasWideChar = new Regex("[\x21-\x7E\xFF01-\xFF5E]");
            
            string SongSingerFuzzyStr = Regex.Replace(SongSinger, @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
            string SongSongNameFuzzyStr = Regex.Replace(SongSongName, @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
            if (HasWideChar.IsMatch(SongSongNameFuzzyStr)) SongSongNameFuzzyStr = CommonFunc.ConvToNarrow(SongSongNameFuzzyStr);

            switch (MatchType)
            {
                case "UserSong":
                    result = SongLang + "|" + SongSingerFuzzyStr + "|" + SongSongNameFuzzyStr;

                    SongData = SongLang + "|" + Regex.Replace(SongSinger, @"\s", "") + "|" + Regex.Replace(SongSongName, @"\s", "");
                    findresult = GetFuzzyMatchResult(MatchType, SongData, Global.CashboxFullMatchSongList);
                    if (findresult == "")
                    {
                        if (Global.GroupSingerLowCaseList.IndexOf(SongSinger) >= 0)
                        {
                            int SingerGroupId = Global.GroupSingerIdList[Global.GroupSingerLowCaseList.IndexOf(SongSinger)];
                            List<string> GroupSingerList = new List<string>(Global.SingerGroupList[SingerGroupId].Split(','));
                            if (GroupSingerList.Count > 0)
                            {
                                string GroupSongData;
                                foreach (string GroupSinger in GroupSingerList)
                                {
                                    string GroupSingerName = GroupSinger.ToLower();
                                    if (GroupSingerName != SongSinger)
                                    {
                                        GroupSongData = SongLang + "|" + Regex.Replace(GroupSingerName, @"\s", "") + "|" + Regex.Replace(SongSongName, @"\s", "");
                                        findresult = GetFuzzyMatchResult(MatchType, GroupSongData, Global.CashboxFullMatchSongList);
                                    }
                                }
                                GroupSingerList.Clear();
                            }
                        }
                        else
                        {
                            SongData = SongLang + "|" + SongSingerFuzzyStr + "|" + Regex.Replace(SongSongName, @"\s", "");
                            findresult = GetFuzzyMatchResult(MatchType, SongData, Global.CashboxFullMatchSongList);
                        }
                    }
                    break;
                case "CashboxSong":
                    result = SongLang + "|" + SongSingerFuzzyStr + "|" + SongSongNameFuzzyStr;

                    SongData = SongLang + "|" + Regex.Replace(SongSinger, @"\s", "") + "|" + Regex.Replace(SongSongName, @"\s", "");
                    findresult = GetFuzzyMatchResult(MatchType, SongData, Global.CashboxFullMatchSongList);
                    break;
                case "CashboxLang":
                    result = SongSingerFuzzyStr + "|" + SongSongNameFuzzyStr;

                    SongData = Regex.Replace(SongSinger, @"\s", "") + "|" + Regex.Replace(SongSongName, @"\s", "");
                    findresult = GetFuzzyMatchResult(MatchType, SongData, Global.CashboxFullAnalysisSongList);
                    if (findresult == "")
                    {
                        SongData = SongSingerFuzzyStr + "|" + Regex.Replace(SongSongName, @"\s", "");
                        findresult = GetFuzzyMatchResult(MatchType, SongData, Global.CashboxFullAnalysisSongList);
                    }
                    break;
            }
            return (findresult == "") ? result : findresult;
        }

        public static List<string> GetFuzzyMatchList(string MatchType, string SongLang, string SongSongName)
        {
            List<string> result = new List<string>();
            Regex HasWideChar = new Regex("[\x21-\x7E\xFF01-\xFF5E]");
            string SongSongNameFuzzyStr = Regex.Replace(SongSongName, @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
            if (HasWideChar.IsMatch(SongSongNameFuzzyStr)) SongSongNameFuzzyStr = CommonFunc.ConvToNarrow(SongSongNameFuzzyStr);

            switch (MatchType)
            {
                case "CashboxSong":
                    result = new List<string>() { SongLang, SongSongNameFuzzyStr };
                    break;
                case "CashboxLang":
                    result = new List<string>() { SongSongNameFuzzyStr };
                    break;
            }
            return result;
        }

        public static bool MatchGroupSinger(int MatchCount, string MatchString, List<string> MatchList)
        {
            var SingerList = GetChorusSingerList(MatchString);
            int SingerCount = 0;
            foreach (string singer in SingerList)
            {
                if (singer.EqualsCount(1, MatchList.ToArray()))
                    SingerCount += 1;
            }
            SingerList.Clear();

            return (SingerCount == MatchCount) ? true : false;
        }

        public static int MatchCashboxSong(string MatchType, DataRow row, string SongLang, string SongSinger, string SongSongName, List<string> SongDataLowCaseList, List<string> SongDataFuzzyList)
        {
            int MatchResult = -1;
            bool MatchSongStatus = false;

            string SongData = string.Empty;
            string SongDataFuzzyMatch = string.Empty;
            
            switch (MatchType)
            {
                case "CashboxSong":
                    SongLang = row["Song_Lang"].ToString().ToLower();
                    SongSinger = row["Song_Singer"].ToString().ToLower();
                    SongSongName = row["Song_SongName"].ToString().ToLower();
                    SongData = SongLang + "|" + SongSinger + "|" + SongSongName;
                    SongDataFuzzyMatch = GetFuzzyMatchStr(MatchType, SongLang, SongSinger, SongSongName, false, "");
                    break;
                case "CashboxLang":
                    SongSinger = SongSinger.ToLower();
                    SongSongName = SongSongName.ToLower();
                    SongData = SongSinger + "|" + SongSongName;
                    SongDataFuzzyMatch = GetFuzzyMatchStr(MatchType, SongLang, SongSinger, SongSongName, false, "");
                    break;
            }

            if (SongDataLowCaseList.IndexOf(SongData) >= 0 || SongDataFuzzyList.IndexOf(SongDataFuzzyMatch) >= 0)
            {
                if (SongDataLowCaseList.IndexOf(SongData) >= 0)
                {
                    MatchResult = SongDataLowCaseList.IndexOf(SongData);
                    MatchSongStatus = true;
                }
                else if (SongDataFuzzyList.IndexOf(SongDataFuzzyMatch) >= 0)
                {
                    MatchResult = SongDataFuzzyList.IndexOf(SongDataFuzzyMatch);
                    MatchSongStatus = true;
                }
            }
            else
            {
                if (Global.GroupSingerLowCaseList.IndexOf(SongSinger) >= 0)
                {
                    int SingerGroupId = Global.GroupSingerIdList[Global.GroupSingerLowCaseList.IndexOf(SongSinger)];
                    List<string> GroupSingerList = new List<string>(Global.SingerGroupList[SingerGroupId].Split(','));
                    if (GroupSingerList.Count > 0)
                    {
                        foreach (string GroupSinger in GroupSingerList)
                        {
                            string GroupSingerName = GroupSinger.ToLower();
                            if (GroupSingerName != SongSinger)
                            {
                                switch (MatchType)
                                {
                                    case "CashboxSong":
                                        SongData = SongLang + "|" + GroupSingerName + "|" + SongSongName;
                                        SongDataFuzzyMatch = GetFuzzyMatchStr(MatchType, SongLang, GroupSingerName, SongSongName, true, SongSinger);
                                        break;
                                    case "CashboxLang":
                                        SongData = GroupSingerName + "|" + SongSongName;
                                        SongDataFuzzyMatch = GetFuzzyMatchStr(MatchType, SongLang, GroupSingerName, SongSongName, true, SongSinger);
                                        break;
                                }
                            }

                            if (SongDataLowCaseList.IndexOf(SongData) >= 0 || SongDataFuzzyList.IndexOf(SongDataFuzzyMatch) >= 0)
                            {
                                if (SongDataLowCaseList.IndexOf(SongData) >= 0)
                                {
                                    MatchResult = SongDataLowCaseList.IndexOf(SongData);
                                    MatchSongStatus = true;
                                }
                                else if (SongDataFuzzyList.IndexOf(SongDataFuzzyMatch) >= 0)
                                {
                                    MatchResult = SongDataFuzzyList.IndexOf(SongDataFuzzyMatch);
                                    MatchSongStatus = true;
                                }
                                break;
                            }
                        }
                        GroupSingerList.Clear();
                    }
                }
            }

            if (!MatchSongStatus && SongSinger.Contains("&")) //合唱歌曲
            {
                List<string> ChorusSongDatalist = new List<string>();
                List<string> ChorusSongDataFuzzyMatchlist = new List<string>();
                List<string> ChorusGroupSongDatalist = new List<string>();
                List<string> ChorusGroupSongDataFuzzyMatchlist = new List<string>();

                string SongSongNameFuzzyStr = Regex.Replace(SongSongName, @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");

                switch (MatchType)
                {
                    case "CashboxSong":
                        ChorusSongDatalist = new List<string>() { SongLang, SongSongName };
                        ChorusSongDataFuzzyMatchlist = GetFuzzyMatchList(MatchType, SongLang, SongSongName);
                        ChorusGroupSongDatalist = new List<string>() { SongLang, SongSongName };
                        ChorusGroupSongDataFuzzyMatchlist = GetFuzzyMatchList(MatchType, SongLang, SongSongName);
                        break;
                    case "CashboxLang":
                        ChorusSongDatalist = new List<string>() { SongSongName };
                        ChorusSongDataFuzzyMatchlist = GetFuzzyMatchList(MatchType, SongLang, SongSongName);
                        ChorusGroupSongDatalist = new List<string>() { SongSongName };
                        ChorusGroupSongDataFuzzyMatchlist = GetFuzzyMatchList(MatchType, SongLang, SongSongName);
                        break;
                }

                ChorusSongSingerStatus SingerStatus = GetChorusSongSingerStatus(SongSinger);
                ChorusSongSingerStatus MatchSingerStatus = new ChorusSongSingerStatus();
                if (SingerStatus.SongDataSingerList.Count > 0)
                {
                    ChorusSongDatalist.AddRange(SingerStatus.SongDataSingerList);
                    ChorusSongDataFuzzyMatchlist.AddRange(SingerStatus.SongDataSingerFuzzyList);
                }

                // 比對合唱歌手
                List<string> FindResultList = new List<string>();
                if (SingerStatus.ChorusSingerList.Count > 0 && !MatchSongStatus)
                {
                    FindResultList = SongDataLowCaseList.FindAll(SongInfo => SongInfo.ContainsAll(ChorusSongDatalist.ToArray()));
                    if (FindResultList.Count > 0)
                    {
                        foreach (string FindResult in FindResultList)
                        {
                            List<string> list = new List<string>(FindResult.Split('|'));
                            switch (MatchType)
                            {
                                case "CashboxSong":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[1]);
                                    if (MatchSingerStatus.ChorusSongSingerCount == SingerStatus.ChorusSongSingerCount)
                                    {
                                        if (list[1].ContainsAll(SingerStatus.ChorusSingerList.ToArray()) && list[2] == SongSongName)
                                        {
                                            MatchResult = (SongDataLowCaseList.IndexOf(FindResult) >= 0) ? SongDataLowCaseList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                    }
                                    break;
                                case "CashboxLang":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[0]);
                                    if (MatchSingerStatus.ChorusSongSingerCount == SingerStatus.ChorusSongSingerCount)
                                    {
                                        if (list[0].ContainsAll(SingerStatus.ChorusSingerList.ToArray()) && list[1] == SongSongName)
                                        {
                                            MatchResult = (SongDataLowCaseList.IndexOf(FindResult) >= 0) ? SongDataLowCaseList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                    }
                                    break;
                            }
                            list.Clear();
                            if (MatchSongStatus) break;
                        }
                    }
                    FindResultList.Clear();
                }

                if (SingerStatus.ChorusSingerList.Count > 0 && !MatchSongStatus)
                {
                    FindResultList = SongDataFuzzyList.FindAll(SongInfo => SongInfo.ContainsAll(ChorusSongDataFuzzyMatchlist.ToArray()));
                    if (FindResultList.Count > 0)
                    {
                        foreach (string FindResult in FindResultList)
                        {
                            List<string> list = new List<string>(FindResult.Split('|'));
                            switch (MatchType)
                            {
                                case "CashboxSong":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[1]);
                                    if (MatchSingerStatus.ChorusSongSingerCount == SingerStatus.ChorusSongSingerCount)
                                    {
                                        if (list[1].ContainsAll(SingerStatus.ChorusSingerFuzzyList.ToArray()) && list[2] == SongSongNameFuzzyStr)
                                        {
                                            MatchResult = (SongDataFuzzyList.IndexOf(FindResult) >= 0) ? SongDataFuzzyList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                    }
                                    break;
                                case "CashboxLang":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[0]);
                                    if (MatchSingerStatus.ChorusSongSingerCount == SingerStatus.ChorusSongSingerCount)
                                    {
                                        if (list[0].ContainsAll(SingerStatus.ChorusSingerFuzzyList.ToArray()) && list[1] == SongSongNameFuzzyStr)
                                        {
                                            MatchResult = (SongDataFuzzyList.IndexOf(FindResult) >= 0) ? SongDataFuzzyList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                    }
                                    break;
                            }
                            list.Clear();
                            if (MatchSongStatus) break;
                        }
                    }
                    FindResultList.Clear();
                }

                if (SingerStatus.MatchChorusGroupSongSinger && !MatchSongStatus)
                {
                    FindResultList = SongDataLowCaseList.FindAll(SongInfo => SongInfo.ContainsAll(ChorusGroupSongDatalist.ToArray()));
                    if (FindResultList.Count > 0)
                    {
                        foreach (string FindResult in FindResultList)
                        {
                            List<string> list = new List<string>(FindResult.Split('|'));
                            switch (MatchType)
                            {
                                case "CashboxSong":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[1]);
                                    if (MatchSingerStatus.ChorusGroupSongSingerCount == SingerStatus.ChorusGroupSongSingerCount)
                                    {
                                        if (list[1].ContainsCount(SingerStatus.ChorusGroupSongSingerCount, SingerStatus.ChorusGroupSingerList.ToArray()) && list[2] == SongSongName)
                                        {
                                            MatchResult = (SongDataLowCaseList.IndexOf(FindResult) >= 0) ? SongDataLowCaseList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                        else if (list[2] == SongSongName)
                                        {
                                            if (MatchGroupSinger(SingerStatus.ChorusGroupSongSingerCount, list[1], SingerStatus.ChorusGroupSingerList))
                                            {
                                                MatchResult = (SongDataLowCaseList.IndexOf(FindResult) >= 0) ? SongDataLowCaseList.IndexOf(FindResult) : -1;
                                                MatchSongStatus = true;
                                            }
                                        }
                                    }
                                    break;
                                case "CashboxLang":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[0]);
                                    if (MatchSingerStatus.ChorusGroupSongSingerCount == SingerStatus.ChorusGroupSongSingerCount)
                                    {
                                        if (list[0].ContainsCount(SingerStatus.ChorusGroupSongSingerCount, SingerStatus.ChorusGroupSingerList.ToArray()) && list[1] == SongSongName)
                                        {
                                            MatchResult = (SongDataLowCaseList.IndexOf(FindResult) >= 0) ? SongDataLowCaseList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                        else if (list[1] == SongSongName)
                                        {
                                            if (MatchGroupSinger(SingerStatus.ChorusGroupSongSingerCount, list[0], SingerStatus.ChorusGroupSingerList))
                                            {
                                                MatchResult = (SongDataLowCaseList.IndexOf(FindResult) >= 0) ? SongDataLowCaseList.IndexOf(FindResult) : -1;
                                                MatchSongStatus = true;
                                            }
                                        }
                                    }
                                    break;
                            }
                            list.Clear();
                            if (MatchSongStatus) break;
                        }
                    }
                    FindResultList.Clear();
                }

                if (SingerStatus.MatchChorusGroupSongSinger && !MatchSongStatus)
                {
                    FindResultList = SongDataFuzzyList.FindAll(SongInfo => SongInfo.ContainsAll(ChorusGroupSongDataFuzzyMatchlist.ToArray()));
                    if (FindResultList.Count > 0)
                    {
                        foreach (string FindResult in FindResultList)
                        {
                            List<string> list = new List<string>(FindResult.Split('|'));
                            switch (MatchType)
                            {
                                case "CashboxSong":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[1]);
                                    if (MatchSingerStatus.ChorusGroupSongSingerCount == SingerStatus.ChorusGroupSongSingerCount)
                                    {
                                        if (list[1].ContainsCount(SingerStatus.ChorusGroupSongSingerCount, SingerStatus.ChorusGroupSingerFuzzyList.ToArray()) && list[2] == SongSongNameFuzzyStr)
                                        {
                                            MatchResult = (SongDataFuzzyList.IndexOf(FindResult) >= 0) ? SongDataFuzzyList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                        else if (list[2] == SongSongNameFuzzyStr)
                                        {
                                            if (MatchGroupSinger(SingerStatus.ChorusGroupSongSingerCount, list[1], SingerStatus.ChorusGroupSingerFuzzyList))
                                            {
                                                MatchResult = (SongDataFuzzyList.IndexOf(FindResult) >= 0) ? SongDataFuzzyList.IndexOf(FindResult) : -1;
                                                MatchSongStatus = true;
                                            }
                                        }
                                    }
                                    break;
                                case "CashboxLang":
                                    MatchSingerStatus = GetChorusSongSingerStatus(list[0]);
                                    if (MatchSingerStatus.ChorusGroupSongSingerCount == SingerStatus.ChorusGroupSongSingerCount)
                                    {
                                        if (list[0].ContainsCount(SingerStatus.ChorusGroupSongSingerCount, SingerStatus.ChorusGroupSingerFuzzyList.ToArray()) && list[1] == SongSongNameFuzzyStr)
                                        {
                                            MatchResult = (SongDataFuzzyList.IndexOf(FindResult) >= 0) ? SongDataFuzzyList.IndexOf(FindResult) : -1;
                                            MatchSongStatus = true;
                                        }
                                        else if (list[1] == SongSongNameFuzzyStr)
                                        {
                                            if (MatchGroupSinger(SingerStatus.ChorusGroupSongSingerCount, list[0], SingerStatus.ChorusGroupSingerFuzzyList))
                                            {
                                                MatchResult = (SongDataFuzzyList.IndexOf(FindResult) >= 0) ? SongDataFuzzyList.IndexOf(FindResult) : -1;
                                                MatchSongStatus = true;
                                            }
                                        }
                                    }
                                    break;
                            }
                            list.Clear();
                            if (MatchSongStatus) break;
                        }
                    }
                    FindResultList.Clear();
                }
                ChorusGroupSongDatalist.Clear();
                ChorusSongDatalist.Clear();
                ChorusGroupSongDataFuzzyMatchlist.Clear();
                ChorusSongDataFuzzyMatchlist.Clear();
            }

            return MatchResult;
        }

        #endregion

        #region --- CommonFunc 取得上層資料夾 ---

        public static string GetParentDirectoryPath(string folderPath, int levels)
        {
            string result = Regex.Replace(folderPath, @"\\$", "");
            for (int i = 0; i < levels; i++)
            {
                if (Directory.GetParent(result) != null)
                {
                    result = Directory.GetParent(result).FullName;
                }
                else
                {
                    return result;
                }
            }
            return result;
        }

        #endregion

        #region --- CommonFunc 比對重複歌曲 ---

        public class DupSongStatus
        {
            public bool IsDupSong { get; set; }
            public int DupSongIndex { get; set; }
        }

        /// <summary>
        /// Whether the song duplicates one in <paramref name="SongDataLowCaseList"/> ("語系|歌手|歌名|歌曲類別" texts), as
        /// 重複歌曲 (<see cref="DuplicateSongKey.Rule.Full"/>) defines it; <c>DupSongIndex</c> is the first one's position.
        /// </summary>
        public static DupSongStatus IsDupSong(string SongLang, string SongSinger, int SongSingerType, string SongSongName, string SongSongType, List<string> SongDataLowCaseList)
        {
            List<int> found = DuplicateSongKey.Index.For(SongDataLowCaseList).Find(SongLang, SongSinger, SongSongName, SongSongType);
            return new DupSongStatus { IsDupSong = found.Count > 0, DupSongIndex = (found.Count > 0) ? found[0] : -1 };
        }

        #endregion

        #region --- CommonFunc 取得合唱歌手狀態 ---

        public class ChorusSongSingerStatus
        {
            public List<string> SongDataSingerList { get; set; }
            public List<string> SongDataSingerFuzzyList { get; set; }
            public List<string> ChorusSingerList { get; set; }
            public List<string> ChorusGroupSingerList { get; set; }
            public List<string> ChorusSingerFuzzyList { get; set; }
            public List<string> ChorusGroupSingerFuzzyList { get; set; }
            public int ChorusSongSingerCount { get; set; }
            public int ChorusGroupSongSingerCount { get; set; }
            public bool MatchChorusGroupSongSinger { get; set; }
        }

        public static ChorusSongSingerStatus GetChorusSongSingerStatus(string SongSinger)
        {
            ChorusSongSingerStatus result = new ChorusSongSingerStatus
            {
                SongDataSingerList = new List<string>(),
                SongDataSingerFuzzyList = new List<string>(),
                ChorusSingerList = new List<string>(),
                ChorusGroupSingerList = new List<string>(),
                ChorusSingerFuzzyList = new List<string>(),
                ChorusGroupSingerFuzzyList = new List<string>(),
                ChorusSongSingerCount = 0,
                ChorusGroupSongSingerCount = 0,
                MatchChorusGroupSongSinger = false
            };

            string ChorusSongSingerName = SongSinger;
            List<string> list = CommonFunc.GetChorusSingerList(ChorusSongSingerName);
            foreach (string str in list)
            {
                string SingerStr = (Regex.Replace(str, @"^\s*|\s*$", "")).ToLower(); //去除頭尾空白
                if (result.SongDataSingerList.IndexOf(SingerStr) < 0) result.SongDataSingerList.Add(SingerStr);
                if (result.ChorusSingerList.IndexOf(SingerStr) < 0) result.ChorusSingerList.Add(SingerStr);

                string FuzzySingerStr = Regex.Replace(SingerStr, @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
                if (result.SongDataSingerFuzzyList.IndexOf(FuzzySingerStr) < 0) result.SongDataSingerFuzzyList.Add(FuzzySingerStr);
                if (result.ChorusSingerFuzzyList.IndexOf(FuzzySingerStr) < 0) result.ChorusSingerFuzzyList.Add(FuzzySingerStr);
                result.ChorusSongSingerCount++;

                if (Global.GroupSingerLowCaseList.IndexOf(SingerStr) >= 0)
                {
                    int SingerGroupId = Global.GroupSingerIdList[Global.GroupSingerLowCaseList.IndexOf(SingerStr)];
                    List<string> GroupSingerList = new List<string>(Global.SingerGroupList[SingerGroupId].Split(','));
                    if (GroupSingerList.Count > 0)
                    {
                        foreach (string GroupSingerName in GroupSingerList)
                        {
                            if (result.ChorusGroupSingerList.IndexOf(GroupSingerName.ToLower()) < 0) result.ChorusGroupSingerList.Add(GroupSingerName.ToLower());

                            string FuzzyGroupSingerName = Regex.Replace(GroupSingerName.ToLower(), @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
                            if (result.ChorusGroupSingerFuzzyList.IndexOf(FuzzyGroupSingerName) < 0) result.ChorusGroupSingerFuzzyList.Add(FuzzyGroupSingerName);
                        }
                        result.ChorusGroupSongSingerCount++;
                        result.MatchChorusGroupSongSinger = true;
                        GroupSingerList.Clear();
                    }
                }
                else
                {
                    if (result.ChorusGroupSingerList.IndexOf(SingerStr) < 0) result.ChorusGroupSingerList.Add(SingerStr);
                    string FuzzyGroupSingerName = Regex.Replace(SingerStr.ToLower(), @"\s?[\{\(\[｛（［【].+?[】］）｝\]\)\}]\s?|\s|" + Global.CashboxNonSymbolList, "");
                    if (result.ChorusGroupSingerFuzzyList.IndexOf(FuzzyGroupSingerName) < 0) result.ChorusGroupSingerFuzzyList.Add(FuzzyGroupSingerName);
                    result.ChorusGroupSongSingerCount++;
                }
            }
            return result;
        }

        #endregion

        #region --- CommonFunc 取得合唱歌手列表 ---

        public static List<string> GetChorusSingerList(string SingerString)
        {
            string SingerName = SingerString.ToString();

            // 特殊歌手及歌曲名稱處理
            List<string> list = new List<string>(Regex.Split(Global.SongAddSpecialStr, @"\|", RegexOptions.IgnoreCase));
            foreach (string str in list)
            {
                SingerName = Regex.Replace(SingerName, Regex.Escape(str), "%%" + str + "%%", RegexOptions.IgnoreCase);
            }
            list.Clear();

            string[] singers = Regex.Split(SingerName, "[&+](?=(?:[^%]*%%[^%]*%%)*(?![^%]*%%))", RegexOptions.None);
            list = new List<string>();
            foreach (string singer in singers)
            {
                list.Add(Regex.Replace(singer, @"%%|^\s*|\s*$", ""));
            }
            return list;
        }

        #endregion

        #region --- CommonFunc 偵測系統是否安裝 .NET Framework 4.5 以上版本 ---

        public static bool CheckFor45PlusVersion()
        {
            if (Environment.OSVersion.Version.Major < 6) return false;
            
            string subkey = (Environment.Is64BitOperatingSystem) ? @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full\" : @"SOFTWARE\Wow6432Node\Microsoft\NET Framework Setup\NDP\v4\Full\";
            using (var ndpKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey(subkey))
            {
                if (ndpKey != null && ndpKey.GetValue("Release") != null)
                {
                    if ((int)ndpKey.GetValue("Release") >= 378389) return true;
                }
            }
            return false;
        }

        #endregion

        #region --- CommonFunc JSON 字串轉 DataTable ---

        public static DataTable JSONtoDataTable(string jsonString)
        {
            try
            {
                var table = JsonConvert.DeserializeObject<System.Data.DataTable>(jsonString);
                return (DataTable)table;
            }
            catch { return null; }
        }

        #endregion

        #region --- CommonFunc DataTable轉 JSON 字串 ---

        public static string DataTabletoJSON(DataTable dt)
        {
            try
            {
                var jsonString = JsonConvert.SerializeObject(dt, Formatting.Indented, new DataTableConverter());
                return jsonString;
            }
            catch { return null; }
        }

        #endregion

        #region --- CommonFunc 物件轉存 JSON 檔 ---

        public static void ObjtoJSONFile(object obj, string file)
        {
            StreamWriter sw = File.CreateText(file);
            try
            {
                using (JsonTextWriter writer = new JsonTextWriter(sw))
                {
                    writer.Formatting = Formatting.Indented;
                    writer.Indentation = 4;
                    JsonSerializer jsonSerializer = new JsonSerializer();
                    jsonSerializer.Serialize(writer, obj);
                    sw = null;
                }
            }
            finally
            {
                sw?.Dispose();
            }
        }

        #endregion


    }
}
