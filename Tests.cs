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
    public static List<Photo> Fetch(int selected,Action<string> log) { Calls++; throw new InvalidOperationException("No network in tests."); }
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

    static bool Rejected(Action attempt) {
        try { attempt(); }
        catch (IOException) { return true; }
        catch (ArgumentException) { return true; }
        catch (InvalidOperationException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
        return false;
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
        root = Path.Combine(sandbox, "desktop-archive");
        Cache = Data("missing-cache");
        var first = Sample(Data("external"), 1, Color.RoyalBlue);
        var other = Sample(Data("external"), 2, Color.RoyalBlue);
        var different = Sample(Data("external"), 3, Color.OrangeRed);
        TestScores(first, other, different);

        Background.Display = first;
        Check(Main(new[]{"init"}) == 0 && !Load().Online && Load().Screens.SequenceEqual(new[]{FileHash(first)})
              && Load().Votes.Count == 0 && !History().Any(), "initial desktop is neutral and offline");
        using(var window=new TastePanel(PanelState,Command)){
            Check(window.Text=="拾景" && !window.Visible,"single short title, tested without showing any window");
        }
        Check(json.Deserialize<Preferences>("{\"Online\":true}").EnabledFeeds()==Feeds.Classic &&
              json.Deserialize<Preferences>("{\"Online\":false}").EnabledFeeds()==0,
              "upgrade keeps existing online or offline preference without opting into extra feeds");
        Command("feeds",(Feeds.Nature|Feeds.Cleveland).ToString());
        Check(PanelState().FeedMask==(Feeds.Nature|Feeds.Cleveland) && Load().Online &&
              Rejected(()=>Command("feeds","16")),"source choices persist independently and reject unknown masks");
        Command("feeds","0");
        Check(Load().EnabledFeeds()==0 && !Load().Online,"all online feeds can be paused");
        Check(String.IsNullOrEmpty(FavoriteFolder()) && Rejected(()=>React(first,"like")) &&
              Load().Votes.Count==0 && !Directory.GetFiles(root,"*.png").Any(),
              "an unset destination never silently saves or learns");
        var favorites=Directory.CreateDirectory(Path.Combine(sandbox,"我的喜欢 A")).FullName;
        SetFavoriteFolder(favorites);
        Check(FavoriteFolder()==favorites && String.IsNullOrEmpty(Load().Folder) &&
              !Directory.GetFiles(favorites).Any(), "choosing a favorites folder leaves sources and files untouched");
        Check(Rejected(()=>SetFavoriteFolder("")) && Rejected(()=>SetFavoriteFolder(Data("missing"))) &&
              Rejected(()=>SetFavoriteFolder(first)) && Rejected(()=>SetFavoriteFolder(@"\\localhost\not-a-share")) &&
              FavoriteFolder()==favorites, "invalid destinations preserve the previous selection");
        Background.Display = other;
        Observe();
        Observe();
        var id = FileHash(other);
        Check(Load().Votes.Count == 1 && Math.Abs(Load().Votes[id].Weight - .35) < 1e-6 &&
              History().Count == 1, "one external transition gives one weak vote even on two monitors");
        Command("like", other);
        Command("like", other);
        var favorite = Directory.GetFiles(favorites, "*.png").Single();
        Check(Load().Votes[id].Weight == 1 && FileHash(favorite) == id && !Directory.GetFiles(root,"*.png").Any(),
              "likes save original bytes exactly once in the selected folder");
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
        var second=Directory.CreateDirectory(Path.Combine(sandbox,"我的喜欢 B")).FullName;
        Check(FavoriteFolder()==favorites && Directory.GetFiles(favorites).Length==1,
              "automatic recommendations and source changes do not write or redirect favorites");
        SetFavoriteFolder(second);
        Check(FavoriteFolder()==second && Load().Folder==Path.GetDirectoryName(local) &&
              FileHash(favorite)==id && !Directory.GetFiles(second).Any(),
              "changing favorites preserves existing images and source selection");
        Command("preview","");
        var current=PanelState();
        Check(current.IsPreview && current.Path==local && Background.Display==original &&
              History().Count==h.Count, "previews do not apply or archive the picture");
        Command("like",local);
        Check(PanelState().Liked && Load().Votes[sampleId].Weight==1 && Background.Display==original &&
              FileHash(Directory.GetFiles(second,"*.png").Single())==sampleId && History().Count==h.Count,
              "liking a preview saves its original without applying or archiving it");
        Command("dislike",local);
        Check(!Load().Votes.ContainsKey(sampleId) && Blocked(Load(),sampleId) && PanelState().Disliked &&
              Directory.GetFiles(second).Any(x=>FileHash(x)==sampleId), "dislike hides a file and preserves its favorite");
        Command("undo",local);
        Check(!Blocked(Load(),sampleId),"undo clears the rejection");
        Command("back","");
        Check(!PanelState().IsPreview && Background.Display==original, "returning from preview keeps desktop");
        Command("preview",local);
        Command("apply",local);
        Check(!PanelState().IsPreview && FileHash(Background.Display)==sampleId &&
              History().Count==h.Count+1 && Load().Votes[sampleId].Weight>0,
              "only explicit apply changes the desktop and archives a manual selection");
        var sameName=Sample(Data("other-source"),41,Color.DarkBlue);
        React(sameName,"like");
        React(sameName,"like");
        var hashes=Directory.GetFiles(second,"*.png").Select(FileHash).ToList();
        Check(hashes.Count==2 && hashes.Contains(sampleId) && hashes.Contains(FileHash(sameName)),
              "different originals sharing a filename survive without overwrite or duplication");
        var missing=Directory.CreateDirectory(Path.Combine(sandbox,"detachable")).FullName;
        SetFavoriteFolder(missing);
        Directory.Move(missing,Path.Combine(sandbox,"detached"));
        Check(Rejected(()=>React(different,"like")) && !Load().Votes.ContainsKey(FileHash(different)) &&
              !Directory.Exists(missing) && !Directory.GetFiles(root,"*.png").Any() &&
              Directory.GetFiles(second,"*.png").Length==2 && History().Count==h.Count+1,
              "unavailable destination never recreates, silently redirects, or records a like");
        SetFavoriteFolder(recent);
        int previousCount=Directory.GetFiles(recent).Length;
        React(different,"like");
        var added=Archive(File.ReadAllBytes(different),"another name","local:test",null,null,null,"test");
        React(added,"like");
        Check(Directory.GetFiles(recent).Length==previousCount+1 && FileHash(added)==FileHash(different),
              "shared favorites and archive keep one copy for like then apply");
        var priorPhoto=new Photo{wp=true,license="CC0 1.0",source="https://commons.wikimedia.org/?curid=22"};
        var newPhoto=new Photo{wp=true,license="CC0 1.0",source="https://commons.wikimedia.org/?curid=23",feed=Feeds.Nature};
        var art=new Photo{wp=true,license="CC0 1.0",source="https://www.metmuseum.org/art/collection/search/10154",feed=Feeds.Met};
        Check(Feeds.Allowed(priorPhoto,Feeds.Classic) && !Feeds.Allowed(priorPhoto,Feeds.Nature) &&
              Feeds.Allowed(newPhoto,Feeds.Nature) && !Feeds.Allowed(newPhoto,Feeds.Classic) &&
              !Feeds.Allowed(art,Feeds.Cleveland) && Feeds.Allowed(art,Feeds.Met) &&
              Feeds.Page(art.source+"/bad")==0 && Feeds.Page("file:///C:/test")==0 &&
              !Feeds.Allowed(new Photo{wp=true,feed=Feeds.Met,source=art.source},Feeds.All),
              "trusted source pages require matching feed, exact URL and license");
        var pool=new Pool{Day=Today(),Mask=Feeds.Nature};
        foreach(var photo in new[]{priorPhoto,art,newPhoto,
            new Photo{wp=true,license="CC0 1.0",source="https://commons.wikimedia.org/?curid=24",feed=Feeds.Nature},
            new Photo{wp=true,license="CC0 1.0",source="https://commons.wikimedia.org/?curid=25",feed=Feeds.Nature}})
            pool.Items.Add(new Candidate{Web=photo,F=new Features()});
        SaveData("pool.json",pool);
        var filtered=WebChoices(new HashSet<string>(),Feeds.Nature);
        Check(filtered.Count==3 && filtered.All(c=>c.Web.feed==Feeds.Nature) &&
              WebChoices(new HashSet<string>(),0).Count==0,"disabled sources are excluded even from same-day cache");
        File.Copy(first,Data("reserve.jpg"));
        SaveData("reserve.json",new Spare{Source=art,Hash=FileHash(first)});
        Check(Reserve(Feeds.Met)!=null && Reserve(Feeds.Nature)==null && Reserve(0)==null,
              "offline fallback obeys source choices");
        SetFavoriteFolder(second);
        art.author="Example";art.copyright="Test landscape";
        var image=File.ReadAllBytes(first);
        SelectCandidate(new Candidate{Web=art,Title=art.copyright},image,Hash(image),"test");
        string temporary=pending.Path;
        Command("like",temporary);
        Command("back","");
        Command("preview",Directory.GetFiles(second).Single(f=>FileHash(f)==Hash(image)));
        var reopened=PanelState();
        Check(!File.Exists(temporary) && reopened.Link==art.source && reopened.Detail.Contains(art.author) &&
              reopened.Detail.Contains(art.license) && Directory.GetFiles(second,"*.json").Length==0,
              "reopening a liked preview preserves its original credit without cluttering the favorite folder");
        Command("back","");
        Check(Sources.Calls == 0, "no network requests");
    }
}
