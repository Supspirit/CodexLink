using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CodexLink;
internal partial class Dashboard
{
    // Isometric patch cable. The plug indicates the local listener only.
    FrameworkElement Connector(bool? attached)
    {
        var scene=new DrawingGroup();
        using(var dc=scene.Open()){
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,158,104));
            dc.PushClip(new RectangleGeometry(new Rect(0,0,158,104)));
            for(int y=4;y<104;y+=8)
                for(int x=3;x<158;x+=8)
                    dc.DrawEllipse(Edge,null,new Point(x,y),.85,.85);
            Brush outline=BrushOf(dark?"#0D0D0D":"#262522"), ivory=BrushOf("#FBF9F0"), mid=BrushOf("#D9D6CB"),
                dim=BrushOf("#ACABA5"), orange=BrushOf("#FF6424"), light=BrushOf("#FF8B48"), deep=BrushOf("#CE3D08");
            var pen=new Pen(outline,1.35){LineJoin=PenLineJoin.Round};
            Point P(double x,double y,double z)=>new Point(79+x+y,53+(y-x)*.5-z);
            void Face(Brush fill, params Point[] pts){
                var geo=new StreamGeometry();
                using(var c=geo.Open()){
                    c.BeginFigure(pts[0],true,true);
                    c.PolyLineTo(pts.Skip(1).ToArray(),true,false);
                }
                dc.DrawGeometry(fill,pen,geo);
            }
            void Block(double x,double end,double w,double bottom,double top,Brush front,Brush side,Brush upper){
                Face(side,P(x,w,bottom),P(end,w,bottom),P(end,w,top),P(x,w,top));
                Face(front,P(x,-w,bottom),P(x,w,bottom),P(x,w,top),P(x,-w,top));
                Face(upper,P(x,-w,top),P(end,-w,top),P(end,w,top),P(x,w,top));
            }
            void Cord(string path,Brush body,Brush shine){
                var curve=Geometry.Parse(path);
                dc.DrawGeometry(null,new Pen(outline,11),curve);
                dc.DrawGeometry(null,new Pen(body,8.5),curve);
                dc.PushTransform(new TranslateTransform(0,-2));
                dc.DrawGeometry(null,new Pen(shine,2),curve);
                dc.Pop();
            }
            bool linked=attached==true;
            Cord("M 110,38 L 140,23 Q 150,18 165,25",dim,ivory);
            
            double gap=linked?0:9;
            dc.PushTransform(new TranslateTransform(gap,-gap*.5));
            Block(36,44,8,-6,6,dim,dim,ivory);
            Block(30,38,10,-8,8,mid,dim,ivory);
            Block(4,32,18,-14,14,mid,dim,ivory);
            Block(2,7,18,-14,14,mid,dim,ivory);
            Block(1,2,13,-10,9,outline,outline,outline);
            for(int i=0;i<3;i++)dc.DrawLine(pen,P(14+i*4,9,14),P(14+i*4,-9,14));
            dc.DrawLine(new Pen(linked?BrushOf("#32754A"):outline,3),P(12,18,6),P(20,18,6));
            dc.Pop();
            double o=linked?0:-23;
            Cord("M -8,85 Q 4,77 20,79 Q 29,80 38,74 L 53,66",orange,light);
            Block(o-36,o-12,9,-7,7,orange,deep,light);
            for(int i=0;i<3;i++)Block(o-33+i*5,o-30+i*5,10,-8,8,orange,deep,light);
            if(!linked){
                Block(o-6,o+11,10,-6,6,mid,dim,ivory);
                for(int i=-6;i<=6;i+=3)dc.DrawLine(new Pen(deep,1.45),P(o+3,i,6),P(o+9,i,6));
            }
            Block(o-18,o+1,13,-10,10,orange,deep,light);
            Block(o-14,o-4,12,-10,10,orange,deep,orange);
            Block(o-14,o,5,10,13,orange,deep,light);
            if(!linked){
                var ray=new Pen(Accent,2.2);
                dc.DrawLine(ray,new Point(61,34),new Point(56,27));
                dc.DrawLine(ray,new Point(68,30),new Point(68,20));
                dc.DrawLine(ray,new Point(75,30),new Point(80,22));
            }
            dc.Pop();
        }
        scene.Freeze();
        return new Image{Source=new DrawingImage(scene),Width=150,Height=100,Stretch=Stretch.Uniform,
            ToolTip=attached==null?"正在等待本机检查":attached==true?"本地代理端口可连接":"本地代理端口需要核对"};
    }
}