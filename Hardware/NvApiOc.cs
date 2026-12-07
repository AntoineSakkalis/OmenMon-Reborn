  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Native NVIDIA NVAPI/NVML overclock & telemetry engine © 2026 AntoineSakkalis

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using OmenMon.Library;

namespace OmenMon.Hardware.Gpu {

    // Native NVIDIA overclocking & telemetry engine via nvapi64.dll + nvml.dll.
    // Replaces MSI Afterburner for core/memory clock offsets, optional max clock cap,
    // live telemetry, per-profile OC, and crash-safe startup auto-apply.
    public static class NvApiOc {

#region Function IDs & Native Delegates
        private const uint ID_Initialize                        = 0x0150E828;
        private const uint ID_EnumPhysicalGPUs                  = 0xE5AC921F;
        private const uint ID_GPU_GetFullName                   = 0xCEEE8E9F;
        private const uint ID_GPU_GetPstates20                  = 0x6FF81213;
        private const uint ID_GPU_SetPstates20                  = 0x0F4DAE6B;
        private const uint ID_GPU_GetAllClockFreqs              = 0xDCB616C3;
        private const uint ID_GPU_ClientThermalPoliciesGetInfo  = 0x0D258BB5;
        private const uint ID_GPU_ClientThermalPoliciesGetStatus= 0xE9C425A1;
        private const uint ID_GPU_ClientThermalPoliciesSetStatus= 0x34C0B13D;

        private const uint ID_DRS_CreateSession                 = 0x0694D52E;
        private const uint ID_DRS_DestroySession                = 0xDAD9CFF8;
        private const uint ID_DRS_LoadSettings                  = 0x375DBD6B;
        private const uint ID_DRS_SaveSettings                  = 0xFCBC7E14;
        private const uint ID_DRS_GetBaseGlobalProfile          = 0xDA8466A0;
        private const uint ID_DRS_GetSetting                    = 0x73BF8338;
        private const uint ID_DRS_SetSetting                    = 0x577DD202;
        private const uint ID_DRS_RestoreDefaultSetting         = 0x53F0381E;

        private const int NVDRS_SETTING_V1_SIZE            = 12320;
        private const uint NVDRS_SETTING_V1_VER            = 12320u | (1u << 16); // 0x13020
        private const int NVDRS_OFF_SETTING_ID             = 4100;
        private const int NVDRS_OFF_SETTING_TYPE           = 4104;
        private const int NVDRS_OFF_CURRENT_U32            = 8220;
        private const int NVAPI_SETTING_NOT_FOUND          = -160;

        private const int NV_GPU_PERF_PSTATES20_V1_SIZE = 7316;
        private const int NV_GPU_PERF_PSTATES20_V2_SIZE = 7416;
        private const int NV_PSTATES20_HEADER_SIZE      = 20;
        private const int NV_PSTATES20_ENTRY_STRIDE     = 456;
        private const int NV_PSTATES20_CLOCK_STRIDE     = 44;

        private const int NV_GPU_CLOCK_FREQUENCIES_V2_SIZE = 264;
        private const int NV_THERM_POLICIES_INFO_V2_SIZE   = 104;
        private const int NV_THERM_POLICIES_STATUS_V2_SIZE = 56;

        private const int DOMAIN_GRAPHICS = 0;
        private const int DOMAIN_MEMORY   = 4;
        private const int TYPE_SINGLE     = 0;

        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr NvApiQueryInterface(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_Init();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_EnumGpus([Out] IntPtr[] handles, out int count);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_GetName(IntPtr handle, StringBuilder name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_GpuStructPtr(IntPtr handle, IntPtr buf);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_DrsOutPtr(out IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_DrsPtr(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_DrsGetProfile(IntPtr session, out IntPtr profile);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_DrsSettingOp(IntPtr session, IntPtr profile, uint settingId, IntPtr buf);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_DrsSetSetting(IntPtr session, IntPtr profile, IntPtr buf);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int D_DrsRestoreSetting(IntPtr session, IntPtr profile, uint settingId);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMw);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetClockInfo(IntPtr device, int clockType, out uint clockMHz);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint tempC);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceSetGpuLockedClocks(IntPtr device, uint minMHz, uint maxMHz);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceResetGpuLockedClocks(IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceSetMemoryLockedClocks(IntPtr device, uint minMHz, uint maxMHz);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceResetMemoryLockedClocks(IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr device, out uint currLinkGen);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetCurrPcieLinkWidth(IntPtr device, out uint currLinkWidth);

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization {
            public uint gpu;
            public uint memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlMemory {
            public ulong total;
            public ulong free;
            public ulong used;
        }

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetPerformanceState(IntPtr device, out int pState);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr device, out uint limitMw);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong clocksThrottleReasons);
#endregion

#region State & Initialization
        private static readonly object syncLock = new object();
        private static bool initAttempted;
        private static bool nvapiReady;
        private static bool nvmlReady;

        private static IntPtr gpuHandle;
        private static IntPtr nvmlDevice;
        private static string cachedGpuName = "";

        private static D_EnumGpus fnEnumGpus;
        private static D_GetName fnGetName;
        private static D_GpuStructPtr fnGetPstates20;
        private static D_GpuStructPtr fnSetPstates20;
        private static D_GpuStructPtr fnGetAllClocks;
        private static D_GpuStructPtr fnThermGetInfo;
        private static D_GpuStructPtr fnThermGetStatus;
        private static D_GpuStructPtr fnThermSetStatus;
        private static D_DrsOutPtr fnDrsCreateSession;
        private static D_DrsPtr fnDrsDestroySession;
        private static D_DrsPtr fnDrsLoadSettings;
        private static D_DrsPtr fnDrsSaveSettings;
        private static D_DrsGetProfile fnDrsGetBaseProfile;
        private static D_DrsSettingOp fnDrsGetSetting;
        private static D_DrsSetSetting fnDrsSetSetting;
        private static D_DrsRestoreSetting fnDrsRestoreDefault;
        private static bool drsReady;

        private static int appliedCoreMHz;
        private static int appliedMemMHz;
        private static int appliedMaxClockMHz;
        private static int appliedMaxTempC;
        private static int appliedMemLockMHz;
        private static int thermalGuardCapMHz;
        private static int powerGuardCapMHz;

        private static bool hwTempPolicySupported;
        private static int hwTempMinC = 75;
        private static int hwTempDefC = 87;
        private static int hwTempMaxC = 87;
        private static int hwTempController;

        private static void EnsureInitialized() {
            if(initAttempted)
                return;
            lock(syncLock) {
                if(initAttempted)
                    return;
                initAttempted = true;

                try {
                    IntPtr pInit = NvApiQueryInterface(ID_Initialize);
                    if(pInit != IntPtr.Zero) {
                        var fnInit = (D_Init) Marshal.GetDelegateForFunctionPointer(pInit, typeof(D_Init));
                        if(fnInit() == 0) {
                            IntPtr pEnum = NvApiQueryInterface(ID_EnumPhysicalGPUs);
                            IntPtr pName = NvApiQueryInterface(ID_GPU_GetFullName);
                            IntPtr pGetP = NvApiQueryInterface(ID_GPU_GetPstates20);
                            IntPtr pSetP = NvApiQueryInterface(ID_GPU_SetPstates20);
                            IntPtr pClk  = NvApiQueryInterface(ID_GPU_GetAllClockFreqs);

                            if(pEnum != IntPtr.Zero && pSetP != IntPtr.Zero) {
                                fnEnumGpus = (D_EnumGpus) Marshal.GetDelegateForFunctionPointer(pEnum, typeof(D_EnumGpus));
                                IntPtr[] handles = new IntPtr[64];
                                int count = 0;
                                if(fnEnumGpus(handles, out count) == 0 && count > 0) {
                                    gpuHandle = handles[0];
                                    if(pName != IntPtr.Zero) {
                                        fnGetName = (D_GetName) Marshal.GetDelegateForFunctionPointer(pName, typeof(D_GetName));
                                        var sb = new StringBuilder(128);
                                        if(fnGetName(gpuHandle, sb) == 0)
                                            cachedGpuName = sb.ToString().Trim();
                                    }
                                    if(pGetP != IntPtr.Zero)
                                        fnGetPstates20 = (D_GpuStructPtr) Marshal.GetDelegateForFunctionPointer(pGetP, typeof(D_GpuStructPtr));
                                    fnSetPstates20 = (D_GpuStructPtr) Marshal.GetDelegateForFunctionPointer(pSetP, typeof(D_GpuStructPtr));
                                    if(pClk != IntPtr.Zero)
                                        fnGetAllClocks = (D_GpuStructPtr) Marshal.GetDelegateForFunctionPointer(pClk, typeof(D_GpuStructPtr));

                                    IntPtr pTInfo = NvApiQueryInterface(ID_GPU_ClientThermalPoliciesGetInfo);
                                    IntPtr pTStat = NvApiQueryInterface(ID_GPU_ClientThermalPoliciesGetStatus);
                                    IntPtr pTSet  = NvApiQueryInterface(ID_GPU_ClientThermalPoliciesSetStatus);
                                    if(pTInfo != IntPtr.Zero)
                                        fnThermGetInfo = (D_GpuStructPtr) Marshal.GetDelegateForFunctionPointer(pTInfo, typeof(D_GpuStructPtr));
                                    if(pTStat != IntPtr.Zero)
                                        fnThermGetStatus = (D_GpuStructPtr) Marshal.GetDelegateForFunctionPointer(pTStat, typeof(D_GpuStructPtr));
                                    if(pTSet != IntPtr.Zero)
                                        fnThermSetStatus = (D_GpuStructPtr) Marshal.GetDelegateForFunctionPointer(pTSet, typeof(D_GpuStructPtr));

                                    nvapiReady = true;
                                    ProbeThermalPolicyInfoLocked();

                                    IntPtr pDc = NvApiQueryInterface(ID_DRS_CreateSession);
                                    IntPtr pDd = NvApiQueryInterface(ID_DRS_DestroySession);
                                    IntPtr pDl = NvApiQueryInterface(ID_DRS_LoadSettings);
                                    IntPtr pDs = NvApiQueryInterface(ID_DRS_SaveSettings);
                                    IntPtr pDb = NvApiQueryInterface(ID_DRS_GetBaseGlobalProfile);
                                    IntPtr pDg = NvApiQueryInterface(ID_DRS_GetSetting);
                                    IntPtr pDp = NvApiQueryInterface(ID_DRS_SetSetting);
                                    IntPtr pDr = NvApiQueryInterface(ID_DRS_RestoreDefaultSetting);
                                    if(pDc != IntPtr.Zero && pDd != IntPtr.Zero && pDl != IntPtr.Zero
                                        && pDs != IntPtr.Zero && pDb != IntPtr.Zero && pDg != IntPtr.Zero && pDp != IntPtr.Zero) {
                                        fnDrsCreateSession  = (D_DrsOutPtr) Marshal.GetDelegateForFunctionPointer(pDc, typeof(D_DrsOutPtr));
                                        fnDrsDestroySession = (D_DrsPtr) Marshal.GetDelegateForFunctionPointer(pDd, typeof(D_DrsPtr));
                                        fnDrsLoadSettings   = (D_DrsPtr) Marshal.GetDelegateForFunctionPointer(pDl, typeof(D_DrsPtr));
                                        fnDrsSaveSettings   = (D_DrsPtr) Marshal.GetDelegateForFunctionPointer(pDs, typeof(D_DrsPtr));
                                        fnDrsGetBaseProfile = (D_DrsGetProfile) Marshal.GetDelegateForFunctionPointer(pDb, typeof(D_DrsGetProfile));
                                        fnDrsGetSetting     = (D_DrsSettingOp) Marshal.GetDelegateForFunctionPointer(pDg, typeof(D_DrsSettingOp));
                                        fnDrsSetSetting     = (D_DrsSetSetting) Marshal.GetDelegateForFunctionPointer(pDp, typeof(D_DrsSetSetting));
                                        if(pDr != IntPtr.Zero)
                                            fnDrsRestoreDefault = (D_DrsRestoreSetting) Marshal.GetDelegateForFunctionPointer(pDr, typeof(D_DrsRestoreSetting));
                                        drsReady = true;
                                    }
                                }
                            }
                        }
                    }
                } catch {
                    nvapiReady = false;
                }

                try {
                    if(nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out nvmlDevice) == 0 && nvmlDevice != IntPtr.Zero)
                        nvmlReady = true;
                } catch {
                    nvmlReady = false;
                }
            }
        }

        public static bool IsAvailable {
            get {
                EnsureInitialized();
                return nvapiReady && gpuHandle != IntPtr.Zero;
            }
        }

        public static bool IsHwTempPolicySupported {
            get {
                EnsureInitialized();
                return hwTempPolicySupported;
            }
        }

        public static int HwTempMinC {
            get { EnsureInitialized(); return hwTempMinC; }
        }

        public static int HwTempDefaultC {
            get { EnsureInitialized(); return hwTempDefC; }
        }

        public static int HwTempMaxC {
            get { EnsureInitialized(); return hwTempMaxC; }
        }

        public static GpuOcSettings GetAppliedSettings() {
            lock(syncLock) {
                return new GpuOcSettings(appliedCoreMHz, appliedMemMHz, appliedMaxClockMHz, appliedMaxTempC);
            }
        }

        public static bool HasActiveThermalTarget {
            get { lock(syncLock) { return appliedMaxTempC > 0; } }
        }

        // Re-asserts the NVIDIA hardware thermal limit if BIOS SetGpuPower (0x22), sleep/resume,
        // or a driver reset reverted ClientThermalPolicies back to stock (87°C).
        public static bool ReassertHwThermalLimitIfDrifted(int liveHwLimitC) {
            if(!nvapiReady || gpuHandle == IntPtr.Zero)
                return false;
            lock(syncLock) {
                if(!hwTempPolicySupported || appliedMaxTempC < hwTempMinC || liveHwLimitC <= 0)
                    return false;
                int expectedHw = Math.Max(hwTempMinC, Math.Min(hwTempMaxC, appliedMaxTempC));
                if(Math.Abs(liveHwLimitC - expectedHw) >= 1)
                    return TryWriteHwTempLimitLocked(expectedHw);
                return false;
            }
        }

        private static void ProbeThermalPolicyInfoLocked() {
            hwTempPolicySupported = false;
            if(fnThermGetInfo == null || fnThermSetStatus == null || gpuHandle == IntPtr.Zero)
                return;

            IntPtr buf = Marshal.AllocHGlobal(NV_THERM_POLICIES_INFO_V2_SIZE);
            try {
                ZeroMemory(buf, NV_THERM_POLICIES_INFO_V2_SIZE);
                Marshal.WriteInt32(buf, 0, NV_THERM_POLICIES_INFO_V2_SIZE | (2 << 16));
                if(fnThermGetInfo(gpuHandle, buf) == 0) {
                    int flags = Marshal.ReadInt32(buf, 4);
                    if((flags & 0xFF) > 0) {
                        hwTempController = Marshal.ReadInt32(buf, 8);
                        int minRaw = Marshal.ReadInt32(buf, 16);
                        int defRaw = Marshal.ReadInt32(buf, 20);
                        int maxRaw = Marshal.ReadInt32(buf, 24);
                        int minC = (int) Math.Round(minRaw / 256.0);
                        int defC = (int) Math.Round(defRaw / 256.0);
                        int maxC = (int) Math.Round(maxRaw / 256.0);
                        if(minC >= 50 && maxC >= minC && maxC <= 105) {
                            hwTempMinC = minC;
                            hwTempDefC = (defC >= minC && defC <= maxC) ? defC : maxC;
                            hwTempMaxC = maxC;
                            hwTempPolicySupported = true;
                        }
                    }
                }
            } catch {
                hwTempPolicySupported = false;
            } finally {
                Marshal.FreeHGlobal(buf);
            }
        }
#endregion

#region Telemetry
        public static GpuTelemetry GetTelemetry() {
            EnsureInitialized();
            var t = new GpuTelemetry {
                Available = nvapiReady && gpuHandle != IntPtr.Zero,
                Name = cachedGpuName,
                PcieLinkGen = -1,
                PcieLinkWidth = -1,
                PState = -1
            };
            if(!t.Available)
                return t;

            lock(syncLock) {
                t.AppliedCoreOffsetMHz  = appliedCoreMHz;
                t.AppliedMemOffsetMHz   = appliedMemMHz;
                t.AppliedMaxClockMHz    = appliedMaxClockMHz;
                t.TargetMaxTempC        = appliedMaxTempC;
                t.AppliedMemLockMHz     = appliedMemLockMHz;
                t.ThermalGuardCapMHz    = thermalGuardCapMHz;
                t.HwTempPolicySupported = hwTempPolicySupported;
                t.HwTempLimitMinC       = hwTempMinC;
                t.HwTempLimitMaxC       = hwTempMaxC;
                t.HwTempLimitC          = hwTempDefC;

                int hwLim;
                if(hwTempPolicySupported && TryReadHwTempLimitLocked(out hwLim))
                    t.HwTempLimitC = hwLim;

                // Read live deltas directly from NVAPI GetPstates20 if supported
                if(fnGetPstates20 != null) {
                    int coreD, memD;
                    if(TryReadPstate0DeltasLocked(out coreD, out memD)) {
                        appliedCoreMHz = coreD;
                        appliedMemMHz  = memD;
                        t.AppliedCoreOffsetMHz = coreD;
                        t.AppliedMemOffsetMHz  = memD;
                    }
                }

                // Prefer NVML for fast clock + power + temp reads, fall back to NVAPI clocks
                if(nvmlReady && nvmlDevice != IntPtr.Zero) {
                    try {
                        uint cMhz = 0, mMhz = 0, pMw = 0, tmp = 0;
                        if(nvmlDeviceGetClockInfo(nvmlDevice, 0, out cMhz) == 0) t.CoreClockMHz = (int) cMhz;
                        if(nvmlDeviceGetClockInfo(nvmlDevice, 2, out mMhz) == 0) t.MemClockMHz  = (int) mMhz;
                        if(nvmlDeviceGetPowerUsage(nvmlDevice, out pMw) == 0)    t.PowerWatts   = pMw / 1000.0;
                        if(nvmlDeviceGetTemperature(nvmlDevice, 0, out tmp) == 0) t.TempC      = (int) tmp;
                        uint pcieGen = 0, pcieWidth = 0;
                        int pState = -1;
                        if(nvmlDeviceGetCurrPcieLinkGeneration(nvmlDevice, out pcieGen) == 0) t.PcieLinkGen = (int) pcieGen;
                        if(nvmlDeviceGetCurrPcieLinkWidth(nvmlDevice, out pcieWidth) == 0)  t.PcieLinkWidth = (int) pcieWidth;
                        if(nvmlDeviceGetPerformanceState(nvmlDevice, out pState) == 0)      t.PState = pState;
                        NvmlUtilization util;
                        if(nvmlDeviceGetUtilizationRates(nvmlDevice, out util) == 0) {
                            t.GpuUtilPct = (int) Math.Min(100u, util.gpu);
                            t.MemUtilPct = (int) Math.Min(100u, util.memory);
                        }
                        NvmlMemory memInfo;
                        if(nvmlDeviceGetMemoryInfo(nvmlDevice, out memInfo) == 0 && memInfo.total > 0) {
                            t.VramUsedMB  = (int) (memInfo.used / (1024UL * 1024UL));
                            t.VramTotalMB = (int) (memInfo.total / (1024UL * 1024UL));
                        }
                        uint enforcedMw = 0;
                        if(nvmlDeviceGetEnforcedPowerLimit(nvmlDevice, out enforcedMw) == 0 && enforcedMw > 0)
                            t.EnforcedPowerLimitWatts = (int) Math.Round(enforcedMw / 1000.0);
                        ulong throttleMask = 0;
                        if(nvmlDeviceGetCurrentClocksThrottleReasons(nvmlDevice, out throttleMask) == 0)
                            t.ThrottleReasons = throttleMask;
                    } catch { }
                }

                if((t.CoreClockMHz == 0 || t.MemClockMHz == 0) && fnGetAllClocks != null) {
                    IntPtr mem = Marshal.AllocHGlobal(NV_GPU_CLOCK_FREQUENCIES_V2_SIZE);
                    try {
                        ZeroMemory(mem, NV_GPU_CLOCK_FREQUENCIES_V2_SIZE);
                        Marshal.WriteInt32(mem, 0, NV_GPU_CLOCK_FREQUENCIES_V2_SIZE | (2 << 16));
                        Marshal.WriteInt32(mem, 4, 0);
                        if(fnGetAllClocks(gpuHandle, mem) == 0) {
                            if(t.CoreClockMHz == 0)
                                t.CoreClockMHz = Marshal.ReadInt32(mem, 8 + DOMAIN_GRAPHICS * 8 + 4) / 1000;
                            if(t.MemClockMHz == 0)
                                t.MemClockMHz = Marshal.ReadInt32(mem, 8 + DOMAIN_MEMORY * 8 + 4) / 1000;
                        }
                    } catch {
                    } finally {
                        Marshal.FreeHGlobal(mem);
                    }
                }
            }

            return t;
        }

        private static bool TryReadPstate0DeltasLocked(out int coreMHz, out int memMHz) {
            coreMHz = appliedCoreMHz;
            memMHz  = appliedMemMHz;
            if(fnGetPstates20 == null || gpuHandle == IntPtr.Zero)
                return false;

            int[] sizes = new int[] { NV_GPU_PERF_PSTATES20_V2_SIZE, NV_GPU_PERF_PSTATES20_V1_SIZE };
            int[] vers  = new int[] { 2, 1 };
            for(int attempt = 0; attempt < 2; attempt++) {
                int sz = sizes[attempt];
                int ver = vers[attempt];
                IntPtr p = Marshal.AllocHGlobal(sz);
                try {
                    ZeroMemory(p, sz);
                    Marshal.WriteInt32(p, 0, sz | (ver << 16));
                    if(fnGetPstates20(gpuHandle, p) == 0) {
                        int nPs  = Marshal.ReadInt32(p, 8);
                        int nClk = Marshal.ReadInt32(p, 12);
                        if(nPs > 0) {
                            int psOff = NV_PSTATES20_HEADER_SIZE; // pstates[0] (P0)
                            for(int c = 0; c < Math.Min(nClk, 8); c++) {
                                int coff = psOff + 8 + c * NV_PSTATES20_CLOCK_STRIDE;
                                int dom = Marshal.ReadInt32(p, coff);
                                int deltaKHz = Marshal.ReadInt32(p, coff + 12);
                                if(dom == DOMAIN_GRAPHICS)
                                    coreMHz = (int) Math.Round(deltaKHz / 1000.0);
                                else if(dom == DOMAIN_MEMORY)
                                    memMHz = (int) Math.Round(deltaKHz / 1000.0);
                            }
                            return true;
                        }
                    }
                } catch {
                } finally {
                    Marshal.FreeHGlobal(p);
                }
            }
            return false;
        }

        private static bool TryReadHwTempLimitLocked(out int tempC) {
            tempC = hwTempDefC;
            if(!hwTempPolicySupported || fnThermGetStatus == null || gpuHandle == IntPtr.Zero)
                return false;

            IntPtr buf = Marshal.AllocHGlobal(NV_THERM_POLICIES_STATUS_V2_SIZE);
            try {
                ZeroMemory(buf, NV_THERM_POLICIES_STATUS_V2_SIZE);
                Marshal.WriteInt32(buf, 0, NV_THERM_POLICIES_STATUS_V2_SIZE | (2 << 16));
                if(fnThermGetStatus(gpuHandle, buf) == 0) {
                    int count = Marshal.ReadInt32(buf, 4);
                    if(count > 0) {
                        int valRaw = Marshal.ReadInt32(buf, 12);
                        tempC = (int) Math.Round(valRaw / 256.0);
                        return true;
                    }
                }
            } catch {
            } finally {
                Marshal.FreeHGlobal(buf);
            }
            return false;
        }

        private static bool TryWriteHwTempLimitLocked(int targetTempC) {
            if(!hwTempPolicySupported || fnThermSetStatus == null || gpuHandle == IntPtr.Zero)
                return false;

            int clamped = Math.Max(hwTempMinC, Math.Min(hwTempMaxC, targetTempC));
            IntPtr buf = Marshal.AllocHGlobal(NV_THERM_POLICIES_STATUS_V2_SIZE);
            try {
                ZeroMemory(buf, NV_THERM_POLICIES_STATUS_V2_SIZE);
                Marshal.WriteInt32(buf, 0, NV_THERM_POLICIES_STATUS_V2_SIZE | (2 << 16));
                Marshal.WriteInt32(buf, 4, 1);                 // count = 1
                Marshal.WriteInt32(buf, 8, hwTempController);  // controller id
                Marshal.WriteInt32(buf, 12, clamped * 256);    // 24.8 fixed point °C
                Marshal.WriteInt32(buf, 16, 0);                // flags
                return fnThermSetStatus(gpuHandle, buf) == 0;
            } catch {
                return false;
            } finally {
                Marshal.FreeHGlobal(buf);
            }
        }
#endregion

#region Overclock Apply & Crash-Safe Startup
        public static bool Apply(GpuOcSettings requested, out string message) {
            EnsureInitialized();
            if(!nvapiReady || gpuHandle == IntPtr.Zero || fnSetPstates20 == null) {
                message = "NVIDIA GPU OC unavailable on this system";
                return false;
            }

            GpuOcSettings target = GpuOcLogic.Clamp(requested);
            int coreKHz = GpuOcLogic.CoreOffsetToNvApiKHz(target.CoreOffsetMHz);
            int memKHz  = GpuOcLogic.MemOffsetToNvApiKHz(target.MemOffsetMHz);

            int rc = -1;
            lock(syncLock) {
                // Try V2 first, then V1 fallback if driver expects V1 struct
                int[] sizes = new int[] { NV_GPU_PERF_PSTATES20_V2_SIZE, NV_GPU_PERF_PSTATES20_V1_SIZE };
                int[] vers  = new int[] { 2, 1 };
                for(int attempt = 0; attempt < 2; attempt++) {
                    int sz  = sizes[attempt];
                    int ver = vers[attempt];
                    IntPtr p = Marshal.AllocHGlobal(sz);
                    try {
                        ZeroMemory(p, sz);
                        Marshal.WriteInt32(p, 0, sz | (ver << 16));
                        Marshal.WriteInt32(p, 4, 0); // bIsEditable = 0 for Set
                        Marshal.WriteInt32(p, 8, 1); // numPstates = 1 (P0)
                        Marshal.WriteInt32(p, 12, 2); // numClocks = 2 (Graphics + Memory)
                        Marshal.WriteInt32(p, 16, 0); // numBaseVoltages = 0

                        int psOff = NV_PSTATES20_HEADER_SIZE;
                        Marshal.WriteInt32(p, psOff, 0); // pstateId = P0
                        Marshal.WriteInt32(p, psOff + 4, 0);

                        // clk[0]: Core / Graphics offset
                        int c0 = psOff + 8;
                        Marshal.WriteInt32(p, c0 + 0, DOMAIN_GRAPHICS);
                        Marshal.WriteInt32(p, c0 + 4, TYPE_SINGLE);
                        Marshal.WriteInt32(p, c0 + 12, coreKHz);

                        // clk[1]: Memory offset
                        int c1 = c0 + NV_PSTATES20_CLOCK_STRIDE;
                        Marshal.WriteInt32(p, c1 + 0, DOMAIN_MEMORY);
                        Marshal.WriteInt32(p, c1 + 4, TYPE_SINGLE);
                        Marshal.WriteInt32(p, c1 + 12, memKHz);

                        rc = fnSetPstates20(gpuHandle, p);
                        if(rc == 0)
                            break;
                    } finally {
                        Marshal.FreeHGlobal(p);
                    }
                }

                if(rc == 0) {
                    appliedCoreMHz = target.CoreOffsetMHz;
                    appliedMemMHz  = target.MemOffsetMHz;
                }

                // Apply or reset optional core clock ceiling via NVML
                string capNote = "";
                thermalGuardCapMHz = 0;
                powerGuardCapMHz = 0;
                if(nvmlReady && nvmlDevice != IntPtr.Zero) {
                    try {
                        if(target.MaxClockMHz > 0) {
                            int lrc = nvmlDeviceSetGpuLockedClocks(nvmlDevice, 210u, (uint) target.MaxClockMHz);
                            if(lrc == 0) {
                                appliedMaxClockMHz = target.MaxClockMHz;
                                capNote = ", Cap " + target.MaxClockMHz + " MHz";
                            }
                        } else {
                            int rrc = nvmlDeviceResetGpuLockedClocks(nvmlDevice);
                            if(rrc == 0)
                                appliedMaxClockMHz = 0;
                        }
                    } catch { }
                }

                string tempNote;
                ApplyThermalLimitLocked(target.MaxTempC, out tempNote);

                if(rc != 0) {
                    message = "NvAPI_GPU_SetPstates20 failed (rc=" + rc + ")";
                    return false;
                }

                message = GpuOcLogic.IsStock(target)
                    ? "GPU OC & Thermal Limit reset to Stock (0 / 0 MHz)"
                    : string.Format("GPU OC active: Core {0:+#;-#;0} MHz, Mem {1:+#;-#;0} MHz{2}{3}",
                        target.CoreOffsetMHz, target.MemOffsetMHz, capNote, tempNote);
                return true;
            }
        }

        public static bool SetMaxGpuTemp(int rawMaxTempC, out string message) {
            EnsureInitialized();
            if(!nvapiReady || gpuHandle == IntPtr.Zero) {
                message = "NVIDIA GPU unavailable on this system";
                return false;
            }

            int target = GpuOcLogic.ClampMaxTemp(rawMaxTempC);
            lock(syncLock) {
                string note;
                bool ok = ApplyThermalLimitLocked(target, out note);
                message = target <= 0
                    ? "GPU Max Temp restored to Stock (" + hwTempDefC + "°C)"
                    : "GPU Max Temp set to " + target + "°C" + note;
                return ok;
            }
        }

        private static bool ApplyThermalLimitLocked(int targetTempC, out string note) {
            note = "";
            int clamped = GpuOcLogic.ClampMaxTemp(targetTempC);
            appliedMaxTempC = clamped;
            thermalGuardCapMHz = 0;

            if(clamped <= 0) {
                bool hwReset = true;
                if(hwTempPolicySupported)
                    hwReset = TryWriteHwTempLimitLocked(hwTempDefC);

                // Restore NVML lock back to strictest remaining cap (or release completely)
                ReconcileLockedClocksLocked();
                return hwReset;
            }

            bool hwSet = false;
            if(hwTempPolicySupported) {
                int hwTarget = Math.Max(hwTempMinC, Math.Min(hwTempMaxC, clamped));
                hwSet = TryWriteHwTempLimitLocked(hwTarget);
            }

            if(clamped >= hwTempMinC && hwSet)
                note = ", Max Temp " + clamped + "°C (HW)";
            else
                note = ", Max Temp " + clamped + "°C (Guard)";
            return true;
        }

        private static bool ReconcileLockedClocksLocked() {
            if(!nvmlReady || nvmlDevice == IntPtr.Zero)
                return false;
            try {
                int effective = 0;
                if(appliedMaxClockMHz > 0)
                    effective = appliedMaxClockMHz;
                if(thermalGuardCapMHz > 0 && (effective == 0 || thermalGuardCapMHz < effective))
                    effective = thermalGuardCapMHz;
                if(powerGuardCapMHz > 0 && (effective == 0 || powerGuardCapMHz < effective))
                    effective = powerGuardCapMHz;

                int rc = effective > 0
                    ? nvmlDeviceSetGpuLockedClocks(nvmlDevice, 210u, (uint) effective)
                    : nvmlDeviceResetGpuLockedClocks(nvmlDevice);
                return rc == 0;
            } catch {
                return false;
            }
        }

        // Called by GuiMonitor's closed-loop GPU thermal governor when enforcing targets below
        // NVIDIA's hardware PMU floor (60-74°C) or catching overshoot.
        public static bool ApplyThermalGovernorClockCap(int capMHz, bool releaseToUncapped) {
            EnsureInitialized();
            if(!nvmlReady || nvmlDevice == IntPtr.Zero)
                return false;

            lock(syncLock) {
                if(releaseToUncapped) {
                    thermalGuardCapMHz = 0;
                    return ReconcileLockedClocksLocked();
                }
                int safeCap = Math.Max(GpuOcLogic.ThermalGovernorFloorMHz, Math.Min(GpuOcLogic.ClockCapMax, capMHz));
                if(appliedMaxClockMHz > 0 && safeCap > appliedMaxClockMHz)
                    safeCap = appliedMaxClockMHz;
                thermalGuardCapMHz = (appliedMaxClockMHz > 0 && safeCap == appliedMaxClockMHz) ? 0 : safeCap;
                return ReconcileLockedClocksLocked();
            }
        }

        // Called by GuiMonitor's HybridPowerManager to coordinate combined CPU+GPU battery-drain caps.
        public static bool ApplyPowerManagerClockCap(int capMHz, bool releaseCap) {
            EnsureInitialized();
            if(!nvmlReady || nvmlDevice == IntPtr.Zero)
                return false;

            lock(syncLock) {
                if(releaseCap || capMHz <= 0) {
                    powerGuardCapMHz = 0;
                    return ReconcileLockedClocksLocked();
                }
                int safeCap = Math.Max(HybridPowerManager.GpuClockFloorMHz, Math.Min(GpuOcLogic.ClockCapMax, capMHz));
                powerGuardCapMHz = safeCap;
                return ReconcileLockedClocksLocked();
            }
        }

        public static bool ApplyMemoryLockedClock(int lockMHz, bool reset) {
            EnsureInitialized();
            if(!nvmlReady || nvmlDevice == IntPtr.Zero)
                return false;

            lock(syncLock) {
                try {
                    if(reset || lockMHz <= 0) {
                        int rcReset = nvmlDeviceResetMemoryLockedClocks(nvmlDevice);
                        appliedMemLockMHz = 0;
                        return rcReset == 0;
                    }
                    int safeLock = SmartVramGovernor.ClampMemLockMHz(lockMHz);
                    int rc = nvmlDeviceSetMemoryLockedClocks(nvmlDevice, (uint) safeLock, (uint) safeLock);
                    if(rc == 0)
                        appliedMemLockMHz = safeLock;
                    return rc == 0;
                } catch {
                    return false;
                }
            }
        }

        public static bool ResetToStock(out string message) {
            bool ok = Apply(new GpuOcSettings(0, 0, 0, 0), out message);
            ApplyMemoryLockedClock(0, true);
            return ok;
        }

        public static NvDrsState ReadDrsState() {
            EnsureInitialized();
            var state = new NvDrsState {
                Available = false,
                CudaForceP2Off = false,
                PowerManagementMode = NvDrsState.PowerModeNormal
            };
            if(!drsReady)
                return state;

            lock(syncLock) {
                IntPtr session = IntPtr.Zero;
                IntPtr buf = Marshal.AllocHGlobal(NVDRS_SETTING_V1_SIZE);
                try {
                    if(fnDrsCreateSession(out session) != 0 || session == IntPtr.Zero)
                        return state;
                    if(fnDrsLoadSettings(session) != 0)
                        return state;
                    IntPtr prof;
                    if(fnDrsGetBaseProfile(session, out prof) != 0 || prof == IntPtr.Zero)
                        return state;

                    state.Available = true;

                    uint p2Val;
                    int rcP2 = TryReadDrsDwordLocked(session, prof, buf, NvDrsState.SettingCudaForceP2State, out p2Val);
                    state.CudaForceP2Off = (rcP2 == 0 && p2Val == 0u);

                    uint pmVal;
                    int rcPm = TryReadDrsDwordLocked(session, prof, buf, NvDrsState.SettingPowerManagementMode, out pmVal);
                    state.PowerManagementMode = (rcPm == 0) ? pmVal : NvDrsState.PowerModeNormal;
                    return state;
                } catch {
                    return state;
                } finally {
                    Marshal.FreeHGlobal(buf);
                    if(session != IntPtr.Zero)
                        try { fnDrsDestroySession(session); } catch { }
                }
            }
        }

        public static bool SetCudaForceP2Off(bool off, out string message) {
            EnsureInitialized();
            if(!drsReady) {
                message = "NVAPI DRS unavailable on this system";
                return false;
            }
            if(SetDrsDwordSetting(NvDrsState.SettingCudaForceP2State, off ? 0u : 1u, out message)) {
                message = off ? "CUDA Force P2 State disabled (full VRAM P0 clocks)" : "CUDA Force P2 State restored to default (On)";
                return true;
            }
            return false;
        }

        public static bool SetPowerManagementMode(uint mode, out string message) {
            EnsureInitialized();
            if(!drsReady) {
                message = "NVAPI DRS unavailable on this system";
                return false;
            }
            if(SetDrsDwordSetting(NvDrsState.SettingPowerManagementMode, mode, out message)) {
                string label = mode == NvDrsState.PowerModeMaxPerf ? "Prefer Max Performance"
                    : (mode == NvDrsState.PowerModeAdaptive ? "Adaptive" : "Normal");
                message = "NVIDIA Power Mode set to " + label;
                return true;
            }
            return false;
        }

        private static int TryReadDrsDwordLocked(IntPtr session, IntPtr profile, IntPtr buf, uint settingId, out uint value) {
            value = 0;
            ZeroMemory(buf, NVDRS_SETTING_V1_SIZE);
            Marshal.WriteInt32(buf, 0, unchecked((int) NVDRS_SETTING_V1_VER));
            int rc = fnDrsGetSetting(session, profile, settingId, buf);
            if(rc == 0)
                value = unchecked((uint) Marshal.ReadInt32(buf, NVDRS_OFF_CURRENT_U32));
            return rc;
        }

        private static bool SetDrsDwordSetting(uint settingId, uint value, out string message) {
            lock(syncLock) {
                IntPtr session = IntPtr.Zero;
                IntPtr buf = Marshal.AllocHGlobal(NVDRS_SETTING_V1_SIZE);
                try {
                    int rc = fnDrsCreateSession(out session);
                    if(rc != 0 || session == IntPtr.Zero) {
                        message = "NVAPI DRS CreateSession failed (rc=" + rc + ")";
                        return false;
                    }
                    rc = fnDrsLoadSettings(session);
                    if(rc != 0) {
                        message = "NVAPI DRS LoadSettings failed (rc=" + rc + ")";
                        return false;
                    }
                    IntPtr prof;
                    rc = fnDrsGetBaseProfile(session, out prof);
                    if(rc != 0 || prof == IntPtr.Zero) {
                        message = "NVAPI DRS GetBaseGlobalProfile failed (rc=" + rc + ")";
                        return false;
                    }

                    ZeroMemory(buf, NVDRS_SETTING_V1_SIZE);
                    Marshal.WriteInt32(buf, 0, unchecked((int) NVDRS_SETTING_V1_VER));
                    Marshal.WriteInt32(buf, NVDRS_OFF_SETTING_ID, unchecked((int) settingId));
                    Marshal.WriteInt32(buf, NVDRS_OFF_SETTING_TYPE, 0); // NVDRS_DWORD_TYPE
                    Marshal.WriteInt32(buf, NVDRS_OFF_CURRENT_U32, unchecked((int) value));

                    rc = fnDrsSetSetting(session, prof, buf);
                    if(rc != 0) {
                        message = "NVAPI DRS SetSetting failed (rc=" + rc + ")";
                        return false;
                    }
                    rc = fnDrsSaveSettings(session);
                    if(rc != 0) {
                        message = "NVAPI DRS SaveSettings failed (rc=" + rc + ")";
                        return false;
                    }
                    message = "NVAPI DRS setting saved";
                    return true;
                } catch(Exception ex) {
                    message = "NVAPI DRS error: " + ex.Message;
                    return false;
                } finally {
                    Marshal.FreeHGlobal(buf);
                    if(session != IntPtr.Zero)
                        try { fnDrsDestroySession(session); } catch { }
                }
            }
        }

        // Crash-loop guard: writes a short-lived marker before applying startup GPU OC and clears it
        // once NVAPI accepts it. If a previous crash left the marker < 90s old, skips auto-apply.
        public static bool ApplyOnStartupSafe(GpuOcSettings settings, out string message) {
            if(GpuOcLogic.IsStock(settings)) {
                message = "Startup GPU OC is stock (skipped)";
                return true;
            }

            string markerPath = Path.Combine(Path.GetTempPath(), "omenmon_gpuoc_pending.flag");
            try {
                if(File.Exists(markerPath)) {
                    DateTime mtime = File.GetLastWriteTimeUtc(markerPath);
                    if((DateTime.UtcNow - mtime).TotalSeconds < 90) {
                        try { File.Delete(markerPath); } catch { }
                        message = "Startup GPU OC skipped (crash-guard marker detected < 90s)";
                        return false;
                    }
                }
                File.WriteAllText(markerPath, DateTime.UtcNow.ToString("O"));
            } catch { }

            try {
                return Apply(settings, out message);
            } finally {
                try { if(File.Exists(markerPath)) File.Delete(markerPath); } catch { }
            }
        }

        private static void ZeroMemory(IntPtr ptr, int size) {
            for(int i = 0; i < size; i += 8) {
                if(i + 8 <= size) Marshal.WriteInt64(ptr, i, 0);
                else {
                    for(int j = i; j < size; j++) Marshal.WriteByte(ptr, j, 0);
                }
            }
        }
#endregion

    }

}
