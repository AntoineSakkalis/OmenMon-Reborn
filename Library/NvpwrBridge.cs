  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Nvpwr GPU TDP bridge additions © 2026 AntoineSakkalis

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace OmenMon.Library {

    // Optional native bridge to NvpwrCtl.exe (RTX 4080 laptop GPU TDP unlock, 150-225W).
    // Automatically disabled unless NvpwrCtl.exe exists and Windows TESTSIGNING is enabled.
    public static class NvpwrBridge {

        private const string DefaultDir = @"C:\Users\Administrator\.gemini\antigravity\scratch\nvpwrcontrol-v1.8.0";
        private static readonly object nvpwrLock = new object();

        public static string ResolveBaseDir() {
            string configured = Config.NvpwrDir;
            if(!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured.Trim()))
                return configured.Trim();
            return DefaultDir;
        }

        private static string CtlPath(string baseDir) { return Path.Combine(baseDir, "extracted", "NvpwrCtl.exe"); }
        private static string SysPath(string baseDir) { return Path.Combine(baseDir, "extracted", "Nvpwr.sys"); }
        private static string CerPath(string baseDir) { return Path.Combine(baseDir, "extracted", "Nvpwr.cer"); }
        private static string TargetFilePath(string baseDir) { return Path.Combine(baseDir, "saved_target.txt"); }

        public static bool IsTestSigningEnabled() {
            try {
                using(RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control", false)) {
                    object val = key?.GetValue("SystemStartOptions");
                    return val != null && val.ToString().IndexOf("TESTSIGNING", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            } catch {
                return false;
            }
        }

        public static bool IsAvailable() {
            string dir = ResolveBaseDir();
            return File.Exists(CtlPath(dir)) && IsTestSigningEnabled();
        }

        // Reads saved_target.txt: returns 175 for STOCK/175, numeric target 150..225, or 0 if unset.
        public static int GetSavedTargetWatts() {
            try {
                string path = TargetFilePath(ResolveBaseDir());
                if(!File.Exists(path))
                    return 0;
                string raw = File.ReadAllText(path).Trim();
                if(string.Equals(raw, "STOCK", StringComparison.OrdinalIgnoreCase))
                    return 175;
                int val;
                if(int.TryParse(raw, out val) && val >= 150 && val <= 225)
                    return val;
            } catch { }
            return 0;
        }

        private static void WriteSavedTarget(string baseDir, string value) {
            try {
                File.WriteAllText(TargetFilePath(baseDir), value, new UTF8Encoding(false));
            } catch { }
        }

        // Runs a command silently and returns combined stdout+stderr plus exit code (async stderr prevents deadlock).
        private static string RunHiddenEx(string fileName, string args, out int exitCode, int timeoutMs = 10000) {
            exitCode = -1;
            var errSb = new StringBuilder();
            var psi = new ProcessStartInfo {
                FileName = fileName,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(fileName) ?? ""
            };
            using(Process p = Process.Start(psi)) {
                p.ErrorDataReceived += (s, e) => { if(e.Data != null) errSb.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                string stdout = p.StandardOutput.ReadToEnd();
                if(p.WaitForExit(timeoutMs))
                    exitCode = p.ExitCode;
                else
                    try { p.Kill(); } catch { }
                return (stdout + "\n" + errSb.ToString()).Trim();
            }
        }

        private static string RunHidden(string fileName, string args, int timeoutMs = 10000) {
            int unused;
            return RunHiddenEx(fileName, args, out unused, timeoutMs);
        }

        public static string GetDriverServiceState() {
            try {
                string q = RunHidden("sc.exe", "query Nvpwr", 3500);
                if(q.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Running";
                if(q.IndexOf("STOPPED", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Stopped";
                if(q.IndexOf("1060", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Not Installed";
            } catch { }
            return "Unknown";
        }

        // Restores stock 175W baseline, removes Nvpwr kernel service, and disables Test Signing for Anti-Cheat games (reboot required).
        public static bool SwitchToAntiCheatMode(out string message) {
            lock(nvpwrLock) {
                string baseDir = ResolveBaseDir();
                string ctl = CtlPath(baseDir);
                try {
                    if(File.Exists(ctl)) {
                        RunHidden(ctl, "restore", 8000);
                        WriteSavedTarget(baseDir, "STOCK");
                    }
                    RunHidden("sc.exe", "stop Nvpwr", 5000);
                    RunHidden("sc.exe", "delete Nvpwr", 5000);
                    int bcdRc;
                    string bcdOut = RunHiddenEx("bcdedit.exe", "/set testsigning off", out bcdRc, 8000);
                    if(bcdRc != 0) {
                        message = "Failed to disable Test Signing: " + (string.IsNullOrEmpty(bcdOut) ? ("exit " + bcdRc) : bcdOut);
                        return false;
                    }
                    message = "Anti-Cheat Mode queued (175W restored, Test Signing OFF). Reboot once to take effect.";
                    return true;
                } catch(Exception ex) {
                    message = "Anti-Cheat switch error: " + ex.Message;
                    return false;
                }
            }
        }

        // Suspends BitLocker for 1 reboot if active, trusts Nvpwr.cer, and enables Test Signing for 200-225W unlock (reboot required).
        public static bool SwitchToNvpwrUnlockMode(out string message) {
            lock(nvpwrLock) {
                string baseDir = ResolveBaseDir();
                string cer = CerPath(baseDir);
                try {
                    try { RunHidden("manage-bde.exe", "-protectors -disable C: -rc 1", 6000); } catch { }
                    if(File.Exists(cer)) {
                        RunHidden("certutil.exe", "-addstore -f \"Root\" \"" + cer + "\"", 8000);
                        RunHidden("certutil.exe", "-addstore -f \"TrustedPublisher\" \"" + cer + "\"", 8000);
                    }
                    int bcdRc;
                    string bcdOut = RunHiddenEx("bcdedit.exe", "/set testsigning on", out bcdRc, 8000);
                    if(bcdRc != 0) {
                        message = "Failed to enable Test Signing: " + (string.IsNullOrEmpty(bcdOut) ? ("exit " + bcdRc) : bcdOut);
                        return false;
                    }
                    message = "Nvpwr Unlock Mode queued (Nvpwr cert trusted, Test Signing ON). Reboot once to unlock 200-225W.";
                    return true;
                } catch(Exception ex) {
                    message = "Nvpwr Unlock switch error: " + ex.Message;
                    return false;
                }
            }
        }

        private static void EnsureDriverRunning(string sysPath) {
            string q = RunHidden("sc.exe", "query Nvpwr", 4000);
            if(q.IndexOf("1060", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("FAILED", StringComparison.OrdinalIgnoreCase) >= 0) {
                if(File.Exists(sysPath))
                    RunHidden("sc.exe", $"create Nvpwr type= kernel start= demand binPath= \"{sysPath}\" DisplayName= \"Nvpwr GPU Power Control\"", 5000);
            }
            if(q.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) < 0) {
                RunHidden("sc.exe", "start Nvpwr", 5000);
                Thread.Sleep(400);
            }
        }

        // Applies Nvpwr TDP target on a serialized background thread so UI/IPC never stalls.
        // Pass watts <= 0 or 175 to restore stock baseline; pass 150..225 for locked target [W].
        public static void ApplyTargetAsync(int watts, Guid returnPowerPlanGuid, Action<bool, string> onDone = null) {
            Thread t = new Thread(() => {
                string msg;
                bool ok = ApplyTargetSync(watts, returnPowerPlanGuid, out msg);
                try { onDone?.Invoke(ok, msg); } catch { }
            }) {
                Name = "OmenMon Nvpwr Apply",
                IsBackground = true
            };
            t.Start();
        }

        public static bool ApplyTargetSync(int watts, Guid returnPowerPlanGuid, out string message) {
            lock(nvpwrLock) {
                string baseDir = ResolveBaseDir();
                string ctl = CtlPath(baseDir);
                string sys = SysPath(baseDir);

                if(!File.Exists(ctl)) {
                    message = "NvpwrCtl.exe not found";
                    return false;
                }
                if(!IsTestSigningEnabled()) {
                    message = "Windows TESTSIGNING is disabled";
                    return false;
                }

                try {
                    EnsureDriverRunning(sys);
                    string st = RunHidden(ctl, "status");

                    if(watts <= 0 || watts == 175) {
                        string restOut = RunHidden(ctl, "restore");
                        WriteSavedTarget(baseDir, "STOCK");
                        if(returnPowerPlanGuid != Guid.Empty) {
                            string _; Guid __;
                            Os.SetPowerPlan(returnPowerPlanGuid, out _, out __);
                        }
                        message = "GPU TDP restored to stock (175 W)";
                        return true;
                    }

                    if(watts < 150) watts = 150;
                    if(watts > 225) watts = 225;
                    int targetMw = watts * 1000;

                    if(Regex.IsMatch(st, @"State\s*:\s*APPLIED")
                        && Regex.IsMatch(st, @"Applied target\s*:\s*" + targetMw + @"\b")) {
                        WriteSavedTarget(baseDir, watts.ToString());
                        message = $"GPU TDP already locked at {watts} W";
                        return true;
                    }

                    if(Regex.IsMatch(st, @"State\s*:\s*MIXED")
                        && Regex.IsMatch(st, @"Flags init/elig/amt\s*:\s*1\s*/\s*1\s*/\s*1")) {
                        RunHidden(ctl, "restore");
                        Thread.Sleep(300);
                    }

                    Guid restoreGuid = returnPowerPlanGuid != Guid.Empty
                        ? returnPowerPlanGuid
                        : Os.GetActivePowerPlanGuid();

                    try {
                        string _; Guid __;
                        if(!Os.SetPowerPlan(ControlProtocol.GuidPowerSaver, out _, out __))
                            Os.SetPowerPlan("Power saver", out _, out __);

                        for(int i = 0; i < 32; i++) {
                            Thread.Sleep(250);
                            string probe = RunHidden(ctl, "status");
                            if(Regex.IsMatch(probe, @"State\s*:\s*(STOCK_BASELINE|APPLIED)"))
                                break;
                        }

                        string setOut = RunHidden(ctl, $"set 4080 {watts}");
                        WriteSavedTarget(baseDir, watts.ToString());
                        bool applied = Regex.IsMatch(RunHidden(ctl, "status"), @"State\s*:\s*APPLIED");
                        message = applied ? $"GPU TDP locked at {watts} W" : $"Nvpwr set {watts}W: {setOut}";
                        return applied || setOut.IndexOf("error", StringComparison.OrdinalIgnoreCase) < 0;
                    } finally {
                        if(restoreGuid != Guid.Empty) {
                            string _; Guid __;
                            Os.SetPowerPlan(restoreGuid, out _, out __);
                        }
                    }
                } catch(Exception ex) {
                    message = "Nvpwr failed: " + ex.Message;
                    return false;
                }
            }
        }

    }

}
