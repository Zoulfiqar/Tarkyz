using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Tarkyz.Core.Ipc;

/// <summary>Simple length-prefixed JSON framing shared by the pipe server and client,
/// so neither side has to guess where one message ends and the next begins.</summary>
public static class PipeFraming
{
    public static async Task WriteMessageAsync(Stream stream, IpcMessage message)
    {
        var json = JsonSerializer.Serialize(message);
        var bytes = Encoding.UTF8.GetBytes(json);
        var lengthPrefix = BitConverter.GetBytes(bytes.Length);

        await stream.WriteAsync(lengthPrefix);
        await stream.WriteAsync(bytes);
        await stream.FlushAsync();
    }

    public static async Task<IpcMessage?> ReadMessageAsync(Stream stream)
    {
        var lengthBuffer = new byte[4];
        var read = await ReadExactAsync(stream, lengthBuffer, 4);
        if (!read) return null;

        var length = BitConverter.ToInt32(lengthBuffer, 0);
        if (length <= 0 || length > 10_000_000) return null;

        var payloadBuffer = new byte[length];
        var payloadRead = await ReadExactAsync(stream, payloadBuffer, length);
        if (!payloadRead) return null;

        var json = Encoding.UTF8.GetString(payloadBuffer);
        return JsonSerializer.Deserialize<IpcMessage>(json);
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, int count)
    {
        var offset = 0;
        while (offset < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset));
            if (read == 0) return false; // pipe closed
            offset += read;
        }
        return true;
    }
}
