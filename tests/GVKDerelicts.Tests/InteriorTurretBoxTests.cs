using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#905: the Interior Turret's 200-round box turns up wherever the 5.56 magazine (30 rounds) does, as many
// rounds at a time, and stores price it per round like the magazine. In the engine: interior-turret-box and koth-camp-h2 (tests/kharak).
namespace GVKDerelicts.Tests
{
    public class InteriorTurretBoxTests
    {
        const string Magazine = "NATO_5p56x45mm";
        const string Box = "AntiPersonnelTurret_Mag";
        const double BoxPerMagazine = 30 / 200.0;
        static readonly string Data = Path.Combine(FindRoot(), "Content", "Data");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        // Parsed from text: the file's header says utf-16 and its bytes are utf-8, which a file load refuses.
        static XElement StoreItem(string id) =>
            XDocument.Parse(File.ReadAllText(Path.Combine(Data, "StoreItems", "GVK-Store-StoreItems-AllItems.xml"))).Descendants("StoreItem")
                .Single(i => (string)i.Element("StoreItemId") == id);

        [Theory]
        [InlineData("Offer")]
        [InlineData("Order")]
        public void Stores_trade_the_box_at_the_magazines_price_and_stock_per_round(string side)
        {
            Assert.Equal(Box, (string)StoreItem("Ammo_InteriorBox").Element("ItemSubtypeId"));
            var box = StoreItem("Ammo_InteriorBox").Element(side);
            var magazine = StoreItem("Ammo_Interior").Element(side);
            Assert.Equal((int)magazine.Element("CustomPrice") / BoxPerMagazine, (int)box.Element("CustomPrice"), 6);
            foreach (var same in new[] { "MinPriceMultiplier", "MaxPriceMultiplier" })
                Assert.Equal((string)magazine.Element(same), (string)box.Element(same));
            foreach (var amount in new[] { "MinAmount", "MaxAmount" })
                Assert.Equal((int)magazine.Element(amount) * BoxPerMagazine, (int)box.Element(amount));
        }

        [Fact]
        public void Every_store_that_trades_the_magazine_trades_the_box()
        {
            var lines = File.ReadAllLines(Path.Combine(Data, "Encounters", "Store", "GVK-Store-StoreProfiles.sbc")).Select(l => l.Trim()).ToArray();
            var magazine = lines.Select((l, i) => (l, i)).Where(x => x.l.EndsWith(":Ammo_Interior]")).ToArray();
            Assert.NotEmpty(magazine);
            Assert.All(magazine, x => Assert.Equal(x.l.Replace("Ammo_Interior]", "Ammo_InteriorBox]"), lines[x.i + 1]));
        }

        [Fact]
        public void Loot_tables_drop_the_box_as_often_as_the_magazine()
        {
            // RifleWeapon1 pairs the magazine with the rifle that fires it, and the box doesn't fit a rifle.
            var tables = XDocument.Load(Path.Combine(Data, "GVK-ContainerTypes.sbc")).Descendants("ContainerType")
                .Where(t => Item(t, Magazine) != null && (string)t.Element("Id").Element("SubtypeId") != "GVK-ContainerTypes-RifleWeapon1").ToArray();
            Assert.Equal(4, tables.Length);
            Assert.All(tables, t =>
            {
                Assert.Equal((string)Item(t, Magazine).Element("Frequency"), (string)Item(t, Box).Element("Frequency"));
                Assert.Equal(("1", "7"), ((string)Item(t, Box).Attribute("AmountMin"), (string)Item(t, Box).Attribute("AmountMax")));
            });
        }

        static XElement Item(XElement table, string subtype) =>
            table.Descendants("Item").SingleOrDefault(i => (string)i.Element("Id").Element("SubtypeId") == subtype);

        [Fact]
        public void Prefab_stocks_of_the_magazine_come_with_the_box()
        {
            int stocks = 0;
            foreach (var file in new[] { "Prefabs", "StorePrefabs" }.SelectMany(d => Directory.GetFiles(Path.Combine(Data, d), "*.sbc")))
            {
                if (!File.ReadAllText(file).Contains("<SubtypeName>" + Magazine))
                    continue;
                foreach (var inventory in XDocument.Load(file).Descendants("Items"))
                {
                    double magazines = Amount(inventory, Magazine), boxes = Amount(inventory, Box);
                    // Two magazines are 60 rounds, in weapon racks with no room for a box.
                    if (magazines <= 2)
                        continue;
                    stocks++;
                    Assert.True(boxes >= 1, $"{Path.GetFileName(file)}: {magazines} magazines and no box");
                    var ids = inventory.Elements().Select(i => (string)i.Element("ItemId")).ToArray();
                    Assert.Equal(ids.Length, ids.Distinct().Count());
                }
            }
            Assert.Equal(54, stocks);
        }

        static double Amount(XElement items, string subtype) =>
            items.Elements("MyObjectBuilder_InventoryItem").Where(i => (string)i.Element("PhysicalContent")?.Element("SubtypeName") == subtype)
                .Sum(i => (double)i.Element("Amount"));
    }
}
