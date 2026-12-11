using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Tarkyz.Core.Ipc;

/// <summary>Simple length-prefixed JSON framing shared by the pipe server and client,
/// so neither side has to guess where one message ends and the next begins.</summary>
public static class PipeFraming
{
    public static async Task WriteMessageAsync(Stream stream, IpcMessage message, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message);
        await stream.WriteAsync(BitConverter.GetBytes(bytes.Length), cancellationToken);
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    /// <summary>Null when the other side closed the pipe, or sends more than it should.</summary>
    public static async Task<IpcMessage?> ReadMessageAsync(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        var prefix = new byte[4];
        if (!await ReadExactAsync(stream, prefix, cancellationToken)) return null;

        var length = BitConverter.ToInt32(prefix, 0);
        if (length <= 0 || length > maxBytes) return null;

        var payload = new byte[length];
        if (!await ReadExactAsync(stream, payload, cancellationToken)) return null;

        return JsonSerializer.Deserialize<IpcMessage>(payload);
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset), cancellationToken);
            if (read == 0) return false; // pipe closed
            offset += read;
        }
        return true;
    }
}
