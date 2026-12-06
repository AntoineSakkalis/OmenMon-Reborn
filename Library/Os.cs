  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using OmenMon.External;

namespace OmenMon.Library {

    // Handles operating system calls
    public static class Os {

#region Console
        // Checks if the parent process is a PowerShell console
        public static bool IsConsolePowerShell() {

            // Initialize variables
            uint[] list = new uint[1];
            uint count = Kernel32.GetConsoleProcessList(list, 1);

            // If no console, return false
            if(count <= 0)
                return false;

            // Otherwise, try again with the appropriate list size
            list = new uint[count];
            count = Kernel32.GetConsoleProcessList(list, count);

            // Check image name of each process attached to the console
            for(int i = 0; i < list.Length; i++)
                if(Process.GetProcessById((int) list[i]).ProcessName.ToLower().Contains("cmd"))
                    return false;

            // If none of the image names of the processes associated with the console
            // contain the "cmd" string, then it is likely a PowerShell console
            // (might be "powershell" or "pwsh", which is why we're checking this way)
            return true;

        }
#endregion

#region Display Control
        // Returns all refresh rates supported by the primary display, sorted ascending
        public static List<int> GetAvailableRefreshRates() {

            var rates = new List<int>();
            User32.DEVMODE d = new User32.DEVMODE();
            d.dmDeviceName = new string(new char[32]);
            d.dmFormName = new string(new char[32]);
            d.dmSize = (short) Marshal.SizeOf(d);

            int modeNum = 0;
            while(User32.EnumDisplaySettings(null, modeNum++, ref d) != 0)
                if(!rates.Contains(d.dmDisplayFrequency))
                    rates.Add(d.dmDisplayFrequency);

            rates.Sort();
            return rates;

        }

        // Retrieves the current display refresh rate
        public static int GetRefreshRate() {

            User32.DEVMODE d = new User32.DEVMODE();

            d.dmDeviceName = new string(new char[32]);
            d.dmFormName = new string(new char[32]);
            d.dmSize = (short) Marshal.SizeOf(d);

            User32.EnumDisplaySettings(null, User32.ENUM_CURRENT_SETTINGS, ref d);

            return d.dmDisplayFrequency;

        }

        // Re-applies Windows color settings
        public static void ReloadColorSettings() {

            // Turn calibration off and then on again
            ColorMgmt.WcsSetCalibrationManagementState(false);
            ColorMgmt.WcsSetCalibrationManagementState(true);

            // Alternatively, there is a COM object {B210D694-C8DF-490D-9576-9E20CDBC20BD} that
            // runs from a Task Scheduler entry: Microsoft\Windows\WindowsColorSystem\Calibration Loader

        }

        // Fired when SetDisplayOff blanks the display (true) and again on user-input wake (false),
        // or when Windows reports GUID_CONSOLE_DISPLAY_STATE transitions (idle monitor timeout / wake).
        public static event Action<bool> DisplayOffStateChanged;

        private static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");
        private static readonly object _displayWatcherLock = new object();
        private static DisplayPowerWatcher _displayWatcher;

        public static void StartDisplayPowerWatcher() {
            lock(_displayWatcherLock) {
                if(_displayWatcher == null)
                    _displayWatcher = new DisplayPowerWatcher();
            }
        }

        public static void StopDisplayPowerWatcher() {
            lock(_displayWatcherLock) {
                if(_displayWatcher != null) {
                    _displayWatcher.Dispose();
                    _displayWatcher = null;
                }
            }
        }

        private sealed class DisplayPowerWatcher : NativeWindow, IDisposable {
            private IntPtr _notifyHandle;
            private bool? _lastIsOff;

            public DisplayPowerWatcher() {
                try {
                    CreateHandle(new CreateParams());
                    Guid g = GUID_CONSOLE_DISPLAY_STATE;
                    _notifyHandle = User32.RegisterPowerSettingNotification(
                        this.Handle, ref g, User32.DEVICE_NOTIFY_WINDOW_HANDLE);
                } catch { }
            }

            protected override void WndProc(ref Message m) {
                if(m.Msg == User32.WM_POWERBROADCAST
                    && m.WParam.ToInt32() == User32.PBT_POWERSETTINGCHANGE
                    && m.LParam != IntPtr.Zero) {
                    try {
                        var s = (User32.POWERBROADCAST_SETTING)Marshal.PtrToStructure(
                            m.LParam, typeof(User32.POWERBROADCAST_SETTING));
                        if(s.PowerSetting == GUID_CONSOLE_DISPLAY_STATE && s.DataLength >= 1) {
                            bool isOff = (s.Data == 0);
                            if(!_lastIsOff.HasValue || _lastIsOff.Value != isOff) {
                                _lastIsOff = isOff;
                                try { DisplayOffStateChanged?.Invoke(isOff); } catch { }
                            }
                        }
                    } catch { }
                }
                base.WndProc(ref m);
            }

            public void Dispose() {
                if(_notifyHandle != IntPtr.Zero) {
                    try { User32.UnregisterPowerSettingNotification(_notifyHandle); } catch { }
                    _notifyHandle = IntPtr.Zero;
                }
                if(this.Handle != IntPtr.Zero) {
                    try { DestroyHandle(); } catch { }
                }
            }
        }

        // Non-zero while a display-off keep-awake holder thread is alive,
        // so repeated menu clicks don't stack up redundant threads
        private static int displayOffKeepAwakeActive;

        // Sets the display to standby
        public static void SetDisplayOff() {
            try { DisplayOffStateChanged?.Invoke(true); } catch { }

            // On Modern Standby (S0 low-power idle) systems, Windows treats
            // "display off" as the sleep entry point, so the SC_MONITORPOWER
            // broadcast alone puts the whole machine to sleep (issue #103).
            // Hold ES_SYSTEM_REQUIRED on a dedicated thread while the display
            // is off — SetThreadExecutionState is per-thread, so the holder
            // must stay alive — and release it on the first user input, which
            // is also what turns the display back on.
            if(Config.DisplayOffKeepAwake
                && Interlocked.CompareExchange(ref displayOffKeepAwakeActive, 1, 0) == 0) {

                Thread keepAwake = new Thread(() => {
                    bool held = false;
                    try {

                        // Same success-detection dance as PowerGuard.AssertGuard():
                        // clear last-error first, since a 0 return is ambiguous
                        // (failure vs. legitimate previous state of None)
                        Kernel32.SetLastError(0);
                        held = Kernel32.SetThreadExecutionState(
                            Kernel32.ExecutionState.Continuous | Kernel32.ExecutionState.SystemRequired)
                            != Kernel32.ExecutionState.None
                            || Marshal.GetLastWin32Error() == 0;

                        // Let the menu-click input that triggered this action age out
                        // before sampling the baseline, so it doesn't count as the
                        // wake-up input on the very first poll
                        Thread.Sleep(1000);

                        User32.LASTINPUTINFO info = new User32.LASTINPUTINFO();
                        info.cbSize = (uint) Marshal.SizeOf(typeof(User32.LASTINPUTINFO));
                        if(!User32.GetLastInputInfo(ref info))
                            return;
                        uint baseline = info.dwTime;

                        // Poll until new user input arrives (which wakes the display)
                        while(User32.GetLastInputInfo(ref info) && info.dwTime == baseline)
                            Thread.Sleep(1000);

                    } catch {

                        // Never let the holder thread take down the process;
                        // worst case the display-off degrades to the old behavior

                    } finally {
                        if(held)
                            try {
                                Kernel32.SetThreadExecutionState(Kernel32.ExecutionState.Continuous);
                            } catch { }
                        Interlocked.Exchange(ref displayOffKeepAwakeActive, 0);
                        try { DisplayOffStateChanged?.Invoke(false); } catch { }
                    }
                });
                keepAwake.Name = "OmenMon Display-Off Keep-Awake";
                keepAwake.IsBackground = true;
                keepAwake.Start();

            }

            // Send a system command message
            User32.SendMessage(
                (IntPtr) User32.HWND_BROADCAST,
                User32.WM_SYSCOMMAND,
                (IntPtr) User32.SC_MONITORPOWER,
                (IntPtr) User32.MONITORPOWER.STANDBY);

        }

        // Sets the display refresh rate to a given value
        public static void SetRefreshRate(int frequency) {

            User32.DEVMODE d = new User32.DEVMODE();

            d.dmDeviceName = new string(new char[32]);
            d.dmFormName = new string(new char[32]);
            d.dmSize = (short) Marshal.SizeOf(d);

            User32.EnumDisplaySettings(null, User32.ENUM_CURRENT_SETTINGS, ref d);

            d.dmDisplayFrequency = frequency;

            // Check if change can be performed first, only then proceed
            if(User32.ChangeDisplaySettings(ref d, User32.CDS_TEST) != User32.DISP_CHANGE_FAILED)
                User32.ChangeDisplaySettings(ref d, User32.CDS_UPDATEREGISTRY);

        }
#endregion

#region Restart & Reload
        // Attempts to enable a token privilege
        public static void EnableTokenPrivilege(string value) {

            // Retrieve the current process token
            IntPtr handle = IntPtr.Zero;
            AdvApi32.OpenProcessToken(Process.GetCurrentProcess().Handle, AdvApi32.TOKEN_ADJUST_PRIVILEGES | AdvApi32.TOKEN_QUERY, ref handle);

            // Look up the locally-unique identifier of the requested privilege
            AdvApi32.LUID luid = new AdvApi32.LUID();
            AdvApi32.LookupPrivilegeValue("", value, ref luid);

            // Pack data into a privilege-adjustment structure 
            AdvApi32.TOKEN_PRIVILEGES privileges;
            privileges.PrivilegeCount = 1;
            privileges.Privileges.Attributes = AdvApi32.SE_PRIVILEGE_ENABLED;
            privileges.Privileges.Luid = luid;

            // Request privilege adjustment
            AdvApi32.TOKEN_PRIVILEGES privilegesOut = new AdvApi32.TOKEN_PRIVILEGES();
            int size = 4;
            AdvApi32.AdjustTokenPrivileges(handle, 0, ref privileges, 4 + (12 * privileges.PrivilegeCount), ref privilegesOut, ref size);

        }

        // Removes a file on reboot
        public static void RemoveOnReboot(string name) {
            Kernel32.MoveFileEx(name, null, Kernel32.MoveFileFlags.MOVEFILE_DELAY_UNTIL_REBOOT);

            // Stored in HKLM\SYSTEM\CurrentControlSet\Control\Session Manager
            // under "PendingFileRenameOperations" (REG_MULTI_SZ)

        }

        // Stops and then starts again a service
        public static void RestartService(string name) {
            IntPtr manager, service;

            // Establish a Service Control Manager session
            if((manager = AdvApi32.OpenSCManager(null, null, AdvApi32.SC_MANAGER_ACCESS_MASK.SC_MANAGER_ALL_ACCESS)) == IntPtr.Zero)
                return;

            // Open the requested service
            if((service = AdvApi32.OpenService(manager, name, AdvApi32.SERVICE_ACCESS_MASK.SERVICE_ALL_ACCESS)) == IntPtr.Zero) {
                AdvApi32.CloseServiceHandle(manager);
                return;
            }

            // Instruct the service to stop
            AdvApi32.SERVICE_STATUS status = new();
            AdvApi32.ControlService(service, AdvApi32.SERVICE_CONTROL.SERVICE_CONTROL_STOP, ref status);

            // Wait until the service stops
            while(status.dwCurrentState != (uint) AdvApi32.SERVICE_STATE.SERVICE_STOPPED) {
                AdvApi32.QueryServiceStatus(service, ref status);
                Thread.Sleep(Config.WaitToStopService);
            }

            // Start the service again
            AdvApi32.StartService(service, 0, null);

            // Close the handles
            AdvApi32.CloseServiceHandle(service);
            AdvApi32.CloseServiceHandle(manager);

        }

        // Window message identifier to restart Explorer shell
        // Equivalent of right-clicking on the taskbar while holding Ctrl-Shift
        // and choosing the "Exit Explorer" context-menu option
        public const int WM_SHELL_RESTART = User32.WM_USER + 0x01B4;

        // Explorer shell window class
        public const string WC_SHELL = "Shell_TrayWnd";

        // Restarts the user shell (Explorer process)
        public static void RestartShell() {

            // Get the handle to the Explorer shell window
            IntPtr handle = User32.FindWindow(WC_SHELL, null);

            // Send a message telling the shell to close
            User32.PostMessage(handle, WM_SHELL_RESTART, (IntPtr) 0, (IntPtr) 0);

            // Give it some time to do so
            do {

                // If the handle can no longer be found, we're done
                if((handle = User32.FindWindow(WC_SHELL, null)) == (IntPtr) 0)
                    break;

                // Wait a second
                Thread.Sleep(Config.WaitToStopProcess);

            } while(true);

            // Obtain the shell executable name from the Registry
            using(RegistryKey key = Registry.LocalMachine.OpenSubKey(Config.RegShellKey, true)) {

                // Start the shell process
                Process shell = new Process();
                shell.StartInfo.FileName =
                    Environment.GetEnvironmentVariable(Config.EnvVarSysRoot)
                    + "\\" + (string) key.GetValue(Config.RegShellValue);
                shell.StartInfo.UseShellExecute = true;
                shell.Start();

            }

        }

        // Initiates a system restart
        public static int RestartSystem(bool force = false) {

            // Obtain the required shutdown privilege
            EnableTokenPrivilege("SeShutdownPrivilege");

            // Execute a planned shutdown
            // for hardware reconfiguration reasons
            return User32.ExitWindowsEx(
                force ? User32.EWX_FORCE | User32.EWX_REBOOT : User32.EWX_REBOOT,
                User32.SHTDN_REASON_MAJOR_HARDWARE
                | User32.SHTDN_REASON_MINOR_RECONFIG
                | User32.SHTDN_REASON_FLAG_PLANNED);

        }
#endregion

#region Task Scheduling
        // Adds a scheduled task
        public static void AddTask(string folderName, string taskName, string command = "", string args = "", bool logonTrigger = false) {

            // Set up a Task Service instance and connect to it
            TaskSchd.ITaskService service = (TaskSchd.ITaskService) new TaskSchd.TaskSchedulerClass();
            service.Connect();

            // Create a new task definition
            TaskSchd.ITaskDefinition definition = service.NewTask(0);

            // Add task settings to definition
            definition.Principal.LogonType = TaskSchd.LogonType.InteractiveToken;
            definition.Principal.RunLevel = TaskSchd.RunLevel.Highest;
            definition.RegistrationInfo.Author = null;
            definition.Settings.AllowDemandStart = true;
            definition.Settings.AllowHardTerminate = true;
            definition.Settings.Compatibility = TaskSchd.Compatibility.V2;
            definition.Settings.DisallowStartIfOnBatteries = false;
            definition.Settings.Enabled = true;
            definition.Settings.ExecutionTimeLimit = "PT0S";
            definition.Settings.Hidden = false;
            definition.Settings.IdleSettings.IdleDuration = "";
            definition.Settings.IdleSettings.StopOnIdleEnd = false;
            definition.Settings.IdleSettings.RestartOnIdle = false;
            definition.Settings.IdleSettings.WaitTimeout = "";
            definition.Settings.MultipleInstances = TaskSchd.InstancesPolicy.IgnoreNew;
            definition.Settings.Priority = TaskSchd.Priority.Normal;
            definition.Settings.RestartCount = 0;
            definition.Settings.RunOnlyIfIdle = false;
            definition.Settings.RunOnlyIfNetworkAvailable = false;
            definition.Settings.StartWhenAvailable = true;
            definition.Settings.StopIfGoingOnBatteries = false;
            definition.Settings.WakeToRun = false;

            // Add task action to definition
            TaskSchd.IAction action = definition.Actions.Create(TaskSchd.ActionType.Execute);
            ((TaskSchd.IExecAction) action).Path = command == "" ? Config.AppFile : command;

            // Add arguments if not empty
            if(args != "")
                ((TaskSchd.IExecAction) action).Arguments = args;

            // Add logon trigger to definition, if requested
            TaskSchd.ITrigger trigger = null;
            if(logonTrigger) {
                trigger = definition.Triggers.Create(TaskSchd.TriggerType.Logon);
                trigger.Enabled = true;
            }

            // Open the specified task folder
            TaskSchd.ITaskFolder folder = service.GetFolder(folderName);

            // Expect the call may not be succesful
            try {

                // Register the task
                folder.RegisterTaskDefinition(
                    taskName,
                    definition,
                    TaskSchd.Registration.CreateOrUpdate,
                    null,
                    null,
                    TaskSchd.LogonType.None,
                    null);

            // Clean up even if the call failed
            } finally {

                // Release the COM objects
                if(logonTrigger)
                    Marshal.ReleaseComObject(trigger);
                Marshal.ReleaseComObject(action);
                Marshal.ReleaseComObject(definition);
                Marshal.ReleaseComObject(folder);
                Marshal.ReleaseComObject(service);

            }

        }

        // Deletes a scheduled task
        public static void DeleteTask(string folderName, string taskName) {

            // Set up a Task Service instance and connect to it
            TaskSchd.ITaskService service = (TaskSchd.ITaskService) new TaskSchd.TaskSchedulerClass();
            service.Connect();

            // Open the specified task folder
            TaskSchd.ITaskFolder folder = service.GetFolder(folderName);

            // Expect the call may not be succesful
            try {

                // Delete the task
                folder.DeleteTask(taskName, 0);

            // Clean up even if the call failed
            } finally {

                // Release the COM objects
                Marshal.ReleaseComObject(folder);
                Marshal.ReleaseComObject(service);

            }

        }

        // Checks if a scheduled task exists
        public static bool HasTask(string folderName, string taskName) {

            // Set up a Task Service instance and connect to it
            TaskSchd.ITaskService service = (TaskSchd.ITaskService) new TaskSchd.TaskSchedulerClass();
            service.Connect();

            // Open the specified task folder
            TaskSchd.ITaskFolder folder = service.GetFolder(folderName);

            // The call will be succesful only if the task exists
            try {

                // Attempt to retrieve the task details
                folder.GetTask(taskName);
                return true;

            } catch {

                // For our purposes, it's enough to interpret
                // any error as an indication the task doesn't exist
                return false;

            // Clean up even if the call failed
            } finally {

                // Release the COM objects
                Marshal.ReleaseComObject(folder);
                Marshal.ReleaseComObject(service);

            }

        }
#endregion

#region Window Manipulation
        // Retrieves the color of a given pixel given a window handle
        public static int GetPixel(IntPtr hWnd, Point point) {
            IntPtr hDC = User32.GetDC(hWnd);
            int color = Gdi32.GetPixel(hDC, point.X, point.Y);
            User32.ReleaseDC(hWnd, hDC);
            return color;
        }

        // Retrieves the text associated with a control
        public static string GetWindowText(IntPtr handle) {

            // Query the necessary buffer length
            int length = User32.GetWindowTextLength(handle);

            // Allocate the buffer
            char[] buffer = new char[length + 2];

            // Retrieve the text
            User32.GetWindowText(handle, buffer, buffer.Length);

            // Return the buffer as a string
            return new string(buffer);

        }

#region Power Plans, Caffeine & Process Helpers
        // Retrieves the GUID of the currently active Windows power scheme natively via PowrProf.dll
        public static Guid GetActivePowerPlanGuid() {
            IntPtr pGuid = IntPtr.Zero;
            try {
                if(PowrProf.PowerGetActiveScheme(IntPtr.Zero, out pGuid) == PowrProf.ERROR_SUCCESS && pGuid != IntPtr.Zero)
                    return (Guid) Marshal.PtrToStructure(pGuid, typeof(Guid));
            } catch {
            } finally {
                if(pGuid != IntPtr.Zero)
                    try { Kernel32.LocalFree(pGuid); } catch { }
            }
            return Guid.Empty;
        }

        // Reads the friendly name of a Windows power scheme GUID
        private static string ReadPowerPlanName(Guid schemeGuid) {
            uint size = 0;
            uint rc = PowrProf.PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size);
            if((rc == PowrProf.ERROR_SUCCESS || rc == PowrProf.ERROR_MORE_DATA) && size > 0) {
                IntPtr buf = Marshal.AllocHGlobal((int) size);
                try {
                    rc = PowrProf.PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, buf, ref size);
                    if(rc == PowrProf.ERROR_SUCCESS)
                        return (Marshal.PtrToStringUni(buf) ?? "").Trim();
                } finally {
                    Marshal.FreeHGlobal(buf);
                }
            }
            return schemeGuid.ToString();
        }

        // Enumerates every raw Windows power scheme (including duplicate friendly names)
        public static List<PowerPlanEntry> GetRawPowerPlans() {
            var list = new List<PowerPlanEntry>();
            Guid active = GetActivePowerPlanGuid();
            uint index = 0;
            int guidSize = Marshal.SizeOf(typeof(Guid));
            IntPtr buf = Marshal.AllocHGlobal(guidSize);
            try {
                while(true) {
                    uint size = (uint) guidSize;
                    uint rc = PowrProf.PowerEnumerate(
                        IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                        PowrProf.ACCESS_SCHEME, index, buf, ref size);
                    if(rc != PowrProf.ERROR_SUCCESS)
                        break;
                    Guid g = (Guid) Marshal.PtrToStructure(buf, typeof(Guid));
                    list.Add(new PowerPlanEntry(g, ReadPowerPlanName(g), g == active));
                    index++;
                }
            } catch {
            } finally {
                Marshal.FreeHGlobal(buf);
            }
            return list;
        }

        // Enumerates deduplicated installed Windows power plans with the active plan first
        public static List<PowerPlanEntry> GetPowerPlans() {
            Guid active = GetActivePowerPlanGuid();
            return ControlProtocol.DeduplicatePowerPlans(GetRawPowerPlans(), active);
        }

        // Enumerates the clean curated set of useful Windows power plans (plus active if custom)
        public static List<PowerPlanEntry> GetCuratedPowerPlans() {
            Guid active = GetActivePowerPlanGuid();
            return ControlProtocol.FilterCuratedPowerPlans(GetRawPowerPlans(), active);
        }

        // Enumerates orphaned duplicate / third-party bloat Windows power plans safe to remove
        public static List<PowerPlanEntry> GetDuplicatePowerPlans() {
            Guid active = GetActivePowerPlanGuid();
            return ControlProtocol.FindDuplicatePowerPlans(GetRawPowerPlans(), active);
        }

        // Returns the friendly name of the currently active Windows power scheme
        public static string GetActivePowerPlanName() {
            Guid active = GetActivePowerPlanGuid();
            if(active == Guid.Empty)
                return "";
            return ReadPowerPlanName(active);
        }

        // Switches the active Windows power plan by GUID or friendly name natively (zero powercfg spawn)
        public static bool SetPowerPlan(string guidOrName, out string resolvedName, out Guid resolvedGuid) {
            resolvedName = "";
            resolvedGuid = Guid.Empty;
            if(string.IsNullOrWhiteSpace(guidOrName))
                return false;

            var plans = GetRawPowerPlans();
            PowerPlanEntry matched;
            if(!ControlProtocol.TryResolvePowerPlan(plans, guidOrName, out matched))
                return false;

            return SetPowerPlan(matched.Guid, out resolvedName, out resolvedGuid, matched.Name);
        }

        // Switches the active Windows power plan directly by GUID
        public static bool SetPowerPlan(Guid schemeGuid, out string resolvedName, out Guid resolvedGuid, string knownName = null) {
            resolvedGuid = schemeGuid;
            resolvedName = !string.IsNullOrEmpty(knownName) ? knownName : ReadPowerPlanName(schemeGuid);
            try {
                Guid g = schemeGuid;
                return PowrProf.PowerSetActiveScheme(IntPtr.Zero, ref g) == PowrProf.ERROR_SUCCESS;
            } catch {
                return false;
            }
        }

        // Safely deletes an unused Windows power scheme by GUID (never deletes the currently active scheme)
        public static bool DeletePowerPlan(Guid schemeGuid) {
            if(schemeGuid == Guid.Empty)
                return false;
            Guid active = GetActivePowerPlanGuid();
            if(schemeGuid == active)
                return false;
            try {
                Guid g = schemeGuid;
                return PowrProf.PowerDeleteScheme(IntPtr.Zero, ref g) == PowrProf.ERROR_SUCCESS;
            } catch {
                return false;
            }
        }

        // Keep-Awake (Caffeine): dedicated background thread holding
        // ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED until toggled off.
        private static readonly object caffeineLock = new object();
        private static Thread caffeineThread;
        private static AutoResetEvent caffeineStop;
        private static volatile bool caffeineEnabled;

        public static bool IsCaffeineEnabled {
            get { return caffeineEnabled; }
        }

        public static void SetCaffeine(bool enabled) {
            lock(caffeineLock) {
                if(enabled == caffeineEnabled)
                    return;

                if(!enabled) {
                    caffeineEnabled = false;
                    try { caffeineStop?.Set(); } catch { }
                    try { caffeineThread?.Join(1000); } catch { }
                    caffeineThread = null;
                    try { caffeineStop?.Dispose(); } catch { }
                    caffeineStop = null;
                    return;
                }

                caffeineStop = new AutoResetEvent(false);
                caffeineEnabled = true;
                caffeineThread = new Thread(() => {
                    try {
                        Kernel32.SetLastError(0);
                        Kernel32.SetThreadExecutionState(
                            Kernel32.ExecutionState.Continuous
                            | Kernel32.ExecutionState.SystemRequired
                            | Kernel32.ExecutionState.DisplayRequired);
                        caffeineStop?.WaitOne();
                    } catch {
                    } finally {
                        try {
                            Kernel32.SetThreadExecutionState(Kernel32.ExecutionState.Continuous);
                        } catch { }
                    }
                }) {
                    Name = "OmenMon Caffeine Keep-Awake",
                    IsBackground = true
                };
                caffeineThread.Start();
            }
        }

        // Launches an executable if no process with that image name is already running.
        public static bool EnsureProcessRunning(string exePath, bool minimized = true) {
            if(string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return false;

            string procName = Path.GetFileNameWithoutExtension(exePath);
            Process[] existing = null;
            try {
                existing = Process.GetProcessesByName(procName);
                if(existing != null && existing.Length > 0)
                    return false;
            } catch {
            } finally {
                if(existing != null)
                    foreach(var p in existing)
                        try { p.Dispose(); } catch { }
            }

            try {
                var psi = new ProcessStartInfo {
                    FileName = exePath,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? "",
                    UseShellExecute = true,
                    WindowStyle = minimized ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal
                };
                using(Process.Start(psi)) { }
                return true;
            } catch {
                return false;
            }
        }

        // Verified Windows 11 hybrid CPU & PCIe power-setting GUIDs (Class 1 targets P-cores)
        private static readonly Guid GUID_SUB_PROCESSOR     = new Guid("54533251-82be-4824-96c1-47b60b740d00");
        private static readonly Guid GUID_CPMINCORES_C0     = new Guid("0cc5b647-c1df-4637-891a-dec35c318583");
        private static readonly Guid GUID_CPMINCORES_C1     = new Guid("0cc5b647-c1df-4637-891a-dec35c318584");
        private static readonly Guid GUID_EPP_C0            = new Guid("36687f9e-e3a5-4dbf-b1dc-15eb381c6863");
        private static readonly Guid GUID_EPP_C1            = new Guid("36687f9e-e3a5-4dbf-b1dc-15eb381c6864");
        private static readonly Guid GUID_BOOSTMODE         = new Guid("be337238-0d82-4146-a960-4f3749d470c7");
        private static readonly Guid GUID_HETERO_SCHED      = new Guid("93b8b6dc-0698-4d1c-9ee4-0644e900c85d");
        private static readonly Guid GUID_HETERO_SHORT      = new Guid("bae08b81-2d5e-4688-ad6a-13243356654b");
        private static readonly Guid GUID_SUB_PCIEXPRESS    = new Guid("501a4d13-42af-4429-9fd1-a8218c268e20");
        private static readonly Guid GUID_PCIE_ASPM         = new Guid("ee12f906-d277-404b-b6da-e5fa1a576df5");

        private static bool TryReadPowerAcValue(Guid schemeGuid, Guid subGroup, Guid settingGuid, out uint val) {
            val = 0;
            try {
                Guid g = schemeGuid, sg = subGroup, st = settingGuid;
                return PowrProf.PowerReadACValueIndex(IntPtr.Zero, ref g, ref sg, ref st, out val) == PowrProf.ERROR_SUCCESS;
            } catch {
                return false;
            }
        }

        private static bool TryWritePowerAcValue(Guid schemeGuid, Guid subGroup, Guid settingGuid, uint val) {
            try {
                Guid g = schemeGuid, sg = subGroup, st = settingGuid;
                return PowrProf.PowerWriteACValueIndex(IntPtr.Zero, ref g, ref sg, ref st, val) == PowrProf.ERROR_SUCCESS;
            } catch {
                return false;
            }
        }

        // Reads processor & PCIe AC tuning values for a Windows power scheme (prefers Class 1 P-core index).
        public static PowerPlanTuningValues ReadPowerPlanTuning(Guid schemeGuid) {
            var res = PowerPlanTuningValues.Unset();
            if(schemeGuid == Guid.Empty)
                return res;

            uint v;
            if(TryReadPowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_CPMINCORES_C1, out v)
                || TryReadPowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_CPMINCORES_C0, out v))
                res.CoreParkingMinPct = (int) v;

            if(TryReadPowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_EPP_C1, out v)
                || TryReadPowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_EPP_C0, out v))
                res.EppPct = (int) v;

            if(TryReadPowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_HETERO_SCHED, out v))
                res.HeteroPolicy = (int) v;

            if(TryReadPowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_BOOSTMODE, out v))
                res.BoostMode = (int) v;

            if(TryReadPowerAcValue(schemeGuid, GUID_SUB_PCIEXPRESS, GUID_PCIE_ASPM, out v))
                res.PcieAspm = (int) v;

            return res.Clamp();
        }

        public static PowerPlanTuningValues ReadActivePowerPlanTuning() {
            return ReadPowerPlanTuning(GetActivePowerPlanGuid());
        }

        // Writes non-negative fields into the target Windows power scheme AC profile and
        // re-applies the active scheme so Windows kernel scheduler/PEP pick up changes live.
        public static bool ApplyPowerPlanTuning(Guid schemeGuid, PowerPlanTuningValues values) {
            if(schemeGuid == Guid.Empty)
                return false;

            var clamped = values.Clamp();
            bool wroteAny = false;

            if(clamped.CoreParkingMinPct >= 0) {
                uint v = (uint) clamped.CoreParkingMinPct;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_CPMINCORES_C0, v)) wroteAny = true;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_CPMINCORES_C1, v)) wroteAny = true;
            }
            if(clamped.EppPct >= 0) {
                uint v = (uint) clamped.EppPct;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_EPP_C0, v)) wroteAny = true;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_EPP_C1, v)) wroteAny = true;
            }
            if(clamped.HeteroPolicy >= 0) {
                uint v = (uint) clamped.HeteroPolicy;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_HETERO_SCHED, v)) wroteAny = true;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_HETERO_SHORT, v)) wroteAny = true;
            }
            if(clamped.BoostMode >= 0) {
                uint v = (uint) clamped.BoostMode;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PROCESSOR, GUID_BOOSTMODE, v)) wroteAny = true;
            }
            if(clamped.PcieAspm >= 0) {
                uint v = (uint) clamped.PcieAspm;
                if(TryWritePowerAcValue(schemeGuid, GUID_SUB_PCIEXPRESS, GUID_PCIE_ASPM, v)) wroteAny = true;
            }

            if(wroteAny && schemeGuid == GetActivePowerPlanGuid()) {
                try {
                    Guid g = schemeGuid;
                    PowrProf.PowerSetActiveScheme(IntPtr.Zero, ref g);
                } catch { }
            }
            return wroteAny;
        }

        // High-resolution Windows timer (0.5 ms = 5000 x 100ns) via NtSetTimerResolution
        private static readonly object timerLock = new object();
        private static bool highResTimerRequested;

        public static bool IsHighResTimerEnabled {
            get { lock(timerLock) { return highResTimerRequested; } }
        }

        public static double GetCurrentTimerResolutionMs() {
            try {
                uint minR, maxR, curR;
                if(NtDll.NtQueryTimerResolution(out minR, out maxR, out curR) == 0 && curR > 0)
                    return curR / 10000.0;
            } catch { }
            return 15.625;
        }

        public static bool SetHighResTimer(bool enabled, out double currentMs) {
            lock(timerLock) {
                currentMs = GetCurrentTimerResolutionMs();
                if(enabled == highResTimerRequested)
                    return true;
                try {
                    uint cur = 0;
                    uint desired = 5000u; // 0.50 ms
                    if(!enabled) {
                        NtDll.NtSetTimerResolution(desired, false, out cur);
                        highResTimerRequested = false;
                        currentMs = cur > 0 ? cur / 10000.0 : GetCurrentTimerResolutionMs();
                        return true;
                    }
                    uint minR, maxR, nowR;
                    if(NtDll.NtQueryTimerResolution(out minR, out maxR, out nowR) == 0 && maxR > 0 && desired < maxR)
                        desired = maxR;
                    int status = NtDll.NtSetTimerResolution(desired, true, out cur);
                    if(status == 0) {
                        highResTimerRequested = true;
                        currentMs = cur > 0 ? cur / 10000.0 : desired / 10000.0;
                        return true;
                    }
                } catch { }
                return false;
            }
        }

        // Queries Windows battery percentage & live WMI discharge/charge wattage (mW -> W).
        public static BatteryPowerReading ReadBatteryPowerTelemetry() {
            var res = new BatteryPowerReading();
            try {
                PowerStatus ps = SystemInformation.PowerStatus;
                res.PowerOnline = (ps.PowerLineStatus == PowerLineStatus.Online);
                res.Charging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
                int pct = (int) Math.Round(ps.BatteryLifePercent * 100f);
                if(pct >= 0 && pct <= 100) {
                    res.Percent = pct;
                    res.Available = true;
                }
            } catch { }

            try {
                using(var session = Microsoft.Management.Infrastructure.CimSession.Create(null)) {
                    foreach(var inst in session.QueryInstances(@"root\wmi", "WQL",
                        "SELECT PowerOnline, Charging, Discharging, DischargeRate, ChargeRate FROM BatteryStatus")) {
                        using(inst) {
                            res.Available = true;
                            var pOnline = inst.CimInstanceProperties["PowerOnline"]?.Value;
                            var pChg    = inst.CimInstanceProperties["Charging"]?.Value;
                            var pDis    = inst.CimInstanceProperties["Discharging"]?.Value;
                            var pDisR   = inst.CimInstanceProperties["DischargeRate"]?.Value;
                            var pChgR   = inst.CimInstanceProperties["ChargeRate"]?.Value;
                            if(pOnline != null) res.PowerOnline = Convert.ToBoolean(pOnline);
                            if(pChg != null)    res.Charging    = Convert.ToBoolean(pChg);
                            if(pDis != null)    res.Discharging = Convert.ToBoolean(pDis);
                            if(pDisR != null)   res.DrainWatts  = Math.Max(0.0, Convert.ToDouble(pDisR) / 1000.0);
                            if(pChgR != null)   res.ChargeWatts = Math.Max(0.0, Convert.ToDouble(pChgR) / 1000.0);
                            break;
                        }
                    }
                }
            } catch { }
            return res;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WinFileTime {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out WinFileTime lpIdleTime, out WinFileTime lpKernelTime, out WinFileTime lpUserTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

        private static readonly object sysLoadLock = new object();
        private static bool hasPrevSysTimes;
        private static ulong prevSysIdle;
        private static ulong prevSysKernel;
        private static ulong prevSysUser;
        private static int lastCpuLoadPct;

        private static ulong FileTimeToUInt64(WinFileTime ft) {
            return ((ulong) ft.dwHighDateTime << 32) | ft.dwLowDateTime;
        }

        // Reads host CPU utilization % (via GetSystemTimes delta) and physical RAM used/total GB.
        public static void ReadSystemLoad(out int cpuPct, out double ramUsedGb, out double ramTotalGb) {
            cpuPct = lastCpuLoadPct;
            ramUsedGb = 0.0;
            ramTotalGb = 0.0;

            try {
                WinFileTime idleFt, kernFt, userFt;
                if(GetSystemTimes(out idleFt, out kernFt, out userFt)) {
                    ulong idle = FileTimeToUInt64(idleFt);
                    ulong kern = FileTimeToUInt64(kernFt);
                    ulong user = FileTimeToUInt64(userFt);
                    lock(sysLoadLock) {
                        if(hasPrevSysTimes) {
                            ulong dIdle = idle >= prevSysIdle ? (idle - prevSysIdle) : 0UL;
                            ulong dKern = kern >= prevSysKernel ? (kern - prevSysKernel) : 0UL;
                            ulong dUser = user >= prevSysUser ? (user - prevSysUser) : 0UL;
                            ulong total = dKern + dUser;
                            if(total > 0UL && total >= dIdle) {
                                int pct = (int) Math.Round(100.0 * (total - dIdle) / total);
                                lastCpuLoadPct = Math.Max(0, Math.Min(100, pct));
                            }
                        }
                        prevSysIdle = idle;
                        prevSysKernel = kern;
                        prevSysUser = user;
                        hasPrevSysTimes = true;
                        cpuPct = lastCpuLoadPct;
                    }
                }
            } catch { }

            try {
                var mem = new MemoryStatusEx { dwLength = (uint) Marshal.SizeOf(typeof(MemoryStatusEx)) };
                if(GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0UL) {
                    const double gb = 1024.0 * 1024.0 * 1024.0;
                    ramTotalGb = mem.ullTotalPhys / gb;
                    ulong used = mem.ullTotalPhys >= mem.ullAvailPhys ? (mem.ullTotalPhys - mem.ullAvailPhys) : 0UL;
                    ramUsedGb = used / gb;
                }
            } catch { }
        }

        // Queries Windows Virtualization-Based Security (VBS / HVCI) status via CIM (read-only).
        // Returns: 0 = Off, 1 = Enabled (Not Running), 2 = Running, -1 = Unknown.
        public static int GetVbsStatus() {
            try {
                using(var session = Microsoft.Management.Infrastructure.CimSession.Create(null)) {
                    foreach(var inst in session.QueryInstances(@"root\Microsoft\Windows\DeviceGuard", "WQL", "SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard")) {
                        using(inst) {
                            var val = inst.CimInstanceProperties["VirtualizationBasedSecurityStatus"]?.Value;
                            if(val != null)
                                return Convert.ToInt32(val);
                        }
                    }
                }
            } catch { }
            return -1;
        }

        // Locates ThrottleStop.ini read-only from profile LaunchExe paths or standard Desktop folders.
        public static string FindThrottleStopIniPath(IEnumerable<SystemProfileData> profiles) {
            var candidates = new List<string>();
            if(profiles != null) {
                foreach(var prof in profiles) {
                    if(prof == null || string.IsNullOrWhiteSpace(prof.LaunchExe))
                        continue;
                    if(prof.LaunchExe.IndexOf("ThrottleStop", StringComparison.OrdinalIgnoreCase) >= 0) {
                        string dir = Path.GetDirectoryName(prof.LaunchExe);
                        if(!string.IsNullOrEmpty(dir))
                            candidates.Add(Path.Combine(dir, "ThrottleStop.ini"));
                    }
                }
            }

            try {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if(!string.IsNullOrEmpty(desktop)) {
                    candidates.Add(Path.Combine(desktop, "+", "ts", "ThrottleStop.ini"));
                    candidates.Add(Path.Combine(desktop, "ts", "ThrottleStop.ini"));
                    candidates.Add(Path.Combine(desktop, "ThrottleStop.ini"));
                }
            } catch { }

            foreach(string path in candidates) {
                try {
                    if(!string.IsNullOrEmpty(path) && File.Exists(path))
                        return path;
                } catch { }
            }
            return null;
        }
#endregion

        // Maximum notification icon tooltip text length
        public const int NOTIFY_ICON_TEXT_MAXLEN = 128;

        // Sets the text of the notification icon bypassing the 64-character limit
        public static void SetNotifyIconText(NotifyIcon icon, string text) {

            // There is still a limit, only higher
            if(text.Length >= NOTIFY_ICON_TEXT_MAXLEN)
                throw new ArgumentOutOfRangeException(); // 127 is the new 63

            // Retrieve the field and method using reflection
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = typeof(NotifyIcon);

            // Set the new text
            type.GetField("text", flags).SetValue(icon, text);

            // Update the icon
            if((bool) type.GetField("added", flags).GetValue(icon))
                type.GetMethod("UpdateIcon", flags)
                    .Invoke(icon, new object[] { true });

        }
#endregion

    }

}
