using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// Owner, 2026-12-27: stores sell both flare ammos where their counterpart ammo is sold, and the launchers' box turns up
// wherever decoy flares or ship ammo do. Mastodon buys the box back.
// In the engine: mastodon-prices and koth-camp-h2 (tests/kharak), freighter-caches (tests/live).
namespace GVKDerelicts.Tests
{
    public class FlareStoreLootTests
    {
        const string Clip = "FlareClip";
        const string Box = "FlareBox";
        const int Crate = 40;
        const string SmallCargo = "MyObjectBuilder_CargoContainer/LargeBlockSmallContainer";
        static readonly string Data = Path.Combine(FindRoot(), "Content", "Data");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static XElement StoreItem(string file, string id) =>
            XDocument.Parse(File.ReadAllText(Path.Combine(Data, "StoreItems", $"GVK-Store-StoreItems-{file}.xml")))
                .Descendants("StoreItem").Single(i => (string)i.Element("StoreItemId") == id);

        // Price = the GVK_Weapons recipe at store base prices and the server's assembler efficiency of 3, rounded.
        [Theory]
        [InlineData("AllItems", "Ammo_FlareBox", Box, 170)]
        [InlineData("AllItems", "Ammo_FlareClipOffer", Clip, 8)]
        [InlineData("VendingMachine", "Ammo_FlareClipOffer", Clip, 8)]
        [InlineData("ScrapTown", "Ammo_FlareClipOffer", Clip, 8)]
        public void Stores_sell_flares_at_their_recipe_price(string file, string id, string subtype, int price)
        {
            var item = StoreItem(file, id);
            Assert.Equal(("Ammo", subtype), ((string)item.Element("ItemType"), (string)item.Element("ItemSubtypeId")));
            Assert.Equal(price, (int)item.Element("Offer").Element("CustomPrice"));
            // No store buys the decoy clip: it follows the pistol magazine, which Mastodon asks for but never lists (hub #803)
            Assert.Equal(subtype == Box, item.Element("Order") != null);
        }

        // Bought like the other ship ammo, at 65-85% of the price. A box bought from a store never sells at a profit, and
        // crafting one to sell pays less than its ingots are worth.
        [Fact]
        public void Mastodon_pays_less_for_the_box_than_a_store_charges_and_than_its_ingots_cost()
        {
            var item = StoreItem("AllItems", "Ammo_FlareBox");
            var order = item.Element("Order");
            var offer = item.Element("Offer");
            int price = (int)order.Element("CustomPrice");
            int most = (int)order.Element("MaxPriceMultiplier");
            Assert.Equal((170, 65, 85), (price, (int)order.Element("MinPriceMultiplier"), most));
            Assert.Equal((30, 60), ((int)order.Element("MinAmount"), (int)order.Element("MaxAmount")));
            double buys = price * most / 100.0;
            Assert.True(buys < (int)offer.Element("CustomPrice") * (int)offer.Element("MinPriceMultiplier") / 100.0);
            // 017_FlareBox is 0.5 Iron and 0.5 Magnesium, at assembler efficiency 3
            Assert.True(buys < (0.5 * 1 + 0.5 * 1032) / 3);
        }

        [Fact]
        public void Every_store_buying_ship_ammo_buys_the_box()
        {
            var profiles = XDocument.Load(Path.Combine(Data, "Encounters", "Store", "GVK-Store-StoreProfiles.sbc"))
                .Descendants("Description").Select(d => d.Value.Split('\n').Select(l => l.Trim()).ToArray())
                .Where(p => p.Contains("[RequiredOrders:Ammo_Griffin]")).ToArray();
            Assert.NotEmpty(profiles);
            Assert.All(profiles, p => Assert.Contains("[RequiredOrders:Ammo_FlareBox]", p));
        }

        [Theory]
        [InlineData("Ammo_Griffin]", "Ammo_FlareBox]")]
        [InlineData("Ammo_PistolOffer]", "Ammo_FlareClipOffer]")]
        public void Every_store_selling_the_counterpart_sells_the_flare(string counterpart, string flare)
        {
            var profiles = XDocument.Load(Path.Combine(Data, "Encounters", "Store", "GVK-Store-StoreProfiles.sbc"))
                .Descendants("Description").Select(d => d.Value.Split('\n').Select(l => l.Trim()).ToArray())
                .Where(p => p.Any(l => Offers(l, counterpart))).ToArray();
            Assert.NotEmpty(profiles);
            Assert.All(profiles, p => Assert.Contains(p, l => Offers(l, flare)));
        }

        static bool Offers(string line, string item) => line.Contains("Offers:") && line.EndsWith(":" + item);

        [Fact]
        public void Loot_tables_with_ship_ammo_or_decoy_flares_drop_the_box()
        {
            var tables = XDocument.Load(Path.Combine(Data, "GVK-ContainerTypes.sbc")).Descendants("ContainerType")
                .Where(t => Has(t, "NATO_25x184mm") || Has(t, Clip)).ToArray();
            Assert.Equal(5, tables.Length);
            Assert.All(tables, t => Assert.True(Has(t, Box), (string)t.Element("Id").Element("SubtypeId")));
        }

        static bool Has(XElement table, string subtype) =>
            table.Descendants("Item").Any(i => (string)i.Element("Id").Element("SubtypeId") == subtype);

        // Cargo only: a launcher's own inventory is left alone. Where MES empties the prefab's cargo (hub #947), one shared
        // loot crate replaces the boxes, never fewer than the clips call for. In the engine: flare-stock (tests/kharak).
        [Fact]
        public void Cargo_stocks_of_decoy_flares_come_with_as_many_flares_in_boxes()
        {
            var docs = Directory.GetFiles(Path.Combine(Data, "Encounters"), "*.sbc", SearchOption.AllDirectories)
                .Select(f => XDocument.Load(f)).ToArray();
            var profiles = docs.SelectMany(d => d.Descendants("EntityComponent"))
                .ToDictionary(c => (string)c.Element("Id").Element("SubtypeId"), c => (string)c.Element("Description"));
            var groups = docs.SelectMany(d => d.Descendants("SpawnGroup")).ToArray();
            // Tables that hold nothing but boxes, so a container given one always has them
            var boxTables = XDocument.Load(Path.Combine(Data, "GVK-ContainerTypes.sbc")).Descendants("ContainerType")
                .Where(t => t.Descendants("Item").All(i => (string)i.Element("Id").Element("SubtypeId") == Box))
                .ToDictionary(t => (string)t.Element("Id").Element("SubtypeId"),
                    t => (double)t.Descendants("Item").Single().Attribute("AmountMin"));

            int stocked = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(Data, "Prefabs"), "*.sbc"))
            {
                if (!File.ReadAllText(file).Contains("<SubtypeName>" + Clip))
                    continue;
                var cargo = XDocument.Load(file).Descendants("MyObjectBuilder_CubeBlock")
                    .Where(b => ((string)b.Element("SubtypeName") ?? "").Contains("Container")).ToArray();
                double clips = cargo.Sum(b => Amount(b, Clip));
                if (clips == 0)
                    continue;
                stocked++;

                var prefab = Path.GetFileNameWithoutExtension(file);
                var spawns = groups.Where(g => g.Descendants("Prefab").Any(p => (string)p.Attribute("SubtypeId") == prefab)).ToArray();
                Assert.NotEmpty(spawns);
                Assert.All(spawns, group =>
                {
                    var run = Tags((string)group.Element("Description"), "ManipulationProfiles")
                        .Where(profiles.ContainsKey).Select(name => profiles[name])
                        .Where(m => Tags(m, "ManipulationAllowedPrefabNames").SelectMany(t => t.Split(',')).DefaultIfEmpty(prefab).Contains(prefab))
                        .ToArray();
                    bool emptied = run.Any(m => Tags(m, "ClearGridInventories").Contains("true"));
                    // The loot profiles that fill cargo containers from a table, in the order MES runs them
                    var loot = run.SelectMany(m => Tags(m, "LootProfiles")).Select(l => profiles[l])
                        .Where(l => Tags(l, "ContainerTypes").Length > 0 && Tags(l, "ContainerBlockTypes").Contains(SmallCargo))
                        .ToArray();
                    bool Guaranteed(string l) => Tags(l, "ContainerTypes").Any(boxTables.ContainsKey);
                    double fromLoot = loot.Where(Guaranteed).Sum(l => boxTables[Tags(l, "ContainerTypes").Single()]);
                    double fromPrefab = cargo.Sum(b => Amount(b, Box));

                    double called = Math.Round(clips * 4 / 30);
                    Assert.True(called <= Crate, prefab + ": its clips call for more than the shared crate");
                    Assert.Equal(emptied ? Crate : called, emptied ? fromLoot : fromPrefab);
                    Assert.Equal(0, emptied ? fromPrefab : fromLoot);
                    // The tables before the stock must leave it a container
                    int takenFirst = loot.TakeWhile(l => !Guaranteed(l)).Sum(l => int.Parse(Tags(l, "MaxBlocks").Single()));
                    if (emptied)
                        Assert.True(cargo.Length > takenFirst, prefab + ": no container left for the flare boxes");
                });
            }
            Assert.Equal(5, stocked);
        }

        static string[] Tags(string description, string tag) =>
            description.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("[" + tag + ":"))
                .Select(l => l.Substring(tag.Length + 2, l.Length - tag.Length - 3)).ToArray();

        static double Amount(XElement block, string subtype) =>
            block.Descendants("MyObjectBuilder_InventoryItem")
                .Where(i => (string)i.Element("PhysicalContent")?.Element("SubtypeName") == subtype)
                .Sum(i => (double)i.Element("Amount"));
    }
}
