using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal static class Follow {
    internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CodexMeter");
    static readonly string Link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"CodexMeter - Follow Codex.lnk");
    static readonly string LegacyHelper=Path.Combine(Folder,"CodexMeterLink.exe");
    internal static readonly string Meter=Path.Combine(Folder,"CodexMeter.exe");
    static readonly string OptOutFlag=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexMeter","no_auto_link");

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
        return Same(target,Meter)||Same(target,LegacyHelper);
    }
    internal static bool Enabled(){
        if(!File.Exists(Link)||!File.Exists(Meter))return false;
        dynamic sc=Shortcut();
        return Same((string)sc.TargetPath,Meter)&&string.Equals(((string)sc.Arguments??"").Trim(),"--link",StringComparison.OrdinalIgnoreCase);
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
    static void StopInstalledMeter(){
        EventWaitHandle q;
        if(EventWaitHandle.TryOpenExisting(LinkWatcher.MeterStopEvent,out q)){
            using(q){q.Set();}
        }
        int self=Process.GetCurrentProcess().Id;
        for(int i=0;i<40;i++){
            bool anyOther=false;
            foreach(var p in Process.GetProcessesByName("CodexMeter")){
                using(p){if(p.Id!=self)anyOther=true;}
            }
            if(!anyOther)break;
            Thread.Sleep(50);
        }
    }
    static void CleanupLegacyHelper(){
        try{
            foreach(var p in Process.GetProcessesByName("CodexMeterLink")){
                using(p){try{p.Kill();p.WaitForExit(1000);}catch{}}
            }
            if(File.Exists(LegacyHelper))File.Delete(LegacyHelper);
        }catch{}
    }
    static void CopySelfToInstall(string sourceExe,bool overwrite){
        Directory.CreateDirectory(Folder);
        if(Same(sourceExe,Meter))return;
        if(!overwrite&&File.Exists(Meter))return;
        StopWatcher();
        StopInstalledMeter();
        CleanupLegacyHelper();
        for(int attempt=0;attempt<10;attempt++){
            try{File.Copy(sourceExe,Meter,true);return;}
            catch(IOException){Thread.Sleep(100);}
            catch(UnauthorizedAccessException){Thread.Sleep(100);}
        }
        File.Copy(sourceExe,Meter,true);
    }
    internal static void Set(bool on,bool userAction=true){
        if(File.Exists(Link)&&!IsOwnedShortcut(Shortcut()))
            throw new IOException("启动文件夹中已有同名快捷方式，未覆盖。");
        if(!on){
            if(userAction)SetOptOut(true);
            if(File.Exists(Link))File.Delete(Link);
            StopWatcher();
            CleanupLegacyHelper();
            return;
        }
        if(userAction)SetOptOut(false);
        string self=Process.GetCurrentProcess().MainModule.FileName;
        bool needRestartWatcher=!Same(self,Meter)||!Enabled();
        if(!Same(self,Meter)){
            CopySelfToInstall(self,true);
        }else{
            CleanupLegacyHelper();
        }
        dynamic sc=Shortcut();
        sc.TargetPath=Meter;
        sc.Arguments="--link";
        sc.WorkingDirectory=Folder;
        sc.Description="检测 Codex 桌面主窗口，自动启动和退出额度悬浮栏。";
        sc.Save();
        if(needRestartWatcher&&Alive())StopWatcher();
        if(!Alive()){
            using(var p=Process.Start(new ProcessStartInfo(Meter,"--link"){WorkingDirectory=Folder,UseShellExecute=false})){
                if(p!=null&&p.WaitForExit(200)&&!Alive())throw new IOException("无法启动跟随守护进程。");
            }
        }
    }
    // On first launch (or when launching an updated exe from Downloads), auto-install,
    // enable follow-Codex, and relaunch from the installed path so the downloaded file can be deleted.
    internal static bool AutoSetupAndHandoffIfNeeded(string[] args){
        if(AutoFollowOptedOut())return false;
        string self=Process.GetCurrentProcess().MainModule.FileName;
        if(Same(self,Meter)){
            try{if(!Enabled()||!Alive())Set(true,false);}catch{}
            return false;
        }
        try{
            Set(true,false);
            string passArgs=args.Length>0?string.Join(" ",Array.ConvertAll(args,a=>"\""+a.Replace("\"","\\\"")+"\"")):"";
            Process.Start(new ProcessStartInfo(Meter,passArgs){WorkingDirectory=Folder,UseShellExecute=false});
            return true;
        }catch{
            return false;
        }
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
