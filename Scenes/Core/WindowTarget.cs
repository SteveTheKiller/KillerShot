using System.Text.Json;

namespace KillerShot.Scenes;

/// <summary>Which window a source shows. The handle and process only mean something until the
/// program closes, so the rest is kept to find the window again another day.</summary>
internal sealed record WindowTarget(string Process, string Class, string Title, long Handle, int ProcessId)
{
    public override string ToString() => JsonSerializer.Serialize(this);

    internal static WindowTarget? Parse(string text)
    {
        try { return JsonSerializer.Deserialize<WindowTarget>(text); }
        catch (JsonException) { return null; }
    }

    /// <summary>The window among the open ones, or null. A window that was closed is never replaced
    /// by a different one of the same program, which could put something private on the camera.</summary>
    internal WindowTarget? Find(IReadOnlyCollection<WindowTarget> open)
    {
        var same = open.Where(w => w.Process == Process && w.Class == Class).ToList();
        if (same.Find(w => w.Handle == Handle && w.ProcessId == ProcessId) is { } itself) return itself;
        if (same.Find(w => w.Title == Title) is { } titled) return titled;
        return same.Count == 1 && same[0].ProcessId != ProcessId ? same[0] : null;
    }
}
