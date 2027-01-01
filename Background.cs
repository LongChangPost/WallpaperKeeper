using System;
using System.Runtime.InteropServices;
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")] interface IWallpaper {
 void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id,[MarshalAs(UnmanagedType.LPWStr)] string path);
 [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id);
 [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint i);
 uint GetMonitorDevicePathCount();
}
public static class Background {
 static IWallpaper Create(){return (IWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")));}
 public static string[] Read(){
 var w=Create();
 var paths=new string[w.GetMonitorDevicePathCount()];for(uint i=0;i<paths.Length;i++)paths[i]=w.GetWallpaper(w.GetMonitorDevicePathAt(i));return paths;
 }
 public static void Apply(string file){Create().SetWallpaper(null,file);}
}
