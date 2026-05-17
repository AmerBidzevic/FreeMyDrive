using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace FreeMyDrive.Analyzer;

public partial class MainWindow : Window
{
    private readonly AnalyzerViewModel _viewModel = new();
    private CancellationTokenSource? _scanCancellation;

    public MainWindow()
    {
        InitializeComponent();
        TrySetWindowIcon();
        DataContext = _viewModel;
        _viewModel.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private void TrySetWindowIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                Icon = BitmapFrame.Create(new Uri(iconPath, UriKind.Absolute));
            }
        }
        catch
        {
            Icon = null;
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose a drive or folder to analyze",
            InitialDirectory = Directory.Exists(_viewModel.SelectedPath) ? _viewModel.SelectedPath : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.SelectedPath = dialog.FolderName;
        }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        var path = _viewModel.SelectedPath.Trim();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            MessageBox.Show(this, "Choose an existing folder or drive first.", "FreeMyDrive Analyzer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _scanCancellation?.Cancel();
        _scanCancellation = new CancellationTokenSource();
        _viewModel.BeginScan(path);

        var started = Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => _viewModel.ElapsedText = FormatElapsed(started.Elapsed);
        timer.Start();

        var progress = new Progress<ScanProgress>(p =>
        {
            _viewModel.FileCount = p.Files;
            _viewModel.FolderCount = p.Folders;
            _viewModel.SkippedCount = p.Skipped;
            _viewModel.TotalBytes = p.Bytes;
            _viewModel.LargestFileBytes = p.LargestFileBytes;
            _viewModel.StatusText = p.CurrentPath;
        });

        try
        {
            var result = await Task.Run(() => DiskScanner.Scan(path, progress, _scanCancellation.Token));
            _viewModel.ApplyResult(result, started.Elapsed);
        }
        catch (OperationCanceledException)
        {
            _viewModel.StatusText = "Scan canceled.";
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = "Scan failed.";
            MessageBox.Show(this, ex.Message, "Scan failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            timer.Stop();
            _viewModel.IsScanning = false;
            _scanCancellation.Dispose();
            _scanCancellation = null;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _scanCancellation?.Cancel();
    }

    private void FolderTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is FolderReport folder)
        {
            _viewModel.SelectedFolder = folder;
        }
    }

    private void FolderGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: FolderReport folder })
        {
            _viewModel.SelectedFolder = folder;
        }
    }

    private void CopySelectedFolderPath_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_viewModel.SelectedFolder?.Path))
        {
            Clipboard.SetText(_viewModel.SelectedFolder.Path);
        }
    }

    private void OpenSelectedFolder_Click(object sender, RoutedEventArgs e)
    {
        OpenFolder(_viewModel.SelectedFolder?.Path);
    }

    private void OpenSelectedFileFolder(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: FileReport file })
        {
            OpenFolder(file.DirectoryPath);
        }
    }

    private void OpenRecommendationFolder(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox { SelectedItem: RecommendationReport recommendation })
        {
            OpenFolder(Directory.Exists(recommendation.Path) ? recommendation.Path : Path.GetDirectoryName(recommendation.Path));
        }
    }

    private static void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{path}\"",
            UseShellExecute = true
        });
    }

    private static string FormatElapsed(TimeSpan elapsed) => elapsed.TotalMinutes >= 1
        ? $"{elapsed.Minutes:0}:{elapsed.Seconds:00}"
        : $"{elapsed.TotalSeconds:0.0}s";
}

public sealed class AnalyzerViewModel : NotifyBase
{
    private string _selectedPath = "";
    private bool _isScanning;
    private long _totalBytes;
    private long _largestFileBytes;
    private long _fileCount;
    private long _folderCount;
    private long _skippedCount;
    private string _elapsedText = "0.0s";
    private string _statusText = "Choose a folder or drive and start a scan.";
    private FolderReport? _selectedFolder;

    public string SelectedPath { get => _selectedPath; set => SetField(ref _selectedPath, value); }
    public bool IsScanning { get => _isScanning; set => SetField(ref _isScanning, value); }
    public long TotalBytes { get => _totalBytes; set => SetField(ref _totalBytes, value); }
    public long LargestFileBytes { get => _largestFileBytes; set => SetField(ref _largestFileBytes, value); }
    public long FileCount { get => _fileCount; set => SetField(ref _fileCount, value); }
    public long FolderCount { get => _folderCount; set => SetField(ref _folderCount, value); }
    public long SkippedCount { get => _skippedCount; set => SetField(ref _skippedCount, value); }
    public string ElapsedText { get => _elapsedText; set => SetField(ref _elapsedText, value); }
    public string StatusText { get => _statusText; set => SetField(ref _statusText, value); }

    public FolderReport? SelectedFolder
    {
        get => _selectedFolder;
        set => SetField(ref _selectedFolder, value);
    }

    public ObservableCollection<FolderReport> RootFolders { get; } = [];
    public ObservableCollection<FolderReport> TopFolders { get; } = [];
    public ObservableCollection<FileReport> TopFiles { get; } = [];
    public ObservableCollection<TypeSummary> TypeSummaries { get; } = [];
    public ObservableCollection<RecommendationReport> Recommendations { get; } = [];

    public void BeginScan(string path)
    {
        IsScanning = true;
        TotalBytes = 0;
        LargestFileBytes = 0;
        FileCount = 0;
        FolderCount = 0;
        SkippedCount = 0;
        ElapsedText = "0.0s";
        StatusText = $"Scanning {path}";
        RootFolders.Clear();
        TopFolders.Clear();
        TopFiles.Clear();
        TypeSummaries.Clear();
        Recommendations.Clear();
        SelectedFolder = null;
    }

    public void ApplyResult(ScanResult result, TimeSpan elapsed)
    {
        TotalBytes = result.Root.SizeBytes;
        FileCount = result.FileCount;
        FolderCount = result.FolderCount;
        SkippedCount = result.SkippedCount;
        LargestFileBytes = result.TopFiles.FirstOrDefault()?.SizeBytes ?? 0;
        ElapsedText = elapsed.TotalMinutes >= 1 ? $"{elapsed.Minutes:0}:{elapsed.Seconds:00}" : $"{elapsed.TotalSeconds:0.0}s";
        StatusText = $"Finished. Exact scan of {result.Root.Path}";

        RootFolders.Add(result.Root);
        foreach (var folder in result.TopFolders)
        {
            TopFolders.Add(folder);
        }

        foreach (var file in result.TopFiles)
        {
            TopFiles.Add(file);
        }

        foreach (var type in result.TypeSummaries)
        {
            TypeSummaries.Add(type);
        }

        foreach (var recommendation in result.Recommendations)
        {
            Recommendations.Add(recommendation);
        }

        SelectedFolder = result.Root;
    }
}

public abstract class NotifyBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
