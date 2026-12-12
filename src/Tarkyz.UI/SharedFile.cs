using System.IO;
using System.Text;
using System.Threading;

namespace Tarkyz.UI;

/// <summary>
/// Settings files that the browser bridges read every few seconds while the app writes them.
/// Reading never locks the file, and writing goes through a temporary file put in place at
/// the end, tried a few times: a save that lands during a read is no longer lost.
/// </summary>
public static class SharedFile
{
    public static string ReadAllText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static void WriteAllText(string path, string text)
    {
        var temporary = path + ".tmp";
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.WriteAllText(temporary, text);
                File.Move(temporary, path, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(40);
            }
            catch (System.UnauthorizedAccessException) when (attempt < 5)
            {
                Thread.Sleep(40);
            }
        }
    }
}
