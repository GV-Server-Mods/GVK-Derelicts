using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Runbook D1 (hub GVK-Settings#649, #837): the Small and Medium vanilla wreck spawn groups. These tests read the SBC and
// prefab files, so they run without the game. They leave out what tools/Test-Docs.ps1 and the se-dev-mes audits already
// check (that every profile a group names exists: audit_mes_references.ps1). What MES does with a group at spawn time, and
// the spawned prefab itself, are in tests/live/scenarios/wreck-prefabs.txt.
namespace GVKDerelicts.Tests
{
    public class WreckSpawnGroupTests
    {
        const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";

        // The expected size of each file: its group count, the beacon text, the prefab name prefix.
        static readonly Dictionary<string, WreckFile> Files = new Dictionary<string, WreckFile>
        {
            { "Small", new WreckFile { Count = 23, BeaconText = "Small Signal", PrefabPrefix = "NWS " } },
            { "Medium", new WreckFile { Count = 20, BeaconText = "Medium Signal", PrefabPrefix = "NWM " } },
        };

        class WreckFile
        {
            public int Count;
            public string BeaconText;
            public string PrefabPrefix;
        }

        class Group
        {
            public string Size, Id, Prefab, BeaconText, Behaviour, Description;
            public override string ToString() { return Size + " " + Prefab; }
        }

        static readonly string Root = FindRoot();

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static List<Group> Load(string size)
        {
            string file = Path.Combine(Root, "Content", "Data", "Encounters", "PlanetaryInstallation",
                "GVK-PlanetaryInstallation-" + size + "-SpawnGroup-Vanilla.sbc");
            var groups = new List<Group>();
            foreach (var g in XDocument.Load(file).Descendants("SpawnGroup"))
            {
                var prefabs = g.Element("Prefabs").Elements("Prefab").ToList();
                if (prefabs.Count != 1)
                    throw new InvalidOperationException(g.Element("Id").Element("SubtypeId").Value + " has " + prefabs.Count + " prefabs, a wreck group has one");
                groups.Add(new Group
                {
                    Size = size,
                    Id = g.Element("Id").Element("SubtypeId").Value,
                    Prefab = (string)prefabs[0].Attribute("SubtypeId"),
                    BeaconText = (string)prefabs[0].Element("BeaconText"),
                    Behaviour = (string)prefabs[0].Element("Behaviour"),
                    Description = g.Element("Description").Value,
                });
            }
            return groups;
        }

        public static IEnumerable<object[]> AllGroups()
        {
            foreach (var size in Files.Keys)
                foreach (var g in Load(size))
                    yield return new object[] { size, g.Prefab };
        }

        static Group Find(string size, string prefab)
        {
            return Load(size).Single(g => g.Prefab == prefab);
        }

        static IEnumerable<string> Tags(string description, string tag)
        {
            return Regex.Matches(description, @"\[" + tag + @":([^\]]+)\]").Cast<Match>().Select(m => m.Groups[1].Value.Trim());
        }

        [Theory]
        [InlineData("Small")]
        [InlineData("Medium")]
        public void The_file_has_the_groups_the_runbook_counts(string size)
        {
            Assert.Equal(Files[size].Count, Load(size).Count);
        }

        [Theory]
        [MemberData(nameof(AllGroups))]
        public void The_group_id_has_the_files_size(string size, string prefab)
        {
            var g = Find(size, prefab);
            // Not "...-<size>-<prefab>": GVK-PlanetaryInstallation-SpawnGroup-Medium-BlueAmbassadorExplorer is the one group named otherwise.
            Assert.StartsWith("GVK-PlanetaryInstallation-SpawnGroup-" + size + "-", g.Id);
        }

        [Theory]
        [MemberData(nameof(AllGroups))]
        public void The_beacon_text_is_the_files_signal(string size, string prefab)
        {
            Assert.Equal(Files[size].BeaconText, Find(size, prefab).BeaconText);
        }

        [Theory]
        [MemberData(nameof(AllGroups))]
        public void The_behavior_spawn_conditions_and_manipulation_are_the_files_size(string size, string prefab)
        {
            var g = Find(size, prefab);
            string head = "GVK-PlanetaryInstallation-" + size + "-";
            Assert.Equal(head + "Behavior", g.Behaviour);
            var conditions = Tags(g.Description, "SpawnConditionsProfiles").ToList();
            Assert.NotEmpty(conditions);
            Assert.All(conditions, c => Assert.StartsWith(head + "SpawnCondition-", c));
            var manipulation = Tags(g.Description, "ManipulationProfiles").ToList();
            Assert.Contains(head + "Manipulation", manipulation);
        }

        // Wreck prefab checklist (Docs/design/wreck-prefabs.md, note 39): a beacon, and a block MES can attach the behavior
        // to: a Remote Control (a wreck gets RivalAIRemoteControlLarge), a flight AI block, or one of the two cockpits that
        // GVK-Replacer-LargeCockpitToRivalAI swaps for one.
        [Theory]
        [MemberData(nameof(AllGroups))]
        public void The_prefab_exists_with_a_beacon_and_a_block_for_the_behavior(string size, string prefab)
        {
            Assert.StartsWith(Files[size].PrefabPrefix, prefab);
            string file = Path.Combine(Root, "Content", "Data", "Prefabs", prefab + ".sbc");
            Assert.True(File.Exists(file), "no prefab file " + file);

            var blocks = XDocument.Load(file).Descendants("MyObjectBuilder_CubeBlock")
                .Select(b => new { Type = (string)b.Attribute(XName.Get("type", Xsi)), Subtype = (string)b.Element("SubtypeName") })
                .ToList();

            Assert.Contains(blocks, b => b.Type == "MyObjectBuilder_Beacon");
            Assert.Contains(blocks, b =>
                b.Type == "MyObjectBuilder_RemoteControl"
                || b.Type == "MyObjectBuilder_FlightMovementBlock"
                || (b.Type == "MyObjectBuilder_Cockpit" && (b.Subtype == "LargeBlockCockpitSeat" || b.Subtype == "LargeBlockCockpitIndustrial")));
        }
    }
}
