using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

public class PanelModel {
    public string Path, Title, Tags, Summary, Folder, Reason;
    public int Fresh = 30, Likes;
    public bool Online;
}

public class TastePanel : Form {
    static readonly Color Ink = Color.FromArgb(29,47,43), Green = Color.FromArgb(16,104,81),
        Soft = Color.FromArgb(233,242,236), Muted = Color.FromArgb(84,103,97),
        Line = Color.FromArgb(215,226,219), White = Color.White;
    readonly Func<PanelModel> read;
    readonly Action<string,string> run;
    readonly float scale;
    readonly Panel page = new Panel();
    readonly ToolTip tip = new ToolTip();
    readonly System.Windows.Forms.Timer defer = new System.Windows.Forms.Timer { Interval = 550 };
    readonly Preview preview = new Preview();
    readonly CheckBox online = new CheckBox();
    readonly TrackBar fresh = new TrackBar();
    Label title, tags, summary, reason, count, rate, folder, status;
    Button pick, less, undo, next, clear;
    PanelModel model;
    bool busy, updating, started, browsing;
    DateTime lastLoad;

    int D(int units){return (int)Math.Round(scale * units);}
    void Place(Control c,int x,int y,int w,int h){
        c.SetBounds(D(x),D(y),D(w),D(h));
        page.Controls.Add(c);
    }
    Font Face(int pixels,bool bold){
        return new Font("Microsoft YaHei UI",pixels*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    Label TextBoxAt(string text,int x,int y,int w,int h,int size,Color c,bool bold=false,bool top=false){
        var t=new Label{Text=text,AutoSize=false,AutoEllipsis=true,UseMnemonic=false,ForeColor=c,BackColor=Color.Transparent,
            TextAlign=top?ContentAlignment.TopLeft:ContentAlignment.MiddleLeft,Font=Face(size,bold)};
        Place(t,x,y,w,h);return t;
    }
    Button ActionAt(string text,int x,int y,int w,int h,Color bg,Color fg,Action act){
        var b=new Pill{Text=text,Font=Face(14,true),BackColor=bg,ForeColor=fg,Cursor=Cursors.Hand,
            FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false};
        b.Click+=delegate{act();};
        Place(b,x,y,w,h);return b;
    }

    public TastePanel(Func<PanelModel> load, Action<string,string> command){
        read=load;run=command;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=Math.Max(1f,g.DpiX/96f);
        SuspendLayout();
        Text="拾景 · Wallpaper Keeper";
        AutoScaleMode=AutoScaleMode.None;
        BackColor=White;
        Font=Face(14,false);
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        AutoScroll=true;
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new Size(Math.Min(screen.Width-D(32),D(988)),Math.Min(screen.Height-D(62),D(634)));
        page.Size=new Size(D(988),D(634));page.BackColor=White;
        page.Paint+=DrawPage;
        Controls.Add(page);
        TextBoxAt("拾景",74,15,64,43,24,Ink,true);
        TextBoxAt("Wallpaper Keeper",138,19,228,40,15,Muted);
        ActionAt("打开全部壁纸",813,19,143,36,Soft,Green,delegate{Submit("open","");});

        Place(preview,32,78,592,333);
        title=TextBoxAt("正在读取桌面…",31,424,593,34,20,Ink,true);
        tags=TextBoxAt("",32,465,592,25,14,Green);
        reason=TextBoxAt("",32,496,592,23,13,Muted);
        pick=ActionAt("喜欢",32,536,102,44,Soft,Green,delegate{Submit("like",model.Path);});
        less=ActionAt("少推荐",144,536,102,44,White,Ink,delegate{Submit("less",model.Path);});
        undo=ActionAt("撤销偏好",256,536,109,44,White,Muted,delegate{Submit("undo",model.Path);});
        next=ActionAt("换一张推荐",468,536,156,44,Green,White,delegate{Submit("next","");});
        tip.SetToolTip(undo,"撤销对当前壁纸的反馈");
        tip.SetToolTip(less,"今后减少相似壁纸的推荐");

        TextBoxAt("我的偏好",675,96,122,31,18,Ink,true);
        count=TextBoxAt("",795,96,138,31,13,Green,true);
        count.TextAlign=ContentAlignment.MiddleRight;
        summary=TextBoxAt("",676,137,256,66,14,Muted,false,true);
        TextBoxAt("新鲜感",675,228,124,29,16,Ink,true);
        rate=TextBoxAt("",802,228,130,29,17,Green,true);
        rate.TextAlign=ContentAlignment.MiddleRight;
        fresh.AutoSize=false;fresh.Minimum=10;fresh.Maximum=60;fresh.SmallChange=5;fresh.LargeChange=10;fresh.Value=30;
        fresh.TickStyle=TickStyle.None;fresh.AccessibleName="新鲜感百分比";fresh.BackColor=Color.FromArgb(246,249,246);
        Place(fresh,668,267,271,29);
        fresh.ValueChanged+=delegate{
            rate.Text=fresh.Value+"%";
            if(updating||busy)return;
            defer.Stop();defer.Start();
        };
        defer.Tick+=delegate{defer.Stop();Submit("fresh",fresh.Value.ToString());};
        TextBoxAt("偏向熟悉",675,295,114,21,12,Muted);
        var explore=TextBoxAt("多尝试新风格",791,295,141,21,12,Muted);
        explore.TextAlign=ContentAlignment.MiddleRight;
        TextBoxAt("比例越高，越常尝试新题材和色调。",675,324,257,46,13,Muted,false,true);

        TextBoxAt("壁纸来源",675,386,200,31,16,Ink,true);
        online.Text="Wikimedia Commons · CC0";online.ForeColor=Ink;online.BackColor=Color.Transparent;
        online.Cursor=Cursors.Hand;online.UseVisualStyleBackColor=false;
        Place(online,679,421,250,31);
        online.CheckedChanged+=delegate{
            if(updating||busy)return;
            if(!online.Checked && String.IsNullOrWhiteSpace(model.Folder)){
                updating=true;online.Checked=true;updating=false;
                Message("请先选择一个本地图库，再关闭在线图源。",true);return;
            }
            Submit("online",online.Checked?"true":"false");
        };
        folder=TextBoxAt("",675,464,257,28,13,Muted);
        ActionAt("选择本地图库",677,505,151,38,White,Ink,ChooseFolder);
        clear=ActionAt("移除",842,505,88,38,White,Muted,delegate{
            if(!online.Checked){Message("请先启用在线图源，再移除本地图库。",true);return;}
            Submit("folder","");
        });
        tip.SetToolTip(clear,"停止从此目录选图，保留原文件");
        TextBoxAt("图片和偏好记录保存在本机",675,551,257,22,12,Muted);
        status=TextBoxAt("",32,593,920,28,13,Muted);
        ResumeLayout(true);
        Shown+=delegate{started=true;Submit("","");};
        Activated+=delegate{
            if(started && !browsing && !busy && !defer.Enabled && DateTime.UtcNow-lastLoad>TimeSpan.FromSeconds(2))Submit("","");
        };
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.UserClosing && busy){e.Cancel=true;Message("正在处理，请稍后关闭。",false);return;}
            if(e.CloseReason==CloseReason.UserClosing && defer.Enabled && !busy){
                defer.Stop();
                try{run("fresh",fresh.Value.ToString());}
                catch(Exception error){e.Cancel=true;Message(error.Message,true);}
            }
        };
    }

    void ChooseFolder(){
        using(var dialog=new FolderBrowserDialog{Description="选择用于推荐的本地壁纸文件夹",ShowNewFolderButton=false}){
            if(model!=null && Directory.Exists(model.Folder))dialog.SelectedPath=model.Folder;
            browsing=true;
            try{if(dialog.ShowDialog(this)==DialogResult.OK)Submit("folder",dialog.SelectedPath);}
            finally{browsing=false;}
        }
    }
    void Message(string value,bool error){
        status.Text=value;tip.SetToolTip(status,value);
        status.ForeColor=error?Color.FromArgb(164,61,36):Green;
    }
    void ShowModel(PanelModel m){
        if(m==null)throw new InvalidOperationException("暂时无法读取偏好记录。");
        updating=true;
        try{
            model=m;
            bool image=File.Exists(m.Path);
            preview.LoadFile(m.Path);
            pick.Enabled=less.Enabled=undo.Enabled=image;
            title.Text=!String.IsNullOrWhiteSpace(m.Title)?m.Title:image?Path.GetFileNameWithoutExtension(m.Path):"尚未识别当前壁纸";
            tags.Text=m.Tags??"";
            reason.Text=m.Reason??"";
            summary.Text=String.IsNullOrWhiteSpace(m.Summary)?"看到喜欢的壁纸时点一下「喜欢」，逐步完善你的偏好。":m.Summary;
            count.Text="正向反馈  "+m.Likes+" 张";
            fresh.Value=Math.Max(10,Math.Min(60,m.Fresh));rate.Text=fresh.Value+"%";
            online.Checked=m.Online;
            bool local=!String.IsNullOrWhiteSpace(m.Folder);
            clear.Enabled=local;
            next.Enabled=local||online.Checked;
            folder.Text=local?m.Folder:"尚未选择本地图库";
            foreach(var l in new[]{title,tags,reason,summary,folder})tip.SetToolTip(l,l.Text);
        }finally{updating=false;}
    }
    static Task<PanelModel> InSta(Func<PanelModel> work){
        var result=new TaskCompletionSource<PanelModel>();
        var worker=new Thread(delegate(){
            try{result.SetResult(work());}catch(Exception ex){result.SetException(ex);}
        });
        worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
        return result.Task;
    }
    async void Submit(string action,string arg){
        if(busy||IsDisposed)return;
        busy=true;
        var pending=defer.Enabled;
        var percentage=fresh.Value.ToString();
        defer.Stop();
        page.Enabled=false;
        Message(action=="next"?"正在挑选下一张壁纸…":action==""?"正在读取本机记录…":"正在处理…",false);
        try{
            var m=await InSta(delegate{
                if(pending && action!="fresh")run("fresh",percentage);
                if(action!="")run(action,arg);
                return read();
            });
            if(IsDisposed)return;
            ShowModel(m);
            string note="按 Ctrl + Alt + W 收藏当前壁纸。外部换图会被视为可能喜欢，可点「撤销偏好」纠正。";
            switch(action){
                case "like":note="已记录喜欢。";break;
                case "less":note="已记录，今后会减少相似推荐。";break;
                case "undo":note="已撤销这张壁纸的偏好。";break;
                case "next":note="已更新桌面。";break;
                case "fresh":note="已保存新鲜感比例。";break;
                case "online":case "folder":note="已更新壁纸来源。";break;
            }
            Message(note,false);
        }catch(Exception ex){
            if(IsDisposed)return;
            if(model!=null)ShowModel(model);
            Message(ex.Message,true);
        }finally{
            if(!IsDisposed){
                lastLoad=DateTime.UtcNow;
                busy=false;page.Enabled=true;
                online.Enabled=fresh.Enabled=model!=null;
                if(model==null)pick.Enabled=less.Enabled=undo.Enabled=clear.Enabled=next.Enabled=false;
            }
        }
    }

    protected override void Dispose(bool disposing){
        if(disposing){defer.Dispose();tip.Dispose();}
        base.Dispose(disposing);
    }
    static GraphicsPath Rounded(Rectangle box,int radius){
        var p=new GraphicsPath();int d=radius*2;
        p.AddArc(box.Left,box.Top,d,d,180,90);p.AddArc(box.Right-d,box.Top,d,d,270,90);
        p.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);p.AddArc(box.Left,box.Bottom-d,d,d,90,90);
        p.CloseFigure();return p;
    }
    void DrawPage(object sender,PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var brush=new SolidBrush(Green))using(var p=Rounded(new Rectangle(D(32),D(21),D(33),D(33)),D(9))){
            g.FillPath(brush,p);
            g.FillEllipse(Brushes.White,D(50),D(27),D(7),D(7));
            g.FillPolygon(Brushes.White,new[]{new Point(D(36),D(46)),new Point(D(44),D(33)),new Point(D(50),D(41)),new Point(D(54),D(37)),new Point(D(61),D(46))});
        }
        using(var p=Rounded(new Rectangle(D(652),D(78),D(304),D(502)),D(16)))
        using(var bg=new SolidBrush(Color.FromArgb(246,249,246)))g.FillPath(bg,p);
        using(var pen=new Pen(Line)){
            g.DrawLine(pen,D(678),D(212),D(930),D(212));
            g.DrawLine(pen,D(678),D(374),D(930),D(374));
        }
    }
    sealed class Preview : Control {
        Image photo;
        public Preview(){DoubleBuffered=true;}
        public void LoadFile(string path){
            if(photo!=null){photo.Dispose();photo=null;}
            try{
                if(File.Exists(path)){
                    using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                    using(var original=Image.FromStream(f)){
                        var ratio=Math.Min((double)Width/original.Width,(double)Height/original.Height);
                        photo=new Bitmap(original,Math.Max(1,(int)Math.Round(original.Width*ratio)),Math.Max(1,(int)Math.Round(original.Height*ratio)));
                    }
                }
            }catch(Exception){photo=null;}
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            using(var border=Rounded(ClientRectangle,Math.Max(6,Width/46))){
                g.SetClip(border);
                using(var bg=new SolidBrush(Soft))g.FillRectangle(bg,ClientRectangle);
                if(photo!=null)g.DrawImageUnscaled(photo,(Width-photo.Width)/2,(Height-photo.Height)/2);
                else TextRenderer.DrawText(g,"桌面预览",Font,ClientRectangle,Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing&&photo!=null)photo.Dispose();
            base.Dispose(disposing);
        }
    }
    sealed class Pill : Button {
        bool over;
        public Pill(){DoubleBuffered=true;}
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            var bg=Enabled?(over?(BackColor==Green?Color.FromArgb(13,80,62):Color.FromArgb(221,238,229)):BackColor):Soft;
            using(var p=Rounded(new Rectangle(0,0,Width-1,Height-1),Height/4))
            using(var brush=new SolidBrush(bg))using(var outline=new Pen(Focused?Green:BackColor==White?Line:bg)){
                g.FillPath(brush,p);g.DrawPath(outline,p);
            }
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled?ForeColor:Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
        }
    }
}
