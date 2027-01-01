using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public partial class Keeper {
 static T Locked<T>(Func<T> work){
  using(var mutex=new Mutex(false,"WallpaperKeeper.Data.v3")){
   try{if(!mutex.WaitOne(15000))throw new IOException("正在更新图库，请稍后再试");}catch(AbandonedMutexException){}
   try{return work();}finally{mutex.ReleaseMutex();}
  }
 }
 static Preferences Load(){
  bool exists=File.Exists(Data("preferences.json"));
  var p=exists?ReadData<Preferences>("preferences.json"):new Preferences();
  if(p.Saved==null){
   RestoreSaved(p);
   if(exists)Commit(p);
  }
  return p;
 }
 static void Commit(Preferences p){SaveData("preferences.json",p);}
 static List<Entry> History(){
  return File.Exists(Data("history.json"))?ReadData<List<Entry>>("history.json"):new List<Entry>();
 }
 static string ShortName(string file){return Clean(Path.GetFileNameWithoutExtension(file));}
 static string Clean(string title){
  title=(title??"").Trim();
  foreach(char c in Path.GetInvalidFileNameChars())title=title.Replace(c,' ');
  if(title.Length>60)title=title.Substring(0,60);
  return String.IsNullOrWhiteSpace(title)?"壁纸":title.Trim();
 }
 static string FeaturePath(string key){
  if(!System.Text.RegularExpressions.Regex.IsMatch(key,"^[0-9A-F]{64}$"))throw new InvalidDataException();
  return Path.Combine("features",key+".json");
 }
 static Features Analyze(string id,string path,string name){
  string file=FeaturePath(id);
  if(File.Exists(Data(file))){
   try{
    var f=ReadData<Features>(file);
    if((f.Semantic!=null && f.Semantic.Length>0)||!File.Exists(Data(Vision.ModelName)))return f;
   }catch(Exception){}
  }
  var features=Features.Extract(path,name);
  SaveData(file,features);
  return features;
 }
 static Features Cached(string id){
  try{return ReadData<Features>(FeaturePath(id));}catch{return null;}
 }
 static void Record(string id,string action,Features f){
  var row=new {time=DateTimeOffset.Now.ToString("o"),hash=id,action=action,tags=f.Tags};
  File.AppendAllText(Data("choices.jsonl"),json.Serialize(row)+Environment.NewLine);
 }
 static string Archive(byte[] b,string title,string key,string credit,string author,string license,string why){
  string id=Hash(b), ext=ImageType(b,false);
  Directory.CreateDirectory(recent);
  var h=History();
  var e=h.LastOrDefault(x=>x.Hash==id);
  if(e!=null && Path.GetFileName(e.Name)==e.Name){
   string prior=Path.Combine(recent,e.Name);
   if(File.Exists(prior) && FileHash(prior)==id)return prior;
  }
  string day=DateTime.Now.ToString("yyyy-MM-dd");
  string prefix=day+"  "+Clean(title);
  string matched=SameFolder(FavoriteFolder(),recent)?ExistingImage(recent,b.Length,id):null;
  string name=matched==null?prefix+ext:Path.GetFileName(matched);
  if(matched==null && File.Exists(Path.Combine(recent,name)))name=prefix+"  "+id.Substring(0,10)+ext;
  string path=Path.Combine(recent,name);
  if(!File.Exists(path))Write(path,b,false);
  if(FileHash(path)!=id)throw new IOException("同名文件不同，已保留原文件");
  h.Add(new Entry{Day=day,Name=name,Hash=id,Key=key,Credit=credit,Author=author,License=license,Reason=why});
  SaveData("history.json",h);return path;
 }
 // Only transitions on a different wallpaper count. The initial desktop and our own switches stay neutral.
 static void Observe(){
  Locked(delegate{
   var p=Load();
   var ids=new List<string>();
   foreach(var path in Current()){
    byte[] b=File.ReadAllBytes(path);string id=Hash(b);
    if(ids.Contains(id))continue;
    ids.Add(id);
    if(p.Screens.Contains(id))continue;
    var f=Analyze(id,path,ShortName(path));
    bool external=p.Screens.Count>0 && !path.StartsWith(active+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    // During migration we can sometimes identify a recent choice from Windows Photos.
    if(p.Screens.Count==0 && path.IndexOf(@"\PhotosAppBackground\",StringComparison.OrdinalIgnoreCase)>=0){
     var h=History();
     external=h.Any(e=>e.Hash==id) && h.Last().Hash!=id;
    }
    if(external){
     Archive(b,ShortName(path),"manual:"+id,"外部切换",null,null,"外部切换");
     p.Record(id,.35);
     Record(id,"external",f);
    }
    p.Shown(id);
   }
   if(ids.Count>0 && !p.Screens.SequenceEqual(ids)){p.Screens=ids;Commit(p);}
   return true;
  });
 }
 static string React(string file,string signal){
  return Locked(delegate{
   string id=FileHash(file);
   if(pending!=null && file==pending.Path && id!=pending.Id)throw new IOException("图片已更改，请重新选择");
   var f=Analyze(id,file,ShortName(file));
   var p=Load();
   string msg=signal=="like"?SaveFavorite(file,id):"已更新偏好";
   if(signal=="like" && !p.Saved.ContainsKey(id))p.Saved[id]="";
   if(signal=="like" && pending!=null && pending.Id==id && Feeds.Allowed(pending.Web,Feeds.All)){
    var web=pending.Web;
    p.Saved[id]=web.source;
    SaveData(Path.Combine("credits",id+".json"),new Entry{
     Hash=id,Key=web.source,Credit=web.copyright,License=web.license,Author=web.author});
   }
   p.Record(id,signal=="like"?1:signal=="less"?-1:0);
   if(signal=="dislike" || signal=="less")
    p.Hidden[id]=pending!=null && pending.Id==id && pending.Web!=null?pending.Web.source:"local:"+id;
   Commit(p);Record(id,signal,f);return msg;
  });
 }
 static Ranker Profile(Preferences p){
  var r=new Ranker();
  foreach(var pair in p.Votes.OrderByDescending(x=>x.Value.When).Take(160)){
   var f=Cached(pair.Key);
   if(f==null)continue;
   double days=Math.Max(0,(DateTime.UtcNow.Ticks-pair.Value.When)/(double)TimeSpan.TicksPerDay);
   r.examples.Add(new KeyValuePair<Features,double>(f,pair.Value.Weight*Math.Pow(.5,days/100)));
  }
  r.recent=p.Recent.Select(Cached).Where(x=>x!=null).ToList();return r;
 }
 static PanelModel PanelState(){
  Observe();
  return Locked(delegate{
   var p=Load();
   if(pending!=null && (p.IsSaved(pending.Id) || SavedSource(p,pending.Web) ||
      !File.Exists(pending.Path) || FileHash(pending.Path)!=pending.Id))ForgetSelection();
   var ranks=Profile(p);
   string summary=String.Join(" · ",ranks.examples.Where(x=>x.Value>0)
     .SelectMany(x=>x.Key.Tags.Select(t=>new {Tag=t,Weight=x.Value})).GroupBy(t=>t.Tag)
     .OrderByDescending(g=>g.Sum(t=>t.Weight)).Select(g=>g.Key).Take(6));
   var model=new PanelModel{Fresh=p.Fresh,FeedMask=p.EnabledFeeds(),Folder=p.Folder,Summary=summary,
      Likes=p.Votes.Count(v=>v.Value.Weight>0)};
   string path=null,id=null;
   if(pending!=null){path=pending.Path;id=pending.Id;}
   else foreach(var file in Current()){
    var hash=FileHash(file);
    if(!p.IsSaved(hash)){path=file;id=hash;break;}
   }
   if(path==null)return model;
   string title=pending==null?ShortName(path):pending.Title;
   var f=Analyze(id,path,title);
   Vote vote;
   bool rated=p.Votes.TryGetValue(id,out vote);
   string note=rated?(vote.Weight<0?"已标记少推荐":vote.Weight==1?"已喜欢":vote.Weight>=.8?"手动设置":"外部切换 · 轻微偏好，可撤销"):
    p.Hidden.ContainsKey(id)?"已标记不喜欢":pending!=null?pending.Reason:(p.LastPick==id?p.Reason:"当前壁纸 · 尚未标记");
   var item=History().LastOrDefault(x=>x.Hash==id);
   string receipt=Path.Combine("credits",id+".json");
   if((item==null || String.IsNullOrEmpty(item.License)) && File.Exists(Data(receipt))){
    try{var saved=ReadData<Entry>(receipt);if(saved!=null && saved.Hash==id)item=saved;}
    catch(Exception ex){Log(ex.Message);}
   }
   string detail=path,link="";
   if(pending!=null && pending.Web!=null){
    link=pending.Web.source;
    detail=pending.Web.license+"  "+pending.Web.author+Environment.NewLine+link;
   }else if(item!=null && !String.IsNullOrEmpty(item.License)){
    link=item.Key;detail=item.License+"  "+item.Author+Environment.NewLine+link;
   }
   if(Feeds.Page(link)==0)link="";
   model.Path=path;model.Title=title;model.Tags=String.Join(" · ",f.Tags);model.Detail=detail;
   model.IsPreview=pending!=null;model.Disliked=p.Hidden.ContainsKey(id);model.Link=link;model.Reason=note;
   return model;
  });
 }
 static void Command(string action,string arg){
  if(action=="like" || action=="less" || action=="undo" || action=="dislike"){
   React(arg,action);
   if(action=="like" && pending!=null && pending.Path==arg)ForgetSelection();
   return;
  }
  if(action=="preview"){Browse(arg);return;}
  if(action=="back"){ForgetSelection();return;}
  if(action=="apply"){ApplySelection(arg);return;}
  if(action=="next"){Recommend(false);return;}
  if(action=="open"){Directory.CreateDirectory(recent);Process.Start("explorer.exe","\""+recent+"\"");return;}
  Locked(delegate{
   var p=Load();
   if(action=="feeds")p.SetFeeds(Int32.Parse(arg));
   if(action=="folder"){
    if(!String.IsNullOrEmpty(arg) && !Directory.Exists(arg))throw new IOException("无法打开指定目录");
    p.Folder=arg??"";
   }
   if(action=="fresh")p.Fresh=Math.Max(10,Math.Min(60,Int32.Parse(arg)));
   Commit(p);return true;
  });
 }
}
