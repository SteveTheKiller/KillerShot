using System.IO;
using System.Windows;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>The Scenes panel in four themes: its settings fade out at the shutter release below them, and no shadow draws a line
/// across the panel there. Its pictures are the whole window, scrolled to the top, the middle and the end.</summary>
internal static class SelfTestScenePanel
{
    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] != "--selftest-scene-panel") return false;
        _ = RunAsync(Path.GetFullPath(args[1]));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        int failed = 0;
        var report = new List<string>();
        try
        {
            Directory.CreateDirectory(folder);
            Settings.UseFolder(Path.Combine(folder, "settings"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            FolderCaptures.UseFolder(Path.Combine(folder, "Screenshots"));
            FolderCaptures.Enabled = false;
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.TrashPolka, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                if (theme != Theme.TrashPolka) ThemeManager.ApplyAccent(theme, Accent.Teal);
                var window = new MainWindow { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, Width = 1400, Height = 790 };
                window.Show();
                await Task.Delay(600);
                try { await window.TestScenePanelEdge(Path.Combine(folder, theme.ToString())); report.Add($"PASS {theme}"); }
                catch (InvalidOperationException error) { failed++; report.Add($"FAIL {theme}: {error.Message}"); }
                window.Close();
            }
        }
        catch (Exception error) { failed++; report.Add("FAIL " + error); }
        try { File.WriteAllLines(Path.Combine(folder, "report.txt"), report); }
        finally { Application.Current.Shutdown(failed == 0 ? 0 : 1); }
    }
}
