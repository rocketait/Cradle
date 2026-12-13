using System.Text.Json;
using System.Text.RegularExpressions;

namespace Game.Server.Services;

/// <summary>
/// Persists client net-diagnostic dumps under <c>{ContentRoot}/logs/net-client/</c> for post-playtest review.
/// </summary>
public sealed class ClientNetLogStore
{
    public const string RelativeDirectory = "logs/net-client";
    private static readonly Regex SafeFileName = new(@"^netlog-\d{8}-\d{6}-\d{3}-[a-zA-Z0-9_\-]{1,64}\.json$", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _directory;
    private readonly ILogger<ClientNetLogStore> _logger;

    public ClientNetLogStore(IHostEnvironment env, ILogger<ClientNetLogStore> logger)
    {
        _directory = Path.GetFullPath(Path.Combine(env.ContentRootPath, RelativeDirectory));
        _logger = logger;
        Directory.CreateDirectory(_directory);
    }

    public string DirectoryPath => _directory;

    public async Task<ClientNetLogSaveResult> SaveAsync(
        object dump,
        string? connectionId,
        string? characterName,
        string? userAgent,
        string? netQuality,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(_directory);
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
        var connBit = SanitizeToken(connectionId, 12);
        var fileName = $"netlog-{stamp}-{connBit}.json";
        var fullPath = Path.Combine(_directory, fileName);

        var envelope = new
        {
            savedAtUtc = DateTime.UtcNow,
            connectionId,
            characterName,
            userAgent,
            netQuality,
            contentRootRelativePath = $"{RelativeDirectory}/{fileName}",
            dump
        };

        await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(envelope, JsonOptions), ct)
            .ConfigureAwait(false);

        _logger.LogInformation("Saved client net log {FileName} ({Bytes} bytes).", fileName, new FileInfo(fullPath).Length);

        return new ClientNetLogSaveResult(
            FileName: fileName,
            FullPath: fullPath,
            RelativePath: $"{RelativeDirectory}/{fileName}",
            FetchUrl: $"/api/admin/net-logs/{Uri.EscapeDataString(fileName)}");
    }

    public IReadOnlyList<ClientNetLogListItem> ListRecent(int take = 50)
    {
        if (!Directory.Exists(_directory))
        {
            return [];
        }

        return Directory.EnumerateFiles(_directory, "netlog-*.json")
            .Select(path => new FileInfo(path))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(Math.Clamp(take, 1, 200))
            .Select(f => new ClientNetLogListItem(
                f.Name,
                f.Length,
                f.LastWriteTimeUtc,
                $"{RelativeDirectory}/{f.Name}",
                $"/api/admin/net-logs/{Uri.EscapeDataString(f.Name)}"))
            .ToList();
    }

    public async Task<(bool Ok, string? FullPath, string? Json, string? Error)> TryReadAsync(
        string fileName,
        CancellationToken ct = default)
    {
        if (!IsSafeFileName(fileName))
        {
            return (false, null, null, "Invalid file name.");
        }

        var fullPath = Path.Combine(_directory, fileName);
        if (!File.Exists(fullPath))
        {
            return (false, fullPath, null, "Not found.");
        }

        var json = await File.ReadAllTextAsync(fullPath, ct).ConfigureAwait(false);
        return (true, fullPath, json, null);
    }

    public static bool IsSafeFileName(string? fileName) =>
        !string.IsNullOrWhiteSpace(fileName) && SafeFileName.IsMatch(fileName);

    private static string SanitizeToken(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "anon";
        }

        var cleaned = new string(value.Where(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-').ToArray());
        if (cleaned.Length == 0)
        {
            return "anon";
        }

        return cleaned.Length <= maxLen ? cleaned : cleaned[..maxLen];
    }
}

public sealed record ClientNetLogSaveResult(
    string FileName,
    string FullPath,
    string RelativePath,
    string FetchUrl);

public sealed record ClientNetLogListItem(
    string FileName,
    long Bytes,
    DateTime SavedAtUtc,
    string RelativePath,
    string FetchUrl);
