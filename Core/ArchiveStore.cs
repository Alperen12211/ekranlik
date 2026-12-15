using Microsoft.Data.Sqlite;

namespace EkranArsivi.Core;

public sealed record ScreenshotItem(long Id, string Path, string Name, string Snippet, string OcrText, string Hash, DateTime Modified, bool Favorite, string Tags, string Note, bool Missing = false);
public sealed record FolderItem(string Path, bool Enabled = true);

public sealed class ArchiveStore
{
    private readonly string _connectionString;
    public string DataDirectory { get; }
    public string CacheDirectory { get; }
    public ArchiveStore(string? dataDirectory=null)
    {
        DataDirectory = dataDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EkranArsivi");
        CacheDirectory = Path.Combine(DataDirectory, "cache");
        Directory.CreateDirectory(DataDirectory); Directory.CreateDirectory(CacheDirectory);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(DataDirectory, "archive.db"), Mode = SqliteOpenMode.ReadWriteCreate, Cache = SqliteCacheMode.Shared }.ToString();
        Initialize();
    }
    private SqliteConnection Open() { var c = new SqliteConnection(_connectionString); c.Open(); return c; }
    private void Initialize()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; CREATE TABLE IF NOT EXISTS Items(Id INTEGER PRIMARY KEY, Path TEXT NOT NULL UNIQUE, Name TEXT NOT NULL, Hash TEXT NOT NULL DEFAULT '', Modified TEXT NOT NULL, Size INTEGER NOT NULL DEFAULT 0, OcrText TEXT NOT NULL DEFAULT '', Favorite INTEGER NOT NULL DEFAULT 0, Tags TEXT NOT NULL DEFAULT '', Note TEXT NOT NULL DEFAULT '', Missing INTEGER NOT NULL DEFAULT 0, IndexedAt TEXT NOT NULL); CREATE VIRTUAL TABLE IF NOT EXISTS Search USING fts5(Name, Path, OcrText, Tags, Note); CREATE TABLE IF NOT EXISTS Folders(Path TEXT PRIMARY KEY, Enabled INTEGER NOT NULL DEFAULT 1); CREATE INDEX IF NOT EXISTS IX_Items_Hash ON Items(Hash); CREATE INDEX IF NOT EXISTS IX_Items_Modified ON Items(Modified);";
        cmd.ExecuteNonQuery();
        EnsureColumn(c,"Items","Size","INTEGER NOT NULL DEFAULT 0");
        EnsureColumn(c,"Items","IndexVersion","TEXT NOT NULL DEFAULT ''");
    }
    private static void EnsureColumn(SqliteConnection connection,string table,string column,string definition)
    {
        using var query=connection.CreateCommand();query.CommandText=$"PRAGMA table_info({table})";
        using var reader=query.ExecuteReader();var exists=false;while(reader.Read())if(reader.GetString(1)==column){exists=true;break;}reader.Close();
        if(!exists){using var alter=connection.CreateCommand();alter.CommandText=$"ALTER TABLE {table} ADD COLUMN {column} {definition}";alter.ExecuteNonQuery();}
    }
    public async Task<List<string>> GetFoldersAsync()
    {
        using var c = Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT Path FROM Folders WHERE Enabled=1 ORDER BY Path";
        var result = new List<string>(); using var r = await cmd.ExecuteReaderAsync(); while (await r.ReadAsync()) result.Add(r.GetString(0)); return result;
    }
    public async Task AddFolderAsync(string path)
    {
        using var c = Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "INSERT INTO Folders(Path,Enabled) VALUES($p,1) ON CONFLICT(Path) DO UPDATE SET Enabled=1"; cmd.Parameters.AddWithValue("$p", path); await cmd.ExecuteNonQueryAsync();
    }
    public async Task RemoveFolderAsync(string path)
    {
        using var c = Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "UPDATE Folders SET Enabled=0 WHERE Path=$p"; cmd.Parameters.AddWithValue("$p", path); await cmd.ExecuteNonQueryAsync();
    }
    public async Task<bool> IsCurrentAsync(string path, DateTime modified, long size,string indexVersion)
    {
        using var c=Open();using var q=c.CreateCommand();q.CommandText="SELECT 1 FROM Items WHERE Path=$p AND Modified=$m AND Size=$s AND IndexVersion=$v AND Missing=0 LIMIT 1";q.Parameters.AddWithValue("$p",path);q.Parameters.AddWithValue("$m",modified.ToString("O"));q.Parameters.AddWithValue("$s",size);q.Parameters.AddWithValue("$v",indexVersion);return await q.ExecuteScalarAsync() is not null;
    }
    public async Task UpsertAsync(string path, string hash, string text, DateTime modified, long size,string indexVersion)
    {
        var name = System.IO.Path.GetFileName(path); using var c = Open(); using var tx = c.BeginTransaction();
        using (var q = c.CreateCommand()) { q.Transaction=tx; q.CommandText="INSERT INTO Items(Path,Name,Hash,Modified,Size,OcrText,IndexedAt,IndexVersion) VALUES($p,$n,$h,$m,$s,$t,$i,$v) ON CONFLICT(Path) DO UPDATE SET Name=excluded.Name,Hash=excluded.Hash,Modified=excluded.Modified,Size=excluded.Size,OcrText=excluded.OcrText,Missing=0,IndexedAt=excluded.IndexedAt,IndexVersion=excluded.IndexVersion"; q.Parameters.AddWithValue("$p",path); q.Parameters.AddWithValue("$n",name); q.Parameters.AddWithValue("$h",hash); q.Parameters.AddWithValue("$m",modified.ToString("O")); q.Parameters.AddWithValue("$s",size); q.Parameters.AddWithValue("$t",text); q.Parameters.AddWithValue("$i",DateTime.UtcNow.ToString("O"));q.Parameters.AddWithValue("$v",indexVersion); await q.ExecuteNonQueryAsync(); }
        long id; using (var q=c.CreateCommand()) { q.Transaction=tx; q.CommandText="SELECT Id FROM Items WHERE Path=$p"; q.Parameters.AddWithValue("$p",path); id=(long)(await q.ExecuteScalarAsync() ?? 0L); }
        using (var q=c.CreateCommand()) { q.Transaction=tx; q.CommandText="DELETE FROM Search WHERE rowid=$id; INSERT INTO Search(rowid,Name,Path,OcrText,Tags,Note) SELECT Id,Name,Path,OcrText,Tags,Note FROM Items WHERE Id=$id"; q.Parameters.AddWithValue("$id",id); await q.ExecuteNonQueryAsync(); }
        await tx.CommitAsync();
    }
    public async Task<List<ScreenshotItem>> SearchAsync(string search, string mode, int limit=120, int offset=0, string? folderScope=null)
    {
        using var c=Open(); using var cmd=c.CreateCommand(); var where="";
        var match=BuildMatch(search);
        if (!string.IsNullOrWhiteSpace(match)) { where=" AND Search MATCH $match"; cmd.Parameters.AddWithValue("$match",match); }
        if(mode=="favorites") where += " AND Items.Favorite=1 AND Items.Missing=0";
        else if(mode=="today") { where += " AND Items.Missing=0 AND Items.Modified >= $today"; cmd.Parameters.AddWithValue("$today",DateTime.Today.ToUniversalTime().ToString("O")); }
        else if(mode=="duplicates") where += " AND Items.Missing=0 AND Items.Hash IN (SELECT Hash FROM Items WHERE Hash<>'' AND Missing=0 GROUP BY Hash HAVING COUNT(*)>1)";
        else if(mode=="missing") where += " AND Items.Missing=1";
        else where += " AND Items.Missing=0";
        if(!string.IsNullOrWhiteSpace(folderScope)){where += " AND substr(Items.Path,1,length($folder))=$folder COLLATE NOCASE";cmd.Parameters.AddWithValue("$folder",folderScope);}
        cmd.CommandText=$"SELECT Items.Id,Items.Path,Items.Name,CASE WHEN $has=1 THEN snippet(Search,2,'‹','›','…',18) ELSE substr(Items.OcrText,1,220) END,Items.OcrText,Items.Hash,Items.Modified,Items.Favorite,Items.Tags,Items.Note,Items.Missing FROM Items JOIN Search ON Search.rowid=Items.Id WHERE 1=1{where} ORDER BY Items.Modified DESC LIMIT $limit OFFSET $offset";
        cmd.Parameters.AddWithValue("$has",string.IsNullOrWhiteSpace(match)?0:1); cmd.Parameters.AddWithValue("$limit",limit);cmd.Parameters.AddWithValue("$offset",offset);
        var list=new List<ScreenshotItem>(); using var r=await cmd.ExecuteReaderAsync();
        while(await r.ReadAsync()) list.Add(new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.IsDBNull(3)?"":r.GetString(3),r.GetString(4),r.GetString(5),DateTime.TryParse(r.GetString(6),out var dt)?dt:DateTime.MinValue,r.GetInt32(7)!=0,r.GetString(8),r.GetString(9),r.GetInt32(10)!=0)); return list;
    }
    private static string BuildMatch(string input)
    {
        if(string.IsNullOrWhiteSpace(input)) return "";
        var terms=System.Text.RegularExpressions.Regex.Matches(input,"\\\"([^\\\"]+)\\\"|(\\S+)").Select(m=>m.Groups[1].Success?m.Groups[1].Value:m.Groups[2].Value).Where(x=>x.Length>0).Take(12).ToArray();
        return string.Join(" AND ",terms.Select(t=>"\""+t.Replace("\"","\"\"")+"\"*"));
    }
    public async Task SetFavoriteAsync(long id,bool fav) { using var c=Open(); using var q=c.CreateCommand(); q.CommandText="UPDATE Items SET Favorite=$f WHERE Id=$id"; q.Parameters.AddWithValue("$f",fav?1:0);q.Parameters.AddWithValue("$id",id); await q.ExecuteNonQueryAsync(); }
    public async Task SaveDetailsAsync(long id,string tags,string note)
    {
        using var c=Open(); using var tx=c.BeginTransaction(); using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="UPDATE Items SET Tags=$t,Note=$n WHERE Id=$id";q.Parameters.AddWithValue("$t",tags);q.Parameters.AddWithValue("$n",note);q.Parameters.AddWithValue("$id",id);await q.ExecuteNonQueryAsync();}
        using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="DELETE FROM Search WHERE rowid=$id; INSERT INTO Search(rowid,Name,Path,OcrText,Tags,Note) SELECT Id,Name,Path,OcrText,Tags,Note FROM Items WHERE Id=$id";q.Parameters.AddWithValue("$id",id);await q.ExecuteNonQueryAsync();} await tx.CommitAsync();
    }
    public async Task SetMissingAsync(string path) { using var c=Open();using var q=c.CreateCommand();q.CommandText="UPDATE Items SET Missing=1 WHERE Path=$p";q.Parameters.AddWithValue("$p",path);await q.ExecuteNonQueryAsync(); }
}
