using System;
using System.Linq;
using System.Windows;

namespace Tommart_windows
{
    public partial class App : Application
    {
        public static bool StartMinimized { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            StartMinimized = e.Args.Any(arg =>
                string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase));

            base.OnStartup(e);
        }
    }
}
