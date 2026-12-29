using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal static class Follow {
    static readonly string Link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"CodexMeter - Follow Codex.lnk");
    static readonly string OptOutFlag=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexMeter","no_auto_link");

    static string SelfPath(){
        return Process.GetCurrentProcess().MainModule.FileName;
    }
    static bool Same(string a,string b){
        if(string.IsNullOrEmpty(a)||string.IsNullOrEmpty(b))return false;
        try{return string.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}
        catch{return false;}
    }
    static dynamic Shortcut(){
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        return shell.CreateShortcut(Link);
    }
    static bool IsOwnedShortcut(dynamic sc){
        string target=(string)sc.TargetPath;
        if(string.IsNullOrEmpty(target))return false;
        string name=Path.GetFileName(target);
        return string.Equals(name,"CodexMeter.exe",StringComparison.OrdinalIgnoreCase)||
               string.Equals(name,"CodexMeterLink.exe",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool Enabled(){
        if(!File.Exists(Link))return false;
        dynamic sc=Shortcut();
        return Same((string)sc.TargetPath,SelfPath())&&
               string.Equals(((string)sc.Arguments??"").Trim(),"--link",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool AutoFollowOptedOut(){return File.Exists(OptOutFlag);}
    static void SetOptOut(bool optOut){
        try{
            string d=Path.GetDirectoryName(OptOutFlag);
            if(optOut){Directory.CreateDirectory(d);File.WriteAllText(OptOutFlag,"1");}
            else if(File.Exists(OptOutFlag))File.Delete(OptOutFlag);
        }catch{}
    }
    static bool Alive(){
        Mutex mutex;
        if(!Mutex.TryOpenExisting(LinkWatcher.SingleMutex,out mutex))return false;
        mutex.Dispose();return true;
    }
    internal static void StopWatcher(){
        LinkWatcher.StopExisting();
        for(int i=0;i<50&&Alive();i++)Thread.Sleep(30);
    }
    static void StopOtherInstancesIfDifferentPath(){
        string self=SelfPath();
        int selfPid=Process.GetCurrentProcess().Id;
        bool hasForeign=false;
        foreach(var p in Process.GetProcessesByName("CodexMeter")){
            using(p){
                if(p.Id==selfPid)continue;
                try{if(!Same(p.MainModule.FileName,self))hasForeign=true;}catch{}
            }
        }
        if(!hasForeign)return;
        StopWatcher();
        EventWaitHandle q;
        if(EventWaitHandle.TryOpenExisting(LinkWatcher.MeterStopEvent,out q)){
            using(q){q.Set();}
        }
        for(int i=0;i<40;i++){
            bool stillRunning=false;
            foreach(var p in Process.GetProcessesByName("CodexMeter")){
                using(p){
                    if(p.Id==selfPid)continue;
                    try{if(!Same(p.MainModule.FileName,self))stillRunning=true;}catch{}
                }
            }
            if(!stillRunning)break;
            Thread.Sleep(50);
        }
    }
    static void CleanupLegacyHelperProcess(){
        try{
            foreach(var p in Process.GetProcessesByName("CodexMeterLink")){
                using(p){try{p.Kill();p.WaitForExit(1000);}catch{}}
            }
        }catch{}
    }
    internal static void Set(bool on,bool userAction=true){
        if(File.Exists(Link)&&!IsOwnedShortcut(Shortcut()))
            throw new IOException("启动文件夹中已有同名快捷方式，未覆盖。");
        if(!on){
            if(userAction)SetOptOut(true);
            if(File.Exists(Link))File.Delete(Link);
            StopWatcher();
            CleanupLegacyHelperProcess();
            return;
        }
        if(userAction)SetOptOut(false);
        string self=SelfPath();
        string dir=Path.GetDirectoryName(self);
        bool needRestartWatcher=!Enabled();
        CleanupLegacyHelperProcess();
        dynamic sc=Shortcut();
        sc.TargetPath=self;
        sc.Arguments="--link";
        sc.WorkingDirectory=dir;
        sc.IconLocation=self+",0";
        sc.Description="检测 Codex 桌面主窗口，自动启动和退出额度悬浮栏。";
        sc.Save();
        if(needRestartWatcher&&Alive())StopWatcher();
        if(!Alive()){
            using(var p=Process.Start(new ProcessStartInfo(self,"--link"){WorkingDirectory=dir,UseShellExecute=false})){
                if(p!=null&&p.WaitForExit(200)&&!Alive())throw new IOException("无法启动跟随守护进程。");
            }
        }
    }
    // Portable in-place setup: never copies the exe to AppData; points Startup shortcut directly at current exe.
    internal static void AutoSetupInPlace(){
        StopOtherInstancesIfDifferentPath();
        if(AutoFollowOptedOut())return;
        try{if(!Enabled()||!Alive())Set(true,false);}catch{}
    }
    internal static ToolStripMenuItem Menu(){
        var item=new ToolStripMenuItem("跟随 Codex 启停");
        try{item.Checked=Enabled();}catch{}
        item.Click+=delegate{
            try{Set(!item.Checked,true);item.Checked=Enabled();}
            catch(Exception ex){MessageBox.Show(ex.Message,"Codex 余量",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        };
        return item;
    }
}
