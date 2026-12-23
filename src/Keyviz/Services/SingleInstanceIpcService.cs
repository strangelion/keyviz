using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Keyviz.Services
{
    public sealed class SingleInstanceIpcService : IDisposable
    {
        public const string MutexName = "Keyviz_Native_SingleInstance_Mutex";
        public const string PipeName = "Keyviz_Native_IPC_Pipe";

        private static bool _loggedPipeFallback;

        private Mutex? _mutex;
        private CancellationTokenSource? _cts;
        private bool _isPrimaryInstance;

        public event Action<string>? CommandReceived;

        public bool AcquireOrSendCommand(string? commandToSend)
        {
            bool isRelaunch = commandToSend != null &&
                              commandToSend.Contains("--relaunch", StringComparison.OrdinalIgnoreCase);
            int maxAttempts = isRelaunch ? 30 : 1;
            bool createdNew = false;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                try
                {
                    _mutex = new Mutex(true, MutexName, out createdNew);
                    if (createdNew)
                    {
                        break;
                    }
                    _mutex.Dispose();
                    _mutex = null;
                }
                catch (AbandonedMutexException)
                {
                    createdNew = true;
                    break;
                }
                catch (UnauthorizedAccessException)
                {
                    // Existing elevated instance owns the mutex -> forward command over pipe
                    createdNew = false;
                    break;
                }

                if (attempt + 1 < maxAttempts)
                {
                    Thread.Sleep(100);
                }
            }

            if (createdNew)
            {
                _isPrimaryInstance = true;
                StartPipeServer();
                return true;
            }

            // Another instance is already running
            var cmd = string.IsNullOrWhiteSpace(commandToSend)
                ? "--settings"
                : commandToSend.Replace("--relaunch", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            if (string.IsNullOrWhiteSpace(cmd)) cmd = "--settings";
            TrySendCommand(cmd);
            return false;
        }

        public static bool TrySendCommand(string command, int timeoutMs = 800, string pipeName = PipeName)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out);
                client.Connect(timeoutMs);
                var bytes = Encoding.UTF8.GetBytes(command);
                client.Write(bytes, 0, bytes.Length);
                client.Flush();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static NamedPipeServerStream CreatePipeServerStream(string pipeName = PipeName)
        {
            // 1) Allow SYSTEM (Sunshine service), Administrators, and Medium-IL Authenticated Users
            try
            {
                var ps = new PipeSecurity();
                ps.SetSecurityDescriptorSddlForm("D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGW;;;AU)S:(ML;;NW;;;ME)");
                return NamedPipeServerStreamAcl.Create(
                    pipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    0,
                    0,
                    ps);
            }
            catch (Exception ex)
            {
                if (!_loggedPipeFallback)
                {
                    _loggedPipeFallback = true;
                    DiagLog.Write($"IPC pipe SDDL+ML fallback: {ex.Message}");
                }
            }

            // 2) Fallback: DACL-only without SACL integrity label (non-admin friendly)
            try
            {
                var ps = new PipeSecurity();
                ps.AddAccessRule(new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                    PipeAccessRights.FullControl,
                    AccessControlType.Allow));
                ps.AddAccessRule(new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                    PipeAccessRights.FullControl,
                    AccessControlType.Allow));
                ps.AddAccessRule(new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                    PipeAccessRights.ReadWrite,
                    AccessControlType.Allow));
                return NamedPipeServerStreamAcl.Create(
                    pipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    0,
                    0,
                    ps);
            }
            catch
            {
                // 3) Final fallback: default pipe ACL
                return new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
            }
        }

        private void StartPipeServer()
        {
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        using var server = CreatePipeServerStream(PipeName);
                        await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                        using var reader = new StreamReader(server, Encoding.UTF8);
                        var line = await reader.ReadToEndAsync(token).ConfigureAwait(false);
                        if (!string.IsNullOrWhiteSpace(line))
                        {
                            CommandReceived?.Invoke(line.Trim());
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch
                    {
                        try { await Task.Delay(150, token).ConfigureAwait(false); } catch { break; }
                    }
                }
            }, token);
        }

        public void Dispose()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            if (_isPrimaryInstance && _mutex != null)
            {
                try { _mutex.ReleaseMutex(); } catch { }
            }
            _mutex?.Dispose();
            _mutex = null;
        }
    }
}
