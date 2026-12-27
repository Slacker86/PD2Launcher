using System.Globalization;

namespace PD2Launcherv2
{
    internal static class EntryPoint
    {
        [STAThread]
        public static int Main()
        {
            // Set InvariantCulture (based on en-US) as the default for uniform number formatting
            CultureInfo defaultCulture = CultureInfo.InvariantCulture;

            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultCulture;

            App app = new();
            app.InitializeComponent();
            return app.Run();
        }
    }
}
