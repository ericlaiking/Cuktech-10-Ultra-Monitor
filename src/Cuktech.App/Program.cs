using Cuktech.Core.Config;

namespace Cuktech.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, name: @"Local\Cuktech10UltraMonitor_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "CUKTECH 10 Ultra 監控程式已在背景執行中（請查看系統匣或工作列看板）。",
                "已在執行中",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        var config = ConfigStore.Load();
        if (args.Any(a => a.Equals("--mock", StringComparison.OrdinalIgnoreCase)))
        {
            config.MockMode = true;
        }

        Application.Run(new TrayApplicationContext(config));
    }
}
