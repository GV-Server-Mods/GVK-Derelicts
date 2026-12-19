using System;
using System.IO;
using Xunit;

// Hub GVK-Settings#787 (GVK_Derelicts aaa74b8): Coalition traders and transports no longer carry MES triggers
// that try to re-enable NPC Weapon blocks outside Z0/Z1; the GVK_Settings zone scripts re-arm them past 20.5 km.
namespace GVKDerelicts.Tests
{
    public class CoalitionWeaponReenableTests
    {
        static readonly string CargoShip = Path.Combine(FindRoot(), "Content", "Data", "Encounters", "PlanetaryCargoShip");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Theory]
        [InlineData("Air Transports", "GVK-PlanetaryCargoShip-Air-Behavior-CoalitionTransportE.sbc")]
        [InlineData("Land Transports", "GVK-PlanetaryCargoShip-Land-Behavior-CoalitionTransportA.sbc")]
        [InlineData("Land Transports", "GVK-PlanetaryCargoShip-Land-Behavior-CoalitionTraderA.sbc")]
        [InlineData("Land Transports", "GVK-PlanetaryCargoShip-Land-Behavior-CoalitionTraderB.sbc")]
        public void Coalition_transport_or_trader_has_no_mes_weapon_reenable(string folder, string file)
        {
            string path = Path.Combine(CargoShip, folder, file);
            Assert.True(File.Exists(path), "missing behavior file " + path);
            string text = File.ReadAllText(path);

            Assert.DoesNotContain("[EnableBlockNames:NPC Weapon]", text);
            Assert.DoesNotContain("TraderOutsideZone0", text);
        }
    }
}
