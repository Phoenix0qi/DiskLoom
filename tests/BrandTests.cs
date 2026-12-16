using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Media.Imaging;

namespace DirectoryAtlas
{
    internal static class Verification
    {
        static void Validate(Bitmap b,int size)
        {
            var sky=b.GetPixel(size*36/64,size*22/64);
            var amber=b.GetPixel(size*36/64,size*42/64);
            var white=b.GetPixel(size*18/64,size*32/64);
            if(b.Width!=size || b.Height!=size || sky.B<235 || sky.G<210 || sky.R>198 ||
                amber.R<230 || amber.B>178 || white.R<225 || white.G<225 || white.B<225 ||
                b.GetPixel(0,0).A>55)
                throw new InvalidDataException("Unexpected icon colors at "+size+"px   "+sky+" "+amber+" "+white);
        }
        [STAThread] static void Main(string[] args) {
            try {Run(args);}
            catch(Exception e){Console.Error.WriteLine(e.Message);Environment.ExitCode=1;}
        }
        static void Run(string[] args) {
            var sizes=new[]{16,20,24,32,40,48,64,96,128,256};
            byte[] raw;
            if(args.Length>0) raw=File.ReadAllBytes(args[0]);
            else using(var stream=typeof(Verification).Assembly.GetManifestResourceStream("app.ico"))
                using(var copy=new MemoryStream()) {stream.CopyTo(copy);raw=copy.ToArray();}
            using(var input=new MemoryStream(raw)) {
                var frames=new IconBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames.OrderBy(f=>f.PixelWidth).ToList();
                if(frames.Count!=sizes.Length)throw new InvalidDataException("Missing icon sizes");
                for(int i=0;i<sizes.Length;i++) {
                    var enc=new PngBitmapEncoder();enc.Frames.Add(frames[i]);
                    using(var png=new MemoryStream()) {
                        enc.Save(png);png.Position=0;
                        using(var b=new Bitmap(png))Validate(b,sizes[i]);
                    }
                }
                Console.WriteLine("OK WPF reads all 10 icon sizes and preserves transparency");
            }
            foreach(var size in sizes) {
                if(size==256)continue;
                using(var input=new MemoryStream(raw))
                using(var icon=new Icon(input,size,size))
                using(var clone=(Icon)icon.Clone())
                using(var b=clone.ToBitmap()) Validate(b,size);
            }
            Console.WriteLine("OK Windows Forms tray icons preserve colors and transparency");
            if(args.Length==0) {
                using(var ico=Icon.ExtractAssociatedIcon(typeof(Verification).Assembly.Location))
                using(var img=ico.ToBitmap())Validate(img,img.Width);
                Console.WriteLine("OK shell icon from the compiled executable");
            }
        }
    }
}
