using System;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace Tarkyz.Core.Ipc;

/// <summary>
/// Hosted by the Service. Accepts one client connection at a time (fine for a single
/// local UI talking to a single local service) and dispatches each request to the
/// supplied handler. Runs until Stop() is called or the cancellation token fires.
/// </summary>
public class PipeServer
{
    private readonly string _pipeName;
    private readonly Func<IpcMessage, Task<IpcMessage>> _handler;

    public PipeServer(string pipeName, Func<IpcMessage, Task<IpcMessage>> handler)
    {
        _pipeName = pipeName;
        _handler = handler;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            // Not wrapped in `using`: ownership passes to HandleClientAsync, which disposes it.
            var server = NamedPipeServerStreamAcl.Create(
                _pipeName,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 4,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                inBufferSize: 0,
                outBufferSize: 0,
                pipeSecurity: BuildPipeSecurity());

            try
            {
                await server.WaitForConnectionAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                server.Dispose();
                break;
            }

            // Handle this client on its own task so the server loop can immediately go
            // back to listening for the next connection.
            _ = HandleClientAsync(server, cancellationToken);
        }
    }

    /// <summary>
    /// The service runs as LocalSystem; by default Windows would only give normal users
    /// read access to its pipe, so the (non-elevated) UI couldn't send requests. We grant
    /// local signed-in users read/write - that's safe because every request is still
    /// validated by RuleEngine (strict rules stay locked regardless of who asks). Network
    /// access is explicitly denied so the pipe is reachable only from this PC.
    /// </summary>
    private static PipeSecurity BuildPipeSecurity()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        return security;
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        try
        {
            while (server.IsConnected && !cancellationToken.IsCancellationRequested)
            {
                var request = await PipeFraming.ReadMessageAsync(server);
                if (request == null) break;

                IpcMessage response;
                try
                {
                    response = await _handler(request);
                }
                catch (Exception ex)
                {
                    response = new IpcMessage
                    {
                        Command = request.Command,
                        Success = false,
                        ResultCode = $"ServerError: {ex.Message}"
                    };
                }

                await PipeFraming.WriteMessageAsync(server, response);

                // This simple server handles one request per connection; the UI opens a
                // fresh connection per call via PipeClient, so we can stop after replying.
                break;
            }
        }
        catch
        {
            // Client disconnected mid-request or similar transient issue; nothing to do.
        }
        finally
        {
            server.Dispose();
        }
    }
}
