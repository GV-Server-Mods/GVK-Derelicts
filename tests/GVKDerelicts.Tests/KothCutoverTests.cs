using System;
using System.IO;
using System.Linq;
using Xunit;

// Hub GVK-Settings#631: the GVK KOTH plugin runs the KOTH zones and their rules, so the old KOTH mod (Workshop 2388326362,
// out of the Season 11 mod list) and the GVK_Settings rule beacons are gone. A re-exported prefab must not bring back their
// blocks (the game drops a block it has no definition for, and that can cut a grid apart: koth-cutover-pieces.txt) or the
// old mod's storage key (unclaimed, so the game warns on every save, MyModStorageComponent).
namespace GVKDerelicts.Tests
{
    public class KothCutoverTests
    {
        static readonly string[] Retired =
        {
            "<SubtypeName>ZoneBlock</SubtypeName>",
            "<SubtypeName>Prizebox</SubtypeName>",
            "<SubtypeName>GVK_NoLargeGridZone</SubtypeName>",
            "<SubtypeName>GVK_NoThrusterZone</SubtypeName>",
            "b7af750e-68e3-4826-bd0e-a75bf36ba3e5",
        };

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Fact]
        public void No_prefab_carries_old_koth_blocks_or_storage()
        {
            string data = Path.Combine(FindRoot(), "Content", "Data");
            var hits = new[] { "Prefabs", "StorePrefabs" }
                .SelectMany(d => Directory.GetFiles(Path.Combine(data, d), "*.sbc"))
                .SelectMany(f =>
                {
                    string text = File.ReadAllText(f);
                    return Retired.Where(text.Contains).Select(r => Path.GetFileName(f) + ": " + r);
                })
                .ToArray();

            Assert.True(hits.Length == 0, "old KOTH blocks or storage in prefabs:\n" + string.Join("\n", hits));
        }
    }
}
