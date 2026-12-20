using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Xml.Serialization;

namespace TalkTimer
{
    public enum Target { Show, Speaker, Both, Device }
    public class Options
    {
        public int Duration = 600, Opacity = 40, Interval = 60, Pulse = 3,
            Warn = 60, Critical = 10, Limit = 120, Width = 218, Font = 46;
        public bool PauseAway, Chime, HoldZero, Hidden, Login;
        public bool Auto = true, Standby = true, LocalScan = true;
        public Target Target;
        public Avoidance Avoid = Avoidance.Move;
        public int FadeOpacity = 18;
        public bool SplitAlpha=true;
        // Older versions wrote ReturnHome=true even if the user never opted in.
        [XmlElement("ReturnToStart")] public bool ReturnHome;
        public int MoveGapSeconds=1;
        public int Panel=30, Ink=55, MinPanel=5, MinInk=25;
        public bool LayerDefaultsSet;
        public void UpgradeDisplay()
        {
            if (LayerDefaultsSet) return;
            // Keep non-default global alpha choices when importing a 1.2 profile.
            if (Opacity!=40) { Panel=Math.Max(1,Opacity*3/4); Ink=Math.Min(100,Opacity+15); }
            if (FadeOpacity!=18) { MinPanel=Math.Max(1,FadeOpacity/3); MinInk=Math.Min(Ink,FadeOpacity+7); }
            LayerDefaultsSet=true;
        }
        public string Device = "";
        public double X = .97, Y = .05;
        public Options Copy() { return (Options)MemberwiseClone(); }
    }

    public static class Output
    {
        // Names are logical Windows displays. Cloned outputs count as a single display.
        public static string[] Select(Options o, string[] devices, string primary, string show, bool presenting)
        {
            bool located = devices.Contains(show);
            if (o.Target == Target.Device)
                return new[] { devices.Contains(o.Device) ? o.Device : primary };
            string audience = located ? show : primary;
            if (o.Target == Target.Show) return new[] { audience };
            string other = audience != primary ? primary : devices.FirstOrDefault(d => d != audience);
            if (o.Target == Target.Both)
                return other == null ? new[] { audience } : new[] { audience, other };
            if (devices.Length < 2 || (presenting && !located)) return new string[0];
            return new[] { located ? other : primary };
        }
    }

    public class Talk
    {
        public string Key;
        public long Start, Used, LeftAt = -1;
        public int Duration;
        public bool Paused, InShow, AutoPaused, Ended, Pending, Alerted;

        public long Remaining(long now)
        {
            return Duration * 1000L - Used - (Paused || AutoPaused || Ended ? 0 : Math.Max(0, now - Start));
        }

        public void SetPaused(long now, bool manual, bool automatic)
        {
            Used = Duration * 1000L - Remaining(now);
            Start = now;
            Paused = manual;
            AutoPaused = automatic;
        }

        public bool Alert(long now)
        {
            if (Pending || Ended || Alerted || Remaining(now) > 0) return false;
            return Alerted = true;
        }
    }

    public class Book
    {
        public const string Manual = "*";
        public Options Settings = new Options();
        public List<Talk> Talks = new List<Talk>();
        public string Focus = "";
        public long SavedAt;

        public Talk Find(string key)
        {
            return Talks.Find(t => String.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
        }
        public Talk Current { get { return Find(Focus); } }

        public void Begin(string key, long now, bool showing)
        {
            Talks.Remove(Find(key));
            Focus = key;
            Talks.Add(new Talk { Key = key, Duration = Settings.Duration, Start = now, InShow = showing });
        }

        public void End()
        {
            Talk t = Current;
            if (t == null) return;
            // Suppress automatic restart for the remainder of this slide show.
            if (t.InShow) { t.Ended = true; t.Pending = false; }
            else Talks.Remove(t);
        }

        // Only complete, successful observations reach this method. Foreground loss is not an exit.
        public void Observe(long now, string editor, IList<string> shows, string preferred)
        {
            if (!Settings.Auto) return;
            var active = new HashSet<string>(shows, StringComparer.OrdinalIgnoreCase);
            foreach (Talk t in Talks.ToArray())
            {
                if (!t.InShow || active.Contains(t.Key)) continue;
                if (t.Ended) { Talks.Remove(t); continue; }
                t.InShow = false;
                t.LeftAt = now;
                t.SetPaused(now, t.Paused, Settings.PauseAway);
            }
            foreach (string key in active)
            {
                Talk t = Find(key);
                if (t == null) { Begin(key, now, true); continue; }
                if (t.InShow) continue;
                t.InShow = true;
                if (t.LeftAt >= 0 && Settings.Limit > 0 && now - t.LeftAt > Settings.Limit * 1000L)
                    t.Pending = true;
                else if (!t.Pending)
                    t.SetPaused(now, t.Paused, false);
            }
            if (active.Count > 0)
                Focus = active.Contains(preferred) ? preferred : active.Contains(Focus) ? Focus : shows[0];
            else if (Find(Manual) != null && Focus == Manual) return;
            else if (!String.IsNullOrEmpty(editor)) Focus = editor;
            else if (Current == null || Current.Ended) Focus = "";
            else if (Focus != Manual && Current.LeftAt >= 0 && Settings.Limit > 0 && now - Current.LeftAt > Settings.Limit * 1000L)
                Focus = "";
            // Keep the most recent inactive sessions for explicit recovery, bound local history.
            foreach (Talk old in Talks.Where(t => !t.InShow && t.Key != Focus && t.Key != Manual)
                                      .OrderByDescending(t => t.LeftAt).Skip(16).ToArray())
                Talks.Remove(old);
        }

        public void Resolve(long now)
        {
            Talk t = Current;
            t.Pending = false;
            t.SetPaused(now, t.Paused, false);
        }

        // If a show disappeared while the app was down, last checkpoint is the best known exit.
        public void Recover(long now, IList<string> shows)
        {
            foreach (Talk t in Talks.ToArray())
            {
                if (!t.InShow) continue;
                if (shows.Contains(t.Key, StringComparer.OrdinalIgnoreCase) &&
                    (Settings.Limit == 0 || now - SavedAt <= Settings.Limit * 1000L)) continue;
                if (t.Ended) { Talks.Remove(t); continue; }
                t.InShow = false;
                t.LeftAt = SavedAt;
                t.SetPaused(SavedAt, t.Paused, Settings.PauseAway);
            }
        }
    }

    public enum Tone { Normal, Warning, Critical, Due, Over }
    public class Face
    {
        public string Digits;
        public int Alpha;
        public bool Pulse;
        public Tone Tone;
        public static Face At(long ms, Options o, int initialSeconds=0)
        {
            bool over = ms <= -1000 && !o.HoldZero;
            long seconds = over ? -ms / 1000 : Math.Max(0, (ms + 999) / 1000);
            var tone = over ? Tone.Over : ms <= 0 ? Tone.Due :
                ms <= o.Critical * 1000L ? Tone.Critical : ms <= o.Warn * 1000L ? Tone.Warning : Tone.Normal;
            long period = o.Interval * 1000L;
            bool pulse = period > 0 && ms > 0 && (period - ms % period) % period < o.Pulse * 1000L;
            // Starting at 10:00 is not a crossed minute. The initial three-second
            // pulse would otherwise end just after the first avoidance decision.
            if (pulse && initialSeconds>0 && initialSeconds*1000L%period==0 &&
                ms>initialSeconds*1000L-o.Pulse*1000L) pulse=false;
            return new Face {
                Tone = tone, Pulse = pulse, Alpha = pulse || tone != Tone.Normal ? 100 : o.Opacity,
                Digits = (over ? "+" : "") + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00")
            };
        }
    }

    public class Storage
    {
        readonly string file;
        readonly XmlSerializer xml = new XmlSerializer(typeof(Book));
        public Storage(string folder)
        {
            Directory.CreateDirectory(folder);
            file = Path.Combine(folder, "timer.xml");
        }
        public Book Read()
        {
            foreach (string name in new[] { file, file + ".bak" })
            {
                try { using (var stream = File.OpenRead(name)) return (Book)xml.Deserialize(stream); }
                catch (IOException) { }
                catch (InvalidOperationException) { }
            }
            return new Book();
        }
        public void Write(Book b, long now)
        {
            b.SavedAt = now;
            using (var stream = File.Create(file + ".tmp")) xml.Serialize(stream, b);
            if (File.Exists(file)) File.Replace(file + ".tmp", file, file + ".bak");
            else File.Move(file + ".tmp", file);
        }
    }
}
