using System;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Tarkyz.Core.Ipc;

/// <summary>
/// Hosted by the Service: answers the requests of the app, one per connection. Nothing a
/// client does (hanging, sending nonsense, connecting many times) may stop it.
/// </summary>
public class PipeServer
{
    private const int MaxClients = 16;
    private const int MaxRequestBytes = 1_000_000;
    private static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(5);

    private readonly string _pipeName;
    private readonly Func<IpcMessage, Task<IpcMessage>> _handler;
    private readonly Func<int, bool> _isAllowed;

    /// <param name="isAllowed">Given the process id of a client: may it send requests?</param>
    public PipeServer(string pipeName, Func<IpcMessage, Task<IpcMessage>> handler, Func<int, bool> isAllowed)
    {
        _pipeName = pipeName;
        _handler = handler;
        _isAllowed = isAllowed;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            // Not wrapped in `using`: ownership passes to HandleClientAsync, which disposes it.
            NamedPipeServerStream? server = null;
            try
            {
                server = NamedPipeServerStreamAcl.Create(
                    _pipeName,
                    PipeDirection.InOut,
                    MaxClients,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: 0,
                    outBufferSize: 0,
                    pipeSecurity: BuildPipeSecurity());

                await server.WaitForConnectionAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                if (server != null) await server.DisposeAsync();
                break;
            }
            catch (Exception)
            {
                // Too many clients, or the name is taken for now: try again shortly.
                if (server != null) await server.DisposeAsync();
                try { await Task.Delay(1000, cancellationToken); }
                catch (OperationCanceledException) { break; }
                continue;
            }

            _ = HandleClientAsync(server, cancellationToken);
        }
    }

    /// <summary>
    /// The service runs as LocalSystem; by default Windows would only give normal users
    /// read access to its pipe, so the (non-elevated) UI couldn't send requests. Local
    /// signed-in users get read/write; network access is explicitly denied, and each client
    /// is checked again once connected.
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
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ClientTimeout);
        try
        {
            if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out var processId) || !_isAllowed((int)processId)) return;

            var request = await PipeFraming.ReadMessageAsync(server, MaxRequestBytes, timeout.Token);
            if (request == null) return;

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

            await PipeFraming.WriteMessageAsync(server, response, timeout.Token);
            // Closing at once would throw away what the client has not read yet. The client closes
            // its side when it has its answer, which ends this read.
            await server.CopyToAsync(System.IO.Stream.Null, timeout.Token);
        }
        catch
        {
            // Client disconnected mid-request, too slow, or sending nonsense; nothing to do.
        }
        finally
        {
            await server.DisposeAsync();
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);
}
