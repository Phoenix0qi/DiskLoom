using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DirectoryAtlas
{
    internal static class Verification
    {
        static byte[] Frame(int px)
        {
            var view=Theme.Mark();view.Width=px;view.Height=px;
            view.Measure(new Size(px,px));view.Arrange(new Rect(0,0,px,px));view.UpdateLayout();
            var bitmap=new RenderTargetBitmap(px,px,96,96,PixelFormats.Pbgra32);bitmap.Render(view);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var mem=new MemoryStream()){png.Save(mem);return mem.ToArray();}
        }
        [STAThread] static void Main(string[] args)
        {
            int[] sizes={16,20,24,32,40,48,64,96,128,256};
            var images=sizes.Select(Frame).ToArray();
            using(var w=new BinaryWriter(File.Create(args[0]))) {
                w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
                int offset=6+16*sizes.Length;
                for(int i=0;i<sizes.Length;i++) {
                    w.Write((byte)(sizes[i]%256));w.Write((byte)(sizes[i]%256));
                    w.Write((short)0);w.Write((short)1);w.Write((short)32);
                    w.Write(images[i].Length);w.Write(offset);offset+=images[i].Length;
                }
                foreach(var png in images)w.Write(png);
            }
            var icon=new IconBitmapDecoder(new Uri(Path.GetFullPath(args[0])),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            if(icon.Frames.Count!=sizes.Length)throw new InvalidDataException("Icon frame count mismatch");
            Console.WriteLine("OK "+icon.Frames.Count+" icon variants");
        }
    }
}
