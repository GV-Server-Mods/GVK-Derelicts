using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// A spawned or bought grid keeps the weapon settings saved in its prefab, so a flare launcher saved with
// "Target Projectiles" off never fires by itself (GVK-Settings#951).
namespace GVKDerelicts.Tests
{
    public class PrefabFlareLauncherTests
    {
        const string WeaponCoreKey = "75bbb4f5-4fb9-4230-beef-bb79c9811501";
        const int Projectiles = 11;
        static readonly string Root = FindRoot();

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Fact]
        public void Prefab_flare_launchers_keep_Target_Projectiles_on()
        {
            var off = new List<string>();
            int checkedLaunchers = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(Root, "Content", "Data"), "*.sbc", SearchOption.AllDirectories)
                .Where(f => File.ReadAllText(f).Contains("FlareLauncher")))
                foreach (var block in XDocument.Load(file).Descendants("MyObjectBuilder_CubeBlock"))
                {
                    var subtype = (string)block.Element("SubtypeName") ?? "";
                    if (!subtype.Contains("FlareLauncher"))
                        continue;
                    var saved = block.Descendants("item").FirstOrDefault(i => (string)i.Element("Key") == WeaponCoreKey);
                    if (saved == null)
                        continue; // Never saved: WeaponCore starts it with the option on
                    checkedLaunchers++;
                    // Exactly one Overrides message, so a changed WeaponCore layout fails here instead of passing
                    var overrides = Overrides(Convert.FromBase64String((string)saved.Element("Value"))).Single();
                    if (overrides.Any(f => f.Number == Projectiles && f.Varint == 0))
                        off.Add(Path.GetFileNameWithoutExtension(file) + ": " + subtype);
                }
            Assert.True(checkedLaunchers > 0, "no flare launcher with WeaponCore settings found in Content/Data");
            Assert.True(off.Count == 0, "Target Projectiles saved off:" + Environment.NewLine + string.Join(Environment.NewLine, off));
        }

        // WeaponCore's Overrides message is the one holding varint fields 26 and 27 (se-dev-mes wc_shootmode.py)
        static IEnumerable<List<(int Number, ulong? Varint)>> Overrides(byte[] message)
        {
            var fields = new List<(int Number, ulong? Varint)>();
            var nested = new List<byte[]>();
            int at = 0;
            while (at < message.Length)
            {
                if (!TryVarint(message, ref at, out var tag))
                    yield break;
                int number = (int)(tag >> 3), wire = (int)(tag & 7);
                ulong value = 0;
                if ((wire == 0 || wire == 2) && !TryVarint(message, ref at, out value))
                    yield break;
                int length = wire == 1 ? 8 : wire == 5 ? 4 : wire == 2 ? (int)Math.Min(value, int.MaxValue) : 0;
                if ((wire != 0 && wire != 1 && wire != 2 && wire != 5) || length > message.Length - at)
                    yield break; // Not a protobuf message (a string or other bytes field)
                if (wire == 2)
                    nested.Add(message.AsSpan(at, length).ToArray());
                fields.Add((number, wire == 0 ? value : (ulong?)null));
                at += length;
            }
            if (fields.Any(f => f.Number == 26 && f.Varint != null) && fields.Any(f => f.Number == 27 && f.Varint != null))
                yield return fields;
            foreach (var found in nested.SelectMany(Overrides))
                yield return found;
        }

        static bool TryVarint(byte[] bytes, ref int at, out ulong value)
        {
            value = 0;
            for (int shift = 0; shift < 64 && at < bytes.Length; shift += 7)
            {
                byte next = bytes[at++];
                value |= (ulong)(next & 0x7F) << shift;
                if (next < 0x80)
                    return true;
            }
            return false;
        }
    }
}
