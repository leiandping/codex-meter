using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;

internal class Bar : Form{
    const int WS_EX_LAYERED=0x80000,WS_EX_TRANSPARENT=0x20,WS_EX_NOACTIVATE=0x08000000,WS_EX_TOOLWINDOW=0x80;
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{
        var p=base.CreateParams;p.ExStyle|=WS_EX_LAYERED|WS_EX_TRANSPARENT|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW;return p;
    }}
    public Bar(){
        ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;Text="Codex 余量";Size=new Size(1,1);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x84){m.Result=(IntPtr)(-1);return;}
        // Prevent WinForms auto-scaling from clobbering UpdateLayeredWindow bounds on cross-DPI monitor moves.
        if(m.Msg==0x02E0){m.Result=IntPtr.Zero;return;}
        base.WndProc(ref m);
    }
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend{public byte op,flags,alpha,format;}
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr h);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr h,IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dc,ref Point p,ref Size s,IntPtr src,ref Point origin,int key,ref Blend blend,int flags);
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,int flags);
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int cmd);
    const int WS_EX_TOPMOST=0x8;
    static readonly IntPtr HWND_TOPMOST=new IntPtr(-1);
    static readonly IntPtr HWND_NOTOPMOST=new IntPtr(-2);
    public bool Transparent{get{return (GetWindowLong(Handle,-20)&0x8080020)==0x8080020;}}
    public bool Adjacent(IntPtr target){return GetWindow(target,3)==Handle;}
    public new bool Visible{get{return IsHandleCreated&&Placement.IsWindowVisible(Handle);}}
    public new void Hide(){if(IsHandleCreated&&Placement.IsWindowVisible(Handle))ShowWindow(Handle,0);}
    static bool IsRealNormalWindow(IntPtr h){
        if(!Placement.IsWindowVisible(h)||Placement.IsCloaked(h))return false;
        if((GetWindowLong(h,-20)&WS_EX_TOPMOST)!=0)return false;
        var r=Placement.Window(h);
        return r.Width>1&&r.Height>1;
    }
    static IntPtr NormalAbove(IntPtr target,IntPtr self){
        IntPtr cur=GetWindow(target,3);
        int guard=0;
        while(cur!=IntPtr.Zero&&++guard<256){
            if(cur!=self&&IsRealNormalWindow(cur))return cur;
            cur=GetWindow(cur,3);
        }
        return IntPtr.Zero;
    }
    public void Stack(IntPtr target){
        if(!IsHandleCreated)return;
        bool isTopmost=(GetWindowLong(Handle,-20)&WS_EX_TOPMOST)!=0;
        bool targetTopmost=(GetWindowLong(target,-20)&WS_EX_TOPMOST)!=0;
        bool targetForeground=Placement.GetForegroundWindow()==target||targetTopmost;
        if(targetForeground){
            // While target is foreground (or stacking popup above topmost bar), keep strictly topmost (still click-through).
            if(!isTopmost||targetTopmost)SetWindowPos(Handle,HWND_TOPMOST,0,0,0,0,0x13);
            return;
        }
        if(isTopmost)SetWindowPos(Handle,HWND_NOTOPMOST,0,0,0,0,0x13);
        // Check if Handle is already above target with no real normal window between them.
        IntPtr cur=GetWindow(target,3);
        int guard=0;
        bool alreadyGood=false;
        while(cur!=IntPtr.Zero&&++guard<64){
            if(cur==Handle){alreadyGood=true;break;}
            if(IsRealNormalWindow(cur))break;
            cur=GetWindow(cur,3);
        }
        if(alreadyGood)return;
        IntPtr after=NormalAbove(target,Handle);
        SetWindowPos(Handle,after,0,0,0,0,0x13);
    }
    public bool Present(Point pos,Bitmap bmp){
        IntPtr hwnd=Handle;
        IntPtr dc=GetDC(IntPtr.Zero),mem=CreateCompatibleDC(dc),obj=bmp.GetHbitmap(Color.FromArgb(0)),prior=SelectObject(mem,obj);
        try{
            Point origin=Point.Empty;Size sz=bmp.Size;
            var blend=new Blend{alpha=255,format=1};
            if(!Placement.IsWindowVisible(hwnd))ShowWindow(hwnd,4); // SW_SHOWNOACTIVATE before UpdateLayeredWindow
            bool ok=UpdateLayeredWindow(hwnd,dc,ref pos,ref sz,mem,ref origin,0,ref blend,2);
            return ok;
        }finally{SelectObject(mem,prior);DeleteObject(obj);DeleteDC(mem);ReleaseDC(IntPtr.Zero,dc);}
    }
    // Scale the 13px desktop UI text with the measured control height, including app zoom.
    internal static Font ComposerFont(float scale){
        return new Font("Segoe UI",11.92f*scale,FontStyle.Regular,GraphicsUnit.Pixel);
    }
    internal static float Len(Graphics g,string s,Font f){return g.MeasureString(s,f,2000,StringFormat.GenericTypographic).Width;}
    internal static void Label(Graphics g,string s,Font f,Color color,float x,float y){
        using(var b=new SolidBrush(color))g.DrawString(s,f,b,x,y-f.GetHeight(g)/2,StringFormat.GenericTypographic);
    }
    internal static Color Ink(int v,int i,bool dark){
        if(v<0)return Color.FromArgb(139,147,159);
        if(v<=10)return dark?Color.Salmon:Color.FromArgb(208,52,51);
        if(v<=25)return dark?Color.FromArgb(255,190,88):Color.FromArgb(197,108,8);
        if(dark)return i==0?Color.FromArgb(110,176,255):Color.FromArgb(188,152,255);
        return i==0?Color.FromArgb(46,107,211):Color.FromArgb(129,83,202);
    }
    internal static void Ring(Graphics g,float x,float cy,float d,float weight,int v,Color color){
        var box=new RectangleF(x,cy-d/2,d,d);
        using(var track=new Pen(Color.FromArgb(52,color),weight))g.DrawEllipse(track,box);
        using(var pen=new Pen(color,weight)){
            pen.StartCap=pen.EndCap=LineCap.Round;
            if(v>=100)g.DrawEllipse(pen,box);
            else if(v>0)g.DrawArc(pen,box,-90,v*3.6f);
        }
    }
    public static Bitmap Render(int width,int height,int[] vals,bool dark,bool compact){
        Rectangle[] ignore;
        return Render(width,height,vals,dark,compact,out ignore);
    }
    public static Bitmap Render(int width,int height,int[] vals,bool dark,bool compact,out Rectangle[] hits){
        hits=new Rectangle[2];
        if(width<80||height<12)return null;
        float scale=Math.Max(.62f,Math.Min(4f,height/26f));
        using(var scratch=new Bitmap(1,1))
        using(var tmp=Graphics.FromImage(scratch)){
            tmp.TextRenderingHint=TextRenderingHint.AntiAlias;
            for(int mode=compact?2:0;mode<5;mode++){
                float u=scale*(mode==0?1f:mode==1?.97f:mode==2?.94f:mode==3?.90f:.82f);
                bool ring=mode<3;
                var names=new[]{"5h","7d"};
                float gap=(mode==0?15:mode==1?12:mode==2?10:mode==3?8:5)*u;
                float pad=(mode>2?3:4)*u;
                float icon=ring?16*u:0;
                using(var normal=ComposerFont(u)){
                    float total=gap+5*u;
                    var labels=new string[names.Length];
                    for(int i=0;i<names.Length;i++){
                        labels[i]=vals[i]<0?"—":vals[i]+"%";
                        total+=Len(tmp,names[i],normal)+Len(tmp,labels[i],normal)+icon+pad;
                    }
                    if(total>width)continue;
                    var bmp=new Bitmap((int)Math.Ceiling(total),height,PixelFormat.Format32bppPArgb);
                    using(var g=Graphics.FromImage(bmp)){
                        g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAlias;
                        Color text=dark?Color.FromArgb(219,223,231):Color.FromArgb(80,87,99);
                        Color number=dark?Color.FromArgb(243,246,253):Color.FromArgb(39,45,55);
                        float x=2.5f*u,y=height/2f;
                        for(int i=0;i<names.Length;i++){
                            float start=x;
                            int remaining=vals[i];
                            Color col=Ink(remaining,i,dark);
                            if(ring)Ring(g,x+u,y,9.5f*u,1.75f*u,vals[i],col);
                            x+=icon;
                            Label(g,names[i],normal,text,x,y);x+=Len(g,names[i],normal)+pad;
                            Label(g,labels[i],normal,remaining<=25||!ring?col:number,x,y);
                            x+=Len(g,labels[i],normal);
                            float extra=Math.Min(gap/3,2.5f*u);
                            hits[i]=Rectangle.FromLTRB(Math.Max(0,(int)(start-extra)),0,Math.Min(bmp.Width,(int)Math.Ceiling(x+extra)),height);
                            x+=gap;
                        }
                    }
                    return bmp;
                }
            }
        }
        return null;
    }
}

