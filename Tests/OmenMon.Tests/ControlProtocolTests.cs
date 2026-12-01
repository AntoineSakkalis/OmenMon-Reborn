  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// System Profiles & Control Pipe protocol tests © 2026 AntoineSakkalis

using System;
using System.Collections.Generic;
using OmenMon.Library;

namespace OmenMon.Tests {

    public class ControlProtocolTests {

        [Fact]
        public void DeduplicatePowerPlans_RemovesDuplicatesAndPutsActiveFirst() {
            var activeGuid = new Guid("e77dc249-dad5-45de-860a-3d1104b99e75");
            var dupHigh1   = new Guid("20efe98e-9b64-439f-889b-925ba052950b");
            var dupHigh2   = new Guid("4c77cb19-ef4a-46bc-b2ef-8b2980b2ff0a");

            var raw = new List<PowerPlanEntry> {
                new PowerPlanEntry(dupHigh1, "High performance", false),
                new PowerPlanEntry(dupHigh2, "High performance", false),
                new PowerPlanEntry(ControlProtocol.GuidHighPerformance, "High performance", false),
                new PowerPlanEntry(activeGuid, "Kryptex Min-CPU", true),
                new PowerPlanEntry(Guid.NewGuid(), "Balanced", false),
                new PowerPlanEntry(ControlProtocol.GuidBalanced, "Balanced", false)
            };

            var deduped = ControlProtocol.DeduplicatePowerPlans(raw, activeGuid);

            Assert.Equal(3, deduped.Count);
            Assert.Equal("Kryptex Min-CPU", deduped[0].Name);
            Assert.True(deduped[0].IsActive);
            Assert.Equal(ControlProtocol.GuidBalanced, deduped[1].Guid);
            Assert.Equal(ControlProtocol.GuidHighPerformance, deduped[2].Guid);
        }

        [Fact]
        public void TryResolvePowerPlan_MatchesGuidNameAndCanonicalAlias() {
            var customHighGuid = new Guid("20efe98e-9b64-439f-889b-925ba052950b");
            var saverGuid      = new Guid("162e1a7b-6914-4ca1-b348-634f73e08a53");
            var minCpuGuid     = new Guid("e77dc249-dad5-45de-860a-3d1104b99e75");

            var plans = new List<PowerPlanEntry> {
                new PowerPlanEntry(saverGuid, "Power saver", false),
                new PowerPlanEntry(customHighGuid, "High performance", false),
                new PowerPlanEntry(minCpuGuid, "Kryptex Min-CPU", true)
            };

            // Exact GUID match
            Assert.True(ControlProtocol.TryResolvePowerPlan(plans, minCpuGuid.ToString(), out var m1));
            Assert.Equal(minCpuGuid, m1.Guid);

            // Case-insensitive friendly name match
            Assert.True(ControlProtocol.TryResolvePowerPlan(plans, "high performance", out var m2));
            Assert.Equal(customHighGuid, m2.Guid);

            // Canonical Windows High Performance GUID falls back to host's "High performance" scheme
            Assert.True(ControlProtocol.TryResolvePowerPlan(plans, ControlProtocol.GuidHighPerformance.ToString(), out var m3));
            Assert.Equal(customHighGuid, m3.Guid);

            Assert.False(ControlProtocol.TryResolvePowerPlan(plans, "DoesNotExist", out _));
        }

        [Fact]
        public void FindProfile_MatchesExactNormalizedAndSchedulerAliases() {
            var profiles = new List<SystemProfileData> {
                new SystemProfileData { Name = "Max Gaming" },
                new SystemProfileData { Name = "Mining - Max Fans" },
                new SystemProfileData { Name = "Mining - Quiet" },
                new SystemProfileData { Name = "Eco / Battery" }
            };

            Assert.Equal("Max Gaming", ControlProtocol.FindProfile(profiles, "Max Gaming")?.Name);
            Assert.Equal("Max Gaming", ControlProtocol.FindProfile(profiles, "MaxGaming")?.Name);
            Assert.Equal("Mining - Max Fans", ControlProtocol.FindProfile(profiles, "DaytimeMaxCool")?.Name);
            Assert.Equal("Mining - Max Fans", ControlProtocol.FindProfile(profiles, "MiningMaxFans")?.Name);
            Assert.Equal("Mining - Quiet", ControlProtocol.FindProfile(profiles, "EveningMiningHi")?.Name);
            Assert.Equal("Mining - Quiet", ControlProtocol.FindProfile(profiles, "MiningHiMinCpu")?.Name);
            Assert.Null(ControlProtocol.FindProfile(profiles, "Unknown"));
        }

        [Fact]
        public void ParseCommand_HandlesAllCommandShapes() {
            var c1 = ControlProtocol.ParseCommand("{\"cmd\":\"profile\",\"name\":\"Max Gaming\"}");
            Assert.Equal("profile", c1.Cmd);
            Assert.Equal("Max Gaming", c1.Name);

            var c2 = ControlProtocol.ParseCommand("{\"cmd\":\"cpu_pl\",\"pl1\":150}");
            Assert.Equal("cpu_pl", c2.Cmd);
            Assert.Equal(150, c2.Pl1);

            var c3 = ControlProtocol.ParseCommand("{\"cmd\":\"nvpwr\",\"watts\":\"stock\"}");
            Assert.Equal("nvpwr", c3.Cmd);
            Assert.Equal(-1, c3.Watts);

            var c4 = ControlProtocol.ParseCommand("{\"cmd\":\"caffeine\",\"enabled\":true}");
            Assert.Equal("caffeine", c4.Cmd);
            Assert.True(c4.Enabled);

            var c5 = ControlProtocol.ParseCommand("not-json");
            Assert.Equal("", c5.Cmd);
        }

        [Fact]
        public void FormatOkAndError_ProduceValidSingleLineJson() {
            string ok = ControlProtocol.FormatOk("Profile \"A\\B\" active", new Dictionary<string, object> {
                ["watts"] = 225,
                ["caffeine"] = true,
                ["profiles"] = new List<string> { "Max Gaming", "Mining - Quiet" }
            });

            Assert.EndsWith("\n", ok);
            Assert.Contains("\"ok\":true", ok);
            Assert.Contains("\"message\":\"Profile \\\"A\\\\B\\\" active\"", ok);
            Assert.Contains("\"watts\":225", ok);
            Assert.Contains("\"caffeine\":true", ok);
            Assert.Contains("\"profiles\":[\"Max Gaming\",\"Mining - Quiet\"]", ok);

            string err = ControlProtocol.FormatError("Bad \"input\"");
            Assert.EndsWith("\n", err);
            Assert.Contains("\"ok\":false", err);
            Assert.Contains("\"error\":\"Bad \\\"input\\\"\"", err);
        }

    }

}
