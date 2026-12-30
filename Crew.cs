using System.Collections.Concurrent;

namespace Brightness;

/// <summary>The threads that paint. Painting a picture is up to a minute of work for one core, so it's shared out, but only
/// over half of them (a quarter on battery) and at the lowest priority: whatever else the PC is doing goes first. When someone
/// just clicked for a picture and is waiting for it, it's three quarters (half on battery) at normal priority. They have
/// their own threads because the app's shared ones must stay as they are. Gone again once the picture is done.</summary>
sealed class Crew : TaskScheduler, IDisposable
{
    /// <summary>For every Parallel call while painting: keeps the work on these threads.</summary>
    public static ParallelOptions Options => (Current as Crew)?.options ?? alone;
    static readonly ParallelOptions alone = new();
    /// <summary>How many tries at a scene to make at once: several when someone is waiting and there are threads for it. Otherwise one, because the ones not needed cost work and memory.</summary>
    public static int Tries => (Current as Crew)?.tries ?? 1;

    static readonly bool fakeBattery = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_BATTERY") == "1";   // for testing
    static bool OnBattery => fakeBattery || System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;
    static long hurryUntil = long.MinValue;
    /// <summary>The user clicked for pictures: those started in the next minute are painted faster.</summary>
    public static void Hurry() => Interlocked.Exchange(ref hurryUntil, Environment.TickCount64 + 60000);

    /// <summary>How the last picture was painted, for the log.</summary>
    public static string Last { get; private set; } = "";

    /// <summary>Does this on a crew of its own and waits for it.</summary>
    public static T Run<T>(Func<T> work)
    {
        bool hurry = Environment.TickCount64 < Interlocked.Read(ref hurryUntil), battery = OnBattery; int all = Environment.ProcessorCount;
        int size = Math.Max(1, hurry ? battery ? all / 2 : all * 3 / 4 : all / (battery ? 4 : 2));
        Last = $"on up to {size} threads{(hurry ? ", asked for" : ", in the background")}{(battery ? ", on battery" : "")}";
        using var crew = new Crew(size, hurry ? ThreadPriority.Normal : ThreadPriority.Lowest);
        return Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.None, crew).GetAwaiter().GetResult();
    }

    readonly BlockingCollection<Task> waiting = new();
    readonly ParallelOptions options; readonly int tries;
    [ThreadStatic] static Crew? mine;

    Crew(int size, ThreadPriority priority)
    {
        options = new() { TaskScheduler = this, MaxDegreeOfParallelism = size }; tries = priority == ThreadPriority.Lowest ? 1 : Math.Clamp(size / 3, 1, 3);
        for (int i = 0; i < size; i++)
            new Thread(() => { mine = this; foreach (var t in waiting.GetConsumingEnumerable()) TryExecuteTask(t); }) { IsBackground = true, Priority = priority, Name = "painting" }.Start();
    }

    protected override void QueueTask(Task task) => waiting.Add(task);
    // A thread that waits for its own part to finish does some of it meanwhile. Never one from outside: its priority isn't ours.
    protected override bool TryExecuteTaskInline(Task task, bool queued) => mine == this && TryExecuteTask(task);
    protected override IEnumerable<Task> GetScheduledTasks() => waiting.ToArray();
    public override int MaximumConcurrencyLevel => options.MaxDegreeOfParallelism;
    public void Dispose() => waiting.CompleteAdding();   // the threads end once nothing is left
}
