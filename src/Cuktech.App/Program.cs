using Cuktech.App.UI;
using Cuktech.Core.Config;

namespace Cuktech.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var config = ConfigStore.Load();

        using var mutex = new Mutex(initiallyOwned: true, name: @"Local\Cuktech10UltraMonitor_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                AppStrings.AlreadyRunningBody(config.Language),
                AppStrings.AlreadyRunningTitle(config.Language),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        Application.Run(new TrayApplicationContext(config));
    }
}
