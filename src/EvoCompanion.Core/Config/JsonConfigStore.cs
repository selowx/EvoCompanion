using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Core.Config;

public sealed class JsonConfigStore : IConfigStore
{
    public static readonly JsonSerializerOptions DefaultOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _rootDir;
    private readonly ILogger? _logger;

    public JsonConfigStore(string rootDir, ILogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDir);
        _rootDir = rootDir;
        _logger = logger;
    }

    public string RootDir => _rootDir;

    public T Load<T>(string relativePath) where T : class, new()
    {
        var fullPath = ResolvePath(relativePath);
        if (!File.Exists(fullPath))
        {
            return new T();
        }

        try
        {
            var json = File.ReadAllText(fullPath);
            var parsed = JsonSerializer.Deserialize<T>(json, DefaultOptions);
            if (parsed is not null)
            {
                return parsed;
            }

            BackupCorruptFile(fullPath, "Deserialized to null");
            return new T();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            BackupCorruptFile(fullPath, ex.Message);
            return new T();
        }
    }

    public void Save<T>(string relativePath, T value) where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        var fullPath = ResolvePath(relativePath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = $"{fullPath}.tmp.{Guid.NewGuid():N}";
        var json = JsonSerializer.Serialize(value, DefaultOptions);

        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Failed to save config file '{Path}'.", fullPath);
            TryDeleteQuietly(tempPath);
        }
    }

    public bool Exists(string relativePath) => File.Exists(ResolvePath(relativePath));

    public string ResolvePath(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        return Path.Combine(_rootDir, relativePath);
    }

    private void BackupCorruptFile(string fullPath, string reason)
    {
        try
        {
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff");
            var backupPath = $"{fullPath}.bad-{stamp}";
            if (File.Exists(fullPath))
            {
                File.Move(fullPath, backupPath, overwrite: true);
            }

            _logger?.LogWarning(
                "Malformed config '{Path}' ({Reason}); backed up to '{Backup}' and restored defaults.",
                fullPath,
                reason,
                backupPath);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to back up malformed config '{Path}'.", fullPath);
        }
    }

    private static void TryDeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup failure
        }
    }
}
