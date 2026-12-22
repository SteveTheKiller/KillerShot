using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace KillerShot.Services;

/// <summary>
/// What the desktop calls a kind of file, such as "PNG image", from shared-mime-info's own files and in the
/// desktop's language, where Windows asks the shell.
/// </summary>
internal static class MimeNames
{
    private static readonly Lazy<MimeIcons?> Types = new(MimeIcons.FromSystem);

    /// <summary>The name for a file name's type, or null when the desktop has none for it.</summary>
    internal static string? ForFile(string fileName) =>
        // The first icon name is the type itself, with its slash written as a dash.
        Types.Value?.Names(fileName) is [{ } icon, ..] && icon.IndexOf('-') is > 0 and var dash
            ? Name(icon[..dash] + "/" + icon[(dash + 1)..], CultureInfo.InstalledUICulture) : null;

    internal static string? ForFolder() => Name("inode/directory", CultureInfo.InstalledUICulture);

    /// <summary>A type's name in one language, else in English, or null when no data folder describes the type.</summary>
    internal static string? Name(string type, CultureInfo culture)
    {
        if (type.Split('/') is not [{ Length: > 0 } family, { Length: > 0 } kind] || kind.Contains("..") || family.Contains("..")) return null;
        foreach (string folder in IconTheme.DataFolders())
        {
            string file = Path.Combine(folder, "mime", family, kind + ".xml");
            if (!File.Exists(file)) continue;
            try
            {
                string? plain = null, near = null;
                foreach (var comment in XDocument.Load(file).Root!.Elements().Where(e => e.Name.LocalName == "comment"))
                {
                    if (comment.Value.Length == 0) continue;
                    string? language = comment.Attribute(XNamespace.Xml + "lang")?.Value.Replace('_', '-');
                    if (language == null) plain ??= comment.Value;
                    else if (language.Equals(culture.Name, StringComparison.OrdinalIgnoreCase)) return comment.Value;
                    else if (Near(language, culture)) near ??= comment.Value;
                }
                if ((near ?? plain) is { } name) return name;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException) { }
        }
        return null;
    }

    // Swiss German reads German, and Taiwan's Chinese the other places' with the same script. The top of every
    // language's parents is the culture with no name, which is no match.
    private static bool Near(string language, CultureInfo culture)
    {
        CultureInfo named;
        try { named = CultureInfo.GetCultureInfo(language); }
        catch (CultureNotFoundException) { return false; }
        for (var wanted = culture; wanted.Name.Length > 0; wanted = wanted.Parent)
            if (wanted.Name.Equals(named.Name, StringComparison.OrdinalIgnoreCase)
                || (wanted.Name.Contains('-') || culture.IsNeutralCulture) && wanted.Name.Equals(named.Parent.Name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
