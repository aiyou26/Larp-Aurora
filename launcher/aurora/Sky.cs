// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// A fixed seed keeps the high-latitude landscape identical at every launch.
// All dimensions are in design coordinates. Render twice as large for high DPI.
internal static class Sky {
    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double Sq(double v) { return v*v; }
    static double S(double v) { return Math.Sin(v); }
    static int Byte(double v) { return (int)Math.Max(0, Math.Min(255, v)); }
    static int Pack(double r, double g, double b) { return (Byte(r)<<16) | (Byte(g)<<8) | Byte(b); }
    static double Ridge(double x, int layer) {
        x += layer*139;
        double n=0;
        for(int j=1; j<256; j*=2)
            n+=(S(x*j*.036+layer)+.56*S(x*j*.071+1.2))*Math.Pow(j,-.79);
        return n;
    }
    public static BitmapSource Draw() {
        const int w=1920,h=744;
        int[] pixels=new int[w*h];
        Random dice=new Random(2026);
        for(int i=0;i<w;i++) {
            double x=i*.5;
            double f=Clamp((x-120)/500);
            f=f*f*(3-2*f);
            double rim=119+49*S(x*.0085-2.4)+18*S(x*.022+2.5)+5*S(x*.052)+2*S(x*.109);
            double peak=226-65*Math.Exp(-Sq((x-828)/54))-26*Math.Exp(-Sq((x-917)/42))+11*Ridge(x,1);
            double distance=229+15*Ridge(x,0);
            double near=264-41*Math.Exp(-Sq((x-477)/120))-48*Math.Exp(-Sq((x-960)/105))+9*Ridge(x,2);
            double glow=Math.Exp(-Sq((x-707)/171));
            for(int j=0;j<h;j++) {
                double y=j*.5;
                double sky=Clamp(y/240);
                double r=7+17*sky, g=16+38*sky, b=31+52*sky;
                double haze=glow*Math.Exp(-Sq((y-225)/54));
                r+=137*haze; g+=77*haze; b+=96*haze;
                // Folded luminous curtains, with a low violet layer behind the green.
                double u=x-(y-125)*.32;
                double curtain=72+59*S(u*.009+1.7)+29*S(u*.018+2.4)+8*S(u*.042);
                double rise=rim-y;
                double violet=Math.Exp(-Sq((y-curtain)/67))*(.6+.4*S(u*.010));
                r+=63*violet; g+=12*violet; b+=99*violet;
                double striation=.77+.09*S(u*.35)+.045*S(u*1.35)+.08*S(u*.7)+.04*S(u*.182);
                double fold=.7+.19*S(x*.034+1.5)+.13*S(x*.078)+.09*S(x*.144);
                double polar=Clamp((y+15)/100)*Math.Exp(-Sq((x-710)/264));
                double light=polar*striation*fold*(Math.Exp(-Sq(rise/(rise>0?74:13)))+0.62*Math.Exp(-Sq((rise-3)/8)));
                double halo=polar*Math.Exp(-Sq((rise+4)/48));
                r+=32*light+8*halo; g+=200*light+38*halo; b+=104*light+38*halo;
                if(y<196 && dice.NextDouble()<.00091) { double star=45+dice.NextDouble()*162;r+=star;g+=star;b+=star; }
                if(y>distance){r=60+33*haze;g=81+22*haze;b=126+16*haze;}
                if(y>peak){
                    double snow=Clamp((192-peak)/21)*Clamp(1-(y-peak)/15)*(.55+.45*S(x*.29+y*.34));
                    double shade=9*S((x-y)*.12);
                    r=26+shade+91*snow;g=48+shade+88*snow;b=77+shade+86*snow;
                }
                if(y>near){r=11;g=28;b=46;}
                if(y>265){
                    double ripple=S(y*4.4+S(x*.008+y)*2)*.4+.35*S(y*2+x*.018)+.3*S(y*6+x*.041);
                    double glint=glow*(.55+.4*ripple)*(1-Clamp((y-265)/88));
                    r=16+74*glint;g=38+99*glint;b=59+115*glint;
                }
                if(y>280-48*Math.Exp(-Sq((x-430)/160))-37*Math.Exp(-Sq((x-963)/92))+Ridge(x,3)*3) {
                    if(x<580+S(y*.1)*45 || x>810+S(y*.14)*30) {r=7;g=19;b=29;}
                }
                double fade=Clamp((y-272)/68);fade=fade*fade*(3-2*fade);
                double p=f*(1-.68*Clamp((70-y)/70));
                double d=(dice.NextDouble()-.5)*2.3*(1-fade);
                pixels[j*w+i]=Pack((9+(r-9)*p)*(1-fade)+11*fade+d,
                    (19+(g-19)*p)*(1-fade)+18*fade+d,(32+(b-32)*p)*(1-fade)+28*fade+d);
            }
        }
        BitmapSource image=BitmapSource.Create(w,h,192,192,PixelFormats.Bgr32,null,pixels,w*4);
        image.Freeze();
        return image;
    }
}
