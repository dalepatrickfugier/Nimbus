using Eto.Forms;

namespace Nimbus;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Use the WPF backend on Windows.
        new Application(Eto.Platforms.Wpf).Run(new MainForm());
    }
}
