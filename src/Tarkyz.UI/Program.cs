using System;

namespace Tarkyz.UI;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Started by a browser, for the Tarkyz extension: no window at all.
        if (BrowserBridge.IsRequested(args)) return BrowserBridge.Run();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
