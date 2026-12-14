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

    /// <summary>Adds a scene at the end and shows it.</summary>
    internal void Add(Scene scene)
    {
        Scenes.Add(scene);
        CurrentId = scene.Id;
    }

    /// <summary>Puts a picture on top of the scene that is showing, or in a scene of its own.</summary>
    internal SceneSource AddPicture(string file, bool newScene)
    {
        if (newScene || Current == null) Add(new Scene { Name = NameFor(Path.GetFileNameWithoutExtension(file)) });
        var scene = Current!;
        var place = SceneLayouts.PlaceFor(SourceKind.Picture, scene);
        // Several at once lie like a fanned stack, so each one can be seen and picked up.
        while (place.X < 0.36 && scene.Sources.Any(s => s.Place == place)) place = place with { X = place.X + 0.04, Y = place.Y + 0.04 };
        var source = new SceneSource { Kind = SourceKind.Picture, Target = file, Place = place };
        scene.Sources.Add(source);
        return source;
    }

    /// <summary>Deletes a scene. If it was showing, the one that takes its place shows instead.</summary>
    internal void Remove(string id)
    {
        int at = Scenes.FindIndex(s => s.Id == id);
        if (at < 0) return;
        bool showing = Current?.Id == id;
        Scenes.RemoveAt(at);
        if (showing) CurrentId = Scenes.Count == 0 ? "" : Scenes[Math.Min(at, Scenes.Count - 1)].Id;
    }

    internal void Move(string id, int to)
    {
        int at = Scenes.FindIndex(s => s.Id == id);
        if (at < 0) return;
        var scene = Scenes[at];
        Scenes.RemoveAt(at);
        Scenes.Insert(Math.Clamp(to, 0, Scenes.Count), scene);
    }

    /// <summary>The wanted name, with a number after it when a scene already has it.</summary>
    internal string NameFor(string wanted)
    {
        string name = wanted;
        for (int n = 2; Scenes.Any(s => s.Name == name); n++) name = wanted + " " + n;
        return name;
    }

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
