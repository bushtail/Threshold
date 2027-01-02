using System.Text.Json;
using Microsoft.Data.Sqlite;
using Threshold.Core.Abstractions;
using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Storage;
public sealed class SQLiteAmpRepository : IAmpRepository
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS LocalKnownAmps (
            serialNumber TEXT PRIMARY KEY NOT NULL,
            payload TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS LocalPresets (
            presetID TEXT PRIMARY KEY NOT NULL,
            ampType TEXT NOT NULL,
            payload TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS IX_LocalPresets_AmpType
            ON LocalPresets (ampType);

        CREATE TABLE IF NOT EXISTS LocalAmpBackups (
            backupID INTEGER PRIMARY KEY AUTOINCREMENT,
            deviceSerial TEXT NOT NULL,
            payload TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS IX_LocalAmpBackups_DeviceSerial
            ON LocalAmpBackups (deviceSerial);

        CREATE TABLE IF NOT EXISTS LocalReorderBackups (
            reorderID INTEGER PRIMARY KEY AUTOINCREMENT,
            backupID INTEGER NOT NULL REFERENCES LocalAmpBackups (backupID) ON DELETE CASCADE,
            ampType TEXT NOT NULL,
            deviceSerial TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS IX_LocalReorderBackups_DeviceSerial
            ON LocalReorderBackups (deviceSerial);
        """;

    private readonly string _connectionString;
    private readonly string _databaseDirectory;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);

    private volatile bool _initialized;

    public SQLiteAmpRepository(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        var fullPath = Path.GetFullPath(databasePath);

        _databaseDirectory = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("A database file path is required.", nameof(databasePath));

        var options = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        };

        _connectionString = options.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await _initializationGate.WaitAsync(cancellationToken);

        try
        {
            if (_initialized)
            {
                return;
            }

            Directory.CreateDirectory(_databaseDirectory);

            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand();

            command.Transaction = transaction;
            command.CommandText = Schema;

            await command.ExecuteNonQueryAsync(cancellationToken);

            transaction.Commit();
            _initialized = true;
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    public Task<IReadOnlyList<StoredAmp>> GetKnownAmpsAsync(CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT payload FROM LocalKnownAmps ORDER BY serialNumber;";

        return QueryAsync(sql, row => ReadPayload<StoredAmp>(row, 0), cancellationToken);
    }

    public async Task SaveKnownAmpAsync(StoredAmp amp, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amp);
        ArgumentException.ThrowIfNullOrWhiteSpace(amp.SerialNumber);

        const string sql = """
            INSERT INTO LocalKnownAmps (serialNumber, payload)
            VALUES ($serial, $payload)
            ON CONFLICT (serialNumber) DO UPDATE SET payload = excluded.payload;
            """;

        await ExecuteAsync(sql, cancellationToken, ("$serial", amp.SerialNumber), ("$payload", JsonSerializer.Serialize(amp)));
    }

    public Task<bool> RemoveKnownAmpAsync(string serialNumber, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync("DELETE FROM LocalKnownAmps WHERE serialNumber = $serial;", cancellationToken, ("$serial", serialNumber));
    }

    public Task<IReadOnlyList<StoredPreset>> GetPresetsAsync(string? ampType = null, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT payload FROM LocalPresets
            WHERE $type IS NULL OR ampType = $type
            ORDER BY presetID;
            """;

        return QueryAsync(sql, row => ReadPayload<StoredPreset>(row, 0), cancellationToken, ("$type", ampType));
    }

    public async Task SavePresetAsync(StoredPreset preset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentException.ThrowIfNullOrWhiteSpace(preset.PresetID);
        ArgumentException.ThrowIfNullOrWhiteSpace(preset.AmpType);

        const string sql = """
            INSERT INTO LocalPresets (presetID, ampType, payload)
            VALUES ($id, $type, $payload)
            ON CONFLICT (presetID) DO UPDATE SET
                ampType = excluded.ampType,
                payload = excluded.payload;
            """;

        await ExecuteAsync(sql, cancellationToken, ("$id", preset.PresetID), ("$type", preset.AmpType), ("$payload", JsonSerializer.Serialize(preset)));
    }

    public Task<bool> RemovePresetAsync(string presetID, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync("DELETE FROM LocalPresets WHERE presetID = $id;", cancellationToken, ("$id", presetID));
    }

    public Task<IReadOnlyList<StoredAmpBackup>> GetBackupsAsync(string? deviceSerial = null, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT backupID, payload FROM LocalAmpBackups
            WHERE $serial IS NULL OR deviceSerial = $serial
            ORDER BY backupID DESC;
            """;

        return QueryAsync(sql, row => ReadPayload<StoredAmpBackup>(row, 1) with { BackupID = row.GetInt64(0) }, cancellationToken, ("$serial", deviceSerial));
    }

    // Saves the backup header and all of its preset data in one database write.
    public Task<long> SaveBackupAsync(StoredAmpBackup backup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(backup.Presets);
        ArgumentException.ThrowIfNullOrWhiteSpace(backup.DeviceSerial);

        const string sql = """
            INSERT INTO LocalAmpBackups (deviceSerial, payload)
            VALUES ($serial, $payload)
            RETURNING backupID;
            """;

        return InsertAsync(sql, cancellationToken, ("$serial", backup.DeviceSerial), ("$payload", JsonSerializer.Serialize(backup)));
    }

    public Task<bool> RemoveBackupAsync(long backupID, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync("DELETE FROM LocalAmpBackups WHERE backupID = $id;", cancellationToken, ("$id", backupID));
    }

    public Task<IReadOnlyList<StoredReorderBackup>> GetReorderBackupsAsync(string deviceSerial, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT reorderID, backupID, ampType, deviceSerial FROM LocalReorderBackups
            WHERE deviceSerial = $serial
            ORDER BY reorderID DESC;
            """;

        return QueryAsync(sql, row => new StoredReorderBackup(row.GetInt64(0), row.GetInt64(1), row.GetString(2), row.GetString(3)), cancellationToken, ("$serial", deviceSerial));
    }

    public Task<long> SaveReorderBackupAsync(StoredReorderBackup backup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backup);

        const string sql = """
            INSERT INTO LocalReorderBackups (backupID, ampType, deviceSerial)
            SELECT backupID, $type, deviceSerial
            FROM LocalAmpBackups
            WHERE backupID = $id AND deviceSerial = $serial
            RETURNING reorderID;
            """;

        return InsertAsync(sql, cancellationToken, ("$id", backup.BackupID), ("$type", backup.AmpType), ("$serial", backup.DeviceSerial));
    }

    public Task<bool> RemoveReorderBackupAsync(long reorderID, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync("DELETE FROM LocalReorderBackups WHERE reorderID = $id;", cancellationToken, ("$id", reorderID));
    }

    private async Task<bool> ExecuteAsync(string sql, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenAsync(cancellationToken);
        using var command = CreateCommand(connection, sql, parameters);

        var affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);

        return affectedRows > 0;
    }

    private async Task<long> InsertAsync(string sql, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenAsync(cancellationToken);
        using var command = CreateCommand(connection, sql, parameters);

        var result = await command.ExecuteScalarAsync(cancellationToken);

        return result is long id ? id : throw new InvalidOperationException("No row was inserted. Check that the referenced backup exists for this amp.");
    }

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, Func<SqliteDataReader, T> map, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenAsync(cancellationToken);
        using var command = CreateCommand(connection, sql, parameters);
        using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<T>();

        while (await reader.ReadAsync(cancellationToken))
        {
            try
            {
                rows.Add(map(reader));
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                // A single unreadable payload is skipped so the rest of the list still loads.
            }
        }

        return rows;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        await InitializeAsync(cancellationToken);

        var connection = new SqliteConnection(_connectionString);

        try
        {
            await connection.OpenAsync(cancellationToken);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();

            throw;
        }
    }

    private static SqliteCommand CreateCommand(SqliteConnection connection, string sql, (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();

        command.CommandText = sql;

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static T ReadPayload<T>(SqliteDataReader row, int column) where T : class
    {
        return JsonSerializer.Deserialize<T>(row.GetString(column)) ?? throw new InvalidDataException("The stored record is empty.");
    }
}
