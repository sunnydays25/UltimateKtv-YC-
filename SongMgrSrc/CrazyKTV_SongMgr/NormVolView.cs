using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace CrazyKTV_SongMgr
{
    /// <summary>
    /// The 音量正規化 tab's controls and their layout. MainForm builds it in code after its own DPI auto-scaling has
    /// run, so a fixed pixel size here would stay at 96 DPI while the fonts grow with the Windows scaling. Instead every
    /// size comes from the font of the control it belongs to, and <see cref="FitToFont"/> runs again whenever a font
    /// changes: MainUIScale_UIScale scales the UI by setting new fonts (and shrinks it on its own when the window
    /// would not fit the screen).
    /// </summary>
    internal sealed class NormVolView
    {
        public readonly TabPage Page;
        public readonly FlowLayoutPanel SearchRow;
        public readonly ComboBox SearchType;
        public readonly TextBox Keyword;
        public readonly Button Search;
        public readonly Label BaseVolTitle;
        public readonly TextBox BaseVol;
        public readonly CheckBox FastMode;
        public readonly Label FastModeHint;
        public readonly Label Status;
        public readonly DataGridView Grid;
        public readonly RichTextBox Log;
        public readonly FlowLayoutPanel ButtonRow;
        public readonly Button Start;
        public readonly Button Cancel;
        public readonly Button Write;

        // Each button is made wide enough for every text it shows, so it keeps its size when the text changes.
        readonly Dictionary<Button, string[]> buttonTexts = new Dictionary<Button, string[]>();

        // Visible columns and their least width in lines of the grid font (the 100% widths it had in pixels).
        static readonly (string Name, string Header, float Lines)[] Columns =
        {
            (MainForm.NV_COL_LANG,      "語系",     2.9f),
            (MainForm.NV_COL_NAME,      "歌名",     10.5f),
            (MainForm.NV_COL_SINGER,    "歌手",     5.7f),
            (MainForm.NV_COL_TRACKDISP, "音軌",     2.4f),
            (MainForm.NV_COL_ORIGVOL,   "原始音量", 3.8f),
            (MainForm.NV_COL_SUGVOL,    "建議音量", 3.8f),
        };

        static readonly (string Name, string Header)[] HiddenColumns =
        {
            (MainForm.NV_COL_SONGID, "歌曲ID"),
            (MainForm.NV_COL_PATH,   "路徑"),
            (MainForm.NV_COL_FILE,   "檔名"),
            (MainForm.NV_COL_TRACK,  "Track"),
            (MainForm.NV_COL_RGAIN,  "ReplayGain"),
        };

        bool fitting;

        public NormVolView(string baseVolume)
        {
            Font fontReg  = new Font("微軟正黑體", 12F, FontStyle.Regular, GraphicsUnit.Point, 136);
            Font fontBold = new Font("微軟正黑體", 12F, FontStyle.Bold,    GraphicsUnit.Point, 136);

            Page = new TabPage
            {
                Name    = "NormVol_TabPage",
                Text    = "音量正規化",
                Padding = new Padding(8, 6, 8, 6),
                Font    = fontReg,
                UseVisualStyleBackColor = true
            };

            // ── Row 1: search criteria, 基準音量, 快速分析 and its hint (wraps when the tab is too narrow) ──
            SearchType = new ComboBox
            {
                Name          = "NormVol_SearchType_ComboBox",
                Font          = fontReg,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor        = AnchorStyles.Left
            };
            SearchType.Items.AddRange(new object[] { "歌手", "歌名", "國語", "台語", "其它語系", "全部歌曲" });
            SearchType.SelectedIndex = 0;

            Keyword = new TextBox
            {
                Name    = "NormVol_Singer_TextBox",
                Font    = fontReg,
                ImeMode = ImeMode.OnHalf,
                Anchor  = AnchorStyles.Left
            };

            Search = NewButton("NormVol_Search_Button", fontBold, true, "搜尋");

            BaseVolTitle = new Label
            {
                Name     = "NormVol_BaseVolTitle_Label",
                Text     = "基準音量:",
                Font     = fontReg,
                AutoSize = true,
                Anchor   = AnchorStyles.Left
            };

            BaseVol = new TextBox
            {
                Name      = "NormVol_BaseVol_TextBox",
                Text      = baseVolume,
                Font      = fontBold,
                MaxLength = 3,
                ImeMode   = ImeMode.Close,
                TextAlign = HorizontalAlignment.Center,
                Anchor    = AnchorStyles.Left,
                ForeColor = Color.DarkRed
            };
            new ToolTip().SetToolTip(BaseVol, "可輸入 1 ~ 100，建議 50。\n數值越高，偏小聲的歌越容易被頂到上限 100。\n此值與「歌庫維護 › 音量平衡」及加歌時的音量分析共用。");

            FastMode = new CheckBox
            {
                Name     = "NormVol_FastMode_CheckBox",
                Text     = "快速分析",
                Font     = fontReg,
                AutoSize = true,
                Anchor   = AnchorStyles.Left,
                Checked  = true   // default ON: analyse 30~90 s only
            };

            // 快速分析的說明一直顯示在選項右側，不用 tooltip：要把滑鼠停在選項上才看得到。9pt 的兩行不比按鈕高，搜尋列不會變高，
            // 而且在預設視窗寬度下放得進選項右側 (10pt 就會被擠到下一行)。
            FastModeHint = new Label
            {
                Name      = "NormVol_FastModeHint_Label",
                Text      = "勾選：僅分析歌曲 30~90 秒處 (推薦，省時)\n未勾選：從第 5 秒開始分析至歌曲結束前5秒 (完整精確)",
                Font      = new Font("微軟正黑體", 9F, FontStyle.Regular, GraphicsUnit.Point, 136),
                AutoSize  = true,
                Anchor    = AnchorStyles.Left,
                ForeColor = Color.DimGray
            };

            SearchRow = new FlowLayoutPanel
            {
                Name          = "NormVol_SearchRow_Panel",
                Dock          = DockStyle.Top,
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents  = true,
                Font          = fontReg
            };
            SearchRow.Controls.AddRange(new Control[] { SearchType, Keyword, Search, BaseVolTitle, BaseVol, FastMode, FastModeHint });

            Status = new Label
            {
                Name         = "NormVol_Status_Label",
                Text         = "",
                Font         = fontReg,
                Dock         = DockStyle.Top,
                AutoSize     = false,
                AutoEllipsis = true,
                TextAlign    = ContentAlignment.MiddleLeft,
                ForeColor    = Color.DarkBlue
            };

            // ── Grid ──
            Grid = new DataGridView
            {
                Name                        = "NormVol_DataGridView",
                Dock                        = DockStyle.Fill,
                SelectionMode               = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect                 = false,
                ReadOnly                    = true,
                AllowUserToAddRows          = false,
                AllowUserToDeleteRows       = false,
                RowHeadersVisible           = false,
                ColumnHeadersVisible        = true,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                EnableHeadersVisualStyles   = false,  // must be false to apply custom BackColor/ForeColor
                BackgroundColor             = SystemColors.Window,
                Font                        = fontReg,
                AutoSizeColumnsMode         = DataGridViewAutoSizeColumnsMode.None,
                ScrollBars                  = ScrollBars.Both,
                BorderStyle                 = BorderStyle.Fixed3D
            };
            Grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(70, 130, 180);   // steel blue
            Grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            Grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            Grid.MakeDoubleBuffered(true);

            // The first column is frozen so it stays in view when scrolling.
            foreach (var c in Columns) Grid.Columns.Add(NewColumn(c.Name, c.Header, true, c.Name == MainForm.NV_COL_LANG));
            foreach (var c in HiddenColumns) Grid.Columns.Add(NewColumn(c.Name, c.Header, false, false));

            // ── Log and buttons at the bottom ──
            Log = new RichTextBox
            {
                Name        = "NormVol_Log_TextBox",
                Dock        = DockStyle.Bottom,
                ReadOnly    = true,
                BackColor   = Color.Black,
                ForeColor   = Color.LightGreen,
                Font        = new Font("Consolas", 10F, FontStyle.Regular),
                BorderStyle = BorderStyle.Fixed3D,
                WordWrap    = false
            };

            Start  = NewButton("NormVol_Start_Button",  fontBold, false, "開始分析", "停止分析");
            Cancel = NewButton("NormVol_Cancel_Button", fontBold, false, "取消", "暫停分析", "繼續分析");
            Write  = NewButton("NormVol_Write_Button",  fontBold, false, "寫入資料庫");

            ButtonRow = new FlowLayoutPanel
            {
                Name          = "NormVol_ButtonRow_Panel",
                Dock          = DockStyle.Bottom,
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents  = false,
                Font          = fontReg
            };
            ButtonRow.Controls.AddRange(new Control[] { Start, Cancel, Write });

            // Docking runs from the last control added to the first, so the Fill grid, added first, gets what is left
            // between the search row and status (top) and the button row and log (bottom).
            Page.Controls.Add(Grid);
            Page.Controls.Add(Log);
            Page.Controls.Add(ButtonRow);
            Page.Controls.Add(Status);
            Page.Controls.Add(SearchRow);

            FitToFont();
            foreach (Control c in Descendants(Page).Prepend(Page)) c.FontChanged += (s, e) => FitToFont();
        }

        /// <summary>
        /// 把搜尋結果 (<see cref="NormVolSearch.Run"/> 的欄位) 放進表格，取代原本的列。先建好全部的列再一次加入：
        /// 一列一列 Rows.Add 每加一列就重算一次版面，全部歌曲 (約十萬首) 要十幾秒，一次加入只要兩三秒。
        /// </summary>
        public void ShowSongs(DataTable songs)
        {
            // 先清掉舊的列再建新的：否則新舊兩份同時在記憶體裡，十萬首時多佔兩百多 MB (程式是 32 位元)。
            Grid.Rows.Clear();
            var rows = new DataGridViewRow[songs.Rows.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                var row = (DataGridViewRow)Grid.RowTemplate.Clone();   // 列高跟著 FitToFont 設的 RowTemplate
                row.CreateCells(Grid, CellValues(songs.Rows[i]));
                rows[i] = row;
            }
            Grid.Rows.AddRange(rows);
        }

        /// <summary>一首歌各欄的值，順序和 <see cref="Columns"/>、<see cref="HiddenColumns"/> 一樣。</summary>
        static object[] CellValues(DataRow song)
        {
            string track = song["Song_Track"]?.ToString() ?? "1";
            return new object[]
            {
                song["Song_Lang"]?.ToString()       ?? "",
                song["Song_SongName"]?.ToString()   ?? "",
                song["Song_Singer"]?.ToString()     ?? "",
                track,
                song["Song_Volume"]?.ToString()     ?? "100",
                "",                                             // 建議音量：分析後才填
                song["Song_Id"]?.ToString()         ?? "",
                song["Song_Path"]?.ToString()       ?? "",
                song["Song_FileName"]?.ToString()   ?? "",
                track,
                song["Song_ReplayGain"]?.ToString() ?? "",
            };
        }

        Button NewButton(string name, Font font, bool enabled, params string[] texts)
        {
            Button b = new Button { Name = name, Text = texts[0], Font = font, Enabled = enabled, Anchor = AnchorStyles.Left };
            buttonTexts[b] = texts;
            return b;
        }

        static DataGridViewTextBoxColumn NewColumn(string name, string header, bool visible, bool frozen)
        {
            return new DataGridViewTextBoxColumn
            {
                Name         = name,
                HeaderText   = header,
                Visible      = visible,
                Frozen       = frozen,
                ReadOnly     = true,
                SortMode     = DataGridViewColumnSortMode.NotSortable,
                MinimumWidth = 2
            };
        }

        static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                yield return c;
                foreach (Control d in Descendants(c)) yield return d;
            }
        }

        static int TextWidth(string text, Font font) => TextRenderer.MeasureText(text, font).Width;

        /// <summary>Sizes every control from its current font.</summary>
        public void FitToFont()
        {
            if (fitting) return;
            fitting = true;
            try
            {
                int line = Page.Font.Height;

                SearchType.Width = SearchType.Items.Cast<object>().Max(i => TextWidth(i.ToString(), SearchType.Font))
                                   + SystemInformation.VerticalScrollBarWidth + SearchType.Font.Height / 2;
                Keyword.Width = Keyword.Font.Height * 19 / 2;
                BaseVolTitle.Margin = new Padding(line, 3, 0, 3);
                BaseVol.Margin = new Padding(0, 3, 3, 3);
                BaseVol.Width = TextWidth("1000", BaseVol.Font) + BaseVol.Font.Height / 2;
                FastMode.Margin = new Padding(line / 2, 3, 3, 3);

                foreach (var b in buttonTexts)
                {
                    Font f = b.Key.Font;
                    b.Key.Size = new Size(b.Value.Max(t => TextWidth(t, f)) + f.Height, f.Height + f.Height / 2);
                }

                FastModeHint.Margin = new Padding(line / 4, 0, 0, 0);
                Status.Height = Status.Font.Height + line / 3;
                Log.Height = Log.Font.Height * 8 + SystemInformation.Border3DSize.Height * 2;

                Font headerFont = new Font(Grid.Font, FontStyle.Bold);
                Grid.ColumnHeadersDefaultCellStyle.Font = headerFont;
                int rowHeight = Grid.Font.Height + Grid.Font.Height / 3;
                Grid.RowTemplate.Height = rowHeight;
                foreach (DataGridViewRow row in Grid.Rows) row.Height = rowHeight;
                foreach (var c in Columns)
                {
                    DataGridViewColumn col = Grid.Columns[c.Name];
                    col.Width = Math.Max((int)(c.Lines * Grid.Font.Height), TextWidth(c.Header, headerFont) + headerFont.Height / 2);
                }
            }
            finally
            {
                fitting = false;
            }
        }
    }
}
