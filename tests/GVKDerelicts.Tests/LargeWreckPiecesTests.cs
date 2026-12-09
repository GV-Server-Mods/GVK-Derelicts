using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Hub GVK-Settings#727: a Large wreck of several prefabs. A despawn removes only the grid whose behavior runs it, so every
// piece needs a behavior and a block MES can attach it to. The engine side (every piece goes in a KOTH zone and in Zone 0) is
// tests/kharak/scenarios/wreck-pieces-despawn.txt.
namespace GVKDerelicts.Tests
{
    public class LargeWreckPiecesTests
    {
        const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";
        const string Chunk = "GVK-PlanetaryInstallation-Large-Behavior-Chunk";

        static readonly string Root = FindRoot();

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static string Encounters(string file)
        {
            return Path.Combine(Root, "Content", "Data", "Encounters", "PlanetaryInstallation", file);
        }

        public static IEnumerable<object[]> AllPieces()
        {
            var doc = XDocument.Load(Encounters("GVK-PlanetaryInstallation-Large-SpawnGroup.sbc"));
            foreach (var g in doc.Descendants("SpawnGroup"))
                foreach (var p in g.Element("Prefabs").Elements("Prefab"))
                    yield return new object[] { g.Element("Id").Element("SubtypeId").Value, (string)p.Attribute("SubtypeId") };
        }

        static XElement Piece(string group, string prefab)
        {
            return XDocument.Load(Encounters("GVK-PlanetaryInstallation-Large-SpawnGroup.sbc")).Descendants("SpawnGroup")
                .Single(g => g.Element("Id").Element("SubtypeId").Value == group)
                .Element("Prefabs").Elements("Prefab").Single(p => (string)p.Attribute("SubtypeId") == prefab);
        }

        static string Description(string file, string subtype)
        {
            return XDocument.Load(Encounters(file)).Descendants("EntityComponent")
                .Single(c => c.Element("Id").Element("SubtypeId").Value == subtype).Element("Description").Value;
        }

        static string Tag(string description, string tag)
        {
            return Regex.Match(description, @"\[" + tag + @":([^\]]+)\]").Groups[1].Value;
        }

        [Theory]
        [MemberData(nameof(AllPieces))]
        public void Every_piece_has_a_behavior(string group, string prefab)
        {
            Assert.False(string.IsNullOrWhiteSpace((string)Piece(group, prefab).Element("Behaviour")), group + " / " + prefab + " has no <Behaviour>");
        }

        [Theory]
        [MemberData(nameof(AllPieces))]
        public void Every_piece_has_a_block_for_the_behavior(string group, string prefab)
        {
            string file = Path.Combine(Root, "Content", "Data", "Prefabs", prefab + ".sbc");
            Assert.True(File.Exists(file), "no prefab file " + file);
            var blocks = XDocument.Load(file).Descendants("MyObjectBuilder_CubeBlock")
                .Select(b => new { Type = (string)b.Attribute(XName.Get("type", Xsi)), Subtype = (string)b.Element("SubtypeName") })
                .ToList();
            Assert.Contains(blocks, b =>
                b.Type == "MyObjectBuilder_RemoteControl"
                || b.Type == "MyObjectBuilder_FlightMovementBlock"
                || (b.Type == "MyObjectBuilder_Cockpit" && (b.Subtype == "LargeBlockCockpitSeat" || b.Subtype == "LargeBlockCockpitIndustrial")));
        }

        [Fact]
        public void The_chunk_behavior_carries_both_zone_despawns_and_no_lock()
        {
            string d = Description("GVK-PlanetaryInstallation-Large-Behavior.sbc", Chunk);
            Assert.Contains("[TriggerGroups:GVK-Universal-TriggerGroup-DespawnInKOTH]", d);
            Assert.Contains("[Triggers:GVK-Universal-Trigger-DespawnInZ0]", d);
            // The main piece's one-at-a-time lock (spawn condition RemoteControlCode): a chunk with it would lock the wreck out of its own respawn
            Assert.DoesNotContain("RemoteControlCode", d);
        }

        // Without a [WeaponSystem:], Passive falls back to MES-Weapons-GenericPassive (Passive.cs): 10 refills of 15 magazines
        // for a dry turret, where the main piece's profile refills without end (WeaponSystem.Data, BaseWeapon.ReplenishAmmo).
        [Fact]
        public void A_piece_uses_the_main_pieces_weapon_system()
        {
            string chunk = Description("GVK-PlanetaryInstallation-Large-Behavior.sbc", Chunk);
            string main = Description("GVK-PlanetaryInstallation-Large-Behavior.sbc", "GVK-PlanetaryInstallation-Large-Behavior");
            Assert.False(string.IsNullOrEmpty(Tag(main, "WeaponSystem")));
            Assert.Equal(Tag(main, "WeaponSystem"), Tag(chunk, "WeaponSystem"));
        }

        [Fact]
        public void A_piece_times_out_with_the_main_piece()
        {
            string chunk = Description("GVK-PlanetaryInstallation-Large-Behavior.sbc", Chunk);
            string main = Description("GVK-PlanetaryInstallation-Large-Behavior.sbc", "GVK-PlanetaryInstallation-Large-Behavior");
            foreach (var tag in new[] { "UsePlayerDistanceTimer", "PlayerDistanceTimerTrigger", "PlayerDistanceTrigger" })
                Assert.Equal(Tag(main, tag), Tag(chunk, tag));
        }
    }
}
