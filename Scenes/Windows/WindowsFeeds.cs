namespace KillerShot.Scenes;

/// <summary>The live pictures Windows can give a scene.</summary>
internal static class WindowsFeeds
{
    /// <summary>The feed for a source, or null for text, which is drawn rather than read.</summary>
    internal static SceneFeed? Open(SceneSource source) => source.Kind switch
    {
        SourceKind.Screen => ScreenFeed.Monitor(source.Target),
        SourceKind.Region => ScreenFeed.Region(source.Target),
        SourceKind.Window => new WindowFeed(source.Target),
        SourceKind.Webcam => new WebcamFeed(source.Target),
        SourceKind.Picture => new PictureFeed(source.Target),
        _ => null,
    };
}
