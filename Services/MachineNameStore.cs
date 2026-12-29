namespace MiusicMaster.Services;

internal sealed class MachineNameStore
{
    private readonly JamDatabase _database;

    public MachineNameStore(JamDatabase database)
    {
        _database = database;
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS AdminMachineNames (
                IpAddress TEXT NOT NULL PRIMARY KEY,
                Name TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public Dictionary<string, string> List()
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT IpAddress, Name FROM AdminMachineNames";
        using var rows = cmd.ExecuteReader();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        while (rows.Read()) names.Add(rows.GetString(0), rows.GetString(1));
        return names;
    }

    public bool Save(string ipAddress, string name, bool createOnly)
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.Parameters.AddWithValue("$ipAddress", ipAddress);
        if (name.Length == 0)
        {
            cmd.CommandText = "DELETE FROM AdminMachineNames WHERE IpAddress = $ipAddress";
        }
        else
        {
            const string insert = "INSERT INTO AdminMachineNames (IpAddress, Name) VALUES ($ipAddress, $name)";
            cmd.CommandText = insert + (createOnly ? " ON CONFLICT(IpAddress) DO NOTHING"
                : " ON CONFLICT(IpAddress) DO UPDATE SET Name = excluded.Name");
            cmd.Parameters.AddWithValue("$name", name);
        }
        return cmd.ExecuteNonQuery() > 0;
    }
}
