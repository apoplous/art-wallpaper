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
        foreach (var id in new[] { "437104", "437133", "438435", "436535", "436121", "437980" })
        {
            try
            {
                var o = Net.Json("https://collectionapi.metmuseum.org/public/collection/v1/objects/" + id);
                Console.WriteLine("PROBE " + id + " pd=" + Net.S(o, "isPublicDomain") + " img=" + Net.S(o, "primaryImage") + " | " + Net.S(o, "artistDisplayName") + " | " + Net.S(o, "title"));
            }
            catch (Exception e) { Console.WriteLine("PROBE " + id + " ERROR " + e.Message); }
            Thread.Sleep(1000);
        }
        var all = new List<string>();
        all.AddRange(new[] { "Ophelia (Millais)", "Composition VII", "Composition 8", "White on White", "Fate of the Animals", "Victory Boogie Woogie",
            "The Dance of Life", "Black Circle (Malevich)", "Tableau I", "The Yellow Cow", "Improvisation 28", "Castle and Sun", "Blue Horse I", "The Tower of Blue Horses", "Nude Descending a Staircase, No. 2", "I and the Village" });
        for (int i = 0; i < all.Count; i += 40)
        {
            var batch = all.GetRange(i, Math.Min(40, all.Count - i));
            Thread.Sleep(10000);
            try
            {
                var r = Net.Json("https://en.wikipedia.org/w/api.php?action=query&format=json&redirects=1&prop=pageimages&piprop=name&pilimit=50&pilicense=free&titles=" + Uri.EscapeDataString(string.Join("|", batch.ToArray())));
                var pages = (IDictionary<string, object>)Net.O(Net.O(r, "query"), "pages");
                foreach (var page in pages.Values)
                    if (Net.S(page, "pageimage").Length == 0) Console.WriteLine("PROBE no image: " + Net.S(page, "title"));
            }
            catch (Exception e) { Console.WriteLine("PROBE wiki ERROR " + e.Message); }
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
