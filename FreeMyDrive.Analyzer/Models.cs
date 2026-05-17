using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using Color = System.Windows.Media.Color;

namespace FreeMyDrive.Analyzer;

public enum SpaceSeverity
{
    Low,
    Medium,
    High
}

public sealed class FolderReport
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public long SizeBytes { get; set; }
    public double PercentOfRoot { get; set; }
    public SpaceSeverity Severity { get; set; }
    public string LargestFileName { get; set; } = "";
    public long LargestFileBytes { get; set; }
    public ObservableCollection<FolderReport> Children { get; } = [];
    public ObservableCollection<FileReport> TopFiles { get; } = [];
}

public sealed class FileReport
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public required string DirectoryPath { get; init; }
    public string Extension { get; init; } = "";
    public long SizeBytes { get; init; }
    public DateTime Modified { get; init; }
}

public sealed class TypeSummary
{
    public required string Label { get; init; }
    public long SizeBytes { get; init; }
    public long Count { get; init; }
    public MediaBrush Brush { get; init; } = MediaBrushes.Gray;
}

public sealed class RecommendationReport
{
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public required string Path { get; init; }
    public long SizeBytes { get; init; }
}

public sealed class ScanResult
{
    public required FolderReport Root { get; init; }
    public required IReadOnlyList<FolderReport> TopFolders { get; init; }
    public required IReadOnlyList<FileReport> TopFiles { get; init; }
    public required IReadOnlyList<TypeSummary> TypeSummaries { get; init; }
    public required IReadOnlyList<RecommendationReport> Recommendations { get; init; }
    public long FileCount { get; init; }
    public long FolderCount { get; init; }
    public long SkippedCount { get; init; }
}

public readonly record struct ScanProgress(long Files, long Folders, long Skipped, long Bytes, long LargestFileBytes, string CurrentPath);

public sealed class BytesConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is long bytes)
        {
            return ByteSize.Format(bytes);
        }

        return "0 B";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class PercentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is double percent ? $"{percent:P1}" : "0.0%";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class SeverityBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is SpaceSeverity severity
            ? severity switch
            {
                SpaceSeverity.High => new SolidColorBrush(Color.FromRgb(220, 38, 38)),
                SpaceSeverity.Medium => new SolidColorBrush(Color.FromRgb(217, 119, 6)),
                _ => new SolidColorBrush(Color.FromRgb(22, 163, 74))
            }
            : MediaBrushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public static class ByteSize
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Format(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        var size = (double)bytes;
        var unit = 0;
        while (size >= 1024 && unit < Units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} B" : $"{size:0.##} {Units[unit]}";
    }

    public static bool IsCacheLikeFolder(string path)
    {
        var name = System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)).ToLowerInvariant();
        return name is "node_modules" or ".cache" or "cache" or "tmp" or "temp" or "dist" or "build" or "bin" or "obj" or "target" or ".gradle";
    }
}
