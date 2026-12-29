using System;
using System.Windows;
using System.Windows.Media;
using System.Globalization;

namespace Car401
{
    // Schematic preview only. Positive direction is towards the vehicle nose.
    internal sealed class Diagram : FrameworkElement
    {
        private char current;
        private static SolidColorBrush Ink(string s) {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b;
        }
        private static readonly Brush White = Ink("#DFF5F2"), Aqua = Ink("#61E9CB"),
          Orange = Ink("#FFC48A"), Muted = Ink("#89B2BB"), Axle=Ink("#416471"), Shell=Ink("#275465"),
          Frame=Ink("#81B6C0"), Dark=Ink("#0A2633"), Tread=Ink("#638B98"), Bed=Ink("#163F4F");
        public char Command { get {return current;} set {if (value!=current) {current=value;InvalidateVisual();}} }
        private static void Line(DrawingContext dc,Brush b,double t,double ax,double ay,double bx,double by) {
            var pen=new Pen(b,t){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            dc.DrawLine(pen,new Point(ax,ay),new Point(bx,by));
        }
        private static void Text(DrawingContext dc,string s,double x,double y,Brush color,double size) {
            var t=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Consolas"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),
                size,color,1.0);
            dc.DrawText(t,new Point(x-t.Width/2,y-t.Height/2));
        }
        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc);
            dc.PushTransform(new TranslateTransform(127,116));
            for (int x=-7;x<=7;x++) for(int y=-6;y<=6;y++)
                dc.DrawEllipse(Axle,null,new Point(x*16,y*16),.73,.73);
            dc.DrawRoundedRectangle(Dark,new Pen(Axle,1.5),new Rect(-50,-81,100,162),23,23);
            for(int i=0;i<4;++i){
                int side=i%2==0?-1:1, row=i<2?-1:1;
                dc.DrawRoundedRectangle(Axle,null,new Rect(side*53-20,row*51-7,40,14),4,4);
            }
            dc.DrawRoundedRectangle(Shell,new Pen(Frame,1.2),new Rect(-43,-75,86,150),18,18);
            dc.DrawRoundedRectangle(Bed,new Pen(Axle,1),new Rect(-35,-42,70,89),10,10);
            for(int s=-1;s<=1;s+=2){
                dc.DrawRoundedRectangle(White,null,new Rect(s*22-8,-69,16,4),2,2);
                dc.DrawRoundedRectangle(Orange,null,new Rect(s*22-7,64,14,3),1,1);
                for(int j=-1;j<=1;j+=2)dc.DrawEllipse(Muted,null,new Point(s*32,j*52),2,2);
            }
            Text(dc,"401",0,1,White,21);
            for(int j=0;j<3;j++) Line(dc,Axle,2,-14,22+j*5,14,22+j*5);
            Line(dc,Aqua,3,-9,-19,0,-28); Line(dc,Aqua,3,0,-28,9,-19);
            Line(dc,Muted,1.6,-6,-93,0,-99);Line(dc,Muted,1.6,0,-99,6,-93);
            int mask=DriveCore.Mask(Command);
            for(int i=0;i<4;i++){
                int side=i%2==0?-1:1, row=i<2?-1:1, x=side*71, y=row*51;
                int pair=(mask>>(i*2))&3,sign=pair==1?-1:pair==2?1:0;
                Brush col=pair==1?Aqua:pair==2?Orange:Tread;
                dc.DrawRoundedRectangle(Dark,new Pen(col,1.5),new Rect(x-15,y-29,30,58),8,8);
                for(int k=-2;k<=2;k++){
                    int sl=side*row*5;
                    Line(dc,col,4.7,x-9,y+k*9-sl,x+9,y+k*9+sl);
                }
                Text(dc,((char)('A'+i)).ToString(),x,y+row*41,White,13);
                int arrow=side*103;
                if(sign==0){Line(dc,Muted,2,arrow-4,y,arrow+4,y);}
                else{
                    Line(dc,col,2.9,arrow,y-sign*15,arrow,y+sign*15);
                    for(int j=-1;j<=1;j+=2)Line(dc,col,2.9,arrow,y+sign*15,arrow+7*j,y+sign*7);
                }
            }
            dc.Pop();
        }
    }
}
