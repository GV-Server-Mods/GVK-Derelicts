using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#792 (GVK_Derelicts bc0a910): the Research Lab spawns as UNKN, so each button sets
// AllianceInfluence to AllianceResearchLab-<alliance> and fires that alliance's own +3 Influence trigger.
namespace GVKDerelicts.Tests
{
    public class ResearchLabInfluenceTests
    {
        static readonly string Encounters = Path.Combine(FindRoot(), "Content", "Data", "Encounters");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static string DescriptionOf(string path, string subtypeId)
        {
            var component = XDocument.Load(path).Descendants("EntityComponent")
                .SingleOrDefault(c => (string)c.Element("Id")?.Element("SubtypeId") == subtypeId);
            Assert.True(component != null, "missing EntityComponent " + subtypeId + " in " + path);
            return (string)component.Element("Description") ?? string.Empty;
        }

        [Theory]
        [InlineData("KHAANEPH")]
        [InlineData("SOBAN")]
        public void Research_lab_button_sets_alliance_specific_influence_tag(string alliance)
        {
            string file = Path.Combine(Encounters, "Alliance", "GVK-Alliance-ResearchLab-Behavior.sbc");
            string text = File.ReadAllText(file);
            Assert.Contains($"[CustomStrings:AllianceInfluence,AllianceResearchLab-{alliance}]", text);
        }

        [Theory]
        [InlineData("KHAANEPH")]
        [InlineData("SOBAN")]
        public void Research_lab_influence_award_credits_the_chosen_alliance(string alliance)
        {
            string file = Path.Combine(Encounters, "Alliance", "GVK-Alliance-TriggerTags-Influence.sbc");
            string triggerId = $"GVK-Alliance-TriggerTags-InfluenceAwarded-AllianceResearchLab-{alliance}";
            string actionId = $"GVK-Alliance-Action-InfluenceAwarded-AllianceResearchLab-{alliance}";

            string trigger = DescriptionOf(file, triggerId);
            Assert.Contains($"[Tags:{triggerId}]", trigger);
            Assert.Contains($"[Actions:{actionId}]", trigger);

            string action = DescriptionOf(file, actionId);
            Assert.Contains($"[CustomStrings:IncreaseFactionName,{alliance}]", action);
            Assert.Contains($"[IncreaseSandboxCounters:{alliance}_Influence]", action);
            Assert.Contains("[IncreaseSandboxCountersAmount:3]", action);
            Assert.DoesNotContain("{Faction}_Influence", action);
        }

        [Fact]
        public void Defeated_and_attacked_group_lists_both_research_lab_awards()
        {
            string file = Path.Combine(Encounters, "GVK-Universal-TriggerGroup-DefeatedAndAttacked.sbc");
            string group = DescriptionOf(file, "GVK-Universal-TriggerGroup-DefeatedAndAttacked");

            Assert.Contains("[Triggers:GVK-Alliance-TriggerTags-InfluenceAwarded-AllianceResearchLab-KHAANEPH]", group);
            Assert.Contains("[Triggers:GVK-Alliance-TriggerTags-InfluenceAwarded-AllianceResearchLab-SOBAN]", group);
            Assert.DoesNotMatch(@"\[Triggers:GVK-Alliance-TriggerTags-InfluenceAwarded-AllianceResearchLab\]", group);
        }
    }
}
