using Cuktech.App.Services;
using Cuktech.App.UI;
using Cuktech.Core.Config;

namespace Cuktech.App;

internal static class Program
{
    private const string MutexName = @"Local\Cuktech10UltraMonitor_SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var config = ConfigStore.Load();

        bool isUpdatedLaunch = false;
        string? oldBinaryPath = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--updated", StringComparison.OrdinalIgnoreCase))
            {
                isUpdatedLaunch = true;
                if (i + 1 < args.Length)
                    oldBinaryPath = args[i + 1];
            }
        }

        // Wait up to 6s during an in-place OTA restart so the previous instance can release the Mutex cleanly.
        Mutex? mutex = AcquireSingleInstanceMutex(isUpdatedLaunch ? 6000 : 0);
        if (mutex is null)
        {
            MessageBox.Show(
                AppStrings.AlreadyRunningBody(config.Language),
                AppStrings.AlreadyRunningTitle(config.Language),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        using (mutex)
        {
            AppUpdateService.CleanupOldBinariesInBackground(oldBinaryPath);
            Application.Run(new TrayApplicationContext(config));
        }
    }

    private static Mutex? AcquireSingleInstanceMutex(int waitMs)
    {
        var deadline = Environment.TickCount64 + waitMs;
        while (true)
        {
            var m = new Mutex(initiallyOwned: true, name: MutexName, out bool createdNew);
            if (createdNew)
                return m;

            // If an existing mutex exists, try waiting briefly during OTA handoff
            if (waitMs > 0 && Environment.TickCount64 < deadline)
            {
                try
                {
                    if (m.WaitOne(150))
                        return m;
                }
                catch (AbandonedMutexException)
                {
                    return m;
                }
                m.Dispose();
                continue;
            }

            m.Dispose();
            return null;
        }
    }
}
