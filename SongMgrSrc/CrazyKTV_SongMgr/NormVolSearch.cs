using System.Collections.Generic;
using System.Data;

namespace CrazyKTV_SongMgr
{
    /// <summary>
    /// 音量正規化分頁的搜尋：依 <see cref="SearchType"/> 和關鍵字從 ktv_Song 取出要分析的歌曲。
    /// 關鍵字和歌庫查詢一樣用 <see cref="SongSearch.Query.WhereContainsAny"/> 比對 (二進位比對的 InStr)：
    /// 不用 LIKE，因為 Jet 4.0 的 LIKE 和文字比對的 InStr 遇到帶濁點的片假名 (ガ、ド、パ…) 會回報「記憶體不足」，
    /// 有日文歌的歌庫一搜就失敗；InStr 也讓關鍵字裡的 % _ [ 照字面找。
    /// </summary>
    public static class NormVolSearch
    {
        /// <summary>搜尋方式，順序和分頁上的下拉選單一樣。</summary>
        public enum SearchType { Singer = 0, SongName = 1, Mandarin = 2, Taiwanese = 3, OtherLang = 4, All = 5 }

        /// <summary>歌手和歌名搜尋一定要有關鍵字，語系 (國語、台語、其他) 的關鍵字可有可無，有的話比對歌名
        /// (找歌手已經有「歌手」可選)；全部歌曲不看關鍵字。</summary>
        public static bool NeedsKeyword(SearchType type) => type == SearchType.Singer || type == SearchType.SongName;

        /// <summary>搜尋 <paramref name="databaseFile"/> (Access 或 SQLite)，關鍵字前後的空白不算。</summary>
        public static DataTable Run(SearchType type, string keyword, string databaseFile)
        {
            SongSearch.Query q = new SongSearch.Query("ktv_Song",
                "Song_Id, Song_Lang, Song_SongName, Song_Singer, Song_Volume, Song_Track, Song_Path, Song_FileName, Song_ReplayGain");

            switch (type)
            {
                case SearchType.Mandarin:  q.Where("Song_Lang = '國語'"); break;
                case SearchType.Taiwanese: q.Where("Song_Lang = '台語'"); break;
                case SearchType.OtherLang: q.Where("Song_Lang NOT IN ('國語', '台語')"); break;
            }

            // 原字和它的半形、全形各找一次，和歌庫查詢一樣 (「F4」也找得到「Ｆ４」)。
            keyword = (keyword ?? "").Trim();
            if (type != SearchType.All && keyword != "")
            {
                List<string> keywords = SongSearch.WithWidthForms(new[] { keyword });
                q.WhereContainsAny(type == SearchType.Singer ? "Song_Singer" : "Song_SongName", keywords);
            }

            return q.OrderBy("Song_Lang, Song_Singer, Song_SongName").Run(databaseFile);
        }
    }
}
