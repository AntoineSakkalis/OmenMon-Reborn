#nullable enable
  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Secure local Control Pipe additions © 2026 AntoineSakkalis

using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OmenMon.Library {

    // Secure local IPC named pipe server (\\.\pipe\OmenMon_Control) allowing non-elevated
    // scripts, schedulers, and shortcuts owned by the current user (or Administrators) to
    // trigger live System Profiles, fan programs, power plans, CPU PL1, Nvpwr TDP, refresh rate,
    // Caffeine, or query telemetry with zero UAC prompts and zero OmenMon restarts.
    //
    // Security: PipeSecurity explicitly grants FullControl ONLY to the current interactive
    // user SID and BUILTIN\Administrators — never Everyone / Anonymous / WorldSid.
    public sealed class ControlPipeServer : IDisposable {

        public const string PipeName = "OmenMon_Control";

        private static readonly ControlPipeServer _instance = new ControlPipeServer();
        public static ControlPipeServer Instance => _instance;

        private readonly object _lock = new object();
        private CancellationTokenSource? _cts;
        private Task? _listenTask;
        private volatile bool _running;
        private Func<ControlCommand, string>? _handler;

        public bool IsRunning => _running;

        private ControlPipeServer() { }

        public void Start(Func<ControlCommand, string> handler) {
            if(handler == null)
                throw new ArgumentNullException(nameof(handler));

            lock(_lock) {
                if(_running) {
                    _handler = handler;
                    return;
                }
                _handler = handler;
                _running = true;
                _cts = new CancellationTokenSource();
                _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
            }
        }

        public void Stop() {
            Task? toWait = null;
            lock(_lock) {
                if(!_running)
                    return;
                _running = false;
                try { _cts?.Cancel(); } catch { }
                toWait = _listenTask;
                _listenTask = null;
            }
            if(toWait != null) {
                try { toWait.Wait(750); } catch { }
            }
        }

        // Builds a strict ACL allowing only the current user SID + BUILTIN\Administrators.
        private static PipeSecurity BuildRestrictedSecurity() {
            var ps = new PipeSecurity();
            var identity = WindowsIdentity.GetCurrent();
            if(identity?.User != null) {
                ps.AddAccessRule(new PipeAccessRule(
                    identity.User,
                    PipeAccessRights.FullControl,
                    AccessControlType.Allow));
            }
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            ps.AddAccessRule(new PipeAccessRule(
                adminsSid,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            return ps;
        }

        private async Task ListenLoopAsync(CancellationToken token) {
            PipeSecurity security = BuildRestrictedSecurity();
            var utf8NoBom = new UTF8Encoding(false);

            while(_running && !token.IsCancellationRequested) {
                NamedPipeServerStream? pipe = null;
                try {
                    pipe = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.InOut,
                        4,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        4096,
                        8192,
                        security);

                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);

                    string response;
                    try {
                        using(var reader = new StreamReader(pipe, utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true)) {
                            Task<string?> readTask = reader.ReadLineAsync();
                            Task completed = await Task.WhenAny(readTask, Task.Delay(3000, token)).ConfigureAwait(false);
                            if(completed != readTask) {
                                response = ControlProtocol.FormatError("Read timeout waiting for command line");
                            } else {
                                string? line = readTask.Result;
                                if(string.IsNullOrWhiteSpace(line)) {
                                    response = ControlProtocol.FormatError("Empty command");
                                } else {
                                    ControlCommand cmd = ControlProtocol.ParseCommand(line);
                                    Func<ControlCommand, string>? handler = _handler;
                                    response = handler != null
                                        ? handler(cmd)
                                        : ControlProtocol.FormatError("Control handler unavailable");
                                }
                            }
                        }
                    } catch(Exception ex) {
                        response = ControlProtocol.FormatError(ex.Message);
                    }

                    if(pipe.IsConnected) {
                        byte[] outBytes = utf8NoBom.GetBytes(response);
                        await pipe.WriteAsync(outBytes, 0, outBytes.Length, token).ConfigureAwait(false);
                        await pipe.FlushAsync(token).ConfigureAwait(false);
                        try { pipe.WaitForPipeDrain(); } catch { }
                    }
                } catch(OperationCanceledException) {
                    break;
                } catch(ObjectDisposedException) {
                    break;
                } catch {
                    if(!_running || token.IsCancellationRequested)
                        break;
                    try { await Task.Delay(100, token).ConfigureAwait(false); } catch { break; }
                } finally {
                    if(pipe != null) {
                        try {
                            if(pipe.IsConnected)
                                pipe.Disconnect();
                        } catch { }
                        try { pipe.Dispose(); } catch { }
                    }
                }
            }
        }

        public void Dispose() {
            Stop();
            _cts?.Dispose();
        }

    }

}
