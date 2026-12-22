using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media.Imaging;

namespace KillerShot.Services;

/// <summary>Passing a finished capture on: its file path to the clipboard, the file to a program
/// the user chose, or a new email with the picture attached. Programs get the path as a single
/// structured argument, never a command line built from text. What counts as a program and how mail
/// starts are each system's own: Handoff.Windows.cs and Linux/Platform/Handoff.Linux.cs.</summary>
internal static partial class Handoff
{
    public const int MaxApps = 3;

    /// <summary>The programs chosen for Open with, by full path.</summary>
    public static IReadOnlyList<string> Apps
    {
        get
        {
            try
            {
                return Settings.Get("HandoffApps") is { } json && JsonNode.Parse(json) is JsonArray list
                    ? list.Select(n => n?.GetValue<string>() ?? "").Where(IsProgram).Take(MaxApps).ToList() : [];
            }
            catch (Exception error) when (error is JsonException or InvalidOperationException) { return []; }
        }
        set => Settings.Set("HandoffApps", new JsonArray(value.Where(IsProgram).Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxApps).Select(p => (JsonNode)p).ToArray()).ToJsonString());
    }

    /// <summary>A file to hand on: the saved capture, or a temporary copy that expires like a drag export.</summary>
    public static string FileFor(BitmapSource image, string? saved) => saved is { } path && File.Exists(path) ? path : ImageDrag.ExportFile(image);

    /// <summary>Starts a chosen program with the file. Returns an error message, or null.</summary>
    public static string? OpenWith(string app, string file)
    {
        if (!IsProgram(app)) return string.Format(LocaleManager.Loc("Str_Handoff_AppMissing"), app);
        try
        {
            var start = StartFor(app);
            start.UseShellExecute = false;
            start.WorkingDirectory = Path.GetDirectoryName(file) ?? "";
            start.ArgumentList.Add(file);
            Process.Start(start)?.Dispose();
            return null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return error.Message; }
    }
}
