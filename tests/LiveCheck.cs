// Calls the real sources. Run by the GitHub workflow; not part of the app.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using ArtWallpaper;

static class LiveCheck
{
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "uninstall-self")
        {
            Uninstaller.Start(args[1], System.Reflection.Assembly.GetExecutingAssembly().Location);
            return 0;
        }
        if (args.Length == 1 && args[0] == "uninstall-test") return UninstallTest();
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        var s = new Sources();
        int failed = 0;
        failed += Check("Met", () => s.Met("Van Gogh", new HashSet<string>()));
        failed += Check("Cleveland", () => s.Cleveland("Monet", new HashSet<string>()));
        failed += Check("Wikipedia", () => s.Wiki("The Starry Night", new HashSet<string>()));
        failed += Check("Rijksmuseum", () => s.Rijks("Johannes Vermeer", new HashSet<string>()));
        failed += Check("Greek", () => s.GreekWork(Works.Greek[0], new HashSet<string>()));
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
