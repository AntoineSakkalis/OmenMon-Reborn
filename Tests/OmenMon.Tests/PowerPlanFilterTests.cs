  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Collections.Generic;
using OmenMon.Library;

namespace OmenMon.Tests {

    public class PowerPlanFilterTests {

        private static readonly Guid ActiveKryptex = Guid.NewGuid();

        private static List<PowerPlanEntry> BuildClutteredPlans() {
            return new List<PowerPlanEntry> {
                new PowerPlanEntry(ActiveKryptex, "Kryptex Min-CPU", true),
                new PowerPlanEntry(ControlProtocol.GuidBalanced, "Balanced", false),
                new PowerPlanEntry(Guid.NewGuid(), "Balanced", false),
                new PowerPlanEntry(ControlProtocol.GuidHighPerformance, "High performance", false),
                new PowerPlanEntry(Guid.NewGuid(), "High performance", false),
                new PowerPlanEntry(ControlProtocol.GuidPowerSaver, "Power saver", false),
                new PowerPlanEntry(Guid.NewGuid(), "Driver Booster Power Plan", false),
                new PowerPlanEntry(Guid.NewGuid(), "ChrisTitus - Ultimate Power Plan", false),
                new PowerPlanEntry(Guid.NewGuid(), "Ultimate Performance", false),
                new PowerPlanEntry(Guid.NewGuid(), "Ultimate Performance", false),
                new PowerPlanEntry(Guid.NewGuid(), "Ultimate Performance", false),
            };
        }

        [Fact]
        public void FilterCuratedPowerPlans_ReturnsOnlyTheFourCoreUsefulPlans() {
            var curated = ControlProtocol.FilterCuratedPowerPlans(BuildClutteredPlans(), ActiveKryptex);

            Assert.Equal(4, curated.Count);
            Assert.Equal("Kryptex Min-CPU", curated[0].Name);
            Assert.Equal("High performance", curated[1].Name);
            Assert.Equal("Balanced", curated[2].Name);
            Assert.Equal("Power saver", curated[3].Name);
            Assert.True(curated[0].IsActive);
            Assert.Equal(ControlProtocol.GuidBalanced, curated[2].Guid);
        }

        [Fact]
        public void FindDuplicatePowerPlans_NeverDeletesActiveOrCorePlans() {
            var raw = BuildClutteredPlans();
            var dupes = ControlProtocol.FindDuplicatePowerPlans(raw, ActiveKryptex);

            // Active Kryptex + 1 Balanced + 1 High perf + 1 Power saver = 4 kept; remaining 7 are safe clutter/dupes
            Assert.Equal(7, dupes.Count);
            Assert.DoesNotContain(dupes, d => d.Guid == ActiveKryptex);
            Assert.DoesNotContain(dupes, d => d.Guid == ControlProtocol.GuidBalanced);
            Assert.DoesNotContain(dupes, d => d.Guid == ControlProtocol.GuidHighPerformance);
            Assert.DoesNotContain(dupes, d => d.Guid == ControlProtocol.GuidPowerSaver);
        }

        [Fact]
        public void FindPowerPlanForFanProgram_ResolvesUnambiguousMatchesOnly() {
            var profiles = new List<SystemProfileData> {
                new SystemProfileData { Name = "Max Gaming", FanProgram = "Power", PowerPlan = "High performance" },
                new SystemProfileData { Name = "Mining - Max Fans", FanProgram = "Power", PowerPlan = "Kryptex Min-CPU" },
                new SystemProfileData { Name = "Mining - Quiet", FanProgram = "MiningHi", PowerPlan = "Kryptex Min-CPU" },
                new SystemProfileData { Name = "Eco / Battery", FanProgram = "Silent", PowerPlan = "Power saver" }
            };

            Assert.Equal("Kryptex Min-CPU", ControlProtocol.FindPowerPlanForFanProgram(profiles, "MiningHi"));
            Assert.Equal("Power saver", ControlProtocol.FindPowerPlanForFanProgram(profiles, "Silent"));
            // "Power" is used for both Gaming & Mining with different plans -> leave plan choice explicit
            Assert.Equal("", ControlProtocol.FindPowerPlanForFanProgram(profiles, "Power"));
        }

        [Fact]
        public void ResolveFanProgramPowerPlan_ExplicitOverridesAmbiguityAndFallsBackCleanly() {
            var profiles = new List<SystemProfileData> {
                new SystemProfileData { Name = "Max Gaming", FanProgram = "Power", PowerPlan = "High performance" },
                new SystemProfileData { Name = "Mining - Max Fans", FanProgram = "Power", PowerPlan = "Kryptex Min-CPU" },
                new SystemProfileData { Name = "Mining - Quiet", FanProgram = "MiningHi", PowerPlan = "Kryptex Min-CPU" }
            };

            // Explicit <PowerPlan> on the fan curve wins even when profiles disagree ("Power")
            Assert.Equal("High performance", ControlProtocol.ResolveFanProgramPowerPlan("High performance", profiles, "Power"));
            Assert.Equal("Kryptex Min-CPU", ControlProtocol.ResolveFanProgramPowerPlan("  Kryptex Min-CPU  ", profiles, "CustomCurve"));

            // Empty explicit link falls back to unambiguous SystemProfile match
            Assert.Equal("Kryptex Min-CPU", ControlProtocol.ResolveFanProgramPowerPlan("", profiles, "MiningHi"));
            Assert.Equal("", ControlProtocol.ResolveFanProgramPowerPlan("", profiles, "Power"));
        }

    }

}
