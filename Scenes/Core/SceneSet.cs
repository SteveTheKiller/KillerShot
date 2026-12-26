using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KillerShot.Scenes;

/// <summary>All of the user's scenes, kept in one JSON file.</summary>
internal sealed class SceneSet
{
    // Every choice a scene saves is written as its name. Each is listed, because a native build can't look them up.
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters =
        {
            new JsonStringEnumConverter<SourceKind>(), new JsonStringEnumConverter<SourceFit>(), new JsonStringEnumConverter<SourceShape>(),
            new JsonStringEnumConverter<TextFace>(), new JsonStringEnumConverter<TextAlign>(), new JsonStringEnumConverter<SceneTransition>(),
        },
    };

    public List<Scene> Scenes { get; set; } = [];
    public string CurrentId { get; set; } = "";
    public SceneTransition Transition { get; set; }
    /// <summary>The webcams with a fixed exposure, by what a source keeps to find them. It belongs to the
    /// webcam, so every scene that shows it has the same one.</summary>
    public Dictionary<string, double> Exposures { get; set; } = [];
    private bool _unread;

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
        // Held open by a sync client or scanner, or not ours to read: start empty, and keep the file
        // from being saved over until a copy of it is set aside (Save).
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new() { _unread = true }; }
        SceneSet? set = null;
        try { set = JsonSerializer.Deserialize<SceneSet>(text, Json); }
        catch (JsonException) { }
        if (set == null)
        {
            try { File.WriteAllText(file + ".damaged", text); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return new();
        }
        // An explicit null in the file overrides each default, and the page draws and looks up by these,
        // so every text gets back its default and every id is present and unique.
        var defaults = new SceneSource();
        var ids = new HashSet<string>();
        string Fresh(string? id) => !string.IsNullOrEmpty(id) && ids.Add(id) ? id : Add(Guid.NewGuid().ToString("N"));
        string Add(string id) { ids.Add(id); return id; }
        set.CurrentId ??= "";
        set.Exposures ??= [];
        set.Scenes = [.. (set.Scenes ?? []).Where(s => s != null)];
        foreach (var scene in set.Scenes)
        {
            scene.Id = Fresh(scene.Id);
            scene.Name ??= "";
            scene.Sources = [.. (scene.Sources ?? []).Where(s => s != null)];
            foreach (var source in scene.Sources)
            {
                source.Id = Fresh(source.Id);
                source.Target ??= defaults.Target;
                source.Text ??= defaults.Text;
                source.Font ??= defaults.Font;
                source.Color ??= defaults.Color;
                source.OutlineColor ??= defaults.OutlineColor;
                source.Caption ??= defaults.Caption;
                source.BorderColor ??= defaults.BorderColor;
                source.Effects ??= [];
            }
        }
        return set;
    }

    /// <summary>Writes beside the file and then swaps, so a crash part way leaves the old one whole.</summary>
    internal void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // The file could not be read at load: copy it aside first, or let this save fail and try again.
        if (_unread)
        {
            if (File.Exists(file)) File.Copy(file, file + ".unread", overwrite: true);
            _unread = false;
        }
        string next = file + ".new";
        File.WriteAllText(next, JsonSerializer.Serialize(this, Json));
        File.Move(next, file, overwrite: true);
    }
}
