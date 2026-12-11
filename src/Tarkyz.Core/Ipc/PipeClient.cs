using System;
using System.IO.Pipes;
using System.Threading.Tasks;

namespace Tarkyz.Core.Ipc;

/// <summary>Used by the UI process to talk to the Service. Opens a fresh connection per
/// request, which is simple and fine at this low request volume (user clicks, not a hot loop).</summary>
public class PipeClient
{
    private readonly string _pipeName;
    private readonly int _timeoutMs;

    public PipeClient(string pipeName, int timeoutMs = 5000)
    {
        _pipeName = pipeName;
        _timeoutMs = timeoutMs;
    }

    public async Task<IpcMessage?> SendAsync(IpcMessage request)
    {
        using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

        try
        {
            await client.ConnectAsync(_timeoutMs);
        }
        catch (TimeoutException)
        {
            return new IpcMessage
            {
                Command = request.Command,
                Success = false,
                ResultCode = "ServiceUnavailable"
            };
        }

        await PipeFraming.WriteMessageAsync(client, request);
        return await PipeFraming.ReadMessageAsync(client);
    }
}
