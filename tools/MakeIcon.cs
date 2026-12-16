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
            // Keep the large shell image PNG-compressed. Classic 32-bit DIBs avoid
            // broken alpha when .NET Framework Icon.ToBitmap reads smaller PNG frames.
            if(px<256) {
                int stride=px*4,maskStride=((px+31)/32)*4;
                var pixels=new byte[stride*px];
                new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0).CopyPixels(pixels,stride,0);
                using(var mem=new MemoryStream())
                using(var writer=new BinaryWriter(mem)) {
                    writer.Write(40);writer.Write(px);writer.Write(2*px);
                    writer.Write((ushort)1);writer.Write((ushort)32);
                    writer.Write(0);writer.Write(stride*px);
                    for(int i=0;i<4;i++)writer.Write(0);
                    for(int y=px-1;y>=0;y--)writer.Write(pixels,y*stride,stride);
                    for(int y=px-1;y>=0;y--) {
                        var mask=new byte[maskStride];
                        for(int x=0;x<px;x++)
                            if(pixels[y*stride+x*4+3]==0)mask[x/8]|=(byte)(128>>(x%8));
                        writer.Write(mask);
                    }
                    return mem.ToArray();
                }
            }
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
