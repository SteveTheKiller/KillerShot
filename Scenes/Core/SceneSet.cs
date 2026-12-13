using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KillerShot.Scenes;

/// <summary>All of the user's scenes, kept in one JSON file.</summary>
internal sealed class SceneSet
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public List<Scene> Scenes { get; set; } = [];
    public string CurrentId { get; set; } = "";
    public SceneTransition Transition { get; set; }

    [JsonIgnore] internal Scene? Current => Scenes.Find(s => s.Id == CurrentId) ?? Scenes.FirstOrDefault();

    /// <summary>Reads the file. No file means no scenes. A damaged one is copied aside first, so the
    /// next save does not destroy what could still be rescued from it.</summary>
    internal static SceneSet Load(string file)
    {
        string text;
        try { text = File.ReadAllText(file); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        SceneSet? set = null;
        try { set = JsonSerializer.Deserialize<SceneSet>(text, Json); }
        catch (JsonException) { }
        if (set == null)
        {
            try { File.WriteAllText(file + ".damaged", text); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return new();
        }
        set.Scenes = [.. (set.Scenes ?? []).Where(s => s != null)];
        foreach (var scene in set.Scenes)
        {
            scene.Sources = [.. (scene.Sources ?? []).Where(s => s != null)];
            foreach (var source in scene.Sources) source.Effects ??= [];
        }
        return set;
    }

    /// <summary>Writes beside the file and then swaps, so a crash part way leaves the old one whole.</summary>
    internal void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string next = file + ".new";
        File.WriteAllText(next, JsonSerializer.Serialize(this, Json));
        File.Move(next, file, overwrite: true);
    }
}
