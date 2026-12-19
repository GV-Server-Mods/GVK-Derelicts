using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#804 (GVK_Derelicts dde91fc): vending machines sell the SE2 Engineer plushie and price all
// three plushies at 115-135% of 15,000.
namespace GVKDerelicts.Tests
{
    public class VendingMachineStoreTests
    {
        static readonly string Data = Path.Combine(FindRoot(), "Content", "Data");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Fact]
        public void Vending_machine_profile_links_items_file_and_lists_all_three_plushies()
        {
            string profilesFile = Path.Combine(Data, "Encounters", "Store", "GVK-Store-StoreProfiles.sbc");
            var profile = XDocument.Load(profilesFile).Descendants("EntityComponent")
                .SingleOrDefault(c => (string)c.Element("Id")?.Element("SubtypeId") == "GVK-Store-StoreProfile-VendingMachine");
            Assert.True(profile != null, "GVK-Store-StoreProfile-VendingMachine not found");

            string desc = (string)profile.Element("Description") ?? string.Empty;
            Assert.Contains("[FileSource:GVK-Store-StoreItems-VendingMachine.xml]", desc);
            Assert.Contains("[Offers:Plushie_EngineerOffer]", desc);
            Assert.Contains("[Offers:Plushie_EngineerSE2Offer]", desc);
            Assert.Contains("[Offers:Plushie_SabiroidOffer]", desc);
        }

        [Theory]
        [InlineData("Plushie_EngineerOffer", "EngineerPlushie")]
        [InlineData("Plushie_EngineerSE2Offer", "EngineerPlushieSE2")]
        [InlineData("Plushie_SabiroidOffer", "SabiroidPlushie")]
        public void Vending_machine_items_include_plushie_at_115_to_135_percent(string storeItemId, string itemSubtype)
        {
            string itemsFile = Path.Combine(Data, "StoreItems", "GVK-Store-StoreItems-VendingMachine.xml");
            var item = XDocument.Load(itemsFile).Descendants("StoreItem")
                .SingleOrDefault(i => (string)i.Element("StoreItemId") == storeItemId);
            Assert.True(item != null, "missing StoreItem " + storeItemId);

            Assert.Equal("Component", (string)item.Element("ItemType"));
            Assert.Equal(itemSubtype, (string)item.Element("ItemSubtypeId"));

            var offer = item.Element("Offer");
            Assert.NotNull(offer);
            Assert.Equal(15000, (int)offer.Element("CustomPrice"));
            Assert.Equal(115, (int)offer.Element("MinPriceMultiplier"));
            Assert.Equal(135, (int)offer.Element("MaxPriceMultiplier"));
            Assert.Equal(3, (int)offer.Element("MinAmount"));
            Assert.Equal(5, (int)offer.Element("MaxAmount"));
        }
    }
}
