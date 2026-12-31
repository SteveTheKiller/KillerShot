using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShot.Capture;
using CaptureMode = KillerShot.Capture.CaptureMode;
using Shortcut = KillerShot.Services.Shortcut;
using KillerShot.Controls;
using KillerShot.Editor;
using KillerShot.Services;

// The editor half of MainWindow: the document, the toolbar actions, the tools, color and width,
// zoom, recent captures and the footer readout.
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private static readonly (string Key, Color Color)[] Palette =
        [
            ("Str_Color_Red",    Color.FromRgb(0xE5, 0x39, 0x35)),
            ("Str_Color_Orange", Color.FromRgb(0xFB, 0x8C, 0x00)),
            ("Str_Color_Yellow", Color.FromRgb(0xFD, 0xD8, 0x35)),
            ("Str_Color_Green",  Color.FromRgb(0x43, 0xA0, 0x47)),
            ("Str_Color_Teal",   Color.FromRgb(0x2E, 0xC4, 0xB6)),
            ("Str_Color_Blue",   Color.FromRgb(0x1E, 0x88, 0xE5)),
            ("Str_Color_Purple", Color.FromRgb(0x8E, 0x24, 0xAA)),
            ("Str_Color_Black",  Color.FromRgb(0x00, 0x00, 0x00)),
            ("Str_Color_White",  Color.FromRgb(0xFF, 0xFF, 0xFF)),
        ];

        private static readonly double[] StrokeWidths = [2, 4, 6, 10, 16];
        private static readonly double[] TextSizes = [14, 18, 24, 32, 48, 72];
        private static readonly double[] ZoomSteps = [0.1, 0.25, 0.33, 0.5, 0.67, 0.75, 1, 1.5, 2, 3, 4, 6, 8, 12, 16];

        private EditorDocument? _doc;
        private bool _fitMode = true;

        private void InitEditor()
        {
            InitEditorContextMenu();
            if (int.TryParse(Settings.Get("ColorIndex"), out int ci) && ci >= 0 && ci < Palette.Length) Editor.Color = Palette[ci].Color;
            if (Settings.Get("AnnotationColor") is { } savedColor)
            {
                try { Editor.Color = (Color)ColorConverter.ConvertFromString(savedColor); }
                catch (FormatException) { }
            }
            if (double.TryParse(Settings.Get("StrokeWidth"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sw)) Editor.StrokeWidth = sw;
            if (double.TryParse(Settings.Get("TextSize"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ts)) Editor.TextSize = ts;
            if (Enum.TryParse<ToolKind>(Settings.Get("Tool"), out var tool) && tool != ToolKind.Crop) Editor.SetTool(tool);
            Editor.Filled = Settings.GetBool("FillShapes", false);

            Editor.ViewChanged += RefreshFooter;
            Editor.Status += text => StatusText.Text = text;
            App.Instance.DocumentChanged += OnAppDocumentChanged;
            Closed += (_, _) => App.Instance.DocumentChanged -= OnAppDocumentChanged;
            Closed += (_, _) =>
            {
                _recognitionClosed = true;
                SyncRecognitionState();
                if (_doc != null) _doc.Changed -= RefreshDocumentUi;
            };

            Editor.MouseMove += (_, _) => RefreshFooter();
            Editor.MouseLeave += (_, _) => RefreshFooter();
            EditorScroll.ScrollChanged += (_, _) => RefreshFooter();

            BuildCaptureMenu();
            if (App.Instance.Video is { } video)
            {
                void OnVideoState() => Dispatcher.BeginInvoke(RefreshRecordButton);
                video.StateChanged += OnVideoState;
                Closed += (_, _) => video.StateChanged -= OnVideoState;
            }
            BindDocument(App.Instance.Document);
            HighlightActiveTool();
            BuildCaptureMenu();
            // What is on looks different where a theme cuts nothing.
            // And the buttons that show a choice are drawn anew there.
            void Dress() { ApplyToolbarStyle(); RefreshRecordButton(); }
            ThemeManager.ThemeChanged += Dress;
            Closed += (_, _) => ThemeManager.ThemeChanged -= Dress;
        }

        private void OnAppDocumentChanged()
        {
            BindDocument(App.Instance.Document);
            _fitMode = true;
            ZoomToFit();
        }

        private void BindDocument(EditorDocument? doc)
        {
            if (_doc != null) _doc.Changed -= RefreshDocumentUi;
            // A new image comes to the front; the library steps back.
            bool changed = !ReferenceEquals(doc, _doc);
            if (changed) _libraryShown = _scenesShown = false;
            _doc = doc;
            Editor.Document = doc;
            if (_doc != null) _doc.Changed += RefreshDocumentUi;
            RefreshDocumentUi();
            if (changed && doc?.Recovery == AlbumRecovery.Flattened) StatusText.Text = Loc("Str_Marks_Recovery");
            if (changed && doc is { ScanForRedaction: true })
            {
                doc.ScanForRedaction = false;
                ScanNewCapture(doc);
            }
            if (changed) _strip?.Follow(App.Instance.CurrentItem, doc?.FilePath);
        }

        private void DetachDocument()
        {
            Editor.CommitText();
            if (_doc != null) _doc.Changed -= RefreshDocumentUi;
            _doc = null;
            Editor.Document = null;
            SyncRecognitionState();
        }

        /// <summary>Title, enabled states, empty state and footer after any document change.</summary>
        private void RefreshDocumentUi()
        {
            SyncRecognitionState();
            SyncReview();
            SyncLibraryVisibility();
            HighlightActiveTool();

            string name = _doc?.FilePath is string p ? System.IO.Path.GetFileName(p) : "";
            RefreshDocumentQr();
            TitleFileLabel.Text = PlainTitleFileLabel.Text = name + (_doc?.Dirty == true && name.Length > 0 ? " *" : "");
            SyncTitleFile();
            Title = name.Length > 0 ? name + " - KillerShot" : "KillerShot";
            RefreshFooter();
        }

        private void RefreshFooter()
        {
            if (_scenesShown)
            {
                ImageInfoText.Text = Camera.State switch
                {
                    Scenes.CameraState.Starting => Loc("Str_Scene_CameraStarting"),
                    Scenes.CameraState.On => Loc("Str_Scene_CameraOn"),
                    _ => "",
                };
                return;
            }
            if (_doc == null) { ImageInfoText.Text = ""; return; }
            // The zoom shows on the footer's zoom button (FooterView.cs).
            string zoom = NumberText.Percent((int)Math.Round(Editor.Zoom * 100));
            if (!Equals(ZoomLevelBtn.Content, zoom)) ZoomLevelBtn.Content = zoom;
            string text = NumberText.Picture(_doc.PixelWidth, _doc.PixelHeight, Editor.PixelUnderMouse() is Point p ? ((int)Math.Round(p.X), (int)Math.Round(p.Y)) : null);
            if (ImageInfoText.Text != text) ImageInfoText.Text = text;
        }

        // ---- tools ----

        private Button ToolButton(ToolKind t) => t switch
        {
            ToolKind.Select => ToolSelectBtn,
            ToolKind.Pen => ToolPenBtn,
            ToolKind.Highlighter => ToolHighlighterBtn,
            ToolKind.Arrow => ToolArrowBtn,
            ToolKind.Line => ToolLineBtn,
            ToolKind.Rectangle => ToolRectangleBtn,
            ToolKind.Ellipse => ToolEllipseBtn,
            ToolKind.Text => ToolTextBtn,
            ToolKind.Step => ToolStepBtn,
            ToolKind.Callout => ToolCalloutBtn,
            ToolKind.Redact => ToolRedactBtn,
            _ => ToolCropBtn,
        };

        /// <summary>The tool a toolbar button picks, or null for any other button.</summary>
        private ToolKind? ToolOf(Button button)
        {
            foreach (ToolKind tool in Enum.GetValues<ToolKind>())
                if (ReferenceEquals(ToolButton(tool), button)) return tool;
            return null;
        }

        private void SelectTool(ToolKind tool)
        {
            if (_doc == null) return;
            Editor.SetTool(tool);
            if (tool != ToolKind.Crop) Settings.Set("Tool", tool.ToString());
            HighlightActiveTool();
            StatusText.Text = tool == ToolKind.Crop ? Loc("Str_Status_CropHint") : Loc(ToolLabelKey(tool));
            Editor.Focus();
        }

        private static string ToolLabelKey(ToolKind t) => "Str_Tool_" + t;

        /// <summary>A toolbar button that is on is a cut piece in the selection's color (ToolbarButton in Controls.xaml). 98SE and
        /// a contrast theme cut nothing, and there its icon and words take the accent.</summary>
        private void ShowOn(Button button, bool on)
        {
            bool cut = TryFindResource("CutPaper") is true;
            button.Tag = on && cut ? "on" : null;
            if (on && !cut) button.SetResourceReference(ForegroundProperty, "SelectionAccent"); else button.ClearValue(ForegroundProperty);
        }

        private void HighlightActiveTool()
        {
            foreach (ToolKind t in Enum.GetValues<ToolKind>()) ShowOn(ToolButton(t), t == Editor.Tool && _doc != null);
            // The width button shows the text size while the text tool is active, and the step's number is in its button's color.
            RefreshWidthButton();
            RefreshFillButton();
            ToolStepBtn.Content = BuildToolbarContent(_iconSize, _labelMode, 0, Loc(ToolLabelKey(ToolKind.Step)), DrawnIcon(ToolStepBtn));
            // The active tool stays on the bar however narrow the window is.
            QueueToolbarReflow();
        }

        /// <summary>The Record button reads Stop, and is on, while a recording runs.</summary>
        private void RefreshRecordButton()
        {
            bool on = App.Instance.Video?.IsRecording == true;
            RecordBtn.Content = BuildToolbarContent(_iconSize, _labelMode, on ? 0xE71A : 0xE7C8, Loc(on ? "Str_Rec_Stop" : "Str_Btn_Record"), DrawnIcon(RecordBtn));
            ShowOn(RecordBtn, on);
            QueueToolbarReflow();
        }

        private void RefreshFillButton()
        {
            FillBtn.Content = BuildToolbarContent(_iconSize, _labelMode, 0, Loc("Str_Btn_Fill"), DrawnIcon(FillBtn));
            ShowOn(FillBtn, Editor.Filled && _doc != null);
        }

        /// <summary>F: new rectangles and ellipses are filled, or outlines again.</summary>
        private void ToggleFill()
        {
            if (_doc == null) return;
            Editor.Filled = !Editor.Filled;
            Settings.SetBool("FillShapes", Editor.Filled);
            RefreshFillButton();
            StatusText.Text = Loc(Editor.Filled ? "Str_Status_FillOn" : "Str_Status_FillOff");
        }

        private void FillBtn_Click(object sender, RoutedEventArgs e) => ToggleFill();

        private void RefreshWidthButton() =>
            WidthBtn.Content = BuildToolbarContent(_iconSize, _labelMode, 0, Loc("Str_Btn_Width"), DrawnIcon(WidthBtn));

        private void Tool_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && ToolOf(button) is { } tool) SelectTool(tool);
        }

        /// <summary>Single-key shortcut shown in a tool's tooltip, and the Ctrl shortcuts of the
        /// file and edit buttons. One place, so a tooltip cannot disagree with the key handler.</summary>
        private string? ShortcutFor(Button b)
        {
            if (b == BackBtn) return "Alt+Left";
            if (b == CaptureBtn) return "Ctrl+N";
            if (b == RecordBtn) return "Ctrl+R";
            if (b == OpenBtn) return "Ctrl+O";
            if (b == SaveBtn) return "Ctrl+S";
            if (b == SaveAsBtn) return "Ctrl+Shift+S";
            if (b == CopyBtn) return "Ctrl+C";
            if (b == CopyTextBtn) return "Ctrl+Shift+C";
            if (b == PrintBtn) return "Ctrl+P";
            if (b == UndoBtn) return "Ctrl+Z";
            if (b == RedoBtn) return "Ctrl+Y";
            if (b == FitBtn) return "Ctrl+0";
            if (b == ActualSizeBtn) return "Ctrl+1";
            if (b == ToolSelectBtn) return "V";
            if (b == ToolPenBtn) return "P";
            if (b == ToolHighlighterBtn) return "H";
            if (b == ToolArrowBtn) return "A";
            if (b == ToolLineBtn) return "L";
            if (b == FillBtn) return "F";
            if (b == ToolStepBtn) return "N";
            if (b == ToolCalloutBtn) return "B";
            if (b == ToolRectangleBtn) return "R";
            if (b == ToolEllipseBtn) return "E";
            if (b == ToolTextBtn) return "T";
            if (b == ToolRedactBtn) return "X";
            if (b == ToolCropBtn) return "C";
            return null;
        }

        /// <summary>Record: a red dot in a ring.</summary>
        private static readonly ButtonArt RecordRing = new(size =>
            new KillerFamily.Controls.DrawnIcon(KillerFamily.Controls.IconDrawing.RecordDot, size), "record");

        /// <summary>Icons that are drawn rather than taken from the glyph font: Record while nothing records, the
        /// current color as a swatch and the current stroke width as a bar. A theme that cuts its pieces from paper has the
        /// Killer icons, and there the choice is the color of the icon's body, or as thick as the bar.</summary>
        private ButtonArt? DrawnIcon(Button b)
        {
            if (b == RecordBtn) return App.Instance.Video?.IsRecording == true ? null : RecordRing;
            if (b == ColorBtn)
                return new(size =>
                {
                    var swatch = new Border
                    {
                        Width = size, Height = size,
                        Background = new SolidColorBrush(Editor.Color),
                        BorderBrush = (Brush)FindResource("CardBorderBrush"),
                        BorderThickness = new Thickness(1),
                    };
                    swatch.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
                    return swatch;
                }, "stop", new SolidColorBrush(Editor.Color));   // a plain square
            if (b == FillBtn)
                return new(size =>
                {
                    // A square: solid in the mark color when fill is on, an outline when off.
                    var square = new Border { Width = size * 0.72, Height = size * 0.72, BorderThickness = new Thickness(Math.Max(1.5, size / 12)) };
                    square.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("Foreground") { Source = FillBtn });
                    if (Editor.Filled) square.Background = new SolidColorBrush(Editor.Color);
                    return square;
                }, "fill", new SolidColorBrush(Editor.Filled ? Editor.Color : (Color)ColorConverter.ConvertFromString(KillerFamily.Controls.KillerIconShapes.BodyColor)));
            if (b == ToolStepBtn)
                return new(size =>
                {
                    var badge = new Border { Width = size * 0.86, Height = size * 0.86, CornerRadius = new CornerRadius(size) };
                    badge.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Foreground") { Source = ToolStepBtn });
                    var number = new TextBlock { Text = "1", FontSize = size * 0.58, FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    number.SetResourceReference(TextBlock.ForegroundProperty, ToolStepBtn.Tag is "on" ? "SelectionBg" : "BackgroundBrush");
                    badge.Child = number;
                    return badge;
                }, "step-number");
            if (b == WidthBtn)
            {
                double Thick(double size) => Math.Max(1.5, Math.Min(size * 0.6, Editor.StrokeWidth * size / 20));
                if (Editor.Tool == ToolKind.Text)
                {
                    FrameworkElement Points(double size) => new TextBlock { Text = Editor.TextSize.ToString("0"), FontSize = size * 0.7, FontWeight = FontWeights.SemiBold };
                    return new(Points, Cut: Points);
                }
                return new(size =>
                {
                    var bar = new Rectangle { Width = size, Height = Thick(size) };
                    bar.SetResourceReference(Rectangle.RadiusXProperty, "ToolbarWidthBarRadius");
                    bar.SetResourceReference(Rectangle.RadiusYProperty, "ToolbarWidthBarRadius");
                    bar.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = WidthBtn });
                    return bar;
                }, Cut: size => new Controls.LineIcon(size, size, Thick(size)));
            }
            return null;
        }

        // ---- color and width ----

        private void ColorBtn_Click(object sender, RoutedEventArgs e)
        {
            var original = Editor.Color;
            var picker = new ColorPickerDialog(this, original);
            picker.ColorChanged += color => { Editor.Color = color; ApplyToolbarStyle(); };
            picker.ShowDialog();
            Editor.Color = picker.Accepted ? picker.SelectedColor : original;
            ApplyToolbarStyle();
            if (!picker.Accepted) return;
            Settings.Set("AnnotationColor", Editor.Color.ToString());
            RecolorSelection(Editor.Color);
        }

        /// <summary>Picking a color with a mark selected recolors that mark, as one undo step.</summary>
        private void RecolorSelection(Color color)
        {
            if (_doc == null || Editor.Selected is not { } a || a is ShapeAnnotation { Kind: ShapeKind.Redact }) return;
            Annotation recolored = a switch
            {
                StrokeAnnotation s => s with { Color = color },
                ShapeAnnotation s => s with { Color = color },
                TextAnnotation t => t with { Color = color },
                _ => a,
            };
            _doc.Replace(a, recolored);
        }

        private void WidthBtn_Click(object sender, RoutedEventArgs e)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (Editor.Tool == ToolKind.Text)
            {
                _textSizeMenu.Items.Clear();
                _textSizeMenu.Items.Add(new MenuItem { Header = Loc("Str_Menu_TextSize"), IsEnabled = false });
                _textSizeMenu.Items.Add(new Separator());
                foreach (double value in TextSizes)
                {
                    var mi = new MenuItem
                    {
                        Header = string.Format(Loc("Str_Menu_Pixels"), value),
                        IsCheckable = true,
                        IsChecked = Math.Abs(Editor.TextSize - value) < 0.01,
                    };
                    mi.Click += (_, _) => { Editor.TextSize = value; Settings.Set("TextSize", value.ToString(inv)); ApplyToolbarStyle(); };
                    _textSizeMenu.Items.Add(mi);
                }
                OpenFlyout(_textSizeMenu, WidthBtn);
                return;
            }
            ShotCards.Prepare(WidthMenu);
            WidthMenu.Items.Add(ShotCards.Header(WidthMenu, Loc("Str_Menu_StrokeWidth")));
            WidthMenu.Items.Add(ShotCards.Grid(WidthMenu, StrokeWidths.Select(value => new CardTile("\uE738", string.Format(Loc("Str_Menu_Pixels"), value), null,
                () => { Editor.StrokeWidth = value; Settings.Set("StrokeWidth", value.ToString(inv)); ApplyToolbarStyle(); })
                { Id = value.ToString(inv), Checked = Math.Abs(Editor.StrokeWidth - value) < 0.01 })));
            foreach (var (tile, value) in ShotCards.Buttons(WidthMenu).Zip(StrokeWidths)) ShotCards.ShowLine(tile, value);
            OpenFlyout(WidthMenu, WidthBtn);
        }

        private readonly ContextMenu _textSizeMenu = new();

        private void OpenFlyout(ContextMenu menu, Button anchor)
        {
            // A button in the More menu has no place on the bar, so its flyout opens under the
            // More chevron instead.
            menu.PlacementTarget = anchor.IsVisible ? anchor : _toolbarHidden ? ToolbarOverflowButton : MoreBtn;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
            Anim.FadeIn(menu);
        }

        // ---- capture ----

        private void BuildCaptureMenu()
        {
            // The capture card: Capture (the remembered mode) and each mode, the remembered one
            // filled, then the region and interval tiles the tray card shows too.
            ShotCards.Prepare(CaptureMenu);
            CaptureMenu.Items.Add(ShotCards.Header(CaptureMenu, Loc("Str_Btn_Capture")));
            string? Keys(ShortcutAction? action) => action is { } a ? KeyOf(a) : null;
            var selected = CaptureController.Resolve(null, null);
            var modes = new List<CardTile> { new("\uE722", Loc("Str_Btn_Capture"), "Ctrl+N", () => StartCapture()) { Id = "capture" } };
            foreach (var (mode, glyph, key, action) in new (CaptureMode, string, string, ShortcutAction?)[]
            {
                (CaptureMode.Region, "\uF407", "Str_Mode_Region", null),
                (CaptureMode.Window, "\uF7ED", "Str_Mode_Window", ShortcutAction.Window),
                (CaptureMode.Monitor, "\uE7F4", "Str_Mode_Monitor", ShortcutAction.Monitor),
                (CaptureMode.AllMonitors, "\uEBC6", "Str_Mode_AllMonitors", ShortcutAction.AllMonitors),
                (CaptureMode.Qr, "\uED14", "Str_Mode_Qr", null),
            })
            {
                if (!CaptureChoices.Offered(mode)) continue;
                var m = mode;
                modes.Add(new CardTile(glyph, Loc(key), mode == CaptureMode.Qr ? SharedKeys("Alt+Shift+Q") : Keys(action), () => StartCapture(m)) { Checked = mode == selected });
            }
            var groups = new List<IEnumerable<CardTile>> { modes };
            if (App.Instance.Capture is { } capture)
                groups.AddRange(capture.RegionTiles(a => Keys(a) ?? ""));
            CaptureMenu.Items.Add(ShotCards.Editable(CaptureMenu, "Capture", ["capture"], ["interval"], [.. groups]));
        }

        private void CaptureBtn_Click(object sender, RoutedEventArgs e)
        {
            BuildCaptureMenu();
            FlyoutPlacement.AttachInsidePane(CaptureMenu, CaptureBtn.IsVisible ? CaptureBtn
                : _toolbarHidden ? ToolbarOverflowButton : MoreBtn);
            CaptureMenu.IsOpen = true;
            Anim.FadeIn(CaptureMenu);
        }

        // ---- library ----

        /// <summary>True while the library covers an open image (Ctrl+L). With no image open the
        /// library always shows.</summary>
        private bool _libraryShown;

        [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_doc))]
        private bool EditorWorkspaceActive => _doc != null && !_libraryShown && !_scenesShown;

        private void SyncEditorCommands()
        {
            foreach (var b in new[] { SaveBtn, SaveAsBtn, CopyBtn, CopyTextBtn, PrintBtn, ToolSelectBtn, ToolPenBtn, ToolHighlighterBtn, ToolArrowBtn, ToolLineBtn,
                                      ToolRectangleBtn, ToolEllipseBtn, FillBtn, ToolTextBtn, ToolStepBtn, ToolCalloutBtn, ToolRedactBtn, AutoRedactBtn, ToolCropBtn, ImageBtn,
                                      ColorBtn, WidthBtn, FitBtn, ActualSizeBtn })
                b.IsEnabled = EditorWorkspaceActive;
            UndoBtn.IsEnabled = EditorWorkspaceActive && _doc.CanUndo;
            RedoBtn.IsEnabled = EditorWorkspaceActive && _doc.CanRedo;
            // Back leaves the open picture; in the library the Files page has its own Back.
            BackBtn.IsEnabled = EditorWorkspaceActive;
        }

        private void InitLibrary()
        {
            InitLibraryVideoWork();
            Library.KeyOf = KeyOf;
            Closed += (_, _) => Library.FilesWorkspace.Dispose();
            Library.AttachSearch(SearchBox, SearchHint, SearchCount, TitleSearch);
            InitSideSwitch();    // SideSwitch.cs: the album and the virtual camera
            InitTitleSearch();   // TitleSearch.cs: the magnifier that grows into the field
            InitTitleBarTabs();  // TitleBarTabs.cs: the Files tabs in the title bar or the toolbar row
            static bool CanOpenFile(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant()
                is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff";
            Library.FilesWorkspace.ConfigureEditor(CanOpenFile, path =>
            {
                if (CanOpenFile(path))
                {
                    OpenPath(path);
                    return Task.FromResult(true);
                }
                return Task.FromResult(false);
            });
            // The library's file name, without its extension, as Killendar and KillerNotes name
            // their open database; the tooltip has the full path.
            TitleLibraryLabel.Text = System.IO.Path.GetFileNameWithoutExtension(CaptureLibrary.FilePath);
            TitleLibraryLabel.ToolTip = CaptureLibrary.FilePath;
            Library.OpenRequested += item =>
            {
                try
                {
                    App.Instance.OpenLibraryCapture(item);
                }
                catch (Exception ex) { StatusText.Text = ex.Message; }
            };
            Library.CaptureRequested += () => StartCapture();
            Library.ViewChanged += SyncContentPane;
            Library.ViewChanged += SyncStripPane;
            Library.StatusMessage += text => StatusText.Text = text;
            Library.PasswordRequested += () => LibraryPassword_Click(Library, new RoutedEventArgs());
            Library.LinkRequested += (payload, anchor) => ShowPayloadCard(payload, anchor, Loc("Str_Ocr_Links"));
        }

        /// <summary>The title-bar search filters the album or the Files page, so it brings the library back
        /// over an open picture as the rail's search button did.</summary>
        private void SearchBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (!_scenesShown && (_doc == null || _libraryShown)) return;
            ToggleLibrary();
            // Showing the library hands it focus; the box keeps it, since that is where the typing goes.
            SearchBox.Focus();
        }

        private void NewCollectionButton_Click(object sender, RoutedEventArgs e) => Library.CreateCollection();

        /// <summary>Ctrl+L: the library over the open image, and back. With no image open the
        /// library is already showing, so it only takes focus.</summary>
        private void ToggleLibrary()
        {
            Editor.CommitText();
            // From the Scenes page it always means the library, whatever was under the page.
            _libraryShown = _doc != null && (_scenesShown || !_libraryShown);
            _scenesShown = false;
            SyncLibraryVisibility();
            RememberPictureReturn();
            if (Library.IsVisible) Library.Focus();
        }

        private void SyncLibraryVisibility()
        {
            bool library = !_scenesShown && (_doc == null || _libraryShown);
            Library.Visibility = library ? Visibility.Visible : Visibility.Collapsed;
            SyncStripPlacement();
            EditorScroll.Visibility = library || _scenesShown ? Visibility.Collapsed : Visibility.Visible;
            SyncSceneChrome();
            SyncEditorCommands();
            SyncContentPane();
            SyncFooterView();
        }

        /// <summary>The editor and every album view keep the same lifted content pane.</summary>
        private void SyncContentPane()
        {
            // Visibility, not IsVisible: at startup this runs before the window is on screen, when
            // IsVisible is still false, and the Files tab then opened inside the editor's frame.
            bool files = Library.Visibility == Visibility.Visible && Library.FilesActive;
            Library.Margin = files ? new Thickness(0) : new Thickness(1);
            ShowContentPane(!files);
        }

        /// <summary>Keep the themed content surface, border and grain together.</summary>
        private void ShowContentPane(bool on)
        {
            ContentPaneShade.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on)
            {
                ContentPane.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
                ContentPane.SetResourceReference(Border.BorderThicknessProperty, "ContentPaneBaseBorderThickness");
                Controls.ThemeMotif.SetPart(ContentPane, Controls.MotifPart.Window);
            }
            else
            {
                // The Trash Polka ink steps aside first: the motif repaints any background it did not
                // set, so a transparent pane came back as the ink's black ground behind the Files tabs.
                Controls.ThemeMotif.SetPart(ContentPane, Controls.MotifPart.None);
                ContentPane.Background = Brushes.Transparent;
                ContentPane.BorderThickness = new Thickness(0);
            }
            // The grain, the outline and the bevel rings over the pane go with it.
            if (ContentPane.Child is Grid paneGrid)
                foreach (UIElement child in paneGrid.Children)
                    if (child == ContentPaneGrain || Panel.GetZIndex(child) >= 99)
                        child.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) ContentPaneGrain.SetResourceReference(UIElement.VisibilityProperty, "FilmGrainVisibility");
        }

        /// <summary>Window mode from inside the editor captures the window that was in front before
        /// KillerShot, which is the one the user means.</summary>
        private void StartCapture(CaptureMode? mode = null)
        {
            Editor.CommitText();
            if (TestCaptureStarts is { } test) { test(mode); return; }
            _ = App.Instance.Capture?.Start(mode);
        }

        // ---- recent ----

        private void RecentBtn_Click(object sender, RoutedEventArgs e)
        {
            FillRecentMenu(RecentMenu);
            OpenFlyout(RecentMenu, _toolbarHidden ? ToolbarOverflowButton : OpenBtn.IsVisible ? OpenBtn : MoreBtn);
        }

        private void FillRecentMenu(ItemsControl menu)
        {
            menu.Items.Clear();
            var items = CaptureLibrary.Items().Take(12).ToList();
            if (!CaptureLibrary.IsOpen)
                menu.Items.Add(new MenuItem { Header = Loc("Str_Lib_LockedTitle"), IsEnabled = false });
            else if (items.Count == 0)
                menu.Items.Add(new MenuItem { Header = Loc("Str_Recent_None"), IsEnabled = false });
            foreach (var item in items)
            {
                var capture = item;
                var thumb = new Image { Width = 64, Height = 40, Stretch = Stretch.Uniform, Margin = new Thickness(0, 2, 10, 2),
                                        Source = CaptureLibrary.LoadThumb(item.Id) };
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = LibraryView.Title(item), MaxWidth = 280, TextTrimming = TextTrimming.CharacterEllipsis });
                var when = new TextBlock { Text = item.Taken.ToString("g"), FontSize = 11 };
                when.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                text.Children.Add(when);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(KillerShot.Controls.QrMark.Wrap(thumb, item.HasQr));
                row.Children.Add(text);
                var mi = new MenuItem { Header = row };
                System.Windows.Automation.AutomationProperties.SetName(mi, LibraryView.Describe(item));
                mi.Click += (_, _) =>
                {
                    try
                    {
                        App.Instance.OpenLibraryCapture(capture);
                    }
                    catch (Exception ex) { StatusText.Text = ex.Message; }
                };
                menu.Items.Add(mi);
            }
            menu.Items.Add(new Separator());
            var library = new MenuItem { Header = Loc("Str_Recent_ShowLibrary"), InputGestureText = "Ctrl+L" };
            library.Click += (_, _) => { if (_scenesShown || _doc != null && !_libraryShown) ToggleLibrary(); };
            menu.Items.Add(library);
        }

        // ---- file ----

        private void OpenBtn_Click(object sender, RoutedEventArgs e)
        {
            // The open card: open a file, paste a new picture, and the recent captures as a flyout list.
            var menu = ShotCards.Menu();
            menu.Items.Add(ShotCards.Header(menu, Loc("Str_Btn_Open")));
            menu.Items.Add(ShotCards.Grid(menu,
            [
                new CardTile("\uE8E5", Loc("Str_Btn_Open"), "Ctrl+O", OpenFile),
                new CardTile("\uE77F", Loc("Str_Img_PasteNew"), "Ctrl+Shift+V", PasteAsNewPicture),
                ShotCards.LazyFlyout("\uE81C", Loc("Str_Btn_Recent"), Loc("Str_Recent_None"), FillRecentMenu),
            ]));
            OpenFlyout(menu, _toolbarHidden ? ToolbarOverflowButton : OpenBtn.IsVisible ? OpenBtn : MoreBtn);
        }

        private void SaveBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!EditorWorkspaceActive) return;
            // The save card: Save and Save as, one group.
            var menu = ShotCards.Menu();
            menu.Items.Add(ShotCards.Header(menu, Loc("Str_Btn_Save")));
            menu.Items.Add(ShotCards.Grid(menu,
            [
                new CardTile("\uE74E", Loc("Str_Btn_Save"), "Ctrl+S", Save, false, _doc != null),
                new CardTile("\uE792", Loc("Str_Btn_SaveAs"), "Ctrl+Shift+S", SaveAs, false, _doc != null),
            ]));
            OpenFlyout(menu, _toolbarHidden ? ToolbarOverflowButton : SaveBtn.IsVisible ? SaveBtn : MoreBtn);
        }
        private void SaveAsBtn_Click(object sender, RoutedEventArgs e) => SaveAs();
        private void CopyBtn_Click(object sender, RoutedEventArgs e) => CopyResult();
        private void PrintBtn_Click(object sender, RoutedEventArgs e) => PrintResult();
        internal void PrintOpenPicture() => PrintResult();

        private void PrintResult()
        {
            if (!EditorWorkspaceActive) return;
            Editor.CommitText();
            try
            {
                if (PrintOutput.Print(_doc.Render(), _doc.FilePath != null ? System.IO.Path.GetFileName(_doc.FilePath) : "KillerShot"))
                    StatusText.Text = Loc("Str_Status_Printed");
            }
            catch (Exception ex)
            {
                StatusText.Text = string.Format(Loc("Str_Status_PrintFailed"), ex.Message);
            }
        }
        private void UndoBtn_Click(object sender, RoutedEventArgs e) => Undo();
        private void RedoBtn_Click(object sender, RoutedEventArgs e) => Redo();
        private void FitBtn_Click(object sender, RoutedEventArgs e) => ZoomToFit();
        private void ActualSizeBtn_Click(object sender, RoutedEventArgs e) => SetZoom(1.0);

        private void OpenFile()
        {
            var dlg = new FileDialog(FileDialogMode.Open)
            {
                Title = Loc("Str_Dlg_OpenTitle"),
                Filter = Loc("Str_Dlg_OpenFilter"),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (dlg.ShowDialog(this) == true) OpenPath(dlg.FileName);
        }

        internal void CommitPendingText() => Editor.CommitText();
        internal void SaveDocumentForExit()
        {
            _libraryShown = _scenesShown = false;
            SyncLibraryVisibility();
            Save();
        }

        private bool OpenPath(string path)
        {
            try
            {
                var bmp = ImageOutput.Load(path);
                if (!App.Instance.SetDocument(new EditorDocument(bmp, path, System.IO.File.GetLastWriteTime(path)))) return false;
                StatusText.Text = "";
                return true;
            }
            catch (Exception ex)
            {
                StatusText.Text = string.Format(Loc("Str_Status_OpenFailed"), ex.Message);
                return false;
            }
        }

        private void Save()
        {
            if (!EditorWorkspaceActive) return;
            if (_doc.FilePath == null || !ImageOutput.CanSaveInPlace(_doc.FilePath)) { SaveAs(); return; }
            WriteTo(_doc, _doc.FilePath);
        }

        private void SaveAs()
        {
            if (!EditorWorkspaceActive) return;
            Editor.CommitText();
            var document = _doc;
            var dlg = new FileDialog(FileDialogMode.Save)
            {
                Title = Loc("Str_Dlg_SaveTitle"),
                Filter = Loc("Str_Dlg_ImageFilter"),
                DefaultExt = ".png",
                FileName = _doc.FilePath != null ? ImageOutput.CanSaveInPlace(_doc.FilePath)
                    ? System.IO.Path.GetFileName(_doc.FilePath)
                    : System.IO.Path.GetFileNameWithoutExtension(_doc.FilePath) + "-static.png"
                    : $"KillerShot {_doc.Taken:yyyy-MM-dd HHmmss}.png",
                InitialDirectory = _doc.FilePath != null ? System.IO.Path.GetDirectoryName(_doc.FilePath) ?? "" : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (dlg.ShowDialog(this) != true) return;
            if (!ReferenceEquals(document, _doc))
            {
                StatusText.Text = string.Format(Loc("Str_Status_SaveFailed"), Loc("Str_Save_DocumentChanged"));
                return;
            }
            WriteTo(document, dlg.FileName);
        }

        private void WriteTo(EditorDocument document, string path)
        {
            if (!ReferenceEquals(document, _doc)) return;
            Editor.CommitText();
            try
            {
                if (document.FilePath is string source && System.IO.File.Exists(source)
                    && string.Equals(System.IO.Path.GetFullPath(source), System.IO.Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
                    && !ImageOutput.CanSaveInPlace(source))
                    throw new NotSupportedException(Loc("Str_Save_StaticOriginal"));
                ImageOutput.Save(document.Render(), path, CaptureSettings.JpegQuality);
                document.FilePath = path;
                document.MarkSaved();
                App.Instance.DocumentSavedToFile(document);
                RefreshDocumentUi();
                StatusText.Text = string.Format(Loc("Str_Status_Saved"), System.IO.Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                StatusText.Text = string.Format(Loc("Str_Status_SaveFailed"), ex.Message);
            }
        }

        private void CopyResult()
        {
            if (!EditorWorkspaceActive) return;
            Editor.CommitText();
            var bmp = _doc.Render();
            StatusText.Text = ImageOutput.TryCopy(bmp, out var error)
                ? string.Format(Loc("Str_Status_Copied"), bmp.PixelWidth, bmp.PixelHeight)
                : string.Format(Loc("Str_Tray_ClipboardBusy"), error);
        }

        private void Undo() { if (!EditorWorkspaceActive) return; Editor.CommitText(); _doc.Undo(); }
        private void Redo() { if (!EditorWorkspaceActive) return; Editor.CommitText(); _doc.Redo(); }

        // ---- zoom ----

        private void SetZoom(double z, Point? anchor = null)
        {
            if (_doc == null) return;
            _fitMode = false;
            // Keep the point under the mouse (or the view center) in place while zooming.
            var view = anchor ?? new Point(EditorScroll.ViewportWidth / 2, EditorScroll.ViewportHeight / 2);
            double old = Editor.Zoom;
            var onCanvas = EditorScroll.TranslatePoint(view, Editor);
            Editor.Zoom = z;
            EditorScroll.UpdateLayout();
            double k = Editor.Zoom / old;
            var target = Editor.TranslatePoint(new Point(onCanvas.X * k, onCanvas.Y * k), EditorScroll);
            EditorScroll.ScrollToHorizontalOffset(EditorScroll.HorizontalOffset + target.X - view.X);
            EditorScroll.ScrollToVerticalOffset(EditorScroll.VerticalOffset + target.Y - view.Y);
            RefreshFooter();
        }

        private void ZoomStep(int direction, Point? anchor = null)
        {
            double z = Editor.Zoom;
            double next = direction > 0
                ? ZoomSteps.FirstOrDefault(s => s > z + 0.001, ZoomSteps[^1])
                : ZoomSteps.LastOrDefault(s => s < z - 0.001, ZoomSteps[0]);
            SetZoom(next, anchor);
        }

        private void ZoomToFit()
        {
            if (_doc == null) return;
            _fitMode = true;
            // The frame keeps a 16 unit margin on every side.
            var vp = new Size(Math.Max(1, EditorScroll.ActualWidth - 34), Math.Max(1, EditorScroll.ActualHeight - 34));
            Editor.Zoom = Editor.FitZoom(vp);
            RefreshFooter();
        }

        private void EditorScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            e.Handled = true;
            ZoomStep(e.Delta > 0 ? 1 : -1, e.GetPosition(EditorScroll));
        }

        private void EditorScroll_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_fitMode) ZoomToFit();
        }
    }
}
