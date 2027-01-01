using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

public partial class Keeper {
 // UI-only state. A downloaded original stays private until the user applies or saves it.
 class Selection {
  public string Path,Id,Title,Reason;
  public Photo Web;
 }
 static Selection pending;
 static readonly List<string> browsed=new List<string>();
 static int browseBudget;
 static bool cleanupRegistered;
 static void ForgetSelection(){
  var old=pending;pending=null;
  if(old!=null && old.Web!=null)try{
   if(File.Exists(old.Path) && FileHash(old.Path)==old.Id)File.Delete(old.Path);
  }catch(IOException e){Log(e.Message);}catch(UnauthorizedAccessException e){Log(e.Message);}
 }
 static void SelectCandidate(Candidate c,byte[] bytes,string hash,string reason){
  string path=c.File;
  if(c.Web!=null){
   if(!cleanupRegistered){
    AppDomain.CurrentDomain.ProcessExit+=delegate{ForgetSelection();};
    cleanupRegistered=true;
   }
   path=Data("preview-"+Guid.NewGuid().ToString("N")+".jpg");
   Write(path,bytes,false);
  }
  try{Analyze(hash,path,c.Title);}
  catch{if(c.Web!=null)File.Delete(path);throw;}
  ForgetSelection();
  pending=new Selection{Path=path,Id=hash,Title=c.Title,Web=c.Web,Reason=reason};
  string key=c.Web==null?hash:c.Web.source;
  browsed.Remove(key);browsed.Insert(0,key);
  if(browsed.Count>60)browsed.RemoveAt(60);
 }
 static void Browse(string path){
  if(String.IsNullOrWhiteSpace(path)){Recommend(false,false,true);return;}
  var file=new FileInfo(path);
  if(!file.Exists || file.Length>50000000 || file.FullName.StartsWith(@"\\"))
   throw new IOException("请选择 50 MB 以内的本地图片");
  byte[] bytes=File.ReadAllBytes(file.FullName);
  ImageType(bytes,false);
  string id=Hash(bytes);
  if(Locked(Load).IsSaved(id))throw new IOException(SavedNotice);
  SelectCandidate(new Candidate{Title=ShortName(path),File=file.FullName},bytes,id,"本地预览");
 }
 static void ApplySelection(string path){
  var selected=pending;
  if(selected==null || !String.Equals(path,selected.Path,StringComparison.OrdinalIgnoreCase))
   throw new IOException("请先预览要设置的图片");
  byte[] b=File.ReadAllBytes(path);
  string id=Hash(b);
  if(id!=selected.Id)throw new IOException("图片已更改，请重新选择");
  var web=selected.Web;
  Locked(delegate{
   var p=Load();
   if(p.IsSaved(id) || SavedSource(p,web))throw new IOException(SavedNotice);
   var key=web==null?"local:"+id:web.source;
   string target=Archive(b,selected.Title,key,selected.Title,web==null?null:web.author,web==null?null:web.license,"手动设置");
   var f=Analyze(id,target,selected.Title);
   Switch(target);
   p.Screens=new List<string>{id};p.Shown(id);
   p.LastPick=id;p.Reason="手动设置";
   p.Hidden.Remove(id);
   Vote old;
   if(!p.Votes.TryGetValue(id,out old) || old.Weight<.8)
    p.Votes[id]=new Vote{Weight=.8,When=DateTime.UtcNow.Ticks};
   Commit(p);Record(id,"apply",f);return true;
  });
  ForgetSelection();
 }
 static IEnumerable<Candidate> Local(Preferences p){
  if(String.IsNullOrEmpty(p.Folder)||!Directory.Exists(p.Folder))yield break;
  var rng=new Random();
  int count=0;
  foreach(string path in Directory.EnumerateFiles(p.Folder).Where(x=>new[]{".jpg",".jpeg",".png",".bmp"}.Contains(Path.GetExtension(x).ToLowerInvariant())).OrderBy(x=>rng.Next())){
   Candidate c=null;
   try{
    var file=new FileInfo(path);
    if(file.Length>50000000 || (file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
    string id=FileHash(path);
    if(Blocked(p,id))continue;
    c=new Candidate{Id=id,Title=ShortName(path),File=path,F=Analyze(id,path,ShortName(path))};
   }catch(Exception ex){Log(ex.Message);}
   if(c!=null){yield return c;if(++count>=12)yield break;}
  }
 }
 static bool Blocked(Preferences p,string id){
  Vote v;
  return p.IsSaved(id)||p.Screens.Contains(id)||p.Hidden.ContainsKey(id)||(p.Votes.TryGetValue(id,out v)&&v.Weight<0);
 }
 static bool SavedSource(Preferences p,Photo web){
  return web!=null && !String.IsNullOrEmpty(web.source) && p.Saved!=null && p.Saved.ContainsValue(web.source);
 }
 // Older likes can predate source tracking. Once an original matches, keep
 // that source out of the preview pool even if its thumbnail has a different hash.
 static void MatchSavedSource(string id,Photo web){
  if(!Feeds.Allowed(web,Feeds.All))return;
  Locked(delegate{
   var p=Load();string key;
   if(p.Saved.TryGetValue(id,out key) && String.IsNullOrEmpty(key)){
    p.Saved[id]=web.source;Commit(p);
   }
   return true;
  });
 }
 static HashSet<string> Seen(Preferences p,List<Entry> history,bool browse){
  var used=new HashSet<string>(history.Select(x=>x.Key));
  used.UnionWith(p.Hidden.Values);
  if(p.Saved!=null)used.UnionWith(p.Saved.Values.Where(s=>!String.IsNullOrEmpty(s)));
  if(browse)used.UnionWith(browsed);
  return used;
 }
 static Candidate Preview(Photo web){
  var b=Sources.Download(web,true);string id=Hash(b);
  string tmp=Data(Guid.NewGuid().ToString("N")+".jpg");
  try{
   Write(tmp,b,false);
   return new Candidate{Web=web,Id=id,Title=web.copyright,F=Features.Extract(tmp,web.copyright)};
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 static string Today(){return DateTime.Now.ToString("yyyy-MM-dd");}
 public class Pool {
  public string Day;
  public int Mask=Feeds.Classic;
  public List<Candidate> Items=new List<Candidate>();
 }
 static List<Candidate> WebChoices(HashSet<string> used,int selected){
  if(selected==0)return new List<Candidate>();
  var cache=new Pool();
  try{if(File.Exists(Data("pool.json")))cache=ReadData<Pool>("pool.json");}catch(Exception ex){Log(ex.Message);}
  if(cache==null || cache.Items==null)cache=new Pool();
  cache.Items.RemoveAll(c=>c==null || c.F==null || !Feeds.Allowed(c.Web,selected) || used.Contains(c.Web.source));
  if(cache.Day!=Today() || cache.Mask!=selected || cache.Items.Count<3){
   try{
    var items=Sources.Fetch(selected,Log);
    int added=0;
    var sw=System.Diagnostics.Stopwatch.StartNew();
    foreach(var web in items.Where(w=>!used.Contains(w.source)&&!cache.Items.Any(c=>c.Web.source==w.source)).Take(12)){
     try{
      cache.Items.Add(Preview(web));added++;
     }catch(Exception ex){Log(ex.Message);}
     if(added>=8 || sw.Elapsed.TotalSeconds>55)break;
    }
    if(added>0){
     cache.Day=Today();cache.Mask=selected;cache.Items=cache.Items.Skip(Math.Max(0,cache.Items.Count-16)).ToList();
     SaveData("pool.json",cache);
    }
   }catch(Exception ex){Log(ex.Message);}
  }
  return cache.Items;
 }
 public class Spare {public Photo Source; public string Hash;}
 static Spare Reserve(int selected){
  if(selected==0 || !File.Exists(Data("reserve.json")) || !File.Exists(Data("reserve.jpg")))return null;
  try{
   var spare=ReadData<Spare>("reserve.json");
   if(spare!=null && Feeds.Allowed(spare.Source,selected) && FileHash(Data("reserve.jpg"))==spare.Hash)return spare;
  }catch(Exception e){Log(e.Message);}
  return null;
 }
 static byte[] Full(Candidate c){
  if(c.Web==null){
   var bytes=File.ReadAllBytes(c.File);
   if(Hash(bytes)!=c.Id)throw new IOException("文件已更改");
   return bytes;
  }
  var spare=Reserve(c.Web.feed==0?Feeds.Classic:c.Web.feed);
  if(spare!=null && spare.Source.source==c.Web.source)return File.ReadAllBytes(Data("reserve.jpg"));
  return Sources.Download(c.Web,false);
 }
 static void FillReserve(List<Candidate> options,HashSet<string> used,int selected){
  try{
   var p=Locked(Load);
   if(p.EnabledFeeds()!=selected)return;
   var spare=Reserve(selected);
   if(spare!=null && !Blocked(p,spare.Hash) && !SavedSource(p,spare.Source) && !used.Contains(spare.Source.source))return;
   var c=options.FirstOrDefault(x=>Feeds.Allowed(x.Web,selected) && !SavedSource(p,x.Web) && !used.Contains(x.Web.source));
   if(c==null)return;
   var b=Sources.Download(c.Web,false);
   string hash=Hash(b);
   if(Blocked(p,hash))return;
   Write(Data("reserve.jpg"),b,true);SaveData("reserve.json",new Spare{Source=c.Web,Hash=hash});
  }catch(Exception ex){Log(ex.Message);}
 }
 static void Pick(bool daily,bool prepare,bool browse){
  Observe();
  var p=Locked(Load);
  if(daily && p.LastDay==Today()){Log("今天已更新");return;}
  var history=Locked(History);
  var used=Seen(p,history,browse);
  var ids=new HashSet<string>(history.Select(x=>x.Hash));
  var options=Local(p).ToList();
  int selected=p.EnabledFeeds();
  var saved=Reserve(selected);
  if(saved!=null && Blocked(p,saved.Hash)){used.Add(saved.Source.source);saved=null;}
  options.AddRange(WebChoices(used,selected));
  if(saved!=null && !used.Contains(saved.Source.source) && !options.Any(x=>x.Web!=null && x.Web.source==saved.Source.source))
   options.Add(new Candidate{Web=saved.Source,Id=saved.Hash,F=Analyze(saved.Hash,Data("reserve.jpg"),saved.Source.copyright),Title=saved.Source.copyright});
  if(prepare){
   if(selected!=0)FillReserve(options,used,selected);
   Log("已准备候选图 "+options.Count);return;
  }
  var ranker=Profile(p);
  bool explore=browse?browseBudget+p.Fresh>=100:p.Explore();
  if(browse)ranker.recent.AddRange(browsed.Where(x=>x.Length==64).Take(4).Select(Cached).Where(f=>f!=null));
  var random=new Random();
  foreach(var c in options){
   c.Score=ranker.Score(c.F,explore)+random.NextDouble()*.015;
   if(c.Web==null && ids.Contains(c.Id))c.Score-=.12;
   if(p.Recent.Contains(c.Id))c.Score-=.6;
   if(browse && c.Web==null){
    int n=browsed.IndexOf(c.Id);
    if(n>=0)c.Score-=5+(60-n)*2;
   }
  }
  var ordered=options.OrderByDescending(x=>x.Score).ToList();
  if(saved!=null){
   string available=saved.Source.source;
   var spare=ordered.FirstOrDefault(c=>c.Web!=null && c.Web.source==available);
   if(spare!=null && ordered.IndexOf(spare)>3){ordered.Remove(spare);ordered.Insert(3,spare);}
  }
  int requests=0;
  foreach(var c in ordered){
   byte[] bytes;string hash;Features f;
   try{
    if(c.Web!=null && ++requests>4)continue;
    bytes=Full(c);hash=Hash(bytes);
    if(c.Web!=null && p.IsSaved(hash)){MatchSavedSource(hash,c.Web);continue;}
    if(Blocked(p,hash) || (c.Web!=null && ids.Contains(hash)) || (browse && pending!=null && pending.Id==hash))continue;
    ImageType(bytes,c.Web!=null);
   }catch(Exception ex){Log(ex.Message);continue;}
   var reason=explore?"探索新风格":(p.Votes.Count==0?"初次探索 · 还在了解你的偏好":"参考近期偏好");
   if(browse){
    var current=Locked(Load);
    if(Blocked(current,hash) || SavedSource(current,c.Web))continue;
    SelectCandidate(c,bytes,hash,reason);
    browseBudget=(browseBudget+p.Fresh)%100;
    return;
   }
   string key=c.Web==null?"local:"+hash:c.Web.source;
   Observe();
   Locked(delegate{
    var latest=Load();
    if(!latest.Screens.SequenceEqual(p.Screens) || latest.EnabledFeeds()!=selected || latest.Folder!=p.Folder ||
       Blocked(latest,hash) || SavedSource(latest,c.Web))
      throw new IOException("桌面或图源已改变，本次保留你的选择");
    string path=Archive(bytes,c.Title,key,c.Title,c.Web==null?null:c.Web.author,c.Web==null?null:c.Web.license,reason);
    f=Analyze(hash,path,c.Title);
    // The watcher serializes against this lock, so our own transition never becomes a vote.
    Switch(path);
    latest.Screens=new List<string>{hash};latest.LastDay=Today();latest.LastPick=hash;
    latest.Reason=reason;latest.Shown(hash);latest.Advance();
    Commit(latest);Record(hash,explore?"explore":"recommend",f);Log(reason+" "+Path.GetFileName(path));return true;
   });
   used.Add(key);
   if(selected!=0 && daily)FillReserve(ordered,used,selected);
   return;
  }
  throw new IOException("暂时没有可用的新图，已保留当前桌面。请检查图源或本地图库。");
 }
 static void Recommend(bool daily,bool prepare=false,bool browse=false){
  using(var gate=new Mutex(false,"WallpaperKeeper.Pick.v3")){
   try{if(!gate.WaitOne(0))throw new IOException("已在挑选壁纸，请稍后再试");}catch(AbandonedMutexException){}
   try{Pick(daily,prepare,browse);}finally{gate.ReleaseMutex();}
  }
 }
}
