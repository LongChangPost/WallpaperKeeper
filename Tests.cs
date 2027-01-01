// Compiled only by Test.ps1. No real shell, image provider or model is linked.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

static class TestRunner {
    [STAThread]
    public static int Main(string[] args) {
        try {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            if (args.Length != 0 || dir.Parent.FullName != new DirectoryInfo(Path.GetTempPath()).FullName.TrimEnd('\\')
                || !Regex.IsMatch(dir.Name, @"^WallpaperKeeper\.Tests\.[a-f0-9]{32}$"))
                throw new InvalidOperationException("Run using Test.ps1 without arguments.");
            Keeper.RunTests(dir.FullName);
            Console.WriteLine("All offline tests passed.");
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}

static class Background {
    public static string Display;
    public static int Changes;
    public static string[] Read() { return new[] { Display, Display }; }
    public static void Apply(string path) {
        if (!File.Exists(path)) throw new IOException("Missing test image.");
        Display = path;
        Changes++;
    }
}

static class Sources {
    public static int Calls;
    public static List<Photo> Fetch() { Calls++; throw new InvalidOperationException("No network in tests."); }
    public static byte[] Download(Photo p, bool preview) { Calls++; throw new InvalidOperationException("No network in tests."); }
}

static class Vision {
    public const string ModelName = "unused.onnx";
    public static float[] Encode(string path) { return new float[0]; }
    public static string[] Labels(float[] vector) { return new string[0]; }
}

public partial class Keeper {
    static void Check(bool ok, string description) {
        if (!ok) throw new InvalidOperationException("FAIL " + description);
        Console.WriteLine("PASS " + description);
    }

    static string Sample(string folder, int index, Color color) {
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "sample-" + index + ".png");
        using (var b = new Bitmap(96, 64)) {
            using (var g = Graphics.FromImage(b)) {
                g.Clear(color);
                g.FillRectangle(Brushes.White, index % 80, 0, 5, 64);
            }
            b.Save(file, ImageFormat.Png);
        }
        return file;
    }

    static void TestScores(string left, string near, string far) {
        var a = Features.Extract(left, "");
        var b = Features.Extract(near, "");
        var c = Features.Extract(far, "");
        Check(Math.Abs(Features.Similar(a, a) - 1) < 1e-6 &&
              Features.Similar(a, b) > Features.Similar(a, c), "color and style similarity");
        a.Semantic = new float[]{1, 0};
        b.Semantic = new float[]{1, 0};
        c.Semantic = new float[]{0, 1};
        var ranker = new Ranker();
        ranker.examples.Add(new KeyValuePair<Features,double>(a, 1));
        Check(ranker.Score(b, false) > ranker.Score(c, false) &&
              ranker.Score(b, true) < ranker.Score(c, true), "preferences and exploration rank differently");
        ranker.examples.Clear();
        ranker.examples.Add(new KeyValuePair<Features,double>(a, -1));
        Check(ranker.Score(b, false) < ranker.Score(c, false), "negative preference reduces similar scores");
    }

    public static void RunTests(string sandbox) {
        // Assign every storage path before the first call to the application.
        home = Directory.CreateDirectory(Path.Combine(sandbox, "data")).FullName;
        root = Path.Combine(sandbox, "favorites");
        Cache = Data("missing-cache");
        var first = Sample(Data("external"), 1, Color.RoyalBlue);
        var other = Sample(Data("external"), 2, Color.RoyalBlue);
        var different = Sample(Data("external"), 3, Color.OrangeRed);
        TestScores(first, other, different);

        Background.Display = first;
        Check(Main(new[]{"init"}) == 0 && !Load().Online && Load().Screens.SequenceEqual(new[]{FileHash(first)})
              && Load().Votes.Count == 0 && !History().Any(), "initial desktop is neutral and offline");
        Background.Display = other;
        Observe();
        Observe();
        var id = FileHash(other);
        Check(Load().Votes.Count == 1 && Math.Abs(Load().Votes[id].Weight - .35) < 1e-6 &&
              History().Count == 1, "one external transition gives one weak vote even on two monitors");
        Command("like", other);
        Command("like", other);
        var favorite = Directory.GetFiles(root, "*.png").Single();
        Check(Load().Votes[id].Weight == 1 && FileHash(favorite) == id, "likes deduplicate favorite and vote");
        Command("undo", other);
        Check(Load().Votes.Count == 0 && FileHash(favorite) == id, "undo clears feedback and preserves favorite");
        Command("less", other);
        Check(Load().Votes[id].Weight == -1 && Profile(Load()).examples.Single().Value < 0, "less creates negative feedback");
        Background.Display = first;
        Observe();
        Check(Blocked(Load(), id), "negative feedback excludes a non-current image");
        Background.Display = other;
        Observe();
        Check(Load().Votes[id].Weight == -1 && History().Count == 2, "weak signal cannot overwrite explicit feedback");

        // Supply one unique local candidate per call to remove random ordering from the assertions.
        var previous = Load().Votes.ToDictionary(k => k.Key, k => k.Value.Weight);
        for (int i = 0; i < 10; ++i) {
            string next = Sample(Data("set-" + i), i + 4, Color.FromArgb(20 * i, 100, 180));
            Command("folder", Path.GetDirectoryName(next));
            Recommend(i == 0);
            Observe();
            if (FileHash(Background.Display) != FileHash(next)) throw new Exception("Unexpected mock background.");
            if (i == 0) {
                int count = History().Count;
                Recommend(true);
                Check(Background.Changes == 1 && History().Count == count && Load().LastDay == Today(),
                      "daily invocation runs once per day");
            }
        }
        var state = Load();
        Check(state.Votes.Count == previous.Count && previous.All(v => state.Votes[v.Key].Weight == v.Value),
              "application changes never count as preferences");
        var actions = File.ReadAllLines(Data("choices.jsonl")).Select(line =>
            (string)json.Deserialize<Dictionary<string,object>>(line)["action"]).ToList();
        Check(Background.Changes == 10 && actions.Count(x => x == "explore") == 3 &&
              actions.Count(x => x == "recommend") == 7, "three explorations in ten successful recommendations");

        for (int i = 15; i <= 35; ++i) {
            var bytes = File.ReadAllBytes(Sample(Data("batch"), i, Color.Teal));
            Archive(bytes, "sample", "local:" + Hash(bytes), "test", null, null, "test");
            Archive(bytes, "sample", "local:" + Hash(bytes), "test", null, null, "test");
        }
        var h = History();
        Check(h.Count == 33 && Directory.GetFiles(recent).Length == h.Count &&
              h.Select(e => e.Hash).Distinct().Count() == h.Count &&
              h.All(e => FileHash(Path.Combine(recent, e.Name)) == e.Hash) && FileHash(favorite) == id,
              "archive keeps all 33 distinct originals and preserves favorites");
        // Browse in the panel without letting it take over the desktop.
        var original=Background.Display;
        var local=Sample(Data("preview"),41,Color.SkyBlue);
        var sampleId=FileHash(local);
        Command("folder",Path.GetDirectoryName(local));
        Command("preview","");
        var current=PanelState();
        Check(current.IsPreview && current.Path==local && Background.Display==original &&
              History().Count==h.Count, "previews do not apply or archive the picture");
        Command("like",local);
        Check(PanelState().Liked && Load().Votes[sampleId].Weight==1 && Background.Display==original,
              "liking a preview records the preview only");
        Command("dislike",local);
        Check(!Load().Votes.ContainsKey(sampleId) && Blocked(Load(),sampleId) && PanelState().Disliked &&
              Directory.GetFiles(root).Any(x=>FileHash(x)==sampleId), "dislike hides a file and preserves its favorite");
        Command("undo",local);
        Check(!Blocked(Load(),sampleId),"undo clears the rejection");
        Command("back","");
        Check(!PanelState().IsPreview && Background.Display==original, "returning from preview keeps desktop");
        Command("preview",local);
        Command("apply",local);
        Check(!PanelState().IsPreview && FileHash(Background.Display)==sampleId &&
              History().Count==h.Count+1 && Load().Votes[sampleId].Weight>0,
              "only explicit apply changes the desktop and archives a manual selection");
        Check(Sources.Calls == 0, "no network requests");
    }
}
