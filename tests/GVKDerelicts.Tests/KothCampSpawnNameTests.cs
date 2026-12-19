using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#794 (GVK_Derelicts 6eb0835): each KOTH camp trade station prefab names its own respawn point.
namespace GVKDerelicts.Tests
{
    public class KothCampSpawnNameTests
    {
        static readonly string Prefabs = Path.Combine(FindRoot(), "Content", "Data", "Prefabs");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Theory]
        [InlineData("NTS [COAL] Crashed Starship Trade Station.sbc", "Crashed Starship KOTH")]
        [InlineData("NTS [COAL] Kalash Site Trade Station.sbc", "Kalash Site KOTH")]
        [InlineData("NTS [COAL] Khar Toba Trade Station.sbc", "Khar Toba KOTH")]
        [InlineData("NTS [COAL] Scraptown Trade Station.sbc", "Scraptown KOTH")]
        public void Koth_camp_trade_station_names_its_own_spawn_point(string prefabFile, string expectedSpawnName)
        {
            string path = Path.Combine(Prefabs, prefabFile);
            Assert.True(File.Exists(path), "missing prefab " + path);

            var spawnNames = XDocument.Load(path)
                .Descendants("SpawnName")
                .Select(e => e.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .ToArray();

            Assert.Single(spawnNames);
            Assert.Equal(expectedSpawnName, spawnNames[0]);
        }
    }
}
