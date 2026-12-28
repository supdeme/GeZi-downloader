using System.Threading;
using System.Threading.Tasks;

namespace GeZi.DownloadEngine.Framework;

public class PauseTokenSource
{
    private volatile TaskCompletionSource<bool> tcsPaused;

    public PauseToken Token => new PauseToken(this);
    public bool IsPaused => tcsPaused != null;

    public void Pause()
    {
        // if (tcsPause == null) tcsPause = new TaskCompletionSource<bool>();
        Interlocked.CompareExchange(ref tcsPaused, new TaskCompletionSource<bool>(), null);
    }

    public void Resume()
    {
        // we need to do this in a standard compare-exchange loop:
        while (true)
        {
            var tcs = tcsPaused;

            if (tcs == null)
                return;

            // if(tcsPaused == tcs) tcsPaused = null;
            if (Interlocked.CompareExchange(ref tcsPaused, null, tcs) == tcs)
            {
                tcs.SetResult(true);
                return;
            }
        }
    }

    internal Task WaitWhilePausedAsync()
    {
        return tcsPaused?.Task ?? Task.FromResult(true);
    }
}
