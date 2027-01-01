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
    public static string Display, Additional;
    public static int Changes;
    public static string[] Read() { return new[] { Display, Additional ?? Display }; }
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

    static bool RefusedImage(Action attempt) {
        try { attempt(); }
        catch (IOException) { return true; }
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

    static void UseSandbox(string sandbox) {
        home = Directory.CreateDirectory(Path.Combine(sandbox, "data")).FullName;
        root = Path.Combine(sandbox, "desktop-archive");
        Cache = Data("missing-cache");
    }

    static void TestSavedUpgrade(string sandbox) {
        UseSandbox(sandbox);
        var source = Data("local");
        var votedPath = Sample(source, 51, Color.Red);
        var voted = FileHash(votedPath);
        var undone = FileHash(Sample(source, 52, Color.Blue));
        var online = FileHash(Sample(source, 53, Color.Green));
        var weak = FileHash(Sample(Data("manual"), 54, Color.Brown));
        var applied = FileHash(Sample(Data("manual"), 55, Color.Purple));
        var page = "https://commons.wikimedia.org/?curid=65";
        var votes = new Dictionary<string,Vote> {
            { voted, new Vote { Weight=1 } },
            { weak, new Vote { Weight=.35 } },
            { applied, new Vote { Weight=.8 } }
        };
        // Write the old schema directly, without the Saved property.
        SaveData("preferences.json", new { Folder=source, Votes=votes });
        File.WriteAllLines(Data("choices.jsonl"), new[] {
            json.Serialize(new { hash=undone, action="like" }),
            json.Serialize(new { hash=undone, action="undo" }),
            json.Serialize(new { hash=online, action="like" }),
            json.Serialize(new { hash=weak, action="external" }),
            json.Serialize(new { hash=applied, action="apply" })
        });
        SaveData(Path.Combine("credits", online+".json"), new Entry { Hash=online, Key=page, License="CC0 1.0" });
        var p = Load();
        Check(p.Saved.Count==3 && p.Saved.ContainsKey(voted) && p.Saved.ContainsKey(undone) &&
              !p.Votes.ContainsKey(undone) && p.Saved[online]==page && Seen(p,History(),false).Contains(page) &&
              !Blocked(p,weak) && !Blocked(p,applied),
              "upgrade restores explicit likes, undone likes and online sources without promoting weak votes");
        var original = Background.Display = Sample(Data("desktop"), 56, Color.Gold);
        int changes = Background.Changes;
        Check(!Local(p).Any() && RefusedImage(()=>Command("preview","")) && RefusedImage(()=>Recommend(true)) &&
              Background.Display==original && Background.Changes==changes && !History().Any() &&
              Load().LastDay!=Today(), "all-saved sources cannot change or consume the daily wallpaper");
        var fresh = Sample(source, 57, Color.Azure);
        Command("preview","");
        Check(PanelState().Path==fresh && Background.Display==original,
              "a mixed folder previews its only unsaved image");
        Command("back","");
        Recommend(true);
        Check(FileHash(Background.Display)==FileHash(fresh) && Background.Changes==changes+1 &&
              History().Single().Hash==FileHash(fresh) && Load().LastDay==Today() && Load().Saved.Count==3,
              "the daily picker uses the unsaved image and preserves the migrated favorites");
        Background.Additional=Background.Display;
        Background.Display=votedPath;
        Check(PanelState().Path==Background.Additional && Background.Changes==changes+1,
              "the panel skips a saved first monitor and can display the unsaved second monitor");
        Background.Additional=null;
    }

    public static void RunTests(string sandbox) {
        // Assign every storage path before the first call to the application.
        UseSandbox(sandbox);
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
              Load().Votes.Count==0 && Load().Saved.Count==0 && !Directory.GetFiles(root,"*.png").Any(),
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
        Check(Load().Votes[id].Weight == 1 && Load().Saved.Single().Key==id &&
              FileHash(favorite) == id && !Directory.GetFiles(root,"*.png").Any(),
              "likes save original bytes exactly once in the selected folder");
        Check(String.IsNullOrEmpty(PanelState().Path) && Background.Display==other && Background.Changes==0,
              "a saved current wallpaper is hidden in the panel without changing the desktop");
        Command("preview", first);
        Command("back","");
        Check(String.IsNullOrEmpty(PanelState().Path) && !PanelState().IsPreview,
              "returning from preview never brings a saved desktop image back");
        Command("undo", other);
        Check(Load().Votes.Count == 0 && FileHash(favorite) == id && Load().Saved.ContainsKey(id) &&
              String.IsNullOrEmpty(PanelState().Path), "undo clears feedback and keeps the favorite hidden");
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
        var renamed=Path.Combine(Data("other-source"),"renamed.png");
        Directory.CreateDirectory(Path.GetDirectoryName(renamed));
        File.Copy(favorite,renamed);
        Check(RefusedImage(()=>Command("preview",renamed)) && RefusedImage(()=>Command("preview",favorite)) &&
              Load().Saved.ContainsKey(id) && pending==null, "switching folders or renaming a favorite cannot reopen it");
        Command("preview","");
        var current=PanelState();
        Check(current.IsPreview && current.Path==local && Background.Display==original &&
              History().Count==h.Count, "previews do not apply or archive the picture");
        var stale=pending;
        Command("like",local);
        Check(pending==null && PanelState().Path!=local && Load().Votes[sampleId].Weight==1 &&
              Load().Saved.ContainsKey(sampleId) && Background.Display==original &&
              FileHash(Directory.GetFiles(second,"*.png").Single())==sampleId && History().Count==h.Count,
              "liking a preview clears it and saves its original without applying or archiving it");
        pending=stale; // Another process may have saved an image while it was open.
        Check(RefusedImage(()=>Command("apply",local)) && Background.Display==original &&
              History().Count==h.Count && PanelState().Path!=local,
              "a stale saved preview cannot be applied or displayed");
        Command("back","");
        Command("dislike",local);
        Check(!Load().Votes.ContainsKey(sampleId) && Load().Hidden.ContainsKey(sampleId) &&
              Directory.GetFiles(second).Any(x=>FileHash(x)==sampleId), "dislike hides a file and preserves its favorite");
        Command("undo",local);
        Check(!Load().Hidden.ContainsKey(sampleId) && Blocked(Load(),sampleId) &&
              RefusedImage(()=>Command("preview",local)) && RefusedImage(()=>Command("preview","")),
              "undo clears a rejection without putting a saved image back into the picker");
        var manual=Sample(Data("manual"),42,Color.Orange);
        var manualId=FileHash(manual);
        Command("preview",manual);
        Command("dislike",manual);
        Check(PanelState().Disliked && Blocked(Load(),manualId),"dislike hides an unsaved image");
        Command("undo",manual);
        Check(!Blocked(Load(),manualId),"undo restores an unsaved rejected image");
        Command("back","");
        Check(!PanelState().IsPreview && Background.Display==original, "returning from preview keeps desktop");
        Command("preview",manual);
        Command("apply",manual);
        Check(!PanelState().IsPreview && FileHash(Background.Display)==manualId &&
              History().Count==h.Count+1 && Load().Votes[manualId].Weight>0 && !Load().Saved.ContainsKey(manualId),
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
              !Load().Saved.ContainsKey(FileHash(different)) &&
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
        var webFile=Directory.GetFiles(second).Single(f=>FileHash(f)==Hash(image));
        var credit=ReadData<Entry>(Path.Combine("credits",Hash(image)+".json"));
        Check(pending==null && !File.Exists(temporary) && RefusedImage(()=>Command("preview",webFile)) &&
              credit.Hash==Hash(image) && credit.Key==art.source && credit.Author==art.author &&
              credit.License==art.license && Directory.GetFiles(second,"*.json").Length==0,
              "saving an online preview removes the temporary image and keeps credits outside the favorites folder");
        pool.Mask=Feeds.Nature|Feeds.Met;
        pool.Items.Single(c=>c.Web==art).Id=manualId; // The thumbnail hash differs from the full original.
        SaveData("pool.json",pool);
        var seen=Seen(Load(),new List<Entry>(),false);
        var available=WebChoices(seen,pool.Mask);
        Check(Load().Saved[Hash(image)]==art.source && seen.Contains(art.source) &&
              seen.Contains(Reserve(Feeds.Met).Source.source) && available.Count==3 &&
              available.All(c=>c.Web.source!=art.source),
              "saved web sources filter cached thumbnails and mark the offline reserve as already seen");
        TestSavedUpgrade(Path.Combine(sandbox,"upgrade"));
        Check(Sources.Calls == 0, "no network requests");
    }
}
