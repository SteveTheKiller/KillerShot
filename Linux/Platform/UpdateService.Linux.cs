namespace KillerShot.Services;

/// <summary>
/// KillerShot's own update members on Linux. There is no Store build here, and a Linux copy is
/// updated by the package manager that installed it, so the About card never checks GitHub for one.
/// </summary>
internal static partial class UpdateService
{
    internal const string StoreChannelMessageKey = "Str_Update_StoreChannel";
    internal static bool IsStoreBuild => false;

    internal sealed class UpdateTarget
    {
        internal bool Unsupported { get; set; } = true;
    }

    internal static UpdateTarget Target() => new();
}
