namespace KillerShot.Scenes;

/// <param name="Target">What a source keeps to find this webcam again.</param>
internal sealed record Webcam(string Name, string Target);

internal enum CameraState { Off, Starting, On, Stopping }
