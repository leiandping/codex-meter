using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;

internal static class Placement {
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr awareness);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int val,int size);
    internal static bool IsCloaked(IntPtr h){int c=0;return DwmGetWindowAttribute(h,14,out c,4)==0&&c!=0;}
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int left,top,right,bottom; }
    public static Rectangle Window(IntPtr h) { Rect r; GetWindowRect(h,out r);return Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom); }
    public static bool IsClientHandle(IntPtr h) {
        if(h==IntPtr.Zero || !IsWindow(h)) return false;
        int pid; GetWindowThreadProcessId(h,out pid);
        try{using(var p=Process.GetProcessById(pid)){return (p.ProcessName=="ChatGPT"||p.ProcessName=="Codex")&&p.MainWindowHandle==h;}}catch{return false;}
    }
    public static bool Target(IntPtr h) {
        if(h==IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h)) return false;
        return IsClientHandle(h);
    }

    // Only read public accessibility names and screen bounds. No input, focus or control patterns.
    class Anchor {
        public Rectangle r;
        public string kind;
        public AutomationElement el;
    }
    static Anchor left,right,context;
    static IntPtr last;
    static uint lastDpi;
    static DateTime rescan;
    static Rectangle Box(System.Windows.Rect r) {
        if(r.IsEmpty || r.Width<=0 || r.Height<=0)return Rectangle.Empty;
        return Rectangle.FromLTRB((int)r.Left,(int)r.Top,(int)r.Right,(int)r.Bottom);
    }
    static string Kind(string name){
        if(Regex.IsMatch(name,@"^(上下文用量|上下文使用情况|Context usage|Context window usage)",RegexOptions.IgnoreCase))return "context";
        if(Regex.IsMatch(name,@"完全访问|默认权限|自动审查|自动审核|权限模式|选择权限|更改权限|修改权限|访问权限|沙盒|^默认$|Full access|permissions|^Default$|Auto.review|Read.only|只读",RegexOptions.IgnoreCase))return "access";
        if(Regex.IsMatch(name,@"选择模型|模型和推理|切换模型|模型选择|GPT[- ]|Instant|Codex|o[134][- ]|Select model|Switch model|Choose model|model picker|^模型$|^Model$|推理强度|reasoning effort",RegexOptions.IgnoreCase))return "model";
        if(Regex.IsMatch(name,@"添加文件|添加照片|添加附件|添加内容|Add files|Add photos|Add attachments|^Add$|^添加$",RegexOptions.IgnoreCase))return "add";
        if(Regex.IsMatch(name,@"听写|语音|麦克风|停止生成|发送消息|停止响应|Dictat|Voice|Stop streaming|Send message",RegexOptions.IgnoreCase))return "mic";
        return "-";
    }
    static bool IsContext(Rectangle icon,Rectangle model){
        return !icon.IsEmpty&&icon.Right<=model.Left+2&&model.Left-icon.Right<model.Height
            &&Math.Abs(icon.Top+icon.Height/2-model.Top-model.Height/2)<model.Height/3;
    }
    static Rectangle Gap(Rectangle a,Rectangle b,Rectangle icon,Rectangle w,float scale) {
        if(a.IsEmpty||b.IsEmpty||!w.Contains(a)||!w.Contains(b)||a.Height<12||b.Height<12)return Rectangle.Empty;
        int ya=a.Y+a.Height/2,yb=b.Y+b.Height/2;
        if(Math.Abs(ya-yb)>Math.Max(5,a.Height/3)||b.Left-a.Right<95*scale||ya<w.Top+w.Height*.33)return Rectangle.Empty;
        int pad=(int)Math.Max(6*scale,a.Height*.22);
        // Keep room for the native ring even while the client rebuilds its toolbar.
        int edge=IsContext(icon,b)?icon.Left:b.Left-(int)Math.Round(b.Height*.71);
        int available=edge-a.Right-2*pad;
        return available<80?Rectangle.Empty:new Rectangle(a.Right+pad,(ya+yb)/2,available,Math.Min(a.Height,b.Height));
    }
    public static Rectangle Find(IntPtr h, bool diagnostics){
        var w=Window(h);
        uint dpi=GetDpiForWindow(h);
        float scale=dpi/96f;
        if(left!=null&&right!=null&&h==last&&dpi==lastDpi&&DateTime.UtcNow<rescan&&!diagnostics){
            try {
                var a=left.el.Current;var b=right.el.Current;
                var model=Box(b.BoundingRectangle);
                var icon=context==null?Rectangle.Empty:Box(context.el.Current.BoundingRectangle);
                var g=Gap(Box(a.BoundingRectangle),model,icon,w,scale);
                if(!g.IsEmpty && (context==null||IsContext(icon,model)) && Kind(a.Name)==left.kind && Kind(b.Name)==right.kind) return g;
            }catch{}
        }
        left=right=context=null;last=h;lastDpi=dpi;
        var anchors=new List<Anchor>();
        var root=AutomationElement.FromHandle(h);
        var request=new CacheRequest();
        request.Add(AutomationElement.NameProperty);request.Add(AutomationElement.BoundingRectangleProperty);
        request.Add(AutomationElement.ControlTypeProperty);
        var buttons=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                 new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Image),
                 new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox));
        if(diagnostics)Console.WriteLine("window {0}, dpi scale {1}",w,scale);
        using(request.Activate()){
            var els=root.FindAll(TreeScope.Descendants,buttons);
            if(diagnostics)Console.WriteLine("buttons {0}",els.Count);
            foreach(AutomationElement el in els){
                var r=Box(el.Cached.BoundingRectangle);
                if(r.IsEmpty||!w.Contains(r)||r.Top<w.Top+w.Height*.32)continue;
                string kind=Kind(el.Cached.Name??"");
                if(diagnostics&&(kind!="-"||r.Top>w.Bottom-160*scale))Console.WriteLine("{0} {1}",kind,r);
                if(el.Cached.ControlType==ControlType.Image&&kind!="context")continue;
                anchors.Add(new Anchor{el=el,r=r,kind=kind});
            }
        }
        int best=Int32.MinValue;Rectangle result=Rectangle.Empty;
        foreach(var a in anchors){
            if(a.kind!="access"&&a.kind!="add")continue;
            foreach(var b in anchors){
                if(b.kind!="model")continue;
                var native=anchors.Find(item=>item.kind=="context"&&IsContext(item.r,b.r));
                var g=Gap(a.r,b.r,native==null?Rectangle.Empty:native.r,w,scale);if(g.IsEmpty)continue;
                bool blocked=false;
                foreach(var other in anchors){
                    if(other==a||other==b||other.r.Width<8)continue;
                    if(other.r.Top<=g.Y&&other.r.Bottom>=g.Y&&other.r.Right>g.X&&other.r.Left<g.Right&&other.r.Width<g.Width){blocked=true;break;}
                }
                if(blocked)continue;
                int score=(g.Y-w.Y)+(a.kind=="access"?10000:0);
                if(score>best){best=score;left=a;right=b;context=native;result=g;}
            }
        }
        rescan=DateTime.UtcNow.AddSeconds(6);
        return result;
    }

    static readonly Regex BannerMatch=new Regex(@"额度已用完|达到使用上限|usage limit|hit your.{0,24}limit|limit.{0,24}reset",RegexOptions.IgnoreCase);
    static readonly Regex TimeMatch=new Regex(@"\b(\d{1,2}):(\d{2})(?:\s*(AM|PM))?\b",RegexOptions.IgnoreCase);
    static readonly Regex CnDateMatch=new Regex(@"(\d{1,2})\s*月\s*(\d{1,2})\s*日");
    static readonly Regex SlashDateMatch=new Regex(@"\b(\d{1,2})/(\d{1,2})\b");
    static readonly Regex TomorrowMatch=new Regex(@"明天|tomorrow",RegexOptions.IgnoreCase);

    internal static long ParseBannerReset(string text,DateTimeOffset nowLocal){
        if(string.IsNullOrEmpty(text))return 0;
        var tm=TimeMatch.Match(text);
        if(!tm.Success)return 0;
        int hour,min;
        if(!int.TryParse(tm.Groups[1].Value,out hour)||!int.TryParse(tm.Groups[2].Value,out min))return 0;
        if(min<0||min>59)return 0;
        string ampm=tm.Groups[3].Value;
        if(!string.IsNullOrEmpty(ampm)){
            if(hour<1||hour>12)return 0;
            bool pm=ampm.Equals("PM",StringComparison.OrdinalIgnoreCase);
            if(pm&&hour<12)hour+=12;
            else if(!pm&&hour==12)hour=0;
        }else if(hour<0||hour>23)return 0;

        DateTime baseDate=nowLocal.Date;
        bool hasExplicitDate=false;
        var cn=CnDateMatch.Match(text);
        var sl=cn.Success?null:SlashDateMatch.Match(text);
        if(cn.Success||(sl!=null&&sl.Success)){
            var dm=cn.Success?cn:sl;
            int mo,dy;
            if(int.TryParse(dm.Groups[1].Value,out mo)&&int.TryParse(dm.Groups[2].Value,out dy)){
                int yr=nowLocal.Year;
                try{
                    var candidate=new DateTime(yr,mo,dy);
                    if((nowLocal.Date-candidate).TotalDays>180)candidate=new DateTime(yr+1,mo,dy);
                    baseDate=candidate;
                    hasExplicitDate=true;
                }catch{}
            }
        }else if(TomorrowMatch.IsMatch(text)){
            baseDate=nowLocal.Date.AddDays(1);
            hasExplicitDate=true;
        }

        var localDt=new DateTime(baseDate.Year,baseDate.Month,baseDate.Day,hour,min,0,DateTimeKind.Local);
        var target=new DateTimeOffset(localDt);
        if(!hasExplicitDate&&target<nowLocal.AddMinutes(-1))target=target.AddDays(1);
        return target.ToUnixTimeSeconds();
    }

    // Read Codex's rate-limit banner above the composer as a fallback when another device exhausted quota.
    internal static bool ReadLimitBanner(IntPtr h,Rectangle gap,out long resetAt){
        resetAt=0;
        if(h==IntPtr.Zero||gap.IsEmpty)return false;
        try{
            var w=Window(h);
            float scale=GetDpiForWindow(h)/96f;
            int minTop=Math.Max(w.Top,gap.Y-(int)(340*scale));
            int maxBottom=gap.Y;
            var root=AutomationElement.FromHandle(h);
            var request=new CacheRequest();
            request.Add(AutomationElement.NameProperty);
            request.Add(AutomationElement.BoundingRectangleProperty);
            var cond=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text);
            using(request.Activate()){
                var els=root.FindAll(TreeScope.Descendants,cond);
                bool found=false;
                int bestBottom=-1;
                long bestReset=0;
                var nowLocal=DateTimeOffset.Now;
                foreach(AutomationElement el in els){
                    var r=Box(el.Cached.BoundingRectangle);
                    if(r.IsEmpty||!w.Contains(r)||r.Top<minTop||r.Bottom>maxBottom)continue;
                    string name=el.Cached.Name??"";
                    if(name.Length<6||name.Length>240)continue;
                    if(!BannerMatch.IsMatch(name))continue;
                    found=true;
                    long parsed=ParseBannerReset(name,nowLocal);
                    if(parsed>0&&r.Bottom>bestBottom){bestBottom=r.Bottom;bestReset=parsed;}
                }
                if(bestReset>0){resetAt=bestReset;return true;}
                return found;
            }
        }catch{return false;}
    }
}

