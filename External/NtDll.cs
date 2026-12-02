  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System.Runtime.InteropServices;

namespace OmenMon.External {

    // Minimal ntdll.dll P/Invokes for Windows high-resolution timer resolution (0.5 ms).
    public static class NtDll {
        public const string DllName = "ntdll.dll";

        [DllImport(DllName, CallingConvention = CallingConvention.Winapi)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int NtQueryTimerResolution(
            out uint MinimumResolution,
            out uint MaximumResolution,
            out uint CurrentResolution);

        [DllImport(DllName, CallingConvention = CallingConvention.Winapi)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int NtSetTimerResolution(
            uint DesiredResolution,
            [MarshalAs(UnmanagedType.Bool)] bool SetResolution,
            out uint CurrentResolution);
    }

}
