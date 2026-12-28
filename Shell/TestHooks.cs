using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
#if !WINDOWS
using System.Windows.Media.Imaging;
#endif

namespace KillerShot.Shell
{
    /// <summary>Entry points for SelfTestUi. They drive the same methods the buttons and keys use.</summary>
    public partial class MainWindow
    {
        internal void TestRelocalize() => RelocalizeDynamicUi();

        internal void TestShowShortcuts(bool map)
        {
            if (ShortcutsOverlay.Visibility != Visibility.Visible) ToggleShortcutsOverlay();
            ApplyShortcutView(map, persist: false);
        }

        internal void TestShowAbout() => ShowAboutOverlay();

        /// <summary>The Scenes page from nothing: no scenes, then one from each layout, a source with
        /// its settings, and text with its own.</summary>
        internal async Task TestScenes(Func<string, Task> shot)
        {
            ShowScenes();
            await shot("demo-scenes-none");
            foreach (var (layout, name) in SceneLayoutNames) Studio.Set.Add(CreateScene(layout, Loc(name)));
            Studio.Edited();
            await shot("demo-scenes-empty");
            Studio.SwitchTo(Studio.Set.Scenes[0].Id);
            _scenesPage!.Select(Studio.Set.Current!.Sources[^1].Id);
            await shot("demo-scenes-webcam");
            Studio.SwitchTo(Studio.Set.Scenes[4].Id);
            _scenesPage.Select(Studio.Set.Current!.Sources[^1].Id);
            await shot("demo-scenes-text");
            // The page as it looks with the camera on. No camera is made.
            Studio.SwitchTo(Studio.Set.Scenes[0].Id);
            _scenesPage.Select(null);
            Camera.Pretend(Scenes.CameraState.On);
            await shot("demo-scenes-camera");
            Camera.Pretend(Scenes.CameraState.Off);
            await shot("demo-scenes-camera-off");
            await TestScenesRest();
            LeaveScenes();
        }

        /// <summary>With nothing going on, the page may not lay itself out over and over: that costs a processor for as long
        /// as it is open. Gives how often it did in two seconds.</summary>
        internal async Task<int> TestScenesRest()
        {
            var plate = _scenesPage!.Plate;
            for (int i = 0; i < 100 && !plate.Drawn; i++) await Task.Delay(100);
            await Task.Delay(1500);
            int laidOut = 0;
            void Count(object? sender, EventArgs e) => laidOut++;
            plate.LayoutUpdated += Count;
            await Task.Delay(2000);
            plate.LayoutUpdated -= Count;
            return laidOut <= 10 ? laidOut : throw new InvalidOperationException($"The Scenes page laid itself out {laidOut} times in two seconds of rest.");
        }

        /// <summary>Landing page scenes made of pictures and text, since a lab machine has no webcam:
        /// a walkthrough with a picture in the corner, two pictures side by side, a be right back card
        /// with the camera on, and a title over a blurred picture. Shows scene <paramref name="which"/>.</summary>
        internal void TestSceneShowcase(int which, IReadOnlyList<string> pictures, string icon)
        {
            if (!_scenesShown) ShowScenes();
            if (Studio.Set.Scenes.Count == 0)
            {
                Scenes.SceneSource Picture(int i, Scenes.SceneRect place, Scenes.SourceShape shape = Scenes.SourceShape.Rectangle, bool border = false) =>
                    new() { Kind = Scenes.SourceKind.Picture, Target = pictures[i % pictures.Count], Place = place, Shape = shape, Border = border };
                Scenes.SceneSource Line(string text, Scenes.SceneRect place, Scenes.TextFace face, bool plate = false) =>
                    new() { Kind = Scenes.SourceKind.Text, Text = text, Place = place, Face = face, Plate = plate };
                var blurred = Picture(2, Scenes.SceneRect.Full);
                blurred.Effects["Blur"] = 60;
                blurred.Effects["Brightness"] = -35;
                var logo = new Scenes.SceneSource { Kind = Scenes.SourceKind.Picture, Target = icon, Place = new(0.43, 0.14, 0.14, 0.25), Shape = Scenes.SourceShape.Circle, Fit = Scenes.SourceFit.Whole };
                Studio.Set.Add(new Scenes.Scene { Name = "Walkthrough", Sources =
                [
                    Picture(0, Scenes.SceneRect.Full),
                    Picture(1, new(0.70, 0.66, 0.27, 0.29), Scenes.SourceShape.Rounded, border: true),
                    Line("What's new in 2.0", new(0.03, 0.83, 0.42, 0.1), Scenes.TextFace.Headline, plate: true),
                ] });
                Studio.Set.Add(new Scenes.Scene { Name = "Side by side", Sources =
                [
                    Picture(3, new(0.02, 0.2, 0.47, 0.62), Scenes.SourceShape.Rounded, border: true),
                    Picture(4, new(0.51, 0.2, 0.47, 0.62), Scenes.SourceShape.Rounded, border: true),
                    Line("Before and after", new(0.1, 0.05, 0.8, 0.11), Scenes.TextFace.Headline),
                ] });
                Studio.Set.Add(new Scenes.Scene { Name = "Be right back", Sources =
                [
                    blurred, logo,
                    Line("Be right back", new(0.1, 0.44, 0.8, 0.16), Scenes.TextFace.Headline),
                    Line("Grabbing a coffee, back in five", new(0.1, 0.62, 0.8, 0.07), Scenes.TextFace.Plain),
                ] });
                Studio.Set.Add(new Scenes.Scene { Name = "Starting soon", Sources =
                [
                    Picture(5, Scenes.SceneRect.Full),
                    Line("Starting soon", new(0.05, 0.06, 0.5, 0.12), Scenes.TextFace.Headline, plate: true),
                ] });
                Studio.Edited();
            }
            var scene = Studio.Set.Scenes[which % Studio.Set.Scenes.Count];
            Studio.SwitchTo(scene.Id);
            Camera.Pretend(which % 4 == 2 ? Scenes.CameraState.On : Scenes.CameraState.Off);
            _scenesPage!.Select((which % 4) switch
            {
                0 => scene.Sources[1].Id,
                3 => scene.Sources[^1].Id,
                _ => null,
            });
        }

        internal void TestShowCaptureSettings() => ShowCaptureSettings();

#if !WINDOWS
        /// <summary>Self-test shots: the window content. Linux draws the main window only; an open
        /// settings window is a window of its own there and gets its own shot.</summary>
        internal BitmapSource TestRenderScene()
        {
            UpdateLayout();
            var root = (Avalonia.Controls.Control)Content!;
            var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(
                Math.Max(1, (int)Math.Ceiling(root.Bounds.Width)), Math.Max(1, (int)Math.Ceiling(root.Bounds.Height))));
            bitmap.Render(root);
            return bitmap;
        }
#else
        /// <summary>Self-test shots: the window content, with an open settings window drawn over it
        /// where it sits on screen (centered when it has no position yet).</summary>
        internal System.Windows.Media.Imaging.RenderTargetBitmap TestRenderScene()
        {
            UpdateLayout();
            var root = (FrameworkElement)Content;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            System.Windows.Media.Imaging.RenderTargetBitmap Render(System.Windows.Media.Visual visual, double width, double height)
            {
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(width * dpi.DpiScaleX), (int)Math.Ceiling(height * dpi.DpiScaleY),
                    96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(visual);
                return bitmap;
            }
            var main = Render(root, root.ActualWidth, root.ActualHeight);
            if (LentCards.Select(l => l.Window).FirstOrDefault(w => w is { IsVisible: true, ActualWidth: > 0 }) is not { } settings) return main;
            settings.UpdateLayout();
            // The settings window's content, card margin (shadow halo) included.
            var card = Render((System.Windows.Media.Visual)settings.Content, settings.ActualWidth, settings.ActualHeight);
            double x = double.IsNaN(settings.Left) || double.IsNaN(Left) ? (root.ActualWidth - settings.ActualWidth) / 2 : settings.Left - Left;
            double y = double.IsNaN(settings.Top) || double.IsNaN(Top) ? (root.ActualHeight - settings.ActualHeight) / 2 : settings.Top - Top;
            var scene = new System.Windows.Media.DrawingVisual();
            using (var dc = scene.RenderOpen())
            {
                dc.DrawImage(main, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawImage(card, new Rect(x, y, settings.ActualWidth, settings.ActualHeight));
            }
            return Render(scene, root.ActualWidth, root.ActualHeight);
        }
#endif

        /// <summary>Clicks the shortcut recorder for <paramref name="action"/>.</summary>
        internal bool TestStartRecording(Capture.ShortcutAction action)
        {
            Button? Find() => ShortcutRows.Children.OfType<Button>()
                .Concat(VideoShortcutRows.Children.OfType<Button>())
                .FirstOrDefault(button => button.Tag is Capture.ShortcutAction tagged && tagged == action);
            if (Find() == null) BuildShortcutRows();
            var recorder = Find();
            if (recorder == null) return false;
            StartRecording(recorder, action);
            return true;
        }

        internal void TestRecorderKey(Key key, ModifierKeys modifiers) => RecorderKey(key, modifiers);

        internal bool TestIsRecording => _recording != null;

        internal void TestHideToTray() => HideToTray();

        internal void TestDeactivate() => OnDeactivated(EventArgs.Empty);

        internal void TestShowVideoSettings() => ShowVideoSettings();

        internal void TestCloseOverlays()
        {
            foreach (var o in new UIElement[] { ShortcutsOverlay, AboutOverlay })
            {
                o.BeginAnimation(OpacityProperty, null);
                o.Visibility = Visibility.Collapsed;
            }
            CloseCaptureSettings();
            CloseVideoSettings();
            ClassicFrameChrome.Opacity = 1;
        }

        internal LibraryView TestLibrary => Library;

        internal void TestToggleLibrary() => ToggleLibrary();

        internal void TestOpenLibraryCapture(Services.CaptureItem item) => App.Instance.OpenLibraryCapture(item);

        internal void TestToolbarStyle(int number) => PickToolbarStyle(number);

        internal void TestToolbarLayout(ToolbarLayout? layout) => SetToolbarLayout(layout ?? DefaultToolbarLayout);

        /// <summary>Customize toolbar as its menu row opens it.</summary>
        internal void TestOpenCustomizeToolbar() => OpenCustomizeToolbar();

        /// <summary>Customize toolbar, shown off screen without the modal loop, for a render.</summary>
        internal Window TestCustomizeToolbarDialog()
        {
            var dialog = new Controls.CustomizeToolbarDialog(_toolbarUnits, _toolbarLayout, DefaultToolbarLayout,
                id => ToolbarUnitIcon(id), Loc)
            { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            dialog.Show();
            return dialog;
        }

        internal void TestSetLabels(bool under)
        {
            _labelMode = under ? LabelMode.Under : LabelMode.None;
            ApplyToolbarStyle();
        }
    }
}
