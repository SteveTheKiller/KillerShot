using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Windows ends KillerShot when it signs out or shuts down, and no window can stop that by itself. So the app has to say that
// there is unsaved work, and only then: an app that always says so holds up every shutdown. What happens next, the window and
// the question, is in the release safety self-test, which needs a screen.
internal static class SignOut
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static int _failed;

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS: " : "FAIL: ") + what);
        if (!ok) _failed++;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string dll = Path.GetFullPath(args[0]), folder = Path.GetDirectoryName(dll)!;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll") is var path && File.Exists(path) ? Assembly.LoadFrom(path) : null;
        var app = Assembly.LoadFrom(dll);
        Type T(string name) => app.GetType("KillerShot." + name) ?? throw new InvalidOperationException(name + " is gone.");
        string own = Directory.CreateDirectory(args[1]).FullName;
        app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", Any) != null).GetMethod("UseFolder", Any)!.Invoke(null, [own]);
        T("Services.CaptureLibrary").GetMethod("UseFolder", Any)!.Invoke(null, [Path.Combine(own, "library")]);
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, app);
        // Its state only: nothing calls Run or turns the message loop, so there is no startup, no tray and no window.
        object running = Activator.CreateInstance(T("App"))!;

        Say("KillerShot answers Windows when it signs out",
            T("App").GetMethod("OnSessionEnding", Any | BindingFlags.DeclaredOnly) != null);
        var asks = T("App").GetMethod("HasUnsavedWork", Any);
        bool Holds() => asks != null && (bool)asks.Invoke(running, null)!;

        var image = BitmapSource.Create(8, 8, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat((byte)255, 256).ToArray(), 32);
        image.Freeze();
        object document = Activator.CreateInstance(T("Editor.EditorDocument"), Any, null, [image, null, null], null)!;
        void Show(object? what) => T("App").GetProperty("Document", Any)!.SetValue(running, what);

        Say("with nothing open Windows may go on", asks != null && !Holds());
        Show(document);
        document.GetType().GetProperty("FilePath", Any)!.SetValue(document, Path.Combine(own, "opened.png"));
        Say("with an unchanged picture too", asks != null && !Holds());
        document.GetType().GetMethod("Crop", Any)!.Invoke(document, [new Int32Rect(0, 0, 4, 4)]);
        Say("an edit nobody saved holds it", Holds());
        document.GetType().GetMethod("MarkSaved", Any)!.Invoke(document, null);
        Say("and once it is saved Windows may go on", asks != null && !Holds());

        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        return _failed;
    }
}
