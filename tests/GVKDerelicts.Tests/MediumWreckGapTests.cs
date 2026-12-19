using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#802 (GVK_Derelicts 97a3c1b): Coalition Medium wrecks and the Recovery Mission register
// [RemoteControlCode:GVK-MediumDerelict] so MES enforces the 15 km Medium wreck gap around them.
namespace GVKDerelicts.Tests
{
    public class MediumWreckGapTests
    {
        static readonly string Installations = Path.Combine(FindRoot(), "Content", "Data", "Encounters", "PlanetaryInstallation");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Theory]
        [InlineData("GVK-PlanetaryInstallation-Medium-Behavior-CoalitionWreck.sbc", "GVK-PlanetaryInstallation-Medium-Behavior-COALITIONWreck")]
        [InlineData("GVK-PlanetaryInstallation-Medium-Behavior-RecoveryMission.sbc", "GVK-PlanetaryInstallation-Medium-Behavior-RecoveryMission")]
        public void Medium_behavior_registers_medium_derelict_remote_code(string file, string behaviorId)
        {
            string path = Path.Combine(Installations, file);
            Assert.True(File.Exists(path), "missing behavior file " + path);

            var component = XDocument.Load(path).Descendants("EntityComponent")
                .SingleOrDefault(c => (string)c.Element("Id")?.Element("SubtypeId") == behaviorId);
            Assert.True(component != null, "missing behavior " + behaviorId);

            string desc = (string)component.Element("Description") ?? string.Empty;
            Assert.Contains("[RemoteControlCode:GVK-MediumDerelict]", desc);
        }
    }
}
