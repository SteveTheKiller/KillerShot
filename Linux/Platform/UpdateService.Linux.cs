namespace KillerShot.Services;

/// <summary>
/// KillerShot's own update members on Linux. There is no Store build here. The release check is the shared one in
/// Services/UpdateService.cs; how a copy then updates (package manager command, release page) is the kit's LinuxUpdate.cs.
/// </summary>
internal static partial class UpdateService
{
    internal const string StoreChannelMessageKey = "Str_Update_StoreChannel";
    internal static bool IsStoreBuild => false;

    internal sealed class UpdateTarget
    {
        internal bool Unsupported { get; set; }
    }

    internal static UpdateTarget Target() => new();
}
