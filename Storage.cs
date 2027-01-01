using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class Entry {
 public string Day, Name, Hash, Key, Credit, License, Author, Reason;
}
public class Photo {
 public string enddate, urlbase, copyright, source, license, author, preview;
 public bool wp;
}

public partial class Keeper {
 public static string home=AppDomain.CurrentDomain.BaseDirectory;
 public static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"壁纸收藏");
 static string Data(string name){return Path.Combine(home,name);}
 static string recent {get{return Path.Combine(root,"全部壁纸（自动保存）");}}
 static string active {get{return Data("current");}}
 static JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=64000000};
 static string Cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes\TranscodedWallpaper");
 public static string Hash(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","");}
 static string FileHash(string file){return Hash(File.ReadAllBytes(file));}
 static void Log(string line){
  try{File.AppendAllText(Data("daily.log"),DateTime.Now.ToString("s")+" "+line+Environment.NewLine);}catch{}
 }
 static void Write(string path,byte[] data,bool replace){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllBytes(tmp,data);
   if(replace && File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 static void SaveData(string file,object o){Write(Data(file),Encoding.UTF8.GetBytes(json.Serialize(o)),true);}
 static T ReadData<T>(string file){return json.Deserialize<T>(File.ReadAllText(Data(file)));}
 static string ImageType(byte[] b,bool daily){
  using(var s=new MemoryStream(b))using(var im=Image.FromStream(s,false,true)){
   var id=im.RawFormat.Guid;
   if(daily && (im.Width<1920 || im.Height<1080 || id!=ImageFormat.Jpeg.Guid))throw new InvalidDataException("图片分辨率或格式不符合要求");
   if(id==ImageFormat.Jpeg.Guid)return ".jpg";
   if(id==ImageFormat.Png.Guid)return ".png";
   if(id==ImageFormat.Bmp.Guid)return ".bmp";
   throw new InvalidDataException("无法识别壁纸格式");
  }
 }
 // Favorites are user-owned. No automatic rotation runs in this directory.
 public static string Favorite(string file){
  var b=File.ReadAllBytes(file);
  string ext=ImageType(b,false), hash=Hash(b);
  foreach(var f in Directory.CreateDirectory(root).GetFiles()){
   if(f.Length==b.Length && FileHash(f.FullName)==hash)return "已收藏过这张壁纸";
  }
  string name=ShortName(file);
  if(!Regex.IsMatch(name,@"^\d{4}-\d{2}-\d{2}  .+")) name=DateTime.Now.ToString("yyyy-MM-dd  HHmmss")+"  "+hash.Substring(0,8);
  string dest=Path.Combine(root,name+ext);
  if(File.Exists(dest))dest=Path.Combine(root,name+"  "+hash.Substring(0,8)+ext);
  Write(dest,b,false);
  return "已保存到桌面的「壁纸收藏」";
 }
 static string[] Current(){
  try{
   var files=Background.Read().Where(p=>!String.IsNullOrEmpty(p) && !p.StartsWith(@"\\") && File.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(files.Length>0)return files;
  }catch(Exception e){Log(e.Message);}
  if(!File.Exists(Cache))throw new IOException("暂时读不到当前桌面壁纸");
  return new[]{Cache};
 }
 public static void Switch(string path){
  Background.Apply(path);
  for(int i=0;i<12;i++){
   Thread.Sleep(350);
   var screens=Background.Read();
   if(screens.Length>0 && screens.All(f=>String.Equals(f,path,StringComparison.OrdinalIgnoreCase)))return;
  }
  throw new IOException("屏幕壁纸核对失败");
 }

 static void Notify(string text,bool ok){
  using(var form=new Form()){
   form.Text="壁纸收藏";form.TopMost=true;form.StartPosition=FormStartPosition.CenterScreen;form.ClientSize=new Size(410,110);
   form.Controls.Add(new Label{Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Microsoft YaHei UI",11)});
   using(var timer=new System.Windows.Forms.Timer{Interval=ok?1700:6000}){
    timer.Tick+=delegate{form.Close();};timer.Start();Application.Run(form);
   }
  }
 }
}
