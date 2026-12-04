using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TestProofStudio.Core.Models;

namespace TestProofStudio.Core.Services;

public sealed class SqliteSessionRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _connectionString;

    public SqliteSessionRepository(AppPaths paths)
        : this(paths.DatabasePath)
    {
    }

    public SqliteSessionRepository(string databasePath)
    {
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void InitializeSchema()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Sessions (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                ClientName TEXT NOT NULL,
                EnvironmentName TEXT NOT NULL,
                TesterId TEXT NOT NULL,
                SourceWorkbookPath TEXT NOT NULL,
                WorkingWorkbookPath TEXT NOT NULL,
                ColumnMappingJson TEXT NOT NULL,
                LastActiveTestCaseId TEXT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                IsArchived INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS TestCases (
                Id TEXT PRIMARY KEY,
                SessionId TEXT NOT NULL,
                DisplayOrder INTEGER NOT NULL,
                SourceRowIndex INTEGER NOT NULL,
                SheetName TEXT NOT NULL,
                TestCaseId TEXT NOT NULL,
                Title TEXT NOT NULL,
                StepNumber TEXT NOT NULL,
                StepDescription TEXT NOT NULL,
                ExpectedResult TEXT NOT NULL,
                ActualResult TEXT NOT NULL,
                Status INTEGER NOT NULL,
                Notes TEXT NOT NULL,
                TesterId TEXT NOT NULL,
                ExecutedAt TEXT NULL,
                FOREIGN KEY (SessionId) REFERENCES Sessions(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_TestCases_Session ON TestCases(SessionId, DisplayOrder);

            CREATE TABLE IF NOT EXISTS Captures (
                Id TEXT PRIMARY KEY,
                TestCaseItemId TEXT NOT NULL,
                SequenceOrder INTEGER NOT NULL,
                EvidenceCode TEXT NOT NULL,
                RawImagePath TEXT NOT NULL,
                AnnotatedImagePath TEXT NOT NULL,
                CapturedAt TEXT NOT NULL,
                WindowTitle TEXT NOT NULL,
                ProcessName TEXT NOT NULL,
                TesterId TEXT NOT NULL,
                CaptureMode INTEGER NOT NULL,
                AnnotationsJson TEXT NOT NULL,
                Width INTEGER NOT NULL,
                Height INTEGER NOT NULL,
                Sha256Hash TEXT NOT NULL,
                FOREIGN KEY (TestCaseItemId) REFERENCES TestCases(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_Captures_TestCase ON Captures(TestCaseItemId, SequenceOrder);

            CREATE TABLE IF NOT EXISTS KeyValueStore (
                Key TEXT PRIMARY KEY,
                ValueJson TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public async Task SaveSessionAsync(TestSession session, IReadOnlyList<TestCaseItem> testCases, CancellationToken ct = default)
    {
        session.UpdatedAt = DateTimeOffset.UtcNow;

        await using var conn = OpenConnection();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        await UpsertSessionCoreAsync(conn, tx, session, ct);

        foreach (var tc in testCases)
        {
            tc.SessionId = session.Id;
            await UpsertTestCaseCoreAsync(conn, tx, tc, ct);
            foreach (var cap in tc.Captures)
            {
                cap.TestCaseItemId = tc.Id;
                await UpsertCaptureCoreAsync(conn, tx, cap, ct);
            }
        }

        await tx.CommitAsync(ct);
    }

    public async Task UpsertSessionAsync(TestSession session, CancellationToken ct = default)
    {
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await using var conn = OpenConnection();
        await UpsertSessionCoreAsync(conn, null, session, ct);
    }

    public async Task UpsertTestCaseAsync(TestCaseItem tc, CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await UpsertTestCaseCoreAsync(conn, null, tc, ct);
        await TouchSessionAsync(conn, tc.SessionId, tc.Id, ct);
    }

    public async Task UpsertCaptureAsync(ScreenshotCapture capture, string sessionId, CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await UpsertCaptureCoreAsync(conn, null, capture, ct);
        await TouchSessionAsync(conn, sessionId, capture.TestCaseItemId, ct);
    }

    public async Task DeleteCaptureAsync(string captureId, CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Captures WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", captureId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteSessionAsync(string sessionId, CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Sessions WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", sessionId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<TestSession>> GetAllSessionsAsync(CancellationToken ct = default)
    {
        var results = new List<TestSession>();
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Name, ClientName, EnvironmentName, TesterId, SourceWorkbookPath, WorkingWorkbookPath,
                   ColumnMappingJson, LastActiveTestCaseId, CreatedAt, UpdatedAt, IsArchived
            FROM Sessions
            WHERE IsArchived = 0
            ORDER BY UpdatedAt DESC;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(ReadSession(reader));
        }

        return results;
    }

    public async Task<TestSession?> GetMostRecentSessionAsync(CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Name, ClientName, EnvironmentName, TesterId, SourceWorkbookPath, WorkingWorkbookPath,
                   ColumnMappingJson, LastActiveTestCaseId, CreatedAt, UpdatedAt, IsArchived
            FROM Sessions
            WHERE IsArchived = 0
            ORDER BY UpdatedAt DESC
            LIMIT 1;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadSession(reader) : null;
    }

    public async Task<(TestSession Session, List<TestCaseItem> TestCases)?> LoadFullSessionAsync(string sessionId, CancellationToken ct = default)
    {
        await using var conn = OpenConnection();

        TestSession? session;
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT Id, Name, ClientName, EnvironmentName, TesterId, SourceWorkbookPath, WorkingWorkbookPath,
                       ColumnMappingJson, LastActiveTestCaseId, CreatedAt, UpdatedAt, IsArchived
                FROM Sessions
                WHERE Id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", sessionId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                return null;
            }
            session = ReadSession(reader);
        }

        var testCases = new List<TestCaseItem>();
        var byId = new Dictionary<string, TestCaseItem>(StringComparer.Ordinal);

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT Id, SessionId, DisplayOrder, SourceRowIndex, SheetName, TestCaseId, Title, StepNumber,
                       StepDescription, ExpectedResult, ActualResult, Status, Notes, TesterId, ExecutedAt
                FROM TestCases
                WHERE SessionId = $sid
                ORDER BY DisplayOrder ASC;
                """;
            cmd.Parameters.AddWithValue("$sid", sessionId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var item = new TestCaseItem
                {
                    Id = reader.GetString(0),
                    SessionId = reader.GetString(1),
                    DisplayOrder = reader.GetInt32(2),
                    SourceRowIndex = reader.GetInt32(3),
                    SheetName = reader.GetString(4),
                    TestCaseId = reader.GetString(5),
                    Title = reader.GetString(6),
                    StepNumber = reader.GetString(7),
                    StepDescription = reader.GetString(8),
                    ExpectedResult = reader.GetString(9),
                    ActualResult = reader.GetString(10),
                    Status = (TestStatus)reader.GetInt32(11),
                    Notes = reader.GetString(12),
                    TesterId = reader.GetString(13),
                    ExecutedAt = reader.IsDBNull(14) ? null : DateTimeOffset.Parse(reader.GetString(14), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                };
                testCases.Add(item);
                byId[item.Id] = item;
            }
        }

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT c.Id, c.TestCaseItemId, c.SequenceOrder, c.EvidenceCode, c.RawImagePath, c.AnnotatedImagePath,
                       c.CapturedAt, c.WindowTitle, c.ProcessName, c.TesterId, c.CaptureMode, c.AnnotationsJson,
                       c.Width, c.Height, c.Sha256Hash
                FROM Captures c
                INNER JOIN TestCases t ON c.TestCaseItemId = t.Id
                WHERE t.SessionId = $sid
                ORDER BY c.SequenceOrder ASC;
                """;
            cmd.Parameters.AddWithValue("$sid", sessionId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var cap = new ScreenshotCapture
                {
                    Id = reader.GetString(0),
                    TestCaseItemId = reader.GetString(1),
                    SequenceOrder = reader.GetInt32(2),
                    EvidenceCode = reader.GetString(3),
                    RawImagePath = reader.GetString(4),
                    AnnotatedImagePath = reader.GetString(5),
                    CapturedAt = DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                    WindowTitle = reader.GetString(7),
                    ProcessName = reader.GetString(8),
                    TesterId = reader.GetString(9),
                    CaptureMode = (CaptureMode)reader.GetInt32(10),
                    AnnotationsJson = reader.GetString(11),
                    Width = reader.GetInt32(12),
                    Height = reader.GetInt32(13),
                    Sha256Hash = reader.GetString(14)
                };

                if (byId.TryGetValue(cap.TestCaseItemId, out var owner))
                {
                    owner.Captures.Add(cap);
                }
            }
        }

        return (session, testCases);
    }

    public async Task<AppSettings> LoadSettingsAsync(CancellationToken ct = default)
    {
        var settings = await GetJsonAsync<AppSettings>("app_settings", ct);
        return settings ?? new AppSettings();
    }

    public Task SaveSettingsAsync(AppSettings settings, CancellationToken ct = default)
        => SetJsonAsync("app_settings", settings, ct);

    public async Task<LicenseInfo> LoadLicenseAsync(CancellationToken ct = default)
    {
        var license = await GetJsonAsync<LicenseInfo>("license_info", ct);
        return license ?? new LicenseInfo();
    }

    public Task SaveLicenseAsync(LicenseInfo license, CancellationToken ct = default)
        => SetJsonAsync("license_info", license, ct);

    private async Task<T?> GetJsonAsync<T>(string key, CancellationToken ct)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT ValueJson FROM KeyValueStore WHERE Key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        var raw = await cmd.ExecuteScalarAsync(ct) as string;
        return string.IsNullOrWhiteSpace(raw) ? default : JsonSerializer.Deserialize<T>(raw, JsonOptions);
    }

    private async Task SetJsonAsync<T>(string key, T value, CancellationToken ct)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO KeyValueStore (Key, ValueJson, UpdatedAt)
            VALUES ($k, $v, $u)
            ON CONFLICT(Key) DO UPDATE SET ValueJson = excluded.ValueJson, UpdatedAt = excluded.UpdatedAt;
            """;
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", JsonSerializer.Serialize(value, JsonOptions));
        cmd.Parameters.AddWithValue("$u", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static TestSession ReadSession(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        Name = reader.GetString(1),
        ClientName = reader.GetString(2),
        EnvironmentName = reader.GetString(3),
        TesterId = reader.GetString(4),
        SourceWorkbookPath = reader.GetString(5),
        WorkingWorkbookPath = reader.GetString(6),
        ColumnMappingJson = reader.GetString(7),
        LastActiveTestCaseId = reader.IsDBNull(8) ? null : reader.GetString(8),
        CreatedAt = DateTimeOffset.Parse(reader.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        UpdatedAt = DateTimeOffset.Parse(reader.GetString(10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        IsArchived = reader.GetInt32(11) != 0
    };

    private static async Task UpsertSessionCoreAsync(SqliteConnection conn, SqliteTransaction? tx, TestSession s, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO Sessions (Id, Name, ClientName, EnvironmentName, TesterId, SourceWorkbookPath, WorkingWorkbookPath,
                                  ColumnMappingJson, LastActiveTestCaseId, CreatedAt, UpdatedAt, IsArchived)
            VALUES ($id, $name, $client, $env, $tester, $src, $work, $map, $lastTc, $created, $updated, $arch)
            ON CONFLICT(Id) DO UPDATE SET
                Name = excluded.Name,
                ClientName = excluded.ClientName,
                EnvironmentName = excluded.EnvironmentName,
                TesterId = excluded.TesterId,
                SourceWorkbookPath = excluded.SourceWorkbookPath,
                WorkingWorkbookPath = excluded.WorkingWorkbookPath,
                ColumnMappingJson = excluded.ColumnMappingJson,
                LastActiveTestCaseId = excluded.LastActiveTestCaseId,
                UpdatedAt = excluded.UpdatedAt,
                IsArchived = excluded.IsArchived;
            """;
        cmd.Parameters.AddWithValue("$id", s.Id);
        cmd.Parameters.AddWithValue("$name", s.Name);
        cmd.Parameters.AddWithValue("$client", s.ClientName);
        cmd.Parameters.AddWithValue("$env", s.EnvironmentName);
        cmd.Parameters.AddWithValue("$tester", s.TesterId);
        cmd.Parameters.AddWithValue("$src", s.SourceWorkbookPath);
        cmd.Parameters.AddWithValue("$work", s.WorkingWorkbookPath);
        cmd.Parameters.AddWithValue("$map", s.ColumnMappingJson);
        cmd.Parameters.AddWithValue("$lastTc", (object?)s.LastActiveTestCaseId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created", s.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", s.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$arch", s.IsArchived ? 1 : 0);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task UpsertTestCaseCoreAsync(SqliteConnection conn, SqliteTransaction? tx, TestCaseItem tc, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO TestCases (Id, SessionId, DisplayOrder, SourceRowIndex, SheetName, TestCaseId, Title, StepNumber,
                                   StepDescription, ExpectedResult, ActualResult, Status, Notes, TesterId, ExecutedAt)
            VALUES ($id, $sid, $ord, $row, $sheet, $tcid, $title, $step, $desc, $exp, $act, $status, $notes, $tester, $exec)
            ON CONFLICT(Id) DO UPDATE SET
                DisplayOrder = excluded.DisplayOrder,
                SourceRowIndex = excluded.SourceRowIndex,
                SheetName = excluded.SheetName,
                TestCaseId = excluded.TestCaseId,
                Title = excluded.Title,
                StepNumber = excluded.StepNumber,
                StepDescription = excluded.StepDescription,
                ExpectedResult = excluded.ExpectedResult,
                ActualResult = excluded.ActualResult,
                Status = excluded.Status,
                Notes = excluded.Notes,
                TesterId = excluded.TesterId,
                ExecutedAt = excluded.ExecutedAt;
            """;
        cmd.Parameters.AddWithValue("$id", tc.Id);
        cmd.Parameters.AddWithValue("$sid", tc.SessionId);
        cmd.Parameters.AddWithValue("$ord", tc.DisplayOrder);
        cmd.Parameters.AddWithValue("$row", tc.SourceRowIndex);
        cmd.Parameters.AddWithValue("$sheet", tc.SheetName);
        cmd.Parameters.AddWithValue("$tcid", tc.TestCaseId);
        cmd.Parameters.AddWithValue("$title", tc.Title);
        cmd.Parameters.AddWithValue("$step", tc.StepNumber);
        cmd.Parameters.AddWithValue("$desc", tc.StepDescription);
        cmd.Parameters.AddWithValue("$exp", tc.ExpectedResult);
        cmd.Parameters.AddWithValue("$act", tc.ActualResult);
        cmd.Parameters.AddWithValue("$status", (int)tc.Status);
        cmd.Parameters.AddWithValue("$notes", tc.Notes);
        cmd.Parameters.AddWithValue("$tester", tc.TesterId);
        cmd.Parameters.AddWithValue("$exec", (object?)tc.ExecutedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task UpsertCaptureCoreAsync(SqliteConnection conn, SqliteTransaction? tx, ScreenshotCapture cap, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO Captures (Id, TestCaseItemId, SequenceOrder, EvidenceCode, RawImagePath, AnnotatedImagePath,
                                  CapturedAt, WindowTitle, ProcessName, TesterId, CaptureMode, AnnotationsJson,
                                  Width, Height, Sha256Hash)
            VALUES ($id, $tcid, $seq, $code, $raw, $ann, $at, $win, $proc, $tester, $mode, $json, $w, $h, $sha)
            ON CONFLICT(Id) DO UPDATE SET
                SequenceOrder = excluded.SequenceOrder,
                EvidenceCode = excluded.EvidenceCode,
                RawImagePath = excluded.RawImagePath,
                AnnotatedImagePath = excluded.AnnotatedImagePath,
                WindowTitle = excluded.WindowTitle,
                ProcessName = excluded.ProcessName,
                TesterId = excluded.TesterId,
                AnnotationsJson = excluded.AnnotationsJson,
                Width = excluded.Width,
                Height = excluded.Height,
                Sha256Hash = excluded.Sha256Hash;
            """;
        cmd.Parameters.AddWithValue("$id", cap.Id);
        cmd.Parameters.AddWithValue("$tcid", cap.TestCaseItemId);
        cmd.Parameters.AddWithValue("$seq", cap.SequenceOrder);
        cmd.Parameters.AddWithValue("$code", cap.EvidenceCode);
        cmd.Parameters.AddWithValue("$raw", cap.RawImagePath);
        cmd.Parameters.AddWithValue("$ann", cap.AnnotatedImagePath);
        cmd.Parameters.AddWithValue("$at", cap.CapturedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$win", cap.WindowTitle);
        cmd.Parameters.AddWithValue("$proc", cap.ProcessName);
        cmd.Parameters.AddWithValue("$tester", cap.TesterId);
        cmd.Parameters.AddWithValue("$mode", (int)cap.CaptureMode);
        cmd.Parameters.AddWithValue("$json", cap.AnnotationsJson);
        cmd.Parameters.AddWithValue("$w", cap.Width);
        cmd.Parameters.AddWithValue("$h", cap.Height);
        cmd.Parameters.AddWithValue("$sha", cap.Sha256Hash);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task TouchSessionAsync(SqliteConnection conn, string sessionId, string? activeTestCaseId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE Sessions
            SET UpdatedAt = $u,
                LastActiveTestCaseId = COALESCE($tc, LastActiveTestCaseId)
            WHERE Id = $sid;
            """;
        cmd.Parameters.AddWithValue("$u", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$tc", (object?)activeTestCaseId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$sid", sessionId);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
