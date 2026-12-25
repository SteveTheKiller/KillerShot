namespace KillerShot.Scenes;

/// <summary>What a webcam's exposure can be fixed at. One more doubles the time each picture gets: 0 is a
/// second, -6 is 1/64 of one. Windows counts this way.</summary>
/// <param name="Usual">What the webcam's maker chose.</param>
internal sealed record CameraExposure(double Least, double Most, double Step, double Usual)
{
    /// <summary>The value the webcam can take that is closest to this one.</summary>
    internal double Nearest(double value) =>
        Math.Clamp(Least + Math.Round((Math.Clamp(value, Least, Most) - Least) / Step) * Step, Least, Most);

    // Linux counts the time itself, in tenths of a millisecond.

    internal static CameraExposure FromTenths(int least, int most, int usual)
    {
        static double Of(int tenths) => Math.Log2(Math.Max(1, tenths) / 10000.0);
        return new(Of(least), Of(most), 0.25, Of(Math.Clamp(usual, least, most)));
    }

    internal static int ToTenths(double value) => (int)Math.Round(Math.Pow(2, value) * 10000);
}
