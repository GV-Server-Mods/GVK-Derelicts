using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

// Every weapon a prefab places or MES content names must be a block a GVK weapon mod defines, under the TypeId it defines.
// A prefab block whose TypeId/SubtypeId pair has no definition passes MES's manipulations untouched, and the game then
// swaps in the definition with the same subtype and drops the block's name (GVK-Settings#674); a subtype with no
// definition at all spawns as a hole. GVK_Weapons is the only weapon mod: it is also the source of Kharak Arsenal, the public
// weapons mod Kharak never loads (GVK-Settings#871). It is read from the copy setk.ini loads (its [mods] extra entry).
namespace GVKDerelicts.Tests
{
    public class WeaponIdTests
    {
        static readonly HashSet<string> GunTypes = new HashSet<string>
        {
            "LargeGatlingTurret", "LargeMissileTurret", "InteriorTurret",
            "SmallGatlingGun", "SmallMissileLauncher", "SmallMissileLauncherReload",
        };

        // Weapons GVK_Weapons no longer has, waiting on the owner's choice of replacement (GVK-Settings#674).
        static readonly HashSet<string> Pending = new HashSet<string>
        {
        };

        static readonly Regex DefinitionId = new Regex(
            @"<Definition([^>]*)>\s*<Id>\s*<TypeId>(?:MyObjectBuilder_)?([^<]+)</TypeId>\s*(?:<SubtypeId>([^<]*)</SubtypeId>|<SubtypeId\s*/>)");
        static readonly Regex PrefabBlock = new Regex(
            @"<MyObjectBuilder_CubeBlock xsi:type=""MyObjectBuilder_([^""]+)"">\s*(?:<SubtypeName>([^<]*)</SubtypeName>)?");
        static readonly Regex TypedId = new Regex(@"MyObjectBuilder_(\w+)/([A-Za-z0-9_\-\.]+)");

        static readonly string Root = FindRoot();

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        static readonly string[] WeaponMods = { "GVK_Weapons" };

        static string WeaponsData(string mod)
        {
            var ini = File.ReadAllText(Path.Combine(Root, "setk.ini"));
            var m = Regex.Match(ini, @"\b" + Regex.Escape(mod) + @"=([^,;\r\n]+)");
            Assert.True(m.Success, "setk.ini [mods] extra has no " + mod + " entry");
            var data = Path.GetFullPath(Path.Combine(Root, m.Groups[1].Value.Trim(), "Data"));
            Assert.True(Directory.Exists(data), mod + " not found at " + data + ": build and deploy " + mod + " first");
            return data;
        }

        // TypeId/SubtypeId pairs the weapon mods define, and the TypeIds each of their subtypes is defined under. A definition
        // with Enabled="false" turns a vanilla block off (the vanilla Warhead, now a ConveyorSorter), so it does not count.
        static readonly Lazy<(HashSet<string> Ids, Dictionary<string, HashSet<string>> TypesBySubtype)> Weapons =
            new Lazy<(HashSet<string>, Dictionary<string, HashSet<string>>)>(() =>
            {
                var ids = new HashSet<string>();
                var bySubtype = new Dictionary<string, HashSet<string>>();
                foreach (var file in WeaponMods.SelectMany(mod => Directory.EnumerateFiles(WeaponsData(mod), "*.sbc", SearchOption.AllDirectories)))
                    foreach (Match m in DefinitionId.Matches(File.ReadAllText(file)))
                    {
                        if (Regex.IsMatch(m.Groups[1].Value, @"Enabled\s*=\s*""false""", RegexOptions.IgnoreCase))
                            continue;
                        string type = m.Groups[2].Value, subtype = m.Groups[3].Value;
                        ids.Add(type + "/" + subtype);
                        if (!bySubtype.TryGetValue(subtype, out var types))
                            bySubtype[subtype] = types = new HashSet<string>();
                        types.Add(type);
                    }
                return (ids, bySubtype);
            });

        static string Problem(string type, string subtype)
        {
            var (ids, bySubtype) = Weapons.Value;
            string id = type + "/" + subtype;
            if (ids.Contains(id) || Pending.Contains(id))
                return null;
            // Vanilla base blocks share the empty subtype across TypeIds, so only named subtypes can be under the wrong one.
            if (subtype.Length > 0 && bySubtype.TryGetValue(subtype, out var types))
                return id + " should be " + string.Join(" or ", types.OrderBy(t => t)) + "/" + subtype;
            return GunTypes.Contains(type) ? id + " is not in GVK_Weapons" : null;
        }

        [Fact]
        public void Prefab_weapons_are_GVK_weapon_mod_blocks()
        {
            var problems = new SortedSet<string>();
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "Content", "Data", "Prefabs"), "*.sbc"))
                foreach (Match m in PrefabBlock.Matches(File.ReadAllText(file)))
                {
                    var problem = Problem(m.Groups[1].Value, m.Groups[2].Value);
                    if (problem != null)
                        problems.Add(Path.GetFileNameWithoutExtension(file) + ": " + problem);
                }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        [Fact]
        public void Mes_content_names_weapons_by_their_weapon_mod_ids()
        {
            var problems = new SortedSet<string>();
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "Content", "Data", "Encounters"), "*.sbc", SearchOption.AllDirectories))
                foreach (Match m in TypedId.Matches(File.ReadAllText(file)))
                {
                    var problem = Problem(m.Groups[1].Value, m.Groups[2].Value);
                    if (problem != null)
                        problems.Add(Path.GetFileNameWithoutExtension(file) + ": " + problem);
                }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        // GVK-Replacer-NPCWeapons is a safety net for a prefab built with player weapons (GVK-Settings#694): every
        // weapon with an _NPC twin of the same TypeId needs its row, mapping to that twin and keeping the TypeId.
        [Fact]
        public void Weapons_replacer_has_a_row_for_every_player_weapon_with_an_NPC_twin()
        {
            var text = File.ReadAllText(Path.Combine(Root, "Content", "Data", "Encounters", "GVK-Universal-Replacement.sbc"));
            var body = Regex.Match(text, @"GVK-Replacer-NPCWeapons</SubtypeId>.*?<Description>(.*?)</Description>", RegexOptions.Singleline).Groups[1].Value;
            var olds = Regex.Matches(body, @"\[OldBlock:MyObjectBuilder_(\w+)/([^\]]*)\]").Cast<Match>().ToList();
            var news = Regex.Matches(body, @"\[NewBlock:MyObjectBuilder_(\w+)/([^\]]*)\]").Cast<Match>().ToList();
            Assert.True(olds.Count > 0 && olds.Count == news.Count, "GVK-Replacer-NPCWeapons has " + olds.Count + " OldBlock and " + news.Count + " NewBlock lines");

            var rows = new Dictionary<string, string>();
            for (int i = 0; i < olds.Count; i++)
                rows[olds[i].Groups[1].Value + "/" + olds[i].Groups[2].Value] = news[i].Groups[1].Value + "/" + news[i].Groups[2].Value;

            var problems = new SortedSet<string>();
            foreach (var id in Weapons.Value.Ids)
            {
                int slash = id.IndexOf('/');
                string type = id.Substring(0, slash), subtype = id.Substring(slash + 1);
                if (!subtype.EndsWith("_NPC", StringComparison.Ordinal))
                    continue;
                string player = type + "/" + subtype.Substring(0, subtype.Length - 4);
                if (!Weapons.Value.Ids.Contains(player))
                    continue;
                // The hidden legacy Sentinel, Avenger and Hurricane (GVK_Weapons) are only for old grids and blueprints; no prefab holds
                // them and the replacer has no row for them (hub GVK-Settings#869, #868, #876; owner: no backwards compatibility for NPC content).
                if (player == "LargeMissileTurret/SentinelTurret" || player == "ConveyorSorter/GVK_AvengerGatlingTurret" ||
                    player == "LargeMissileTurret/ARYXHurricaneCannon")
                    continue;
                if (!rows.TryGetValue(player, out var target))
                    problems.Add(player + " has no row, its twin is " + id);
                else if (target != id && !target.EndsWith("_NPC", StringComparison.Ordinal))
                    problems.Add(player + " maps to " + target + ", not its NPC twin " + id);
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }
    }
}
