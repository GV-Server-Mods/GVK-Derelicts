using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SETestKit.Testing;
using VRageMath;
using Xunit;

// Hub GVK-Settings#741: the GVK KOTH plugin delivers loot into the cargo container named by the zone's LootContainerName
// ("KOTH Loot" in gvk-server-config GVK_KOTH.cfg) and spreads drops across all of them in the zone (owner, 2026-12-19). It
// uses only a cargo container on an NPC-owned grid, so each KOTH site prefab carries at least one block with that name, and
// every one is a _Shared container (no ownership, so players can open it).
// Where the plugin finds them in the world (zone radius, piston subgrid) is the season 11 test runbook, not this test.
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
            // counts a copy held by a projector too.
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
        public void Site_prefab_has_at_least_one_koth_loot_container_and_all_are_shared(string prefabFile)
        {
            var blocks = LootBlocks(prefabFile);

            Assert.NotEmpty(blocks);
            Assert.All(blocks, b => Assert.EndsWith("_Shared", (string)b.Element("SubtypeName")));
        }

        public static TheoryData<string> KothPrefabs()
        {
            var data = new TheoryData<string>();
            foreach (var f in Directory.GetFiles(Prefabs, "NKO [KOTH] *.sbc").Select(Path.GetFileName).OrderBy(n => n))
                data.Add(f);
            return data;
        }

        // A sign floats unless a block fills the cell across one of its mounting faces (its definition's MountPoint sides,
        // turned by its orientation); touching a block elsewhere doesn't hold it up.
        [Theory]
        [MemberData(nameof(KothPrefabs))]
        public void Every_koth_loot_sign_has_a_block_behind_a_mounting_face(string prefabFile)
        {
            var grids = XDocument.Load(Path.Combine(Prefabs, prefabFile)).Descendants("CubeGrid").ToArray();
            var defs = Definitions.Value;
            var floating = new List<string>();

            foreach (var grid in grids)
            {
                var blocks = grid.Element("CubeBlocks").Elements().ToArray();
                var signs = blocks.Where(b => (string)b.Attribute(XName.Get("type", Xsi)) == "MyObjectBuilder_TextPanel"
                    && b.Descendants("Text").Any(t => t.Value.Trim().Equals(LootName, StringComparison.OrdinalIgnoreCase))).ToArray();
                if (signs.Length == 0)
                    continue;

                var cells = new Dictionary<Vector3I, XElement>();
                foreach (var b in blocks)
                    foreach (var c in Cells(b, defs))
                        cells[c] = b;

                foreach (var sign in signs)
                {
                    string sub = (string)sign.Element("SubtypeName");
                    Assert.True(defs.TryGetValue(sub, out var def), "no definition for sign " + sub);
                    Assert.True(def.Size == Vector3I.One, sub + " is bigger than one cell: check every cell of its mounting faces");
                    var o = Orientation(sign);
                    bool backed = def.Mounts.Any(side =>
                        cells.TryGetValue(Min(sign) + Base6Directions.GetIntVector(o.TransformDirection(side)), out var behind) && behind != sign);
                    if (!backed)
                        floating.Add($"{sub} at {Min(sign)} ({o.Forward}/{o.Up}): nothing behind its {string.Join(", ", def.Mounts.Select(m => o.TransformDirection(m)))} face");
                }
            }

            Assert.True(floating.Count == 0, prefabFile + " has floating KOTH LOOT signs:\n" + string.Join("\n", floating));
        }

        struct BlockDef { public Vector3I Size; public Base6Directions.Direction[] Mounts; }

        static Vector3I Min(XElement b)
        {
            var m = b.Element("Min");
            return m == null ? Vector3I.Zero : new Vector3I((int?)m.Attribute("x") ?? 0, (int?)m.Attribute("y") ?? 0, (int?)m.Attribute("z") ?? 0);
        }

        static MyBlockOrientation Orientation(XElement b)
        {
            var o = b.Element("BlockOrientation");
            return new MyBlockOrientation(
                Enum.Parse<Base6Directions.Direction>((string)o?.Attribute("Forward") ?? "Forward"),
                Enum.Parse<Base6Directions.Direction>((string)o?.Attribute("Up") ?? "Up"));
        }

        // A block missing from the definitions counts as one cell, so an unknown backing block fails rather than passes.
        static IEnumerable<Vector3I> Cells(XElement b, Dictionary<string, BlockDef> defs)
        {
            var size = defs.TryGetValue((string)b.Element("SubtypeName") ?? "", out var d) ? d.Size : Vector3I.One;
            var o = Orientation(b);
            var ext = Vector3I.Abs(Base6Directions.GetIntVector(o.TransformDirection(Base6Directions.Direction.Right)) * size.X)
                + Vector3I.Abs(Base6Directions.GetIntVector(o.TransformDirection(Base6Directions.Direction.Up)) * size.Y)
                + Vector3I.Abs(Base6Directions.GetIntVector(o.TransformDirection(Base6Directions.Direction.Backward)) * size.Z);
            var min = Min(b);
            for (int x = 0; x < ext.X; x++)
                for (int y = 0; y < ext.Y; y++)
                    for (int z = 0; z < ext.Z; z++)
                        yield return min + new Vector3I(x, y, z);
        }

        // Sizes come from the game and the mods setk.ini [mods] extra loads (GVK_Settings defines the _Shared containers).
        static readonly Lazy<Dictionary<string, BlockDef>> Definitions = new Lazy<Dictionary<string, BlockDef>>(BlockDefinitions);

        static Dictionary<string, BlockDef> BlockDefinitions()
        {
            var roots = new List<string> { Path.Combine(ModPaths.GameContent, "Data"), ModPaths.Content("Data") };
            var extra = File.ReadAllLines(ModPaths.Mod("setk.ini")).Select(l => l.Split(';')[0].Trim())
                .FirstOrDefault(l => l.StartsWith("extra", StringComparison.OrdinalIgnoreCase) && l.Contains('='));
            if (extra != null)
                foreach (var entry in extra.Substring(extra.IndexOf('=') + 1).Split(','))
                    roots.Add(Path.Combine(ModPaths.Mod(entry.Substring(entry.IndexOf('=') + 1).Trim()), "Data"));

            var side = new Dictionary<string, Base6Directions.Direction>
            {
                ["Front"] = Base6Directions.Direction.Forward, ["Back"] = Base6Directions.Direction.Backward,
                ["Top"] = Base6Directions.Direction.Up, ["Bottom"] = Base6Directions.Direction.Down,
                ["Left"] = Base6Directions.Direction.Left, ["Right"] = Base6Directions.Direction.Right,
            };
            var defs = new Dictionary<string, BlockDef>();
            foreach (var file in roots.Where(Directory.Exists).SelectMany(r => Directory.EnumerateFiles(r, "*.sbc", SearchOption.AllDirectories)))
            {
                string text = File.ReadAllText(file);
                if (!text.Contains("<CubeBlocks>"))
                    continue;
                foreach (var d in XDocument.Parse(text).Descendants("Definition"))
                {
                    var id = d.Element("Id");
                    string sub = (string)id?.Element("SubtypeId") ?? (string)id?.Attribute("Subtype");
                    var s = d.Element("Size");
                    if (sub == null || s == null || defs.ContainsKey(sub))
                        continue;
                    defs[sub] = new BlockDef
                    {
                        Size = new Vector3I((int?)s.Attribute("x") ?? 1, (int?)s.Attribute("y") ?? 1, (int?)s.Attribute("z") ?? 1),
                        Mounts = d.Element("MountPoints")?.Elements("MountPoint").Select(m => side[(string)m.Attribute("Side")]).Distinct().ToArray()
                            ?? Base6Directions.EnumDirections,
                    };
                }
            }
            return defs;
        }
    }
}
