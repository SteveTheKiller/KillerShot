namespace KillerShot.Services;

public enum RenderChoice { Auto, Hardware, Software }

/// <summary>
/// Hardware or software rendering, chosen in About. Avalonia picks its renderer once, before the
/// first window, so Program reads the choice at startup and a change takes effect on the next start.
/// Auto draws in software, as the family's other Linux apps do; Hardware asks for OpenGL and falls
/// back to software when the driver has none.
/// </summary>
internal static class RenderModeService
{
    public static RenderChoice Choice =>
        Enum.TryParse<RenderChoice>(Settings.Get("RenderMode"), out var c) && Enum.IsDefined(c) ? c : RenderChoice.Auto;

    public static bool UsesSoftware(RenderChoice choice) => choice != RenderChoice.Hardware;

    /// <summary>Program has already applied the stored choice; nothing changes in a running app.</summary>
    public static void Apply() { }

    public static void Set(RenderChoice choice) => Settings.Set("RenderMode", choice.ToString());
}
