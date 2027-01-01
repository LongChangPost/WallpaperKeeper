using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

public partial class Keeper {
 static IEnumerable<Candidate> Local(Preferences p){
  if(String.IsNullOrEmpty(p.Folder)||!Directory.Exists(p.Folder))yield break;
  var rng=new Random();
  int count=0;
  foreach(string path in Directory.EnumerateFiles(p.Folder).Where(x=>new[]{".jpg",".jpeg",".png",".bmp"}.Contains(Path.GetExtension(x).ToLowerInvariant())).OrderBy(x=>rng.Next()).Take(100)){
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
  return p.Screens.Contains(id)||(p.Votes.TryGetValue(id,out v)&&v.Weight<0);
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
  public List<Candidate> Items=new List<Candidate>();
 }
 static List<Candidate> WebChoices(HashSet<string> used){
  var cache=new Pool();
  try{if(File.Exists(Data("pool.json")))cache=ReadData<Pool>("pool.json");}catch(Exception ex){Log(ex.Message);}
  cache.Items.RemoveAll(c=>c.Web==null || used.Contains(c.Web.source));
  if(cache.Day!=Today() || cache.Items.Count<3){
   try{
    var items=Sources.Fetch();
    int added=0;
    var sw=System.Diagnostics.Stopwatch.StartNew();
    foreach(var web in items.Where(w=>!used.Contains(w.source)&&!cache.Items.Any(c=>c.Web.source==w.source)).Take(12)){
     try{
      cache.Items.Add(Preview(web));added++;
     }catch(Exception ex){Log(ex.Message);}
     if(added>=8 || sw.Elapsed.TotalSeconds>55)break;
    }
    if(added>0){
     cache.Day=Today();cache.Items=cache.Items.Skip(Math.Max(0,cache.Items.Count-16)).ToList();
     SaveData("pool.json",cache);
    }
   }catch(Exception ex){Log(ex.Message);}
  }
  return cache.Items;
 }
 public class Spare {public Photo Source; public string Hash;}
 static byte[] Full(Candidate c){
  if(c.Web==null){
   var bytes=File.ReadAllBytes(c.File);
   if(Hash(bytes)!=c.Id)throw new IOException("文件已更改");
   return bytes;
  }
  if(File.Exists(Data("reserve.json")) && File.Exists(Data("reserve.jpg"))){
   var spare=ReadData<Spare>("reserve.json");
   if(spare.Source.source==c.Web.source && FileHash(Data("reserve.jpg"))==spare.Hash)return File.ReadAllBytes(Data("reserve.jpg"));
  }
  return Sources.Download(c.Web,false);
 }
 static void FillReserve(List<Candidate> options,HashSet<string> used){
  try{
   if(File.Exists(Data("reserve.json")) && File.Exists(Data("reserve.jpg"))){
    var spare=ReadData<Spare>("reserve.json");
    if(!used.Contains(spare.Source.source) && FileHash(Data("reserve.jpg"))==spare.Hash)return;
   }
   var c=options.FirstOrDefault(x=>x.Web!=null && !used.Contains(x.Web.source));
   if(c==null)return;
   var b=Sources.Download(c.Web,false);
   Write(Data("reserve.jpg"),b,true);SaveData("reserve.json",new Spare{Source=c.Web,Hash=Hash(b)});
  }catch(Exception ex){Log(ex.Message);}
 }
 static void Pick(bool daily,bool prepare){
  Observe();
  var p=Locked(Load);
  if(daily && p.LastDay==Today()){Log("今天已更新");return;}
  var history=Locked(History);
  var used=new HashSet<string>(history.Select(x=>x.Key));
  var ids=new HashSet<string>(history.Select(x=>x.Hash));
  var options=Local(p).ToList();
  if(p.Online){
   options.AddRange(WebChoices(used));
   if(File.Exists(Data("reserve.json")) && File.Exists(Data("reserve.jpg"))){
    var spare=ReadData<Spare>("reserve.json");
    if(!used.Contains(spare.Source.source) && !options.Any(x=>x.Web!=null && x.Web.source==spare.Source.source))
     options.Add(new Candidate{Web=spare.Source,Id=spare.Hash,F=Analyze(spare.Hash,Data("reserve.jpg"),spare.Source.copyright),Title=spare.Source.copyright});
   }
  }
  if(prepare){
   if(p.Online)FillReserve(options,used);
   Log("已准备候选图 "+options.Count);return;
  }
  var ranker=Profile(p);
  bool explore=p.Explore();
  var random=new Random();
  foreach(var c in options){
   c.Score=ranker.Score(c.F,explore)+random.NextDouble()*.015;
   if(c.Web==null && ids.Contains(c.Id))c.Score-=.12;
   if(p.Recent.Contains(c.Id))c.Score-=.6;
  }
  var ordered=options.OrderByDescending(x=>x.Score).ToList();
  if(p.Online && File.Exists(Data("reserve.json"))){
   string available=ReadData<Spare>("reserve.json").Source.source;
   var spare=ordered.FirstOrDefault(c=>c.Web!=null && c.Web.source==available);
   if(spare!=null && ordered.IndexOf(spare)>3){ordered.Remove(spare);ordered.Insert(3,spare);}
  }
  int requests=0;
  foreach(var c in ordered){
   byte[] bytes;string hash;Features f;
   try{
    if(c.Web!=null && ++requests>4)continue;
    bytes=Full(c);hash=Hash(bytes);
    if(Blocked(p,hash) || (c.Web!=null && ids.Contains(hash)))continue;
    ImageType(bytes,c.Web!=null);
   }catch(Exception ex){Log(ex.Message);continue;}
   var reason=explore?"探索新风格":(p.Votes.Count==0?"初次探索 · 还在了解你的偏好":"参考近期偏好");
   string key=c.Web==null?"local:"+hash:c.Web.source;
   Observe();
   Locked(delegate{
    var latest=Load();
    if(!latest.Screens.SequenceEqual(p.Screens) || latest.Online!=p.Online || latest.Folder!=p.Folder || Blocked(latest,hash))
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
   if(p.Online && daily)FillReserve(ordered,used);
   return;
  }
  throw new IOException("暂时没有可用的新图，已保留当前桌面。请检查图源或本地图库。");
 }
 static void Recommend(bool daily,bool prepare=false){
  using(var gate=new Mutex(false,"WallpaperKeeper.Pick.v3")){
   try{if(!gate.WaitOne(0))throw new IOException("已在挑选壁纸，请稍后再试");}catch(AbandonedMutexException){}
   try{Pick(daily,prepare);}finally{gate.ReleaseMutex();}
  }
 }
}
