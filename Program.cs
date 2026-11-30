namespace EternalDownpatcher.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        UserSettings settings;
        try
        {
            if (args is [("--apply-app-update" or "--recover-app-update") and var mode, var parent] &&
                int.TryParse(parent, out int parentId) && parentId > 0)
            {
                AppUpdater.RunHelper(parentId, mode == "--recover-app-update");
                return;
            }
            if (args is ["--after-app-update", var pid] && int.TryParse(pid, out int helperId) && helperId > 0)
            {
                try { using var helper = System.Diagnostics.Process.GetProcessById(helperId); helper.WaitForExit(5000); }
                catch (ArgumentException) { }
            }
            if (AppUpdater.RecoverAtStartup(AppContext.BaseDirectory)) return;
            settings = UserSettingsStore.Load();
            // Wait for DepotDownloader before opening the main window
            if (!DepotDownloaderStartup.Prepare(MainForm.GetAppWorkingFolder(), settings)) return;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "EternalDownpatcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Application.Run(new MainForm(settings, UserSettingsStore.Save));
    }
}
