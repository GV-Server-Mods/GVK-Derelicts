using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

// Every weapon a prefab places or MES content names must be a block a GVK weapon mod defines, under the TypeId it defines.
// A prefab block whose TypeId/SubtypeId pair has no definition passes MES's manipulations untouched, and the game then
// swaps in the definition with the same subtype and drops the block's name (GVK-Settings#674); a subtype with no
// definition at all spawns as a hole. The weapon mods are GVK_Weapons and Kharak Arsenal (the public weapons mod with the
// player weapons that left GVK_Weapons, GVK-Settings#864), read from the copies setk.ini loads (its [mods] extra entries).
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

        static readonly string[] WeaponMods = { "GVK_Weapons", "Kharak-Arsenal" };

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
            return GunTypes.Contains(type) ? id + " is not in GVK_Weapons or Kharak Arsenal" : null;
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
    }
}
