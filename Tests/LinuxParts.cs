using System.Reflection;
using System.Runtime.CompilerServices;

/// <summary>Reaches into the built app for the Linux tests. A part the app no longer has stops the test, which names it.</summary>
internal static class Parts
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static T Need<T>(T? value, [CallerArgumentExpression(nameof(value))] string what = "") where T : class =>
        value ?? throw new InvalidOperationException("The test needs this and didn't find it: " + what);

    /// <summary>Runs a method of an object.</summary>
    public static object? Run(object on, string name, params object?[] with) => Method(on.GetType(), name).Invoke(on, with);
    /// <summary>Runs a static method.</summary>
    public static object? RunStatic(Type type, string name, params object?[] with) => Method(type, name).Invoke(null, with);
    /// <summary>What a property or a field holds.</summary>
    public static object Get(object on, string name) => Read(on.GetType(), name, on);
    /// <summary>The same, or null when it holds nothing.</summary>
    public static object? Try(object on, string name) => Need(on.GetType().GetProperty(name, All), $"{on.GetType().Name}.{name}").GetValue(on);
    public static object GetStatic(Type type, string name) => Read(type, name, null);
    public static void Set(object on, string name, object? value) => Write(on.GetType(), name, on, value);
    public static void SetStatic(Type type, string name, object? value) => Write(type, name, null, value);

    /// <summary>What the F1 list in a window says: its texts, and each shortcut as a screen reader gets it. A shortcut is drawn as one
    /// piece per key.</summary>
    public static List<string> Listed(object window)
    {
        var all = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants((Avalonia.Controls.Control)Get(window, "KsListHost")).ToList();
        return all.OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text ?? t.Inlines?.Text ?? "")
            .Concat(all.OfType<Avalonia.Controls.Control>().Where(c => c.GetType().Name == "PaperKey").Select(c => Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(c).GetName() ?? "")).ToList();
    }

    private static MethodInfo Method(Type type, string name) => Need(type.GetMethod(name, All), $"{type.Name}.{name}");
    private static object Read(Type type, string name, object? on) =>
        Need(type.GetProperty(name, All) is { } property ? property.GetValue(on) : Need(type.GetField(name, All), $"{type.Name}.{name}").GetValue(on), $"the value of {type.Name}.{name}");
    /// <summary>The nearest one, where a type has a property of its own under a name it also inherits (a window's Owner).</summary>
    private static PropertyInfo? Property(Type? type, string name)
    {
        for (; type != null; type = type.BaseType)
            if (type.GetProperty(name, All | BindingFlags.DeclaredOnly) is { } own) return own;
        return null;
    }
    private static void Write(Type type, string name, object? on, object? value)
    {
        // A private setter is only there on the type that has it, not on the ones made from it.
        if (Property(type, name) is { } property) (property.CanWrite ? property : Need(property.DeclaringType?.GetProperty(name, All), name)).SetValue(on, value);
        else Need(type.GetField(name, All), $"{type.Name}.{name}").SetValue(on, value);
    }
}
