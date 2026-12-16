using System.Text.Json.Serialization;
using KillerTools.Qr;
using KillerShot.Scenes;
using KillerShot.Services;
namespace KillerFamily.Compat;

/// <summary>Every type the app saves. Native builds cannot work these out at run time.</summary>
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(KillerShot.Files.FilesWorkspace.Session))]
[JsonSerializable(typeof(SceneSet))]
[JsonSerializable(typeof(WindowTarget))]
[JsonSerializable(typeof(CaptureLibrary.RenameJournal))]
[JsonSerializable(typeof(QrResult[]))]
[JsonSerializable(typeof(IReadOnlyList<QrResult>))]
[JsonSerializable(typeof(UninstallWorkflow.Receipt))]
internal sealed partial class SavedTypes : JsonSerializerContext;
