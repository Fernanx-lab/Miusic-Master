using Microsoft.Data.Sqlite;

namespace MiusicMaster.Services;

public sealed class JamDatabase
{
    private readonly string _connectionString;
    public string DataDirectory { get; }

    public JamDatabase(IWebHostEnvironment env, IConfiguration config)
    {
        var folder = config["StickerDirectory"] ?? Path.Combine(env.ContentRootPath, "data");
        Directory.CreateDirectory(folder);
        DataDirectory = folder;
        // Preserva o arquivo e o volume já usados pelas figurinhas.
        _connectionString = new SqliteConnectionStringBuilder {
            DataSource = Path.Combine(folder, "stickers.db")
        }.ToString();
    }

    public SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString);
        db.Open();
        return db;
    }
}
