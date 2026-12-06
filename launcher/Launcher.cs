using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

internal static class Launcher
{
    [STAThread]
    private static void Main()
    {
        var appFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App");
        var app = Path.Combine(appFolder, "InterestCalculatorNative.exe");
        if (!File.Exists(app))
        {
            MessageBox.Show("The App folder is missing. Extract the complete ZIP before opening Interest Calculator.",
                "Interest Calculator", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(app) { WorkingDirectory = appFolder, UseShellExecute = false });
        }
        catch (Exception error)
        {
            MessageBox.Show("Interest Calculator could not start. " + error.Message,
                "Interest Calculator", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
