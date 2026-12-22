using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Controls;
using KillerShot.Editor;
using KillerShot.Features.About;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>--selftest-update: what About and the first start after an update do with every way an update can end. The
/// release and the new version's copy are stand-ins; the kit's tests/Updater covers the swap itself.</summary>
internal static class SelfTestUpdate
{
    private const string Tag = "v99.0.0", Offered = "Update available: v99.0.0";

    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] != "--selftest-update") return false;
        _ = RunAsync(Path.GetFullPath(args[1]));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        int failures = 0;
        var report = new List<string>();
        string? running = null;
        NewVersion? leaving = null;
        void Save()
        {
            if (Directory.Exists(folder)) File.WriteAllLines(Path.Combine(folder, "update-report.txt"), report);
        }
        async Task Try(string name, Func<Task> test)
        {
            running = name;
            try { await test(); report.Add("PASS " + name); }
            catch (Exception error) { failures++; report.Add($"FAIL {name}: {error.Message}"); }
            running = null;
            Save();
        }
        // An update that goes ahead really closes KillerShot, so the test it happens in is settled here.
        Application.Current.Exit += (_, exit) =>
        {
            if (running != null)
            {
                bool meant = leaving is { Stopped: false } && App.Instance.IsExiting;
                if (!meant) failures++;
                report.Add(meant ? "PASS " + running : $"FAIL {running}: KillerShot closed.");
            }
            Save();
            exit.ApplicationExitCode = Environment.ExitCode = failures;
        };
        try
        {
            if (Directory.Exists(folder)) throw new InvalidOperationException("Use a new update test folder.");
            Directory.CreateDirectory(folder);
            Settings.UseFolder(Path.Combine(folder, "settings"));
            SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(folder, "native"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            FolderCaptures.UseFolder(Path.Combine(folder, "Screenshots"));
            FolderCaptures.Enabled = false;
            App.InitializeKit();
            App.CloseToTray = true;
            // The editor asks GitHub once per start. That turn is kept for the startup test below.
            ThemeManager.SetSetting(AboutController.StartupCheckSetting, "0");
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException("Synthetic album did not open.");
            var image = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat((byte)255, 64).ToArray(), 16);
            image.Freeze();
            App.Instance.SetDocument(new EditorDocument(image));
            App.Instance.ShowEditor();
            await Task.Delay(200);

            await Try("this build finishes its own updates", () =>
            {
                Check(UpdateService.Target() is { FinishesItself: true, Unsupported: false }, "The update still goes through PowerShell.");
                return Task.CompletedTask;
            });
            await Try("a failed check says so on the card", async () =>
            {
                var card = new Card(new Release { Check = () => throw new IOException("offline") });
                await Until(() => card.Text == "Couldn't check for updates" && card.Visible && !card.Enabled, card);
            });
            await Try("a failed check leaves an update found earlier on offer", async () =>
            {
                var release = new Release();
                var card = new Card(release);
                await Until(() => card.Text == Offered && card.Enabled, card);
                release.Check = () => throw new IOException("offline");
                card.About.Show();
                await Task.Delay(300);
                Check(card.Text == Offered && card.Visible && card.Enabled, card.ToString());
            });
            await Try("a failed check at startup says nothing", async () =>
            {
                bool asked = false;
                var release = new Release { Check = () => null };
                var card = new Card(release);
                await Task.Delay(300);
                release.Check = () => { asked = true; throw new IOException("offline"); };
                using var person = new Person(folder, "startup");
                ThemeManager.SetSetting(AboutController.StartupCheckSetting, "1");
                card.About.CheckOnStartup();
                await Task.Delay(500);
                Check(asked && !card.Visible && person.Seen.Count == 0, $"asked={asked}, {card}, {person}");
            });
            await Try("a refused download says so and keeps the offer", async () =>
            {
                var card = new Card(new Release { Download = () => throw new UpdateVerificationException("bad checksum") });
                await Until(() => card.Enabled, card);
                using var person = new Person(folder, "refused", true, true);
                card.About.Update();
                await person.Answered();
                Check(person.Seen[1].Contains("could not be verified and was discarded"), person.ToString());
                Check(card.Text == Offered && card.Enabled, card.ToString());
            });
            await Try("an update that can't start says why, and offers the release page", async () =>
            {
                var card = new Card(new Release { Swap = () => throw new UpdateCopyException(5) });
                await Until(() => card.Enabled, card);
                using var person = new Person(folder, "cannot-start", true, false);
                card.About.Update();
                await person.Answered();
                Check(person.Seen[1].Contains("The new version stopped with exit code 5."), person.ToString());
                await Until(() => card.Text == Offered && card.Enabled, card);
            });
            await Try("an administrator's step that fails isn't explained with an unrelated Windows message", async () =>
            {
                var card = new Card(new Release { Swap = () => throw TrustedUpdate.FailureFor(1) });
                await Until(() => card.Enabled, card);
                using var person = new Person(folder, "step-failed", true, false);
                card.About.Update();
                await person.Answered();
                Check(person.Seen[1].Contains("exit code 1.") && !person.Seen[1].Contains("Incorrect function"), person.ToString());
            });
            await Try("the Print Screen helper's permission prompt never comes from a tampered environment", () =>
            {
                Check(UpdateComputer.CompanionStart(Environment.ProcessPath!, elevated: false).Verb == "runas", "There is no permission prompt.");
                Environment.SetEnvironmentVariable("COR_ENABLE_PROFILING", "0");
                try { UpdateComputer.CompanionStart(Environment.ProcessPath!, elevated: false); }
                catch (System.Security.SecurityException error) when (error.Message.Contains("COR_ENABLE_PROFILING")) { return Task.CompletedTask; }
                finally { Environment.SetEnvironmentVariable("COR_ENABLE_PROFILING", null); }
                throw new InvalidOperationException("The prompt would have been shown.");
            });
            await Try("a declined permission prompt stays quiet", async () =>
            {
                var card = new Card(new Release { Swap = () => throw TrustedUpdate.FailureFor(1223) });
                await Until(() => card.Enabled, card);
                using var person = new Person(folder, "declined", true);
                card.About.Update();
                await person.Answered();
                await Until(() => card.Text == Offered && card.Enabled, card);
                await Task.Delay(300);
                Check(person.Seen.Count == 1, person.ToString());
            });
            await Try("Cancel at the last question calls the update off and offers it again", async () =>
            {
                using var copy = new NewVersion(folder, "canceled");
                var card = new Card(new Release { Swap = () => { copy.WaitForApp(); Draw(); } });
                await Until(() => card.Enabled, card);
                using var person = new Person(folder, "canceled", true, false);
                card.About.Update();
                await person.Answered();
                await Until(() => card.Text == Offered && card.Enabled, card);
                Check(!App.Instance.IsExiting && App.Instance.Document!.Dirty, "KillerShot closed, or the edit is gone.");
                Check(copy.Stopped && Directory.GetFiles(copy.Folder).Length == 0, "The new version's copy is still there.");
            });
            await Try("an answer that comes after the new version stopped waiting keeps KillerShot open", async () =>
            {
                App.Instance.Document!.MarkSaved();
                using var copy = new NewVersion(folder, "late");
                var card = new Card(new Release { Swap = () => { copy.WaitForApp(); Draw(); } });
                await Until(() => card.Enabled, card);
                using var person = new Person(folder, "late", true, null) { BeforeAnswer = question => { if (question == 1) copy.GiveUp(); } };
                card.About.Update();
                await person.Answered();
                await Until(() => card.Text == Offered && card.Enabled, card);
                Check(!App.Instance.IsExiting, "KillerShot closed for an update that nobody finishes.");
            });
            await Try("the dialogs after an update tell what happened", async () =>
            {
                string file = Path.Combine(folder, "report.txt");
                File.WriteAllText(file, "synthetic report");
                string Loc(string key) => App.Current.TryFindResource(key) as string ?? key;
                foreach (var (name, outcome, heading, detail, buttons) in new[]
                {
                    ("failed", new UpdateOutcome(false, "99.0.0", file), "The update to v99.0.0 didn't go through", $"You're still on v{AppInfo.Version}.", "Close|Open report|Download page"),
                    ("failed-unknown", new UpdateOutcome(false, null, null), $"You're still on v{AppInfo.Version}.", "", "Close|Download page"),
                    ("step-left", new UpdateOutcome(true, null, file), $"v{AppInfo.Version} is installed, but one last step didn't finish", "", "Close|Open report"),
                })
                {
                    var dialog = UpdateResult.Dialog(outcome, Loc);
                    dialog.Owner = App.Instance.EditorWindow;
                    dialog.Show();
                    await Task.Delay(400);
                    SelfTestReleaseSafety.Render(dialog, Path.Combine(folder, "result-" + name + ".png"));
                    string shown = string.Join("|", ((Panel)dialog.FindName("ButtonRow")).Children.OfType<Button>().Where(b => b.IsVisible).Select(b => b.Content));
                    string said = Text(dialog, "HeadingText") + "\n" + Text(dialog, "DetailText");
                    dialog.Close();
                    Check(said == heading + "\n" + detail && shown == buttons, $"{name}: {said} [{shown}]");
                }
            });
            await Try("the old version finds out why it was reopened, and clears up", async () =>
            {
                string own = AppContext.BaseDirectory, id = Guid.NewGuid().ToString("N");
                using (var status = new UpdateStatus(UpdateFiles.Status(own, id)))
                {
                    File.WriteAllText(UpdateFiles.Report(own, id), "synthetic report");
                    status.Write(UpdateStatus.HasReport);
                    status.Write(UpdateStatus.Kept);
                }
                try
                {
                    var outcome = UpdateResult.Take(["--update-failed", id]);
                    Check(outcome is { Updated: false } && outcome.Report == UpdateFiles.Report(own, id), "Nothing was read.");
                    Check(UpdateResult.Take([]) == null, "An ordinary start has something to tell.");
                    for (int i = 0; i < 50 && File.Exists(UpdateFiles.Status(own, id)); i++) await Task.Delay(100);
                    Check(!File.Exists(UpdateFiles.Status(own, id)), "The finished update's status file is still there.");
                }
                finally { File.Delete(UpdateFiles.Status(own, id)); File.Delete(UpdateFiles.Report(own, id)); }
            });
            await Try("the update switches answer at once and refuse anything malformed", async () =>
            {
                foreach (string arguments in new[] { "/finish-update", "/finish-update machine 1 2 99.0.0 00 ..\\x", "/reopen-after-update nonsense" })
                {
                    using var started = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = false })!;
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    try { await started.WaitForExitAsync(limit.Token); }
                    catch (OperationCanceledException) { started.Kill(); throw new TimeoutException($"\"{arguments}\" opened KillerShot."); }
                    Check(started.ExitCode == 1625, $"\"{arguments}\" ended with {started.ExitCode}.");
                }
            });
            await Try("a finished answer closes KillerShot for the update", async () =>
            {
                App.Instance.Document!.MarkSaved();
                using var copy = new NewVersion(folder, "goes");
                var card = new Card(new Release { Swap = copy.WaitForApp });
                await Until(() => card.Enabled, card);
                using var person = new Person(folder, "goes", true);
                leaving = copy;
                card.About.Update();
                await Task.Delay(5000);
                leaving = null;
                throw new TimeoutException("KillerShot stayed open.");
            });
        }
        catch (Exception error) { failures++; report.Add(error.ToString()); }
        finally
        {
            App.Instance.Document?.MarkSaved();
            CaptureLibrary.Close();
            Application.Current.Shutdown(failures);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task Until(Func<bool> condition, Card card)
    {
        for (int i = 0; i < 100; i++)
        {
            if (condition()) return;
            await Task.Delay(50);
        }
        throw new TimeoutException("The card shows " + card);
    }

    private static string Text(ConfirmDialog dialog, string part) => ((TextBlock)dialog.FindName(part)).Text;

    /// <summary>An edit made while the update got ready, so KillerShot asks once more before it closes.</summary>
    private static void Draw() => App.Current.Dispatcher.Invoke(() =>
        App.Instance.Document!.Add(new ShapeAnnotation(ShapeKind.Rectangle, new Point(0, 0), new Point(1, 1), Colors.Red, 1)));

    /// <summary>A release that is newer than this build.</summary>
    private sealed class Release : IAboutUpdateOperations
    {
        internal Func<string?> Check { get; set; } = () => Tag;
        internal Func<string> Download { get; set; } = () => Path.GetTempFileName();
        internal Action Swap { get; set; } = () => { };
        public async Task<string?> CheckAsync(Version? current) { await Task.Yield(); return Check(); }
        public async Task<string> DownloadAsync(string tag) { await Task.Yield(); return Download(); }
        public void StartSwap(string path, string version) => Swap();
    }

    /// <summary>The About card's update button, on the real controller.</summary>
    private sealed class Card : IAboutHost
    {
        internal AboutController About { get; }
        internal string Text { get; private set; } = "";
        internal bool Visible { get; private set; }
        internal bool Enabled { get; private set; }

        internal Card(IAboutUpdateOperations release)
        {
            About = new AboutController(this, release);
            About.Show();
        }

        public override string ToString() => $"\"{Text}\", visible={Visible}, enabled={Enabled}";
        public Window Window => App.Instance.EditorWindow!;
        public string Loc(string key) => App.Current.TryFindResource(key) as string ?? key;
        public void SetStatus(string text) { }
        public string Version { set { } }
        public string ReleaseDate { set { } }
        public string Publisher { set { } }
        public string Alias { set { } }
        public bool AliasVisible { set { } }
        public string Thumbprint { set { } }
        public string Sha256 { set { } }
        string IAboutHost.UpdateText { set => Text = value; }
        bool IAboutHost.UpdateVisible { set => Visible = value; }
        bool IAboutHost.UpdateEnabled { set => Enabled = value; }
        public bool StartupUpdateCheck { set { } }
        public void ShowCard() { }
    }

    /// <summary>Answers each dialog that comes up: true for the main button, false for Cancel, null for the extra one.</summary>
    private sealed class Person : IDisposable
    {
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(150) };
        private readonly int _answers;
        private ConfirmDialog? _last;
        internal List<string> Seen { get; } = [];
        internal Action<int>? BeforeAnswer { get; init; }

        internal Person(string folder, string name, params bool?[] answers)
        {
            _answers = answers.Length;
            _timer.Tick += (_, _) =>
            {
                var dialog = Application.Current.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible && w != _last);
                if (dialog == null) return;
                _last = dialog;
                int question = Seen.Count;
                Seen.Add(Text(dialog, "HeadingText") + "\n" + Text(dialog, "DetailText"));
                SelfTestReleaseSafety.Render(dialog, Path.Combine(folder, $"{name}-{question + 1}.png"));
                BeforeAnswer?.Invoke(question);
                bool? answer = question < answers.Length ? answers[question] : false;
                var row = (Panel)dialog.FindName("ButtonRow");
                var button = answer is bool accept ? (Button)dialog.FindName(accept ? "OkButton" : "CancelButton")
                    : row.Children.OfType<Button>().Last(b => b.Name is not ("OkButton" or "CancelButton"));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            _timer.Start();
        }

        internal async Task Answered()
        {
            for (int i = 0; i < 100 && Seen.Count < _answers; i++) await Task.Delay(50);
            Check(Seen.Count == _answers, $"{_answers} questions were expected, not: {this}");
        }

        public override string ToString() => $"{Seen.Count} questions: " + string.Join(" / ", Seen);
        public void Dispose() => _timer.Stop();
    }

    /// <summary>The new version's copy, which writes a real status file but is no process, on a clock of its own.</summary>
    private sealed class NewVersion : IUpdateLauncher, IUpdateChild
    {
        private readonly string _installed, _id = Guid.NewGuid().ToString("N");
        private UpdateStatus? _status;
        private TimeSpan _late;
        private volatile bool _exited;

        internal NewVersion(string folder, string name)
        {
            Folder = Path.Combine(folder, "copy-" + name);
            Directory.CreateDirectory(Folder);
            _installed = Path.Combine(Folder, "KillerShot.exe");
        }

        internal string Folder { get; }
        internal bool Stopped => _exited;

        /// <summary>What SelfUpdate.Start leaves behind: a copy that is ready, and an app that knows about it.</summary>
        internal void WaitForApp()
        {
            string exe = UpdateFiles.Exe(Folder, _id);
            File.WriteAllText(exe, "synthetic new version");
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exe)));
            var (app, start) = UpdateProcess.Current();
            typeof(SelfUpdate).GetProperty("Pending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .SetValue(null, UpdateHandoff.Start(_installed, _id, UpdateKind.User, app, start, "99.0.0", hash, this));
        }

        /// <summary>The app was still open after a minute.</summary>
        internal void GiveUp()
        {
            _late = TimeSpan.FromMinutes(1);
            _status!.Write(UpdateStatus.LeftOpen);
            Kill();
        }

        public IUpdateChild Start(string exe, string arguments, bool asDesktopUser)
        {
            _status = new UpdateStatus(UpdateFiles.Status(Folder, _id));
            _status.Write(UpdateStatus.Ready);
            return this;
        }

        public TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64) + _late;
        public void Sleep(TimeSpan time) => Thread.Sleep(time);
        public bool HasExited => _exited;
        public int ExitCode => 1;
        public void Kill() { _status?.Dispose(); _exited = true; }
        public void Dispose() { }
    }
}
