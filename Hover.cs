using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class QuotaTip : IDisposable {
    readonly Bar popup=new Bar();
    int hovered=-1;
    long since;
    string key;
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
    internal bool Visible{get{return popup.Visible;}}
    internal bool Transparent{get{return popup.Transparent;}}
    internal Rectangle Bounds{get{return Placement.Window(popup.Handle);}}
    internal static string[] Lines(int index,int percent,long reset,long now){
        string title=index==0?"5 小时额度":"7 天额度";
        bool valid=reset>0&&reset<253402214400L;
        if(valid&&now>=reset)return new[]{title,"已到重置时间，等待额度更新",""};
        title+=percent<0?"暂无数据":"剩余 "+percent+"%";
        if(!valid)return new[]{title,"暂无重置时间",""};
        var time=DateTimeOffset.FromUnixTimeSeconds(reset).ToLocalTime();
        string stamp=time.ToString("M月d日  HH:mm:ss",CultureInfo.InvariantCulture);
        var delta=TimeSpan.FromSeconds(reset-now);
        string countdown=(delta.Days>0?delta.Days+" 天  ":"")+delta.ToString(@"hh\:mm\:ss",CultureInfo.InvariantCulture);
        return new[]{title,stamp,countdown};
    }

    static readonly System.Windows.Media.FontFamily TipFamily=new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI");
    static readonly Typeface TipTypeface=new Typeface(TipFamily,FontStyles.Normal,FontWeights.Medium,FontStretches.Normal);

    // Render with WPF DirectWrite (same Windows text engine as Chromium) into premultiplied PBGRA32.
    internal static Bitmap Render(int index,int percent,long reset,long now,int barHeight){
        var lines=Lines(index,percent,reset,now);
        bool timed=lines[2].Length>0;
        string[] rows=timed?new[]{lines[1]+" 重置","倒计时 "+lines[2],lines[0]}:new[]{lines[1],lines[0]};
        double u=Math.Max(0.8,Math.Min(4.0,barHeight/26.0));
        double fontPx=12.0*u;

        var fts=new FormattedText[rows.Length];
        double content=0;
        for(int i=0;i<rows.Length;i++){
            var col=i==rows.Length-1
                ?System.Windows.Media.Color.FromRgb(250,250,250)
                :System.Windows.Media.Color.FromRgb(167,168,169);
            var brush=new SolidColorBrush(col);
            brush.Freeze();
            var ft=new FormattedText(
                rows[i],
                CultureInfo.CurrentUICulture,
                System.Windows.FlowDirection.LeftToRight,
                TipTypeface,
                fontPx,
                brush,
                null,
                TextFormattingMode.Ideal,
                1.0);
            fts[i]=ft;
            content=Math.Max(content,ft.WidthIncludingTrailingWhitespace);
        }

        double w=Math.Ceiling(Math.Max(162.0*u,content+24.0*u));
        double h=(timed?63.0:45.0)*u;
        double margin=13.0*u;
        int pw=(int)Math.Ceiling(w+2*margin);
        int ph=(int)Math.Ceiling(h+2*margin);

        var dv=new DrawingVisual();
        TextOptions.SetTextFormattingMode(dv,TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(dv,TextRenderingMode.Grayscale);
        using(var dc=dv.RenderOpen()){
            var rect=new Rect(margin,margin,w,h);
            for(int k=10;k>=1;k--){
                var spread=rect;
                spread.Inflate(0.95*k*u,0.95*k*u);
                spread.Offset(0,3.0*u);
                byte alpha=(byte)(1+(10-k)/2);
                var sh=new SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha,0,0,0));
                sh.Freeze();
                double rad=(14.0+0.95*k)*u;
                dc.DrawRoundedRectangle(sh,null,spread,rad,rad);
            }
            var fill=new SolidColorBrush(System.Windows.Media.Color.FromRgb(27,30,32));
            fill.Freeze();
            dc.DrawRoundedRectangle(fill,null,rect,14.0*u,14.0*u);

            for(int i=0;i<rows.Length;i++){
                double x=margin+(w-fts[i].WidthIncludingTrailingWhitespace)/2.0;
                double cy=margin+(13.5+i*18.0)*u;
                double y=cy-fts[i].Height/2.0;
                dc.DrawText(fts[i],new System.Windows.Point(x,y));
            }
        }

        var rtb=new RenderTargetBitmap(pw,ph,96,96,PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();

        var bmp=new Bitmap(pw,ph,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        var data=bmp.LockBits(new Rectangle(0,0,pw,ph),ImageLockMode.WriteOnly,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try{
            rtb.CopyPixels(Int32Rect.Empty,data.Scan0,data.Stride*ph,data.Stride);
        }finally{
            bmp.UnlockBits(data);
        }
        return bmp;
    }

    internal static System.Drawing.Point Position(Rectangle hit,System.Drawing.Size size,Rectangle area){
        int x=hit.Left+(hit.Width-size.Width)/2;
        int overlap=(int)Math.Round(hit.Height*0.55);
        int top=hit.Top-size.Height+overlap;
        if(top<area.Top&&hit.Bottom-overlap+size.Height<=area.Bottom)top=hit.Bottom-overlap;
        return new System.Drawing.Point(
            Math.Max(area.Left,Math.Min(area.Right-size.Width,x)),
            Math.Max(area.Top,Math.Min(area.Bottom-size.Height,top)));
    }
    internal static int Hit(Rectangle[] hits,System.Drawing.Point p){
        if(hits!=null)for(int i=0;i<hits.Length;i++)if(hits[i].Contains(p))return i;
        return -1;
    }
    internal void Hide(){
        if(popup.Visible)popup.Hide();
        hovered=-1;key=null;
    }
    // Layered windows stay click-through. Only inspect the pointer over the two painted items.
    internal void Update(Bar bar,IntPtr owner,Rectangle[] hits,Meters values,long tick){
        UpdateAt(bar,owner,hits,values,tick,Cursor.Position);
    }
    internal void UpdateAt(Bar bar,IntPtr owner,Rectangle[] hits,Meters values,long tick,System.Drawing.Point pt){
        int item=Hit(hits,pt);
        if(item<0||Control.MouseButtons!=MouseButtons.None){Hide();return;}
        IntPtr root=GetAncestor(WindowFromPoint(pt),2);
        if(root!=owner&&root!=bar.Handle&&(!popup.Visible||root!=popup.Handle)){Hide();return;}
        ShowItem(bar,hits[item],item,values,tick,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }
    internal void ShowItem(Bar bar,Rectangle hit,int item,Meters values,long tick,long now){
        if(item!=hovered){
            bool swap=popup.Visible;
            hovered=item;since=swap?tick-320:tick;key=null;
        }
        if(tick-since<320)return;
        int v=item==0?values.five:values.week;
        long reset=item==0?values.shortReset:values.longReset;
        string next=string.Join("|",item,v,reset,reset>now?now:0,hit);
        if(next!=key){
            using(var image=Render(item,v,reset,now,hit.Height)){
                System.Drawing.Point at=Position(hit,image.Size,Screen.FromRectangle(hit).WorkingArea);
                if(!popup.Present(at,image)){Hide();return;}
            }
            key=next;
        }
        popup.Stack(bar.Handle);
    }
    public void Dispose(){popup.Dispose();}
}
