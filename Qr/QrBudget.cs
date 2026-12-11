using System.Diagnostics;

namespace KillerTools.Qr;

/// <summary>The caller's cancellation plus a deadline the reader checks itself. A CancelAfter timer cannot fire
/// while single-threaded WebAssembly is busy, so the reader reads the clock at the same points it checks the token.</summary>
internal readonly struct QrBudget(CancellationToken cancellationToken, long deadline)
{
    public static QrBudget Start(CancellationToken cancellationToken, TimeSpan limit) =>
        new(cancellationToken, Stopwatch.GetTimestamp() + (long)(limit.TotalSeconds * Stopwatch.Frequency));

    public void Check()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Stopwatch.GetTimestamp() > deadline) throw new OperationCanceledException("The QR reading budget ran out.");
    }
}
