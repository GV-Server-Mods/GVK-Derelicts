using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Hub GVK-Settings#915: the random wreck damage broke batteries and reactors, and a wreck without power runs no MES behavior: no
// trigger, no despawn timer. The engine side is tests/kharak/scenarios/wreck-power.txt.
namespace GVKDerelicts.Tests
{
    public class WreckPowerDamageTests
    {
        // The highest health at which a block of the type still doesn't work (CriticalComponent): SmallBlockSmallBatteryBlock, LargeBlockLargeGenerator
        static readonly Dictionary<string, int> StopsWorkingAt = new Dictionary<string, int>
        {
            { "MyObjectBuilder_BatteryBlock", 59 },
            { "MyObjectBuilder_Reactor", 86 },
        };

        static readonly string Data = Path.Combine(FindRoot(), "Content", "Data", "Encounters");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static List<string> Profiles(string header)
        {
            return Directory.GetFiles(Data, "*.sbc", SearchOption.AllDirectories).SelectMany(f => XDocument.Load(f).Descendants("EntityComponent"))
                .Select(c => (string)c.Element("Description")).Where(d => d != null && d.Contains(header)).ToList();
        }

        [Theory]
        [InlineData("MyObjectBuilder_BatteryBlock")]
        [InlineData("MyObjectBuilder_Reactor")]
        public void Random_damage_leaves_the_power_block_working(string type)
        {
            var profiles = Profiles("[MES Dereliction]").Where(d => d.Contains("[Blocks:" + type + "/")).ToList();
            Assert.NotEmpty(profiles);
            foreach (var d in profiles)
            {
                int least = int.Parse(Regex.Match(d, @"\[MinIntegrityPercentage:(\d+)\]").Groups[1].Value);
                Assert.True(least > StopsWorkingAt[type], type + " is damaged down to " + least + " %, and stops working at " + StopsWorkingAt[type] + " %");
            }
        }

        [Fact]
        public void Every_grid_with_random_damage_has_its_power_blocks_damaged_too()
        {
            var damaged = Profiles("[MES Manipulation]").Where(d => d.Contains("[DerelictionProfiles:GVK-Universal-Dereliction-NonArmor-DamageOnly]")).ToList();
            Assert.NotEmpty(damaged);
            foreach (var d in damaged)
            {
                Assert.Contains("[DerelictionProfiles:GVK-Universal-Dereliction-Batteries-DamageOnly]", d);
                Assert.Contains("[DerelictionProfiles:GVK-Universal-Dereliction-Reactors-DamageOnly]", d);
            }
        }
    }
}
