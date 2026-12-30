using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerFamily.Layout;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Shell
{
    // Autohide rail (Shell/RailAutohide.cs) in this window: with the setting on, a folded sidebar's rail leaves the
    // window, and comes back over the page when the mouse rests at that edge. The photo carousel keeps its rail.
    public partial class MainWindow
    {
        private const string RailAutohideSetting = "SidebarRailAutohide";

        private RailAutohide? _railAutohide;

        private SidebarSide NavigationSide => NavigationDock.Side == DockSide.Right ? SidebarSide.Right : SidebarSide.Left;

        /// <summary>Before the dock gets its saved state, so a sidebar that starts folded starts without its rail.</summary>
        private void InitRailAutohide()
        {
            // The rail is inside the app scale, so its thickness is the same number at every size. Its flyouts are placed
            // by FlyoutCorner (StripHost.cs).
            var rail = _railAutohide = new RailAutohide(NavigationDock.RailHost, FlyoutCorner, () => NavigationDock.RailSize, NavigationDock.RailArea) { Ground = ContentGround };
            NavigationDock.RailButton.JustOut = () => rail.JustOut;
            bool wasAway = false, wasOut = false;
            NavigationDock.RailReturns += () =>
            {
                (wasAway, wasOut) = (rail.Away, rail.IsOut);
                rail.Release();
            };
            // One that has just been folded away stays until the mouse has left it.
            NavigationDock.RailLeft += () => rail.Fold(NavigationSide, shown: wasAway ? wasOut : IsLoaded);
            NavigationDock.AutohideRail = Settings.GetBool(RailAutohideSetting, false);
            // Folded before the window has a handle, the rail would not hear the mouse on the window's border.
            Loaded += (_, _) => { if (rail.Away) NavigationDock.RefreshLayout(); };
        }

        /// <summary>The tile on the sidebar's card. The card keeps the rail out while it is open.</summary>
        private CardTile RailAutohideTile(ContextMenu card)
        {
            _railAutohide?.KeepFor(card);
            return new("\uE77A", Loc("Str_Sidebar_AutohideRail"), null, () => NavigationDock.AutohideRail = !NavigationDock.AutohideRail)
                { Checked = NavigationDock.AutohideRail, KeepsOpen = true };
        }
    }
}
