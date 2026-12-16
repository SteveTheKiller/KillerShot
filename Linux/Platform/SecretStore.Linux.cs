using System.Security.Cryptography;
using Tmds.DBus.Protocol;

namespace KillerShot.Services;

/// <summary>
/// The desktop's keyring (GNOME Keyring, KWallet and the others behind org.freedesktop.secrets),
/// holding the keys that seal KillerShot's library keys on Linux, as the Windows account's
/// DPAPI does on Windows. Each wrap key is its own keyring item, found by a wrap id the sealed
/// file names, and an item is never replaced, so a new key can never strand an older file.
/// Every failure is a CryptographicException, the same thing an unreadable DPAPI blob throws,
/// so the library treats a missing, locked or refused keyring as a key it cannot read and never
/// as a library that does not exist yet. The calls run off the calling thread because the
/// keyring may ask the person to unlock it, and that answer arrives as a D-Bus signal. The
/// session is the plain one: the secret crosses only the person's own session bus.
/// </summary>
internal static class SecretStore
{
    private const string Bus = "org.freedesktop.secrets", Root = "/org/freedesktop/secrets";
    private const string ServiceInterface = "org.freedesktop.Secret.Service", CollectionInterface = "org.freedesktop.Secret.Collection";
    private const string ItemInterface = "org.freedesktop.Secret.Item", PromptInterface = "org.freedesktop.Secret.Prompt";
    private const string Application = "KillerShot", Purpose = "library-key-wrap";

    private static readonly Dictionary<string, byte[]> Known = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    /// <summary>The wrap key with this id. Throws CryptographicException when the keyring is
    /// missing, locked and not unlocked, or holds no such key.</summary>
    public static byte[] Find(string wrapId)
    {
        lock (Gate) if (Known.TryGetValue(wrapId, out var cached)) return cached;
        byte[] key = Run(async bus =>
        {
            var session = await OpenSession(bus);
            var items = await Unlocked(bus, new() { ["application"] = Application, ["purpose"] = Purpose, ["wrap-id"] = wrapId });
            if (items.Length == 0) throw new CryptographicException("The keyring holds no key for this library.");
            return await GetSecret(bus, items[0], session);
        });
        if (key.Length != 32) throw new CryptographicException("The keyring's key for this library is not a key.");
        lock (Gate) Known[wrapId] = key;
        return key;
    }

    /// <summary>The wrap key new seals use, made and stored the first time there is none.</summary>
    public static (string WrapId, byte[] Key) Current()
    {
        lock (Gate) if (Known.Count > 0) { var first = Known.First(); return (first.Key, first.Value); }
        var (id, key) = Run(async bus =>
        {
            var session = await OpenSession(bus);
            foreach (var item in await Unlocked(bus, new() { ["application"] = Application, ["purpose"] = Purpose }))
            {
                if (await WrapIdOf(bus, item) is not { } existing) continue;
                byte[] secret = await GetSecret(bus, item, session);
                if (secret.Length == 32) return (existing, secret);
            }
            string newId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            byte[] newKey = RandomNumberGenerator.GetBytes(32);
            await Store(bus, session, newId, newKey);
            return (newId, newKey);
        });
        lock (Gate) Known[id] = key;
        return (id, key);
    }

    private static T Run<T>(Func<DBusConnection, Task<T>> work)
    {
        try
        {
            return Task.Run(async () =>
            {
                var bus = DBusConnection.Session;
                await bus.ConnectAsync().ConfigureAwait(false);
                return await work(bus).ConfigureAwait(false);
            }).GetAwaiter().GetResult();
        }
        catch (CryptographicException) { throw; }
        catch (Exception error) { throw new CryptographicException("The desktop keyring could not be reached: " + error.Message, error); }
    }

    private delegate void Body(ref MessageWriter w);

    /// <summary>One method call to the keyring. The writer cannot outlive an await, so it is made and finished here.</summary>
    private static MessageBuffer Call(DBusConnection bus, string path, string iface, string member, string? signature, Body? body = null)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Bus, path, iface, member, signature, MessageFlags.None);
            body?.Invoke(ref w);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    private static Task<ObjectPath> OpenSession(DBusConnection bus) =>
        bus.CallMethodAsync(Call(bus, Root, ServiceInterface, "OpenSession", "sv", (ref MessageWriter w) =>
        {
            w.WriteString("plain");
            w.WriteVariantString("");
        }), static (m, _) =>
        {
            var r = m.GetBodyReader();
            r.ReadVariantValue();
            return r.ReadObjectPath();
        }, null);

    /// <summary>The items with these attributes, unlocking the locked ones, which may ask the person.</summary>
    private static async Task<ObjectPath[]> Unlocked(DBusConnection bus, Dictionary<string, string> attributes)
    {
        var (unlocked, locked) = await bus.CallMethodAsync(Call(bus, Root, ServiceInterface, "SearchItems", "a{ss}", (ref MessageWriter w) =>
        {
            var start = w.WriteDictionaryStart();
            foreach (var (name, value) in attributes)
            {
                w.WriteDictionaryEntryStart();
                w.WriteString(name);
                w.WriteString(value);
            }
            w.WriteDictionaryEnd(start);
        }), static (m, _) =>
        {
            var r = m.GetBodyReader();
            return (r.ReadArrayOfObjectPath(), r.ReadArrayOfObjectPath());
        }, null).ConfigureAwait(false);
        return locked.Length == 0 ? unlocked : unlocked.Concat(await Unlock(bus, locked).ConfigureAwait(false)).ToArray();
    }

    /// <summary>Unlocks what it can, asking the person when the keyring wants a password.</summary>
    private static async Task<ObjectPath[]> Unlock(DBusConnection bus, ObjectPath[] objects)
    {
        var (unlocked, prompt) = await bus.CallMethodAsync(Call(bus, Root, ServiceInterface, "Unlock", "ao",
            (ref MessageWriter w) => w.WriteArray(objects)), static (m, _) =>
        {
            var r = m.GetBodyReader();
            return (r.ReadArrayOfObjectPath(), r.ReadObjectPath());
        }, null).ConfigureAwait(false);
        if (prompt.ToString() == "/") return unlocked;
        var result = await Prompt(bus, prompt).ConfigureAwait(false);
        return unlocked.Concat(result.Type == VariantValueType.Array ? result.GetArray<ObjectPath>() : []).ToArray();
    }

    /// <summary>Shows the keyring's own prompt and waits for its answer; a dismissed prompt is a refusal.</summary>
    private static async Task<VariantValue> Prompt(DBusConnection bus, ObjectPath prompt)
    {
        var done = new TaskCompletionSource<VariantValue>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await bus.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Path = prompt.ToString(), Interface = PromptInterface, Member = "Completed" },
            static (m, _) => { var r = m.GetBodyReader(); return (r.ReadBool(), r.ReadVariantValue()); },
            (Exception? lost, (bool Dismissed, VariantValue Result) answer, object? _, object? _) =>
            {
                if (lost != null) done.TrySetException(lost);
                else if (answer.Dismissed) done.TrySetException(new CryptographicException("The keyring prompt was dismissed."));
                else done.TrySetResult(answer.Result);
            }, null, null, false, ObserverFlags.None).ConfigureAwait(false);
        await bus.CallMethodAsync(Call(bus, prompt.ToString(), PromptInterface, "Prompt", "s", (ref MessageWriter w) => w.WriteString(""))).ConfigureAwait(false);
        return await done.Task.ConfigureAwait(false);
    }

    private static Task<byte[]> GetSecret(DBusConnection bus, ObjectPath item, ObjectPath session) =>
        bus.CallMethodAsync(Call(bus, item.ToString(), ItemInterface, "GetSecret", "o", (ref MessageWriter w) => w.WriteObjectPath(session)),
            static (m, _) =>
            {
                var r = m.GetBodyReader();
                r.AlignStruct();
                r.ReadObjectPath();
                r.ReadArrayOfByte();
                return r.ReadArrayOfByte();
            }, null);

    private static async Task<string?> WrapIdOf(DBusConnection bus, ObjectPath item)
    {
        var attributes = await bus.CallMethodAsync(Call(bus, item.ToString(), "org.freedesktop.DBus.Properties", "Get", "ss", (ref MessageWriter w) =>
        {
            w.WriteString(ItemInterface);
            w.WriteString("Attributes");
        }), static (m, _) => m.GetBodyReader().ReadVariantValue().GetDictionary<string, string>(), null).ConfigureAwait(false);
        return attributes.TryGetValue("wrap-id", out var id) && id.Length == 32 ? id : null;
    }

    /// <summary>Stores a new wrap key in the default keyring, made if the desktop has none yet.</summary>
    private static async Task Store(DBusConnection bus, ObjectPath session, string wrapId, byte[] key)
    {
        var collection = await bus.CallMethodAsync(Call(bus, Root, ServiceInterface, "ReadAlias", "s", (ref MessageWriter w) => w.WriteString("default")),
            static (m, _) => m.GetBodyReader().ReadObjectPath(), null).ConfigureAwait(false);
        if (collection.ToString() == "/")
        {
            var (made, madePrompt) = await bus.CallMethodAsync(Call(bus, Root, ServiceInterface, "CreateCollection", "a{sv}s", (ref MessageWriter w) =>
            {
                w.WriteDictionary(new Dictionary<string, VariantValue> { [CollectionInterface + ".Label"] = VariantValue.String("Login") });
                w.WriteString("default");
            }), static (m, _) =>
            {
                var r = m.GetBodyReader();
                return (r.ReadObjectPath(), r.ReadObjectPath());
            }, null).ConfigureAwait(false);
            collection = madePrompt.ToString() == "/" ? made : (await Prompt(bus, madePrompt).ConfigureAwait(false)).GetObjectPath();
        }
        await Unlock(bus, [collection]).ConfigureAwait(false);

        var attributes = new Dict<string, string> { ["application"] = Application, ["purpose"] = Purpose, ["wrap-id"] = wrapId };
        var (_, prompt) = await bus.CallMethodAsync(Call(bus, collection.ToString(), CollectionInterface, "CreateItem", "a{sv}(oayays)b", (ref MessageWriter w) =>
        {
            w.WriteDictionary(new Dictionary<string, VariantValue>
            {
                [ItemInterface + ".Label"] = VariantValue.String("KillerShot library key"),
                [ItemInterface + ".Attributes"] = attributes.AsVariantValue(),
            });
            w.WriteStructureStart();
            w.WriteObjectPath(session);
            w.WriteArray(Array.Empty<byte>());
            w.WriteArray(key);
            w.WriteString("application/octet-stream");
            w.WriteBool(false);   // never replace: an item with these attributes stays as it is
        }), static (m, _) =>
        {
            var r = m.GetBodyReader();
            return (r.ReadObjectPath(), r.ReadObjectPath());
        }, null).ConfigureAwait(false);
        if (prompt.ToString() != "/") await Prompt(bus, prompt).ConfigureAwait(false);
    }
}
