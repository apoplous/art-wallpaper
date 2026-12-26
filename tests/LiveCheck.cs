// Calls the real sources. Run by the GitHub workflow; not part of the app.
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using ArtWallpaper;

static class LiveCheck
{
    static int Main()
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        var s = new Sources();
        int failed = 0;
        failed += Check("Met", () => s.Met("Monet", new HashSet<string>()));
        failed += Check("Cleveland", () => s.Cleveland("Monet", new HashSet<string>()));
        failed += Check("Wikipedia", () => s.Wiki("The Starry Night", new HashSet<string>()));
        foreach (var p in Catalog.Periods)
            foreach (var title in p.Famous)
            {
                try { if (s.Wiki(title, new HashSet<string>()) == null) Console.WriteLine("NO FREE IMAGE: " + title); }
                catch (Exception e) { Console.WriteLine("ERROR: " + title + ": " + e.Message); }
                Thread.Sleep(500);
            }
        return failed;
    }

    static int Check(string name, Func<Artwork> get)
    {
        try
        {
            var a = get();
            if (a == null) { Console.WriteLine("FAIL " + name + ": no artwork"); return 1; }
            var bytes = Net.Get(a.ImageUrl);
            Composer.Compose(bytes, a, 1920, 1080, true, name + ".jpg");
            Console.WriteLine("OK " + name + ": " + a.Caption() + " (" + bytes.Length + " bytes)");
            return 0;
        }
        catch (Exception e) { Console.WriteLine("FAIL " + name + ": " + e.Message); return 1; }
    }
}
