using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerFamily.Layout;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// Right-click menus that belong to where the click lands: the sidebar's menu
/// holds sidebar options, the carousel's holds carousel options, and the content area's holds the
/// views. Each attaches to its own area only, never to a dock host, because the hosts wrap the
/// content and their menu would answer clicks there too.
/// </summary>
public partial class MainWindow
{
    private void InitWorkspaceMenus()
    {
        // The menu fills before it opens, not after: an empty menu opened and filled late can
        // measure as nothing and never show.
        ContextMenu Attach(FrameworkElement element, Action<ContextMenu> fill, bool card = false)
        {
            var menu = card ? ShotCards.Menu() : new ContextMenu();
            element.ContextMenu = menu;
            // A right-click or the menu key fills it in ContextMenuOpening; Opened fills only a
            // menu opened some other way, so a filled menu is never rebuilt while it shows.
            bool filled = false;
            element.ContextMenuOpening += (_, e) =>
            {
                fill(menu);
                filled = menu.Items.OfType<MenuItem>().Any(item => item.Visibility == Visibility.Visible);
                if (!filled) e.Handled = true;
            };
            menu.Opened += (_, _) =>
            {
                if (!filled) fill(menu);
                filled = false;
            };
            return menu;
        }
        // All of the rail, the chevron and the empty stretch included, not only the icons at its foot.
        AnswerRailKeys(Attach(NavigationDock.RailArea, FillSidebarMenu, card: true));
        Controls.FlyoutPlacement.CloseOnSecondRightClick(NavigationDock.RailArea);
        if (_navigationStrip != null) AnswerRailKeys(Attach(_navigationStrip, FillSidebarMenu, card: true));
        if (_strip != null) Attach(_strip, FillCarouselMenu, card: true);
        Attach(Library, FillContentMenu, card: true);
        Attach(FooterBar, FillContentMenu, card: true);
        NavigationDock.LayoutChanged += PlaceRailButtons;
        PlaceRailButtons();
    }

    private void PlaceRailButtons()
    {
        if (NavigationDock.IsHorizontal)
        {
            Grid.SetColumn(RailStack, 2);
            RailStack.HorizontalAlignment = HorizontalAlignment.Right;
        }
    }

    /// <summary>The glyph of a dock side's tile, KillerPDF's and KillerNotes' (Segoe MDL2 DockLeft, DockRight,
    /// DockBottom). The font has no DockTop, so Top uses DockBottom turned upside down (FlipTopGlyph).</summary>
    internal static string SideGlyph(DockSide side) => side switch
    {
        DockSide.Left => "\uE90C", DockSide.Right => "\uE90D", _ => "\uE90E",
    };

    /// <summary>A dock side's tile, filled while the dock is on that side. The card's header names what
    /// moves, so the tile only names the side, as in KillerPDF and KillerNotes.
    /// The icon and the keys go by the side you see; the right-to-left strings files already name
    /// Str_Dock_Left as the right.</summary>
    private CardTile SideTile(DockSide side, string key, DockHost host)
    {
        var seen = host.SeenAs(side);
        string arrow = StripSides.First(s => s.Side == seen).Arrow;
        return new(SideGlyph(seen), Loc(key), "Alt+Shift+" + arrow, () => host.DockTo(side)) { Checked = host.Side == side, Icon = SideIcon(seen) };
    }

    private static string SideIcon(DockSide side) => side switch
    {
        DockSide.Left => "pane-left", DockSide.Right => "pane-right", DockSide.Top => "pane-top", _ => "pane-bottom",
    };

    /// <summary>Turns the Top tile's DockBottom glyph upside down, the way KillerPDF's sidebar card does. The Killer icons have
    /// one for the top, so only the font's glyph is turned.</summary>
    private MenuItem FlipTopGlyph(MenuItem grid)
    {
        foreach (var button in ShotCards.ButtonsIn(grid).Where(b =>
            System.Windows.Automation.AutomationProperties.GetName(b) == Loc("Str_Dock_Top")))
            button.Loaded += (_, _) =>
            {
                if (button.Template?.FindName("Glyph", button) is not TextBlock glyph) return;
                glyph.RenderTransformOrigin = KillerShot.Services.GradientPoint.At(0.5, 0.5);
                glyph.RenderTransform = new ScaleTransform(1, -1);
            };
        return grid;
    }

    /// <summary>The sidebar's Collection previews flyout: stack, grid, mini or pile.</summary>
    private CardTile SidebarPreviewTile(CollectionStrip strip)
        => ShotCards.TileFlyout("\uE8A9", Loc("Str_CollectionPreview"), strip.PreviewTiles());

    /// <summary>The collections sidebar's card: which side and whether its rail hides, then how compact, which collection
    /// and how it looks.</summary>
    private void FillSidebarMenu(ContextMenu menu)
    {
        // The rail's right-click lands here too, whichever sidebar is beside it.
        if (_scenesShown) { FillScenesSidebarMenu(menu); return; }
        menu.Items.Clear();
        if (_navigationStrip is not { } strip) return;
        // A collection's own card names it; the sidebar's card is about the sidebar.
        menu.Items.Add(ShotCards.Header(menu, Loc("Str_Sidebar_Title")));
        var look = new List<CardTile>
        {
            new("\uE8FD", Loc("Str_Sidebar_Compact"), null, () => strip.Compact = !strip.Compact) { Checked = strip.Compact, KeepsOpen = true },
            ShotCards.Flyout("\uE8B7", Loc("Str_Strip_Collection"), null, ShotCards.RowsOf(strip.SourceMenu(CollectionPickerBtn))),
            SidebarPreviewTile(strip),
        };
        menu.Items.Add(ShotCards.Grid(menu, SidebarSideTiles(menu), RailSizes.Tiles(Loc), look));
    }

    /// <summary>The rail's size keys while the sidebar's card is open, which has the keyboard then.</summary>
    private static void AnswerRailKeys(ContextMenu menu) =>
        menu.PreviewKeyDown += (_, e) => { if (RailSizes.HandleKey(e)) menu.IsOpen = false; };

    /// <summary>The first row of the sidebar's card, on every page: its two sides and Autohide rail.</summary>
    private IEnumerable<CardTile> SidebarSideTiles(ContextMenu menu) =>
        StripSides.Where(s => s.Side is DockSide.Left or DockSide.Right).Select(s => SideTile(s.Side, s.Key, NavigationDock)).Append(RailAutohideTile(menu));

    /// <summary>The photo carousel's card, which only exists over an open picture: where it sits, Minimize,
    /// and the cards under its pictures. The rail's Strip position button used to carry Minimize.</summary>
    private void FillCarouselMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        menu.Items.Add(ShotCards.Header(menu, Loc("Str_Carousel_Title"), _strip?.SourceCaption));
        var sides = StripSides.Where(s => s.Side is DockSide.Top or DockSide.Bottom)
            .Select(s => SideTile(s.Side, s.Key, StripDock));
        string arrow = StripSides.First(s => s.Side == StripDock.Side).Arrow;
        var minimize = new CardTile(StripDock.IsMinimized ? "\uE923" : "\uE921",
            Loc(StripDock.IsMinimized ? "Str_Dock_Restore" : "Str_Dock_Minimize"), "Alt+Shift+" + arrow, () => StripDock.Toggle())
            { Icon = StripDock.IsMinimized ? "restore" : "minimize" };
        menu.Items.Add(FlipTopGlyph(ShotCards.Grid(menu, sides.Append(minimize), [ViewInfoCards.Tile()])));
    }

    /// <summary>The content area's card: the album views, and info cards, dimmed where the view
    /// does not show them.</summary>
    private void FillContentMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        var views = new[]
        {
            ("shelves", "\uECA5", "Str_Lib_ViewShelves", "F5"),
            ("grid", "\uE80A", "Str_Lib_ViewGrid", "F7"), ("timeline", "\uE823", "Str_Lib_ViewTimeline", "F8"),
            ("files", "\uE8B7", "Str_Lib_ViewFiles", "F6"),
        };
        string? shown = Library.IsVisible ? views.FirstOrDefault(v => v.Item1 == Library.CurrentView).Item3 : null;
        menu.Items.Add(ShotCards.Header(menu, Loc("Str_Btn_Library"), shown == null ? null : Loc(shown)));
        var tiles = views.Select(v => new CardTile(v.Item2, Loc(v.Item3), v.Item4, () => ShowLibraryView(v.Item1))
            { Checked = Library.IsVisible && Library.CurrentView == v.Item1 })
            .Append(new CardTile("\uE8B2", Loc("Str_Scenes"), "F10", ShowScenes) { Checked = _scenesShown });
        bool cards = Library.IsVisible && Library.CurrentView is "shelves";
        menu.Items.Add(ShotCards.Grid(menu, tiles, [ViewInfoCards.Tile(cards)]));
    }
}
