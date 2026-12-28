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
[assembly: System.Reflection.AssemblyVersion("1.7.0.0")]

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
        public string CurrentFile = "";
        public DateTime LastChangeUtc = DateTime.MinValue;
    }

    public class TrayApp : ApplicationContext
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SystemParametersInfo(int action, int param, string value, int flags);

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
            return Lang.T("Famous works (Wikipedia)", "Διάσημα έργα (Wikipedia)");
        }

        public TrayApp()
        {
            cache = Path.Combine(dir, "cache");
            settingsFile = Path.Combine(dir, "settings.json");
            Directory.CreateDirectory(cache);
            try { if (File.Exists(settingsFile)) cfg = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(settingsFile)) ?? new Settings(); }
            catch (Exception e) { Log(e); }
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
            using (var b = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.Clear(Color.FromArgb(178, 134, 53));
                    g.FillRectangle(Brushes.MidnightBlue, 5, 5, 22, 22);
                    g.FillEllipse(Brushes.Gold, 17, 8, 7, 7);
                    g.FillPolygon(Brushes.SeaGreen, new[] { new Point(5, 27), new Point(14, 15), new Point(27, 27) });
                }
                return Icon.FromHandle(b.GetHicon());
            }
        }

        void Tick()
        {
            if (cfg.Paused || busy || DateTime.UtcNow < retryAfterUtc) return;
            if ((DateTime.UtcNow - cfg.LastChangeUtc).TotalMinutes >= cfg.Minutes) Next(false);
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
                m.Items.Add(Item(Lang.T("About this artwork", "Περισσότερα για το έργο"), delegate { if (cfg.Current.PageUrl.StartsWith("https://")) Process.Start(cfg.Current.PageUrl); }));
                m.Items.Add(Item(Lang.T("Save to my Pictures", "Κράτα το στις Εικόνες μου"), Keep));
                m.Items.Add(Item(Lang.T("Don't show this again", "Μην το ξαναδείξεις"), delegate { cfg.Blocked.Add(cfg.Current.Id); Next(true); }));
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

            var periods = Item(Lang.T("Periods", "Περίοδοι"), null);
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
                var it = Item(SourceLabel(k), delegate { Toggle(cfg.OffSources, key, SourceKeys.Length); }); it.Checked = !cfg.OffSources.Contains(key); src.DropDownItems.Add(it);
            }
            src.DropDownItems.Add(new ToolStripSeparator());
            src.DropDownItems.Add(Item(Lang.T("Test connection to sources", "Έλεγχος σύνδεσης με τις πηγές"), TestSources));
            m.Items.Add(src);

            var cap = Item(Lang.T("Caption on the image", "Λεζάντα πάνω στην εικόνα"), delegate { cfg.Caption = !cfg.Caption; Changed(); }); cap.Checked = cfg.Caption; m.Items.Add(cap);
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

        void Changed() { Save(); BuildMenu(); }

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

        void Next(bool manual)
        {
            if (busy) return;
            busy = true;
            var screen = Screen.PrimaryScreen.Bounds.Size;
            var periods = new List<Period>();
            foreach (var p in Catalog.Periods) if (!cfg.OffPeriods.Contains(p.Key)) periods.Add(p);
            var keys = new List<string>();
            foreach (var k in SourceKeys) if (!cfg.OffSources.Contains(k)) keys.Add(k);
            var skip = new HashSet<string>(cfg.Blocked);
            skip.UnionWith(cfg.Recent);
            bool caption = cfg.Caption;
            var blocked = new List<string>(cfg.Blocked);
            var current = cfg.Current == null ? "" : cfg.Current.Id;
            var outFile = Path.Combine(cache, DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".jpg");

            var t = new Thread(delegate()
            {
                Artwork found = null;
                for (int attempt = 0; attempt < 16 && found == null; attempt++)
                {
                    // a small collection can run out of unseen works: then allow repeats
                    if (attempt == 8) { skip = new HashSet<string>(blocked); skip.Add(current); }
                    try
                    {
                        var art = sources.Draw(sources.PickSource(keys), periods[rnd.Next(periods.Count)], skip);
                        if (art == null) continue;
                        Composer.Compose(Net.Get(art.ImageUrl), art, screen.Width, screen.Height, caption, outFile);
                        found = art;
                    }
                    catch (Exception e) { Log(e); Thread.Sleep(1000); }
                }
                ui.Post(delegate { Apply(found, outFile, manual); }, null);
            });
            t.IsBackground = true;
            t.Start();
        }

        void Apply(Artwork art, string file, bool manual)
        {
            busy = false;
            if (art == null)
            {
                retryAfterUtc = DateTime.UtcNow.AddMinutes(5);
                if (manual) Say(Lang.T("No new artwork found", "Δεν βρέθηκε νέο έργο"), Lang.T("Check your connection (Sources > Test connection).", "Έλεγξε τη σύνδεση (Πηγές > Έλεγχος σύνδεσης)."));
                Save(); BuildMenu();
                return;
            }
            try
            {
                SetWallpaper(file);
                cfg.Current = art; cfg.CurrentFile = file; cfg.LastChangeUtc = DateTime.UtcNow;
                cfg.Recent.Add(art.Id);
                while (cfg.Recent.Count > 1000) cfg.Recent.RemoveAt(0);
                Save(); BuildMenu(); Trim();
            }
            catch (Exception e) { Log(e); if (manual) Say(Lang.T("Wallpaper not changed", "Δεν άλλαξε η ταπετσαρία"), e.Message); }
        }

        static void SetWallpaper(string file)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
            {
                k.SetValue("WallpaperStyle", "10");
                k.SetValue("TileWallpaper", "0");
            }
            if (!SystemParametersInfo(20, 0, file, 3)) throw new System.ComponentModel.Win32Exception();
        }

        void Trim()
        {
            var files = Directory.GetFiles(cache, "*.jpg");
            Array.Sort(files);
            for (int i = 0; i < files.Length - 5; i++)
                if (files[i] != cfg.CurrentFile) try { File.Delete(files[i]); } catch (Exception e) { Log(e); }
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
                File.Copy(cfg.CurrentFile, Path.Combine(folder, name.Trim() + ".jpg"), true);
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
            try { File.WriteAllText(settingsFile, new JavaScriptSerializer().Serialize(cfg)); } catch (Exception e) { Log(e); }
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
            catch (IOException) { }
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
