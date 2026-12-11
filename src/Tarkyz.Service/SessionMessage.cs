using System;
using System.Runtime.InteropServices;

namespace Tarkyz.Service;

/// <summary>Shows a plain Windows message box in a user's session: services have no screen of
/// their own. Used only when the Tarkyz UI is not running to show its own warning.</summary>
internal static class SessionMessage
{
    private const uint IconWarning = 0x30;
    private const uint SetForeground = 0x10000;

    public static void Show(int sessionId, string text, int timeoutSeconds)
    {
        const string title = "Tarkyz";
        WTSSendMessage(IntPtr.Zero, sessionId, title, title.Length * 2, text, text.Length * 2,
            IconWarning | SetForeground, timeoutSeconds, out _, wait: false);
    }

    [DllImport("wtsapi32.dll", EntryPoint = "WTSSendMessageW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WTSSendMessage(IntPtr server, int sessionId, string title, int titleBytes,
        string message, int messageBytes, uint style, int timeoutSeconds, out int response, bool wait);
}
