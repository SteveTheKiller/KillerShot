using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Capture;
using KillerShot.Editor;
using KillerShot.Native;
using KillerShot.Services;
using KillerShot.Shell;
using KillerShot.Video;

namespace KillerShot.Cli;

/// <summary>
/// The command line for scripts, scheduled tasks and KillerMCP: <c>killershot
/// &lt;command&gt;</c>. The --cli switch and the separate console tool stay compatible. Each command
/// runs in its own process without the tray, the global shortcuts or the single-instance claim,
/// so it works beside a running KillerShot. Results go to stdout, a one-line reason goes to
/// stderr, and the exit code says what happened. Anything not given on the command line follows
/// the user's KillerShot settings. Windows and Linux run these same commands; what each does its
/// own way is in Program.Windows.cs and Linux/Platform/Cli.Linux.cs.
/// </summary>
public static partial class Program
{
    internal static readonly string[] Commands = ["capture", "qr", "edit", "text", "recording", "collections",
        "print", "scroll", "exit", "paste", "regions", "record", "recent", "open", "monitors", "windows",
        "settings", "version", "--version", "help", "--help", "-h", "/?"];

    internal const int ExitOk = 0;
    internal const int ExitFailed = 1;
    internal const int ExitUsage = 2;
    internal const int ExitCancelled = 3;

    /// <summary>Reads the words in a capture for Scan every capture. Self-tests replace it.</summary>
    internal static Func<BitmapSource, Task<IReadOnlyList<IReadOnlyList<OcrWord>>?>> ReadWordsAsync { get; set; } = TextRecognition.ReadWordsAsync;

    /// <summary>Freezes the desktop for capture; the argument says whether to draw the pointer.
    /// Self-tests replace it, because a hidden test desktop cannot be copied.</summary>
    internal static Func<bool, FrozenDesktop> Freeze { get; set; } = FrozenDesktop.Capture;

    /// <summary>Puts a finished recording on the clipboard. Self-tests replace it so a check never
    /// touches the real clipboard.</summary>
    internal static Func<string, bool> CopyRecording { get; set; } = CopyFileDrop;

    private static TextWriter Out = Console.Out;
    private static TextWriter Err = Console.Error;

    /// <summary>Runs one command on the UI thread and calls <paramref name="exit"/> with its exit
    /// code when it finishes.</summary>
    internal static void Start(string[] args, bool attachConsole, Action<int> exit, IEnumerable<IAudioCaptureSource>? audioSources = null)
    {
        OpenConsole(attachConsole);
        _ = RunAndExitAsync(args, exit, audioSources);
    }

    private static async Task RunAndExitAsync(string[] args, Action<int> exit, IEnumerable<IAudioCaptureSource>? audioSources)
    {
        int code;
        try { code = await RunAsync(args, audioSources); }
        catch (CliException ex) { Err.WriteLine(ex.Message); code = ex.Code; }
        catch (Exception ex)
        {
            Err.WriteLine(string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : OneLine(ex.Message));
            code = CancelledOnDesktop(ex) ? ExitCancelled : ExitFailed;
        }
        try { Out.Flush(); Err.Flush(); } catch { }
        exit(code);
    }

    private static Task<int> RunAsync(string[] args, IEnumerable<IAudioCaptureSource>? audioSources)
    {
        if (args.Length == 0)
        {
            PrintUsage(Err);
            return Task.FromResult(ExitUsage);
        }
        string[] rest = args[1..];
        switch (args[0].ToLowerInvariant())
        {
            case "help": case "--help": case "-h": case "/?":
                PrintUsage(Out);
                return Task.FromResult(ExitOk);
            case "version": case "--version":
                Options.Parse(rest, [], []).NoPositionals();
                Out.WriteLine(AppInfo.Version);
                return Task.FromResult(ExitOk);
        }
        // A command line process can end at any moment, so it leaves importing and reading text
        // in pictures to the app.
        CaptureLibrary.BackgroundWork = false;
        switch (args[0].ToLowerInvariant())
        {
            case "capture": return CaptureAsync(rest);
            case "qr": return QrAsync(rest);
            case "edit": return Task.FromResult(Edit(rest));
            case "text": return TextAsync(rest);
            case "recording": return RecordingControlAsync(rest);
            case "collections": return Task.FromResult(CollectionsCommand(rest));
            case "print": return PrintAsync(rest);
            case "scroll": return SimpleAppCommandAsync(rest, "scroll", "Started a scrolling capture in KillerShot.");
            case "exit": return SimpleAppCommandAsync(rest, "exit", "Asked KillerShot to exit.");
            case "paste": return PasteAsync(rest);
            case "regions": return Task.FromResult(Regions(rest));
            case "record": return RecordAsync(rest, audioSources);
            case "recent": return Task.FromResult(Recent(rest));
            case "open": return Task.FromResult(Open(rest));
            case "monitors": return Task.FromResult(Monitors(rest));
            case "windows": return Task.FromResult(Windows(rest));
            case "settings": return Task.FromResult(SettingsCommand(rest));
            default:
                throw new CliException($"Unknown command '{args[0]}'. Run killershot --help for the list.");
        }
    }

    private static async Task<int> QrAsync(string[] args)
    {
        var options = Options.Parse(args, [], ["json"]);
        if (options.Positionals.Count != 1) throw new CliException("qr needs one image path, or region.");
        BitmapSource image;
        if (options.Positionals[0].Equals("region", StringComparison.OrdinalIgnoreCase))
        {
            App.InitializeKit();
            var frozen = FrozenDesktop.Capture(false);
            var selected = await new RegionSelector(frozen).RunAsync();
            if (selected == null) return ExitCancelled;
            image = frozen.Crop(selected.Value) ?? throw new CliException("The selected region is empty.", ExitFailed);
        }
        else
        {
            string path = Path.GetFullPath(options.Positionals[0]);
            if (!File.Exists(path)) throw new CliException("The image file does not exist.", ExitFailed);
            try { image = QrImages.Load(path); }
            catch (EncodedImageTooLargeException error) { throw new CliException(error.Message, ExitFailed); }
        }
        var codes = await Task.Run(() => QrImages.Read(image));
        if (options.Has("json"))
        {
            Out.WriteLine(Json(writer =>
            {
                writer.WriteStartObject();
                writer.WriteStartArray("codes");
                foreach (var code in codes)
                {
                    var link = KillerTools.Qr.QrLink.Check(code.Text);
                    writer.WriteStartObject();
                    writer.WriteString("text", code.Text);
                    writer.WriteNumber("version", code.Version);
                    writer.WriteString("errorCorrection", code.ErrorCorrection.ToString());
                    writer.WriteStartArray("corners");
                    foreach (var corner in code.Corners)
                    {
                        writer.WriteStartObject(); writer.WriteNumber("x", corner.X); writer.WriteNumber("y", corner.Y); writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                    writer.WriteStartObject("link");
                    writer.WriteString("disposition", link.Disposition.ToString());
                    writer.WriteString("url", link.Url?.AbsoluteUri);
                    writer.WriteStartArray("warnings");
                    foreach (string warning in link.Warnings) writer.WriteStringValue(warning);
                    writer.WriteEndArray(); writer.WriteEndObject(); writer.WriteEndObject();
                }
                writer.WriteEndArray(); writer.WriteEndObject();
            }));
        }
        else foreach (var code in codes) Out.WriteLine(code.Text);
        return ExitOk;
    }

    // ------------------------------------------------------------------------------------------
    // recording and print: requests for the running app, through its open-request queue.
    // ------------------------------------------------------------------------------------------

    private static async Task<int> RecordingControlAsync(string[] args)
    {
        var o = Options.Parse(args, [], ["json"]);
        if (o.Positionals.Count != 1 || o.Positionals[0].ToLowerInvariant() is not ("pause" or "resume" or "stop" or "cancel"))
            throw new CliException("recording needs pause, resume, stop or cancel.");
        string verb = o.Positionals[0].ToLowerInvariant();
        // Whether something was being recorded as the command arrived. An older KillerShot in the tray doesn't say.
        string? state = await SendToApp("record-" + verb);
        if (o.Has("json"))
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                j.WriteString("sent", verb);
                if (state != null) j.WriteBoolean("wasRecording", state == ImageOpenRequests.Recording);
                j.WriteEndObject();
            }));
        else Out.WriteLine(state == ImageOpenRequests.Idle ? "KillerShot isn't recording." : $"Sent {verb} to KillerShot.");
        return ExitOk;
    }

    private static async Task<int> PrintAsync(string[] args)
    {
        var o = Options.Parse(args, [], ["json"]);
        if (o.Positionals.Count != 1) throw new CliException("print needs one image path.");
        string path = Path.GetFullPath(o.Positionals[0]);
        if (!File.Exists(path)) throw new CliException("The image does not exist: " + path, ExitFailed);
        try { ImageOutput.Load(path); }
        catch (Exception ex) { throw new CliException("KillerShot cannot read that image: " + OneLine(ex.Message), ExitFailed); }
        await SendToApp("print:" + path);
        if (o.Has("json")) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("printing", path); j.WriteEndObject(); }));
        else Out.WriteLine(path);
        return ExitOk;
    }

    private static async Task<int> SimpleAppCommandAsync(string[] args, string command, string done)
    {
        var o = Options.Parse(args, [], ["json"]);
        o.NoPositionals();
        await SendToApp(command);
        if (o.Has("json")) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("sent", command); j.WriteEndObject(); }));
        else Out.WriteLine(done);
        return ExitOk;
    }

    // paste: the clipboard's picture to a file, or into the running KillerShot as a new picture.
    private static async Task<int> PasteAsync(string[] args)
    {
        var o = Options.Parse(args, ["out", "quality"], ["overwrite", "json"]);
        o.NoPositionals();
        if (o.Value("out") is not { } outPath)
        {
            if (o.Has("overwrite") || o.Value("quality") != null) throw new CliException("--overwrite and --quality go with --out.");
            await SendToApp("paste");
            if (o.Has("json")) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("sent", "paste"); j.WriteEndObject(); }));
            else Out.WriteLine("Sent the clipboard's picture to KillerShot.");
            return ExitOk;
        }
        RequireClipboard();
        var image = ClipboardImages.FromClipboard() ?? throw new CliException("The clipboard holds no picture.", ExitFailed);
        string file = Path.GetFullPath(outPath);
        ImageOutput.Save(image, file, o.Int("quality", 10, 100) ?? CaptureSettings.JpegQuality, o.Has("overwrite"));
        if (o.Has("json")) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("path", file); j.WriteNumber("width", image.PixelWidth); j.WriteNumber("height", image.PixelHeight); j.WriteEndObject(); }));
        else Out.WriteLine(file);
        return ExitOk;
    }

    // regions: the app's Saved regions, which capture --preset and Alt+1 to Alt+9 use.
    private static int Regions(string[] args)
    {
        var o = Options.Parse(args, [], ["json", "yes"]);
        if (o.Positionals is ["remove", var name])
        {
            var preset = RegionMemory.Presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))
                ?? throw new CliException($"There is no saved region named '{name}'.", ExitFailed);
            if (!o.Has("yes")) throw new CliException("regions remove needs --yes.");
            RegionMemory.RemovePreset(preset.Name);
            Out.WriteLine(o.Has("json") ? Json(j => { j.WriteStartObject(); j.WriteString("removed", preset.Name); j.WriteEndObject(); }) : "Removed " + preset.Name + ".");
            return ExitOk;
        }
        o.NoPositionals();
        if (o.Has("yes")) throw new CliException("--yes goes with regions remove.");
        var presets = RegionMemory.Presets;
        if (o.Has("json"))
        {
            Out.WriteLine(Json(j =>
            {
                j.WriteStartArray();
                for (int i = 0; i < presets.Count; i++)
                {
                    var p = presets[i];
                    j.WriteStartObject();
                    j.WriteString("name", p.Name);
                    if (i < 9) j.WriteString("shortcut", $"Alt+{i + 1}"); else j.WriteNull("shortcut");
                    j.WriteNumber("width", p.Width);
                    j.WriteNumber("height", p.Height);
                    if (p.Place is { } at) { j.WriteNumber("x", at.Left); j.WriteNumber("y", at.Top); }
                    j.WriteEndObject();
                }
                j.WriteEndArray();
            }));
            return ExitOk;
        }
        if (presets.Count == 0) { Out.WriteLine("No saved regions. Save one from the capture menu's Saved regions."); return ExitOk; }
        for (int i = 0; i < presets.Count; i++) Out.WriteLine(RegionLine(i, presets[i]));
        return ExitOk;
    }

    /// <summary>One saved region in the regions listing. Invariant, so scripts read an ASCII minus
    /// sign for regions left of or above the primary monitor in every region format.</summary>
    internal static string RegionLine(int index, RegionPreset p)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        string where = p.Place is { } at ? string.Create(invariant, $"{p.Width} x {p.Height} at {at.Left}, {at.Top}")
            : string.Create(invariant, $"{p.Width} x {p.Height} around the pointer");
        return string.Create(invariant, $"{(index < 9 ? $"Alt+{index + 1}" : "     ")}  {p.Name}  {where}");
    }

    /// <summary>Stops before any work when the command line has no clipboard on this desktop.</summary>
    private static void RequireClipboard()
    {
        if (ClipboardRefusal is { } reason) throw new CliException(reason, ExitFailed);
    }

    /// <summary>Whether to copy the result: asked for, it must work; from the settings, a desktop
    /// with no clipboard for the command line leaves it out and says so.</summary>
    private static bool CopyWanted(Options o, bool setting, List<string> warnings)
    {
        bool? asked = o.Switch("clipboard", "no-clipboard");
        if (asked == true) RequireClipboard();
        if (asked != null || !setting || ClipboardRefusal is not { } reason) return asked ?? setting;
        warnings.Add(reason);
        return false;
    }

    private static async Task<string?> SendToApp(string command)
    {
        try { return await App.SendCommandAsync(command); }
        catch (InvalidOperationException error) { throw new CliException(error.Message + " Start it, then try again.", ExitFailed); }
        catch (TimeoutException error) { throw new CliException(error.Message, ExitFailed); }
    }

    // ------------------------------------------------------------------------------------------
    // text: Copy text's recognition on a file or a selected region, on this computer only.
    // ------------------------------------------------------------------------------------------

    private static async Task<int> TextAsync(string[] args)
    {
        var o = Options.Parse(args, ["rect"], ["json", "copy", "languages"]);
        if (o.Has("languages"))
        {
            if (o.Positionals.Count != 0 || o.Has("copy")) throw new CliException("--languages takes no image.");
            var languages = TextRecognition.Languages;
            if (o.Has("json"))
                Out.WriteLine(Json(j =>
                {
                    j.WriteStartObject();
                    j.WriteString("chosen", TextRecognition.LanguageTag);
                    j.WriteStartArray("languages");
                    foreach (var (tag, name) in languages) { j.WriteStartObject(); j.WriteString("tag", tag); j.WriteString("name", name); j.WriteEndObject(); }
                    j.WriteEndArray();
                    j.WriteEndObject();
                }));
            else foreach (var (tag, name) in languages) Out.WriteLine($"{tag}  {name}{(tag == TextRecognition.LanguageTag ? "  (chosen)" : "")}");
            return ExitOk;
        }
        if (o.Positionals.Count != 1) throw new CliException("text needs one image path, or region.");
        if (o.Has("copy")) RequireClipboard();
        BitmapSource image;
        if (o.Positionals[0].Equals("region", StringComparison.OrdinalIgnoreCase))
        {
            if (o.Has("rect")) throw new CliException("--rect reads part of a picture file; with region, drag the area instead.");
            App.InitializeKit();
            var frozen = FrozenDesktop.Capture(false);
            var selected = await new RegionSelector(frozen).RunAsync();
            if (selected == null) return ExitCancelled;
            image = frozen.Crop(selected.Value) ?? throw new CliException("The selected region is empty.", ExitFailed);
        }
        else
        {
            string path = Path.GetFullPath(o.Positionals[0]);
            if (!File.Exists(path)) throw new CliException("The image file does not exist.", ExitFailed);
            image = ImageOutput.Load(path);
            if (o.Value("rect") is { } rectText)
            {
                // --rect is in the picture's own pixels here, not screen pixels.
                var r = ParseRect(rectText);
                if (r.Left < 0 || r.Top < 0 || r.Right > image.PixelWidth || r.Bottom > image.PixelHeight)
                    throw new CliException($"--rect falls outside the {image.PixelWidth} x {image.PixelHeight} picture.");
                image = new CroppedBitmap(image, new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            }
        }
        string text = await TextRecognition.ReadAsync(image)
            ?? throw new CliException(NoTextLanguage + " installed.", ExitFailed);
        if (o.Has("copy") && text.Length > 0)
        {
            try { CopyText(text); }
            catch (System.Runtime.InteropServices.COMException error) { throw new CliException("The clipboard is busy: " + OneLine(error.Message), ExitFailed); }
        }
        if (o.Has("json")) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("text", text); j.WriteEndObject(); }));
        else Out.WriteLine(text);
        return ExitOk;
    }

    // ------------------------------------------------------------------------------------------
    // edit: the Image menu's commands on a file, through the same EditorDocument the app uses.
    // Steps run in a fixed order (trim, rotate, flip, resize, margin) whatever order they are given.
    // ------------------------------------------------------------------------------------------

    private static int Edit(string[] args)
    {
        var o = Options.Parse(args, ["rotate", "flip", "resize", "margin", "margin-color", "out", "quality"], ["trim", "overwrite", "json"]);
        if (o.Positionals.Count != 1) throw new CliException("edit needs one image path.");
        string source = Path.GetFullPath(o.Positionals[0]);
        if (!File.Exists(source)) throw new CliException("The image file does not exist.", ExitFailed);
        int? askedQuality = o.Int("quality", 10, 100);
        int quality = askedQuality ?? CaptureSettings.JpegQuality;
        string editedName = Path.GetFileNameWithoutExtension(source) + " edited"
            + (Path.GetExtension(source).ToLowerInvariant() is ".jpg" or ".jpeg" ? ".jpg" : ".png");
        OutputTarget? target = null;
        if (o.Value("out") is { } outArg)
        {
            // The same --out rules as capture: a folder gets the usual name, and a file must be a
            // PNG or JPEG, refused as a usage error before anything is written.
            var sameName = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(Path.GetFullPath(outArg), source, sameName) && !o.Has("overwrite"))
                throw new CliException("--out names the original; add --overwrite to replace it.");
            target = OutputTarget.ForImage(outArg, null, o.Has("overwrite"));
        }
        // Another format, or a quality for a JPEG, is an edit of its own. A PNG has no quality.
        static string Format(string name) => Path.GetExtension(name).TrimStart('.').ToLowerInvariant() is var ext && ext == "jpeg" ? "jpg" : ext;
        string format = Format(target?.File ?? editedName);
        bool converts = format != Format(source), compresses = askedQuality != null && format == "jpg";
        if (!o.Has("trim") && o.Value("rotate") == null && o.Value("flip") == null && o.Value("resize") == null && o.Value("margin") == null
            && !(converts && target != null) && !compresses)
            throw new CliException(askedQuality != null ? "--quality is for JPEG files, and this one would be saved as a PNG. Name a .jpg file with --out."
                : "edit needs at least one of --trim, --rotate, --flip, --resize or --margin, an --out file in another format, or --quality for a JPEG.");

        var doc = new KillerShot.Editor.EditorDocument(ImageOutput.Load(source), source);
        var done = new List<string>();
        if (o.Has("trim")) done.Add(doc.AutoCrop() ? "trim" : "trim (no plain border)");
        switch (o.Value("rotate")?.ToLowerInvariant())
        {
            case null: break;
            case "right" or "90": doc.Rotate(clockwise: true); done.Add("rotate right"); break;
            case "left" or "-90" or "270": doc.Rotate(clockwise: false); done.Add("rotate left"); break;
            case "180": doc.Rotate(clockwise: true); doc.Rotate(clockwise: true); done.Add("rotate 180"); break;
            default: throw new CliException("--rotate must be right, left or 180.");
        }
        switch (o.Value("flip")?.ToLowerInvariant())
        {
            case null: break;
            case "h" or "horizontal": doc.Flip(horizontal: true); done.Add("flip horizontal"); break;
            case "v" or "vertical": doc.Flip(horizontal: false); done.Add("flip vertical"); break;
            default: throw new CliException("--flip must be horizontal or vertical.");
        }
        if (o.Value("resize") is { } resize)
        {
            var size = KillerShot.Shell.MainWindow.ParseResize(resize, doc.PixelWidth, doc.PixelHeight)
                ?? throw new CliException("--resize takes a percentage (50%), a size (1280x720) or a width (1280).");
            try { doc.Scale(size.Width, size.Height); }
            catch (ImageTooLargeException error) { throw new CliException(error.Message, ExitFailed); }
            done.Add($"resize {size.Width}x{size.Height}");
        }
        if (o.Int("margin", 1, 2000) is int pixels)
        {
            var color = Color.FromRgb(255, 255, 255);
            if (o.Value("margin-color") is { } hex)
            {
                try { color = (Color)ColorConverter.ConvertFromString(hex.StartsWith('#') ? hex : "#" + hex); }
                catch (FormatException) { throw new CliException("--margin-color takes a hex color such as #FFFFFF."); }
            }
            try { doc.AddMargin(pixels, color); }
            catch (ImageTooLargeException error) { throw new CliException(error.Message, ExitFailed); }
            done.Add($"margin {pixels}");
        }

        if (converts) done.Add("convert " + format);
        if (compresses) done.Add($"quality {quality}");

        var image = doc.Render();
        string saved;
        if (target != null)
        {
            if (target.Folder is { } folder) saved = ImageOutput.SaveUnique(image, folder, editedName, quality);
            else
            {
                saved = target.File!;
                ImageOutput.Save(image, saved, quality, o.Has("overwrite"));
            }
        }
        else
        {
            // The original is never replaced by default: the result goes beside it under a new name.
            saved = ImageOutput.SaveUnique(image, Path.GetDirectoryName(source)!, editedName, quality);
        }

        if (o.Has("json"))
            Out.WriteLine(Json(writer =>
            {
                writer.WriteStartObject();
                writer.WriteString("path", saved);
                writer.WriteNumber("width", image.PixelWidth);
                writer.WriteNumber("height", image.PixelHeight);
                writer.WriteStartArray("steps");
                foreach (string step in done) writer.WriteStringValue(step);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }));
        else Out.WriteLine(saved);
        return ExitOk;
    }

    // ------------------------------------------------------------------------------------------
    // capture
    // ------------------------------------------------------------------------------------------

    private static readonly string[] CaptureValues = ["mode", "monitor", "window", "rect", "out", "format", "quality", "delay", "preset", "interval", "count"];
    private static readonly string[] CaptureFlags = ["json", "clipboard", "no-clipboard", "save", "no-save", "cursor", "no-cursor",
        "shutter", "no-shutter", "pick", "editor", "no-recent", "overwrite", "repeat"];

    private static async Task<int> CaptureAsync(string[] args)
    {
        var o = Options.Parse(args, CaptureValues, CaptureFlags);
        o.NoPositionals();
        if (o.Int("interval", 1, 3600) is int interval)
        {
            // The same capture --count times, --interval seconds apart; each one is a full capture.
            int count = o.Int("count", 1, 1000) ?? throw new CliException("--interval needs --count so it ends.");
            if (count > 1 && o.Value("out") is { } outPath && Path.HasExtension(outPath) && !Directory.Exists(outPath))
                throw new CliException("--interval with --count above 1 needs --out to be a folder, not a file.");
            if (o.Has("editor") || o.Has("pick"))
                throw new CliException("--interval cannot be combined with --editor or --pick.");
            int last = ExitOk;
            for (int n = 0; n < count; n++)
            {
                if (n > 0) await Task.Delay(TimeSpan.FromSeconds(interval));
                last = await CaptureOnceAsync(o);
                if (last != ExitOk) return last;
            }
            return last;
        }
        if (o.Has("count")) throw new CliException("--count is only used with --interval.");
        return await CaptureOnceAsync(o);
    }

    private static async Task<int> CaptureOnceAsync(Options o)
    {
        if (o.Has("repeat") && o.Value("preset") != null) throw new CliException("--repeat and --preset cannot be combined.");
        var mode = ModeFor(o, CaptureSettings.LastMode == CaptureMode.Qr ? CaptureMode.Region : CaptureSettings.LastMode);
        int delay = o.Int("delay", 0, 30) ?? CaptureSettings.DelaySeconds;
        bool cursor = o.Switch("cursor", "no-cursor") ?? CaptureSettings.IncludeCursor;
        bool shutter = o.Switch("shutter", "no-shutter") ?? CaptureSettings.PlaySound;
        if (mode == CaptureMode.Window && WindowRefusal is { } noWindows) throw new CliException(noWindows, ExitFailed);
        var warnings = new List<string>();
        bool copy = CopyWanted(o, CaptureSettings.CopyToClipboard, warnings);
        bool? saveSwitch = o.Switch("save", "no-save");
        string? outArg = o.Value("out");
        if (outArg != null && saveSwitch == false) throw new CliException("--out and --no-save cannot be combined.");
        bool save = outArg != null || (saveSwitch ?? CaptureSettings.SaveToFolder);
        string? formatArg = o.Value("format") is { } f ? ImageFormat(f) : null;
        int quality = o.Int("quality", 10, 100) ?? CaptureSettings.JpegQuality;
        bool recent = !o.Has("no-recent");
        bool editor = o.Has("editor");
        if (!save && !copy && !recent) throw new CliException("capture needs at least one output: a saved file, the clipboard, or the library.");
        if (editor && !save && !recent) throw new CliException("--editor needs a saved file or the library; drop --no-save or --no-recent.");

        // Everything that can be checked before the capture is checked first, so a typo costs
        // nothing and never leaves a half-finished capture behind.
        var target = outArg != null ? OutputTarget.ForImage(outArg, formatArg, o.Has("overwrite")) : null;
        string format = target?.Format ?? formatArg ?? CaptureSettings.Format;
        Win32.RECT? rect = o.Value("rect") is { } r ? ParseRect(r) : null;
        if (o.Has("repeat") || o.Value("preset") != null)
        {
            if (rect != null || mode != CaptureMode.Region && o.Value("mode") != null)
                throw new CliException("--repeat and --preset capture a region; drop --rect and --mode.");
            mode = CaptureMode.Region;
            var monitors = FrozenDesktop.EnumerateMonitors();
            if (o.Value("preset") is { } presetName)
            {
                var preset = RegionMemory.Presets.FirstOrDefault(p => p.Name.Equals(presetName, StringComparison.CurrentCultureIgnoreCase))
                    ?? throw new CliException($"No saved region is called \"{presetName}\".");
                if (!Win32.GetCursorPos(out var pointer) && preset.Place == null)
                    throw new CliException($"The saved region \"{preset.Name}\" follows the pointer, and this desktop doesn't say where the pointer is.", ExitFailed);
                if (!RegionMemory.Resolve(preset, pointer, monitors, out var placed))
                    throw new CliException($"The saved region \"{preset.Name}\" is no longer on the screen.", ExitFailed);
                rect = placed;
            }
            else if (RegionMemory.TryLast(monitors, out var last)) rect = last;
            else throw new CliException(RegionMemory.HasLast
                ? "The monitors changed since the last region. Select it again with capture --mode region."
                : "No region has been captured yet. Capture one with capture --mode region first.", ExitFailed);
        }
        IntPtr window = mode == CaptureMode.Window && o.Value("window") is { } w ? ResolveWindow(w) : IntPtr.Zero;
        var monitor = mode == CaptureMode.Monitor ? ResolveMonitor(o.Value("monitor")) : null;
        bool pick = o.Has("pick");
        if (recent && !save && !copy && !CaptureLibrary.TryReadForCli(() => { }))
            throw new CliException(LibraryClosedReason(), ExitFailed);
        if ((mode == CaptureMode.Region && rect == null) || pick) App.InitializeKit();

        if (delay > 0) await Task.Delay(delay * 1000);
        if (mode == CaptureMode.Window && window == IntPtr.Zero && !pick)
        {
            window = WindowCapture.CapturableRoot(Win32.GetForegroundWindow());
            if (window == IntPtr.Zero)
                throw new CliException("No capturable window is in front. Pass --window with a handle or title, or --pick.", ExitFailed);
        }

        var frozen = Freeze(cursor);
        if (shutter) ShutterSound.Play();
        if (mode == CaptureMode.Window && !pick && o.Value("window") is null) window = frozen.DialogOwner(window);
        BitmapSource? bmp = null;
        bool usedGraphicsCapture = false;
        switch (mode)
        {
            case CaptureMode.Region:
                if (rect is { } wanted)
                {
                    var clipped = Win32.RECT.Intersect(wanted, frozen.Bounds);
                    if (clipped.IsEmpty) throw new CliException("The --rect rectangle is outside the desktop.", ExitFailed);
                    bmp = frozen.Crop(clipped);
                }
                else
                {
                    var selected = await new RegionSelector(frozen).RunAsync();
                    if (selected != null)
                    {
                        bmp = frozen.Crop(selected.Value);
                        RegionMemory.Remember(selected.Value, frozen.Monitors);
                    }
                }
                break;
            case CaptureMode.Window:
                if (pick)
                {
                    var windowPicker = new RegionSelector(frozen, windowOnly: true);
                    var clicked = await windowPicker.RunAsync();
                    if (clicked == null) break;
                    if (windowPicker.PickedWindow == IntPtr.Zero) { bmp = frozen.Crop(clicked.Value); break; }
                    window = windowPicker.PickedWindow;
                }
                (bmp, usedGraphicsCapture) = await WindowCapture.CaptureAsync(window, frozen, includeCursor: cursor);
                if (bmp == null) throw new CliException("The window could not be captured.", ExitFailed);
                break;
            case CaptureMode.Monitor:
                // A Wayland desktop keeps the pointer to itself, so there it is the primary monitor.
                monitor ??= Win32.GetCursorPos(out var p) ? frozen.MonitorAt(p)
                    : frozen.Monitors.FirstOrDefault(m => m.Primary) ?? frozen.Monitors[0];
                bmp = frozen.Crop(monitor.Bounds);
                break;
            default:
                bmp = frozen.Crop(frozen.Bounds);
                break;
        }
        if (bmp == null)
        {
            Err.WriteLine("Capture cancelled.");
            return ExitCancelled;
        }

        var taken = DateTime.Now;
        // Scan every capture covers command line captures too, so the scan runs before the
        // library, the file or the clipboard gets anything. Review first is an editor step and
        // has no place in a command line capture.
        int redactions = 0;
        bool redactionChecked = false;
        if (RedactSettings.ScanEveryCapture)
        {
            // The scan returns 0 both for "read, nothing found" and for "nothing was read", which
            // happens with no text recognition language installed or no kinds picked. Only a
            // capture whose words were actually read counts as checked.
            bool asked = false, read = false;
            var scanned = new EditorDocument(bmp, null, taken);
            int found = await RedactBoxes.ScanNewCaptureAsync(scanned, bmp, async image =>
            {
                asked = true;
                var words = await ReadWordsAsync(image);
                read = words != null;
                return words;
            });
            if (found > 0) bmp = scanned.Render();
            redactions = Math.Max(found, 0);
            redactionChecked = found >= 0 && read;
            if (found < 0) warnings.Add("The redaction scan failed, so the capture was not checked for sensitive text.");
            else if (asked && !read) warnings.Add(NoTextLanguage + ", so the capture was not checked for sensitive text.");
        }
        long? libraryId = null;
        string? libraryRef = null;
        if (recent)
        {
            try
            {
                IntPtr source = window != IntPtr.Zero ? window : IntPtr.Zero;
                if (!CaptureLibrary.TryAddNowFromCli(bmp, taken, ModeName(mode),
                    source != IntPtr.Zero ? Win32.WindowTitle(source) : null, Win32.ProcessName(source), out long stored, out libraryRef))
                    throw new InvalidOperationException(LibraryClosedReason());
                libraryId = stored;
            }
            catch (Exception ex) { warnings.Add("The capture was not added to the library: " + OneLine(ex.Message)); }
        }

        string? saved = null;
        if (save)
        {
            if (target?.File is { } file)
            {
                ImageOutput.Save(bmp, file, quality, o.Has("overwrite"));
                saved = file;
            }
            else
            {
                string name = OutputFiles.FileName(CaptureSettings.FileNamePattern, taken, mode, bmp.PixelWidth, bmp.PixelHeight, format);
                saved = ImageOutput.SaveUnique(bmp, target?.Folder ?? CaptureSettings.OutputFolder, name, quality);
            }
        }

        bool copied = false;
        string? copyError = null;
        if (copy) copied = CopyImage(bmp, out copyError);
        // The capture may have reached only the clipboard when the library refused it; that is a
        // warning, not a failed command.
        if (editor)
        {
            if ((saved ?? libraryRef) is { } opened) OpenInEditor(opened);
            else warnings.Add("The capture was not opened in the editor because it was neither saved nor added to the library.");
        }

        if (o.Has("json"))
        {
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                j.WriteString("path", saved);
                if (libraryId is long stored) j.WriteNumber("libraryId", stored);
                else j.WriteNull("libraryId");
                j.WriteString("mode", ModeName(mode));
                j.WriteNumber("width", bmp.PixelWidth);
                j.WriteNumber("height", bmp.PixelHeight);
                j.WriteBoolean("clipboard", copied);
                j.WriteBoolean("redactionChecked", redactionChecked);
                j.WriteNumber("redactions", redactions);
                if (mode == CaptureMode.Monitor && monitor != null) j.WriteNumber("monitor", MonitorNumber(monitor));
                if (window != IntPtr.Zero)
                {
                    j.WriteString("window", Handle(window));
                    j.WriteString("title", Win32.WindowTitle(window));
                    j.WriteBoolean("graphicsCapture", usedGraphicsCapture);
                }
                j.WriteString("taken", taken.ToString("O", CultureInfo.InvariantCulture));
                j.WriteEndObject();
            }));
        }
        else if ((saved ?? libraryRef) is { } shown)
        {
            Out.WriteLine(shown);
        }

        foreach (var warning in warnings) Err.WriteLine(warning);
        if (copy && !copied)
        {
            Err.WriteLine("The clipboard is busy: " + OneLine(copyError ?? "another app is holding it"));
            return ExitFailed;
        }
        return libraryId != null || saved != null || copied ? ExitOk : ExitFailed;
    }

    // ------------------------------------------------------------------------------------------
    // record
    // ------------------------------------------------------------------------------------------

    private static readonly string[] RecordValues = ["mode", "monitor", "window", "rect", "out", "format", "seconds", "fps", "sound",
        "quality", "gif-colors", "gif-size"];
    private static readonly string[] RecordFlags = ["json", "cursor", "no-cursor", "clipboard", "no-clipboard", "pick", "overwrite", "loop", "no-loop"];

    private static async Task<int> RecordAsync(string[] args, IEnumerable<IAudioCaptureSource>? audioSources)
    {
        var o = Options.Parse(args, RecordValues, RecordFlags);
        o.NoPositionals();
        int seconds = o.Int("seconds", 1, 3600) ?? throw new CliException("record needs --seconds with a value from 1 to 3600.");
        var mode = ModeFor(o, CaptureMode.Region);
        string? formatArg = o.Value("format") is { } f ? VideoFormat(f) : null;
        var target = o.Value("out") is { } outArg ? OutputTarget.ForVideo(outArg, formatArg, o.Has("overwrite")) : null;
        string format = target?.Format ?? formatArg ?? VideoSettings.Format;
        bool gif = format == "gif";

        int fps = o.Int("fps", 1, 60) ?? (gif ? VideoSettings.GifFps : VideoSettings.Mp4Fps);
        var soundArg = o.Value("sound") is { } s ? ParseSound(s) : (SoundSource?)null;
        if (gif && soundArg is { } given && given != SoundSource.None) throw new CliException("GIF recordings have no sound; drop --sound or record MP4.");
        var sound = gif ? SoundSource.None : soundArg ?? VideoSettings.Sound;
        double bitsPerPixel = o.Value("quality") is { } q ? Mp4Quality(q) : VideoSettings.Mp4BitsPerPixel;
        int gifColors = o.Int("gif-colors", 2, 256) ?? VideoSettings.GifColors;
        int gifSize = o.Int("gif-size", 10, 100) ?? VideoSettings.GifSize;
        bool loop = o.Switch("loop", "no-loop") ?? VideoSettings.GifLoop;
        bool cursor = o.Switch("cursor", "no-cursor") ?? VideoSettings.IncludeCursor;
        if (mode == CaptureMode.Window && WindowRefusal is { } noWindows) throw new CliException(noWindows, ExitFailed);
        var warnings = new List<string>();
        bool copy = CopyWanted(o, VideoSettings.CopyFile, warnings);

        Win32.RECT? rect = o.Value("rect") is { } r ? ParseRect(r) : null;
        IntPtr window = mode == CaptureMode.Window && o.Value("window") is { } w ? ResolveWindow(w) : IntPtr.Zero;
        var monitor = mode == CaptureMode.Monitor ? ResolveMonitor(o.Value("monitor")) : null;
        bool pick = o.Has("pick");
        var desktop = VirtualDesktop();

        Win32.RECT area;
        RecordedWindow? itself = null;
        switch (mode)
        {
            case CaptureMode.Region when rect == null:
            case CaptureMode.Window when pick:
                App.InitializeKit();
                var frozen = FrozenDesktop.Capture();
                var selector = new RegionSelector(frozen, windowOnly: mode == CaptureMode.Window);
                if (await selector.RunAsync() is not { } picked)
                {
                    Err.WriteLine("Recording cancelled.");
                    return ExitCancelled;
                }
                if (selector.PickedWindow != IntPtr.Zero) window = selector.PickedWindow;
                itself = frozen.Recorded(window);
                area = picked;
                break;
            case CaptureMode.Region:
                area = rect!.Value;
                break;
            case CaptureMode.Window:
                if (window == IntPtr.Zero) window = WindowCapture.CapturableRoot(Win32.GetForegroundWindow());
                if (window == IntPtr.Zero || WindowCapture.FrameBounds(window) is not { } frame)
                    throw new CliException("No capturable window is in front. Pass --window with a handle or title, or --pick.", ExitFailed);
                itself = Scenes.WindowFeed.Readable(new(window, frame, frame));
                area = frame;
                break;
            case CaptureMode.Monitor:
                if (monitor == null)
                {
                    bool known = Win32.GetCursorPos(out var p);
                    monitor = FrozenDesktop.EnumerateMonitors().FirstOrDefault(m => known && m.Bounds.Contains(p))
                        ?? FrozenDesktop.EnumerateMonitors().First(m => m.Primary);
                }
                area = monitor.Bounds;
                break;
            default:
                area = desktop;
                break;
        }
        area = Win32.RECT.Intersect(area, desktop);
        if (area.IsEmpty) throw new CliException("The area to record is outside the desktop.", ExitFailed);
        // A window is recorded whole, also when a part of it is past the edge of the screen.
        if (itself is { } whole) area = whole.Area;
        if (!gif)
        {
            var (ew, eh) = Mp4Encoder.EvenSize(area.Width, area.Height);
            area = new Win32.RECT(area.Left, area.Top, area.Left + ew, area.Top + eh);
        }

        string ext = gif ? "gif" : "mp4";
        string path = target?.File ?? "";
        string outputFolder = target?.File is { } explicitFile ? Path.GetDirectoryName(explicitFile)!
            : target?.Folder ?? VideoSettings.OutputFolder;
        string fileName = OutputFiles.FileName(VideoSettings.FileNamePattern, DateTime.Now, mode, area.Width, area.Height, ext);
        string? stageFolder = null;
        string? recordingPath = null;
        bool recordingComplete = false;
        Exception? recordingWarning = null;
        bool published = false;
        IVideoSink sink = null!;
        Recorder recorder = null!;
        WindowGrabber? live = null;
        TimeSpan duration;
        var stop = new TaskCompletionSource();
        ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; stop.TrySetResult(); };
        try
        {
            stageFolder = Path.Combine(outputFolder, $".KillerShot-staging-{Guid.NewGuid():N}");
            Directory.CreateDirectory(stageFolder);
            try { File.SetAttributes(stageFolder, File.GetAttributes(stageFolder) | FileAttributes.Hidden); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            recordingPath = OutputFiles.NextPath(stageFolder, $"recording.{ext}");
            sink = gif
                ? new GifEncoder(recordingPath, gifColors >= 256 ? 255 : gifColors, gifSize / 100.0, loop)
                : new Mp4Encoder(recordingPath, bitsPerPixel, sound == SoundSource.None ? 0 : VideoSettings.AudioKbps * 1000);
            if (itself is { } followed) live = WindowGrabber.Start(followed, area, cursor);
            recorder = new Recorder(area, sink, fps, cursor, sound, audioSources, live == null ? null : () => live.WhenReady());
            Console.CancelKeyPress += onCancel;
            var starting = recorder.StartAsync();
            // Ctrl+C stops a recording, and one that is still starting a second later is waiting for the
            // desktop's permission, so there is nothing to save.
            if (await Task.WhenAny(starting, stop.Task) != starting && await Task.WhenAny(starting, Task.Delay(1000)) != starting)
                throw new CliException("Recording cancelled.", ExitCancelled);
            await starting;
            if (live?.Unreadable == true) warnings.Add("The window could not be read by itself, so the recording shows that part of the screen, with anything over it.");
            // A capture, encoder or audio failure ends the wait at once instead of idling out --seconds.
            var deadline = Task.Delay(seconds * 1000);
            while (!deadline.IsCompleted && !stop.Task.IsCompleted && !recorder.HasFailed)
                await Task.WhenAny(deadline, stop.Task, Task.Delay(100));
            duration = recorder.Elapsed;
            try { await recorder.StopAsync(); }
            catch (Exception ex) when (recorder.IsFinalized) { recordingWarning = ex; }
            recordingComplete = true;
            if (target?.File == null) path = OutputFiles.PublishUnique(recordingPath, outputFolder, fileName);
            else if (o.Has("overwrite")) File.Move(recordingPath, path, true);
            else File.Move(recordingPath, path);
            published = true;
        }
        catch (Exception ex)
        {
            try { sink?.Dispose(); } catch { }
            if (recordingComplete)
                throw new IOException($"The completed recording could not be saved to {target?.File ?? Path.Combine(outputFolder, fileName)}. It remains at {recordingPath}. {ex.Message}", ex);
            if (recordingPath != null) TryDelete(recordingPath);
            throw;
        }
        finally
        {
            Console.CancelKeyPress -= onCancel;
            live?.Dispose();
            if (stageFolder != null && (!recordingComplete || published))
                try { Directory.Delete(stageFolder); } catch { }
        }

        bool copied = false;
        if (recordingWarning != null) Err.WriteLine("Recording saved with a warning: " + OneLine(recordingWarning.Message));
        if (copy) copied = CopyRecording(path);
        foreach (var warning in warnings) Err.WriteLine(warning);

        if (o.Has("json"))
        {
            int width = sink is GifEncoder g ? g.OutputWidth : sink is Mp4Encoder m ? m.OutputWidth : area.Width;
            int height = sink is GifEncoder g2 ? g2.OutputHeight : sink is Mp4Encoder m2 ? m2.OutputHeight : area.Height;
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                j.WriteString("path", path);
                j.WriteString("format", format);
                j.WriteString("mode", ModeName(mode));
                j.WriteNumber("width", width);
                j.WriteNumber("height", height);
                j.WriteNumber("fps", fps);
                j.WriteNumber("seconds", Math.Round(duration.TotalSeconds, 2));
                j.WriteNumber("frames", recorder.Frames);
                j.WriteNumber("dropped", recorder.Dropped);
                j.WriteString("sound", SoundName(sound));
                j.WriteBoolean("clipboard", copied);
                if (window != IntPtr.Zero) j.WriteString("window", Handle(window));
                j.WriteEndObject();
            }));
        }
        else
        {
            Out.WriteLine(path);
        }

        if (copy && !copied)
        {
            Err.WriteLine("The clipboard is busy, so the file was not copied.");
            return ExitFailed;
        }
        return ExitOk;
    }

    // ------------------------------------------------------------------------------------------
    // recent, open, monitors, windows, settings
    // ------------------------------------------------------------------------------------------

    private static int Recent(string[] args)
    {
        var o = Options.Parse(args, ["limit", "search", "copy", "export", "open", "delete", "move", "to", "note", "text", "out"], ["json", "overwrite", "yes"], emptyValues: ["text"]);
        o.NoPositionals();
        string[] actions = ["copy", "export", "open", "delete", "move", "note"];
        var chosen = actions.Where(o.Has).ToArray();
        if (chosen.Length > 1) throw new CliException("Use one of --copy, --export, --open, --delete, --move and --note at a time.");
        if (o.Has("to") != (chosen is ["move"])) throw new CliException("--move and --to go together.");
        if (o.Has("text") != (chosen is ["note"])) throw new CliException("--note and --text go together.");
        // Deleting cannot be undone, so it is never the result of a typo alone.
        if (chosen is ["delete"] && !o.Has("yes")) throw new CliException("--delete removes the capture from the album for good; add --yes to confirm.");
        if (o.Has("yes") && chosen is not ["delete"]) throw new CliException("--yes goes with --delete.");
        if (o.Has("out") && (chosen.Length == 0 || chosen[0] != "export")) throw new CliException("--out goes with --export.");
        string? action = chosen.Length == 0 ? null : chosen[0];
        if (action == "copy") RequireClipboard();
        if (action != null && o.Has("limit")) throw new CliException("--limit only applies to the list.");
        int limit = action == null ? o.Int("limit", 1, RecentListMax) ?? RecentListDefault : 0;
        // A number is a position in the list, which moves when a capture arrives; id:<n> is the
        // capture's id from --json and never moves, so a script acts on the capture it listed.
        long? byId = null;
        int index = 0;
        if (action != null)
        {
            string pick = o.Value(action)!;
            if (pick.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
                byId = long.TryParse(pick.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0
                    ? id : throw new CliException($"--{action} id: needs a capture id from recent --json, such as id:42.");
            else index = o.Int(action, 1, int.MaxValue)!.Value;
        }
        if (byId != null && o.Has("search")) throw new CliException("An id: names one capture, so it does not go with --search.");
        string? outValue = action == "export"
            ? o.Value("out") ?? throw new CliException("--export needs --out with a file or folder.")
            : null;
        // Whether the capture is a picture or a recording is known only once the album is read,
        // so a recording's --out is checked against its clip there. A picture's is checked now.
        OutputTarget? target = null;
        bool imageExport = false;
        if (outValue != null && !Path.GetExtension(outValue).Equals(".mp4", StringComparison.OrdinalIgnoreCase)
            && !Path.GetExtension(outValue).Equals(".gif", StringComparison.OrdinalIgnoreCase))
            target = OutputTarget.ForImage(outValue, null, o.Has("overwrite"));

        IReadOnlyList<CaptureItem> items = [];
        Dictionary<long, string> collections = new();
        CaptureItem? selected = null;
        string? selectedReference = null;
        BitmapSource? image = null;
        byte[]? png = null;
        string? clipExported = null;
        if (!CaptureLibrary.TryReadForCli(() =>
        {
            items = CaptureLibrary.Items(o.Value("search"));
            if (action == null)
            {
                collections = CaptureLibrary.Collections().ToDictionary(c => c.Id, c => c.Name);
                return;
            }
            if (byId is long wanted)
            {
                int at = items.ToList().FindIndex(i => i.Id == wanted);
                if (at < 0) throw new CliException($"No capture has the id {wanted}.", ExitFailed);
                index = at + 1;
            }
            else if (index > items.Count)
                throw new CliException(items.Count == 0 ? "The library is empty." : $"There are only {items.Count} captures.", ExitFailed);
            selected = items[index - 1];
            selectedReference = CaptureLibrary.CaptureReference(selected.Id);
            if (VideoCaptures.IsVideo(selected))
            {
                // A recording's picture is only its poster frame, so it is exported as the clip
                // and never copied as a picture, the same as in the app.
                if (action == "copy")
                    throw new CliException("That capture is a recording, so it cannot be copied as a picture. Use --export to save the clip.", ExitFailed);
                if (action == "export") clipExported = ExportClip(selected, outValue!, o.Has("overwrite"));
                return;
            }
            if (action == "export")
            {
                target ??= OutputTarget.ForImage(outValue!, null, o.Has("overwrite"));
                imageExport = target.File != null && target.Format != "png";
            }
            // Edited captures leave the album flattened, as they do from the app.
            if (action == "copy" || imageExport) image = CaptureLibrary.LoadOutput(selected.Id);
            else if (action == "export") png = CaptureLibrary.LoadOutputPng(selected.Id);
        })) throw new CliException(LibraryClosedReason(), ExitFailed);

        if (action == null)
        {
            var shown = items.Take(limit).ToList();
            if (o.Has("json"))
            {
                Out.WriteLine(Json(j =>
                {
                    j.WriteStartObject();
                    j.WriteNumber("total", items.Count);
                    j.WriteStartArray("items");
                    for (int i = 0; i < shown.Count; i++)
                    {
                        var c = shown[i];
                        j.WriteStartObject();
                        j.WriteNumber("index", i + 1);
                        j.WriteNumber("id", c.Id);
                        j.WriteString("taken", c.Taken.ToString("O", CultureInfo.InvariantCulture));
                        j.WriteNumber("width", c.Width);
                        j.WriteNumber("height", c.Height);
                        j.WriteString("mode", c.Mode.Length > 0 ? c.Mode : null);
                        j.WriteString("title", c.Window);
                        j.WriteString("program", c.Process);
                        j.WriteString("collection", c.CollectionId is long cid && collections.TryGetValue(cid, out var name) ? name : null);
                        j.WriteString("note", c.Note);
                        j.WriteEndObject();
                    }
                    j.WriteEndArray();
                    j.WriteEndObject();
                }));
            }
            else
            {
                for (int i = 0; i < shown.Count; i++)
                {
                    var c = shown[i];
                    string label = c.Window ?? c.Process ?? "";
                    Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{i + 1,3}  {c.Taken:yyyy-MM-dd HH:mm:ss}  {c.Width}x{c.Height}  {label}").TrimEnd());
                }
            }
            return ExitOk;
        }

        var item = selected!;
        string result = selectedReference!;
        switch (action)
        {
            case "copy":
                if (!CopyImage(image!, out var error))
                    throw new CliException("The clipboard is busy: " + OneLine(error ?? "another app is holding it"), ExitFailed);
                break;
            case "export":
                if (clipExported != null) result = clipExported;
                else if (target!.File is { } exportFile && imageExport)
                {
                    ImageOutput.Save(image!, exportFile, CaptureSettings.JpegQuality, o.Has("overwrite"));
                    result = exportFile;
                }
                else
                {
                    if (target.File is { } pngFile)
                    {
                        OutputFiles.WriteAtomic(pngFile, o.Has("overwrite"), stream => stream.Write(png!));
                        result = pngFile;
                    }
                    else
                    {
                        string name = OutputFiles.FileName(CaptureSettings.FileNamePattern, item.Taken,
                            ModeFromKey(item.Mode), item.Width, item.Height, "png");
                        result = OutputFiles.WriteUnique(target.Folder!, name, stream => stream.Write(png!));
                    }
                }
                break;
            case "open":
                OpenInEditor(result);
                break;
            case "delete":
                if (!CaptureLibrary.TryDeleteFromCli(item.Id)) throw new CliException(LibraryClosedReason(), ExitFailed);
                break;
            case "move":
            {
                string to = o.Value("to")!;
                bool none = to.Equals("none", StringComparison.OrdinalIgnoreCase);
                if (!CaptureLibrary.TryWriteForCli(() =>
                    CaptureLibrary.Move([item.Id], none ? null : FindCollection(to).Id)))
                    throw new CliException(LibraryClosedReason(), ExitFailed);
                break;
            }
            case "note":
            {
                string text = o.Value("text")!.Trim();
                if (!CaptureLibrary.TryWriteForCli(() => CaptureLibrary.SetNote(item.Id, text.Length == 0 ? null : text)))
                    throw new CliException(LibraryClosedReason(), ExitFailed);
                break;
            }
        }
        if (o.Has("json"))
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                j.WriteNumber("index", index);
                j.WriteNumber("id", item.Id);
                if (action == "export") j.WriteString("path", result);
                j.WriteString("action", action);
                j.WriteEndObject();
            }));
        else
            Out.WriteLine(result);
        return ExitOk;
    }

    /// <summary>Writes a recording's clip, byte for byte, to the --out file or into the --out
    /// folder, and gives the path. The file must end in the clip's own extension. Call with the
    /// album open.</summary>
    private static string ExportClip(CaptureItem item, string outValue, bool overwrite)
    {
        string ext = CaptureLibrary.VideoExtension(item.Id);
        var target = OutputTarget.ForClip(outValue, ext, overwrite);
        if (target.File is { } file)
        {
            CaptureLibrary.ExportVideo(item.Id, file);
            return file;
        }
        string name = OutputFiles.FileName(VideoSettings.FileNamePattern, item.Taken, ModeFromKey(item.Mode), item.Width, item.Height, ext.TrimStart('.'));
        Directory.CreateDirectory(target.Folder!);
        string staged = Path.Combine(target.Folder!, "KillerShot export " + Guid.NewGuid().ToString("N") + ext);
        try
        {
            CaptureLibrary.ExportVideo(item.Id, staged);
            return OutputFiles.PublishUnique(staged, target.Folder!, name);
        }
        finally { if (File.Exists(staged)) File.Delete(staged); }
    }

    /// <summary>A collection by its name, ignoring case. Call with the album open.</summary>
    private static CaptureCollection FindCollection(string name)
    {
        var matches = CaptureLibrary.Collections().Where(c => c.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new CliException($"There is no collection named {name}.", ExitFailed),
            _ => throw new CliException($"More than one collection is named {name}; rename one in the app first.", ExitFailed),
        };
    }

    // ------------------------------------------------------------------------------------------
    // collections: list, create, rename and delete. Deleting keeps the captures, in no collection.
    // ------------------------------------------------------------------------------------------

    private static int CollectionsCommand(string[] args)
    {
        var o = Options.Parse(args, [], ["json", "yes"]);
        var p = o.Positionals;
        string verb = p.Count == 0 ? "list" : p[0].ToLowerInvariant();
        (int Count, string Usage) shape = verb switch
        {
            "list" => (1, "collections"),
            "create" => (2, "collections create <name>"),
            "rename" => (3, "collections rename <name> <new name>"),
            "delete" => (2, "collections delete <name> --yes"),
            _ => throw new CliException("collections takes list, create, rename or delete."),
        };
        if (Math.Max(p.Count, 1) != shape.Count) throw new CliException("Use " + shape.Usage + ".");
        if (o.Has("yes") != (verb == "delete")) throw new CliException(verb == "delete"
            ? "Deleting a collection cannot be undone (its captures stay in the album); add --yes to confirm." : "--yes goes with delete.");

        IReadOnlyList<CaptureCollection> list = [];
        bool ok = verb == "list"
            ? CaptureLibrary.TryReadForCli(() => list = CaptureLibrary.Collections())
            : CaptureLibrary.TryWriteForCli(() =>
            {
                switch (verb)
                {
                    case "create":
                        if (p[1].Trim().Length == 0) throw new CliException("A collection needs a name.");
                        if (CaptureLibrary.Collections().Any(c => c.Name.Equals(p[1].Trim(), StringComparison.OrdinalIgnoreCase)))
                            throw new CliException($"A collection named {p[1].Trim()} already exists.", ExitFailed);
                        CaptureLibrary.CreateCollection(p[1]);
                        break;
                    case "rename":
                        if (p[2].Trim().Length == 0) throw new CliException("A collection needs a name.");
                        CaptureLibrary.RenameCollection(FindCollection(p[1]).Id, p[2]);
                        break;
                    case "delete":
                        CaptureLibrary.DeleteCollection(FindCollection(p[1]).Id);
                        break;
                }
            });
        if (!ok) throw new CliException(LibraryClosedReason(), ExitFailed);

        if (verb != "list")
        {
            if (o.Has("json")) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("action", verb); j.WriteString("collection", p[^1].Trim()); j.WriteEndObject(); }));
            else Out.WriteLine(p[^1].Trim());
            return ExitOk;
        }
        if (o.Has("json"))
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                j.WriteStartArray("collections");
                foreach (var c in list) { j.WriteStartObject(); j.WriteString("name", c.Name); j.WriteNumber("captures", c.Count); j.WriteEndObject(); }
                j.WriteEndArray();
                j.WriteEndObject();
            }));
        else foreach (var c in list) Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{c.Count,6}  {c.Name}"));
        return ExitOk;
    }

    private const int RecentListDefault = 20;
    private const int RecentListMax = 1000;

    private static string LibraryClosedReason() => CaptureLibrary.NeedsPassword
        ? "The command line cannot open password-protected libraries."
        : "The library could not be opened: " + OneLine(CaptureLibrary.LoadError ?? "unknown error");

    private static CaptureMode ModeFromKey(string key) => key switch
    {
        "window" => CaptureMode.Window,
        "monitor" => CaptureMode.Monitor,
        "all" => CaptureMode.AllMonitors,
        _ => CaptureMode.Region,
    };

    private static int Open(string[] args)
    {
        var o = Options.Parse(args, [], ["json"]);
        if (o.Positionals.Count != 1) throw new CliException("open needs one image path.");
        string path = Path.GetFullPath(o.Positionals[0]);
        if (!File.Exists(path)) throw new CliException("The image does not exist: " + path, ExitFailed);
        try { ImageOutput.Load(path); }
        catch (Exception ex) { throw new CliException("KillerShot cannot read that image: " + OneLine(ex.Message), ExitFailed); }
        OpenInEditor(path);
        if (o.Has("json")) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("opened", path); j.WriteEndObject(); }));
        else Out.WriteLine(path);
        return ExitOk;
    }

    private static int Monitors(string[] args)
    {
        var o = Options.Parse(args, [], ["json"]);
        o.NoPositionals();
        var list = OrderedMonitors();
        if (o.Has("json"))
        {
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                j.WriteStartArray("monitors");
                for (int i = 0; i < list.Count; i++)
                {
                    j.WriteStartObject();
                    j.WriteNumber("index", i + 1);
                    j.WriteBoolean("primary", list[i].Primary);
                    WriteBounds(j, list[i].Bounds);
                    j.WriteEndObject();
                }
                j.WriteEndArray();
                j.WriteEndObject();
            }));
        }
        else
        {
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i].Bounds;
                Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{i + 1}  {(list[i].Primary ? "primary" : "       ")}  {b.Left},{b.Top}  {b.Width}x{b.Height}"));
            }
        }
        return ExitOk;
    }

    private static int Windows(string[] args)
    {
        var o = Options.Parse(args, ["limit"], ["json"]);
        o.NoPositionals();
        int limit = o.Int("limit", 1, 500) ?? 100;
        if (WindowRefusal is { } reason) throw new CliException(reason, ExitFailed);
        var all = FrozenDesktop.EnumerateWindows();
        var shown = all.Take(limit).ToList();
        if (o.Has("json"))
        {
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                j.WriteStartArray("windows");
                foreach (var w in shown)
                {
                    j.WriteStartObject();
                    j.WriteString("handle", Handle(w.Handle));
                    j.WriteString("title", Win32.WindowTitle(w.Handle));
                    j.WriteString("process", ProcessName(w.Handle));
                    WriteBounds(j, w.Bounds);
                    j.WriteEndObject();
                }
                j.WriteEndArray();
                j.WriteBoolean("limitReached", all.Count > shown.Count);
                j.WriteEndObject();
            }));
        }
        else
        {
            foreach (var w in shown)
                Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Handle(w.Handle),-12}{w.Bounds.Width,5}x{w.Bounds.Height,-5}  {ProcessName(w.Handle),-20}  {Win32.WindowTitle(w.Handle)}"));
        }
        return ExitOk;
    }

    private static int SettingsCommand(string[] args)
    {
        var o = Options.Parse(args, ["set"], ["json"]);
        o.NoPositionals();
        if (o.Value("set") is { } assignment) return SetSetting(assignment, o.Has("json"));
        var capture = new (string Key, object Value)[]
        {
            ("lastMode", ModeName(CaptureSettings.LastMode)),
            ("copyToClipboard", CaptureSettings.CopyToClipboard),
            ("saveToFolder", CaptureSettings.SaveToFolder),
            ("outputFolder", CaptureSettings.OutputFolder),
            ("fileNamePattern", CaptureSettings.FileNamePattern),
            ("format", CaptureSettings.Format),
            ("jpegQuality", CaptureSettings.JpegQuality),
            ("delaySeconds", CaptureSettings.DelaySeconds),
            ("includeCursor", CaptureSettings.IncludeCursor),
            ("playSound", CaptureSettings.PlaySound),
            ("pickWindow", CaptureSettings.PickWindow),
            ("windowDialogs", CaptureSettings.WindowDialogs),
            ("askToSave", CaptureSettings.AskToSave),
            ("openEditorAfterCapture", CaptureSettings.OpenEditorAfterCapture),
            ("notify", CaptureSettings.Notify),
            ("reviewFirst", CaptureSettings.ReviewFirst),
            ("copyFilePath", CaptureSettings.CopyFilePath),
            ("openWithApps", CaptureSettings.OpenWithApps),
            ("email", CaptureSettings.EmailCapture),
            ("printShrink", CaptureSettings.PrintShrink),
            ("printEnlarge", CaptureSettings.PrintEnlarge),
            ("printRotate", CaptureSettings.PrintRotate),
        };
        var video = new (string Key, object Value)[]
        {
            ("format", VideoSettings.Format),
            ("mp4Fps", VideoSettings.Mp4Fps),
            ("mp4Quality", VideoSettings.Mp4Quality switch { 0 => "small", 2 => "high", _ => "balanced" }),
            ("gifFps", VideoSettings.GifFps),
            ("gifColors", VideoSettings.GifColors),
            ("gifSize", VideoSettings.GifSize),
            ("gifLoop", VideoSettings.GifLoop),
            ("sound", SoundName(VideoSettings.Sound)),
            ("audioKbps", VideoSettings.AudioKbps),
            ("includeCursor", VideoSettings.IncludeCursor),
            ("countdown", VideoSettings.Countdown),
            ("copyFile", VideoSettings.CopyFile),
            ("notify", VideoSettings.Notify),
            ("outputFolder", VideoSettings.OutputFolder),
            ("fileNamePattern", VideoSettings.FileNamePattern),
        };
        var shortcuts = Enum.GetValues<ShortcutAction>().Select(a => (Key: ShortcutName(a), Value: (object)CaptureSettings.ShortcutText(a))).ToArray();
        var text = new (string Key, object Value)[] { ("language", TextRecognition.LanguageTag ?? DefaultLanguage) };
        var sections = new[] { ("capture", capture), ("recording", video), ("text", text), ("shortcuts", shortcuts) };

        if (o.Has("json"))
        {
            Out.WriteLine(Json(j =>
            {
                j.WriteStartObject();
                foreach (var (name, items) in sections)
                {
                    j.WriteStartObject(name);
                    foreach (var (key, value) in items)
                    {
                        switch (value)
                        {
                            case bool b: j.WriteBoolean(key, b); break;
                            case int n: j.WriteNumber(key, n); break;
                            default: j.WriteString(key, value.ToString()); break;
                        }
                    }
                    j.WriteEndObject();
                }
                j.WriteEndObject();
            }));
        }
        else
        {
            foreach (var (name, items) in sections)
                foreach (var (key, value) in items)
                    Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}.{key} = {(value is bool b ? (b ? "true" : "false") : value)}"));
        }
        return ExitOk;
    }

    /// <summary>settings --set section.key=value: the names the settings command prints. Each value
    /// is checked before anything is written; a running KillerShot reads the change when it restarts.</summary>
    private static int SetSetting(string assignment, bool json)
    {
        int eq = assignment.IndexOf('=');
        if (eq <= 0) throw new CliException("--set takes name=value, for example capture.copyToClipboard=false.");
        string name = assignment[..eq].Trim(), raw = assignment[(eq + 1)..].Trim();

        static bool Bool(string v) => v.ToLowerInvariant() switch
        {
            "true" or "on" or "yes" or "1" => true,
            "false" or "off" or "no" or "0" => false,
            _ => throw new CliException("Use true or false."),
        };
        static int Number(string v, int min, int max) =>
            int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= min && n <= max
                ? n : throw new CliException($"Use a whole number from {min} to {max}.");
        static int Choice(string v, int[] choices) =>
            int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && choices.Contains(n)
                ? n : throw new CliException("Use one of " + string.Join(", ", choices) + ".");
        static string Folder(string v)
        {
            string full = Path.GetFullPath(v);
            return Directory.Exists(full) ? full : throw new CliException("That folder does not exist: " + full, ExitFailed);
        }
        static string OneOf(string v, params string[] allowed) =>
            allowed.FirstOrDefault(a => a.Equals(v, StringComparison.OrdinalIgnoreCase)) ?? throw new CliException("Use " + string.Join(", ", allowed) + ".");

        Action apply = name.ToLowerInvariant() switch
        {
            "capture.copytoclipboard" => () => CaptureSettings.CopyToClipboard = Bool(raw),
            "capture.savetofolder" => () => CaptureSettings.SaveToFolder = Bool(raw),
            "capture.outputfolder" => () => CaptureSettings.OutputFolder = Folder(raw),
            "capture.filenamepattern" => () => CaptureSettings.FileNamePattern = raw.Length > 0 ? raw : throw new CliException("The pattern cannot be empty."),
            "capture.format" => () => CaptureSettings.Format = OneOf(raw, "png", "jpg"),
            "capture.jpegquality" => () => CaptureSettings.JpegQuality = Number(raw, 10, 100),
            "capture.delayseconds" => () => CaptureSettings.DelaySeconds = Number(raw, 0, 30),
            "capture.includecursor" => () => CaptureSettings.IncludeCursor = Bool(raw),
            "capture.playsound" => () => CaptureSettings.PlaySound = Bool(raw),
            "capture.pickwindow" => () => CaptureSettings.PickWindow = Bool(raw),
            "capture.windowdialogs" => () => CaptureSettings.WindowDialogs = Bool(raw),
            "capture.asktosave" => () => CaptureSettings.AskToSave = Bool(raw),
            "capture.openeditoraftercapture" => () => CaptureSettings.OpenEditorAfterCapture = Bool(raw),
            "capture.notify" => () => CaptureSettings.Notify = Bool(raw),
            "capture.reviewfirst" => () => CaptureSettings.ReviewFirst = Bool(raw),
            "capture.copyfilepath" => () => CaptureSettings.CopyFilePath = Bool(raw),
            "capture.openwithapps" => () => CaptureSettings.OpenWithApps = Bool(raw),
            "capture.email" => () => CaptureSettings.EmailCapture = Bool(raw),
            "capture.printshrink" => () => CaptureSettings.PrintShrink = Bool(raw),
            "capture.printenlarge" => () => CaptureSettings.PrintEnlarge = Bool(raw),
            "capture.printrotate" => () => CaptureSettings.PrintRotate = Bool(raw),
            "recording.format" => () => VideoSettings.Format = OneOf(raw, "mp4", "gif"),
            "recording.mp4fps" => () => VideoSettings.Mp4Fps = Choice(raw, VideoSettings.Mp4FpsChoices),
            "recording.mp4quality" => () => VideoSettings.Mp4Quality = OneOf(raw, "small", "balanced", "high") switch { "small" => 0, "high" => 2, _ => 1 },
            "recording.giffps" => () => VideoSettings.GifFps = Choice(raw, VideoSettings.GifFpsChoices),
            "recording.gifcolors" => () => VideoSettings.GifColors = Choice(raw, VideoSettings.GifColorChoices),
            "recording.gifsize" => () => VideoSettings.GifSize = Choice(raw, VideoSettings.GifSizeChoices),
            "recording.gifloop" => () => VideoSettings.GifLoop = Bool(raw),
            "recording.sound" => () => VideoSettings.Sound = ParseSound(raw),
            "recording.audiokbps" => () => VideoSettings.AudioKbps = Choice(raw, VideoSettings.AudioKbpsChoices),
            "recording.includecursor" => () => VideoSettings.IncludeCursor = Bool(raw),
            "recording.countdown" => () => VideoSettings.Countdown = Bool(raw),
            "recording.copyfile" => () => VideoSettings.CopyFile = Bool(raw),
            "recording.notify" => () => VideoSettings.Notify = Bool(raw),
            "recording.outputfolder" => () => VideoSettings.OutputFolder = Folder(raw),
            "recording.filenamepattern" => () => VideoSettings.FileNamePattern = raw.Length > 0 ? raw : throw new CliException("The pattern cannot be empty."),
            "text.language" => () => TextRecognition.LanguageTag = raw.Length == 0 || raw.Equals(DefaultLanguage, StringComparison.OrdinalIgnoreCase) ? null
                // Stored as the installed tag, so "EN-us" reads back as the chosen "en-US".
                : TextRecognition.Languages.FirstOrDefault(l => l.Tag.Equals(raw, StringComparison.OrdinalIgnoreCase)).Tag is { } tag ? tag
                : throw new CliException("That language is not installed; see killershot text --languages."),
            _ => throw new CliException($"Unknown setting {name}. The settings command lists the names; shortcuts are set in the app."),
        };
        try { apply(); }
        catch (CliException error) when (!error.Message.StartsWith("Unknown", StringComparison.Ordinal) && error.Code == ExitUsage)
        { throw new CliException($"{name}: {error.Message}"); }
        if (json) Out.WriteLine(Json(j => { j.WriteStartObject(); j.WriteString("set", name); j.WriteString("value", raw); j.WriteEndObject(); }));
        else Out.WriteLine($"{name} = {raw}");
        return ExitOk;
    }

    // ------------------------------------------------------------------------------------------
    // Targets and parsing
    // ------------------------------------------------------------------------------------------

    /// <summary>Where --out points: one file, or a folder that gets the usual file name.</summary>
    private sealed record OutputTarget(string? File, string? Folder, string? Format)
    {
        public static OutputTarget ForImage(string value, string? format, bool overwrite) =>
            Resolve(value, format, overwrite, ext => ext switch { ".png" => "png", ".jpg" or ".jpeg" => "jpg", _ => null }, ".png, .jpg or .jpeg");

        public static OutputTarget ForVideo(string value, string? format, bool overwrite) =>
            Resolve(value, format, overwrite, ext => ext switch { ".mp4" => "mp4", ".gif" => "gif", _ => null }, ".mp4 or .gif");

        /// <summary>A stored recording goes out as the clip it is, so the file keeps its extension.</summary>
        public static OutputTarget ForClip(string value, string ext, bool overwrite) =>
            Resolve(value, null, overwrite, e => e.Equals(ext, StringComparison.OrdinalIgnoreCase) ? ext.TrimStart('.') : null, ext + " for this recording");

        private static OutputTarget Resolve(string value, string? format, bool overwrite, Func<string, string?> formatOf, string allowed)
        {
            string full;
            try { full = Path.GetFullPath(value); }
            catch (Exception ex) { throw new CliException("--out is not a valid path: " + OneLine(ex.Message)); }
            if (Directory.Exists(full) || value.EndsWith('\\') || value.EndsWith('/'))
                return new OutputTarget(null, full, format);
            string? fileFormat = formatOf(Path.GetExtension(full).ToLowerInvariant());
            if (fileFormat == null) throw new CliException($"The --out file must end in {allowed}.");
            if (format != null && format != fileFormat) throw new CliException($"--format {format} does not match the --out file's extension.");
            string? folder = Path.GetDirectoryName(full);
            if (folder == null || !Directory.Exists(folder)) throw new CliException("The folder for --out does not exist: " + folder, ExitFailed);
            if (System.IO.File.Exists(full) && !overwrite) throw new CliException("The --out file already exists. Pass --overwrite to replace it.", ExitFailed);
            return new OutputTarget(full, null, fileFormat);
        }
    }

    /// <summary>The mode from --mode, or the one the target options imply, or the fallback.</summary>
    private static CaptureMode ModeFor(Options o, CaptureMode fallback)
    {
        var implied = new List<(string Option, CaptureMode Mode)>();
        if (o.Has("rect")) implied.Add(("rect", CaptureMode.Region));
        if (o.Has("window")) implied.Add(("window", CaptureMode.Window));
        if (o.Has("pick")) implied.Add(("pick", CaptureMode.Window));
        if (o.Has("monitor")) implied.Add(("monitor", CaptureMode.Monitor));
        if (implied.Select(i => i.Mode).Distinct().Count() > 1)
            throw new CliException($"--{implied[0].Option} and --{implied.First(i => i.Mode != implied[0].Mode).Option} cannot be combined.");
        if (o.Has("window") && o.Has("pick")) throw new CliException("--window and --pick cannot be combined.");
        if (o.Value("mode") is { } text)
        {
            var mode = ParseMode(text);
            if (implied.Count > 0 && implied[0].Mode != mode) throw new CliException($"--{implied[0].Option} does not apply to --mode {text}.");
            return mode;
        }
        return implied.Count > 0 ? implied[0].Mode : fallback;
    }

    private static CaptureMode ParseMode(string text) => text.ToLowerInvariant() switch
    {
        "region" => CaptureMode.Region,
        "window" => CaptureMode.Window,
        "monitor" => CaptureMode.Monitor,
        "all" => CaptureMode.AllMonitors,
        _ => throw new CliException("--mode must be region, window, monitor or all."),
    };

    private static string ModeName(CaptureMode mode) => mode switch
    {
        CaptureMode.Qr => "qr",
        CaptureMode.Region => "region",
        CaptureMode.Window => "window",
        CaptureMode.Monitor => "monitor",
        _ => "all",
    };

    private static string ImageFormat(string text) => text.ToLowerInvariant() switch
    {
        "png" => "png",
        "jpg" or "jpeg" => "jpg",
        _ => throw new CliException("--format must be png or jpg."),
    };

    private static string VideoFormat(string text) => text.ToLowerInvariant() switch
    {
        "mp4" => "mp4",
        "gif" => "gif",
        _ => throw new CliException("--format must be mp4 or gif."),
    };

    private static SoundSource ParseSound(string text) => text.ToLowerInvariant() switch
    {
        "none" => SoundSource.None,
        "system" => SoundSource.System,
        "mic" or "microphone" => SoundSource.Microphone,
        "both" => SoundSource.Both,
        _ => throw new CliException("--sound must be none, system, mic or both."),
    };

    private static string SoundName(SoundSource sound) => sound switch
    {
        SoundSource.System => "system",
        SoundSource.Microphone => "mic",
        SoundSource.Both => "both",
        _ => "none",
    };

    private static double Mp4Quality(string text) => text.ToLowerInvariant() switch
    {
        "small" => 0.04,
        "balanced" => 0.09,
        "high" => 0.2,
        _ => throw new CliException("--quality must be small, balanced or high."),
    };

    private static string ShortcutName(ShortcutAction action) => action switch
    {
        ShortcutAction.LastMode => "lastMode",
        ShortcutAction.Window => "window",
        ShortcutAction.Monitor => "monitor",
        ShortcutAction.AllMonitors => "all",
        ShortcutAction.Video => "record",
        ShortcutAction.RepeatRegion => "repeatRegion",
        ShortcutAction.Interval => "interval",
        ShortcutAction.ScenePicture => "scenePicture",
        _ => action.ToString(),
    };

    private static Win32.RECT ParseRect(string text)
    {
        var parts = text.Split(',');
        if (parts.Length == 4
            && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
            && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
            && int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int w)
            && int.TryParse(parts[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int h)
            && w > 0 && h > 0
            // The right and bottom edges must fit an int, or the bounds checks compare wrapped values.
            && (long)x + w <= int.MaxValue && (long)y + h <= int.MaxValue)
            return new Win32.RECT(x, y, x + w, y + h);
        throw new CliException("--rect must be x,y,width,height in screen pixels, for example 0,0,800,600.");
    }

    /// <summary>A window from a handle (decimal or 0x hex) or from its title: an exact title
    /// first, then the topmost window whose title contains the text.</summary>
    private static IntPtr ResolveWindow(string spec)
    {
        if (spec.Equals("active", StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
        bool isHandle = spec.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? long.TryParse(spec[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long handle)
            : long.TryParse(spec, NumberStyles.None, CultureInfo.InvariantCulture, out handle);
        if (isHandle)
        {
            var h = new IntPtr(handle);
            if (!Win32.IsWindow(h)) throw new CliException($"No window has the handle {spec}.", ExitFailed);
            var root = WindowCapture.CapturableRoot(h);
            if (root == IntPtr.Zero) throw new CliException($"Window {spec} is minimized, hidden or cannot be captured.", ExitFailed);
            return root;
        }
        var windows = FrozenDesktop.EnumerateWindows();
        foreach (var w in windows)
            if (Win32.WindowTitle(w.Handle).Equals(spec, StringComparison.OrdinalIgnoreCase)) return w.Handle;
        foreach (var w in windows)
            if (Win32.WindowTitle(w.Handle).Contains(spec, StringComparison.OrdinalIgnoreCase)) return w.Handle;
        throw new CliException($"No capturable window title contains '{spec}'. Run killershot windows to list them.", ExitFailed);
    }

    /// <summary>The monitor --monitor names, or null for the one under the pointer.</summary>
    private static MonitorBounds? ResolveMonitor(string? spec)
    {
        if (spec == null || spec.Equals("pointer", StringComparison.OrdinalIgnoreCase)) return null;
        var list = OrderedMonitors();
        if (spec.Equals("primary", StringComparison.OrdinalIgnoreCase)) return list.FirstOrDefault(m => m.Primary) ?? list[0];
        if (int.TryParse(spec, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= 1 && n <= list.Count) return list[n - 1];
        throw new CliException($"--monitor must be primary, pointer or a number from 1 to {list.Count}.");
    }

    /// <summary>Monitors numbered left to right, then top to bottom, so the numbers stay put
    /// between runs.</summary>
    private static List<MonitorBounds> OrderedMonitors() =>
        FrozenDesktop.EnumerateMonitors().OrderBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).ToList();

    private static int MonitorNumber(MonitorBounds monitor) =>
        OrderedMonitors().FindIndex(m => m.Handle == monitor.Handle) + 1;

    // ------------------------------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------------------------------

    /// <summary>Opens an image in the editor: a running KillerShot picks it up as a second launch's
    /// request, otherwise KillerShot starts with it open.</summary>
    private static void OpenInEditor(string path) => StartEditor(path);

    private static (int Width, int Height) ImageSize(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            return (decoder.Frames[0].PixelWidth, decoder.Frames[0].PixelHeight);
        }
        catch { return (0, 0); }
    }

    private static string ProcessName(IntPtr hwnd) => Win32.ProcessName(hwnd) ?? "";

    private static string Handle(IntPtr hwnd) => "0x" + hwnd.ToInt64().ToString("X", CultureInfo.InvariantCulture);

    private static void WriteBounds(Utf8JsonWriter j, Win32.RECT b)
    {
        j.WriteNumber("left", b.Left);
        j.WriteNumber("top", b.Top);
        j.WriteNumber("width", b.Width);
        j.WriteNumber("height", b.Height);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static string OneLine(string text) => text.Replace("\r", " ").Replace("\n", " ").Trim();

    private static string Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            write(writer);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void PrintUsage(TextWriter w) => w.Write(Usage);

    private const string Usage = """
        KillerShot command line

        Usage:

        """ + UsagePrograms + """

        Commands:
          capture [options]               Take a screenshot and print where it was saved.
          qr <image|region> [--json]       Read QR codes locally without opening their links.
          edit <image> [options]          Rotate, flip, resize, frame, trim or convert a picture file.
          text <image|region> [--copy]    Read the text in a picture on this computer.
          text <image> --rect <x,y,w,h>   Read only that part of the picture, in its pixels.
          text --languages                List the installed text recognition languages.
          recording pause|resume|stop|cancel  Control the running KillerShot's recording.
          collections [create|rename|delete]  List or manage collections; delete needs --yes.
          print <image>                   Open the picture in KillerShot's print preview.
          scroll                          Start a scrolling capture in the running KillerShot.
          paste [--out <file>]            Save the clipboard's picture to a file, or without
                                          --out open it in the running KillerShot.
          regions [remove <name> --yes]   List the saved regions, or remove one.
          exit                            Close the running KillerShot.
          record --seconds <n> [options]  Record the screen to MP4 or GIF for a set time.
          recent [options]                List, copy, export or open captures in the library.
          open <image>                    Open an image in the KillerShot editor.
          monitors                        List monitors with their numbers and bounds.
          windows [--limit <n>]           List capturable windows with their handles and titles.
          settings                        Show the capture and recording settings in use.
          settings --set <name>=<value>   Change one, using a name the list shows, such as
                                          capture.copyToClipboard=false or text.language=en-US.
                                          A running KillerShot uses it after a restart.
          version                         Print the KillerShot version.
          help                            Show this help.

        capture options:
          --mode region|window|monitor|all  What to capture. Default: the last mode used.
          --rect <x,y,width,height>       Capture this rectangle without the selector.
          --repeat                        Capture the last selected region again.
          --preset <name>                 Capture a saved region from the app's Saved regions.
          --interval <1-3600>             Seconds between captures; needs --count.
          --count <1-1000>                How many captures --interval takes.
          --monitor <n|primary|pointer>   Monitor number from the monitors command.
                                          Default: the monitor under the pointer.
          --window <handle|title>         Handle from the windows command, or part of a title.
                                          Default: the window in front.
          --pick                          Click the window to capture.
          --out <file|folder>             Save to this .png, .jpg or .jpeg file, or into this folder.
          --save, --no-save               Save to the output folder from settings.
          --format png|jpg                Image format when saving into a folder.
          --quality <10-100>              JPEG quality.
          --clipboard, --no-clipboard     Copy the capture to the clipboard.
          --delay <0-30>                  Seconds to wait before capturing.
          --cursor, --no-cursor           Include the mouse pointer.
          --shutter, --no-shutter         Play the shutter sound.
          --editor                        Open the capture in the editor.
          --no-recent                     Leave the capture out of the library.
          --overwrite                     Replace an existing --out file.
          --json                          Print the result as JSON.

        edit options (applied in this order; the original is kept unless --out names it):
          --trim                          Trim a plain border.
          --rotate right|left|180         Turn the picture.
          --flip horizontal|vertical      Mirror the picture.
          --resize <50%|1280x720|1280>    Resize; a lone width keeps the shape.
          --margin <1-2000>               Add a border of this many pixels.
          --margin-color <#RRGGBB>        Border color. Default: white.
          --out <file>                    Save here, as PNG or JPEG by its extension.
                                          Default: "<name> edited" beside the original.
          --quality <10-100>              JPEG quality.
          --overwrite, --json             The same as for capture.

        record options:
          --seconds <1-3600>              How long to record. Required. Ctrl+C stops early.
          --mode region|window|monitor|all  What to record. Default: region, chosen on screen.
                                          A window is recorded without what covers it, and
                                          closing it ends the recording.
          --rect, --monitor, --window, --pick  The same as for capture.
          --out <file|folder>             Save to this .mp4 or .gif file, or into this folder.
          --format mp4|gif                Default: the setting, or the --out file's extension.
          --fps <1-60>                    Frames per second.
          --quality small|balanced|high   MP4 quality.
          --sound none|system|mic|both    Sound for MP4 recordings.
          --gif-colors <2-256>            GIF palette size.
          --gif-size <10-100>             GIF size as a percentage of the recorded area.
          --loop, --no-loop               Loop the GIF.
          --cursor, --no-cursor           Include the mouse pointer.
          --clipboard, --no-clipboard     Copy the finished file to the clipboard.
          --overwrite, --json             The same as for capture.

        recent options:
          --limit <1-1000>                How many captures to list. Default: 20.
          --search <words>                Only captures whose title, program, note,
                                          collection or text in the picture has every word.
          --copy <n>                      Copy capture n to the clipboard. 1 is the newest.
          --export <n> --out <file|folder>  Save a copy of capture n.
          --open <n>                      Open capture n in the editor.
          --delete <n> --yes              Delete capture n from the album. Cannot be undone.
          --move <n> --to <name|none>     Move capture n into a collection, or out of one.
          --note <n> --text <text>        Set capture n's note; empty text clears it.
          --json                          Print the result as JSON.
        A recording exports as its clip, so --out names a file with the clip's extension or a
        folder, and it cannot be copied as a picture.
        A capture n is a position in the list, or id:<id> with the id from --json. A position
        moves when a new capture arrives; an id never does, so scripts should use it.
        The recent command lists the album only, not the Screenshots folder or linked
        folders, and a password-protected album has to be opened in the app.

        Capture and record options left out follow your KillerShot settings for mode, delay,
        format, quality, folder, file name, cursor, sound, clipboard and Scan every capture.
        The steps that wait on you in the app (Ask to save, Review first, Open the editor,
        notifications, Copy file path, Open with, Email and the recording countdown) apply
        to app captures only.

        """ + UsageNotes + """
        Exit codes: 0 success, 1 failure, 2 invalid command line, 3 cancelled.

        """;

    private sealed class CliException(string message, int code = ExitUsage) : Exception(message)
    {
        public int Code { get; } = code;
    }

    /// <summary>--name value options, --name switches and positional arguments. An unknown or
    /// repeated option is an error rather than something silently ignored.</summary>
    private sealed class Options
    {
        private readonly Dictionary<string, string?> _items = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Positionals { get; } = [];

        /// <param name="emptyValues">Value options that may be empty, such as a note's --text,
        /// where empty text is how the value is cleared.</param>
        public static Options Parse(string[] args, string[] values, string[] flags, string[]? emptyValues = null)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (!a.StartsWith("--", StringComparison.Ordinal) || a.Length == 2)
                {
                    o.Positionals.Add(a);
                    continue;
                }
                string name = a[2..];
                string? inline = null;
                int eq = name.IndexOf('=');
                if (eq > 0)
                {
                    inline = name[(eq + 1)..];
                    name = name[..eq];
                }
                name = name.ToLowerInvariant();
                if (o._items.ContainsKey(name)) throw new CliException($"--{name} was given more than once.");
                if (Array.IndexOf(values, name) >= 0)
                {
                    string? value = inline ?? (i + 1 < args.Length ? args[++i] : null);
                    // The next option is not this one's value: "--out --json" leaves --out empty
                    // instead of writing a file named --json. "--out=--json" still names one.
                    bool emptyOk = emptyValues != null && Array.IndexOf(emptyValues, name) >= 0;
                    if (value == null || !emptyOk && string.IsNullOrWhiteSpace(value) || inline == null && value.StartsWith("--", StringComparison.Ordinal))
                        throw new CliException($"--{name} needs a value.");
                    o._items[name] = value;
                }
                else if (Array.IndexOf(flags, name) >= 0 && inline == null)
                {
                    o._items[name] = null;
                }
                else
                {
                    throw new CliException($"Unknown option --{name}.");
                }
            }
            return o;
        }

        public bool Has(string name) => _items.ContainsKey(name);

        public string? Value(string name) => _items.TryGetValue(name, out var v) ? v : null;

        public bool? Switch(string on, string off)
        {
            bool yes = Has(on), no = Has(off);
            if (yes && no) throw new CliException($"--{on} and --{off} cannot be combined.");
            return yes ? true : no ? false : null;
        }

        public int? Int(string name, int min, int max)
        {
            if (Value(name) is not { } text) return null;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < min || n > max)
                throw new CliException($"--{name} must be a whole number from {min} to {max}.");
            return n;
        }

        public void NoPositionals()
        {
            if (Positionals.Count > 0) throw new CliException($"Unexpected argument '{Positionals[0]}'.");
        }
    }
}
