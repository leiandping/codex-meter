using System;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
using System.Windows.Forms;
using System.IO;
using System.Runtime.InteropServices;

internal class Overlay : ApplicationContext {
    readonly Bar bar=new Bar();
    readonly QuotaTip tip=new QuotaTip();
    Rectangle[] hits;
    readonly NotifyIcon tray=new NotifyIcon();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly ToolStripMenuItem details=new ToolStripMenuItem("等待读取用量");
    readonly EventWaitHandle quit;
    volatile bool stopped,paused;
    bool dark,compact,autoTheme=true;
    long nextTheme;
    int dx,dy;
    class Snapshot{
        public IntPtr h;
        public Rectangle window,gap;
        public uint dpi;
        public Meters value;
        public long tick;
        public string error="";
    }
    volatile Snapshot snap;
    string lastKey;
    static Stopwatch clock=Stopwatch.StartNew();
    static string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexMeter");
    static string prefs=Path.Combine(dir,"display.ini");
    static string diagnostic;
    long checkedAt;
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
    static Icon Logo(){
        try{
            var exeIcon=Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            if(exeIcon!=null)return exeIcon;
        }catch{}
        using(var bmp=new Bitmap(32,32)){
            using(var g=Graphics.FromImage(bmp)){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var b=new SolidBrush(Color.FromArgb(34,108,195)))g.FillEllipse(b,1,1,30,30);
                using(var p=new Pen(Color.White,3.2f)){p.StartCap=p.EndCap=System.Drawing.Drawing2D.LineCap.Round;g.DrawArc(p,7,7,18,18,135,265);g.DrawLine(p,16,16,22,11);}
            }
            IntPtr h=bmp.GetHicon();try{return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
        }
    }
    static bool SystemDark(){
        try{return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;}
        catch{return false;}
    }
    void Save(){
        try{Directory.CreateDirectory(dir);File.WriteAllLines(prefs,new[]{dx.ToString(),dy.ToString(),dark.ToString(),compact.ToString(),autoTheme.ToString()});}catch{}
        lastKey=null;
    }
    void MoveBy(int x,int y){dx=Math.Min(6,Math.Max(-180,dx+x));dy=Math.Min(80,Math.Max(-80,dy+y));Save();}
    public Overlay(EventWaitHandle stop){
        quit=stop;
        bar.VisibleChanged+=delegate{if(!bar.Visible)tip.Hide();};
        try{
            var v=File.ReadAllLines(prefs);dx=int.Parse(v[0]);dy=int.Parse(v[1]);dark=bool.Parse(v[2]);compact=bool.Parse(v[3]);
            autoTheme=v.Length>4&&bool.Parse(v[4]);
        }catch{}
        if(autoTheme)dark=SystemDark();
        var menu=new ContextMenuStrip();
        details.Enabled=false;menu.Items.Add(details);
        menu.Items.Add("立即刷新额度",null,delegate{Meters.TriggerLiveRefresh(true);lastKey=null;});
        menu.Items.Add(new ToolStripSeparator());
        var hide=new ToolStripMenuItem("暂停显示"){CheckOnClick=true};
        hide.CheckedChanged+=delegate{paused=hide.Checked;if(paused){bar.Hide();tip.Hide();}lastKey=null;};
        menu.Items.Add(hide);
        var themes=new ToolStripMenuItem("外观");
        var system=new ToolStripMenuItem("跟随系统");
        var light=new ToolStripMenuItem("浅色");
        var night=new ToolStripMenuItem("深色");
        themes.DropDownOpening+=delegate{
            system.Checked=autoTheme;light.Checked=!autoTheme&&!dark;night.Checked=!autoTheme&&dark;
        };
        system.Click+=delegate{autoTheme=true;dark=SystemDark();Save();};
        light.Click+=delegate{autoTheme=false;dark=false;Save();};
        night.Click+=delegate{autoTheme=false;dark=true;Save();};
        themes.DropDownItems.AddRange(new ToolStripItem[]{system,light,night});menu.Items.Add(themes);
        var small=new ToolStripMenuItem("紧凑显示"){CheckOnClick=true,Checked=compact};
        small.CheckedChanged+=delegate{compact=small.Checked;Save();};menu.Items.Add(small);
        var pos=new ToolStripMenuItem("位置微调");
        pos.DropDownItems.Add("左移",null,delegate{MoveBy(-4,0);});pos.DropDownItems.Add("右移",null,delegate{MoveBy(4,0);});
        pos.DropDownItems.Add("上移",null,delegate{MoveBy(0,-2);});pos.DropDownItems.Add("下移",null,delegate{MoveBy(0,2);});
        pos.DropDownItems.Add("恢复到上下文圆环左侧",null,delegate{dx=dy=0;Save();});menu.Items.Add(pos);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Follow.Menu());
        menu.Items.Add("退出 Codex 余量",null,delegate{ExitThread();});
        tray.Icon=Logo();tray.ContextMenuStrip=menu;tray.Text="Codex 余量";tray.Visible=true;
        tray.DoubleClick+=delegate{hide.Checked=!hide.Checked;};
        timer.Interval=60;timer.Tick+=Tick;timer.Start();
        var thread=new Thread(Watch){IsBackground=true};thread.SetApartmentState(ApartmentState.MTA);thread.Start();
    }
    static IntPtr Client(){
        foreach(var name in new[]{"ChatGPT","Codex"}){
            foreach(var p in Process.GetProcessesByName(name)){
                using(p){try{var h=p.MainWindowHandle;if(h!=IntPtr.Zero&&Placement.Target(h))return h;}catch{}}
            }
        }
        return IntPtr.Zero;
    }
    void Watch(){
        IntPtr h=IntPtr.Zero;Meters value=new Meters();long due=0,bannerDue=0;
        bool bannerLimited=false;long bannerReset=0;
        Rectangle lastGap=Rectangle.Empty,lastWin=Rectangle.Empty;
        uint lastDpi=0;
        bool wasMinimized=false;
        while(!stopped){
            Snapshot next=new Snapshot();int delay=900;
            try{
                if(!paused){
                    if(h!=IntPtr.Zero&&!Placement.IsClientHandle(h)){
                        h=IntPtr.Zero;lastGap=Rectangle.Empty;lastWin=Rectangle.Empty;lastDpi=0;wasMinimized=false;bannerLimited=false;bannerReset=0;
                    }
                    if(h==IntPtr.Zero)h=Client();
                    if(h!=IntPtr.Zero){
                        if(!Placement.IsWindowVisible(h)||Placement.IsIconic(h)){
                            // Keep h, lastGap, lastWin and value intact while minimized so restore is instant!
                            wasMinimized=true;
                            // Once past a reset boundary (+25s so background warmup finishes), quietly refresh cache once
                            // so restoring Codex shows 5h 100% immediately with zero dash flash.
                            long nowSec=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                            bool resetPassed=(value.shortReset>0&&nowSec>=value.shortReset+25)||(value.longReset>0&&nowSec>=value.longReset+25);
                            bool missingQuota=value.reported==default(DateTime)||value.five<0||value.week<0;
                            if((resetPassed||missingQuota)&&clock.ElapsedMilliseconds>=due){
                                try{
                                    var polled=Meters.Poll();
                                    if(polled.reported!=default(DateTime)||value.reported==default(DateTime))value=polled;
                                    due=clock.ElapsedMilliseconds+15000;
                                }catch{due=clock.ElapsedMilliseconds+15000;}
                            }
                            next.h=h;next.window=lastWin;next.dpi=lastDpi;next.gap=Rectangle.Empty;next.value=value;
                            delay=150;
                        }else{
                            var win=Placement.Window(h);
                            uint dpi=Placement.GetDpiForWindow(h);
                            if(dpi!=lastDpi){lastGap=Rectangle.Empty;lastWin=Rectangle.Empty;lastDpi=dpi;}
                            // If just restored from minimized and size matches, immediately publish cached gap
                            // BEFORE running UIA FindAll (Chromium UIA can take seconds to wake up after restore).
                            if(wasMinimized&&!lastGap.IsEmpty&&win.Size==lastWin.Size&&value.reported!=default(DateTime)){
                                var instant=lastGap;instant.Offset(win.X-lastWin.X,win.Y-lastWin.Y);
                                snap=new Snapshot{h=h,window=win,dpi=dpi,gap=instant,value=value,tick=clock.ElapsedMilliseconds};
                            }
                            wasMinimized=false;
                            next.h=h;next.window=win;next.dpi=dpi;
                            next.gap=Placement.Find(h,false);
                            if(next.gap.IsEmpty&&!lastGap.IsEmpty&&win.Size==lastWin.Size){
                                // Fallback to cached relative gap while Chromium UIA rebuilds after restore/reflow.
                                var kept=lastGap;kept.Offset(win.X-lastWin.X,win.Y-lastWin.Y);
                                next.gap=kept;
                            }else if(!next.gap.IsEmpty){
                                lastGap=next.gap;lastWin=win;lastDpi=dpi;
                            }else if(win.Size!=lastWin.Size){
                                lastGap=Rectangle.Empty;
                            }
                            if(!next.gap.IsEmpty){
                                if(clock.ElapsedMilliseconds>=due){
                                    try{
                                        var polled=Meters.Poll();
                                        if(polled.reported!=default(DateTime)||value.reported==default(DateTime))value=polled;
                                        due=clock.ElapsedMilliseconds+850;
                                    }
                                    catch(Exception e){next.error=e.GetType().Name;due=clock.ElapsedMilliseconds+850;}
                                }
                                if(clock.ElapsedMilliseconds>=bannerDue){
                                    long parsedReset;
                                    bannerLimited=Placement.ReadLimitBanner(h,next.gap,out parsedReset);
                                    bannerReset=parsedReset;
                                    bannerDue=clock.ElapsedMilliseconds+2500;
                                }
                                var effective=new Meters();
                                effective.Quota(value);
                                if(bannerLimited){
                                    long nowSec=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                                    if(bannerReset>nowSec){
                                        if(bannerReset-nowSec<=6*3600){
                                            effective.five=0;
                                            if(effective.shortReset<=nowSec||Math.Abs(effective.shortReset-bannerReset)>90)effective.shortReset=bannerReset;
                                        }else{
                                            effective.week=0;
                                            if(effective.longReset<=nowSec||Math.Abs(effective.longReset-bannerReset)>90)effective.longReset=bannerReset;
                                        }
                                    }else if(effective.five<0){
                                        effective.five=0;
                                    }
                                    if(effective.reported==default(DateTime))effective.reported=DateTime.UtcNow;
                                }
                                next.value=effective;delay=220;
                            }else delay=200;
                        }
                    }
                }
            }catch(Exception e){next.error=e.GetType().Name;h=IntPtr.Zero;lastGap=Rectangle.Empty;lastWin=Rectangle.Empty;lastDpi=0;wasMinimized=false;bannerLimited=false;bannerReset=0;}
            next.tick=clock.ElapsedMilliseconds;snap=next;Thread.Sleep(delay);
        }
    }
    static string Percent(int val){return val<0?"—":val+"%";}
    static void Log(string msg){
        if(diagnostic!=null)try{File.AppendAllText(diagnostic,DateTime.Now.ToString("HH:mm:ss.fff")+" "+msg+Environment.NewLine);}catch{}
    }
    void Tick(object sender,EventArgs args){
        if(quit.WaitOne(0)){ExitThread();return;}
        var v=snap;
        if(paused||v==null||v.gap.IsEmpty||v.value==null||!Placement.IsWindowVisible(v.h)||Placement.IsIconic(v.h)||clock.ElapsedMilliseconds-v.tick>30000){
            if(bar.Visible){bar.Hide();tip.Hide();}
            if(v!=null&&lastKey!="hidden"){Log("hidden "+v.error+" owner="+v.window+" gap="+v.gap);lastKey="hidden";}
            string waiting=paused?"已暂停":"等待本地聊天输入框";
            if(details.Text!=waiting){details.Text=waiting;tray.Text="Codex 余量 · "+waiting;}return;
        }
        var w=Placement.Window(v.h);
        uint liveDpi=Placement.GetDpiForWindow(v.h);
        if(w.Size!=v.window.Size||liveDpi!=v.dpi){bar.Hide();tip.Hide();lastKey=null;return;}
        var g=v.gap;g.Offset(w.X-v.window.X,w.Y-v.window.Y);
        var m=v.value;
        if(autoTheme&&clock.ElapsedMilliseconds>=nextTheme){
            nextTheme=clock.ElapsedMilliseconds+3500;
            bool current=SystemDark();if(current!=dark){dark=current;lastKey=null;}
        }
        string info="5h "+Percent(m.five)+"    7d "+Percent(m.week);
        if(tray.Text!=info)tray.Text=info;
        string d=m.reported!=default(DateTime)?"额度更新于 "+m.reported.ToLocalTime().ToString("MM/dd HH:mm:ss"):"等待额度数据";
        if(details.Text!=d)details.Text=d;
        string key=info+" "+g+" "+v.h+" "+liveDpi;
        if(key!=lastKey){
            using(var b=Bar.Render(g.Width,g.Height,m.Values(),dark,compact,out hits)){
                if(b==null){bar.Hide();lastKey=key;Log("narrow "+g);return;}
                int shift=Math.Min((int)(g.Height*.22),(int)(dx*g.Height/26f));
                int x=Math.Max(g.Left,g.Right-b.Width+shift);
                int y=g.Y-b.Height/2+(int)(dy*g.Height/26f);
                if(!bar.Present(new Point(x,y),b)){bar.Hide();lastKey=null;Log("present failed");return;}
                for(int i=0;i<hits.Length;i++)hits[i].Offset(x,y);
                lastKey=key;
                Log("shown="+bar.Visible+" pass="+bar.Transparent+" gap="+g+" actual="+Placement.Window(bar.Handle)+" "+m);
            }
        }
        if(bar.Visible){
            bar.Stack(v.h);
            tip.Update(bar,v.h,hits,m,clock.ElapsedMilliseconds);
            if(diagnostic!=null&&clock.ElapsedMilliseconds>=checkedAt){
                checkedAt=clock.ElapsedMilliseconds+3500;
                Log("verified visible="+Placement.IsWindowVisible(bar.Handle)+" adjacent="+bar.Adjacent(v.h)+" transparent="+bar.Transparent+" bounds="+Placement.Window(bar.Handle));
            }
        }
    }
    protected override void ExitThreadCore(){
        stopped=true;timer.Stop();tray.Visible=false;
        if(tray.Icon!=null)tray.Icon.Dispose();tray.Dispose();tip.Hide();bar.Dispose();tip.Dispose();base.ExitThreadCore();
    }
    internal static void RunApp(string[] args){
        if(args.Length==1&&(args[0]=="--enable-link"||args[0]=="--disable-link")){
            try{Follow.Set(args[0]=="--enable-link",true);}
            catch(Exception ex){Console.Error.WriteLine(ex.Message);Environment.ExitCode=1;}
            return;
        }
        bool noAuto=args.Length>0&&Array.IndexOf(args,"--no-auto-link")>=0;
        if(!noAuto&&!(args.Length>0&&args[0]=="--quit")){
            Follow.AutoSetupInPlace();
        }
        Placement.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using(var mutex=new Mutex(true,@"Local\CodexMeter.38f4",out first))
        using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\CodexMeter.38f4.quit")){
            if(args.Length>0&&args[0]=="--quit"){if(!first)quit.Set();return;}
            if(!first)return;
            if(args.Length==2&&args[0]=="--diagnose")diagnostic=args[1];
            Log("started");
            Application.Run(new Overlay(quit));GC.KeepAlive(mutex);
        }
    }
}

internal static class Entry {
    [STAThread]static void Main(string[] args){
        if(args.Length==1){
            if(args[0]=="--link"){
                Environment.ExitCode=LinkWatcher.Run(Process.GetCurrentProcess().MainModule.FileName);
                return;
            }
            if(args[0]=="--check"){
                Environment.ExitCode=LinkWatcher.Present()?0:2;
                return;
            }
            if(args[0]=="--stop-link"){
                Environment.ExitCode=LinkWatcher.StopExisting();
                return;
            }
        }
        Overlay.RunApp(args);
    }
}

