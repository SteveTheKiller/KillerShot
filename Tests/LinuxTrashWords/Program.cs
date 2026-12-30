using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

// On Linux, KillerShot calls the place deleted files go to what the desktop calls it, in every language: the question
// before a folder picture is deleted, the one before a folder goes, and the F1 list. It drives the built Linux app without
// a display, deletes nothing and opens no window. Run it on Linux:
//   dotnet LinuxTrashWords.dll <folder with KillerShot.dll> <picture folder>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly _app = null!;
    private static int _failed;

    // The start of the word GNOME, KDE and Nemo use, read from their own translations, and the Windows word where it differs.
    private static readonly Dictionary<string, (string Trash, string? Windows)> Words = new()
    {
        ["ar"] = ("المهملات", "محذوفات"),
        ["bn"] = ("আবর্জনা", "রিসাইকেল"),
        ["cs-CZ"] = ("koš", null),
        ["de-DE"] = ("Papierkorb", null),
        ["en-US"] = ("Trash", "Recycle Bin"),
        ["es"] = ("apelera", "reciclaje"),
        ["fa-IR"] = ("زباله\u200cدان", "سطل بازیافت"),
        ["fr-FR"] = ("orbeille", null),
        ["he-IL"] = ("אשפה", "סל"),
        ["hi-IN"] = ("रद्दी", "रीसायकल"),
        ["hu-HU"] = ("Kuk", "Lomtár"),
        ["id-ID"] = ("Tong Sampah", "Recycle Bin"),
        ["it-IT"] = ("estino", null),
        ["ja-JP"] = ("ゴミ箱", "ごみ箱"),
        ["kk-KZ"] = ("қоқыс шелегі", "жәшігі"),
        ["ko-KR"] = ("휴지통", null),
        ["nb-NO"] = ("apirkurv", null),
        ["nl-NL"] = ("rullenbak", null),
        ["pl-PL"] = ("Kosz", null),
        ["pt-BR"] = ("Lixeira", null),
        ["ru-RU"] = ("корзин", null),
        ["sl-SI"] = ("smeti", "koš"),
        ["sv-SE"] = ("apperskorg", null),
        ["th-TH"] = ("ถังขยะ", "ถังรีไซเคิล"),
        ["tr-TR"] = ("Çöp", "Geri Dönüşüm"),
        ["uk-UA"] = ("смітник", "кошик"),
        ["ur-PK"] = ("ردی", "سائیکل"),
        ["vi-VN"] = ("Thùng rác", null),
        ["zh-CN"] = ("回收站", null),
        ["zh-TW"] = ("垃圾桶", "資源回收筒"),
    };

    [STAThread]
    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), pictures = Directory.CreateDirectory(args[1]).FullName;
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        string work = Directory.CreateTempSubdirectory("kst-trash").FullName;
        _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null).GetMethod("UseFolder", All)!.Invoke(null, [work]);
        T("Services.CaptureLibrary").GetMethod("UseFolder", All)!.Invoke(null, [Path.Combine(work, "library")]);
        var type = T("App");
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(type).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)_app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null).GetProperty("Fonts", All)!.GetValue(null)!)
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        type.GetField("Args", All)!.SetValue(null, new[] { "--theme", "Dark" });
        // No desktop lifetime here, so the app's own start stops at its last step; the kit is loaded below.
        try { builder.SetupWithoutStarting(); }
        catch (InvalidOperationException) { }
        type.GetMethod("InitializeKit", All)!.Invoke(null, null);

        string picture = Path.Combine(work, "one.png");
        File.WriteAllBytes(picture, [1]);
        string sub = Directory.CreateDirectory(Path.Combine(work, "files", "sub")).Parent!.FullName;

        var window = (Window)T("Shell.MainWindow").GetConstructors(All).Single(c => c.GetParameters().Length == 1).Invoke([null]);
        window.Width = 1200;
        window.Height = 800;
        window.Show();
        Pump();
        object library = window.GetType().GetField("Library", All)!.GetValue(window)!;
        var files = (Control)Activator.CreateInstance(T("Files.FilesView"))!;
        // The app's own window class, which is what its dialogs take as an owner.
        var filesWindow = (Window)Activator.CreateInstance(window.GetType().BaseType!)!;
        (filesWindow.Width, filesWindow.Height, filesWindow.Content) = (900, 600, files);
        filesWindow.Show();
        Pump();

        var locales = T("Services.LocaleManager");
        var seen = new HashSet<string>();
        foreach (object locale in Enum.GetValues(locales.GetProperty("Current", All)!.PropertyType))
        {
            string code = locales.GetMethod("FileFor", All)!.Invoke(null, [locale]) as string ?? "en-US";
            if (!seen.Add(code)) continue;
            locales.GetMethod("Apply", All)!.Invoke(null, [locale]);
            Pump();
            Named(code, "a folder picture", Question(library, picture, code, "picture"));
            Named(code, "one with no trash to go to", Question(library, "/proc/version", code, "permanent"));
            Named(code, "a folder", FolderQuestion(files, filesWindow, sub, code));

            window.GetType().GetMethod("ToggleShortcutsOverlay", All, [])!.Invoke(window, null);
            Settle();
            string delete = locales.GetMethod("Loc", All)!.Invoke(null, ["Str_KS_DeleteCapture"]) + "";
            Named(code, "the F1 list", Texts(window).FirstOrDefault(t => t == delete) ?? "(not on the list)");
            if (code is "en-US" or "ar")
            {
                window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text == delete)?.BringIntoView();
                Settle();
                Picture(window, "f1-" + code);
            }
            window.GetType().GetMethod("ToggleShortcutsOverlay", All, [])!.Invoke(window, null);
            Settle();
        }
        if (Words.Keys.Except(seen).Concat(seen.Except(Words.Keys)).ToArray() is { Length: > 0 } odd) Say("every language is here, but not " + string.Join(", ", odd), false);
        if (!File.Exists(picture)) Say("nothing was deleted", false);
        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? $"PASS, {seen.Count} languages" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        string Question(object view, string path, string code, string name)
        {
            string text = "(not asked)";
            var ask = view.GetType().GetProperty("PresentConfirmation", All)!;
            var dialog = Expression.Parameter(ask.PropertyType.GetGenericArguments()[0]);
            Func<Window, bool> no = asked =>
            {
                asked.Show();
                Settle();
                text = Detail(asked);
                if (code is "en-US" or "ar" or "hu-HU") Picture(asked, name + "-" + code);
                asked.Close();
                return false;
            };
            ask.SetValue(view, Expression.Lambda(ask.PropertyType, Expression.Invoke(Expression.Constant(no), dialog), dialog).Compile());
            object id = T("Services.FolderCaptures").GetMethod("IdOf", All)!.Invoke(null, [path])!;
            var item = T("Services.CaptureItem").GetConstructors(All).First(c => c.GetParameters().Length > 5);
            object capture = item.Invoke([id, DateTime.Now, 1, 1, "file", Path.GetFileName(path), null, null, null, false, 0L]);
            view.GetType().GetMethod("Delete", All, [capture.GetType()])!.Invoke(view, [capture]);
            Pump();
            return text;
        }

        string FolderQuestion(Control view, Window owner, string path, string code)
        {
            string text = "(not asked)";
            var open = (Task)view.GetType().GetMethod("NavigateTo")!.Invoke(view, [path])!;
            Until(() => open.IsCompleted);
            var list = (ListBox)view.GetType().GetField("ResultsList", All)!.GetValue(view)!;
            Until(() => list.ItemCount > 0);
            list.SelectAll();
            DispatcherTimer.RunOnce(() =>
            {
                if (owner.OwnedWindows.FirstOrDefault() is not { } asked) return;
                text = Detail(asked);
                if (code is "en-US" or "ar" or "hu-HU") Picture(asked, "folder-" + code);
                asked.Close();
            }, TimeSpan.FromMilliseconds(500));
            var done = (Task)view.GetType().GetMethod("RecycleSelection")!.Invoke(view, null)!;
            Until(() => done.IsCompleted);
            return text;
        }
    }

    /// <summary>The whole message, heading and detail.</summary>
    private static string Detail(Window dialog) => string.Join(" ", new[] { "HeadingText", "DetailText" }
        .Select(n => ((TextBlock)dialog.GetType().GetField(n, All)!.GetValue(dialog)!).Text));

    private static void Named(string code, string where, string text)
    {
        var (trash, windows) = Words.GetValueOrDefault(code, ("?", null));
        bool ok = text.Contains(trash, StringComparison.OrdinalIgnoreCase)
            && (windows == null || !text.Contains(windows, StringComparison.OrdinalIgnoreCase));
        if (!ok) Say($"{code}, {where}: {text}", false);
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? t.Inlines?.Text ?? "").ToList();

    private static Type T(string name) => _app.GetType("KillerShot." + name, true)!;
    private static void Pump() { for (int i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs(); }
    private static void Settle()
    {
        var frame = new DispatcherFrame();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(300));
        Dispatcher.UIThread.PushFrame(frame);
    }

    private static void Until(Func<bool> seen)
    {
        for (int i = 0; i < 40 && !seen(); i++) Settle();
    }

    private static void Picture(TopLevel top, string path)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(40);
        Pump();
        using var frame = top.CaptureRenderedFrame();
        frame?.Save(Path.Combine(Environment.GetCommandLineArgs()[2], path + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
