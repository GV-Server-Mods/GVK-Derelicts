using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

// Hub GVK-Settings#765: every Dogfight and Break autopilot profile (and its High copy) ends a run still going after 10 s with
// [AttackRunMaxTimeTrigger:10] (MES 2.77.01+). Two planes on runs at each other never get inside the breakaway distance, so
// without it they circle upward (GVK-Settings#742). The dogfight trigger groups no longer carry the old RunStart, RunLimit
// and RunEnd triggers. These tests read the SBC files, so they run without the game; that the tag ends a run in flight is
// the season 11 test runbook's job.
namespace GVKDerelicts.Tests
{
    public class DogfightRunLimitTests
    {
        static readonly string Unit = Path.Combine(FindRoot(), "Content", "Data", "Encounters", "Unit");

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static readonly Regex Profile = new Regex(
            @"<SubtypeId>(GVK-Unit-All-Autopilot-[^<]+-(?:Dogfight|Break)(?:High)?)</SubtypeId>\s*</Id>\s*<Description>(.*?)</Description>",
            RegexOptions.Singleline);

        static (string Id, string Body)[] Profiles() =>
            Directory.GetFiles(Unit, "Unit-All-Autopilot-*.sbc")
                .SelectMany(f => Profile.Matches(File.ReadAllText(f)).Cast<Match>())
                .Select(m => (m.Groups[1].Value, m.Groups[2].Value))
                .ToArray();

        [Fact]
        public void TwelveDogfightAndBreakProfilesExist()
        {
            // Three fighter groups, each with a Dogfight and a Break profile and a High copy of both.
            Assert.Equal(12, Profiles().Length);
        }

        [Fact]
        public void EveryDogfightAndBreakProfileEndsARunAfterTenSeconds()
        {
            foreach (var (id, body) in Profiles())
                Assert.True(Regex.Matches(body, @"^\s*\[AttackRunMaxTimeTrigger:10\]\s*$", RegexOptions.Multiline).Count == 1,
                    id + " needs exactly one [AttackRunMaxTimeTrigger:10]");
        }

        [Fact]
        public void DogfightTriggerGroupsHaveNoRunTriggers()
        {
            var groups = Directory.GetFiles(Unit, "Unit-All-TriggerGroup-*Dogfight.sbc");
            Assert.Equal(3, groups.Length);
            foreach (var file in groups)
            {
                var text = File.ReadAllText(file);
                Assert.DoesNotContain("GVK_AttackRun", text);
                Assert.DoesNotMatch(@"-(Trigger|Condition|Action)-Run(Start|Limit|End)\b", text);
            }
        }
    }
}
