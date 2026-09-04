using System.Security.Principal;
using StorageHwidChanger.UI;

namespace StorageHwidChanger;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        if (!IsAdministrator())
        {
            MessageBox.Show(
                "This tool needs Administrator privileges to read and rewrite raw volume / disk " +
                "identifiers.\n\nPlease relaunch it as Administrator.",
                "Storage HWID Changer",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Application.Run(new MainForm());
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
