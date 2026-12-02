// Trophy list for the launcher, read at run time from the player's own game: the names, descriptions and icons from
// sce_sys\trophy2\trophy00.ucp of their converted game or dump, the unlocks and counters from AnyKyty's records in
// Output\anykyty\_trophy (<user>_<service label>.txt: "<trophy id> <tick>", .stats.txt: "<stat id> <value>").
// Nothing of the game is part of this program. License: GPL-2.0-only (see LICENSE).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace PlayroomNative
{
    sealed class TrophyEntry
    {
        public int Id;
        public char Grade = 'B';          // P, G, S or B
        public bool Hidden;
        public string Name = "", Detail = "";
        public long? StatId;
        public ulong? Target;
        public ulong? Progress;
        public DateTime? Unlocked;        // local time
    }

    sealed class TrophyBook
    {
        public string Title = "";
        public readonly List<TrophyEntry> Trophies = new List<TrophyEntry>();
        byte[] ucp;
        Dictionary<string, KeyValuePair<long, long>> files;

        public int UnlockedCount { get { return Trophies.Count(t => t.Unlocked.HasValue); } }

        // The microseconds since 0001-01-01 that AnyKyty stores, like the PS5's own clock ticks.
        static DateTime FromTick(ulong tick)
        {
            return new DateTime((long)Math.Min(tick, (ulong)(DateTime.MaxValue.Ticks / 10)) * 10, DateTimeKind.Utc).ToLocalTime();
        }

        public static string PackagePath(string dumpDir)
        {
            var places = new List<string> { Path.Combine(Game.GameDir, "app0", "sce_sys", "trophy2", "trophy00.ucp") };
            var dump = (dumpDir ?? "").Trim().Trim('"');
            if (dump.Length > 0 && Directory.Exists(dump)) places.Add(Path.Combine(dump, "sce_sys", "trophy2", "trophy00.ucp"));
            return places.FirstOrDefault(File.Exists);
        }

        // languageCode: the launcher's language (en, it, ru, fr, es). Returns null without the game's trophy file.
        public static TrophyBook Load(string dumpDir, string languageCode)
        {
            var path = PackagePath(dumpDir);
            if (path == null) return null;
            var book = new TrophyBook { ucp = File.ReadAllBytes(path) };
            book.files = ReadToc(book.ucp);
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var conf = json.Deserialize<Dictionary<string, object>>(book.Text("tropconf.json"));
            var tags = new List<string>();
            switch (languageCode)
            {
                case "it": tags.Add("it-IT"); break;
                case "ru": tags.Add("ru-RU"); break;
                case "fr": tags.Add("fr-FR"); break;
                case "es": tags.Add("es-ES"); break;
            }
            tags.Add("en-US");
            object fallback;
            if (conf.TryGetValue("defaultLanguage", out fallback)) tags.Add(System.Convert.ToString(fallback));
            var metaName = tags.Select(tag => "tropmeta_" + tag + ".json").FirstOrDefault(book.files.ContainsKey);
            var names = new Dictionary<int, Dictionary<string, object>>();
            if (metaName != null)
            {
                var meta = json.Deserialize<Dictionary<string, object>>(book.Text(metaName));
                var metadata = (Dictionary<string, object>)meta["metadata"];
                book.Title = System.Convert.ToString(((Dictionary<string, object>)metadata["titleMetadata"])["name"]);
                foreach (Dictionary<string, object> text in (System.Collections.ArrayList)metadata["trophyMetadata"])
                    names[Id(text["id"])] = text;
            }
            foreach (Dictionary<string, object> definition in (System.Collections.ArrayList)conf["trophies"])
            {
                var entry = new TrophyEntry { Id = Id(definition["id"]) };
                object value;
                if (definition.TryGetValue("grade", out value) && System.Convert.ToString(value).Length == 1) entry.Grade = System.Convert.ToString(value)[0];
                entry.Hidden = definition.TryGetValue("hidden", out value) && value is bool && (bool)value;
                if (definition.TryGetValue("unlockCondition", out value) && value is Dictionary<string, object>)
                {
                    var condition = (Dictionary<string, object>)value;
                    object stat, target;
                    long statId;
                    ulong targetValue;
                    if (condition.TryGetValue("udsStatId", out stat) && long.TryParse(System.Convert.ToString(stat, CultureInfo.InvariantCulture), out statId)) entry.StatId = statId;
                    if (condition.TryGetValue("targetValue", out target) && ulong.TryParse(System.Convert.ToString(target, CultureInfo.InvariantCulture), out targetValue)) entry.Target = targetValue;
                }
                Dictionary<string, object> text;
                if (names.TryGetValue(entry.Id, out text))
                {
                    if (text.TryGetValue("name", out value)) entry.Name = System.Convert.ToString(value);
                    if (text.TryGetValue("detail", out value)) entry.Detail = System.Convert.ToString(value);
                }
                book.Trophies.Add(entry);
            }
            book.ReadRecords();
            return book;
        }

        // The record of the player: one per user and service label; the one with the most unlocks. Null without any.
        public static string RecordPath()
        {
            var folder = Path.Combine(Game.GameDir, "_trophy");
            if (!Directory.Exists(folder)) return null;
            return Directory.GetFiles(folder, "*.txt").Where(f => !f.EndsWith(".stats.txt", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => SafeLines(f).Length).FirstOrDefault();
        }

        // The unlocked trophy ids of a record and their ticks.
        public static Dictionary<int, ulong> ReadUnlocks(string record)
        {
            var unlocks = new Dictionary<int, ulong>();
            if (record == null) return unlocks;
            foreach (var line in SafeLines(record))
            {
                var parts = line.Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries);
                int id;
                ulong tick;
                if (parts.Length >= 2 && int.TryParse(parts[0], out id) && ulong.TryParse(parts[1], out tick)) unlocks[id] = tick;
            }
            return unlocks;
        }

        public TrophyEntry Find(int id)
        {
            return Trophies.FirstOrDefault(t => t.Id == id);
        }

        void ReadRecords()
        {
            var record = RecordPath();
            var records = record == null ? new List<string>() : new List<string> { record };
            var unlocks = new Dictionary<int, ulong>();
            var stats = new Dictionary<long, ulong>();
            if (records.Count > 0)
            {
                foreach (var line in SafeLines(records[0]))
                {
                    var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    int id;
                    ulong tick;
                    if (parts.Length >= 2 && int.TryParse(parts[0], out id) && ulong.TryParse(parts[1], out tick)) unlocks[id] = tick;
                }
                var statsPath = records[0].Substring(0, records[0].Length - 4) + ".stats.txt";
                foreach (var line in SafeLines(statsPath))
                {
                    var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    long id;
                    ulong value;
                    if (parts.Length >= 2 && long.TryParse(parts[0], out id) && ulong.TryParse(parts[1], out value)) stats[id] = value;
                }
            }
            foreach (var trophy in Trophies)
            {
                ulong tick;
                if (unlocks.TryGetValue(trophy.Id, out tick)) trophy.Unlocked = FromTick(tick);
                ulong value;
                if (trophy.StatId.HasValue && stats.TryGetValue(trophy.StatId.Value, out value)) trophy.Progress = value;
            }
        }

        static string[] SafeLines(string path)
        {
            try { return File.Exists(path) ? File.ReadAllLines(path) : new string[0]; } catch (Exception) { return new string[0]; }
        }

        // The trophy's icon, 64 x 64; null when the package has none.
        public Image LoadIcon(int id)
        {
            KeyValuePair<long, long> place;
            if (!files.TryGetValue("trop" + id.ToString("0000", CultureInfo.InvariantCulture) + ".png", out place)) return null;
            try
            {
                using (var stream = new MemoryStream(ucp, (int)place.Key, (int)place.Value, false))
                using (var image = Image.FromStream(stream))
                {
                    var icon = new Bitmap(64, 64);
                    using (var g = Graphics.FromImage(icon))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(image, 0, 0, 64, 64);
                    }
                    return icon;
                }
            }
            catch (Exception) { return null; }
        }

        string Text(string name)
        {
            var place = files[name];
            return Encoding.UTF8.GetString(ucp, (int)place.Key, (int)place.Value);
        }

        static int Id(object value)
        {
            return int.Parse(System.Convert.ToString(value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        static ulong BigEndian(byte[] data, long offset, int size)
        {
            ulong value = 0;
            for (int index = 0; index < size; ++index) value = (value << 8) | data[offset + index];
            return value;
        }

        // The UCP container: a big-endian header with a table of 64-byte entries (32-byte name, offset, length).
        static Dictionary<string, KeyValuePair<long, long>> ReadToc(byte[] data)
        {
            if (data.Length < 0x40 || BigEndian(data, 0, 4) != 0xB228C60Au) throw new InvalidDataException("not a trophy package");
            var size = (long)Math.Min(BigEndian(data, 8, 8), (ulong)data.Length);
            var count = (long)BigEndian(data, 0x10, 4);
            var toc = (long)BigEndian(data, 0x14, 4);
            if (count > 4096 || toc + 0x20 + count * 0x40 > size) throw new InvalidDataException("damaged trophy package");
            var result = new Dictionary<string, KeyValuePair<long, long>>(StringComparer.Ordinal);
            for (long index = 0; index < count; ++index)
            {
                var entry = toc + 0x20 + index * 0x40;
                int length = 0;
                while (length < 0x20 && data[entry + length] != 0) ++length;
                var name = Encoding.ASCII.GetString(data, (int)entry, length);
                var offset = (long)BigEndian(data, entry + 0x20, 8);
                var bytes = (long)BigEndian(data, entry + 0x28, 8);
                if (offset < 0 || bytes < 0 || offset + bytes > size) continue;
                result[name] = new KeyValuePair<long, long>(offset, bytes);
            }
            return result;
        }
    }
}
