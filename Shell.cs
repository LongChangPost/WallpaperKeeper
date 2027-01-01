using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

public static class Shell {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,int flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr screen,int type,out int x,out int y);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern int SHDefExtractIcon(string path,int index,uint flags,out IntPtr big,out IntPtr small,uint size);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr arg,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr hwnd,string key,IntPtr value);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr hwnd,string key);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    delegate bool WindowCallback(IntPtr window,IntPtr unused);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback,IntPtr unused);

    public static void Initialize(){
        // Before WinForms creates its first native control. An existing manifest takes priority.
        try{SetProcessDpiAwarenessContext(new IntPtr(-4));}
        catch(EntryPointNotFoundException){SetProcessDPIAware();}
    }
    public static int Dpi(Control control){
        if(control!=null && control.IsHandleCreated){
            int dpi=GetDpiForWindow(control.Handle);
            if(dpi>0)return dpi;
        }
        int x,y;
        return GetDpiForMonitor(MonitorFromPoint(Cursor.Position,2),0,out x,out y)==0 && x>0?x:96;
    }
    public static void DarkTitle(Form window,bool dark){
        if(!window.IsHandleCreated){
            window.HandleCreated+=delegate{DarkTitle(window,dark);};
            return;
        }
        int value=dark?1:0;
        if(DwmSetWindowAttribute(window.Handle,20,ref value,4)!=0)
            DwmSetWindowAttribute(window.Handle,19,ref value,4);
    }
    public static bool IsDark(){
        try{
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"appearance.txt");
            if(File.Exists(path)){
                using(var reader=File.OpenText(path)){
                    string value=(reader.ReadLine()??"").Trim().ToLowerInvariant();
                    if(value=="light" || value=="dark")return value=="dark";
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        try{
            return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;
        }catch(Exception){return false;}
    }
    // Keep both native icons alive until the window no longer uses them. WinForms' default
    // small icon is often resampled from the 32px resource and loses the little sizes.
    sealed class WindowIcons {
        IntPtr big,small;
        Icon managed;
        readonly Form form;
        public WindowIcons(Form window){
            form=window;
            managed=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if(managed!=null)form.Icon=managed;
            form.HandleCreated+=delegate{Update();};
            form.Shown+=delegate{Update();};
            form.DpiChanged+=delegate{
                if(form.IsHandleCreated)form.BeginInvoke((Action)Update);
            };
            form.Disposed+=delegate{Release();if(managed!=null)managed.Dispose();};
            if(form.IsHandleCreated)Update();
        }
        void Release(){
            if(big!=IntPtr.Zero)DestroyIcon(big);
            if(small!=IntPtr.Zero && small!=big)DestroyIcon(small);
            big=small=IntPtr.Zero;
        }
        void Update(){
            if(form.IsDisposed || !form.IsHandleCreated)return;
            int dpi=Dpi(form);
            uint sizes=(uint)(Math.Round(32*dpi/96.0)+65536*Math.Round(16*dpi/96.0));
            IntPtr large,little;
            int result=SHDefExtractIcon(Application.ExecutablePath,0,0,out large,out little,sizes);
            if(result!=0 || large==IntPtr.Zero || little==IntPtr.Zero){
                if(large!=IntPtr.Zero)DestroyIcon(large);
                if(little!=IntPtr.Zero && little!=large)DestroyIcon(little);
                return;
            }
            SendMessage(form.Handle,0x80,new IntPtr(1),large);
            SendMessage(form.Handle,0x80,IntPtr.Zero,little);
            Release();
            big=large;small=little;
        }
    }
    static readonly ConditionalWeakTable<Form,WindowIcons> icons=new ConditionalWeakTable<Form,WindowIcons>();
    public static void SetIcon(Form form){icons.GetValue(form,w=>new WindowIcons(w));}

    static bool ActivateExisting(string id){
        IntPtr panel=IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd,IntPtr ignored){
            if(GetProp(hwnd,id)==IntPtr.Zero || !IsWindowVisible(hwnd))return true;
            panel=hwnd;return false;
        },IntPtr.Zero);
        if(panel==IntPtr.Zero)return false;
        if(IsIconic(panel))ShowWindowAsync(panel,9);
        IntPtr popup=GetLastActivePopup(panel);
        SetForegroundWindow(popup!=IntPtr.Zero && IsWindowVisible(popup)?popup:panel);
        return true;
    }
    public static void RunPanel(Func<Form> create){
        SetCurrentProcessExplicitAppUserModelID("WallpaperKeeper.Desktop");
        string id;
        using(var sha=SHA256.Create()){
            var key=Encoding.UTF8.GetBytes(Application.ExecutablePath.ToUpperInvariant());
            id="WallpaperKeeper.Panel."+BitConverter.ToString(sha.ComputeHash(key),0,12);
        }
        // Only the interactive panel is a singleton. A test build in another directory
        // has a different key, and a concurrent daily task or favorite is never blocked.
        using(var gate=new Mutex(false,id)){
            for(int attempt=0;;attempt++){
                try{if(gate.WaitOne(0))break;}catch(AbandonedMutexException){break;}
                if(ActivateExisting(id) || attempt==75)return;
                Thread.Sleep(40);
            }
            try{
                using(var window=create()){
                    SetIcon(window);
                    EventHandler mark=delegate{SetProp(window.Handle,id,new IntPtr(1));};
                    window.HandleCreated+=mark;
                    if(window.IsHandleCreated)mark(window,EventArgs.Empty);
                    Application.Run(window);
                }
            }finally{gate.ReleaseMutex();}
        }
    }

    public static void Notify(string text,bool ok){
        using(var toast=new Toast(text,ok))
        using(var timer=new System.Windows.Forms.Timer{Interval=ok?2100:6200}){
            timer.Tick+=delegate{toast.Close();};
            toast.Shown+=delegate{timer.Start();};
            Application.Run(toast);
        }
    }
    // Do not steal keyboard focus when the shortcut is used over a full-screen app.
    sealed class Toast:Form {
        readonly bool dark,ok;
        readonly string message;
        readonly float scale;
        readonly Font head,body;
        int D(int v){return (int)Math.Round(v*scale);}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams {
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x00000080;return p;}
        }
        public Toast(string text,bool success){
            Text="拾景";message=text;ok=success;
            dark=IsDark();
            scale=Dpi(null)/96f;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            DoubleBuffered=true;
            TopMost=true;
            ShowInTaskbar=false;
            BackColor=dark?Color.FromArgb(34,36,45):Color.White;
            ForeColor=dark?Color.FromArgb(245,246,251):Color.FromArgb(23,25,35);
            head=new Font("Microsoft YaHei UI",D(15),FontStyle.Bold,GraphicsUnit.Pixel);
            body=new Font("Microsoft YaHei UI",D(13),FontStyle.Regular,GraphicsUnit.Pixel);
            var work=Screen.FromPoint(Cursor.Position).WorkingArea;
            var width=Math.Min(D(360),work.Width-D(30));
            var height=TextRenderer.MeasureText(message,body,new Size(width-D(82),D(135)),Flags).Height;
            Size=new Size(width,Math.Min(D(193),Math.Max(D(82),D(60)+height)));
            Location=new Point(work.Right-Width-D(16),work.Bottom-Height-D(16));
            Click+=delegate{Close();};
            SetIcon(this);
        }
        const TextFormatFlags Flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);DarkTitle(this,dark);
            int radius=2;
            DwmSetWindowAttribute(Handle,33,ref radius,4);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            var icon=SendMessage(Handle,0x7f,new IntPtr(1),IntPtr.Zero);
            if(icon!=IntPtr.Zero){
                using(var image=Icon.FromHandle(icon))g.DrawIcon(image,new Rectangle(D(20),D(24),D(32),D(32)));
            }
            Color muted=dark?Color.FromArgb(187,192,207):Color.FromArgb(100,107,122);
            Color error=dark?Color.FromArgb(254,162,159):Color.FromArgb(176,48,52);
            TextRenderer.DrawText(g,ok?"拾景":"拾景 · 操作未完成",head,new Rectangle(D(66),D(16),Width-D(82),D(23)),ok?ForeColor:error,TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g,message,body,new Rectangle(D(66),D(43),Width-D(82),Height-D(55)),muted,Flags);
            using(var pen=new Pen(dark?Color.FromArgb(72,74,83):Color.FromArgb(211,213,221)))
                g.DrawRectangle(pen,0,0,Width-1,Height-1);
        }
        protected override void Dispose(bool disposing){
            if(disposing){if(head!=null)head.Dispose();if(body!=null)body.Dispose();}
            base.Dispose(disposing);
        }
    }
}
