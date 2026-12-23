using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Serialization;

// Every type the Linux build reads or writes as JSON has a line in Linux/SavedTypes.cs. One without a line still builds and
// throws when somebody saves or opens it. It reads the calls out of the built app and starts nothing, so it runs on Windows too:
//   dotnet LinuxSavedTypes.dll <folder with the Linux build's KillerShot.dll>
internal static class Program
{
    private const int GenericCalls = 0x2B000000;   // the table of generic methods a program calls, each with its types filled in

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(folder, name.Name + ".dll") is var file && File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        var saved = (JsonSerializerContext)Parts.GetStatic(Parts.Need(app.GetType("KillerFamily.Compat.SavedTypes")), "Default");

        var types = new SortedDictionary<string, Type>(StringComparer.Ordinal);
        for (int row = 1; Call(app.ManifestModule, row, out var call); row++)
            if (call is { DeclaringType: { Name: "JsonSerializer" }, ContainsGenericParameters: false }
                && !call.GetParameters().Any(p => p.ParameterType.Name.StartsWith("JsonTypeInfo", StringComparison.Ordinal)))
                foreach (var type in call.GetGenericArguments()) types[type.ToString()] = type;

        int failed = 0;
        foreach (var (name, type) in types)
        {
            bool listed = saved.GetTypeInfo(type) != null;
            Console.WriteLine($"{(listed ? "PASS" : "FAIL")} {name}{(listed ? "" : " has no line in Linux/SavedTypes.cs")}");
            if (!listed) failed++;
        }
        if (types.Count == 0) { Console.WriteLine("FAIL found no JSON call in the app"); failed++; }
        Console.WriteLine(failed == 0 ? $"PASS all {types.Count} saved types are listed" : $"FAIL {failed}");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>One generic call of the app, or null for one inside a generic method, whose types are only known where that is called.</summary>
    private static bool Call(Module module, int row, out MethodBase? call)
    {
        call = null;
        try { call = module.ResolveMethod(GenericCalls | row); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
        catch (ArgumentException e) when (e.InnerException is BadImageFormatException) { return true; }
    }
}
