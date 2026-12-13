namespace KillerShot.Scenes;

/// <summary>Turns each source's caption into a line of text over the foot of that source.</summary>
internal static class SceneCaptions
{
    /// <summary>The scene as it is drawn. The one it is given stays as it was.</summary>
    internal static Scene Lay(Scene scene)
    {
        var drawn = scene.Copy();
        for (int i = drawn.Sources.Count - 1; i >= 0; i--)
        {
            var source = drawn.Sources[i];
            if (!source.Visible || source.Kind == SourceKind.Text || string.IsNullOrWhiteSpace(source.Caption)) continue;
            var place = source.Place;
            double height = Math.Clamp(place.Height * 0.14, Math.Min(0.035, place.Height / 2), 0.07), gap = height * 0.5;
            // A circle is narrow at its foot, so its caption goes in the middle.
            bool round = source.Shape == SourceShape.Circle;
            drawn.Sources.Insert(i + 1, new SceneSource
            {
                Id = source.Id + ":caption",
                Kind = SourceKind.Text,
                Text = source.Caption.Trim(),
                Face = TextFace.Plain,
                Align = round ? TextAlign.Center : TextAlign.Left,
                Plate = true,
                Place = new(place.X + place.Width * 0.04, place.Y + place.Height - height - gap, place.Width * 0.92, height),
            });
        }
        return drawn;
    }
}
