using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CrazyKTV_SongMgr
{

    public partial class MainForm : Form
    {
        
        #region --- SongQuery 列表欄位格式 ---

        private void SongQuery_DataGridView_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (SongQuery_IsYoutubeMode)
            {
                SongQuery_YoutubeCellFormatting(e);
                return;
            }

            int val;
            string valStr;
            string ColumnName = SongQuery_DataGridView.Columns[e.ColumnIndex].Name;
            if ((ColumnName == "Song_SingerType" || ColumnName == "Song_Track") && SongQuery_IsYoutubeFavoriteRow(e.RowIndex))
            {
                // A YouTube 我的最愛 has no 歌手類別 or ktv_Song 聲道.
                e.Value = "";
                e.FormattingApplied = true;
                return;
            }

            switch (ColumnName)
            {
                case "Song_SingerType":
                    val = Convert.ToInt32(e.Value);
                    valStr = CommonFunc.GetSingerTypeStr(val, 1, "null");
                    e.Value = valStr;
                    e.FormattingApplied = true;
                    break;
                case "Song_Track":
                    val = Convert.ToInt32(e.Value);
                    valStr = CommonFunc.GetSongTrackStr(val, 0, "null");
                    e.Value = valStr;
                    e.FormattingApplied = true;
                    break;
                case "Song_CreatDate":
                    e.Value = DateTime.Parse(e.Value.ToString()).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
                    e.FormattingApplied = true;
                    break;
                case "Song_Id":
                case "Song_WordCount":
                case "Song_MB":
                case "Song_FullPath":
                    e.CellStyle.ForeColor = Color.Blue;
                    break;
            }
        }

        #endregion

        #region --- SongQuery 列表滑鼠點擊事件 ---

        private void SongQuery_DataGridView_CellMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if ((e.RowIndex < 0) || (e.ColumnIndex < 0)) return;

            if (SongQuery_IsYoutubeMode)
            {
                if (e.Button == MouseButtons.Right) SongQuery_YoutubeShowContextMenu(e);
                return;
            }

            if (e.Button == MouseButtons.Right)
            {
                ContextMenuStrip GridView_ContextMenu;
                ToolStripMenuItem[] GridView_ContextMenuItem;
                string valStr = "";

                if (SongQuery_EditMode_CheckBox.Checked == true && SongQuery_IsYoutubeFavoriteRow(e.RowIndex)) // 編輯模式下的 YouTube 我的最愛
                {
                    SongQuery_YoutubeFavoriteShowContextMenu(e.RowIndex);
                }
                else if (SongQuery_EditMode_CheckBox.Checked == true) // 編輯模式
                {
                    if (!SongQuery_DataGridView.Rows[e.RowIndex].Selected) SongQuery_DataGridView.CurrentCell = SongQuery_DataGridView.Rows[e.RowIndex].Cells[e.ColumnIndex];

                    if (SongQuery_DataGridView.SelectedRows.Count > 1)
                    {
                        GridView_ContextMenu = new ContextMenuStrip();
                        int ContextMenuCount = Convert.ToInt32(SongQuery.GetContextMenuStr(0, 0, true));
                        if (Global.FavoriteUserDT.Rows.Count > 0) { GridView_ContextMenuItem = new ToolStripMenuItem[ContextMenuCount + 1]; } else { GridView_ContextMenuItem = new ToolStripMenuItem[ContextMenuCount]; }

                        for (int i = 0; i < ContextMenuCount; i++)
                        {
                            valStr = SongQuery.GetContextMenuStr(i, 0, false);
                            GridView_ContextMenuItem[i] = new ToolStripMenuItem(valStr);
                            GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[i]);
                            GridView_ContextMenuItem[i].Click += new EventHandler(SongQuery_DataGridView_ContextMenuItem_RightClick);
                        }

                        if (Global.FavoriteUserDT.Rows.Count > 0)
                        {
                            GridView_ContextMenuItem[1] = new ToolStripMenuItem("加入我的最愛");
                            ToolStripMenuItem[] GridView_ContextMenuSubItem = new ToolStripMenuItem[Global.FavoriteUserDT.Rows.Count];

                            foreach (DataRow row in Global.FavoriteUserDT.AsEnumerable())
                            {
                                GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)] = new ToolStripMenuItem(row["User_Name"].ToString());
                                GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)].Click += new EventHandler(SongQuery_DataGridView_FavoriteUserContextMenuItem_RightClick);
                                GridView_ContextMenuItem[1].DropDown.Items.Add(GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)]);
                            }
                            EnableDropDownMouseWheelScroll(GridView_ContextMenuItem[1].DropDown);
                            GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[1]);
                        }
                        SongQuery_AddFavoriteRemoveMenuItem(GridView_ContextMenu);
                        GridView_ContextMenu.Show(MousePosition.X, MousePosition.Y);
                    }
                    else
                    {
                        GridView_ContextMenu = new ContextMenuStrip();
                        int ContextMenuCount = Convert.ToInt32(SongQuery.GetContextMenuStr(0, 1, true));
                        if (Global.FavoriteUserDT.Rows.Count > 0) { GridView_ContextMenuItem = new ToolStripMenuItem[ContextMenuCount + 1]; } else { GridView_ContextMenuItem = new ToolStripMenuItem[ContextMenuCount]; }

                        for (int i = 0; i < ContextMenuCount; i++)
                        {
                            valStr = SongQuery.GetContextMenuStr(i, 1, false);
                            GridView_ContextMenuItem[i] = new ToolStripMenuItem(valStr);
                            GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[i]);
                            GridView_ContextMenuItem[i].Click += new EventHandler(SongQuery_DataGridView_ContextMenuItem_RightClick);
                        }

                        if (Global.FavoriteUserDT.Rows.Count > 0)
                        {
                            GridView_ContextMenuItem[3] = new ToolStripMenuItem("加入我的最愛");
                            ToolStripMenuItem[] GridView_ContextMenuSubItem = new ToolStripMenuItem[Global.FavoriteUserDT.Rows.Count];

                            foreach (DataRow row in Global.FavoriteUserDT.AsEnumerable())
                            {
                                GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)] = new ToolStripMenuItem(row["User_Name"].ToString());
                                GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)].Click += new EventHandler(SongQuery_DataGridView_FavoriteUserContextMenuItem_RightClick);
                                GridView_ContextMenuItem[3].DropDown.Items.Add(GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)]);
                            }
                            EnableDropDownMouseWheelScroll(GridView_ContextMenuItem[3].DropDown);
                            GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[3]);
                        }
                        SongQuery_AddFavoriteRemoveMenuItem(GridView_ContextMenu);
                        GridView_ContextMenu.Show(MousePosition.X, MousePosition.Y);
                    }
                }
                else // 查詢模式
                {
                    if (!SongQuery_DataGridView.Rows[e.RowIndex].Selected) SongQuery_DataGridView.CurrentCell = SongQuery_DataGridView.Rows[e.RowIndex].Cells[e.ColumnIndex];

                    if (SongQuery_DataGridView.SelectedRows.Count > 1)
                    {
                        if (Global.SongQueryQueryType == "FavoriteQuery")
                        {
                            GridView_ContextMenu = new ContextMenuStrip();
                            GridView_ContextMenuItem = new ToolStripMenuItem[1];

                            if (Global.FavoriteUserDT.Rows.Count > 0)
                            {
                                GridView_ContextMenuItem[0] = new ToolStripMenuItem("從我的最愛移除");
                                GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[0]);
                                GridView_ContextMenuItem[0].Click += new EventHandler(SongQuery_DataGridView_ContextMenuItem_RightClick);
                            }
                            GridView_ContextMenu.Show(MousePosition.X, MousePosition.Y);
                        }
                        else
                        {
                            GridView_ContextMenu = new ContextMenuStrip();
                            GridView_ContextMenuItem = new ToolStripMenuItem[1];

                            if (Global.FavoriteUserDT.Rows.Count > 0)
                            {
                                GridView_ContextMenuItem[0] = new ToolStripMenuItem("加入我的最愛");
                                ToolStripMenuItem[] GridView_ContextMenuSubItem = new ToolStripMenuItem[Global.FavoriteUserDT.Rows.Count];

                                foreach (DataRow row in Global.FavoriteUserDT.AsEnumerable())
                                {
                                    GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)] = new ToolStripMenuItem(row["User_Name"].ToString());
                                    GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)].Click += new EventHandler(SongQuery_DataGridView_FavoriteUserContextMenuItem_RightClick);
                                    GridView_ContextMenuItem[0].DropDown.Items.Add(GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)]);
                                }
                                EnableDropDownMouseWheelScroll(GridView_ContextMenuItem[0].DropDown);
                                GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[0]);
                            }
                            GridView_ContextMenu.Show(MousePosition.X, MousePosition.Y);
                        }
                    }
                    else
                    {
                        if (SongQuery_IsYoutubeFavoriteRow(e.RowIndex))
                        {
                            SongQuery_YoutubeFavoriteShowContextMenu(e.RowIndex);
                        }
                        else if (Global.SongQueryQueryType == "FavoriteQuery")
                        {
                            GridView_ContextMenu = new ContextMenuStrip();
                            int ContextMenuCount = Convert.ToInt32(SongQuery.GetContextMenuStr(0, 3, true));
                            GridView_ContextMenuItem = new ToolStripMenuItem[ContextMenuCount];
                            
                            for (int i = 0; i < ContextMenuCount; i++)
                            {
                                valStr = SongQuery.GetContextMenuStr(i, 3, false);
                                GridView_ContextMenuItem[i] = new ToolStripMenuItem(valStr);
                                GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[i]);
                                GridView_ContextMenuItem[i].Click += new EventHandler(SongQuery_DataGridView_ContextMenuItem_RightClick);
                            }
                            GridView_ContextMenu.Show(MousePosition.X, MousePosition.Y);
                        }
                        else
                        {
                            GridView_ContextMenu = new ContextMenuStrip();
                            int ContextMenuCount = Convert.ToInt32(SongQuery.GetContextMenuStr(0, 2, true));
                            if (Global.FavoriteUserDT.Rows.Count > 0) { GridView_ContextMenuItem = new ToolStripMenuItem[ContextMenuCount + 1]; } else { GridView_ContextMenuItem = new ToolStripMenuItem[ContextMenuCount]; }

                            for (int i = 0; i < ContextMenuCount; i++)
                            {
                                valStr = SongQuery.GetContextMenuStr(i, 2, false);
                                GridView_ContextMenuItem[i] = new ToolStripMenuItem(valStr);
                                GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[i]);
                                GridView_ContextMenuItem[i].Click += new EventHandler(SongQuery_DataGridView_ContextMenuItem_RightClick);
                            }

                            if (Global.FavoriteUserDT.Rows.Count > 0)
                            {
                                GridView_ContextMenuItem[2] = new ToolStripMenuItem("加入我的最愛");
                                ToolStripMenuItem[] GridView_ContextMenuSubItem = new ToolStripMenuItem[Global.FavoriteUserDT.Rows.Count];

                                foreach (DataRow row in Global.FavoriteUserDT.AsEnumerable())
                                {
                                    GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)] = new ToolStripMenuItem(row["User_Name"].ToString());
                                    GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)].Click += new EventHandler(SongQuery_DataGridView_FavoriteUserContextMenuItem_RightClick);
                                    GridView_ContextMenuItem[2].DropDown.Items.Add(GridView_ContextMenuSubItem[Global.FavoriteUserDT.Rows.IndexOf(row)]);
                                }
                                EnableDropDownMouseWheelScroll(GridView_ContextMenuItem[2].DropDown);
                                GridView_ContextMenu.Items.Add(GridView_ContextMenuItem[2]);
                            }
                            GridView_ContextMenu.Show(MousePosition.X, MousePosition.Y);
                        }
                    }
                }
            }
        }

        #endregion

        #region --- SongQuery 列表滑鼠右鍵功能表點擊事件 ---

        private void SongQuery_DataGridView_ContextMenuItem_RightClick(object sender, EventArgs e)
        {
            string SongPath = SongQuery_DataGridView.Rows[SongQuery_DataGridView.CurrentCell.RowIndex].Cells["Song_Path"].Value.ToString();
            string SongFileName = SongQuery_DataGridView.Rows[SongQuery_DataGridView.CurrentCell.RowIndex].Cells["Song_FileName"].Value.ToString();
            string file = Path.Combine(SongPath, SongFileName);

            switch (sender.ToString())
            {
                case "開啟資料夾":
                    if (!Directory.Exists(SongPath) || !File.Exists(file))
                    {
                        SongQuery_QueryStatus_Label.Text = "選取歌曲的資料夾或檔案不存在...";
                    }
                    else
                    {
                        string arg = "/select, " + file;
                        Process.Start("explorer", arg);
                    }
                    break;
                case "播放檔案":
                    if (!File.Exists(file))
                    {
                        SongQuery_QueryStatus_Label.Text = "【" + SongFileName + "】檔案不存在...";
                    }
                    else
                    {
                        int i = SongQuery_DataGridView.CurrentCell.RowIndex;
                        SongPlayer.Open(this, SongQuery_GridPlayerRequest(SongQuery_DataGridView.Rows[i], Path.Combine(SongPath, SongFileName)));
                    }
                    break;
                case "查詢此歌手所有歌曲":
                    string SingerName = SongQuery_DataGridView.SelectedRows[0].Cells["Song_Singer"].Value.ToString();
                    SongQuery_QueryType_ComboBox.SelectedValue = 2;
                    SongQuery_QueryValue_TextBox.Text = SingerName;
                    SongQuery_QueryFilter_ComboBox.SelectedValue = 1;
                    SongQuery_EditMode_CheckBox.Checked = false;
                    SongQuery_Query_Button_Click(new Button(), new EventArgs());
                    break;
                case "刪除資料列":
                    string MessageText = (Global.SongMgrSongAddMode != SongAddMode.InPlace) ? "你確定要刪除歌曲資料及歌曲檔案嗎?" : "你確定要刪除歌曲資料嗎?";
                    if (MessageBox.Show(MessageText, "刪除提示", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        List<string> SongIdlist = new List<string>();
                        List<string> SongFilelist = new List<string>();
                        List<string> RemoveSongIdlist = new List<string>();

                        foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
                        {
                            SongIdlist.Add(row.Cells["Song_Id"].Value.ToString());
                            SongFilelist.Add(row.Cells["Song_FullPath"].Value.ToString());
                        }

                        SongQuery.CreateSongDataTable();
                        Common_SwitchSetUI(false);

                        var task = Task<List<string>>.Factory.StartNew(() => SongQuery_SongRemove(SongIdlist, SongFilelist));
                        RemoveSongIdlist = task.Result;

                        using (DataTable dt = (DataTable)SongQuery_DataGridView.DataSource)
                        {
                            List<DataRow> RemoveRomList = new List<DataRow>();
                            foreach (DataRow row in dt.Rows)
                            {
                                if (RemoveSongIdlist.IndexOf(row["Song_Id"].ToString()) > -1)
                                {
                                    RemoveRomList.Add(row);
                                }
                            }

                            foreach (DataRow row in RemoveRomList)
                            {
                                dt.Rows.Remove(row);
                            }
                            RemoveRomList.Clear();
                        }

                        if (SongQuery_DataGridView.RowCount == 0)
                        {
                            SongQuery_DataGridView.DataSource = null;
                            if (SongQuery_DataGridView.Columns.Count > 0) SongQuery_DataGridView.Columns.Remove("Song_FullPath");

                            SongQuery_InitializeEditControl();
                            SongQuery_QueryStatus_Label.Text = "已無歌曲可編輯!";
                        }
                        SongQuery.DisposeSongDataTable();
                        Common_SwitchSetUI(true);
                    }
                    break;
                case "從我的最愛移除":
                    SongQuery_FavoriteRemoveRows(SongQuery_DataGridView.SelectedRows.Cast<DataGridViewRow>().ToList());
                    break;
            }
        }

        /// <summary>編輯模式 of a 我的最愛 list: its menu also offers 從我的最愛移除.</summary>
        private void SongQuery_AddFavoriteRemoveMenuItem(ContextMenuStrip Menu)
        {
            if (Global.SongQueryQueryType != "FavoriteQuery") return;
            ToolStripMenuItem RemoveItem = new ToolStripMenuItem("從我的最愛移除");
            RemoveItem.Click += new EventHandler(SongQuery_DataGridView_ContextMenuItem_RightClick);
            Menu.Items.Add(RemoveItem);
        }

        /// <summary>從我的最愛移除: after asking, takes <paramref name="Rows"/> off the list shown and off the user's 我的最愛.</summary>
        private void SongQuery_FavoriteRemoveRows(List<DataGridViewRow> Rows)
        {
            if (Rows.Count == 0) return;
            if (MessageBox.Show("你確定要從【" + SongQuery_FavoriteQuery_ComboBox.Text + "】移除我的最愛歌曲嗎?", "刪除提示", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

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

            List<string> SongIdlist = new List<string>();
            List<string> VideoIdlist = new List<string>();
            foreach (DataGridViewRow row in Rows)
            {
                if (SongQuery_IsYoutubeFavoriteRow(row.Index)) VideoIdlist.Add(SongQuery_YoutubeFavoriteVideoId(row.Index));
                else SongIdlist.Add(row.Cells["Song_Id"].Value.ToString());
            }
            foreach (DataGridViewRow row in Rows) SongQuery_DataGridView.Rows.Remove(row);
            Task.Factory.StartNew(() => SongQuery_FavoriteRemove(SongIdlist, VideoIdlist, UserId));
        }

        private void SongQuery_DataGridView_FavoriteUserContextMenuItem_RightClick(object sender, EventArgs e)
        {
            string UserId = "";
            string UserName = sender.ToString();
            var query = from row in Global.FavoriteUserDT.AsEnumerable()
                        where row.Field<string>("User_Name").Equals(UserName)
                        select row;

            if (query.Count<DataRow>() > 0)
            {
                foreach (DataRow row in query)
                {
                    UserId = row["User_Id"].ToString();
                    break;
                }
            }

            List<string> SongIdlist = new List<string>();
            foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
            {
                SongIdlist.Add(row.Cells["Song_Id"].Value.ToString());
            }
            Task.Factory.StartNew(() => SongQuery_FavoriteAdd(SongIdlist, UserId));
        }

        #endregion

        #region --- SongQuery 列表滑鼠雙擊事件 ---

        private void SongQuery_DataGridView_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (SongQuery_IsYoutubeMode)
            {
                SongQuery_YoutubeCellDoubleClick(e);
                return;
            }

            if (SongQuery_EditMode_CheckBox.Checked == false)
            {
                if (e.RowIndex < 0) return;

                if (SongQuery_IsYoutubeFavoriteRow(e.RowIndex))
                {
                    SongQuery_YoutubeOpenInBrowser(SongQuery_YoutubeFavoriteVideoId(e.RowIndex));
                    return;
                }

                int i = e.RowIndex;
                string SongPath = SongQuery_DataGridView.Rows[i].Cells["Song_Path"].Value.ToString();
                string SongFileName = SongQuery_DataGridView.Rows[i].Cells["Song_FileName"].Value.ToString();
                string file = Path.Combine(SongPath, SongFileName);
                if (!File.Exists(file))
                {
                    SongQuery_QueryStatus_Label.Text = "【" + SongFileName + "】檔案不存在...";
                }
                else
                {
                    SongPlayer.Open(this, SongQuery_GridPlayerRequest(SongQuery_DataGridView.Rows[i], file));
                }
            }
        }

        #endregion

        #region --- SongQuery 列表滑鼠點擊狀態事件 ---

        private void SongQuery_DataGridView_CellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (SongQuery_IsYoutubeMode) return;

            if (e.RowIndex == -1)
            {
                Global.SongQueryDataGridViewRestoreCurrentRow = SongQuery_DataGridView.CurrentRow.Cells["Song_Id"].Value.ToString();
                Global.SongQueryDataGridViewRestoreSelectList = new List<string>();
                foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
                {
                    string SongId = row.Cells["Song_Id"].Value.ToString();
                    Global.SongQueryDataGridViewRestoreSelectList.Add(SongId);
                }
            }
        }

        #endregion

        #region --- SongQuery 列表鍵盤點擊狀態事件 ---

        private void SongQuery_DataGridView_KeyDown(object sender, KeyEventArgs e)
        {
            if (SongQuery_IsYoutubeMode)
            {
                if (SongQuery_EditMode_CheckBox.Checked && e.KeyCode == Keys.Delete) SongQuery_YoutubeDeleteSelected();
                return;
            }

            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                if (SongQuery_DataGridView.SelectedRows.Count > 0)
                {
                    switch (e.KeyCode)
                    {
                        case Keys.Delete:
                            string MessageText = (Global.SongMgrSongAddMode != SongAddMode.InPlace) ? "你確定要刪除歌曲資料及歌曲檔案嗎?" : "你確定要刪除歌曲資料嗎?";
                            if (MessageBox.Show(MessageText, "刪除提示", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                            {
                                List<string> SongIdlist = new List<string>();
                                List<string> SongFilelist = new List<string>();
                                List<string> RemoveSongIdlist = new List<string>();

                                foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
                                {
                                    SongIdlist.Add(row.Cells["Song_Id"].Value.ToString());
                                    SongFilelist.Add(row.Cells["Song_FullPath"].Value.ToString());
                                }

                                SongQuery.CreateSongDataTable();
                                Common_SwitchSetUI(false);

                                var task = Task<List<string>>.Factory.StartNew(() => SongQuery_SongRemove(SongIdlist, SongFilelist));
                                RemoveSongIdlist = task.Result;

                                using (DataTable dt = (DataTable) SongQuery_DataGridView.DataSource)
                                {
                                    List<DataRow> RemoveRomList = new List<DataRow>();
                                    foreach (DataRow row in dt.Rows)
                                    {
                                        if (RemoveSongIdlist.IndexOf(row["Song_Id"].ToString()) > -1)
                                        {
                                            RemoveRomList.Add(row);
                                        }
                                    }

                                    foreach (DataRow row in RemoveRomList)
                                    {
                                        dt.Rows.Remove(row);
                                    }
                                    RemoveRomList.Clear();
                                }

                                if (SongQuery_DataGridView.RowCount == 0)
                                {
                                    SongQuery_DataGridView.DataSource = null;
                                    if (SongQuery_DataGridView.Columns.Count > 0) SongQuery_DataGridView.Columns.Remove("Song_FullPath");

                                    SongQuery_InitializeEditControl();
                                    SongQuery_QueryStatus_Label.Text = "已無歌曲可編輯!";
                                }
                                SongQuery.DisposeSongDataTable();
                                Common_SwitchSetUI(true);
                            }
                            break;
                    }
                }
            }
        }

        #endregion

        #region --- SongQuery 列表選取項目變更事件 ---

        private void SongQuery_DataGridView_SelectionChanged(object sender, EventArgs e)
        {
            if (SongQuery_IsYoutubeMode) return;

            if (SongQuery_EditMode_CheckBox.Checked == true)
            {
                // Taking a YouTube row out of the selection raises this event again, which shows the songs left.
                if (SongQuery_DeselectYoutubeFavoriteRows())
                {
                    if (SongQuery_DataGridView.SelectedRows.Count == 0)
                    {
                        // Nothing left to edit: clear the fields so 套用 cannot act on the song shown before.
                        Global.SongQueryMultiEdit = false;
                        SongQuery_InitializeEditControl();
                        SongQuery_QueryStatus_Label.Text = "YouTube 影片無法在編輯模式修改,請按右鍵操作...";
                    }
                    return;
                }

                int SelectedRowsCount = SongQuery_DataGridView.SelectedRows.Count;
                List<string> SongSongTypeList = new List<string>(Global.SongMgrSongType.Split(','));
                if (SongQuery_QueryStatus_Label.Text != "") SongQuery_QueryStatus_Label.Text = "";
                Global.SongQueryDataGridViewSelectList.Clear();

                if (SelectedRowsCount > 1)
                {
                    Global.SongQueryMultiEditUpdateList = new List<bool>() { false, false, false, false, false, false, false, false };

                    if (!Global.SongQueryMultiEdit)
                    {
                        SongQuery_Edit_GroupBox.Text = "批次編輯";
                        SongQuery_GetSongEditComboBoxList(true);

                        SongQuery_EditSongId_TextBox.Enabled = false;
                        SongQuery_EditSongLang_ComboBox.Enabled = true;
                        SongQuery_EditSongCreatDate_DateTimePicker.Enabled = true;
                        SongQuery_EditSongSinger_TextBox.Enabled = true;
                        SongQuery_EditSongSingerType_ComboBox.Enabled = true;
                        SongQuery_EditSongSongName_TextBox.Enabled = false;
                        SongQuery_EditSongSongType_ComboBox.Enabled = true;
                        SongQuery_EditSongSpell_TextBox.Enabled = false;
                        SongQuery_EditSongWordCount_TextBox.Enabled = false;
                        SongQuery_EditSongSrcPath_TextBox.Enabled = false;
                        SongQuery_EditSongTrack_ComboBox.Enabled = true;
                        SongQuery_EditSongTrack_Button.Enabled = false;
                        SongQuery_EditSongVolume_TextBox.Enabled = true;
                        SongQuery_EditSongPlayCount_TextBox.Enabled = true;
                        SongQuery_EditApplyChanges_Button.Enabled = true;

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
                    }
                    
                    Global.SongQueryDataGridViewSelectList = new List<SongRecord>();
                    foreach (DataGridViewRow row in SongQuery_DataGridView.SelectedRows)
                    {
                        Global.SongQueryDataGridViewSelectList.Add(SongRecord.FromQueryGridRow(row));
                    }
                }
                else if (SelectedRowsCount == 1)
                {
                    SongQuery_Edit_GroupBox.Text = "單曲編輯";
                    SongQuery_GetSongEditComboBoxList(false);

                    SongQuery_EditSongId_TextBox.Enabled = true;
                    SongQuery_EditSongLang_ComboBox.Enabled = true;
                    SongQuery_EditSongCreatDate_DateTimePicker.Enabled = true;
                    SongQuery_EditSongSinger_TextBox.Enabled = true;
                    SongQuery_EditSongSingerType_ComboBox.Enabled = true;
                    SongQuery_EditSongSongName_TextBox.Enabled = true;
                    SongQuery_EditSongSongType_ComboBox.Enabled = true;
                    SongQuery_EditSongSpell_TextBox.Enabled = true;
                    SongQuery_EditSongWordCount_TextBox.Enabled = true;
                    SongQuery_EditSongSrcPath_TextBox.Enabled = true;
                    SongQuery_EditSongTrack_ComboBox.Enabled = true;
                    SongQuery_EditSongTrack_Button.Enabled = true;
                    SongQuery_EditSongVolume_TextBox.Enabled = true;
                    SongQuery_EditSongPlayCount_TextBox.Enabled = true;
                    SongQuery_EditApplyChanges_Button.Enabled = true;

                    SongRecord song = SongRecord.FromQueryGridRow(SongQuery_DataGridView.SelectedRows[0]);

                    SongQuery_EditSongId_TextBox.Text = song.Id;
                    SongQuery_EditSongLang_ComboBox.SelectedValue = Global.CrazyktvSongLangList.IndexOf(song.Lang) + 1;
                    SongQuery_EditSongCreatDate_DateTimePicker.Value = DateTime.Parse(song.CreatDate);
                    SongQuery_EditSongSinger_TextBox.Text = song.Singer;
                    string SongSingerTypeStr = CommonFunc.GetSingerTypeStr(song.SingerTypeValue, 1, "null");
                    SongQuery_EditSongSingerType_ComboBox.SelectedValue = Convert.ToInt32(CommonFunc.GetSingerTypeStr(0, 3, SongSingerTypeStr)) + 1;
                    SongQuery_EditSongSongName_TextBox.Text = song.SongName;
                    SongQuery_EditSongSongType_ComboBox.SelectedValue = (song.SongType == "") ? 1 : SongSongTypeList.IndexOf(song.SongType) + 2;
                    SongQuery_EditSongSpell_TextBox.Text = song.Spell;
                    SongQuery_EditSongWordCount_TextBox.Text = song.WordCount;
                    SongQuery_EditSongSrcPath_TextBox.Text = song.SrcPath;
                    SongQuery_EditSongTrack_ComboBox.SelectedValue = song.TrackValue;
                    SongQuery_EditSongVolume_TextBox.Text = song.Volume;
                    SongQuery_EditSongPlayCount_TextBox.Text = song.PlayCount;

                    Global.SongQueryDataGridViewSelectList = new List<SongRecord>() { song };
                }
            }
        }

        #endregion

        #region --- SongQuery 列表排序事件 ---

        private void SongQuery_DataGridView_Sorted(object sender, EventArgs e)
        {
            if (SongQuery_IsYoutubeMode) return;

            SongQuery_DataGridView.ClearSelection();
            if (Global.SongQueryDataGridViewRestoreCurrentRow != "")
            {
                var query = from row in SongQuery_DataGridView.Rows.Cast<DataGridViewRow>()
                            where row.Cells["Song_Id"].Value.Equals(Global.SongQueryDataGridViewRestoreCurrentRow)
                            select row;

                if (query.Count() > 0)
                {
                    foreach (DataGridViewRow row in query)
                    {
                        SongQuery_DataGridView.CurrentCell = row.Cells[0];
                    }
                }
            }

            foreach (string str in Global.SongQueryDataGridViewRestoreSelectList)
            {
                if (str == "") continue; // a YouTube 我的最愛 not downloaded has no 歌曲編號 to find it by
                var query = from row in SongQuery_DataGridView.Rows.Cast<DataGridViewRow>()
                            where row.Cells["Song_Id"].Value.Equals(str)
                            select row;

                foreach (DataGridViewRow row in query)
                {
                    row.Selected = true;
                }
            }
            Global.SongQueryDataGridViewRestoreSelectList.Clear();

            foreach (DataGridViewRow row in SongQuery_DataGridView.Rows)
            {
                string SongFullPath = row.Cells["Song_Path"].Value.ToString() + row.Cells["Song_FileName"].Value.ToString();
                row.Cells["Song_FullPath"].Value = SongFullPath;
            }
        }

        #endregion

        #region --- ToolStripDropDown 滑鼠滾輪支援 ---

        private void EnableDropDownMouseWheelScroll(ToolStripDropDown dropDown)
        {
            System.Reflection.MethodInfo cachedMethod = null;
            Type cachedParamType = null;
            int cachedItemHeight = 22;
            System.Reflection.PropertyInfo upButtonProp = null;
            System.Reflection.PropertyInfo downButtonProp = null;
            System.Reflection.FieldInfo upButtonField = null;
            System.Reflection.FieldInfo downButtonField = null;
            System.Reflection.PropertyInfo topIndexProp = null;
            System.Reflection.FieldInfo topIndexField = null;

            dropDown.MouseWheel += (sender, e) =>
            {
                if (!(sender is ToolStripDropDownMenu menu)) return;
                if (menu.Items.Count == 0) return;

                // 快取反射資訊，只查詢一次
                if (cachedMethod == null)
                {
                    var scrollMethods = typeof(ToolStripDropDownMenu)
                        .GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Where(m => m.Name == "ScrollInternal" && m.GetParameters().Length == 1)
                        .ToArray();

                    if (scrollMethods.Length == 0) return;

                    cachedMethod = scrollMethods.FirstOrDefault(m => m.GetParameters()[0].ParameterType == typeof(bool))
                                ?? scrollMethods[0];
                    cachedParamType = cachedMethod.GetParameters()[0].ParameterType;

                    upButtonProp = typeof(ToolStripDropDownMenu).GetProperty("UpScrollButton",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Public |
                        System.Reflection.BindingFlags.Instance);

                    downButtonProp = typeof(ToolStripDropDownMenu).GetProperty("DownScrollButton",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Public |
                        System.Reflection.BindingFlags.Instance);

                    if (upButtonProp == null)
                    {
                        upButtonField = typeof(ToolStripDropDownMenu).GetField("upScrollButton",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        downButtonField = typeof(ToolStripDropDownMenu).GetField("downScrollButton",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    }

                    topIndexProp = typeof(ToolStripDropDownMenu).GetProperty("TopDisplayedItemIndex",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Public |
                        System.Reflection.BindingFlags.Instance);

                    if (topIndexProp == null)
                    {
                        topIndexField = typeof(ToolStripDropDownMenu).GetField("topDisplayedItemIndex",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    }

                    if (menu.Items.Count > 0) cachedItemHeight = menu.Items[0].Height;
                }

                bool up = e.Delta > 0;
                int scrollLines = SystemInformation.MouseWheelScrollLines;

                for (int i = 0; i < scrollLines; i++)
                {
                    // 1. 透過 TopDisplayedItemIndex 精確限制邊界，防止滾動到只剩最後 1 個項目
                    int currentTopIndex = -1;
                    if (topIndexProp != null)
                    {
                        currentTopIndex = (int)topIndexProp.GetValue(menu);
                    }
                    else if (topIndexField != null)
                    {
                        currentTopIndex = (int)topIndexField.GetValue(menu);
                    }

                    if (currentTopIndex >= 0)
                    {
                        if (up && currentTopIndex <= 0)
                        {
                            break; // 頂端
                        }

                        if (!up)
                        {
                            int itemH = menu.Items[0].Height > 0 ? menu.Items[0].Height : cachedItemHeight;
                            int visibleItemsCount = (itemH > 0 && menu.Height > 0)
                                ? Math.Max(1, menu.Height / itemH)
                                : 1;
                            int maxTopIndex = Math.Max(0, menu.Items.Count - Math.Max(2, visibleItemsCount));

                            if (currentTopIndex >= maxTopIndex || currentTopIndex >= menu.Items.Count - 2)
                            {
                                break; // 已到最後頁/最後筆，停止往下捲動，絕對不捲到只剩 1 筆
                            }
                        }
                    }

                    // 2. 備用：檢查 WinForms 內部的滾動按鈕可見狀態 (UpScrollButton / DownScrollButton)
                    if (up)
                    {
                        var upBtn = (upButtonProp?.GetValue(menu) ?? upButtonField?.GetValue(menu)) as ToolStripItem;
                        if (upBtn != null && !upBtn.Visible)
                        {
                            break; // 已達頂端
                        }
                    }
                    else
                    {
                        var downBtn = (downButtonProp?.GetValue(menu) ?? downButtonField?.GetValue(menu)) as ToolStripItem;
                        if (downBtn != null && !downBtn.Visible)
                        {
                            break; // 已達底端
                        }
                    }

                    try
                    {
                        if (cachedParamType == typeof(bool))
                        {
                            cachedMethod.Invoke(menu, new object[] { up });
                        }
                        else
                        {
                            cachedMethod.Invoke(menu, new object[] { up ? cachedItemHeight : -cachedItemHeight });
                        }
                    }
                    catch
                    {
                        break;
                    }
                }
            };
        }

        #endregion

        #region --- SongQuery 播放器 ---

        /// <summary>Plays a song of the 歌庫查詢 grid; a saved track or volume goes to the 歌庫 and to that song's row.</summary>
        private PlayerRequest SongQuery_GridPlayerRequest(DataGridViewRow row, string filePath)
        {
            string songId = row.Cells["Song_Id"].Value.ToString();
            return new PlayerRequest
            {
                Song = SongRecord.ForPlayer(row),
                FilePath = filePath,
                TrackSaved = track => SongQuery_SaveTrack(songId, track),
                VolumeSaved = volume => SongQuery_SaveVolume(songId, volume),
            };
        }

        /// <summary>The grid row of <paramref name="songId"/>, or null once it is no longer listed.</summary>
        private DataGridViewRow SongQuery_FindRow(string songId)
        {
            return SongQuery_DataGridView.Rows.Cast<DataGridViewRow>()
                .FirstOrDefault(r => r.Cells["Song_Id"].Value?.ToString() == songId);
        }

        /// <summary>Saves like a 歌庫查詢 edit, so the file is moved or renamed when the 歌庫結構 includes the track.</summary>
        private void SongQuery_SaveTrack(string songId, string track)
        {
            DataGridViewRow row = SongQuery_FindRow(songId);
            if (row == null) return;

            SongRecord song = SongRecord.FromQueryGridRow(row);
            song.OldId = song.Id;
            song.SingerType = row.Cells["Song_SingerType"].Value.ToString();
            song.Track = track;

            List<SongRecord> UpdateList = new List<SongRecord>() { song };

            Common_SwitchSetUI(false);

            Global.TotalList = new List<int>() { 0, 0, 0, 0 };
            Global.SongQueryDataGridViewRestoreSelectList = new List<string>();
            Global.SongQueryDataGridViewRestoreCurrentRow = songId;
            SongQuery_DataGridView.Sorted -= new EventHandler(SongQuery_DataGridView_Sorted);
            SongQuery_QueryStatus_Label.Text = "正在更新音軌資料,請稍待...";

            using (DataTable UpdateDT = (DataTable)SongQuery_DataGridView.DataSource)
            {
                var tasks = new List<Task>()
                {
                    Task.Factory.StartNew(() =>
                    {
                        // 讀整個歌庫 (重複歌曲判斷) off the UI thread, so the window does not freeze meanwhile.
                        SongQuery.CreateSongDataTable();
                        SongQuery_SongUpdate(UpdateList, UpdateDT, false);
                    })
                };

                Task.Factory.ContinueWhenAll(tasks.ToArray(), EndTask =>
                {
                    this.BeginInvoke((Action)delegate()
                    {
                        SongQuery_DataGridView.Sorted += new EventHandler(SongQuery_DataGridView_Sorted);
                        SongQuery_DataGridView_Sorted(new object(), new EventArgs());
                        SongQuery_QueryStatus_Label.Text = "已成功更新 " + Global.TotalList[0] + " 首歌曲的音軌資料。";
                        Common_SwitchSetUI(true);
                    });
                    UpdateList.Clear();
                    SongQuery.DisposeSongDataTable();
                });
            }
        }

        private void SongQuery_SaveVolume(string songId, string volume)
        {
            using (SongLibraryStore store = SongLibraryStore.OpenOrThrow())
            {
                store.UpdateSong(new SongRecord { Id = songId, Volume = volume }, SongColumns.Volume);
            }

            DataGridViewRow row = SongQuery_FindRow(songId);
            if (row != null) row.Cells["Song_Volume"].Value = volume;
        }

        #endregion

    }
}
