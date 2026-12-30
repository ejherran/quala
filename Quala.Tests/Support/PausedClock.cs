// SPDX-License-Identifier: GPL-3.0-or-later
namespace Quala.Tests;

// Pause a single period lookup inside a real counter transaction.
sealed class PausedClock(int? uiThread = null, int pauseAt = 1) : TimeProvider, IDisposable
{
    int lookups;
    readonly ManualResetEventSlim release = new();
    readonly TaskCompletionSource<bool> entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<bool> Entered => entered.Task;
    public void Resume() => release.Set();

    public override DateTimeOffset GetUtcNow()
    {
        bool onUi = Environment.CurrentManagedThreadId == uiThread;
        if (Interlocked.Increment(ref lookups) == pauseAt && entered.TrySetResult(onUi) &&
            !onUi && !release.Wait(TimeSpan.FromSeconds(10)))
            throw new TimeoutException("La prueba no desbloqueó el contador.");
        return DateTimeOffset.UtcNow;
    }

    public void Dispose() => release.Dispose();
}
