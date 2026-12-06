using OmenMon.Hardware.Gpu;
using OmenMon.Library;
using Xunit;

namespace OmenMon.Tests {

    public class AdvancedTuningTests {

        [Fact]
        public void BiosCpuPowerLimits_ClampAndPreset_RespectsBounds() {
            var raw = new BiosCpuPowerLimits(5, 999, 50, 300).Clamp();
            Assert.Equal(BiosCpuPowerLimits.Pl1Min, raw.Pl1);
            Assert.Equal(BiosCpuPowerLimits.Pl2Max, raw.Pl2);
            Assert.Equal(BiosCpuPowerLimits.Pl4Min, raw.Pl4);
            Assert.Equal(BiosCpuPowerLimits.PlGpuMax, raw.PlWithGpu);
            Assert.Equal(254, BiosCpuPowerLimits.Pl1Max);

            var zero = new BiosCpuPowerLimits(0, 0, -5, 0).Clamp();
            Assert.False(zero.HasAny);
            Assert.Equal(0, zero.Pl4);

            var max = BiosCpuPowerLimits.MaxPerformancePreset();
            Assert.Equal(200, max.Pl1);
            Assert.Equal(254, max.Pl2);
            Assert.Equal(254, max.Pl4);
            Assert.Equal(254, max.PlWithGpu);
        }

        [Fact]
        public void BiosCpuPowerLimits_ToBiosCpuPowerData_PreservesLegacyPl1MirrorOrExplicitSplit() {
            var legacyOnly = new BiosCpuPowerLimits(120).ToBiosCpuPowerData();
            Assert.Equal(120, legacyOnly.Limit1);
            Assert.Equal(120, legacyOnly.Limit2);
            Assert.Equal(0xFF, legacyOnly.Limit4);
            Assert.Equal(0xFF, legacyOnly.LimitWithGpu);

            var split = new BiosCpuPowerLimits(150, 200, 254, 150).ToBiosCpuPowerData();
            Assert.Equal(150, split.Limit1);
            Assert.Equal(200, split.Limit2);
            Assert.Equal(254, split.Limit4);
            Assert.Equal(150, split.LimitWithGpu);
        }

        [Fact]
        public void PowerPlanTuningValues_PresetsAndClamp_WorkCorrectly() {
            var gaming = PowerPlanTuningValues.GamingPreset();
            Assert.Equal(100, gaming.CoreParkingMinPct);
            Assert.Equal(0, gaming.EppPct);
            Assert.Equal(2, gaming.HeteroPolicy);
            Assert.Equal(2, gaming.BoostMode);
            Assert.Equal(0, gaming.PcieAspm);

            var eco = PowerPlanTuningValues.EcoPreset();
            Assert.Equal(10, eco.CoreParkingMinPct);
            Assert.Equal(80, eco.EppPct);
            Assert.Equal(2, eco.PcieAspm);

            var clamped = new PowerPlanTuningValues {
                CoreParkingMinPct = 150,
                EppPct = -2,
                HeteroPolicy = 9,
                BoostMode = 10,
                PcieAspm = 7
            }.Clamp();
            Assert.Equal(100, clamped.CoreParkingMinPct);
            Assert.Equal(-1, clamped.EppPct);
            Assert.Equal(5, clamped.HeteroPolicy);
            Assert.Equal(6, clamped.BoostMode);
            Assert.Equal(2, clamped.PcieAspm);
        }

        [Fact]
        public void ThrottleStopIniAuditor_FlagsCommonBottlenecksAndCleanIni() {
            string dirtyIni = @"
[ThrottleStop]
Profile=0
ProfileName1=Performance
SSTEPP=1
EnPerfPref0=128
SyncMMIO=0
TVBoost=0xF
RingDownBin=0xF
UnlockVoltage00=0
PROCHOT_Offset=0x103
";
            var dirty = ThrottleStopIniAuditor.Analyze(dirtyIni);
            Assert.True(dirty.Found);
            Assert.Equal(0, dirty.ActiveProfileIndex);
            Assert.Equal("Performance", dirty.ActiveProfileName);
            Assert.True(dirty.Findings.Count >= 5);
            Assert.Contains(dirty.Findings, f => f.Contains("SyncMMIO=0"));
            Assert.Contains(dirty.Findings, f => f.Contains("EPP=128"));
            Assert.Contains(dirty.Findings, f => f.Contains("TVBoost"));
            Assert.Contains(dirty.Findings, f => f.Contains("PROCHOT"));

            string cleanIni = @"
[ThrottleStop]
Profile=1
ProfileName2=Game
SSTEPP=1
EnPerfPref1=0
SyncMMIO=1
TVBoost=0
RingDownBin=0
UnlockVoltage01=1
PROCHOT_Offset=0x100
";
            var clean = ThrottleStopIniAuditor.Analyze(cleanIni);
            Assert.True(clean.Found);
            Assert.Equal(1, clean.ActiveProfileIndex);
            Assert.Equal("Game", clean.ActiveProfileName);
            Assert.Empty(clean.Findings);

            // Real ThrottleStop 9.7 per-profile format (IccMaxNew00=0x683 => 160.75A, VMaxStress=0xF, RingDownBin=0xE on Profile 0)
            string ts97Ini = @"
[ThrottleStop]
Profile=0
ProfileName1=Performance
IccMaxNew00=0x00000683
SyncMMIO=0x1
LockPowerLimits=0
VMaxStress=0xF
RingDownBin=0xE
TVBoost=0
UnlockVoltage00=1
PROCHOT_Offset0=0x0
PROCHOT_Offset1=0x3
";
            var ts97 = ThrottleStopIniAuditor.Analyze(ts97Ini);
            Assert.Contains(ts97.Findings, f => f.Contains("160.8A"));
            Assert.Contains(ts97.Findings, f => f.Contains("VMaxStress"));
            Assert.DoesNotContain(ts97.Findings, f => f.Contains("RingDownBin")); // 0xE has bit 0 unset!
            Assert.DoesNotContain(ts97.Findings, f => f.Contains("PROCHOT"));     // Profile 0 has 0x0!
        }

        [Fact]
        public void ControlProtocol_ParsesNewAdvancedCommands() {
            var cpuCmd = ControlProtocol.ParseCommand("{\"cmd\":\"cpu_power\",\"pl1\":150,\"pl2\":200,\"pl4\":254,\"pl_gpu\":150}");
            Assert.Equal("cpu_power", cpuCmd.Cmd);
            Assert.Equal(150, cpuCmd.Pl1);
            Assert.Equal(200, cpuCmd.Pl2);
            Assert.Equal(254, cpuCmd.Pl4);
            Assert.Equal(150, cpuCmd.PlWithGpu);

            var drsCmd = ControlProtocol.ParseCommand("{\"cmd\":\"nv_drs\",\"cuda_p2_off\":true,\"nv_power_mode\":1}");
            Assert.Equal("nv_drs", drsCmd.Cmd);
            Assert.True(drsCmd.CudaP2Off);
            Assert.Equal(1, drsCmd.NvPowerMode);

            var tCmd = ControlProtocol.ParseCommand("{\"cmd\":\"timer_res\",\"enabled\":true}");
            Assert.Equal("timer_res", tCmd.Cmd);
            Assert.True(tCmd.Enabled);

            var pCmd = ControlProtocol.ParseCommand("{\"cmd\":\"power_tweaks\",\"preset\":\"gaming\"}");
            Assert.Equal("power_tweaks", pCmd.Cmd);
            Assert.Equal("gaming", pCmd.Preset);
        }

        [Fact]
        public void BiosCpuPowerLimits_WithPl1Override_PreservesHigherPl2AndSharedLimits() {
            var baseSplit = new BiosCpuPowerLimits(150, 200, 254, 150);
            var lowerPl1 = baseSplit.WithPl1Override(90);
            Assert.Equal(90, lowerPl1.Pl1);
            Assert.Equal(200, lowerPl1.Pl2);
            Assert.Equal(254, lowerPl1.Pl4);
            Assert.Equal(150, lowerPl1.PlWithGpu);

            var lowPl2 = new BiosCpuPowerLimits(65, 90, 215, 120);
            var bumped = lowPl2.WithPl1Override(120);
            Assert.Equal(120, bumped.Pl1);
            Assert.Equal(120, bumped.Pl2);
            Assert.Equal(215, bumped.Pl4);
            Assert.Equal(120, bumped.PlWithGpu);
        }

        [Fact]
        public void GpuOcLogic_Clamp_PreservesFourFieldPerModeSavePayload() {
            var input = new GpuOcSettings(252, 347, 2550, 78);
            var clamped = GpuOcLogic.Clamp(input);
            Assert.Equal(252, clamped.CoreOffsetMHz);
            Assert.Equal(347, clamped.MemOffsetMHz);
            Assert.Equal(2550, clamped.MaxClockMHz);
            Assert.Equal(78, clamped.MaxTempC);
        }

        [Fact]
        public void PowerPlanTuningValues_BoostClampAndFormatSummary_HandlesExtendedModes() {
            for(int b = 0; b <= 6; b++) {
                var v = new PowerPlanTuningValues {
                    CoreParkingMinPct = 0,
                    EppPct = 50,
                    HeteroPolicy = 5,
                    BoostMode = b,
                    PcieAspm = 0
                }.Clamp();
                Assert.Equal(b, v.BoostMode);
            }
            Assert.Equal(6, new PowerPlanTuningValues { BoostMode = 9 }.Clamp().BoostMode);

            var minCpu = new PowerPlanTuningValues {
                CoreParkingMinPct = 0,
                EppPct = 100,
                HeteroPolicy = 5,
                BoostMode = 0,
                PcieAspm = 0
            };
            Assert.Equal("MinCores 0% • EPP 100% • Boost Off • AutoPE • ASPM Off", minCpu.FormatSummary());

            var balanced = new PowerPlanTuningValues {
                CoreParkingMinPct = 0,
                EppPct = 45,
                HeteroPolicy = 5,
                BoostMode = 2,
                PcieAspm = 2
            };
            Assert.Equal("MinCores 0% • EPP 45% • Boost Agg • AutoPE • ASPM Max", balanced.FormatSummary());

            var unset = PowerPlanTuningValues.Unset();
            Assert.Equal("MinCores Unk • EPP Unk • Boost Unk", unset.FormatSummary());
        }
    }
}
