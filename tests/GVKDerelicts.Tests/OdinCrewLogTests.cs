using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Hub GVK-Settings#914: MES puts the crew log in one random listed block and loses it when that block has no saved inventory
// (PrefabInventory.cs, TryAddItemToInventory). Small containers made from conveyors at spawn have none, so NWL Odin Mid runs
// copies of the shared profiles that leave them out. The engine side is tests/kharak/scenarios/lived-in-loot.txt.
namespace GVKDerelicts.Tests
{
    public class OdinCrewLogTests
    {
        const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";
        const string Prefab = "NWL Odin Mid";
        const string Shared = "GVK-PlanetaryInstallation-Large-Manipulation-NoReducedArmor";
        const string SharedLog = "GVK-Universal-Loot-CrewLogs";
        const string OdinLog = SharedLog + "-NoSmallContainers";
        const string SmallContainer = "[ContainerBlockTypes:MyObjectBuilder_CargoContainer/LargeBlockSmallContainer]";
        const string Manipulations = "PlanetaryInstallation/GVK-PlanetaryInstallation-All-Manipulation.sbc";
        const string Loot = "GVK-Universal-Loot.sbc";

        static readonly string Data = Path.Combine(FindRoot(), "Content", "Data");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static List<string> Tags(string file, string subtype)
        {
            string text = XDocument.Load(Path.Combine(Data, "Encounters", file)).Descendants("EntityComponent")
                .Single(c => c.Element("Id").Element("SubtypeId").Value == subtype).Element("Description").Value;
            return text.Split('\n').Select(l => l.Trim()).Where(l => l != "" && !l.StartsWith("[//")).ToList();
        }

        [Fact]
        public void The_Odin_manipulation_differs_only_in_its_crew_log_profile()
        {
            var expected = Tags(Manipulations, Shared)
                .Select(t => t == "[ManipulationRestrictedPrefabNames:" + Prefab + "]" ? "[ManipulationAllowedPrefabNames:" + Prefab + "]" : t)
                .Select(t => t == "[LootProfiles:" + SharedLog + "]" ? "[LootProfiles:" + OdinLog + "]" : t);
            Assert.Equal(expected, Tags(Manipulations, Shared + "-OdinMid"));
            Assert.Contains("[ManipulationAllowedPrefabNames:" + Prefab + "]", Tags(Manipulations, Shared + "-OdinMid"));
        }

        [Fact]
        public void The_Odin_crew_log_profile_only_leaves_out_the_small_container()
        {
            Assert.Contains(SmallContainer, Tags(Loot, SharedLog));
            Assert.Equal(Tags(Loot, SharedLog).Where(t => t != SmallContainer), Tags(Loot, OdinLog));
        }

        [Fact]
        public void Every_block_that_can_get_the_log_has_a_saved_inventory()
        {
            var listed = new HashSet<string>(Tags(Loot, OdinLog)
                .Select(t => Regex.Match(t, @"^\[ContainerBlockTypes:([^\]]+)\]$")).Where(m => m.Success).Select(m => m.Groups[1].Value));
            var blocks = XDocument.Load(Path.Combine(Data, "Prefabs", Prefab + ".sbc")).Descendants("MyObjectBuilder_CubeBlock")
                .Where(b => listed.Contains((string)b.Attribute(XName.Get("type", Xsi)) + "/" + (string)b.Element("SubtypeName")))
                .ToList();
            Assert.NotEmpty(blocks);
            Assert.All(blocks, b => Assert.Contains(b.Descendants("Component"),
                c => (string)c.Attribute(XName.Get("type", Xsi)) == "MyObjectBuilder_Inventory"));
        }
    }
}
