using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Hub GVK-Settings#914: MES puts a crew log in one random listed block and loses it when that block has no saved inventory
// (PrefabInventory.cs, TryAddItemToInventory). A container made from a conveyor at spawn has none, so the logs go in before
// the conveyors are swapped, and every block they can go in needs a saved inventory in the prefab.
// The engine side is tests/kharak/scenarios/wreck-crew-logs.txt.
namespace GVKDerelicts.Tests
{
    public class WreckCrewLogTests
    {
        const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";
        const string CrewLogs = "GVK-PlanetaryInstallation-All-Manipulation-CrewLogs";
        const string FactionLogs = "GVK-Universal-Manipulation-CrewLogs-";
        const string LogLoot = "GVK-Universal-Loot-CrewLogs";
        const string Conveyors = "GVK-Replacer-ConveyorToCargo";
        const string Seats = "GVK-Replacer-LargeCockpitToRivalAI";

        // Turret Posts and Relay Stations: none of their prefabs has a block for a log
        const string TurretPost = "GVK-PlanetaryInstallation-Small-Manipulation-TurretPost";

        // A hull piece with no crate, bed, seat or body; the wreck's log is on NWL EVE Tempest 1
        const string EmptyPiece = "NWL EVE Tempest 2";

        static readonly string Data = Path.Combine(FindRoot(), "Content", "Data");
        static readonly Dictionary<string, string> Profiles = new Dictionary<string, string>();
        static readonly List<XElement> Groups = new List<XElement>();
        static readonly Dictionary<string, string> PrefabFiles;

        static WreckCrewLogTests()
        {
            foreach (var file in Directory.GetFiles(Path.Combine(Data, "Encounters"), "*.sbc", SearchOption.AllDirectories))
            {
                var doc = XDocument.Load(file);
                foreach (var c in doc.Descendants("EntityComponent"))
                    Profiles[Subtype(c)] = (string)c.Element("Description") ?? "";
                Groups.AddRange(doc.Descendants("SpawnGroup"));
            }
            PrefabFiles = Directory.GetFiles(Path.Combine(Data, "Prefabs"), "*.sbc", SearchOption.AllDirectories)
                .GroupBy(f => Path.GetFileNameWithoutExtension(f)).ToDictionary(g => g.Key, g => g.First());
        }

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static string Subtype(XElement e)
        {
            return (string)e.Element("Id")?.Element("SubtypeId") ?? "";
        }

        static List<string> Tags(string description, string tag)
        {
            return Regex.Matches(description ?? "", @"^\s*\[" + tag + @":(.*)\]\s*$", RegexOptions.Multiline)
                .Cast<Match>().Select(m => m.Groups[1].Value.Trim()).ToList();
        }

        static List<string> Manipulations(XElement group)
        {
            return Tags((string)group.Element("Description"), "ManipulationProfiles");
        }

        /// <summary>A manipulation that turns a wreck's conveyors into crates and fills them.</summary>
        static bool IsWreck(string manipulation)
        {
            string d;
            return manipulation != TurretPost && Profiles.TryGetValue(manipulation, out d)
                && Tags(d, "BlockReplacerProfileNames").Contains(Conveyors) && Tags(d, "LootProfiles").Count > 0;
        }

        static IEnumerable<XElement> WreckGroups()
        {
            return Groups.Where(g => Manipulations(g).Any(IsWreck));
        }

        public static IEnumerable<object[]> WreckGroupNames()
        {
            return WreckGroups().Select(g => new object[] { Subtype(g) });
        }

        public static IEnumerable<object[]> WreckPrefabs()
        {
            return WreckGroups()
                .SelectMany(g => g.Element("Prefabs").Elements("Prefab").Select(p => new
                {
                    Prefab = (string)p.Attribute("SubtypeId"),
                    Logs = 1 + Manipulations(g).Count(m => m.StartsWith(FactionLogs))
                }))
                .GroupBy(p => p.Prefab).Select(p => new object[] { p.Key, p.Max(x => x.Logs) });
        }

        [Theory]
        [MemberData(nameof(WreckGroupNames))]
        public void The_crew_logs_go_in_right_before_the_wreck_manipulation(string group)
        {
            var list = Manipulations(Groups.First(g => Subtype(g) == group && Manipulations(g).Any(IsWreck)));
            int first = list.IndexOf(CrewLogs);
            int wreck = list.FindIndex(IsWreck);
            Assert.True(first >= 0 && first < wreck, group + " does not list " + CrewLogs + " before " + list[wreck]);
            Assert.All(list.Skip(first + 1).Take(wreck - first - 1), m => Assert.StartsWith(FactionLogs, m));
            Assert.DoesNotContain(list.Skip(wreck + 1), m => m == CrewLogs || m.StartsWith(FactionLogs));
        }

        [Fact]
        public void A_wreck_manipulation_neither_adds_a_log_nor_clears_the_inventories()
        {
            var wrecks = Profiles.Keys.Where(IsWreck).ToList();
            Assert.Equal(7, wrecks.Count);
            foreach (var name in wrecks)
            {
                Assert.DoesNotContain(Tags(Profiles[name], "LootProfiles"), l => l.StartsWith(LogLoot));
                Assert.Empty(Tags(Profiles[name], "ClearGridInventories"));
            }
        }

        [Fact]
        public void The_crew_log_manipulation_swaps_the_seats_and_leaves_the_conveyors()
        {
            Assert.Equal(new[] { Seats }, Tags(Profiles[CrewLogs], "BlockReplacerProfileNames"));
            Assert.Equal(new[] { LogLoot }, Tags(Profiles[CrewLogs], "LootProfiles"));
            Assert.Equal(new[] { "true" }, Tags(Profiles[CrewLogs], "ClearGridInventories"));
        }

        [Theory]
        [MemberData(nameof(WreckPrefabs))]
        public void Every_block_that_can_get_a_log_has_a_saved_inventory(string prefab, int logs)
        {
            var listed = new HashSet<string>(Tags(Profiles[LogLoot], "ContainerBlockTypes"));
            listed.ExceptWith(Tags(Profiles[Seats], "OldBlock"));
            var blocks = XDocument.Load(PrefabFiles[prefab]).Descendants("MyObjectBuilder_CubeBlock")
                .Where(b => listed.Contains(((string)b.Attribute(XName.Get("type", Xsi)) ?? "MyObjectBuilder_CubeBlock") + "/" + (string)b.Element("SubtypeName")))
                .ToList();
            int lost = blocks.Count(b => !b.Descendants("Component")
                .Any(c => (string)c.Attribute(XName.Get("type", Xsi)) == "MyObjectBuilder_Inventory" && c.Element("Items") != null));
            Assert.True(lost == 0, prefab + " has " + lost + " crates, beds or seats with no saved inventory: copy the <ComponentContainer> of one that has it");
            if (prefab != EmptyPiece)
                Assert.True(blocks.Count >= 1, prefab + " has no block for its " + logs + " crew logs");
        }
    }
}
