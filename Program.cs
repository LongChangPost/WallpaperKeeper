using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

public partial class Keeper {
 sealed class Listener:Form {
  readonly System.Windows.Forms.Timer settle=new System.Windows.Forms.Timer{Interval=900};
  FileSystemWatcher changes;
  protected override void SetVisibleCore(bool visible){base.SetVisibleCore(false);}
  public Listener(){
   ShowInTaskbar=false;
   var handle=Handle;
   settle.Tick+=delegate{
    settle.Stop();
    try{Observe();}catch(Exception e){Log(e.Message);}
   };
   string dir=Path.GetDirectoryName(Cache);
   if(Directory.Exists(dir)){
    changes=new FileSystemWatcher(dir,"TranscodedWallpaper*"){SynchronizingObject=this};
    changes.Changed+=delegate{Schedule();};changes.Created+=delegate{Schedule();};
    changes.Renamed+=delegate{Schedule();};changes.EnableRaisingEvents=true;
   }
   Schedule();
  }
  void Schedule(){settle.Stop();settle.Start();}
  protected override void WndProc(ref Message m){
   base.WndProc(ref m);
   if(m.Msg==0x001A || m.Msg==0x0320 || m.Msg==0x007E)Schedule();
  }
  protected override void Dispose(bool disposing){
   if(disposing){settle.Dispose();if(changes!=null)changes.Dispose();}
   base.Dispose(disposing);
  }
 }
 static void Watch(){
  using(var singleton=new Mutex(false,"WallpaperKeeper.Watch.v3")){
   try{if(!singleton.WaitOne(0))return;}catch(AbandonedMutexException){}
   try{
    using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,"WallpaperKeeper.Stop.v3"))
    using(var form=new Listener()){
     var registration=ThreadPool.RegisterWaitForSingleObject(stop,delegate(object state,bool timeout){
      try{form.BeginInvoke((Action)delegate{form.Close();});}catch(InvalidOperationException){}
     },null,Timeout.Infinite,true);
     try{Application.Run(form);}finally{registration.Unregister(null);}
    }
   }finally{singleton.ReleaseMutex();}
  }
 }
 [STAThread] public static int Main(string[] args){
  Shell.Initialize();
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  string mode=args.Length>0?args[0]:"favorite";
  try{
   Directory.CreateDirectory(recent);
   switch(mode){
    case "panel": Shell.RunPanel(delegate{return new TastePanel(PanelState,Command);});break;
    case "watch": Watch();break;
    case "stop":
     EventWaitHandle stop;
     if(EventWaitHandle.TryOpenExisting("WallpaperKeeper.Stop.v3",out stop)){
      using(stop)stop.Set();
     }
     break;
    case "daily": Recommend(true);break;
    case "prepare": Recommend(false,true);break;
    case "observe": Observe();break;
    case "init":
     Locked(delegate{
      if(!File.Exists(Data("preferences.json"))){
       var h=History();
       Commit(new Preferences{Online=args.Contains("--online"),LastDay=h.Any()?h.Last().Day:""});
      }
      return true;
     });
     Observe();break;
    default:
     var files=args.Length==0?Current():args;
     if(!ChooseFavorites(null,false))return 0;
     var result=files.Select(f=>React(f,"like")).ToArray();
     Notify(result.Length==1?result[0]:"已收藏 "+result.Length+" 张壁纸，重复图片只保存一次",true);
     break;
   }
   return 0;
  }catch(Exception ex){
   Log(ex.ToString());
   if(mode=="panel" || mode=="favorite" || File.Exists(mode))Notify(ex.Message,false);
   return 1;
  }
 }
}
