using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#806 (GVK_Derelicts 5f1b249): two DespawnMES triggers ahead of DefeatedDespawn catch
// Despawn-Debug and no-source admin despawns and set GVK_DespawnedByRule so Influence is not deducted.
namespace GVKDerelicts.Tests
{
    public class AdminDespawnTests
    {
        static readonly string TriggerGroupFile = Path.Combine(
            FindRoot(), "Content", "Data", "Encounters", "GVK-Universal-TriggerGroup-DefeatedAndAttacked.sbc");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static string DescriptionOf(XDocument doc, string subtypeId)
        {
            var component = doc.Descendants("EntityComponent")
                .SingleOrDefault(c => (string)c.Element("Id")?.Element("SubtypeId") == subtypeId);
            Assert.True(component != null, "missing EntityComponent " + subtypeId);
            return (string)component.Element("Description") ?? string.Empty;
        }

        [Fact]
        public void Admin_despawn_triggers_run_before_defeated_despawn()
        {
            var doc = XDocument.Load(TriggerGroupFile);
            string group = DescriptionOf(doc, "GVK-Universal-TriggerGroup-DefeatedAndAttacked");

            var triggers = Regex.Matches(group, @"\[Triggers:([^\]]+)\]")
                .Cast<Match>()
                .Select(m => m.Groups[1].Value.Trim())
                .ToList();

            int adminDebug = triggers.IndexOf("GVK-Universal-Trigger-AdminDespawn");
            int adminNoSource = triggers.IndexOf("GVK-Universal-Trigger-AdminDespawnNoSource");
            int defeatedDespawn = triggers.IndexOf("GVK-Universal-Trigger-DefeatedDespawn");

            Assert.True(adminDebug >= 0, "GVK-Universal-Trigger-AdminDespawn missing from trigger group");
            Assert.True(adminNoSource >= 0, "GVK-Universal-Trigger-AdminDespawnNoSource missing from trigger group");
            Assert.True(defeatedDespawn >= 0, "GVK-Universal-Trigger-DefeatedDespawn missing from trigger group");
            Assert.True(adminDebug < defeatedDespawn, "AdminDespawn must appear before DefeatedDespawn");
            Assert.True(adminNoSource < defeatedDespawn, "AdminDespawnNoSource must appear before DefeatedDespawn");
        }

        [Fact]
        public void Admin_despawn_triggers_match_debug_and_empty_source_and_mark_rule_despawn()
        {
            var doc = XDocument.Load(TriggerGroupFile);

            string debugTrigger = DescriptionOf(doc, "GVK-Universal-Trigger-AdminDespawn");
            Assert.Contains("[Type:DespawnMES]", debugTrigger);
            Assert.Contains("[DespawnTypeFromSpawner:Despawn-Debug]", debugTrigger);
            Assert.Contains("[UseTrigger:true]", debugTrigger);
            Assert.Contains("[Actions:GVK-Universal-Action-AdminDespawn]", debugTrigger);

            string noSourceTrigger = DescriptionOf(doc, "GVK-Universal-Trigger-AdminDespawnNoSource");
            Assert.Contains("[Type:DespawnMES]", noSourceTrigger);
            Assert.Contains("[DespawnTypeFromSpawner:]", noSourceTrigger);
            Assert.Contains("[UseTrigger:true]", noSourceTrigger);
            Assert.Contains("[Actions:GVK-Universal-Action-AdminDespawn]", noSourceTrigger);

            string action = DescriptionOf(doc, "GVK-Universal-Action-AdminDespawn");
            Assert.Contains("[SetBooleansTrue:GVK_DespawnedByRule]", action);
        }
    }
}
