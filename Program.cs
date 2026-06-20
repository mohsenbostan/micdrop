namespace MicDrop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Log any crash instead of vanishing silently.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Write("FATAL UnhandledException: " + (e.ExceptionObject as Exception)?.ToString());
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Write("FATAL UnobservedTaskException: " + e.Exception);
            e.SetObserved();
        };
        Application.ThreadException += (_, e) =>
            Log.Write("FATAL ThreadException: " + e.Exception);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
