using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TalkTimer
{
    internal class Snapshot
    {
        public bool ProtectedActive;
        public string Editor = "", Preferred = "", Source = "等待 PowerPoint";
        public List<string> Shows = new List<string>();
        public Dictionary<string,string> Devices = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string,SlideMarker> Pages = new Dictionary<string,SlideMarker>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string,SlideMap> Maps = new Dictionary<string,SlideMap>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string,long> Handles = new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
    }

    internal class WindowInfo
    {
        public string Title, Device;
        public bool Show, Front, ProtectedHost;
        public static bool Protected(string title)
        {
            return title!=null && (title.Contains("受保护的视图") || title.Contains("受保护视图") ||
                title.IndexOf("Protected View",StringComparison.OrdinalIgnoreCase)>=0);
        }
        public long Handle;
        public int Pid;
        public string Identity { get { return Pid + "/" + Handle; } }

        public static string Name(string title)
        {
            string text = Regex.Replace(title ?? "", @"^(?:Microsoft )?PowerPoint.*?\s[-–—]\s", "", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\s[-–—]\s(?:Microsoft )?PowerPoint.*$", "", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\s*[\[【](?:只读|兼容模式|受保护的?视图|Read-Only|Compatibility Mode|Protected View)[\]】]", "", RegexOptions.IgnoreCase);
            return Regex.Replace(text.Trim(' ','[',']','*','【','】'), @"\.(ppt[xm]?|pps[xm]?)$", "", RegexOptions.IgnoreCase).Trim();
        }
        public static bool Matches(string key, string title)
        {
            string name = Name(title);
            return name.Length > 0 && String.Equals(Name(key.Split('\\','/','|').Last()), name, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Run on the UI thread. A fallback identity is provisional until Office supplies a path.
    internal class Detection
    {
        string protectedKey="";
        public bool HasProtectedEditor { get { return protectedKey!=""; } }
        readonly Dictionary<string,string> showTitles=new Dictionary<string,string>();
        readonly Dictionary<string,string> names = new Dictionary<string,string>();
        public Snapshot Merge(Book book, WindowInfo[] windows, Snapshot office)
        {
            var s = new Snapshot();
            var editors = windows.Where(w=>!w.Show).OrderByDescending(w=>w.Front).ToArray();
            var shows = windows.Where(w=>w.Show).OrderByDescending(w=>w.Front).ToArray();
            foreach (string id in names.Keys.Where(k=>!windows.Any(w=>w.Identity==k)).ToArray())
            { names.Remove(id); showTitles.Remove(id); }
            foreach (var w in shows)
            {
                string prior;
                string title=WindowInfo.Name(w.Title);
                if (showTitles.TryGetValue(w.Identity,out prior) && prior!=title && title!="" && prior!="") names.Remove(w.Identity);
                showTitles[w.Identity]=title;
            }
            string editor = office==null ? "" : office.Editor;
            foreach (WindowInfo w in editors)
            {
                string old;
                if (!names.TryGetValue(w.Identity,out old) || !WindowInfo.Matches(old,w.Title))
                    names[w.Identity]="PPT#"+w.Identity+"|"+WindowInfo.Name(w.Title);
                if (WindowInfo.Matches(editor,w.Title) && (editors.Length==1 || w.Front))
                    Bind(book,w.Identity,editor);
            }
            s.Editor = editor!="" ? editor : editors.Length>0 ? names[editors[0].Identity] : "";
            var protectedEditors=editors.Where(w=>WindowInfo.Protected(w.Title)).ToArray();
            if (protectedEditors.Length>0)
            {
                var active=protectedEditors.FirstOrDefault(w=>w.Front);
                if (active!=null || protectedEditors.Length==1)
                {
                    var selected=active ?? protectedEditors[0];
                    protectedKey=names[selected.Identity];
                    if (selected.Front || editors.Length==1) s.Editor=protectedKey;
                }
            }
            else if (office!=null && office.ProtectedActive && s.Editor!="") protectedKey=s.Editor;
            else if (shows.Length==0) protectedKey="";
            if (office!=null && office.Shows.Count>0)
            {
                foreach (var w in shows)
                {
                    string key=office.Shows.FirstOrDefault(k=>office.Handles.ContainsKey(k) && office.Handles[k]==w.Handle);
                    if (key==null && shows.Length==1 && office.Shows.Count==1 &&
                        !office.Handles.ContainsKey(office.Shows[0])) key=office.Shows[0];
                    if (key==null) continue;
                    Bind(book,w.Identity,key);
                    if (!office.Handles.ContainsKey(key)) office.Handles[key]=w.Handle;
                    if (!office.Devices.ContainsKey(key)) office.Devices[key]=w.Device;
                    var match=editors.Where(e=>e.Pid==w.Pid && WindowInfo.Matches(key,e.Title)).ToArray();
                    if (match.Length==1) Bind(book,match[0].Identity,key);
                }
                if (office.Source=="等待 PowerPoint") office.Source="Office 已连接";
                return office;
            }
            foreach (WindowInfo w in shows)
            {
                string key;
                if (!names.TryGetValue(w.Identity,out key))
                {
                    var match=editors.Where(e=>WindowInfo.Matches(e.Title,w.Title)).ToArray();
                    if (match.Length==1) key=names[match[0].Identity];
                    else if (WindowInfo.Matches(s.Editor,w.Title)) key=s.Editor;
                    else if (protectedKey!="" && (w.ProtectedHost || WindowInfo.Matches(protectedKey,w.Title) ||
                             String.IsNullOrWhiteSpace(w.Title) || WindowInfo.Name(w.Title)=="PowerPoint")) key=protectedKey;
                    else if (editors.Length==1 && editors[0].Pid==w.Pid &&
                             (String.IsNullOrEmpty(w.Title) || w.Title.IndexOf("PowerPoint",StringComparison.OrdinalIgnoreCase)>=0 &&
                              w.Title.IndexOf(" - ",StringComparison.Ordinal)<0)) key=s.Editor;
                    else key="PPT#"+w.Pid+"|"+WindowInfo.Name(w.Title);
                    names[w.Identity]=key;
                }
                if (!s.Shows.Contains(key)) s.Shows.Add(key);
                s.Devices[key]=w.Device;
                s.Handles[key]=w.Handle;
                if (w.Front) s.Preferred=key;
            }
            if (s.Shows.Count>0 || (editor=="" && editors.Length>0)) s.Source="窗口识别";
            else if (editor!="") s.Source="Office 已连接";
            if (protectedKey!="" && (s.Shows.Contains(protectedKey) || s.Editor==protectedKey)) s.Source="受保护视图 · 窗口识别";
            return s;
        }

        void Bind(Book book,string id,string path)
        {
            string old;
            if (names.TryGetValue(id,out old) && old.StartsWith("PPT#") && old!=path)
            {
                var t=book.Find(old);
                if (t!=null)
                {
                    if (book.Find(path)==null) t.Key=path;
                    else book.Talks.Remove(t);
                }
                if (book.Focus==old) book.Focus=path;
                if (protectedKey==old) protectedKey=path;
            }
            names[id]=path;
        }
    }
}
