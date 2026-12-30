using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Globalization;

internal class Meters {
    public int five=-1, week=-1;
    public long shortReset, longReset;
    public DateTime reported;
    public int[] Values(){return new int[]{five,week};}
    public override string ToString(){return string.Format("5h={0}% 7d={1}% snapshot={2:HH:mm:ss}",five,week,reported.ToLocalTime());}
    static readonly string home=Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    const string Lib="winsqlite3.dll";
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int n,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int n);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    static List<string> Query(string path,string sql) {
        var rows=new List<string>(); IntPtr db=IntPtr.Zero,st=IntPtr.Zero;
        try{
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0)throw new IOException("read-only open");
            sqlite3_busy_timeout(db,80);
            if(sqlite3_prepare16_v2(db,sql,-1,out st,IntPtr.Zero)!=0)throw new IOException("schema");
            int result;
            while((result=sqlite3_step(st))==100)rows.Add(Marshal.PtrToStringUni(sqlite3_column_text16(st,0))??"");
            if(result!=101)throw new IOException("busy");
        }finally{if(st!=IntPtr.Zero)sqlite3_finalize(st);if(db!=IntPtr.Zero)sqlite3_close(db);}
        return rows;
    }
    static JavaScriptSerializer serializer=new JavaScriptSerializer();
    class Window {public double? used_percent{get;set;} public int? window_minutes{get;set;} public long? resets_at{get;set;}}
    class Limits {public string limit_id{get;set;}public Window primary{get;set;}public Window secondary{get;set;}}
    class Payload {public Limits rate_limits{get;set;}public string type{get;set;}}
    class Record {public string timestamp{get;set;} public Payload payload{get;set;}public string type{get;set;}}
    static int Rounded(double pct){return (int)Math.Round(Math.Max(0,Math.Min(100,pct)),MidpointRounding.AwayFromZero);}
    static int Left(double pct){return Rounded(100-pct);}
    void Accept(Record row){
        if(row==null||row.type!="event_msg"||row.payload==null||row.payload.type!="token_count")return;
        var q=row.payload.rate_limits;
        if(reported!=default(DateTime)||q==null||(q.limit_id!=null&&q.limit_id!="codex"))return;
        DateTime when;
        if(!DateTime.TryParse(row.timestamp,null,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out when))return;
        foreach(var win in new[]{q.primary,q.secondary}){
            if(win==null||!win.used_percent.HasValue)continue;
            if(win.window_minutes==300){five=Left(win.used_percent.Value);shortReset=win.resets_at??0;}
            if(win.window_minutes==10080){week=Left(win.used_percent.Value);longReset=win.resets_at??0;}
        }
        if(five>=0||week>=0)reported=when;
    }
    // Read only complete token_count records, in reverse order, even while Codex appends.
    static Meters Tail(FileStream f,long size,Meters prev,long old){
        var m=new Meters();byte[] buf=new byte[32768];long end=size;
        string suffix="";bool first=true;
        long floor=Math.Max(0,size-16*1024*1024);
        if(prev!=null&&old<=size)floor=Math.Max(floor,Math.Max(0,old-4096));
        while(end>floor){
            int len=(int)Math.Min(buf.Length,end-floor);
            end-=len;f.Position=end;
            int got=0;while(got<len){int n=f.Read(buf,got,len-got);if(n==0)throw new EndOfStreamException();got+=n;}
            string[] lines=(Encoding.UTF8.GetString(buf,0,len)+suffix).Split('\n');
            for(int i=lines.Length-(first?2:1);i>=(end==0?0:1);i--){
                string line=lines[i];
                if(line.Length>60000||!line.StartsWith("{\"timestamp\"",StringComparison.Ordinal)||!line.Contains("\"payload\":{\"type\":\"token_count\""))continue;
                try{m.Accept(serializer.Deserialize<Record>(line));}catch(ArgumentException){}catch(InvalidOperationException){}
                if(m.reported!=default(DateTime))return m;
            }
            first=false;suffix=lines[0].Length>60000?"!":lines[0];
        }
        if(prev!=null&&old<=size){
            if(m.reported==default(DateTime))m.Quota(prev);
        }
        return m;
    }
    internal void Quota(Meters q){
        reported=q.reported;five=q.five;week=q.week;shortReset=q.shortReset;longReset=q.longReset;
    }
    class Cached {public long length;public Meters value;public DateTime modified;}
    static Dictionary<string,Cached> cache=new Dictionary<string,Cached>(StringComparer.OrdinalIgnoreCase);
    static Meters Read(string path){
        if(path.StartsWith(@"\\?\"))path=path.Substring(4);
        path=Path.GetFullPath(path);
        if(!path.StartsWith(Path.Combine(home,"sessions")+@"\",StringComparison.OrdinalIgnoreCase)||!path.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase))return null;
        Cached c;cache.TryGetValue(path,out c);
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            long length=f.Length;var modified=File.GetLastWriteTimeUtc(path);
            if(c!=null&&c.length==length&&c.modified==modified)return c.value;
            if(c!=null&&c.length>=length)c=null;
            var m=Tail(f,length,c==null?null:c.value,c==null?0:c.length);
            if(cache.Count>30)cache.Clear();
            cache[path]=new Cached{length=length,value=m,modified=modified};return m;
        }
    }
    static string dbPath;
    static string Database(){
        if(dbPath==null||!File.Exists(dbPath)){
            int highest=-1;
            if(Directory.Exists(home)){
                foreach(string f in Directory.GetFiles(home,"state_*.sqlite")){
                    int v;if(Int32.TryParse(Path.GetFileNameWithoutExtension(f).Substring(6),out v)&&v>highest){dbPath=f;highest=v;}
                }
            }
        }
        return dbPath;
    }
    static readonly string cacheFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexMeter","quota_cache.txt");
    static Meters LoadPersisted(){
        try{
            if(!File.Exists(cacheFile))return null;
            var parts=File.ReadAllText(cacheFile).Trim().Split('|');
            if(parts.Length<5)return null;
            var m=new Meters{
                five=int.Parse(parts[0],CultureInfo.InvariantCulture),
                week=int.Parse(parts[1],CultureInfo.InvariantCulture),
                shortReset=long.Parse(parts[2],CultureInfo.InvariantCulture),
                longReset=long.Parse(parts[3],CultureInfo.InvariantCulture),
                reported=new DateTime(long.Parse(parts[4],CultureInfo.InvariantCulture),DateTimeKind.Utc)
            };
            return m.reported!=default(DateTime)?m:null;
        }catch{return null;}
    }
    static void SavePersisted(Meters m){
        if(m==null||m.reported==default(DateTime))return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile));
            File.WriteAllText(cacheFile,string.Format(CultureInfo.InvariantCulture,"{0}|{1}|{2}|{3}|{4}",m.five,m.week,m.shortReset,m.longReset,m.reported.ToUniversalTime().Ticks));
        }catch{}
    }

    // Fallback via official local Codex CLI `app-server` (`account/rateLimits/read`) for ephemeral warmups and cross-PC sync.
    static volatile Meters liveSnapshot;
    static int liveBusy;
    static long liveAttemptUtc;

    static string FindCodexCli(){
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string p1=Path.Combine(local,"Programs","OpenAI","Codex","bin","codex.exe");
        if(File.Exists(p1))return p1;
        string binRoot=Path.Combine(local,"OpenAI","Codex","bin");
        if(Directory.Exists(binRoot)){
            string best=null;DateTime bestTime=DateTime.MinValue;
            try{
                foreach(string dir in Directory.GetDirectories(binRoot)){
                    string cand=Path.Combine(dir,"codex.exe");
                    if(File.Exists(cand)){
                        var t=File.GetLastWriteTimeUtc(cand);
                        if(t>bestTime){bestTime=t;best=cand;}
                    }
                }
            }catch{}
            if(best!=null)return best;
        }
        string apps=Path.Combine(local,"Microsoft","WindowsApps","codex.exe");
        if(File.Exists(apps))return apps;
        string pathEnv=Environment.GetEnvironmentVariable("PATH")??"";
        foreach(string part in pathEnv.Split(';')){
            if(string.IsNullOrWhiteSpace(part))continue;
            try{
                string cand=Path.Combine(part.Trim(),"codex.exe");
                if(File.Exists(cand))return cand;
            }catch{}
        }
        return null;
    }

    static double? GetDouble(Dictionary<string,object> d,string k){
        object v;
        if(d==null||!d.TryGetValue(k,out v)||v==null)return null;
        try{return Convert.ToDouble(v,CultureInfo.InvariantCulture);}catch{return null;}
    }
    static long? GetLong(Dictionary<string,object> d,string k){
        object v;
        if(d==null||!d.TryGetValue(k,out v)||v==null)return null;
        try{return Convert.ToInt64(v,CultureInfo.InvariantCulture);}catch{return null;}
    }
    static Dictionary<string,object> GetDict(Dictionary<string,object> d,string k){
        object v;
        if(d==null||!d.TryGetValue(k,out v))return null;
        return v as Dictionary<string,object>;
    }

    internal static Meters QueryLiveCli(){
        string cli=FindCodexCli();
        if(cli==null)return null;
        var psi=new ProcessStartInfo(cli,"app-server --listen stdio:// --forced-login-method chatgpt"){
            UseShellExecute=false,
            CreateNoWindow=true,
            RedirectStandardInput=true,
            RedirectStandardOutput=true,
            RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,
            WorkingDirectory=Path.GetDirectoryName(cli)
        };
        foreach(string key in new[]{"OPENAI_API_KEY","CODEX_API_KEY","OPENAI_BASE_URL","OPENAI_ORG_ID","OPENAI_PROJECT_ID","CODEX_ACCESS_TOKEN","CODEX_AUTH_JSON","CODEX_THREAD_ID","CODEX_INTERNAL_ORIGINATOR_OVERRIDE"}){
            if(psi.EnvironmentVariables.ContainsKey(key))psi.EnvironmentVariables.Remove(key);
        }
        Process proc=null;
        try{
            proc=Process.Start(psi);
            if(proc==null)return null;
            var resultBox=new Meters[1];
            var done=new ManualResetEventSlim(false);
            var json=new JavaScriptSerializer();
            var reader=new Thread(()=>{
                try{
                    string line;
                    while((line=proc.StandardOutput.ReadLine())!=null){
                        if(line.Length==0||line[0]!='{')continue;
                        var msg=json.DeserializeObject(line) as Dictionary<string,object>;
                        if(msg==null)continue;
                        long? id=GetLong(msg,"id");
                        if(id==1){
                            try{
                                proc.StandardInput.WriteLine("{\"method\":\"initialized\"}");
                                proc.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}");
                                proc.StandardInput.Flush();
                            }catch{break;}
                        }else if(id==2){
                            var res=GetDict(msg,"result");
                            var byId=GetDict(res,"rateLimitsByLimitId");
                            var lim=GetDict(byId,"codex")??GetDict(res,"rateLimits");
                            if(lim!=null){
                                var m=new Meters();
                                foreach(var win in new[]{GetDict(lim,"primary"),GetDict(lim,"secondary")}){
                                    if(win==null)continue;
                                    double? used=GetDouble(win,"usedPercent");
                                    long? mins=GetLong(win,"windowDurationMins");
                                    long? rst=GetLong(win,"resetsAt");
                                    if(!used.HasValue||!mins.HasValue)continue;
                                    if(mins.Value==300){m.five=Left(used.Value);m.shortReset=rst??0;}
                                    if(mins.Value==10080){m.week=Left(used.Value);m.longReset=rst??0;}
                                }
                                if(m.five>=0||m.week>=0){
                                    m.reported=DateTime.UtcNow;
                                    resultBox[0]=m;
                                }
                            }
                            done.Set();
                            break;
                        }
                    }
                }catch{}finally{done.Set();}
            }){IsBackground=true};
            reader.Start();
            proc.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"codex_meter\",\"title\":\"CodexMeter\",\"version\":\"1.0.0\"},\"capabilities\":{\"experimentalApi\":true}}}");
            proc.StandardInput.Flush();
            done.Wait(12000);
            try{proc.StandardInput.Close();}catch{}
            return resultBox[0];
        }catch{
            return null;
        }finally{
            if(proc!=null){
                try{if(!proc.HasExited)proc.Kill();}catch{}
                try{proc.Dispose();}catch{}
            }
        }
    }

    internal static void TriggerLiveRefresh(bool force){
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(!force&&now-Interlocked.Read(ref liveAttemptUtc)<35)return;
        if(Interlocked.CompareExchange(ref liveBusy,1,0)!=0)return;
        Interlocked.Exchange(ref liveAttemptUtc,now);
        var t=new Thread(()=>{
            try{
                var fresh=QueryLiveCli();
                if(fresh!=null&&fresh.reported!=default(DateTime)){
                    liveSnapshot=fresh;
                    SavePersisted(fresh);
                }
            }catch{}finally{
                Interlocked.Exchange(ref liveBusy,0);
            }
        }){IsBackground=true};
        t.Start();
    }

    public static Meters Poll(){
        var m=new Meters();
        string db=Database();
        if(db!=null){
            try{
                var latest=Query(db,"SELECT rollout_path FROM threads WHERE source IN ('vscode','cli') AND archived=0 ORDER BY updated_at DESC LIMIT 20");
                foreach(string path in latest){
                    try{
                        var item=Read(path);if(item==null)continue;
                        if(item.reported>m.reported)m.Quota(item);
                    }catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        var saved=LoadPersisted();
        if(saved!=null&&saved.reported>m.reported)m.Quota(saved);
        var live=liveSnapshot;
        if(live!=null&&live.reported>m.reported)m.Quota(live);
        if(m.reported!=default(DateTime)&&(saved==null||m.reported>saved.reported))SavePersisted(m);

        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(m.shortReset>0&&now>=m.shortReset)m.five=-1;
        if(m.longReset>0&&now>=m.longReset)m.week=-1;

        long lastAttempt=Interlocked.Read(ref liveAttemptUtc);
        if(m.five<0||m.week<0){
            // Local rollout is missing or expired (e.g. after ephemeral warmup or on another PC).
            if(now-lastAttempt>=35)TriggerLiveRefresh(false);
        }else if(now-lastAttempt>=300&&(DateTime.UtcNow-m.reported).TotalSeconds>=90){
            // Gentle cross-device sync every 5 minutes when no local chat has updated recently.
            TriggerLiveRefresh(false);
        }
        return m;
    }
}
