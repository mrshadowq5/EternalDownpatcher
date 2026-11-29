namespace EternalDownpatcher.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        UserSettings settings;
        try
        {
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
