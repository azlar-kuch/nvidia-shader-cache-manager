using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ShaderCacheManager;

public sealed record ShaderFileEntry(
    string FullPath,
    string AppName,
    long SizeBytes,
    DateTime LastWriteTime,
    bool IsLocked);

public sealed class AppCacheGroup : INotifyPropertyChanged
{
    private bool _isSelected;

    public string AppName { get; init; } = string.Empty;
    public int FileCount { get; init; }
    public long TotalBytes { get; init; }
    public DateTime NewestWriteTime { get; init; }
    public int LockedCount { get; init; }
    public List<ShaderFileEntry> Files { get; init; } = [];

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public string SizeFormatted => FormatBytes(TotalBytes);

    public string StatusText => LockedCount switch
    {
        0 => "Готово к удалению",
        _ when LockedCount == FileCount => "Занято процессом",
        _ => $"Часть занята ({LockedCount} из {FileCount})"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public static string FormatBytes(long bytes)
    {
        const double kb = 1024.0;
        const double mb = kb * 1024.0;
        const double gb = mb * 1024.0;

        if (bytes >= gb) return $"{bytes / gb:F2} ГБ";
        if (bytes >= mb) return $"{bytes / mb:F1} МБ";
        if (bytes >= kb) return $"{bytes / kb:F0} КБ";
        return $"{bytes} Б";
    }
}

public sealed record DeleteResult(int DeletedFiles, long FreedBytes, int FailedFiles);

public static partial class ShaderCacheService
{
    [GeneratedRegex(@"([A-Za-z0-9_\-\.\s]+\.exe)", RegexOptions.IgnoreCase)]
    private static partial Regex ExeNameRegex();

    public static string ResolveTargetFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
            return string.Empty;

        var dxSub = Path.Combine(folder, "DXCache");
        var candidate = Directory.Exists(dxSub) ? dxSub : folder;
        return ResolveReparseTarget(candidate);
    }

    public static string DetectCacheFolder()
    {
        var baseDx = Path.Combine(AppContext.BaseDirectory, "DXCache");
        if (Directory.Exists(baseDx))
            return ResolveReparseTarget(baseDx);

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new List<string>
        {
            Path.Combine(localAppData, "NVIDIA", "DXCache"),
            Path.Combine(localAppData + "Low", "NVIDIA", "PerDriverVersion", "DXCache")
        };

        foreach (var envName in new[] { "__GL_SHADER_DISK_CACHE_PATH", "NV_CACHE_PATH" })
        {
            var envVal = Environment.GetEnvironmentVariable(envName);
            if (!string.IsNullOrWhiteSpace(envVal))
            {
                candidates.Add(Path.Combine(envVal, "DXCache"));
                candidates.Add(envVal);
            }
        }

        foreach (var path in candidates)
        {
            if (Directory.Exists(path))
                return ResolveReparseTarget(path);
        }

        return Path.Combine(localAppData, "NVIDIA", "DXCache");
    }

    private static string ResolveReparseTarget(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null && target.Exists)
                return target.FullName;
        }
        catch
        {
            // Ignore reparse-point resolution errors and keep original path.
        }

        return path;
    }

    public static Task<List<AppCacheGroup>> ScanAsync(string targetFolder, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (!Directory.Exists(targetFolder))
                return [];

            var entries = new List<ShaderFileEntry>();
            var files = Directory.EnumerateFiles(targetFolder, "*.nvph", SearchOption.TopDirectoryOnly);

            foreach (var path in files)
            {
                ct.ThrowIfCancellationRequested();

                var info = new FileInfo(path);
                var (appName, isLocked) = ReadAppName(path);

                entries.Add(new ShaderFileEntry(
                    path,
                    appName,
                    info.Length,
                    info.LastWriteTime,
                    isLocked));
            }

            return entries
                .GroupBy(e => e.AppName, StringComparer.OrdinalIgnoreCase)
                .Select(g => new AppCacheGroup
                {
                    AppName = g.Key,
                    FileCount = g.Count(),
                    TotalBytes = g.Sum(x => x.SizeBytes),
                    NewestWriteTime = g.Max(x => x.LastWriteTime),
                    LockedCount = g.Count(x => x.IsLocked),
                    Files = g.ToList()
                })
                .OrderByDescending(g => g.TotalBytes)
                .ThenBy(g => g.AppName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, ct);
    }

    public static Task<DeleteResult> DeleteGroupsAsync(IEnumerable<AppCacheGroup> groups)
    {
        return Task.Run(() =>
        {
            int deleted = 0;
            long freed = 0;
            int failed = 0;

            foreach (var file in groups.SelectMany(g => g.Files))
            {
                try
                {
                    if (File.Exists(file.FullPath))
                    {
                        File.Delete(file.FullPath);
                        deleted++;
                        freed += file.SizeBytes;
                    }
                }
                catch
                {
                    failed++;
                }
            }

            return new DeleteResult(deleted, freed, failed);
        });
    }

    private static (string AppName, bool IsLocked) ReadAppName(string path)
    {
        Span<byte> buf = stackalloc byte[128];
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int read = fs.Read(buf);
            string ascii = Encoding.ASCII.GetString(buf[..read]);

            var match = ExeNameRegex().Match(ascii);
            if (match.Success)
                return (match.Groups[1].Value.Trim(), false);

            var tail = ascii.Length > 16 ? ascii[16..] : ascii;
            var clean = new string(tail.Where(c => c >= 32 && c <= 126).ToArray()).Trim();
            return (clean.Length > 0 ? clean : "<без имени>", false);
        }
        catch
        {
            return ("<занято процессом>", true);
        }
    }
}
