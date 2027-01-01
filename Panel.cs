using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

public class PanelModel {
 public string Path,Title,Tags,Summary,Folder,Reason,Detail,Link;
 public int Fresh=30,Likes,FeedMask;
 public bool IsPreview,Disliked;
}

public class TastePanel:Form {
 readonly Func<PanelModel> read;
 readonly Action<string,string> run;
 readonly ToolTip tip=new ToolTip{AutoPopDelay=13000,InitialDelay=480,ReshowDelay=150};
 readonly System.Windows.Forms.Timer defer=new System.Windows.Forms.Timer{Interval=430};
 readonly ContextMenuStrip feedbackMenu=new ContextMenuStrip();
 FileSystemWatcher feedbackChanges;
 readonly Dictionary<string,Hot> actions=new Dictionary<string,Hot>();
 readonly string settings=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"appearance.txt");
 readonly string shortcut="Ctrl + Alt + W    收藏当前桌面壁纸";
 PanelModel m;
 bool dark,focus,busy,browsing,started,hasPending;
 string note="",favoritePath="";
 int fresh=30;
 DateTime loaded;
 float ratio;
 Bitmap frame,photo;
 string loadedPhoto;
 const int W=1068,H=653;
 int D(int n){return (int)Math.Round(ratio*n);}
 public TastePanel(Func<PanelModel> load,Action<string,string> command){
  read=load;run=command;
  try{
   if(File.Exists(settings)){
    dark=Shell.IsDark();
    focus=File.ReadAllLines(settings).Skip(1).FirstOrDefault()=="focus";
   }
  }catch(IOException){}
  Text="拾景";
  DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
  StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;
  MaximizeBox=false;AllowDrop=true;KeyPreview=true;
  SetSize(Shell.Dpi(null),Screen.FromPoint(Cursor.Position).WorkingArea);
  Shell.DarkTitle(this,dark);
  DpiChanged+=delegate(object sender,DpiChangedEventArgs e){
   BeginInvoke((Action)delegate{if(!IsDisposed){SetSize(e.DeviceDpiNew,Screen.FromControl(this).WorkingArea);LayoutActions();Render();}});
  };
  defer.Tick+=delegate{if(actions["slider"].Capture)return;defer.Stop();if(!busy && hasPending)Submit("fresh","");};
  feedbackMenu.Items.Add("撤销这张壁纸的偏好",null,delegate{if(!busy&&m!=null&&!String.IsNullOrEmpty(m.Path))Submit("undo",m.Path);});
  Add("back","返回当前桌面","离开预览，查看当前桌面",delegate{Submit("back","");});
  Add("file","打开图片","选择本地图片预览，也可以直接拖入窗口",ChooseFile);
  Add("theme","切换深浅色","切换浅色或深色",delegate{dark=!dark;Appearance();});
  Add("focus","切换大图","切换大图与偏好面板",delegate{focus=!focus;Appearance();});
  Add("open","全部壁纸","打开自动保存的壁纸文件夹",delegate{run("open","");});
  Add("favorites","我的喜欢","打开收藏目录",delegate{if(SelectFavorites(false))Keeper.OpenFavorites();});
  Add("destination","更改收藏位置","选择「喜欢」的保存位置，已有收藏会保留在原处",delegate{SelectFavorites(true);});
  Add("like","喜欢","保存原图到收藏目录。右键可撤销偏好",delegate{if(SelectFavorites(false))Submit("like",m.Path);});
  Add("less","少推荐","减少相似画面，自动预览下一张",delegate{Submit("less",m.Path);});
  Add("dislike","不喜欢","撤销这张图的偏好并跳过它，保留收藏文件",delegate{Submit("dislike",m.Path);});
  Add("preview","换一张","预览其他推荐，保持桌面不变",delegate{Submit("preview","");});
  Add("apply","设为壁纸","将预览图设为桌面壁纸",delegate{Submit("apply",m.Path);});
  Add("slider","新鲜感","拖动或使用左右方向键调节",delegate{});
  foreach(int id in Feeds.Ids){
   int feed=id;
   Add("feed"+feed,Feeds.Name(feed),Feeds.Description(feed),delegate{Submit("feeds",(m.FeedMask^feed).ToString());});
   actions["feed"+feed].AccessibleRole=AccessibleRole.CheckButton;
  }
  Add("origin","查看来源","打开作品页面，查看原图和授权信息",delegate{
   if(Feeds.Page(m.Link)!=0)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(m.Link){UseShellExecute=true});
  });
  Add("folder","选择本地图库","选择本地图片文件夹",ChooseFolder);
  Add("clear","移除本地图库","保留原文件，停止从此目录选图",delegate{
   Submit("folder","");
  });
  actions["like"].ContextMenuStrip=feedbackMenu;
  actions["dislike"].ContextMenuStrip=feedbackMenu;
  LayoutActions();Render();
  Shown+=delegate{
   started=true;
   // A shortcut can save the current picture from a separate process.
   feedbackChanges=new FileSystemWatcher(Keeper.home,"choices.jsonl"){
    SynchronizingObject=this,NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.FileName};
   feedbackChanges.Changed+=RefreshFeedback;feedbackChanges.Created+=RefreshFeedback;
   feedbackChanges.EnableRaisingEvents=true;
   BeginInvoke((Action)delegate{
    if(IsDisposed)return;
    RefreshFavoritePath();
    if(String.IsNullOrEmpty(favoritePath))SelectFavorites(false);
    Submit("","");
   });
  };
  Activated+=delegate{
   if(started&&!busy&&!browsing&&!hasPending && DateTime.UtcNow-loaded>TimeSpan.FromSeconds(2))Submit("","");
  };
  DragEnter+=delegate(object sender,DragEventArgs e){
   if(!busy && e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;
  };
  DragDrop+=delegate(object sender,DragEventArgs e){
   var files=e.Data.GetData(DataFormats.FileDrop) as string[];
   if(!busy && files!=null && files.Length>0 && File.Exists(files[0]))Submit("preview",files[0]);
  };
  KeyDown+=delegate(object sender,KeyEventArgs e){
   if(busy)return;
   if(e.KeyCode==Keys.Escape){
    if(focus){focus=false;Appearance();}
    else if(m!=null&&m.IsPreview)Submit("back","");
   }
   if(e.Control && e.KeyCode==Keys.O){e.SuppressKeyPress=true;ChooseFile();}
  };
  FormClosing+=delegate(object sender,FormClosingEventArgs e){
   if(e.CloseReason!=CloseReason.UserClosing)return;
   if(busy){e.Cancel=true;Message("正在处理，请稍后关闭。");return;}
   if(hasPending)try{run("fresh",fresh.ToString());}catch(Exception ex){e.Cancel=true;Message(ex.Message);}
  };
 }
 void RefreshFeedback(object sender,FileSystemEventArgs e){
  if(!IsDisposed && !busy && !browsing && !hasPending && m!=null && !String.IsNullOrEmpty(m.Path))Submit("","");
 }
 void SetSize(int dpi,Rectangle work){
  ratio=Math.Min(dpi/96f,Math.Min((work.Width-38)/(float)W,(work.Height-82)/(float)H));
  ratio=Math.Max(.5f,ratio);
  ClientSize=new Size(D(W),D(H));
 }
 void Appearance(){
  try{File.WriteAllLines(settings,new[]{dark?"dark":"light",focus?"focus":"normal"});}
  catch(Exception ex){note=ex.Message;}
  Shell.DarkTitle(this,dark);LayoutActions();Render();
 }
 void Add(string id,string name,string hint,Action action){
  var h=new Hot(this,id){AccessibleName=name,Cursor=Cursors.Hand,TabStop=true};
  h.Click+=delegate{if(!busy)try{action();}catch(Exception e){Message(e.Message);}};
  actions.Add(id,h);Controls.Add(h);tip.SetToolTip(h,hint);
 }
 void Place(string name,int x,int y,int w,int h,bool visible=true,bool enabled=true){
  var hot=actions[name];hot.SetBounds(D(x),D(y),D(w),D(h));
  hot.Visible=visible;hot.Enabled=enabled;
 }
 void LayoutActions(){
  SuspendLayout();
  bool available=m!=null,canPreview=available && (m.FeedMask!=0 || !String.IsNullOrEmpty(m.Folder));
  bool empty=available && String.IsNullOrEmpty(m.Path);
  bool local=available&&!String.IsNullOrEmpty(m.Folder),pending=available&&m.IsPreview;
  Place("back",158,15,140,42,pending);
  Place("favorites",442,16,115,40);Place("destination",559,16,65,40);
  Place("file",640,15,119,42);Place("theme",797,14,44,44);
  Place("focus",849,14,44,44);Place("open",909,16,129,40);
  if(empty){
   Place("like",0,0,1,1,false,false);Place("less",0,0,1,1,false,false);
   Place("dislike",0,0,1,1,false,false);Place("apply",0,0,1,1,false,false);
   Place("preview",focus?468:302,384,132,44,canPreview,canPreview);
  }else if(focus){
   Place("like",454,544,99,46,true,available);Place("less",562,544,99,46,true,available);
   Place("dislike",670,544,99,46,true,available);Place("preview",778,544,99,46,true,canPreview);
   Place("apply",886,544,129,46,true,pending);
  }else{
   Place("like",30,565,105,46,true,available);Place("less",145,565,105,46,true,available);
   Place("dislike",260,565,105,46,true,available);Place("preview",439,565,112,46,true,canPreview);
   Place("apply",561,565,145,46,true,pending);
  }
  Place("slider",752,252,272,36,!focus,available);
  for(int i=0;i<Feeds.Ids.Length;i++){
   int id=Feeds.Ids[i];string key="feed"+id;
   Place(key,753,388+i*39,268,38,!focus,available);
   actions[key].AccessibleName=Feeds.Name(id)+(available && (m.FeedMask&id)!=0?"，已勾选":"，未勾选");
  }
  Place("folder",753,551,local?224:268,47,!focus,available);Place("clear",981,554,40,40,!focus&&local);
  Place("origin",608,525,100,33,!focus && available && !String.IsNullOrEmpty(m.Link));
  if(available)tip.SetToolTip(actions["origin"],m.Detail);
  tip.SetToolTip(actions["folder"],local?m.Folder:"从本地文件夹挑选推荐，和「我的喜欢」分开设置");
  ResumeLayout(false);
 }
 void RefreshFavoritePath(){
  favoritePath=Keeper.FavoriteFolder();
  tip.SetToolTip(actions["favorites"],favoritePath.Length==0?"选择喜欢的壁纸保存位置":favoritePath);
  tip.SetToolTip(actions["destination"],favoritePath.Length==0?"选择本地收藏目录":"更改保存位置，已有图片保留在原处\n"+favoritePath);
  tip.SetToolTip(actions["like"],"收藏原图并预览下一张。收藏过的图片不再出现。\n"+favoritePath);
 }
 bool SelectFavorites(bool change){
  browsing=true;defer.Stop();
  try{
   string old=Keeper.FavoriteFolder();
   if(!Keeper.ChooseFavorites(this,change)){
    if(old.Length==0)Message("还没设置收藏位置，点「喜欢」时可以再选。");
    return false;
   }
   RefreshFavoritePath();
   if(change||old!=favoritePath)Message("收藏位置已设为 "+favoritePath);
   return true;
  }catch(Exception ex){Message(ex.Message);return false;}
  finally{browsing=false;loaded=DateTime.UtcNow;if(hasPending)defer.Start();}
 }
 void ChooseFile(){
  using(var file=new OpenFileDialog{Title="打开要预览的图片",Filter="壁纸图片|*.jpg;*.jpeg;*.bmp;*.png"}){
   browsing=true;
   try{if(file.ShowDialog(this)==DialogResult.OK)Submit("preview",file.FileName);}
   finally{browsing=false;}
  }
 }
 void ChooseFolder(){
  using(var dialog=new FolderBrowserDialog{Description="选择本地图库",ShowNewFolderButton=false}){
   if(m!=null && Directory.Exists(m.Folder))dialog.SelectedPath=m.Folder;
   browsing=true;
   try{if(dialog.ShowDialog(this)==DialogResult.OK)Submit("folder",dialog.SelectedPath);}
   finally{browsing=false;}
  }
 }
 void SetFresh(int n){
  if(busy)return;
  fresh=Math.Min(60,Math.Max(10,n));hasPending=true;
  defer.Stop();defer.Start();Render();
 }
 void Message(string text){note=text;Render();}

 static Task<PanelModel> Worker(Func<PanelModel> work){
  var t=new TaskCompletionSource<PanelModel>();
  var th=new Thread(delegate(){try{t.SetResult(work());}catch(Exception e){t.SetException(e);}});
  th.IsBackground=true;th.SetApartmentState(ApartmentState.STA);th.Start();return t.Task;
 }
 async void Submit(string action,string arg){
  if(busy || IsDisposed)return;
  busy=true;defer.Stop();
  bool rate=hasPending;int level=fresh;
  string feedback="";
  bool advance=action=="like"||action=="less"||action=="dislike";
  bool autoPreview=action=="" && (m==null || !String.IsNullOrEmpty(m.Path));
  Message(action=="like"?"正在保存原图…":advance||action=="preview"?"正在挑选下一张…":action=="apply"?"正在设置壁纸…":"正在读取…");
  try{
   var data=await Worker(delegate{
    if(rate)run("fresh",level.ToString());
    if(action!=""&&action!="fresh")run(action,arg);
    if(advance){
     feedback=action=="like"?"已保存到「我的喜欢」":action=="less"?"已减少相似推荐":"已跳过这张图";
     if(action=="like")BeginInvoke((Action)delegate{
      if(IsDisposed)return;
      m.Path=null;m.Link=null;m.IsPreview=false;
      UpdateImage();LayoutActions();Message("已保存到「我的喜欢」，正在挑选下一张…");
     });
     try{run("preview","");feedback+="，正在预览下一张。";}
     catch(Exception){feedback+="。暂时没有其他可用图片，可以打开本地图片。";}
    }
    var state=read();
    if(autoPreview && String.IsNullOrEmpty(state.Path) && (state.FeedMask!=0 || !String.IsNullOrEmpty(state.Folder))){
     try{run("preview","");return read();}
     catch(Exception){feedback="暂时没有可用的新图。可点「换一张」重试，或更换图源。";}
    }
    return state;
   });
   if(IsDisposed)return;
   hasPending=false;m=data;fresh=data.Fresh;RefreshFavoritePath();
   UpdateImage();
   LayoutActions();
   switch(action){
    case "apply":note="已设为桌面壁纸。";break;
    case "preview":note="正在预览，点击「设为壁纸」才会更换桌面。";break;
    case "like":case "less":case "dislike":note=feedback;break;
    case "undo":note="已撤销偏好，保留收藏文件。";break;
    case "fresh":note="已保存新鲜感比例。";break;
    case "feeds":case "folder":
     note=m.FeedMask==0 && String.IsNullOrEmpty(m.Folder)?"已暂停推荐。勾选图源或添加本地图库即可恢复。":
       m.FeedMask==0?"已切换到本地图库。":"图源已保存，下一张推荐使用新设置。";
     break;
    default:note=feedback!=""?feedback:m.IsPreview?"正在预览，桌面未改变。":favoritePath.Length==0?"点「我的喜欢」选择保存位置。":shortcut+"     ·     "+favoritePath;break;
   }
  }catch(Exception ex){note=ex.Message;}
  finally{busy=false;loaded=DateTime.UtcNow;if(!IsDisposed)Render();}
 }
 void UpdateImage(){
  if(String.IsNullOrEmpty(m.Path)){
   tip.SetToolTip(this,"");loadedPhoto=null;
   if(photo!=null){photo.Dispose();photo=null;}
   return;
  }
  tip.SetToolTip(this,(m.Title??"")+Environment.NewLine+(m.Detail??""));
  var file=new FileInfo(m.Path);
  string key=file.FullName+"|"+file.LastWriteTimeUtc.Ticks;
  if(key==loadedPhoto)return;
  using(var s=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
  using(var im=Image.FromStream(s)){
   double z=Math.Min(1,Math.Max(2048.0/im.Width,1152.0/im.Height));
   var next=new Bitmap(im,Math.Max(1,(int)(im.Width*z)),Math.Max(1,(int)(im.Height*z)));
   if(photo!=null)photo.Dispose();photo=next;loadedPhoto=key;
  }
 }
 void Render(){
  if(ratio<=0||IsDisposed)return;
  if(frame==null||frame.Size!=ClientSize){
   if(frame!=null)frame.Dispose();frame=new Bitmap(Math.Max(1,ClientSize.Width),Math.Max(1,ClientSize.Height));
  }
  var data=m??new PanelModel{Title="正在读取桌面…"};
  string name=Regex.Replace(data.Title??"",@"^\d{4}-\d\d-\d\d\s+","");
  using(var g=Graphics.FromImage(frame)){
   g.ScaleTransform(ratio,ratio);
   var s=new Surface(g,dark);
   string info=data.Reason??"";
   if(data.Disliked && !info.Contains("少推荐"))info="已标记不喜欢，可右键撤销";
   if(!String.IsNullOrEmpty(data.Link))info=Feeds.Site(data.Link)+"    ·    "+data.Detail.Split('\r','\n')[0]+"    ·    "+info;
   bool empty=m!=null && String.IsNullOrEmpty(data.Path);
   s.Draw(photo,name,data.Tags??"",data.Summary??"",data.Likes,fresh,!String.IsNullOrEmpty(data.Folder),
      data.FeedMask,empty,data.Disliked,focus,note,data.IsPreview,info,favoritePath.Length>0,!String.IsNullOrEmpty(data.Link));
   if(busy && !empty){
    var x=focus?778:439;
    s.Box(x,focus?544:565,focus?99:112,46,10,s.surface);
    s.Text("处理中…",x,focus?544:565,focus?99:112,46,13,s.muted,false,1);
   }
  }
  Invalidate(true);
 }
 protected override void OnPaint(PaintEventArgs e){
  if(frame!=null)e.Graphics.DrawImageUnscaled(frame,0,0);
 }
 protected override void Dispose(bool disposing){
  if(disposing){if(feedbackChanges!=null)feedbackChanges.Dispose();defer.Dispose();feedbackMenu.Dispose();tip.Dispose();if(frame!=null)frame.Dispose();if(photo!=null)photo.Dispose();}
  base.Dispose(disposing);
 }
 sealed class Hot:Button {
  readonly TastePanel panel;
  readonly bool slider;
  bool over,drag;
  public Hot(TastePanel parent,string name){
   panel=parent;slider=name=="slider";
   DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
   UseVisualStyleBackColor=false;
   if(slider)AccessibleRole=AccessibleRole.Slider;
  }
  void UpdateAt(int x){
   panel.SetFresh(10+(int)Math.Round(50*((Left+x)/panel.ratio-763)/249));
  }
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);
   if(panel.busy||e.Button!=MouseButtons.Left)return;
   if(slider){drag=true;Capture=true;UpdateAt(e.X);}
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);if(drag&&slider&&e.Button==MouseButtons.Left)UpdateAt(e.X);
  }
  protected override void OnMouseUp(MouseEventArgs e){
   if(slider&&drag){drag=false;Capture=false;UpdateAt(e.X);}
   base.OnMouseUp(e);
  }
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;Invalidate();}
  protected override bool IsInputKey(Keys key){return slider&&(key==Keys.Left||key==Keys.Right)||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){
   if(slider&&(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right)){panel.SetFresh(panel.fresh+(e.KeyCode==Keys.Left?-5:5));e.Handled=true;}
   base.OnKeyDown(e);
  }
  protected override void OnPaint(PaintEventArgs e){
   if(panel.frame==null)return;
   var g=e.Graphics;g.DrawImageUnscaled(panel.frame,-Left,-Top);g.SmoothingMode=SmoothingMode.AntiAlias;
   if(!Enabled||panel.busy)return;
   using(var p=Art.Shape(1,1,Width-2,Height-2,Math.Max(3,panel.D(9)))){
    if(over&&!slider)using(var b=new SolidBrush(Color.FromArgb(32,109,139,219)))g.FillPath(b,p);
    if(Focused&&ShowFocusCues)using(var pen=new Pen(Art.C(0x6587FA),2))g.DrawPath(pen,p);
   }
  }
 }
}
