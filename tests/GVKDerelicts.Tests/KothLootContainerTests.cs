using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#741: the GVK KOTH plugin delivers loot into the cargo container named by the zone's LootContainerName
// ("KOTH Loot" in gvk-server-config GVK_KOTH.cfg). It uses only a cargo container on an NPC-owned grid, so each KOTH site
// prefab carries exactly one block with that name, and it is a _Shared container (no ownership, so players can open it).
// Where the plugin finds it in the world (zone radius, piston subgrid) is the season 11 test runbook, not this test.
namespace GVKDerelicts.Tests
{
    public class KothLootContainerTests
    {
        const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";
        const string LootName = "KOTH Loot";
        static readonly string Prefabs = Path.Combine(FindRoot(), "Content", "Data", "Prefabs");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static XElement[] LootBlocks(string prefabFile)
        {
            string path = Path.Combine(Prefabs, prefabFile);
            Assert.True(File.Exists(path), "missing prefab " + path);

            // The plugin matches the trimmed name, ignoring case, on any cargo container of an NPC grid. Descendants also
            // counts a copy held by a projector, so one named block means one in the whole prefab.
            return XDocument.Load(path).Descendants("MyObjectBuilder_CubeBlock")
                .Where(b => (string)b.Attribute(XName.Get("type", Xsi)) == "MyObjectBuilder_CargoContainer")
                .Where(b => string.Equals(((string)b.Element("CustomName"))?.Trim(), LootName, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        [Theory]
        [InlineData("NKO [KOTH] Khar Toba.sbc")]
        [InlineData("NKO [KOTH] Kalash Site.sbc")]
        [InlineData("NKO [KOTH] Crashed Starship.sbc")]
        [InlineData("NKO [KOTH] Scraptown.sbc")]
        public void Site_prefab_has_exactly_one_shared_container_named_koth_loot(string prefabFile)
        {
            var blocks = LootBlocks(prefabFile);

            Assert.Single(blocks);
            string subtype = (string)blocks[0].Element("SubtypeName");
            Assert.EndsWith("_Shared", subtype);
        }

        [Theory]
        [InlineData("NKO [KOTH] Khar Toba Chunk 1.sbc")]
        [InlineData("NKO [KOTH] Kalash Site Chunk 1.sbc")]
        [InlineData("NKO [KOTH] Kalash Site Chunk 2.sbc")]
        public void Site_chunk_prefab_has_no_koth_loot_container(string prefabFile)
        {
            // The plugin takes the one nearest the zone centre; a second named block on a chunk would compete with the site's.
            Assert.Empty(LootBlocks(prefabFile));
        }
    }
}
