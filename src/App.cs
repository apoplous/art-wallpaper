using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Kadraki")]
[assembly: System.Reflection.AssemblyProduct("Kadraki")]
[assembly: System.Reflection.AssemblyVersion("1.11.0.0")]

namespace Kadraki
{
    public class Settings
    {
        public int Minutes = 60;
        public bool Caption = true;
        public bool Paused = false;
        public string Language = "en";
        public List<string> OffPeriods = new List<string>();
        public List<string> OffSources = new List<string>();
        public List<string> Blocked = new List<string>();
        public List<string> Recent = new List<string>();
        public Artwork Current;
        public string Room = "";                                // "" everything, a key from Rooms, or "wall"
        public List<Artwork> Wall = new List<Artwork>();        // the user's own choice
        public bool Evening = false;
        public bool ForEveryone = false;                        // only works that suit any company
        public string CurrentFile = "", CurrentSource = "", Look = "";
        public List<string> CurrentFiles = new List<string>();
        public DateTime LastChangeUtc = DateTime.MinValue;
    }

    public class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kadraki");
        readonly string cache, settingsFile;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly SynchronizationContext ui;
        readonly Random rnd = new Random();
        readonly Sources sources = new Sources();
        Settings cfg = new Settings();
        bool busy;
        DateTime retryAfterUtc = DateTime.MinValue;

        static readonly string[] SourceKeys = { "met", "cleveland", "wiki", "rijks", "greek" };
        static string SourceLabel(int i)
        {
            if (i == 0) return Lang.T("Metropolitan Museum (New York)", "Metropolitan Museum (Νέα Υόρκη)");
            if (i == 1) return "Cleveland Museum of Art";
            if (i == 3) return Lang.T("Rijksmuseum (Amsterdam)", "Rijksmuseum (Άμστερνταμ)");
            if (i == 4) return Lang.T("Greek painters (Wikimedia)", "Έλληνες ζωγράφοι (Wikimedia)");
            return Lang.T("Works on Wikipedia", "Έργα από τη Wikipedia");
        }

        public TrayApp()
        {
            cache = Path.Combine(dir, "cache");
            settingsFile = Path.Combine(dir, "settings.json");
            Directory.CreateDirectory(cache);
            foreach (var f in new[] { settingsFile, settingsFile + ".bak" }) // the copy serves if the file was cut short
                try { if (File.Exists(f)) { cfg = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(f)); if (cfg != null) break; } }
                catch (Exception e) { Log(e); }
            if (cfg == null) cfg = new Settings();
            if (cfg.Room != "wall" && Array.IndexOf(RoomKeys, cfg.Room) < 0) cfg.Room = "";   // a room that no longer exists
            // after an upgrade from Art Wallpaper the current image lives in the new cache
            if (!string.IsNullOrEmpty(cfg.CurrentFile) && !File.Exists(cfg.CurrentFile)) cfg.CurrentFile = Path.Combine(cache, Path.GetFileName(cfg.CurrentFile));

            if (SynchronizationContext.Current == null) SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            ui = SynchronizationContext.Current;

            tray.Icon = MakeIcon();
            tray.Visible = true;
            tray.DoubleClick += delegate { Next(true); };
            BuildMenu();
            timer.Interval = 20000;
            timer.Tick += delegate { Tick(); };
            timer.Start();
            if (cfg.Current == null) Next(true); else Tick();
        }

        static Icon MakeIcon()
        {
            var own = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("kadraki.ico");
            if (own != null) using (own) return new Icon(own, SystemInformation.SmallIconSize);
            return SystemIcons.Application;
        }

        void Tick()
        {
            if (busy) return;
            if (cfg.Current != null && Look() != cfg.Look && Redraw()) return;
            if (cfg.Paused || DateTime.UtcNow < retryAfterUtc) return;
            if ((DateTime.UtcNow - cfg.LastChangeUtc).TotalMinutes >= cfg.Minutes) Next(false);
        }

        static bool IsEvening() { int h = DateTime.Now.Hour; return h >= 20 || h < 7; }

        // Everything that affects how the current painting is drawn. When it changes, the painting is drawn again.
        string Look()
        {
            var s = (cfg.Caption ? "c" + cfg.Language : "") + (cfg.Evening && IsEvening() ? " dim" : "");
            foreach (var x in Screen.AllScreens) s += " " + Desktop.Key(x.Bounds.Size);
            return s;
        }

        static readonly string[] RoomKeys = { "m", "greek", "s", "f", "w", "p", "l", "c", "n" };
        static string RoomLabel(string key)
        {
            switch (key)
            {
                case "s": return Lang.T("Sea", "Θάλασσα");
                case "f": return Lang.T("Forest and fields", "Δάσος και εξοχή");
                case "w": return Lang.T("Winter", "Χειμώνας");
                case "m": return Lang.T("Famous works", "Διάσημα έργα");
                case "p": return Lang.T("Portraits", "Πορτρέτα");
                case "l": return Lang.T("Flowers and still lifes", "Λουλούδια και νεκρές φύσεις");
                case "c": return Lang.T("Cities", "Πόλεις");
                case "n": return Lang.T("Night", "Νύχτα");
                case "greek": return Lang.T("Greek painters", "Έλληνες ζωγράφοι");
                case "wall": return Lang.T("My wall", "Ο τοίχος μου");
            }
            return Lang.T("Everything", "Όλα");
        }
        void Enter(string room) { cfg.Room = room; Changed(); Next(true); }

        // The museums' own collections are not looked through by anyone, so with this on only the chosen works are used.
        // My wall stays as it is: the user picked it.
        void ToggleEveryone()
        {
            cfg.ForEveryone = !cfg.ForEveryone;
            Changed();
            if (cfg.ForEveryone && cfg.Room != "wall" && cfg.Current != null && !Sources.Room("", true).Contains(cfg.Current.Id)) Next(true);
        }

        int OnWall(string id) { return cfg.Wall.FindIndex(w => w.Id == id); }
        void ToggleWall()
        {
            int i = OnWall(cfg.Current.Id);
            if (i >= 0) cfg.Wall.RemoveAt(i); else cfg.Wall.Add(cfg.Current);
            if (cfg.Wall.Count == 0 && cfg.Room == "wall") cfg.Room = "";
            Changed();
        }

        static ToolStripMenuItem Item(string text, Action click)
        {
            var i = new ToolStripMenuItem(text);
            if (click != null) i.Click += delegate { click(); };
            return i;
        }

        void BuildMenu()
        {
            Lang.Greek = cfg.Language == "el";
            tray.Text = Lang.T("Kadraki – art on your desktop", "Kadraki – τέχνη στην επιφάνεια εργασίας");
            var m = new ContextMenuStrip();
            if (cfg.Current != null)
            {
                var head = Item(Short(cfg.Current.Caption()), null); head.Enabled = false; m.Items.Add(head);
                if (!string.IsNullOrEmpty(cfg.Current.StoryEn)) m.Items.Add(Item(Lang.T("The story", "Η ιστορία του"), Tell));
                var wall = Item(Lang.T("On my wall", "Στον τοίχο μου"), ToggleWall); wall.Checked = OnWall(cfg.Current.Id) >= 0; m.Items.Add(wall);
                m.Items.Add(Item(Lang.T("Web page of the artwork", "Η σελίδα του έργου"), delegate { if (cfg.Current.PageUrl.StartsWith("https://")) Process.Start(cfg.Current.PageUrl); }));
                m.Items.Add(Item(Lang.T("Save to my Pictures", "Κράτα το στις Εικόνες μου"), Keep));
                m.Items.Add(Item(Lang.T("Don't show this again", "Μην το ξαναδείξεις"), delegate { cfg.Blocked.Add(cfg.Current.Id); int i = OnWall(cfg.Current.Id); if (i >= 0) ToggleWall(); Save(); Next(true); }));
                m.Items.Add(new ToolStripSeparator());
            }
            m.Items.Add(Item(Lang.T("Next artwork", "Επόμενο έργο"), delegate { Next(true); }));
            var pause = Item(Lang.T("Pause automatic change", "Παύση αυτόματης αλλαγής"), delegate { cfg.Paused = !cfg.Paused; Changed(); }); pause.Checked = cfg.Paused; m.Items.Add(pause);

            var every = Item(Lang.T("Change every", "Αλλαγή κάθε"), null);
            int[] mins = { 15, 30, 60, 180, 360, 1440 };
            string[] labels = { Lang.T("15 minutes", "15 λεπτά"), Lang.T("30 minutes", "30 λεπτά"), Lang.T("1 hour", "1 ώρα"), Lang.T("3 hours", "3 ώρες"), Lang.T("6 hours", "6 ώρες"), Lang.T("1 day", "1 ημέρα") };
            for (int k = 0; k < mins.Length; k++)
            {
                int v = mins[k];
                var it = Item(labels[k], delegate { cfg.Minutes = v; Changed(); }); it.Checked = cfg.Minutes == v; every.DropDownItems.Add(it);
            }
            var custom = Item(Array.IndexOf(mins, cfg.Minutes) < 0 ? Lang.T("Custom (now " + cfg.Minutes + " minutes)…", "Άλλο (τώρα " + cfg.Minutes + " λεπτά)…") : Lang.T("Custom…", "Άλλο…"), AskMinutes);
            custom.Checked = Array.IndexOf(mins, cfg.Minutes) < 0; every.DropDownItems.Add(custom);
            m.Items.Add(every);

            var rooms = Item(Lang.T("Room", "Αίθουσα") + ": " + RoomLabel(cfg.Room), null);
            var keys = new List<string> { "" }; keys.AddRange(RoomKeys); keys.Add("wall");
            foreach (var r in keys)
            {
                var room = r;
                var it = Item(RoomLabel(room) + (room == "wall" ? " (" + cfg.Wall.Count + ")" : ""), delegate { Enter(room); });
                it.Checked = cfg.Room == room; it.Enabled = room != "wall" || cfg.Wall.Count > 0;
                rooms.DropDownItems.Add(it);
                if (room == "") rooms.DropDownItems.Add(new ToolStripSeparator());
            }
            m.Items.Add(rooms);
            var all = Item(Lang.T("Only works suitable for everyone", "Μόνο έργα κατάλληλα για όλους"), ToggleEveryone); all.Checked = cfg.ForEveryone; m.Items.Add(all);

            var periods = Item(Lang.T("Periods", "Περίοδοι"), null);
            periods.Enabled = cfg.Room == "" && !cfg.ForEveryone;   // a room is a fixed choice of works
            foreach (var p in Catalog.Periods)
            {
                var key = p.Key;
                var it = Item(p.Label, delegate { Toggle(cfg.OffPeriods, key, Catalog.Periods.Length); }); it.Checked = !cfg.OffPeriods.Contains(key); periods.DropDownItems.Add(it);
            }
            m.Items.Add(periods);
            var src = Item(Lang.T("Sources", "Πηγές"), null);
            for (int k = 0; k < SourceKeys.Length; k++)
            {
                var key = SourceKeys[k];
                var it = Item(SourceLabel(k), delegate { Toggle(cfg.OffSources, key, SourceKeys.Length); }); it.Checked = !cfg.OffSources.Contains(key); it.Enabled = cfg.Room == "" && !cfg.ForEveryone; src.DropDownItems.Add(it);
            }
            src.DropDownItems.Add(new ToolStripSeparator());
            src.DropDownItems.Add(Item(Lang.T("Test connection to sources", "Έλεγχος σύνδεσης με τις πηγές"), TestSources));
            m.Items.Add(src);

            var cap = Item(Lang.T("Caption on the image", "Λεζάντα πάνω στην εικόνα"), delegate { cfg.Caption = !cfg.Caption; Changed(); }); cap.Checked = cfg.Caption; m.Items.Add(cap);
            var eve = Item(Lang.T("Dimmer in the evening (20:00 – 7:00)", "Πιο χαμηλά το βράδυ (20:00 – 7:00)"), delegate { cfg.Evening = !cfg.Evening; Changed(); }); eve.Checked = cfg.Evening; m.Items.Add(eve);
            var start = Item(Lang.T("Start with Windows", "Εκκίνηση μαζί με τα Windows"), delegate { SetAutostart(!Autostart()); BuildMenu(); }); start.Checked = Autostart(); m.Items.Add(start);
            var language = Item("Language / Γλώσσα", null);
            string[] codes = { "en", "el" }, names = { "English", "Ελληνικά" };
            for (int k = 0; k < codes.Length; k++)
            {
                var code = codes[k];
                var it = Item(names[k], delegate { cfg.Language = code; Changed(); }); it.Checked = (code == "el") == Lang.Greek; language.DropDownItems.Add(it);
            }
            m.Items.Add(language);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item(Lang.T("Uninstall…", "Απεγκατάσταση…"), Uninstall));
            m.Items.Add(Item(Lang.T("Exit Kadraki", "Έξοδος από το Kadraki"), delegate { tray.Visible = false; ExitThread(); }));
            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = m;
            // not disposed here: the click that rebuilt the menu may still be running inside it
            if (old != null) ui.Post(delegate { old.Dispose(); }, null);
        }

        static string Short(string s) { return (s.Length > 70 ? s.Substring(0, 69) + "…" : s).Replace("&", "&&"); }

        void Toggle(List<string> off, string key, int total)
        {
            if (!off.Remove(key) && off.Count < total - 1) off.Add(key);   // at least one stays on
            Changed();
        }

        void Changed() { Save(); BuildMenu(); Tick(); }

        void AskMinutes()
        {
            using (var f = new Form { Text = Lang.T("Change interval", "Διάστημα αλλαγής"), ClientSize = new Size(260, 90), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false, MinimizeBox = false })
            {
                var l = new Label { Text = Lang.T("Minutes (5 – 10080):", "Λεπτά (5 – 10080):"), Left = 12, Top = 16, Width = 140 };
                var n = new NumericUpDown { Left = 160, Top = 13, Width = 85, Minimum = 5, Maximum = 10080 };
                n.Value = Math.Max(5, Math.Min(10080, cfg.Minutes));
                var ok = new Button { Text = "OK", Left = 170, Top = 52, DialogResult = DialogResult.OK };
                f.Controls.AddRange(new Control[] { l, n, ok });
                f.AcceptButton = ok;
                if (f.ShowDialog() == DialogResult.OK) { cfg.Minutes = (int)n.Value; Changed(); }
            }
        }

        void Say(string title, string text)
        {
            tray.ShowBalloonTip(5000, title, text.Length == 0 ? " " : text, ToolTipIcon.Info);
        }

        class Drawing { public string Main, Source, Look; public List<string> Files = new List<string>(); public Dictionary<string, string> BySize = new Dictionary<string, string>(); }

        // What the drawing thread needs to know, read on the interface thread.
        Func<Artwork, byte[], string, Drawing> Painter()
        {
            var primary = Screen.PrimaryScreen.Bounds.Size;
            var sizes = new List<Size> { primary };
            foreach (var s in Desktop.Screens()) if (!sizes.Contains(s.Value)) sizes.Add(s.Value);
            bool caption = cfg.Caption, dim = cfg.Evening && IsEvening();
            var look = Look();
            return delegate(Artwork art, byte[] bytes, string source)
            {
                var d = new Drawing { Look = look, Source = source };
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmssfff");
                foreach (var s in sizes)
                {
                    var f = Path.Combine(cache, stamp + "_" + Desktop.Key(s) + ".jpg");
                    Composer.Compose(bytes, art, s.Width, s.Height, caption, f, dim);
                    d.Files.Add(f); d.BySize[Desktop.Key(s)] = f;
                    if (d.Main == null) d.Main = f;
                }
                if (source == null) { d.Source = Path.Combine(cache, stamp + ".original"); File.WriteAllBytes(d.Source, bytes); }
                return d;
            };
        }

        // The same painting again, after a change of screen, caption, language or hour. False if its original is not kept.
        bool Redraw()
        {
            if (string.IsNullOrEmpty(cfg.CurrentSource) || !File.Exists(cfg.CurrentSource)) return false;
            busy = true;
            var art = cfg.Current; var source = cfg.CurrentSource; var paint = Painter(); var look = Look();
            var t = new Thread(delegate()
            {
                Drawing d = null;
                try { d = paint(art, File.ReadAllBytes(source), source); } catch (Exception e) { Log(e); }
                ui.Post(delegate
                {
                    busy = false;
                    cfg.Look = look;   // also after a failure, so that it is not tried again and again
                    if (d != null) try { Hang(d); } catch (Exception e) { Log(e); }
                    Save(); Trim();
                }, null);
            });
            t.IsBackground = true;
            t.Start();
            return true;
        }

        void Next(bool manual)
        {
            if (busy) return;
            busy = true;
            int longest = 0;
            foreach (var s in Screen.AllScreens) longest = Math.Max(longest, Math.Max(s.Bounds.Width, s.Bounds.Height));
            Sources.Pixels = longest > 1920 ? 3840 : 1920;
            var paint = Painter();
            var periods = new List<Period>();
            foreach (var p in Catalog.Periods) if (!cfg.OffPeriods.Contains(p.Key)) periods.Add(p);
            var keys = new List<string>();
            foreach (var k in SourceKeys) if (!cfg.OffSources.Contains(k)) keys.Add(k);
            var skip = new HashSet<string>(cfg.Blocked);
            skip.UnionWith(cfg.Recent);
            var blocked = new HashSet<string>(cfg.Blocked);
            var recent = new List<string>(cfg.Recent);
            var current = cfg.Current == null ? "" : cfg.Current.Id;
            var room = cfg.Room == "wall" && cfg.Wall.Count == 0 ? "" : cfg.Room;
            var wall = new List<Artwork>(cfg.Wall);
            bool everyone = cfg.ForEveryone;

            var t = new Thread(delegate()
            {
                Artwork found = null; Drawing drawn = null;
                var not = new HashSet<string>(blocked); not.Add(current);
                var ids = room == "wall" ? wall.ConvertAll(w => w.Id) : room == "" && !everyone ? null : Sources.Room(room, everyone);
                if (ids != null && ids.Count == 1) not.Remove(ids[0]);
                for (int attempt = 0; attempt < 16 && found == null; attempt++)
                {
                    // a small collection can run out of unseen works: then allow repeats
                    if (attempt == 8) { skip = new HashSet<string>(blocked); skip.Add(current); }
                    try
                    {
                        Artwork art;
                        if (ids == null) art = sources.Draw(sources.PickSource(keys), periods[rnd.Next(periods.Count)], skip);
                        else
                        {
                            var id = sources.PickFresh(ids, recent, not);
                            if (id == null) break;
                            not.Add(id);   // if it fails, try another one
                            art = room == "wall" ? wall.Find(w => w.Id == id) : sources.ById(id);
                        }
                        if (art == null) continue;
                        drawn = paint(art, Net.Get(art.ImageUrl), null);
                        found = art;
                    }
                    catch (Exception e) { Log(e); Thread.Sleep(1000); }
                }
                ui.Post(delegate { Apply(found, drawn, manual); }, null);
            });
            t.IsBackground = true;
            t.Start();
        }

        void Hang(Drawing d)
        {
            Desktop.Set(d.BySize, d.Main);
            cfg.CurrentFile = d.Main; cfg.CurrentFiles = d.Files; cfg.CurrentSource = d.Source; cfg.Look = d.Look;
        }

        void Apply(Artwork art, Drawing d, bool manual)
        {
            busy = false;
            if (art == null)
            {
                retryAfterUtc = DateTime.UtcNow.AddMinutes(5);
                if (manual) Say(Lang.T("No new artwork found", "Δεν βρέθηκε νέο έργο"), Lang.T("Check your connection (Sources > Test connection).", "Έλεγξε τη σύνδεση (Πηγές > Έλεγχος σύνδεσης)."));
                Save(); BuildMenu(); Trim();
                return;
            }
            try
            {
                Hang(d);
                cfg.Current = art; cfg.LastChangeUtc = DateTime.UtcNow;
                cfg.Recent.Remove(art.Id); cfg.Recent.Add(art.Id);
                while (cfg.Recent.Count > 1000) cfg.Recent.RemoveAt(0);
                Save(); BuildMenu(); Trim();
            }
            catch (Exception e)
            {
                Log(e);
                retryAfterUtc = DateTime.UtcNow.AddHours(1);   // Windows refused; without a pause this would download over and over
                Trim();
                if (manual) Say(Lang.T("Wallpaper not changed", "Δεν άλλαξε η ταπετσαρία"), e.Message);
            }
        }

        // Keeps only what is on the desktop now.
        void Trim()
        {
            foreach (var f in Directory.GetFiles(cache))
                if (f != cfg.CurrentFile && f != cfg.CurrentSource && !cfg.CurrentFiles.Contains(f)) try { File.Delete(f); } catch (Exception e) { Log(e); }
        }

        void Tell()
        {
            var art = cfg.Current;
            var t = new Thread(delegate()
            {
                string[] story = null;
                try { story = Sources.Story(art); } catch (Exception e) { Log(e); }
                ui.Post(delegate { ShowStory(art, story); }, null);
            });
            t.IsBackground = true;
            t.Start();
        }

        Form storyForm;
        void ShowStory(Artwork art, string[] story)
        {
            if (story == null) { Say(Lang.T("No story found", "Δεν βρέθηκε ιστορία"), art.Caption()); return; }
            if (storyForm != null) storyForm.Close();
            var paper = Color.FromArgb(239, 234, 225); var ink = Color.FromArgb(29, 26, 23);
            var f = storyForm = new Form { Text = "Kadraki", BackColor = paper, ForeColor = ink, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen, Icon = tray.Icon, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TopMost = true };
            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(28, 24, 28, 24) };
            int width = Math.Min(560, Screen.PrimaryScreen.WorkingArea.Width - 120);
            var big = new Font("Georgia", 17); var normal = new Font("Segoe UI", 11);
            Func<string, Font, int, Label> line = (text, font, gap) => new Label { Text = text, Font = font, AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(0, 0, 0, gap), UseMnemonic = false };
            box.Controls.Add(line(art.ShownTitle(), big, 4));
            var rest = art.Caption(); int dash = rest.IndexOf(" — ", StringComparison.Ordinal);
            if (dash > 0) box.Controls.Add(line(rest.Substring(dash + 3), normal, 16));
            box.Controls.Add(line(story[0], normal, 16));
            var link = new LinkLabel { Text = Lang.T("Read more on Wikipedia", "Περισσότερα στη Βικιπαίδεια") + " (CC BY-SA)", Font = normal, AutoSize = true, LinkColor = ink, Margin = new Padding(0) };
            link.LinkClicked += delegate { Process.Start(story[1]); };
            box.Controls.Add(link);
            f.Controls.Add(box);
            f.KeyPreview = true;
            f.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) f.Close(); };
            f.FormClosed += delegate { big.Dispose(); normal.Dispose(); if (storyForm == f) storyForm = null; f.Dispose(); };
            f.Show();
            f.Activate();
        }

        void Keep()
        {
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Lang.T("Artworks", "Έργα τέχνης"));
                Directory.CreateDirectory(folder);
                var name = cfg.Current.Caption();
                foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
                if (name.Length > 120) name = name.Substring(0, 120);
                // the painting itself, without the background and the caption
                bool original = !string.IsNullOrEmpty(cfg.CurrentSource) && File.Exists(cfg.CurrentSource);
                var from = original ? cfg.CurrentSource : cfg.CurrentFile;
                string kind = ".jpg";
                using (var s = File.OpenRead(from)) if (s.ReadByte() == 0x89) kind = ".png";
                File.Copy(from, Path.Combine(folder, name.Trim().TrimEnd('.') + kind), true);
                Say(Lang.T("Saved", "Αποθηκεύτηκε"), folder);
            }
            catch (Exception e) { Log(e); Say(Lang.T("Not saved", "Δεν αποθηκεύτηκε"), e.Message); }
        }

        void TestSources()
        {
            var t = new Thread(delegate()
            {
                var report = new StringBuilder();
                for (int k = 0; k < SourceKeys.Length; k++)
                {
                    string result = Lang.T("returned no artwork", "δεν επέστρεψε έργο");
                    try
                    {
                        var a = SourceKeys[k] == "met" ? sources.Met("Van Gogh", new HashSet<string>())
                              : SourceKeys[k] == "cleveland" ? sources.Cleveland("Monet", new HashSet<string>())
                              : SourceKeys[k] == "wiki" ? sources.Wiki("The Starry Night", new HashSet<string>())
                              : SourceKeys[k] == "rijks" ? sources.Rijks("Johannes Vermeer", new HashSet<string>())
                              : sources.GreekWork(Works.Greek[0], new HashSet<string>());
                        if (a != null) { Net.Get(a.ImageUrl); result = "OK"; }
                    }
                    catch (Exception e) { Log(e); result = e.Message; }
                    report.AppendLine(SourceLabel(k) + ": " + result);
                }
                ui.Post(delegate { MessageBox.Show(report.ToString(), Lang.T("Connection test", "Έλεγχος σύνδεσης")); }, null);
            });
            t.IsBackground = true;
            t.Start();
        }

        void Uninstall()
        {
            var text = Lang.T("Remove Kadraki and its settings from this computer?\n\nArtworks you saved to Pictures are kept. The current wallpaper stays until you change it.",
                              "Να αφαιρεθεί το Kadraki και οι ρυθμίσεις του από τον υπολογιστή;\n\nΤα έργα που αποθήκευσες στις Εικόνες μένουν. Η τωρινή ταπετσαρία μένει μέχρι να την αλλάξεις.");
            if (MessageBox.Show(text, Lang.T("Uninstall Kadraki", "Απεγκατάσταση Kadraki"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            timer.Stop();
            try { Uninstaller.Start(dir, Application.ExecutablePath); }
            catch (Exception e) { Log(e); timer.Start(); MessageBox.Show(e.Message, Lang.T("Uninstall failed", "Η απεγκατάσταση απέτυχε")); return; }
            tray.Visible = false;
            ExitThread();
        }

        static bool Autostart()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Kadraki") != null;
        }
        static void SetAutostart(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue("Kadraki", "\"" + Application.ExecutablePath + "\""); else k.DeleteValue("Kadraki", false);
        }

        void Save()
        {
            try
            {
                // written aside first, so that a power cut cannot leave half a file
                File.WriteAllText(settingsFile + ".new", new JavaScriptSerializer().Serialize(cfg));
                if (File.Exists(settingsFile)) File.Replace(settingsFile + ".new", settingsFile, settingsFile + ".bak");
                else File.Move(settingsFile + ".new", settingsFile);
            }
            catch (Exception e) { Log(e); }
        }

        // Local error log only; it is never sent anywhere.
        void Log(Exception e)
        {
            try
            {
                var f = Path.Combine(dir, "errors.log");
                if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("s") + "  " + e.Message + Environment.NewLine);
            }
            catch (Exception) { } // a log that cannot be written must not stop the app
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        // Takes over from an installation under the former name: stops it, keeps its settings and autostart choice.
        static void Upgrade()
        {
            try
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var oldDir = Path.Combine(local, "ArtWallpaper");
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    bool autostart = k != null && k.GetValue("ArtWallpaper") != null;
                    if (!autostart && !Directory.Exists(oldDir)) return;
                    foreach (var p in Process.GetProcesses())
                        if (p.ProcessName == "ArtWallpaper" || p.ProcessName.StartsWith("ArtWallpaper_v"))
                            try { p.Kill(); p.WaitForExit(5000); } catch (Exception) { } // already gone
                    if (autostart)
                    {
                        k.SetValue("Kadraki", "\"" + Application.ExecutablePath + "\"");
                        k.DeleteValue("ArtWallpaper", false);
                    }
                }
                Migration.MoveData(oldDir, Path.Combine(local, "Kadraki"));
            }
            catch (Exception) { } // the app still starts, with default settings at worst
        }

        [STAThread]
        static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, "Kadraki.SingleInstance", out first))
            {
                if (!first) return;
                SetProcessDPIAware();   // real screen pixels, not scaled ones
                Upgrade();
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
                Application.EnableVisualStyles();
                Application.Run(new TrayApp());
            }
        }
    }
}
