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

        partial void SkipCardCheck(ref bool skip) => skip |= Services.UpdateService.IsStoreBuild;

        partial void HoldUpdate(ref bool hold) => hold |= Services.UpdateService.IsStoreBuild;

        partial void UpdateNotVerified(System.Exception failure) =>
            new Controls.ConfirmDialog(Services.AppInfo.DisplayName, _host.Loc("Str_About_UpdateNotVerified"),
                _host.Loc("Str_Sys_Close"), notice: true) { Owner = _host.Window }.ShowDialog();

        /// <summary>Saying no to the permission prompt (Windows error 1223) is the person's own answer, so that stays quiet.</summary>
        partial void UpdateHandoffFailed(System.Exception failure)
        {
            if (failure is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 }) return;
            var dialog = new Controls.ConfirmDialog(Services.AppInfo.DisplayName,
                string.Format(_host.Loc("Str_About_UpdateHandoffFailed"), failure.Message),
                _host.Loc("Str_Btn_Open"), _host.Loc("Str_Btn_Cancel")) { Owner = _host.Window };
            dialog.ShowDialog();
            if (dialog.Confirmed) Services.WebLink.Open(Services.UpdateService.ReleasesUrl);
        }

        /// <summary>The update closes KillerShot, so it goes through the same checks as Exit first: unsaved
        /// edits, a running recording and captures still waiting to be saved.</summary>
        partial void ConfirmUpdateShutdown(ref bool proceed) => proceed &= AllowsShutdown();

        internal static bool AllowsShutdown() => App.Instance.CanExitForUpdate();

        partial void ShutdownForUpdate(ref bool handled)
        {
            handled = true;
            if (App.Instance.ExitForUpdate()) return;
#if WINDOWS
            // Off this thread, because ending the waiting copy can take a moment. The button comes back once it's gone.
            if (Services.SelfUpdate.Pending is { } waiting) System.Threading.Tasks.Task.Run(waiting.Cancel);
#endif
        }
    }
}
