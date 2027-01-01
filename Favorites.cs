using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Diagnostics;
using System.Text.RegularExpressions;

public partial class Keeper {
 // Independent of both the recommendation source and the automatic archive.
 // A separate file also lets the panel and the hotkey share a choice across upgrades.
 const string FolderSetting="favorite-folder.json";
 const string SavedNotice="这张图已收藏，请到「我的喜欢」查看。";
 sealed class PriorChoice {public string action{get;set;} public string hash{get;set;}}
 static void RestoreSaved(Preferences p){
  p.Saved=new Dictionary<string,string>();
  foreach(var pair in p.Votes)if(pair.Value.Weight>=1)p.Saved[pair.Key]="";
  // A confirmed like survives an undo or a folder change. Unrelated files in
  // the destination directory should never be mistaken for likes.
  if(File.Exists(Data("choices.jsonl")))foreach(string line in File.ReadLines(Data("choices.jsonl"))){
   try{
    var item=json.Deserialize<PriorChoice>(line);
    if(item!=null && item.action=="like" && Regex.IsMatch(item.hash??"",@"\A[0-9a-fA-F]{64}\z"))
     p.Saved[item.hash.ToUpperInvariant()]="";
   }catch(ArgumentException){}catch(InvalidOperationException){}
  }
  if(p.Saved.Count==0)return;
  foreach(var entry in History())
   if(entry.Hash!=null && p.Saved.ContainsKey(entry.Hash) && Feeds.Page(entry.Key)!=0)p.Saved[entry.Hash]=entry.Key;
  foreach(string id in p.Saved.Keys.ToArray()){
   if(!Regex.IsMatch(id,@"\A[0-9A-F]{64}\z"))continue;
   string file=Path.Combine("credits",id+".json");
   if(!File.Exists(Data(file)))continue;
   try{
    var credit=ReadData<Entry>(file);
    if(credit!=null && credit.Hash==id && Feeds.Page(credit.Key)!=0)p.Saved[id]=credit.Key;
   }catch(Exception ex){Log(ex.Message);}
  }
 }
 public static string FavoriteFolder(){
  if(!File.Exists(Data(FolderSetting)))return "";
  try{return ReadData<string>(FolderSetting)??"";}
  catch(Exception e){Log(e.Message);return "";}
 }
 static string LocalFolder(string path){
  if(String.IsNullOrWhiteSpace(path)||!Regex.IsMatch(path,@"^[A-Za-z]:[\\/]"))
   throw new IOException("请选择这台电脑上的文件夹。");
  string full=Path.GetFullPath(path);
  var drive=new DriveInfo(Path.GetPathRoot(full));
  if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable && drive.DriveType!=DriveType.Ram)
   throw new IOException("请使用本机磁盘或可移动硬盘。");
  if(!Directory.Exists(full))throw new DirectoryNotFoundException("收藏目录不可用，请连接磁盘或重新选择文件夹。");
  return full;
 }
 public static void SetFavoriteFolder(string path){
  string folder=LocalFolder(path);
  // Confirm we can actually create a file. Do not write to existing user files.
  string probe=Path.Combine(folder,".shijing-"+Guid.NewGuid().ToString("N")+".tmp");
  using(var check=new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.DeleteOnClose)){
   check.WriteByte(1);check.Flush(true);
  }
  Locked(delegate{SaveData(FolderSetting,folder);return true;});
 }
 public static bool ChooseFavorites(IWin32Window owner,bool change){
  using(var gate=new System.Threading.Mutex(false,"WallpaperKeeper.FavoriteChoice.v1")){
   try{
    if(!gate.WaitOne(0)){
     MessageBox.Show(owner,"请先在已打开的窗口中选择收藏位置。","拾景");
     return false;
    }
   }catch(System.Threading.AbandonedMutexException){}
   try{
    string previous=FavoriteFolder();
    bool available=Directory.Exists(previous);
    if(!change && available)return true;
    string title=change?"更改收藏位置（原有文件保留在原处）":
     previous.Length==0?"选择收藏位置，以后点「喜欢」就把原图保存到这里":"原收藏位置不可用，请重新选择";
    while(true){
     string selected;
     try{selected=FavoritePicker.Open(owner,available?previous:root);}
     catch(COMException){
      using(var dialog=new FolderBrowserDialog{Description=title,SelectedPath=available?previous:root,ShowNewFolderButton=true}){
       selected=dialog.ShowDialog(owner)==DialogResult.OK?dialog.SelectedPath:null;
      }
     }
     if(String.IsNullOrEmpty(selected))return false;
     if(SameFolder(selected,recent) && MessageBox.Show(owner,
      "这里还会自动保存用过的所有壁纸。要把喜欢的图片和全部壁纸放在一起吗？\n选「否」可以另选或新建文件夹。",
      "拾景",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)continue;
     try{SetFavoriteFolder(selected);return true;}
     catch(Exception ex){
      if(MessageBox.Show(owner,"无法保存到所选位置。\n"+ex.Message+"\n请重新选择可写的本地文件夹。","拾景",MessageBoxButtons.RetryCancel,MessageBoxIcon.Warning)!=DialogResult.Retry)return false;
     }
    }
   }finally{gate.ReleaseMutex();}
  }
 }
 public static void OpenFavorites(){
  string dir=LocalFolder(FavoriteFolder());
  Process.Start(new ProcessStartInfo{FileName=dir,UseShellExecute=true,Verb="open"});
 }
 static bool SameFolder(string left,string right){
  return !String.IsNullOrEmpty(left) && !String.IsNullOrEmpty(right) &&
   String.Equals(Path.GetFullPath(left).TrimEnd('\\'),Path.GetFullPath(right).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
 }
 static string ExistingImage(string folder,int length,string hash){
  foreach(var f in new DirectoryInfo(folder).EnumerateFiles()){
   if(!Regex.IsMatch(f.Extension,@"^\.(jpe?g|png|bmp)$",RegexOptions.IgnoreCase))continue;
   if(pending!=null && pending.Web!=null && String.Equals(f.FullName,pending.Path,StringComparison.OrdinalIgnoreCase))continue;
   try{
    if((f.Attributes&FileAttributes.ReparsePoint)==0 && f.Length==length && FileHash(f.FullName)==hash)return f.FullName;
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  return null;
 }
 static string SaveFavorite(string file,string expectedHash){
  string folder=LocalFolder(FavoriteFolder());
  byte[] bytes=File.ReadAllBytes(file);
  string ext=ImageType(bytes,false),hash=Hash(bytes);
  if(hash!=expectedHash)throw new IOException("图片已变化，请重新预览。");
  string title=pending!=null && pending.Path==file?Clean(pending.Title):ShortName(file);
  string prefix=Regex.IsMatch(title,@"^\d{4}-\d{2}-\d{2}  .+")?title:DateTime.Now.ToString("yyyy-MM-dd")+"  "+title;
  if(ExistingImage(folder,bytes.Length,hash)!=null)return "已经收藏过这张图片\n"+folder;
  string dest=Path.Combine(folder,prefix+ext);
  for(int n=1;File.Exists(dest)||Directory.Exists(dest);n++){
   dest=Path.Combine(folder,prefix+"  "+hash.Substring(0,8)+(n==1?"":"-"+n)+ext);
  }
  // Never silently create a missing destination or fall back to the desktop.
  string tmp=Path.Combine(folder,".shijing-"+Guid.NewGuid().ToString("N")+".part");
  try{
   using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    stream.Write(bytes,0,bytes.Length);stream.Flush(true);
   }
   File.Move(tmp,dest);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
  return "已收藏原图\n"+folder;
 }
}

// Windows' native folder chooser supports typing a path and making a new folder.
internal static class FavoritePicker {
 [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IShellItem {
  void BindToHandler();void GetParent();
  void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)]out string name);
 }
 [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IFileDialog {
  [PreserveSig]int Show(IntPtr window);
  void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();void Advise();void Unadvise();
  void SetOptions(uint options);void GetOptions(out uint options);
  void SetDefaultFolder(IShellItem folder);void SetFolder(IShellItem folder);
  void GetFolder();void GetCurrentSelection();void SetFileName();void GetFileName();
  void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
  void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string label);
  void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string label);void GetResult(out IShellItem item);
 }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
 static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid id,out IShellItem item);
 public static string Open(IWin32Window owner,string initial){
  var dialog=(IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
  IShellItem folder=null,result=null;
  try{
   uint flags;dialog.GetOptions(out flags);
   dialog.SetOptions(flags|0x20u|0x40u|0x800u|0x02000000u);
   dialog.SetTitle("拾景");dialog.SetFileNameLabel("收藏位置");dialog.SetOkButtonLabel("喜欢的图存这里");
   Guid id=typeof(IShellItem).GUID;
   if(Directory.Exists(initial) && SHCreateItemFromParsingName(initial,IntPtr.Zero,ref id,out folder)==0)dialog.SetFolder(folder);
   int hr=dialog.Show(owner==null?IntPtr.Zero:owner.Handle);
   if(hr==unchecked((int)0x800704C7))return null;
   Marshal.ThrowExceptionForHR(hr);
   dialog.GetResult(out result);
   string name;result.GetDisplayName(0x80058000u,out name);
   return name;
  }finally{
   if(result!=null)Marshal.ReleaseComObject(result);
   if(folder!=null)Marshal.ReleaseComObject(folder);
   Marshal.ReleaseComObject(dialog);
  }
 }
}
