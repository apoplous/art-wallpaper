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
        Probe("https://collectionapi.metmuseum.org/public/collection/v1.1/search?hasImages=true&artistOrCulture=true&medium=Paintings&offset=0&limit=100&q=Monet");
        Probe("https://collectionapi.metmuseum.org/public/collection/v1.1/search?hasImages=true&medium=Paintings&offset=0&limit=20&q=Monet");
        Probe("https://collectionapi.metmuseum.org/public/collection/v1.1/search?q=Monet&offset=0&limit=20");
        Probe("https://collectionapi.metmuseum.org/public/collection/v1/objects/437127");
        // All famous titles in two requests, to spot ones without a free image.
        var all = new List<string>();
        foreach (var p in Catalog.Periods) all.AddRange(p.Famous);
        for (int i = 0; i < all.Count; i += 40)
        {
            var batch = all.GetRange(i, Math.Min(40, all.Count - i));
            Thread.Sleep(10000);
            Probe("https://en.wikipedia.org/w/api.php?action=query&format=json&redirects=1&prop=pageimages&piprop=name&pilimit=50&pilicense=free&titles=" + Uri.EscapeDataString(string.Join("|", batch.ToArray())));
        }
        return failed;
    }

    static void Probe(string url)
    {
        try
        {
            var text = System.Text.Encoding.UTF8.GetString(Net.Get(url));
            Console.WriteLine("PROBE " + url.Substring(0, Math.Min(150, url.Length)) + " -> " + (text.Length > 3000 ? text.Substring(0, 3000) : text));
        }
        catch (Exception e) { Console.WriteLine("PROBE " + url + " -> ERROR " + e.Message); }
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
