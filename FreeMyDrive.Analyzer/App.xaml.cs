using System.IO;
using System.Windows;

namespace FreeMyDrive.Analyzer;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
        {
            var path = e.Args.Length > 1 ? e.Args[1] : AppContext.BaseDirectory;
            Environment.ExitCode = RunSelfTest(path) ? 0 : 1;
            Shutdown(Environment.ExitCode);
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--startup-check", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                MainWindow = new MainWindow();
                Environment.ExitCode = 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                Environment.ExitCode = 1;
            }

            Shutdown(Environment.ExitCode);
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--result-check", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var path = e.Args.Length > 1 ? e.Args[1] : AppContext.BaseDirectory;
                var window = new MainWindow();
                var result = DiskScanner.Scan(path, new Progress<ScanProgress>(), CancellationToken.None);
                var chart = new PieChartControl
                {
                    Width = 320,
                    Height = 260,
                    Slices = result.TypeSummaries
                };
                chart.Measure(new Size(320, 260));
                chart.Arrange(new Rect(0, 0, 320, 260));
                chart.UpdateLayout();
                MainWindow = window;
                Environment.ExitCode = 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                Environment.ExitCode = 1;
            }

            Shutdown(Environment.ExitCode);
            return;
        }

        base.OnStartup(e);
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    private static bool RunSelfTest(string path)
    {
        if (!Directory.Exists(path))
        {
            Console.WriteLine($"Self-test path does not exist: {path}");
            return false;
        }

        var result = DiskScanner.Scan(path, new Progress<ScanProgress>(), CancellationToken.None);
        var expected = Directory.EnumerateFiles(path, "*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                ReturnSpecialDirectories = false,
                RecurseSubdirectories = true
            })
            .Sum(file =>
            {
                try
                {
                    return new FileInfo(file).Length;
                }
                catch
                {
                    return 0L;
                }
            });

        Console.WriteLine($"Scanner total: {result.Root.SizeBytes}");
        Console.WriteLine($"Expected total: {expected}");
        Console.WriteLine($"Files: {result.FileCount}, folders: {result.FolderCount}, skipped: {result.SkippedCount}");
        return result.Root.SizeBytes == expected && result.FileCount > 0 && result.TypeSummaries.Count > 0;
    }
}
