namespace Brightness;

static class Program
{
    /// <summary>If the app is already running, asks it to open and ends before any of the interface is loaded,
    /// so the panel comes up sooner. App.OnStartup covers everything else.</summary>
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--replace" && int.TryParse(args[2], out int old)) { Updater.Replace(args[1], old); return; }
        if (args.Length == 0 && Mutex.TryOpenExisting(Instance.Name("Instance"), out var running))
            using (running)
                if (EventWaitHandle.TryOpenExisting(Instance.Name("Show"), out var show))
                    using (show)
                    {
                        App.AllowSetForegroundWindow(-1);   // Windows gave the click's focus to this copy: let the running one take it
                        show.Set();
                        return;
                    }
        RunRecord.WatchForCrashes();
        App.Main();
    }
}
