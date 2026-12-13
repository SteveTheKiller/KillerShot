namespace KillerShot.Scenes;

/// <summary>The ready-made layouts on the New scene card.</summary>
internal enum SceneLayout { ScreenAndWebcam, WebcamOnly, SideBySide, ScreenOnly, Card, Empty }

/// <summary>Builds a new scene from a layout. Everything in it can be moved or changed afterward.</summary>
internal static class SceneLayouts
{
    internal static Scene Create(SceneLayout layout, string name) => new()
    {
        Name = name,
        Sources = layout switch
        {
            SceneLayout.ScreenAndWebcam => [Source(SourceKind.Screen, SceneRect.Full), Source(SourceKind.Webcam, new(0.72, 0.69, 0.25, 0.27))],
            SceneLayout.WebcamOnly => [Source(SourceKind.Webcam, SceneRect.Full)],
            SceneLayout.SideBySide => [Source(SourceKind.Screen, new(0.02, 0.17, 0.66, 0.66)), Source(SourceKind.Webcam, new(0.70, 0.17, 0.28, 0.66))],
            SceneLayout.ScreenOnly => [Source(SourceKind.Screen, SceneRect.Full)],
            // A wallpaper, a headline and a smaller line under it.
            SceneLayout.Card => [Source(SourceKind.Picture, SceneRect.Full), Source(SourceKind.Text, new(0.1, 0.36, 0.8, 0.18)), Source(SourceKind.Text, new(0.1, 0.56, 0.8, 0.08))],
            _ => [],
        },
    };

    /// <summary>Where a source lands when it is added to a scene.</summary>
    internal static SceneRect PlaceFor(SourceKind kind, Scene scene) => kind switch
    {
        SourceKind.Text => new(0.1, 0.41, 0.8, 0.18),
        _ when scene.Sources.Count == 0 => SceneRect.Full,
        SourceKind.Webcam => new(0.72, 0.69, 0.25, 0.27),
        _ => new(0.2, 0.2, 0.6, 0.6),
    };

    private static SceneSource Source(SourceKind kind, SceneRect place) => new() { Kind = kind, Place = place };
}
