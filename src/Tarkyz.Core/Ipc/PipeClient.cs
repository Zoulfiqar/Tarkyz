using System;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Tarkyz.Core.Ipc;

/// <summary>Used by the UI process to talk to the Service. Opens a fresh connection per
/// request, which is simple and fine at this low request volume (user clicks, not a hot loop).</summary>
public class PipeClient
{
    private const int MaxResponseBytes = 10_000_000;

    private readonly string _pipeName;
    private readonly int _timeoutMs;

    public PipeClient(string pipeName, int timeoutMs = 5000)
    {
        _pipeName = pipeName;
        _timeoutMs = timeoutMs;
    }

    /// <summary>Never throws and never waits for long: when the service cannot be reached, the
    /// answer has Success = false.</summary>
    public async Task<IpcMessage> SendAsync(IpcMessage request)
    {
        using var timeout = new CancellationTokenSource(_timeoutMs);
        try
        {
            await using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(timeout.Token);
            await PipeFraming.WriteMessageAsync(client, request, timeout.Token);
            if (await PipeFraming.ReadMessageAsync(client, MaxResponseBytes, timeout.Token) is { } response) return response;
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or IOException
                                       or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // Stopped, restarting, or not installed.
        }
        return new IpcMessage { Command = request.Command, Success = false, ResultCode = "ServiceUnavailable" };
    }
}
