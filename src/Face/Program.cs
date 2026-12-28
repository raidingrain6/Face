namespace Face;

static class Program
{
    [STAThread] static int Main(string[] args)
    {
        // The watcher only waits, so it never loads the screens and stays small.
        if (args is ["--watch", var pid, "--tries", var tries, ..]) { Watcher.Run(int.Parse(pid), int.Parse(tries), args is [_, _, _, _, "--data", var d, ..] ? $" --data \"{d}\"" + (args is [.., "--pictures", var p] ? $" --pictures \"{p}\"" : "") : ""); return 0; }
        var app = new App(); app.InitializeComponent(); return app.Run();
    }
}
