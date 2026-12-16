// Reproducible silent product walkthrough. Uses WPF snapshots of the built-in fixture.
// Pointer gestures and captions explain the real intermediate application states.
using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal static class Walkthrough
{
    const int Width=1920, Height=1080, Rate=30;
    static string folder;
    static Bitmap mark;
    static readonly Dictionary<string,Bitmap> plates=new Dictionary<string,Bitmap>();
    static readonly Color Ink=RGB(0x132141), Cobalt=RGB(0x274FE4), Grey=RGB(0x435274);
    static Color RGB(int rgb) {return Color.FromArgb(unchecked((int)0xFF000000)|rgb);}
    static double E(double value) {
        value=Math.Max(0,Math.Min(1,value));return value*value*(3-2*value);
    }
    static readonly string[,] copy={
        {"先看占用","大色块代表更大占用。\n悬停可找到左侧目录。","Ctrl + 6","切换环形图"},
        {"圈出大项","把下载目录中的视频、\n配乐、字体和旧安装包\n加入待整理。","4 项","合计 26 GiB"},
        {"拖动试排","把航拍视频拖进旅行影像。\n右图立即显示新的分布。","40 → 48 GiB","旅行影像"},
        {"分开归档","配乐放回声音素材，\n字体样张放进设计项目。\n同盘移动，合计不变。","14 GiB","已预演移动"},
        {"预演回收","选中旧安装包，\n查看移出范围后的大小。\n回收站仍占磁盘空间。","128 → 116 GiB","整理范围"},
        {"问问 AI","先查看发送内容，再选择\n要加入预演的移动建议。\n这里展示的是示例回复。","可选","无需 AI 也能整理"},
        {"最后核对","对照两张图检查去向。\n本机扫描并确认后，\n才会实际操作。","Ctrl + M","打开整理预演"}
    };
    static GraphicsPath Round(float x,float y,float w,float h,float r)
    {
        var p=new GraphicsPath();float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();
        return p;
    }
    static void Card(Graphics g,Color color,float x,float y,float w,float h,float r) {
        using(var p=Round(x,y,w,h,r))using(var b=new SolidBrush(color))g.FillPath(b,p);
    }
    static void Text(Graphics g,string text,float x,float y,float size,Color color,bool bold=false,string face="Microsoft YaHei UI") {
        using(var brush=new SolidBrush(color))
        using(var font=new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone()) {
            fmt.FormatFlags|=StringFormatFlags.NoWrap;
            g.DrawString(text,font,brush,x,y,fmt);
        }
    }
    static void Set(Graphics g) {
        g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    }
    static void Glow(Graphics g,int x,int y,int w,Color c) {
        using(var p=new GraphicsPath()) {
            p.AddEllipse(x,y,w,w);
            using(var b=new PathGradientBrush(p)) {
                b.CenterColor=c;b.SurroundColors=new[]{Color.FromArgb(0,c)};
                g.FillPath(b,p);
            }
        }
    }
    static RectangleF Frame(int width,int height)
    {
        float scale=Math.Min(1430f/width,906f/height);
        float w=width*scale,h=height*scale;
        return new RectangleF(1154-w/2,535-h/2,w,h);
    }
    static void Picture(Graphics g,string id,RectangleF r)
    {
        using(var pic=Image.FromFile(Path.Combine(folder,id+".png"))) {
            for(int i=40;i>=1;i-=2)Card(g,Color.FromArgb(i>22?1:2,28,45,98),r.X-i*.68f,r.Y-i*.62f+12,r.Width+i*1.36f,r.Height+i*1.3f,16+i*.7f);
            Card(g,Color.FromArgb(180,255,255,255),r.X-4,r.Y-4,r.Width+8,r.Height+8,19);
            var state=g.Save();
            using(var clip=Round(r.X,r.Y,r.Width,r.Height,16))g.SetClip(clip);
            using(var attr=new ImageAttributes()) {
                attr.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(pic,Rectangle.Round(r),0,0,pic.Width,pic.Height,GraphicsUnit.Pixel,attr);
            }
            g.Restore(state);
        }
    }
    static Bitmap Plate(int scene,string id) {
        Bitmap plate;string key=scene+"-"+id;
        if(plates.TryGetValue(key,out plate))return plate;
        plate=new Bitmap(Width,Height,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(plate)) {
            Set(g);
            using(var bg=new LinearGradientBrush(new Rectangle(0,0,Width,Height),RGB(0xF9FAFD),RGB(0xDDE9FF),28))g.FillRectangle(bg,0,0,Width,Height);
            Glow(g,640,-820,1760,RGB(0xAABCFF));
            Glow(g,1030,430,1480,RGB(0xFFCBBE));
            using(var pen=new Pen(Color.FromArgb(105,255,255,255),1.7f))
                for(int i=0;i<16;i++)g.DrawBezier(pen,150+i*50,1120,880+i*50,900,790+i*50,540,1950,700-i*30);
            g.DrawImage(mark,58,73,57,57);
            Text(g,"盘序",129,78,34,Ink,true);
            Text(g,"DiskLoom",212,80,34,Ink,true,"Segoe UI");
            Text(g,"0"+(scene+1)+"    /    07",62,302,25,Cobalt,true,"Segoe UI");
            Text(g,copy[scene,0],58,366,54,Ink,true);
            int row=0;
            foreach(var line in copy[scene,1].Split('\n'))Text(g,line,61,480+row++*46,26,Grey);
            Card(g,Color.FromArgb(170,255,255,255),57,677,331,140,22);
            Text(g,copy[scene,2],81,696,35,Cobalt,true);
            Text(g,copy[scene,3],81,755,22,Grey);
            Text(g,"内置示例   /   仅作预演",60,951,21,Grey);
            if(scene==5) {
                Picture(g,"insight",new RectangleF(450,217,667,602));
                Picture(g,"advice",new RectangleF(1138,157,717,744));
                Text(g,"本机分析",458,850,22,Grey,true);
                Text(g,"AI 回复示例",1144,928,22,Grey,true);
            } else Picture(g,id,scene<=1?Frame(1520,926):Frame(1444,863));
        }
        plates[key]=plate;return plate;
    }
    static string Shot(int n,double t) {
        switch(n) {
            case 0:return t<.76?"map-0":t<2.30?"map-linked":"rings-light";
            case 1:return t<1.46?"detail":"queue";
            case 2:return t<2.38?"pre-0":"step-1";
            case 3:return t<1.24?"step-1":t<3.04?"step-2":"step-3";
            case 4:return t<.55?"step-3":t<1.83?"pre-3":"step-4";
            case 5:return "advice";
            default:return t<1.05?"step-4":"done-rings";
        }
    }
    static void Focus(Graphics g,RectangleF box,double amount) {
        if(amount<=0)return;
        var alpha=(int)(255*amount);
        using(var p=Round(box.X-4,box.Y-4,box.Width+8,box.Height+8,12))
        using(var edge=new Pen(Color.FromArgb(alpha,Color.White),9))
        using(var blue=new Pen(Color.FromArgb(alpha,Cobalt),5)) {
            g.DrawPath(edge,p);g.DrawPath(blue,p);
        }
    }
    static void Pointer(Graphics g,float x,float y,double click,string drag) {
        var state=g.Save();g.TranslateTransform(x,y);
        if(click>=0 && click<.48) {
            float u=(float)(click/.48),r=13+37*u;
            using(var pen=new Pen(Color.FromArgb((int)(240*(1-u)),Cobalt),5))
                g.DrawEllipse(pen,-r,-r,2*r,2*r);
        }
        using(var halo=new SolidBrush(Color.FromArgb(46,Cobalt)))g.FillEllipse(halo,-24,-24,48,48);
        if(drag!=null) {
            Card(g,Cobalt,26,28,172,47,15);
            Text(g,drag,42,37,20,Color.White,true);
        }
        var points=new[]{new Point(0,0),new Point(3,36),new Point(12,27),new Point(21,43),
            new Point(28,39),new Point(19,23),new Point(33,22)};
        using(var pen=new Pen(Color.White,6){LineJoin=LineJoin.Round})
        using(var fill=new SolidBrush(Ink)) {g.DrawPolygon(pen,points);g.FillPolygon(fill,points);}
        g.Restore(state);
    }
    // Coordinates are expressed in the original application's logical pixels.
    static void Motion(Graphics g,int n,double t) {
        RectangleF r=n<2?Frame(1520,926):Frame(1444,863);
        float scale=r.Width/(n<2?1520:1444);
        Func<float,float,float,float,RectangleF> box=(x,y,w,h)=>new RectangleF(r.X+x*scale,r.Y+y*scale,w*scale,h*scale);
        Action<double,double,double,string> point=(x,y,time,file)=>Pointer(g,r.X+scale*(float)x,r.Y+scale*(float)y,t-time,file);
        Func<double,double,double> ease=(a,b)=>E((t-a)/(b-a));
        Func<double,double,double> span=(a,b)=>ease(a,a+.14)*(1-ease(b-.14,b));
        double u;
        switch(n) {
            case 0:
                u=ease(.15,.81);
                if(t<1.63)point(796-261*u,360+342*u,.84,null);
                else if(t<2.56) {
                    u=ease(1.63,2.24);point(535-123*u,702-575*u,2.30,null);
                }
                Focus(g,box(9,293,256,35),span(.80,1.82));
                break;
            case 1:
                u=ease(.53,1.38);
                if(t<1.75)point(853+250*u,378-354*u,1.46,null);
                Focus(g,box(288,183,901,155),span(1.60,2.77));
                if(t>=2.55) {
                    u=ease(2.55,3.53);point(745+453*u,239-211*u,3.59,null);
                }
                break;
            case 2:
                u=ease(.84,2.36);
                Focus(g,box(900,150,309,310),span(1.6,2.41));
                if(t<2.73)point(721+277*u,376-212*u-58*Math.Sin(Math.PI*u),t<2.38?.72:2.38,t>.78 && t<2.38?"海岸航拍.mov":null);
                Focus(g,box(1093,290,154,106),span(2.67,3.95));
                break;
            case 3:
                if(t<1.48) {
                    u=ease(.30,1.21);point(814+431*u,361+255*u-85*Math.Sin(Math.PI*u),t<1.24?.23:1.24,t>.29 && t<1.24?"配乐合集.zip":null);
                } else if(t<3.42) {
                    u=ease(1.48,1.94);double v=ease(2.17,3.02);
                    point(1245-427*u+151*v,616-180*u+68*v-60*Math.Sin(Math.PI*v),t<3.04?2.06:3.04,t>2.10 && t<3.04?"字体样张.zip":null);
                }
                Focus(g,box(1347,92,69,27),span(3.18,3.98));break;
            case 4:
                if(t<2.20) {
                    u=ease(.78,1.75);point(156+85*u,164+584*u,t<1.28?.55:1.83,null);
                }
                Focus(g,box(1346,90,73,30),span(2.11,3.90));
                break;
            case 5:
                Focus(g,new RectangleF(1159,360,140,22),span(.12,1.15));
                Focus(g,new RectangleF(1160,596,672,104),span(1.38,3.68));break;
            case 6:
                if(t<1.45) {u=ease(.08,.96);point(1120+116*u,189-149*u,1.05,null);}
                Focus(g,box(1345,90,73,30),span(1.86,3.62));break;
        }
    }
    static void Render(int frame,Bitmap canvas) {
        double time=(double)frame/Rate;
        int n=(int)(time/4);double t=time-n*4;
        using(var g=Graphics.FromImage(canvas)) {
            Set(g);
            var bg=Plate(n,Shot(n,t));
            if(n>0 && t<.22) {
                g.DrawImageUnscaled(Plate(n-1,Shot(n-1,3.999)),0,0);
                using(var opacity=new ImageAttributes()) {
                    opacity.SetColorMatrix(new ColorMatrix{Matrix33=(float)E(t/.22)});
                    g.DrawImage(bg,new Rectangle(0,0,Width,Height),0,0,Width,Height,GraphicsUnit.Pixel,opacity);
                }
            } else g.DrawImageUnscaled(bg,0,0);
            if(n==0 || t>=.22)Motion(g,n,t);
            for(int i=0;i<7;i++) {
                float left=62+i*44;
                Card(g,RGB(0xD0DAEE),left,907,36,6,3);
                float done=i<n?36:i==n?Math.Min(36,9*(float)t):0;
                if(done>=6)Card(g,Cobalt,left,907,done,6,3);
            }
        }
    }
    public static void Main(string[] args) {
        if(args.Length!=4)throw new ArgumentException("frames, app icon, FFmpeg path, output path");
        folder=args[0];string target=Path.GetFullPath(args[3]);
        if(File.Exists(target))throw new IOException("Choose a fresh file for the walkthrough.");
        using(var ico=new Icon(args[1],64,64))mark=ico.ToBitmap();
        var config=new ProcessStartInfo(args[2],"-nostdin -v error -n -f rawvideo -pixel_format bgra -video_size 1920x1080 -framerate 30 -i pipe:0 "+
            "-an -c:v libx264 -threads 6 -preset medium -crf 17 -pix_fmt yuv420p -g 60 -movflags +faststart \""+target+"\"");
        config.CreateNoWindow=true;config.UseShellExecute=false;config.RedirectStandardInput=true;
        using(var movie=Process.Start(config))
        using(var canvas=new Bitmap(Width,Height,PixelFormat.Format32bppRgb)) {
            byte[] pixels=new byte[Width*Height*4];
            using(var pipe=movie.StandardInput.BaseStream) {
                for(int i=0;i<28*Rate;i++) {
                    Render(i,canvas);
                    var b=canvas.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                    try {Marshal.Copy(b.Scan0,pixels,0,pixels.Length);}finally{canvas.UnlockBits(b);}
                    pipe.Write(pixels,0,pixels.Length);
                    if(i%(4*Rate)==0)Console.WriteLine("Chapter {0}/7",1+i/(4*Rate));
                }
            }
            if(!movie.WaitForExit(120000)){movie.Kill();throw new TimeoutException("FFmpeg timeout");}
            if(movie.ExitCode!=0)throw new IOException("FFmpeg export failed.");
        }
        foreach(var p in plates.Values)p.Dispose();
        mark.Dispose();
        Console.WriteLine("28 s, 1920 x 1080, H.264   "+new FileInfo(target).Length+" bytes");
    }
}
