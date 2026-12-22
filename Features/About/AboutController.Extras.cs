namespace KillerShot.Features.About
{
    /// <summary>APP-OWNED: refreshes KillerShot's App Settings values as the About card opens. The
    /// boxes themselves are in App Settings (Shell/AppSettings.cs).</summary>
    internal interface IAboutExtras
    {
        void SyncExtraRows();
    }

    /// <summary>
    /// APP-OWNED: KillerShot's additions to the shared About controller.
    /// </summary>
    internal sealed partial class AboutController
    {
        /// <summary>KillerShot starts in the tray, with no window, when Windows starts.</summary>
        internal const string StartArgument = "--tray";

        partial void OnShow()
        {
            if (_host is IAboutExtras extras) extras.SyncExtraRows();
            if (!Services.UpdateService.IsStoreBuild) return;
            _host.UpdateText    = _host.Loc(Services.UpdateService.StoreChannelMessageKey);
            _host.UpdateVisible = true;
            _host.UpdateEnabled = false;
        }

        /// <summary>The Microsoft Store updates a Store copy, so it never offers the GitHub exe.</summary>
        partial void SkipStartupCheck(ref bool skip) => skip |= Services.UpdateService.IsStoreBuild;

        partial void HoldUpdate(ref bool hold) => hold |= Services.UpdateService.IsStoreBuild;

        /// <summary>The update closes KillerShot, so it goes through the same checks as Exit first: unsaved
        /// edits, a running recording and captures still waiting to be saved.</summary>
        partial void ConfirmUpdateShutdown(ref bool proceed) => proceed &= AllowsShutdown();

        internal static bool AllowsShutdown() => App.Instance.CanExitForUpdate();

        partial void ShutdownForUpdate(ref bool handled)
        {
            handled = true;
            App.Instance.ExitForUpdate();
        }
    }
}
