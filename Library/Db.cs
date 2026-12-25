using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.SQLite;
using System.IO;

namespace UltimateKtv;

public enum DbKind
{
	Access,
	SQLite
}

/// <summary>
/// Single entry point for the song database. Uses CrazySong.db (SQLite) when it exists next to the exe,
/// otherwise CrazySong.mdb (Access). Callers write "?" placeholders and pass values in the same order;
/// both providers bind them positionally. Access goes through <see cref="AccessDatabase"/> (pure managed, no ACE / Jet
/// OLE DB needed), which interprets only the SQL subset listed there.
/// </summary>
public static class Db
{
	public const string AccessFileName = "CrazySong.mdb";
	public const string SQLiteFileName = "CrazySong.db";

	public static DbKind Kind { get; }
	public static string FilePath { get; }
	public static bool IsAccess => Kind == DbKind.Access;

	/// <summary>Access 歌庫 (只在 <see cref="IsAccess"/> 時有值)。</summary>
	public static AccessDatabase Access => _access ?? throw new InvalidOperationException("The song database is not Access.");
	private static readonly AccessDatabase? _access;

	static Db()
	{
		string baseDir = AppDomain.CurrentDomain.BaseDirectory;
		string sqlitePath = Path.Combine(baseDir, SQLiteFileName);
		string accessPath = Path.Combine(baseDir, AccessFileName);
		if (File.Exists(sqlitePath) || !File.Exists(accessPath))
		{
			Kind = DbKind.SQLite;
			FilePath = sqlitePath;
			EnsureDefaultSqliteDatabase(sqlitePath);
		}
		else
		{
			Kind = DbKind.Access;
			FilePath = accessPath;
			_access = new AccessDatabase(FilePath);
		}
	}

	private static void EnsureDefaultSqliteDatabase(string sqlitePath)
	{
		bool isNew = !File.Exists(sqlitePath);
		if (isNew)
		{
			SQLiteConnection.CreateFile(sqlitePath);
		}

		using var connection = DbHelper.SQLite.OpenConn(sqlitePath);
		using var cmd = connection.CreateCommand();
		cmd.CommandText = """
			CREATE TABLE IF NOT EXISTS "ktv_Favorite" ("User_Id" TEXT, "Song_Id" TEXT, PRIMARY KEY ("User_Id", "Song_Id"));
			CREATE TABLE IF NOT EXISTS "ktv_Langauage" ("Langauage_Id" INTEGER, "Langauage_Name" TEXT, "Langauage_KeyWord" TEXT, PRIMARY KEY ("Langauage_Id"));
			CREATE TABLE IF NOT EXISTS "ktv_Phonetics" ("Word" TEXT, "Code" TEXT, "Spell" TEXT, "PenStyle" TEXT, "SortIdx" INTEGER, "Strokes" INTEGER);
			CREATE TABLE IF NOT EXISTS "ktv_Remote" ("Remote_Id" INTEGER, "Remote_Subject" TEXT, "Remote_Controler" INTEGER, "Remote_Controler2" INTEGER, "Remote_Name" TEXT, PRIMARY KEY ("Remote_Id"));
			CREATE TABLE IF NOT EXISTS "ktv_Singer" ("Singer_Id" INTEGER, "Singer_Name" TEXT, "Singer_Type" TEXT, "Singer_Spell" TEXT, "Singer_Strokes" INTEGER, "Singer_SpellNum" TEXT, "Singer_PenStyle" TEXT, PRIMARY KEY ("Singer_Id"));
			CREATE TABLE IF NOT EXISTS "ktv_SingerName" ("SingerName_Id" INTEGER, "SingerName_Num" TEXT, "SingerName_Name" TEXT, PRIMARY KEY ("SingerName_Id", "SingerName_Num"));
			CREATE TABLE IF NOT EXISTS "ktv_Song" ("Song_Id" TEXT, "Song_Path" TEXT, "Song_SongName" TEXT, "Song_Singer" TEXT, "Song_Spell" TEXT, "Song_WordCount" INTEGER, "Song_Volume" INTEGER, "Song_Track" INTEGER, "Song_Lang" TEXT, "Song_FileName" TEXT, "Song_PlayCount" INTEGER, "Song_PlayState" INTEGER, "Song_CreatDate" DATETIME, "Song_SingerType" INTEGER, "Song_SpellNum" TEXT, "Song_SongType" TEXT, "Song_SongStroke" INTEGER, "Song_MB" INTEGER, "Song_PenStyle" TEXT, "Song_ReplayGain" DOUBLE, PRIMARY KEY ("Song_Id"));
			CREATE TABLE IF NOT EXISTS "ktv_Swan" ("Swan_Id" INTEGER, "Swan_Name" TEXT, PRIMARY KEY ("Swan_Id"));
			CREATE TABLE IF NOT EXISTS "ktv_User" ("User_Id" TEXT, "User_Name" TEXT, PRIMARY KEY ("User_Id"));
			CREATE TABLE IF NOT EXISTS "ktv_Words" ("Words_Id" INTEGER, "Words_Name" TEXT, "Words_Number" INTEGER, PRIMARY KEY ("Words_Id"));
			CREATE TABLE IF NOT EXISTS "YoutubeFavorite" ("User_Id" TEXT, "VideoId" TEXT, "Name" TEXT, "Length" INTEGER, "CreatDate" DATETIME, PRIMARY KEY ("User_Id", "VideoId"));
			CREATE TABLE IF NOT EXISTS "YoutubeSongList" ("Id" TEXT, "Name" TEXT, "CreatDate" DATETIME, "Url" TEXT, "Singer" TEXT, "Lang" TEXT, "PlayCount" INTEGER, "Length" INTEGER, "FileName" TEXT, "FileSize" INTEGER, "Track" INTEGER, "Volume" INTEGER, "WordCount" INTEGER, PRIMARY KEY ("Id"));
			CREATE TABLE IF NOT EXISTS "ktv_DBVersion" ("DBVer" INTEGER);
			""";
		cmd.ExecuteNonQuery();
	}

	public static DataTable GetDataTable(string sql, params object?[] args)
	{
		if (IsAccess) return Access.Query(sql, args);
		using var connection = DbHelper.SQLite.OpenConn(FilePath);
		using var command = (SQLiteCommand)CreateCommand(connection, sql, args);
		using var adapter = new SQLiteDataAdapter(command);
		var table = new DataTable();
		adapter.Fill(table);
		return table;
	}

	public static List<Dictionary<string, object?>> GetDictionary(string sql, params object?[] args) =>
		GetDataTable(sql, args).ToDictionary();

	public static int ExecuteNonQuery(string sql, params object?[] args)
	{
		if (IsAccess) return Access.Execute(sql, args);
		using var connection = DbHelper.SQLite.OpenConn(FilePath);
		using var command = CreateCommand(connection, sql, args);
		return command.ExecuteNonQuery();
	}

	public static List<string> GetTableList() =>
		IsAccess ? Access.GetTableList() : DbHelper.SQLite.GetDBTableList(FilePath);

	private static DbCommand CreateCommand(DbConnection connection, string sql, object?[] args)
	{
		var command = connection.CreateCommand();
		command.CommandText = sql;
		foreach (var arg in args)
		{
			var parameter = command.CreateParameter();
			parameter.Value = arg ?? DBNull.Value;
			command.Parameters.Add(parameter);
		}
		return command;
	}
}
