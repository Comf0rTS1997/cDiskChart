using System.Runtime.ExceptionServices;

namespace cDiskChart.Mvvm;

public static class MvvmTaskExtensions
{
    /// <summary>Fire-and-forget tasks would otherwise lose their failures silently.</summary>
    public static void FireAndSurface(this Task task)
    {
        var context = SynchronizationContext.Current;
        task.ContinueWith(
            completed => Surface(ExceptionDispatchInfo.Capture(completed.Exception!.GetBaseException()), context),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    /// <summary>A background failure must reach a handler that shows it, never vanish.</summary>
    internal static void Surface(ExceptionDispatchInfo failure, SynchronizationContext? context)
    {
        if (context is not null)
        {
            context.Post(_ => failure.Throw(), null);
            return;
        }

        // Nothing would observe the fault without a UI context, so it ends the process loudly.
        ThreadPool.QueueUserWorkItem(_ => failure.Throw());
    }
}
