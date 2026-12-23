using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace OverlayClock
{
    // The chosen time zone, kept in one small file. TVs often report a zone that isn't theirs,
    // so it can be set by hand. Without a choice the TV's own zone is used.
    internal sealed class ZoneSetting
    {
        private readonly string file;
        private volatile State state;

        private sealed class State
        {
            public TimeZoneInfo Zone;     // null: use Offset
            public TimeSpan Offset;
            public string Text;
        }

        public ZoneSetting(string file)
        {
            this.file = file;
            state = TvZone();
        }

        public string Description => state.Text;

        public DateTime Now(DateTime utc)
        {
            var s = state;
            return utc + (s.Zone?.GetUtcOffset(utc) ?? s.Offset);
        }

        // Throws if the file is there but can't be used; the TV's own zone then stays in place.
        public void Load()
        {
            if (!File.Exists(file)) return;
            var parts = File.ReadAllText(file).Trim().Split('|');
            if (parts.Length != 2 || !TryMake(parts[0], parts[1], out var made)) throw new FormatException("time zone file not understood");
            state = made;
        }

        // id: a name such as Europe/Berlin. offsetMinutes: used only if the TV doesn't know that name.
        public bool Set(string id, string offsetMinutes)
        {
            if (!TryMake(id, offsetMinutes, out var made)) return false;
            // Written next to the old file and moved, so a power cut can't leave half a file.
            File.WriteAllText(file + ".tmp", id + "|" + offsetMinutes);
            File.Move(file + ".tmp", file, true);
            state = made;
            return true;
        }

        public void Reset()
        {
            File.Delete(file);
            state = TvZone();
        }

        private static State TvZone() => new State { Zone = TimeZoneInfo.Local, Text = TimeZoneInfo.Local.Id + " (the TV's own setting)" };

        private static bool TryMake(string id, string offsetMinutes, out State made)
        {
            made = null;
            if (id == null || !Regex.IsMatch(id, @"\A[A-Za-z][A-Za-z0-9_+/-]{0,63}\z")) return false;
            if (!int.TryParse(offsetMinutes, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var minutes) || Math.Abs(minutes) > 14 * 60) return false;
            try { made = new State { Zone = TimeZoneInfo.FindSystemTimeZoneById(id), Text = id }; }
            catch (Exception e) when (e is TimeZoneNotFoundException || e is InvalidTimeZoneException || e is UnauthorizedAccessException || e is IOException)
            {
                var offset = TimeSpan.FromMinutes(minutes);
                made = new State { Offset = offset, Text = id + " as fixed UTC" + (minutes < 0 ? "-" : "+") + offset.ToString(@"hh\:mm") + " (this TV doesn't know the zone, so summer time won't follow by itself)" };
            }
            return true;
        }
    }
}
