// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
internal static class Bake {
    static void Encode(BitmapSource image,Stream stream) {
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));png.Save(stream);
    }
    [STAThread]
    static void Main(string[] args) {
        using(var stream=File.Create(args[0]))Encode(Sky.Draw(),stream);
        var mark=new DrawingVisual();
        using(var dc=mark.RenderOpen()){
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(10,30,46)),null,new Rect(0,0,256,256),55,55);
            dc.PushTransform(new MatrixTransform(6,0,0,6,32,44));
            dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(134,255,204),Color.FromRgb(57,207,232),30),null,
                Geometry.Parse("M0 26L13 1H20L7 26Z M17 12L21 5L32 26H24L21 20H12Z"));
            dc.Pop();
        }
        using(var output=new BinaryWriter(File.Create(args[1]))){
            int[] sizes={16,32,48,64,128,256};
            output.Write((short)0);output.Write((short)1);output.Write((short)sizes.Length);
            int offset=6+sizes.Length*16;
            foreach(int size in sizes){
                var image=new RenderTargetBitmap(size,size,96*size/256.0,96*size/256.0,PixelFormats.Pbgra32);
                image.Render(mark);
                using(var png=new MemoryStream()){
                    Encode(image,png);
                    output.Write((byte)size);output.Write((byte)size);output.Write((short)0);
                    output.Write((short)1);output.Write((short)32);output.Write((int)png.Length);output.Write(offset);
                    long pos=output.BaseStream.Position;
                    output.BaseStream.Position=offset;output.Write(png.ToArray());
                    offset+=(int)png.Length;output.BaseStream.Position=pos;
                }
            }
        }
    }
}
