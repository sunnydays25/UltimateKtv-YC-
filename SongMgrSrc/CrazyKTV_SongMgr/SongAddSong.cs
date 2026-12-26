using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CrazyKTV_SongMgr
{
    class SongAddSong
    {
        private static object LockThis = new object();

        #region --- SongAddSong 建立資料表 ---

        public static DataTable SongAddDT;
        public static List<string> SongDataIdList;
        public static List<string> SongDataList;
        public static List<string> SongDataLowCaseList;
        public static List<string> SongDataFilePathList;
        public static List<string> SingerDataList;
        public static List<string> SingerDataLowCaseList;
        public static List<string> SingerDataTypeList;
        public static List<string> AllSingerDataList;
        public static List<string> AllSingerDataLowCaseList;
        public static List<string> AllSingerDataTypeList;

        /// <summary>The batch's 歌曲編號配置, built from the 歌庫 when the batch starts.</summary>
        public static SongIdAllocator SongIds;

        public static DataTable DupSongAddDT;
        public static List<SongRecord> SongAddValueList;
        public static List<string> ChorusSingerList;
        /// <summary>歌庫歌手 whose 暫定歌手類別 this batch corrects: Singer_Name in ktv_Singer → (old, new) Singer_Type.</summary>
        public static Dictionary<string, (string Old, string New)> SingerTypeCorrections;

        public static void CreateSongDataTable()
        {
            SongDataIdList = new List<string>();
            SongDataList = new List<string>();
            SongDataLowCaseList = new List<string>();
            SongDataFilePathList = new List<string>();

            string SongDataSqlStr = "select Song_Id, Song_Lang, Song_Singer, Song_SongName, Song_SongType, Song_FileName, Song_Path from ktv_Song";
            using (DataTable dt = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongDataSqlStr, ""))
            {
                foreach (DataRow row in dt.AsEnumerable())
                {
                    SongDataIdList.Add(row["Song_Id"].ToString());
                    SongDataList.Add(row["Song_Lang"].ToString() + "|" + row["Song_Singer"].ToString() + "|" + row["Song_SongName"].ToString() + "|" + row["Song_SongType"].ToString());
                    SongDataLowCaseList.Add(row["Song_Lang"].ToString() + "|" + row["Song_Singer"].ToString().ToLower() + "|" + row["Song_SongName"].ToString().ToLower() + "|" + row["Song_SongType"].ToString().ToLower());
                    SongDataFilePathList.Add(Path.Combine(row["Song_Path"].ToString(), row["Song_FileName"].ToString()));
                }
            }

            SingerDataList = new List<string>();
            SingerDataLowCaseList = new List<string>();
            SingerDataTypeList = new List<string>();

            string SongSingerQuerySqlStr = "select Singer_Name, Singer_Type from ktv_Singer";
            using (DataTable dt = Db.GetDataTable(Global.CrazyktvDatabaseFile, SongSingerQuerySqlStr, ""))
            {
                foreach (DataRow row in dt.AsEnumerable())
                {
                    SingerDataList.Add(row["Singer_Name"].ToString());
                    SingerDataTypeList.Add(row["Singer_Type"].ToString());
                }
            }
            SingerDataLowCaseList = SingerDataList.ConvertAll(str => str.ToLower());

            AllSingerDataList = new List<string>();
            AllSingerDataLowCaseList = new List<string>();
            AllSingerDataTypeList = new List<string>();

            string SongAllSingerQuerySqlStr = "select Singer_Name, Singer_Type from ktv_AllSinger";
            using (DataTable dt = Db.GetDataTable(Global.CrazyktvSongMgrDatabaseFile, SongAllSingerQuerySqlStr, ""))
            {
                foreach (DataRow row in dt.AsEnumerable())
                {
                    AllSingerDataList.Add(row["Singer_Name"].ToString());
                    AllSingerDataTypeList.Add(row["Singer_Type"].ToString());
                }
            }
            AllSingerDataLowCaseList = AllSingerDataList.ConvertAll(str => str.ToLower());

            Global.DuplicateSongLog.Reset();
            Global.FailureSongLog.Reset();

            DupSongAddDT = new DataTable();
            DupSongAddDT.Columns.Add("Song_AddStatus", typeof(string));
            DupSongAddDT.Columns.Add("Song_Id", typeof(string));
            DupSongAddDT.Columns.Add("Song_Lang", typeof(string));
            DupSongAddDT.Columns.Add("Song_SingerType", typeof(int));
            DupSongAddDT.Columns.Add("Song_Singer", typeof(string));
            DupSongAddDT.Columns.Add("Song_SongName", typeof(string));
            DupSongAddDT.Columns.Add("Song_Track", typeof(int));
            DupSongAddDT.Columns.Add("Song_SongType", typeof(string));
            DupSongAddDT.Columns.Add("Song_Volume", typeof(int));
            DupSongAddDT.Columns.Add("Song_WordCount", typeof(int));
            DupSongAddDT.Columns.Add("Song_PlayCount", typeof(int));
            DupSongAddDT.Columns.Add("Song_MB", typeof(float));
            DupSongAddDT.Columns.Add("Song_CreatDate", typeof(DateTime));
            DupSongAddDT.Columns.Add("Song_FileName", typeof(string));
            DupSongAddDT.Columns.Add("Song_Path", typeof(string));
            DupSongAddDT.Columns.Add("Song_Spell", typeof(string));
            DupSongAddDT.Columns.Add("Song_SpellNum", typeof(string));
            DupSongAddDT.Columns.Add("Song_SongStroke", typeof(int));
            DupSongAddDT.Columns.Add("Song_PenStyle", typeof(string));
            DupSongAddDT.Columns.Add("Song_PlayState", typeof(int));
            DupSongAddDT.Columns.Add("Song_SrcPath", typeof(string));
            DupSongAddDT.Columns.Add("Song_SortIndex", typeof(string));
            DupSongAddDT.Columns.Add("Song_ReplayGain", typeof(string));
        }

        public static void DisposeSongDataTable()
        {
            SongDataIdList.Clear();
            SongDataList.Clear();
            SongDataLowCaseList.Clear();
            SongDataFilePathList.Clear();
            SingerDataList.Clear();
            SingerDataLowCaseList.Clear();
            SingerDataTypeList.Clear();
            AllSingerDataList.Clear();
            AllSingerDataLowCaseList.Clear();
            AllSingerDataTypeList.Clear();

            SongAddDT.Dispose();
            SongAddDT = null;
            GC.Collect();
        }

        #endregion

        #region --- SongAddSong 加入歌曲 ---

        public static void StartAddSong(int i)
        {
            // 判斷是否為重複歌曲
            string DuplicateSongId = "";
            float DuplicateSongMB = 0;
            string SongData = SongAddDT.Rows[i].Field<string>("Song_Lang") + "|" + SongAddDT.Rows[i].Field<string>("Song_Singer").ToLower() + "|" + SongAddDT.Rows[i].Field<string>("Song_SongName").ToLower() + "|" + SongAddDT.Rows[i].Field<string>("Song_SongType").ToLower();

            CommonFunc.DupSongStatus DupSongStatus = CommonFunc.IsDupSong(SongAddDT.Rows[i].Field<string>("Song_Lang"), SongAddDT.Rows[i].Field<string>("Song_Singer"), SongAddDT.Rows[i].Field<int>("Song_SingerType"), SongAddDT.Rows[i].Field<string>("Song_SongName"), SongAddDT.Rows[i].Field<string>("Song_SongType"), SongDataLowCaseList);

            if (DupSongStatus.IsDupSong)
            {
                DuplicateSongId = SongDataIdList[DupSongStatus.DupSongIndex];
                string file = SongDataFilePathList[DupSongStatus.DupSongIndex];
                if (File.Exists(file))
                {
                    FileInfo f = new FileInfo(file);
                    DuplicateSongMB = float.Parse(((f.Length / 1024f) / 1024f).ToString("F2"));
                }

                switch (Global.SongAddDupSongMode)
                {
                    case "1":
                        lock (LockThis)
                        {
                            Global.TotalList[1]++;
                            Global.DuplicateSongLog.Add(SongAddDT.Rows[i].Field<string>("Song_SrcPath"));
                        }
                        break;
                    case "2":
                        DataRow row2 = DupSongAddDT.NewRow();
                        row2["Song_AddStatus"] = "重複歌曲ID: " + DuplicateSongId;
                        row2["Song_Id"] = DuplicateSongId;
                        row2["Song_Lang"] = SongAddDT.Rows[i].Field<string>("Song_Lang");
                        row2["Song_SingerType"] = SongAddDT.Rows[i].Field<int>("Song_SingerType");
                        row2["Song_Singer"] = SongAddDT.Rows[i].Field<string>("Song_Singer");
                        row2["Song_SongName"] = SongAddDT.Rows[i].Field<string>("Song_SongName");
                        row2["Song_Track"] = SongAddDT.Rows[i].Field<int>("Song_Track");
                        row2["Song_SongType"] = SongAddDT.Rows[i].Field<string>("Song_SongType");
                        row2["Song_Volume"] = SongAddDT.Rows[i].Field<int>("Song_Volume");
                        row2["Song_WordCount"] = SongAddDT.Rows[i].Field<int>("Song_WordCount");
                        row2["Song_PlayCount"] = SongAddDT.Rows[i].Field<int>("Song_PlayCount");
                        row2["Song_MB"] = SongAddDT.Rows[i].Field<float>("Song_MB");
                        row2["Song_CreatDate"] = SongAddDT.Rows[i].Field<DateTime>("Song_CreatDate");
                        row2["Song_FileName"] = Path.GetFileName(SongDataFilePathList[DupSongStatus.DupSongIndex]);
                        row2["Song_Path"] = Path.GetDirectoryName(SongDataFilePathList[DupSongStatus.DupSongIndex]) + @"\"; 
                        row2["Song_Spell"] = SongAddDT.Rows[i].Field<string>("Song_Spell");
                        row2["Song_SpellNum"] = SongAddDT.Rows[i].Field<string>("Song_SpellNum");
                        row2["Song_SongStroke"] = SongAddDT.Rows[i].Field<int>("Song_SongStroke");
                        row2["Song_PenStyle"] = SongAddDT.Rows[i].Field<string>("Song_PenStyle");
                        row2["Song_PlayState"] = SongAddDT.Rows[i].Field<int>("Song_PlayState");
                        row2["Song_SrcPath"] = SongAddDT.Rows[i].Field<string>("Song_SrcPath");
                        row2["Song_SortIndex"] = "1";
                        row2["Song_ReplayGain"] = SongAddDT.Rows[i].Field<string>("Song_ReplayGain");
                        DupSongAddDT.Rows.Add(row2);
                        break;
                    case "3":
                        if (SongAddDT.Rows[i].Field<float>("Song_MB") > DuplicateSongMB)
                        {
                            DataRow row3 = DupSongAddDT.NewRow();
                            row3["Song_AddStatus"] = "重複歌曲";
                            row3["Song_Id"] = DuplicateSongId;
                            row3["Song_Lang"] = SongAddDT.Rows[i].Field<string>("Song_Lang");
                            row3["Song_SingerType"] = SongAddDT.Rows[i].Field<int>("Song_SingerType");
                            row3["Song_Singer"] = SongAddDT.Rows[i].Field<string>("Song_Singer");
                            row3["Song_SongName"] = SongAddDT.Rows[i].Field<string>("Song_SongName");
                            row3["Song_Track"] = SongAddDT.Rows[i].Field<int>("Song_Track");
                            row3["Song_SongType"] = SongAddDT.Rows[i].Field<string>("Song_SongType");
                            row3["Song_Volume"] = SongAddDT.Rows[i].Field<int>("Song_Volume");
                            row3["Song_WordCount"] = SongAddDT.Rows[i].Field<int>("Song_WordCount");
                            row3["Song_PlayCount"] = SongAddDT.Rows[i].Field<int>("Song_PlayCount");
                            row3["Song_MB"] = SongAddDT.Rows[i].Field<float>("Song_MB");
                            row3["Song_CreatDate"] = SongAddDT.Rows[i].Field<DateTime>("Song_CreatDate");
                            row3["Song_FileName"] = Path.GetFileName(SongDataFilePathList[DupSongStatus.DupSongIndex]);
                            row3["Song_Path"] = Path.GetDirectoryName(SongDataFilePathList[DupSongStatus.DupSongIndex]) + @"\";
                            row3["Song_Spell"] = SongAddDT.Rows[i].Field<string>("Song_Spell");
                            row3["Song_SpellNum"] = SongAddDT.Rows[i].Field<string>("Song_SpellNum");
                            row3["Song_SongStroke"] = SongAddDT.Rows[i].Field<int>("Song_SongStroke");
                            row3["Song_PenStyle"] = SongAddDT.Rows[i].Field<string>("Song_PenStyle");
                            row3["Song_PlayState"] = SongAddDT.Rows[i].Field<int>("Song_PlayState");
                            row3["Song_SrcPath"] = SongAddDT.Rows[i].Field<string>("Song_SrcPath");
                            row3["Song_SortIndex"] = "1";
                            row3["Song_ReplayGain"] = SongAddDT.Rows[i].Field<string>("Song_ReplayGain");
                            DupSongAddDT.Rows.Add(row3);
                        }
                        else
                        {
                            lock (LockThis)
                            {
                                Global.TotalList[1]++;
                                Global.DuplicateSongLog.Add(SongAddDT.Rows[i].Field<string>("Song_SrcPath"));
                            }
                        }
                        break;
                }
            }
            else
            {
                string SongId = SongAddDT.Rows[i].Field<string>("Song_Id"); ;
                string SongLang = SongAddDT.Rows[i].Field<string>("Song_Lang");
                int SongSingerType = SongAddDT.Rows[i].Field<int>("Song_SingerType");
                string SongSinger = SongAddDT.Rows[i].Field<string>("Song_Singer");
                string SongSongName = SongAddDT.Rows[i].Field<string>("Song_SongName");
                int SongTrack = SongAddDT.Rows[i].Field<int>("Song_Track");
                string SongSongType = SongAddDT.Rows[i].Field<string>("Song_SongType");
                int SongVolume = SongAddDT.Rows[i].Field<int>("Song_Volume");
                int SongWordCount = SongAddDT.Rows[i].Field<int>("Song_WordCount");
                int SongPlayCount = SongAddDT.Rows[i].Field<int>("Song_PlayCount");
                float SongMB = SongAddDT.Rows[i].Field<float>("Song_MB");
                DateTime SongCreatDate = SongAddDT.Rows[i].Field<DateTime>("Song_CreatDate");
                string SongFileName = "";
                string SongPath = "";
                string SongSpell = SongAddDT.Rows[i].Field<string>("Song_Spell");
                string SongSpellNum = SongAddDT.Rows[i].Field<string>("Song_SpellNum");
                int SongSongStroke = SongAddDT.Rows[i].Field<int>("Song_SongStroke");
                string SongPenStyle = SongAddDT.Rows[i].Field<string>("Song_PenStyle");
                int SongPlayState = SongAddDT.Rows[i].Field<int>("Song_PlayState");
                string SongReplayGain = SongAddDT.Rows[i].Field<string>("Song_ReplayGain");

                string SongAddSinger = "0";
                string SongAddAllSinger = "0";
                
                string SongSrcPath = SongAddDT.Rows[i].Field<string>("Song_SrcPath");
                string SongExtension = Path.GetExtension(SongSrcPath);

                string SingerName = SongSinger;

                // SingerName bug
                bool SingerNameisEmpty = false;
                if (SongSinger == "")
                {
                    SingerNameisEmpty = true;

                    Global.FailureSongLog.Add("歌手名稱空白: 階段1 [" + SongData + "]");
                }

                // 判斷是否要加入歌手資料至歌手資料庫
                if (SongSingerType != 3)
                {
                    // 查找資料庫歌手表
                    if (SingerDataList.Count > 0)
                    {
                        if (SingerDataLowCaseList.IndexOf(SingerName.ToLower()) < 0)
                        {
                            SongAddSinger = "1";
                        }
                    }
                    else
                    {
                        SongAddSinger = "1";
                    }
                }
                else
                {
                    List<string> list = CommonFunc.GetChorusSingerList(SingerName);
                    foreach (string str in list)
                    {
                        string SingerStr = Regex.Replace(str, @"^\s*|\s*$", ""); //去除頭尾空白
                        if (ChorusSingerList.ConvertAll(x => x.ToLower()).IndexOf(SingerStr.ToLower()) < 0)
                        {
                            ChorusSingerList.Add(SingerStr);
                        }
                    }
                    list.Clear();
                    list = null;
                }

                // 判斷是否要新增歌曲類別
                if (SongSongType != "")
                {
                    Regex r = new Regex("^" + SongSongType + ",|," + SongSongType + ",|," + SongSongType + "$");
                    if (!r.IsMatch(Global.SongMgrSongType))
                    {
                        Global.SongMgrSongType = Global.SongMgrSongType + "," + SongSongType;
                    }
                }

                // 自訂編號; 不合用時自動分配編號
                if (!(Global.SongAddUseCustomSongID && SongId != "" && SongIds.TryClaim(SongId, SongLang)))
                {
                    SongId = SongIds.Take(SongLang);
                }

                SongPath = Path.GetDirectoryName(SongSrcPath) + @"\";
                SongFileName = Path.GetFileName(SongSrcPath);

                if (LibraryPlacement.MovesFiles)
                {
                    SongRecord song = new SongRecord
                    {
                        Id = SongId, Lang = SongLang, SingerType = SongSingerType.ToString(), Singer = SongSinger, SongName = SongSongName,
                        Track = SongTrack.ToString(), SongType = SongSongType, FileName = SongFileName, Path = SongPath,
                    };
                    string SongDestPath = LibraryPlacement.Destination(song, PlacementPurpose.Add);
                    SongPath = Path.GetDirectoryName(SongDestPath) + @"\";
                    SongFileName = Path.GetFileName(SongDestPath);
                }

                if (SongSinger.Length > 60)
                {
                    Global.TotalList[2]++;
                    Global.FailureSongLog.Add("歌手名稱超過60字元: " + SongSrcPath);
                }
                else if (SongSongName.Length > 80)
                {
                    Global.TotalList[2]++;
                    Global.FailureSongLog.Add("歌曲名稱超過80字元: " + SongSrcPath);
                }
                // SingerName bug
                else if (SongSinger == "")
                {
                    SingerNameisEmpty = true;

                    Global.FailureSongLog.Add("歌手名稱空白: 階段2 [" + SongData + "]");
                }
                else
                {
                    bool FileIOError = false;
                    if (LibraryPlacement.MovesFiles)
                    {
                        string SongDestPath = Path.Combine(SongPath, SongFileName);
                        if (!LibraryPlacement.Import(SongSrcPath, SongDestPath, Global.SongMgrSongAddMode, Global.SongMgrBackupRemoveSong))
                        {
                            FileIOError = true;
                            lock (LockThis) { Global.TotalList[2]++; }
                            Global.FailureSongLog.Add("檔案處理發生錯誤: " + SongDestPath + "(唯讀或使用中)");
                        }
                    }

                    // SingerName bug
                    if (SingerNameisEmpty)
                    {
                        lock (LockThis) { Global.TotalList[2]++; }
                    }

                    if (!FileIOError && !SingerNameisEmpty)
                    {
                        SongRecord SongAddValue = new SongRecord
                        {
                            Id = SongId, Lang = SongLang, SingerType = SongSingerType.ToString(), Singer = SongSinger, SongName = SongSongName,
                            Track = SongTrack.ToString(), SongType = SongSongType, Volume = SongVolume.ToString(), WordCount = SongWordCount.ToString(),
                            PlayCount = SongPlayCount.ToString(), MB = SongMB.ToString(), CreatDate = SongCreatDate.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture),
                            FileName = SongFileName, Path = SongPath, Spell = SongSpell, SpellNum = SongSpellNum, SongStroke = SongSongStroke.ToString(),
                            PenStyle = SongPenStyle, PlayState = SongPlayState.ToString(), AddSinger = SongAddSinger, AddAllSinger = SongAddAllSinger, ReplayGain = SongReplayGain,
                        };
                        SongAddSong.SongAddValueList.Add(SongAddValue);

                        lock (LockThis)
                        {
                            SongDataIdList.Add(SongId);
                            Global.TotalList[0]++;
                            NoteSingerTypeCorrection(SongSinger, SongSingerType);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// A solo song whose 歌手類別 is definite, by a 歌庫歌手 still listed as 其他 / 新進歌星 (typically first added
        /// from a 合唱): note that ktv_Singer, and the singer's songs still provisional, should take the song's type.
        /// Later songs in the batch see the new type.
        /// </summary>
        private static void NoteSingerTypeCorrection(string singer, int songSingerType)
        {
            if (SingerTypeCorrections == null) return;
            int index = SingerDataLowCaseList.IndexOf(singer.ToLower());
            if (index < 0) return;

            string type = songSingerType.ToString();
            if (!ProvisionalSingerType.ShouldReplace(SingerDataTypeList[index], type)) return;

            SingerTypeCorrections[SingerDataList[index]] = (SingerDataTypeList[index], type);
            SingerDataTypeList[index] = type;
        }

        #endregion

        #region --- SongAddSong 更新歌曲 ---

        public static void StartUpdateSong(int i)
        {
            string SongId = DupSongAddDT.Rows[i].Field<string>("Song_Id");
            string SongLang = DupSongAddDT.Rows[i].Field<string>("Song_Lang");
            int SongSingerType = DupSongAddDT.Rows[i].Field<int>("Song_SingerType");
            string SongSinger = DupSongAddDT.Rows[i].Field<string>("Song_Singer");
            string SongSongName = DupSongAddDT.Rows[i].Field<string>("Song_SongName");
            int SongTrack = DupSongAddDT.Rows[i].Field<int>("Song_Track");
            string SongSongType = DupSongAddDT.Rows[i].Field<string>("Song_SongType");
            int SongVolume = DupSongAddDT.Rows[i].Field<int>("Song_Volume");
            int SongWordCount = DupSongAddDT.Rows[i].Field<int>("Song_WordCount");
            int SongPlayCount = DupSongAddDT.Rows[i].Field<int>("Song_PlayCount");
            float SongMB = DupSongAddDT.Rows[i].Field<float>("Song_MB");
            DateTime SongCreatDate = DupSongAddDT.Rows[i].Field<DateTime>("Song_CreatDate");
            string SongFileName = DupSongAddDT.Rows[i].Field<string>("Song_FileName");
            string SongPath = DupSongAddDT.Rows[i].Field<string>("Song_Path");
            string SongSpell = DupSongAddDT.Rows[i].Field<string>("Song_Spell");
            string SongSpellNum = DupSongAddDT.Rows[i].Field<string>("Song_SpellNum");
            int SongSongStroke = DupSongAddDT.Rows[i].Field<int>("Song_SongStroke");
            string SongPenStyle = DupSongAddDT.Rows[i].Field<string>("Song_PenStyle");
            int SongPlayState = DupSongAddDT.Rows[i].Field<int>("Song_PlayState");
            string SongSrcPath = DupSongAddDT.Rows[i].Field<string>("Song_SrcPath");
            string SongExtension = Path.GetExtension(SongSrcPath);
            string SongReplayGain = DupSongAddDT.Rows[i].Field<string>("Song_ReplayGain");

            // 判斷是否要新增歌曲類別
            if (SongSongType != "")
            {
                Regex r = new Regex("^" + SongSongType + ",|," + SongSongType + ",|," + SongSongType + "$");
                if (!r.IsMatch(Global.SongMgrSongType))
                {
                    Global.SongMgrSongType = Global.SongMgrSongType + "," + SongSongType;
                }
            }

            // 移除原有歌曲
            bool DeleteError = false;

            if (LibraryPlacement.MovesFiles)
            {
                string oldfile = Path.Combine(SongPath, SongFileName);

                if (File.Exists(oldfile) && !LibraryPlacement.IsSameFile(oldfile, SongSrcPath))
                {
                    if (!LibraryPlacement.Remove(oldfile, Global.SongMgrBackupRemoveSong))
                    {
                        DeleteError = true;
                        lock (LockThis) { Global.TotalList[2]++; }
                        Global.SongLog.Add("【加歌頁面】重複歌曲原有檔案是唯讀檔或正在使用中: " + oldfile);
                    }
                }
                else
                {
                    Global.SongLog.Add("【加歌頁面】重複歌曲原有檔案不存在或為同檔案,已自動忽略移除原有檔案: " + oldfile);
                }
            }

            if (!DeleteError)
            {
                lock (LockThis) { Global.TotalList[4]++; }

                if (LibraryPlacement.MovesFiles)
                {
                    SongRecord song = new SongRecord
                    {
                        Id = SongId, Lang = SongLang, SingerType = SongSingerType.ToString(), Singer = SongSinger, SongName = SongSongName,
                        Track = SongTrack.ToString(), SongType = SongSongType, FileName = SongFileName, Path = SongPath,
                    };
                    string SongDestPath = LibraryPlacement.Destination(song, PlacementPurpose.Relocate);
                    SongPath = Path.GetDirectoryName(SongDestPath) + @"\";
                    SongFileName = Path.GetFileNameWithoutExtension(SongDestPath) + SongExtension;
                }
                else
                {
                    SongPath = Path.GetDirectoryName(SongSrcPath) + @"\";
                    SongFileName = Path.GetFileNameWithoutExtension(SongSrcPath) + SongExtension;
                }

                if (SongSinger.Length > 60)
                {
                    Global.TotalList[2]++;
                    Global.FailureSongLog.Add("歌手名稱超過60字元: " + SongSrcPath);
                }
                else if (SongSongName.Length > 80)
                {
                    Global.TotalList[2]++;
                    Global.FailureSongLog.Add("歌曲名稱超過80字元: " + SongSrcPath);
                }
                else
                {
                    bool FileIOError = false;
                    if (LibraryPlacement.MovesFiles)
                    {
                        string SongDestPath = Path.Combine(SongPath, SongFileName);
                        if (!LibraryPlacement.Import(SongSrcPath, SongDestPath, Global.SongMgrSongAddMode, Global.SongMgrBackupRemoveSong))
                        {
                            FileIOError = true;
                            lock (LockThis) { Global.TotalList[2]++; }
                            Global.FailureSongLog.Add("檔案處理發生錯誤: " + SongDestPath + " (唯讀或使用中)");
                        }
                    }

                    if (!FileIOError)
                    {
                        SongRecord SongAddValue = new SongRecord
                        {
                            Id = SongId, Lang = SongLang, SingerType = SongSingerType.ToString(), Singer = SongSinger, SongName = SongSongName,
                            Track = SongTrack.ToString(), SongType = SongSongType, Volume = SongVolume.ToString(), WordCount = SongWordCount.ToString(),
                            PlayCount = SongPlayCount.ToString(), MB = SongMB.ToString(), CreatDate = SongCreatDate.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture),
                            FileName = SongFileName, Path = SongPath, Spell = SongSpell, SpellNum = SongSpellNum, SongStroke = SongSongStroke.ToString(),
                            PenStyle = SongPenStyle, PlayState = SongPlayState.ToString(), ReplayGain = SongReplayGain,
                        };
                        SongAddSong.SongAddValueList.Add(SongAddValue);
                        lock (LockThis) { Global.TotalList[3]++; }
                    }
                }
            }
        }

        #endregion


    }
}
