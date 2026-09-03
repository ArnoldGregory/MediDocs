using System.Diagnostics;
using System.Text;
using MediDocs.API.Models;
using MySqlConnector;

namespace MediDocs.API.Tests;

// Creates a scratch "medidocs_test" database (dropped + recreated on every run)
// by applying database/schema.sql via the MySQL command-line client, then hands
// DBHandler a connection string pointed at it. Integration tests stay fully
// hermetic: they never touch the real "medidocs" database.
//
// All records needed from the real server:
//   MEDIDOCS_TEST_CS  full connection string incl. Database (optional)
//   MEDIDOCS_ROOT_CS  admin connection string to create/drop the DB (optional)
public sealed class TestDbFixture : IDisposable
{
    public string AdminConnString { get; }
    public string TestConnString { get; }
    public string DatabaseName { get; }
    public DBHandler Db { get; }

    private readonly string _schemaPath;
    private static readonly object Gate = new();

    public TestDbFixture()
    {
        var root = LocateRepoRoot();
        _schemaPath = Path.Combine(root, "database", "schema.sql");
        if (!File.Exists(_schemaPath))
            throw new FileNotFoundException($"schema.sql not found at {_schemaPath}");

        AdminConnString = Environment.GetEnvironmentVariable("MEDIDOCS_ROOT_CS")
            ?? "Server=127.0.0.1;Port=3306;User ID=root;Password=Arnold10;";
        TestConnString = Environment.GetEnvironmentVariable("MEDIDOCS_TEST_CS")
            ?? "Server=127.0.0.1;Port=3306;User ID=root;Password=Arnold10;Database=medidocs_test;";
        DatabaseName = new MySqlConnectionStringBuilder(TestConnString).Database;

        // Serialize provisioning: xUnit parallelizes fixture classes by default.
        lock (Gate)
        {
            Provision();
        }

        Db = new DBHandler(TestConnString);
    }

    public void Dispose()
    {
        Db?.Dispose();
        GC.SuppressFinalize(this);
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "database")) &&
                Directory.Exists(Path.Combine(dir.FullName, "backend", "MediDocs.API")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Repository root not found (looking for database/schema.sql).");
    }

    private void Provision()
    {
        // 1. Globally drop the scratch DB so every run starts from seed data.
        using (var conn = new MySqlConnection(AdminConnString))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"DROP DATABASE IF EXISTS `{DatabaseName}`;";
            cmd.ExecuteNonQuery();
        }

        // 2. Rewrite schema.sql so the "USE medidocs" / DB name points at the
        //    scratch database, then apply it through the MySQL CLI client.
        var script = File.ReadAllText(_schemaPath, Encoding.UTF8);
        script = script.Replace("CREATE DATABASE IF NOT EXISTS medidocs",
            $"CREATE DATABASE IF NOT EXISTS {DatabaseName}");
        script = script.Replace("\nUSE medidocs;", $"\nUSE {DatabaseName};");

        var tmp = Path.Combine(Path.GetTempPath(), $"medidocs_test_{Guid.NewGuid():N}.sql");
        File.WriteAllText(tmp, script, new UTF8Encoding(false));

        try
        {
            RunClient(tmp);
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* best effort */ }
        }
    }

    private void RunClient(string scriptPath)
    {
        // Prefer mysqlsh (MySQL Shell) which honours DELIMITER; fall back to `mysql`.
        // Both are searched cross-platform (no hard-coded .exe assumption) so the
        // same fixture runs on Windows dev boxes and Linux CI runners (which only
        // ship the `mysql` CLI via the mysql-client-core package).
        var shell = FindOnPath("mysqlsh")
            ?? WellKnownPath(@"C:\Program Files\MySQL\MySQL Shell 8.0\bin\mysqlsh.exe")
            ?? FindOnPath("mysql")
            ?? throw new InvalidOperationException(
                "Neither `mysqlsh` nor `mysql` was found on PATH. Install the MySQL client " +
                "and retry, or point MEDIDOCS_TEST_CS at an already-seeded test database.");

        var admin = new MySqlConnectionStringBuilder(AdminConnString);
        // Do NOT add the target DB to the URI: the schema script creates it.
        string uri = $"mysql://{admin.UserID}:{admin.Password}@{(admin.Server ?? "127.0.0.1")}:{admin.Port}";

        var psi = new ProcessStartInfo
        {
            FileName = shell,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        if (Path.GetFileNameWithoutExtension(shell) == "mysqlsh")
        {
            psi.ArgumentList.Add("--sql");
            psi.ArgumentList.Add("--uri=" + uri);
            psi.ArgumentList.Add("--file=" + scriptPath);
        }
        else
        {
            psi.ArgumentList.Add($"--host={admin.Server ?? "127.0.0.1"}");
            psi.ArgumentList.Add($"--port={admin.Port}");
            psi.ArgumentList.Add($"--user={admin.UserID}");
            psi.ArgumentList.Add($"--password={admin.Password}");
            psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add($"SOURCE {scriptPath}");
        }

        using var proc = Process.Start(psi)!;
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new InvalidOperationException(
                $"MySQL schema apply failed (exit {proc.ExitCode}).\n{stderr}\n{stdout}");
    }

    private static string? FindOnPath(string name)
    {
        bool hasExe = OperatingSystem.IsWindows();
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try
            {
                // On Windows an extension is normally required; on Unix the
                // binary is a plain file with no extension.
                var candidates = hasExe
                    ? new[] { name + ".exe", name }
                    : new[] { name, name + ".exe" };
                foreach (var candidate in candidates)
                {
                    var full = Path.Combine(dir, candidate);
                    if (File.Exists(full)) return full;
                }
            }
            catch { /* unreadable PATH entry */ }
        }
        return null;
    }

    private static string? WellKnownPath(string path) => File.Exists(path) ? path : null;
}