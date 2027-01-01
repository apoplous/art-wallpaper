// Calls the real sources. Run by the GitHub workflow; not part of the app.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using Kadraki;

static class LiveCheck
{
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "uninstall-self")
        {
            Uninstaller.Start(args[1], System.Reflection.Assembly.GetExecutingAssembly().Location);
            return 0;
        }
        if (args.Length == 1 && args[0] == "uninstall-test") return NamesTest() + MigrationTest() + UninstallTest();
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        var s = new Sources();
        int failed = 0;
        failed += Check("Met", () => s.Met("Van Gogh", new HashSet<string>()));
        failed += Check("Cleveland", () => s.Cleveland("Monet", new HashSet<string>()));
        failed += Check("Wikipedia", () => s.Wiki("The Starry Night", new HashSet<string>()));
        failed += Check("Rijksmuseum", () => s.Rijks("Johannes Vermeer", new HashSet<string>()));
        failed += Check("Greek", () => s.GreekWork(Works.Greek[0], new HashSet<string>()));
        foreach (var room in new[] { "m", "greek" })
        {
            var ids = Sources.Room(room);
            failed += Check("Room " + room + " (" + ids.Count + ")", () => s.ById(s.PickFresh(ids, new List<string>(), new List<string>())));
            Thread.Sleep(2000);
        }
        failed += Articles();
        failed += Stories(s);
        foreach (var period in Catalog.Periods)
        {
            var copy = period;
            failed += Check("Famous " + copy.LabelEn, () =>
            {
                for (int n = 0; n < 5; n++) { var a = s.Draw("wiki", copy, new HashSet<string>()); if (a != null) return a; Thread.Sleep(2000); }
                return null;
            });
            Thread.Sleep(3000);
        }
        return failed;
    }

    static int NamesTest()
    {
        bool ok = !Sources.ArtistMatches("Raphaelle Peale", "Raphael") && !Sources.ArtistMatches("Attributed to Titian", "Titian")
            && !Sources.ArtistMatches("Charles Yardley Turner", "Joseph Mallord William Turner")
            && Sources.ArtistMatches("Raphael (Raffaello Sanzio or Santi)", "Raphael") && Sources.ArtistMatches("Rembrandt van Rijn (Dutch, 1606–1669)", "Rembrandt")
            && Sources.ArtistMatches("Pieter Bruegel the Elder", "Bruegel") && Sources.ArtistMatches("Jean François Millet", "Jean-François Millet")
            && Sources.ArtistMatches("Goya (Francisco de Goya y Lucientes)", "Goya") && Sources.ArtistMatches("Georges de La Tour", "La Tour");
        foreach (var e in Works.Famous) if (e.Split('|').Length != 5 || e.Split('|')[2].Length == 0) { Console.WriteLine("no painter: " + e); ok = false; }
        // nothing marked "x", and nothing outside the chosen works, may pass as suitable for everyone
        var every = new HashSet<string>(Sources.Room("", true));
        foreach (var e in Works.Famous) { var f = e.Split('|'); if (every.Contains("wiki:" + f[1]) != (f[4].Length > 0 && !f[4].Contains("x"))) { Console.WriteLine("everyone: " + e); ok = false; } }
        foreach (var e in Works.More) { var f = e.Split('|'); if (f.Length != 6 || f[2].Length == 0 || every.Contains("file:" + f[1]) != (f[5].Length > 0 && !f[5].Contains("x"))) { Console.WriteLine("more: " + e); ok = false; } }
        foreach (var e in Works.Greek) { var f = e.Split('|'); if (every.Contains("greek:" + f[0]) == f[5].Contains("x")) { Console.WriteLine("everyone: " + e); ok = false; } }
        foreach (var r in new[] { "m", "greek" }) foreach (var id in Sources.Room(r, true)) if (!every.Contains(id)) { Console.WriteLine("room " + r + ": " + id); ok = false; }
        Console.WriteLine("for everyone: " + every.Count);
        Console.WriteLine((ok ? "OK" : "FAIL") + " names");
        return ok ? 0 : 1;
    }

    // Every work on the list should have its own article with a free picture. Asks for 50 at a time.
    static int Articles()
    {
        int bad = 0;
        var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        var owner = new Dictionary<string, string>();
        for (int i = 0; i < Works.Famous.Length; i += 50)
        {
            var titles = new List<string>();
            for (int n = i; n < Math.Min(i + 50, Works.Famous.Length); n++) titles.Add(Works.Famous[n].Split('|')[1]);
            try
            {
                var url = "https://en.wikipedia.org/w/api.php?action=query&format=json&redirects=1&prop=pageimages&piprop=thumbnail%7Cname&pilicense=free&pilimit=50&pithumbsize=500&titles=" + Uri.EscapeDataString(string.Join("|", titles));
                var q = (Dictionary<string, object>)((Dictionary<string, object>)js.DeserializeObject(System.Text.Encoding.UTF8.GetString(Net.Get(url))))["query"];
                var to = new Dictionary<string, string>();
                foreach (var kind in new[] { "normalized", "redirects" })
                    if (q.ContainsKey(kind)) foreach (Dictionary<string, object> r in (object[])q[kind]) to[(string)r["from"]] = (string)r["to"];
                var picture = new Dictionary<string, string>();
                foreach (Dictionary<string, object> p in ((Dictionary<string, object>)q["pages"]).Values) picture[(string)p["title"]] = p.ContainsKey("thumbnail") && p.ContainsKey("pageimage") ? (string)p["pageimage"] : null;
                foreach (var t in titles)
                {
                    var end = t; string next;
                    for (int hop = 0; hop < 4 && to.TryGetValue(end, out next); hop++) end = next;
                    string file;
                    if (!picture.TryGetValue(end, out file) || file == null) { Console.WriteLine("NO PICTURE: " + t + " -> " + end); bad++; }
                    else if (owner.ContainsKey(end)) { Console.WriteLine("TWICE: " + t + " = " + owner[end]); bad++; }
                    else
                    {
                        owner[end] = t;
                        // the name of the file tells when it is a photograph of a room, a detail or a collage, and not the painting
                        Console.WriteLine("FILE " + Works.Famous[i + titles.IndexOf(t)].Split('|')[4] + "|" + t + "|" + file);
                    }
                }
            }
            catch (Exception x) { Console.WriteLine("FAIL articles from " + i + ": " + x.Message); bad++; }
            Thread.Sleep(1500);
        }
        bad += Files();
        Console.WriteLine((bad == 0 ? "OK" : "FAIL") + " articles, problems: " + bad);
        return bad;
    }

    // Every file without an article must exist on Wikimedia Commons, be free, large enough and not a narrow strip.
    static int Files()
    {
        int bad = 0;
        for (int i = 0; i < Works.More.Length; i += 50)
        {
            var names = new List<string>();
            for (int n = i; n < Math.Min(i + 50, Works.More.Length); n++) names.Add("File:" + Works.More[n].Split('|')[1]);
            try
            {
                var q = Net.O(Net.Json("https://commons.wikimedia.org/w/api.php?action=query&format=json&prop=imageinfo&iiprop=size%7Cextmetadata&iiextmetadatafilter=LicenseShortName&titles=" + Uri.EscapeDataString(string.Join("|", names))), "query");
                int seen = 0;
                foreach (var page in ((IDictionary<string, object>)Net.O(q, "pages")).Values)
                {
                    seen++;
                    var info = Net.L(Net.O(page, "imageinfo")); var why = "";
                    if (info.Count == 0) why = "missing";
                    else
                    {
                        int w = int.Parse(Net.S(info[0], "width")), h = int.Parse(Net.S(info[0], "height"));
                        var licence = Net.S(Net.O(Net.O(info[0], "extmetadata"), "LicenseShortName"), "value");
                        if (licence != "Public domain" && licence != "CC0") why = "licence " + licence;
                        else if (Math.Max(w, h) < 1400) why = "small " + w + "x" + h;
                        else if (w > 3 * h || h > 3 * w) why = "strip " + w + "x" + h;
                    }
                    if (why.Length > 0) { Console.WriteLine("BAD FILE|" + Net.S(page, "title") + "|" + why); bad++; }
                }
                if (seen != names.Count) { Console.WriteLine("FAIL files from " + i + ": " + seen + " answers for " + names.Count); bad++; }
            }
            catch (Exception x) { Console.WriteLine("FAIL files from " + i + ": " + x.Message); bad++; }
            Thread.Sleep(1500);
        }
        return bad;
    }

    // Every Greek painter should have a story in at least one language.
    static int Stories(Sources s)
    {
        int failed = 0;
        var seen = new HashSet<string>();
        var list = new List<Artwork> { new Artwork { Title = "Girl with a Pearl Earring", StoryEn = "Girl with a Pearl Earring", StoryEl = "Το κορίτσι με το μαργαριταρένιο σκουλαρίκι" } };
        foreach (var e in Works.Greek) { var f = e.Split('|'); if (seen.Add(f[1])) list.Add(new Artwork { Title = f[1], StoryEn = f[1], StoryEl = f[2] }); }
        foreach (var a in list)
            foreach (var greek in new[] { false, true })
            {
                Lang.Greek = greek;
                string[] r = null; string error = "";
                try { r = Sources.Story(a); } catch (Exception x) { error = x.Message; }
                Console.WriteLine((r == null ? "FAIL" : "OK") + " Story " + (greek ? "el " : "en ") + a.Title + ": " + (r == null ? error : r[1] + " " + r[0].Substring(0, Math.Min(60, r[0].Length))));
                if (r == null) failed++;
                Thread.Sleep(500);
            }
        Lang.Greek = false;
        return failed;
    }

    // Settings and cached images must survive the rename from Art Wallpaper.
    static int MigrationTest()
    {
        var root = Path.Combine(Path.GetTempPath(), "kadraki migration " + Guid.NewGuid().ToString("N"));
        var oldDir = Path.Combine(root, "old");
        var newDir = Path.Combine(root, "new");
        Directory.CreateDirectory(Path.Combine(oldDir, "cache"));
        File.WriteAllText(Path.Combine(oldDir, "settings.json"), "{\"Minutes\":180}");
        File.WriteAllText(Path.Combine(oldDir, "cache", "a.jpg"), "x");
        Migration.MoveData(oldDir, newDir);
        bool ok = !Directory.Exists(oldDir) && File.ReadAllText(Path.Combine(newDir, "settings.json")).Contains("180")
            && File.Exists(Path.Combine(newDir, "cache", "a.jpg"));
        Directory.Delete(root, true);
        Console.WriteLine((ok ? "OK" : "FAIL") + " migration");
        return ok ? 0 : 1;
    }

    // Uninstalls a copy of this program from a folder with awkward characters and checks nothing is left.
    static int UninstallTest()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw test & %TEMP% ! Ω " + Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "data");
        Directory.CreateDirectory(Path.Combine(data, "cache"));
        File.WriteAllText(Path.Combine(data, "settings.json"), "{}");
        var exe = Path.Combine(root, "copy.exe");
        File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, exe);
        var p = new ProcessStartInfo(exe, "uninstall-self \"" + data + "\"");
        p.UseShellExecute = false;
        Process.Start(p).WaitForExit();
        Thread.Sleep(10000);
        bool ok = !File.Exists(exe) && !Directory.Exists(data);
        Console.WriteLine((ok ? "OK" : "FAIL") + " uninstall");
        return ok ? 0 : 1;
    }

    static int Check(string name, Func<Artwork> get)
    {
        try
        {
            var a = get();
            if (a == null) { Console.WriteLine("FAIL " + name + ": no artwork"); return 1; }
            var bytes = Net.Get(a.ImageUrl);
            Composer.Compose(bytes, a, 1920, 1080, true, name.Replace(":", "") + ".jpg");
            Console.WriteLine("OK " + name + ": " + a.Caption() + " (" + bytes.Length + " bytes)");
            return 0;
        }
        catch (Exception e) { Console.WriteLine("FAIL " + name + ": " + e.Message); return 1; }
    }
}
