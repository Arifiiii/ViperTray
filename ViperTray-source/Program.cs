namespace ViperTray;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\ViperTray.1532.007A.007B", out bool firstInstance);
        if (!firstInstance)
            return;

        ApplicationConfiguration.Initialize();
        using var tray = new TrayContext();
        Application.Run(tray);
    }
}
