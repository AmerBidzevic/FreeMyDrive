using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;

namespace FreeMyDrive.Analyzer;

public static class DiskScanner
{
    private const int TopLimit = 250;
    private const int PerFolderTopLimit = 16;
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(180);
    private static readonly HashSet<string> InstallerExtensions = new(StringComparer.OrdinalIgnoreCase) { ".msi", ".exe", ".iso", ".dmg", ".pkg" };
    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase) { ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2" };
    private static readonly HashSet<string> MediaExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".mkv", ".avi", ".wmv", ".mp3", ".wav", ".flac" };

    public static ScanResult Scan(string rootPath, IProgress<ScanProgress> progress, CancellationToken cancellationToken)
    {
        var state = new ScanState(progress);
        var root = ScanFolder(new DirectoryInfo(rootPath), state, cancellationToken);
        var rootBytes = Math.Max(1, root.SizeBytes);

        AssignSeverity(root, rootBytes);

        var topFolders = FlattenFolders(root)
            .Where(f => !ReferenceEquals(f, root))
            .OrderByDescending(f => f.SizeBytes)
            .Take(TopLimit)
            .ToList();

        var recommendations = BuildRecommendations(root, state.TopFiles.Items, rootBytes)
            .OrderByDescending(r => r.SizeBytes)
            .Take(80)
            .ToList();

        return new ScanResult
        {
            Root = root,
            TopFolders = topFolders,
            TopFiles = state.TopFiles.Items.OrderByDescending(f => f.SizeBytes).Take(TopLimit).ToList(),
            TypeSummaries = BuildTypeSummaries(state.Extensions),
            Recommendations = recommendations,
            FileCount = state.Files,
            FolderCount = state.Folders,
            SkippedCount = state.Skipped
        };
    }

    private static FolderReport ScanFolder(DirectoryInfo directory, ScanState state, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        state.Folders++;
        state.Report(directory.FullName);

        var folder = new FolderReport
        {
            Name = string.IsNullOrWhiteSpace(directory.Name) ? directory.FullName : directory.Name,
            Path = directory.FullName
        };

        try
        {
            foreach (var file in directory.EnumerateFiles("*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                ReturnSpecialDirectories = false
            }))
            {
                cancellationToken.ThrowIfCancellationRequested();
                FileReport? report = null;
                try
                {
                    report = new FileReport
                    {
                        Name = file.Name,
                        Path = file.FullName,
                        DirectoryPath = file.DirectoryName ?? directory.FullName,
                        Extension = NormalizeExtension(file.Extension),
                        SizeBytes = file.Length,
                        Modified = file.LastWriteTime
                    };
                }
                catch (IOException)
                {
                    state.Skipped++;
                }
                catch (UnauthorizedAccessException)
                {
                    state.Skipped++;
                }

                if (report is null)
                {
                    continue;
                }

                state.Files++;
                state.Bytes += report.SizeBytes;
                folder.SizeBytes += report.SizeBytes;
                state.TopFiles.Add(report);
                state.AddExtension(report.Extension, report.SizeBytes);
                AddTopFile(folder.TopFiles, report);

                if (report.SizeBytes > folder.LargestFileBytes)
                {
                    folder.LargestFileBytes = report.SizeBytes;
                    folder.LargestFileName = report.Name;
                }

                state.Report(file.FullName);
            }

            foreach (var childDirectory in directory.EnumerateDirectories("*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                ReturnSpecialDirectories = false
            }))
            {
                cancellationToken.ThrowIfCancellationRequested();
                FolderReport? child = null;
                try
                {
                    child = ScanFolder(childDirectory, state, cancellationToken);
                }
                catch (IOException)
                {
                    state.Skipped++;
                }
                catch (UnauthorizedAccessException)
                {
                    state.Skipped++;
                }

                if (child is null)
                {
                    continue;
                }

                folder.Children.Add(child);
                folder.SizeBytes += child.SizeBytes;
                MergeTopFiles(folder.TopFiles, child.TopFiles);
                if (child.LargestFileBytes > folder.LargestFileBytes)
                {
                    folder.LargestFileBytes = child.LargestFileBytes;
                    folder.LargestFileName = child.LargestFileName;
                }
            }
        }
        catch (IOException)
        {
            state.Skipped++;
        }
        catch (UnauthorizedAccessException)
        {
            state.Skipped++;
        }

        SortTopFiles(folder.TopFiles);
        return folder;
    }

    private static void AssignSeverity(FolderReport folder, long rootBytes)
    {
        folder.PercentOfRoot = (double)folder.SizeBytes / rootBytes;
        folder.Severity = folder.PercentOfRoot >= 0.15 || folder.SizeBytes >= 20L * 1024 * 1024 * 1024
            ? SpaceSeverity.High
            : folder.PercentOfRoot >= 0.05 || folder.SizeBytes >= 5L * 1024 * 1024 * 1024
                ? SpaceSeverity.Medium
                : SpaceSeverity.Low;

        var sortedChildren = folder.Children.OrderByDescending(c => c.SizeBytes).ToList();
        folder.Children.Clear();
        foreach (var child in sortedChildren)
        {
            AssignSeverity(child, rootBytes);
            folder.Children.Add(child);
        }
    }

    private static IEnumerable<FolderReport> FlattenFolders(FolderReport root)
    {
        yield return root;
        foreach (var child in root.Children)
        {
            foreach (var descendant in FlattenFolders(child))
            {
                yield return descendant;
            }
        }
    }

    private static IReadOnlyList<TypeSummary> BuildTypeSummaries(Dictionary<string, ExtensionBucket> extensions)
    {
        var colors = new[]
        {
            Color.FromRgb(37, 99, 235),
            Color.FromRgb(220, 38, 38),
            Color.FromRgb(5, 150, 105),
            Color.FromRgb(217, 119, 6),
            Color.FromRgb(124, 58, 237),
            Color.FromRgb(8, 145, 178),
            Color.FromRgb(219, 39, 119),
            Color.FromRgb(82, 82, 91)
        };

        var top = extensions
            .OrderByDescending(kvp => kvp.Value.SizeBytes)
            .Take(7)
            .Select((kvp, index) => new TypeSummary
            {
                Label = kvp.Key,
                SizeBytes = kvp.Value.SizeBytes,
                Count = kvp.Value.Count,
                Brush = CreateFrozenBrush(colors[index])
            })
            .ToList();

        var otherSize = extensions.OrderByDescending(kvp => kvp.Value.SizeBytes).Skip(7).Sum(kvp => kvp.Value.SizeBytes);
        var otherCount = extensions.OrderByDescending(kvp => kvp.Value.SizeBytes).Skip(7).Sum(kvp => kvp.Value.Count);
        if (otherSize > 0)
        {
            top.Add(new TypeSummary
            {
                Label = "Other",
                SizeBytes = otherSize,
                Count = otherCount,
                Brush = CreateFrozenBrush(Color.FromRgb(107, 114, 128))
            });
        }

        return top;
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static IEnumerable<RecommendationReport> BuildRecommendations(FolderReport root, IEnumerable<FileReport> topFiles, long rootBytes)
    {
        foreach (var folder in FlattenFolders(root))
        {
            if (folder.SizeBytes < 512L * 1024 * 1024)
            {
                continue;
            }

            if (ByteSize.IsCacheLikeFolder(folder.Path))
            {
                yield return new RecommendationReport
                {
                    Title = "Generated/cache folder to review",
                    Detail = $"{folder.Name} is often recreated by apps or build tools. Verify the owning app/project before removing anything.",
                    Path = folder.Path,
                    SizeBytes = folder.SizeBytes
                };
            }
            else if ((double)folder.SizeBytes / rootBytes >= 0.10)
            {
                yield return new RecommendationReport
                {
                    Title = "Large folder driving total usage",
                    Detail = $"{folder.Name} accounts for {folder.PercentOfRoot:P1} of the scan. Open it and inspect the largest files listed in the selected-folder tab.",
                    Path = folder.Path,
                    SizeBytes = folder.SizeBytes
                };
            }
        }

        foreach (var file in topFiles)
        {
            if (file.SizeBytes < 512L * 1024 * 1024)
            {
                continue;
            }

            var age = DateTime.Now - file.Modified;
            var kind = CategorizeFile(file);
            if (kind is null && age.TotalDays < 180)
            {
                continue;
            }

            yield return new RecommendationReport
            {
                Title = kind ?? "Old large file",
                Detail = $"{file.Name} is {ByteSize.Format(file.SizeBytes)} and was last modified {file.Modified:g}. Review whether it is still needed.",
                Path = file.Path,
                SizeBytes = file.SizeBytes
            };
        }
    }

    private static string? CategorizeFile(FileReport file)
    {
        if (InstallerExtensions.Contains(file.Extension))
        {
            return "Large installer/disk image";
        }

        if (ArchiveExtensions.Contains(file.Extension))
        {
            return "Large archive";
        }

        if (MediaExtensions.Contains(file.Extension))
        {
            return "Large media file";
        }

        return null;
    }

    private static void AddTopFile(ObservableCollection<FileReport> target, FileReport file)
    {
        target.Add(file);
        SortTopFiles(target);
        while (target.Count > PerFolderTopLimit)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    private static void MergeTopFiles(ObservableCollection<FileReport> target, IEnumerable<FileReport> files)
    {
        foreach (var file in files)
        {
            AddTopFile(target, file);
        }
    }

    private static void SortTopFiles(ObservableCollection<FileReport> files)
    {
        var sorted = files.OrderByDescending(f => f.SizeBytes).ToList();
        files.Clear();
        foreach (var file in sorted)
        {
            files.Add(file);
        }
    }

    private static string NormalizeExtension(string extension)
    {
        return string.IsNullOrWhiteSpace(extension) ? "(none)" : extension.ToLowerInvariant();
    }

    private sealed class ScanState(IProgress<ScanProgress> progress)
    {
        private DateTime _lastProgress = DateTime.UtcNow;

        public long Files { get; set; }
        public long Folders { get; set; }
        public long Skipped { get; set; }
        public long Bytes { get; set; }
        public TopFileSet TopFiles { get; } = new(TopLimit);
        public Dictionary<string, ExtensionBucket> Extensions { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void AddExtension(string extension, long bytes)
        {
            ref var bucket = ref CollectionsMarshalShim.GetValueRefOrAddDefault(Extensions, extension, out _);
            bucket.SizeBytes += bytes;
            bucket.Count++;
        }

        public void Report(string path)
        {
            var now = DateTime.UtcNow;
            if (now - _lastProgress < ProgressInterval)
            {
                return;
            }

            _lastProgress = now;
            progress.Report(new ScanProgress(Files, Folders, Skipped, Bytes, TopFiles.Items.FirstOrDefault()?.SizeBytes ?? 0, path));
        }
    }

    private sealed class TopFileSet(int limit)
    {
        private readonly List<FileReport> _items = [];

        public IReadOnlyList<FileReport> Items => _items;

        public void Add(FileReport file)
        {
            _items.Add(file);
            if (_items.Count <= limit * 2)
            {
                return;
            }

            _items.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
            _items.RemoveRange(limit, _items.Count - limit);
        }
    }
}

public struct ExtensionBucket
{
    public long SizeBytes;
    public long Count;
}

internal static class CollectionsMarshalShim
{
    public static ref TValue GetValueRefOrAddDefault<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key, out bool exists)
        where TKey : notnull
    {
        if (!dictionary.TryGetValue(key, out var value))
        {
            dictionary[key] = default!;
            exists = false;
        }
        else
        {
            exists = true;
            dictionary[key] = value;
        }

        return ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(dictionary, key);
    }
}
