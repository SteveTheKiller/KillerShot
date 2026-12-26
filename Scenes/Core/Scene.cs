namespace KillerShot.Scenes;

// Scenes for the virtual camera and scene recordings. Everything under Scenes/Core is plain .NET:
// no WPF and no Windows types, so the Linux version can use it unchanged.

/// <summary>What a source shows.</summary>
internal enum SourceKind { Screen, Window, Region, Webcam, Picture, Text }

/// <summary>How a source meets its place: fill it and lose the edges, or show all of it.</summary>
internal enum SourceFit { Fill, Whole }

/// <summary>The outline a source is cut to. A circle takes the short side of its place.</summary>
internal enum SourceShape { Rectangle, Rounded, Circle }

/// <summary>The lettering of a text source: the hand-drawn headline face or the plain one.</summary>
internal enum TextFace { Headline, Plain }

internal enum TextAlign { Center, Left, Right }

/// <summary>A place in the picture, as fractions of its width and height, so a scene looks the
/// same at any output size.</summary>
internal readonly record struct SceneRect(double X, double Y, double Width, double Height)
{
    internal static readonly SceneRect Full = new(0, 0, 1, 1);
}

/// <summary>One thing in a scene: a monitor, a webcam, a line of text and so on.</summary>
internal sealed class SceneSource
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public SourceKind Kind { get; set; }
    /// <summary>Which monitor, window, region, webcam or picture file. Empty means the usual one.</summary>
    public string Target { get; set; } = "";
    /// <summary>What a text source says. It is drawn as large as fits its place.</summary>
    public string Text { get; set; } = "";
    public TextFace Face { get; set; }
    /// <summary>Another font than Face: an installed one by its name, or one of the app's own with a # before it. Empty means
    /// Face. It isn't a value of Face, because an earlier version can't read a scenes file with a face it doesn't know.</summary>
    public string Font { get; set; } = "";
    public bool Bold { get; set; }
    public TextAlign Align { get; set; }
    /// <summary>The text's color, as #RRGGBB.</summary>
    public string Color { get; set; } = "#FFFFFF";
    /// <summary>A line around the letters.</summary>
    public bool Outline { get; set; }
    /// <summary>The outline's color, as #RRGGBB.</summary>
    public string OutlineColor { get; set; } = "#000000";
    /// <summary>How far the outline reaches past the letters, in lines of a 1080 line picture.</summary>
    public double OutlineWidth { get; set; } = UsualOutline;
    internal const double UsualOutline = 6, WidestOutline = 30;
    /// <summary>A soft shadow below and to the right of the letters.</summary>
    public bool Shadow { get; set; }
    /// <summary>A dark plate behind the text, so it reads over any picture.</summary>
    public bool Plate { get; set; }
    /// <summary>A line of text along the foot of the source, such as a name under a webcam.</summary>
    public string Caption { get; set; } = "";
    public SceneRect Place { get; set; } = SceneRect.Full;
    public bool Visible { get; set; } = true;
    public SourceFit Fit { get; set; }
    public SourceShape Shape { get; set; }
    public bool Border { get; set; }
    /// <summary>The border's color, as #RRGGBB.</summary>
    public string BorderColor { get; set; } = "#FFFFFF";
    /// <summary>How wide the border is, in lines of a 1080 line picture.</summary>
    public double BorderWidth { get; set; } = UsualBorder;
    internal const double UsualBorder = 4, WidestBorder = 40;
    /// <summary>Swaps left and right.</summary>
    public bool Mirror { get; set; }
    /// <summary>The effects in use and how strong each is, by the name in SourceEffects.All.</summary>
    public Dictionary<string, double> Effects { get; set; } = [];

    /// <summary>KillerShot draws this one itself: text, and a picture nobody has chosen yet.</summary>
    internal bool IsDrawn => Kind == SourceKind.Text || this is { Kind: SourceKind.Picture, Target: "" };

    /// <summary>A copy with the same Id, so one thread can draw it while another edits this one.</summary>
    internal SceneSource Copy()
    {
        var copy = (SceneSource)MemberwiseClone();
        copy.Effects = new(Effects);
        return copy;
    }

    /// <summary>The same source again, as one of its own.</summary>
    internal SceneSource Duplicate()
    {
        var copy = Copy();
        copy.Id = Guid.NewGuid().ToString("N");
        return copy;
    }
}

/// <summary>A named arrangement of sources, from the back of the picture to the front.</summary>
internal sealed class Scene
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public List<SceneSource> Sources { get; set; } = [];

    /// <summary>The visible sources nearer to the front than this one.</summary>
    internal IEnumerable<SceneSource> InFrontOf(SceneSource source) => Sources.SkipWhile(s => s != source).Skip(1).Where(s => s.Visible);

    internal Scene Copy() => new() { Id = Id, Name = Name, Sources = [.. Sources.Select(s => s.Copy())] };

    /// <summary>The same arrangement as a scene of its own.</summary>
    internal Scene Duplicate(string name) => new() { Name = name, Sources = [.. Sources.Select(s => s.Duplicate())] };
}
