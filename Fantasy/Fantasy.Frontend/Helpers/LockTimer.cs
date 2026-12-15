namespace Fantasy.Frontend.Helpers;

/// <summary>
/// Avisa cuando llega el bloqueo del siguiente partido (10 minutos antes).
/// </summary>
public sealed class LockTimer : IDisposable
{
    private static readonly TimeSpan LockBefore = TimeSpan.FromMinutes(10);

    private CancellationTokenSource? _cancellation;

    public static bool IsLocked(DateTime matchDate) => matchDate.ToLocalTime() - DateTime.Now <= LockBefore;

    public void Schedule(IEnumerable<DateTime> matchDates, Func<Task> onLock)
    {
        Dispose();
        var pending = matchDates.Where(x => !IsLocked(x)).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        _ = WaitAsync(pending.Min().ToLocalTime() - LockBefore, onLock, _cancellation.Token);
    }

    public void Dispose()
    {
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
    }

    private static async Task WaitAsync(DateTime lockAt, Func<Task> onLock, CancellationToken token)
    {
        try
        {
            // En tramos cortos: el navegador frena los temporizadores de pestañas en segundo plano.
            while (DateTime.Now < lockAt)
            {
                var remaining = lockAt - DateTime.Now + TimeSpan.FromMilliseconds(250);
                await Task.Delay(remaining < TimeSpan.FromSeconds(30) ? remaining : TimeSpan.FromSeconds(30), token);
            }
            await onLock();
        }
        catch (OperationCanceledException)
        {
        }
    }
}
