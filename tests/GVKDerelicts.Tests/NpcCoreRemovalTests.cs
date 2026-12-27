using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using GVK_Derelicts.NpcCoreRemoval;
using Xunit;

// Hub GVK-Settings#786: defeated NPCs lose their core beacons via NpcCoreRemovalSession (10 ticks
// after GVK-Universal-Action-Disabled), and the defeat action itself razes nothing inside MES's damage callback.
namespace GVKDerelicts.Tests
{
    public class NpcCoreRemovalTests
    {
        static readonly string Root = FindRoot();

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Fact]
        public void Defeat_action_does_not_raze_blocks_in_callback()
        {
            string file = Path.Combine(Root, "Content", "Data", "Encounters", "GVK-Universal-Behavior.sbc");
            string text = File.ReadAllText(file);
            var match = Regex.Match(text,
                @"<SubtypeId>GVK-Universal-Action-Disabled</SubtypeId>\s*</Id>\s*<Description>(.*?)</Description>",
                RegexOptions.Singleline);
            Assert.True(match.Success, "GVK-Universal-Action-Disabled not found");
            string body = match.Groups[1].Value;
            Assert.DoesNotMatch(@"^\s*\[RazeBlocksOfType\s*:", body);
            Assert.DoesNotMatch(@"^\s*\[RazeBlocksNames\s*:", body);
        }

        [Fact]
        public void Session_targets_defeat_action_and_core_beacons()
        {
            var type = typeof(NpcCoreRemovalSession);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;

            Assert.Equal("GVK-Universal-Action-Disabled", (string)type.GetField("DefeatActionId", flags)?.GetRawConstantValue());
            // Hub GVK-Settings#631: the old KOTH mod's ZoneBlock is gone from the mod list and the prefabs
            Assert.Null(type.GetField("ZoneBlockSubtype", flags));

            var cores = (HashSet<string>)type.GetField("CoreSubtypes", flags)?.GetValue(null);
            Assert.NotNull(cores);
            Assert.Contains("LargeBlockBeacon_NPC", cores);
            Assert.Contains("SmallBlockBeacon_NPC", cores);
            Assert.Contains("LargeBlockBeacon_NPCNoConceal", cores);
            Assert.Contains("SmallBlockBeacon_NPCNoConceal", cores);
            Assert.Contains("DisposableNpcBeaconLarge", cores);
            Assert.Contains("DisposableNpcBeaconSmall", cores);
        }
    }
}
