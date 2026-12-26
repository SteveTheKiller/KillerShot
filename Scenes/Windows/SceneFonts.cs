using System.Windows;
using System.Windows.Media;
using KillerShot.Services;

namespace KillerShot.Scenes;

/// <summary>A font in the panel's list. What a scene keeps is Font, or Face when Font is empty.</summary>
internal sealed class SceneFont(string name, string font, TextFace face = TextFace.Headline)
{
    private FontFamily? _family;

    public string Name { get; } = name;
    internal string Font { get; } = font;
    internal TextFace Face { get; } = face;

    /// <summary>What the list writes the name in. It's only looked up for a row that is on screen, because loading every font
    /// on a PC with thousands of them takes many seconds.</summary>
    public FontFamily Family => _family ??= SceneFonts.CanWrite(this) ? SceneFonts.FamilyOf(Font, Face) : SceneFonts.FamilyOf("", TextFace.Plain);

    /// <summary>What typing in the list looks for, and what a screen reader says.</summary>
    public override string ToString() => Name;
}

/// <summary>The fonts scene text can have: the app's own, then the installed ones.</summary>
internal static class SceneFonts
{
    private const string Punktype = "#Punktype";
    private static readonly Lazy<Task<(string[] Names, HashSet<string> Known)>> Read = new(() => Task.Run(() =>
    {
        string[] names = InstalledForTests ?? [.. Names().Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)];
        return (names, names.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }));

    /// <summary>Stands in for the installed fonts.</summary>
    internal static string[]? InstalledForTests { get; set; }

    /// <summary>The installed fonts by name, read once and away from the window. No font is loaded for it.</summary>
    internal static Task<(string[] Names, HashSet<string> Known)> Installed => Read.Value;

    internal static SceneFont[] Own(string headline, string plain) =>
        [new(headline, "", TextFace.Headline), new(plain, "", TextFace.Plain), new(Punktype[1..], Punktype)];

    /// <summary>A font as text is drawn with it. Letters it lacks, and all of them when it isn't installed, come from Plain.</summary>
    internal static FontFamily FamilyOf(string font, TextFace face)
    {
        string language = LocaleManager.LanguageTag;
        var root = new Uri("pack://application:,,,/KillerShot;component/");
#if NET48 || WINDOWS
        string plain = UiFontStack.For(language);
        return new FontFamily(root, font.Length == 0 ? face == TextFace.Headline ? UiFontStack.Heading(language) : plain
            : (font == Punktype ? "./Fonts/" + Punktype : font.Replace(",", ",,")) + ", " + plain);
#else
        var stack = UiFontStack.Family(root, font.Length == 0 && face == TextFace.Headline ? UiFontStack.Heading(language) : UiFontStack.For(language));
        if (font.Length == 0) return stack;
        if (font == Punktype) return new FontFamily("avares://KillerShot/Fonts/Punktype.ttf" + Punktype + ", " + stack);
        // Asked for a font it lacks, the system hands over another one, so the name is looked up first.
        return SystemFonts.Value.Contains(font) ? new FontFamily(font + ", " + stack) : stack;
#endif
    }

#if NET48 || WINDOWS
    // WPF lists four stand-ins of its own among the installed fonts.
    private static IEnumerable<string> Names() => Fonts.SystemFontFamilies.Select(f => f.Source)
        .Except(["Global Monospace", "Global Sans Serif", "Global Serif", "Global User Interface"]);
#else
    private static readonly Lazy<HashSet<string>> SystemFonts = new(() => Names().ToHashSet(StringComparer.OrdinalIgnoreCase));
    private static IEnumerable<string> Names() => SkiaSharp.SKFontManager.Default.GetFontFamilies();
#endif

    /// <summary>False for a font of symbols, whose own name would come out as pictures.</summary>
    internal static bool CanWrite(SceneFont font)
    {
        if (font.Font.Length == 0 || font.Font == Punktype) return true;
        try
        {
            return new Typeface(new FontFamily(font.Font), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var face)
                && font.Name.Where(char.IsLetter).All(c => face.CharacterToGlyphMap.TryGetValue(c, out _));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or System.IO.IOException or UnauthorizedAccessException) { return false; }
    }
}
