using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Numerics;

namespace HLML {
  // Orthographic software preview. A larger Z is closer to the camera.
  public static class Renderer {
    struct Projected { public Vector3 Pos,Norm; public uint Tint; public byte Finish; }
    static int Channel(float f){return (int)Math.Min(255,Math.Max(0,f));}
    public static Bitmap Render(Aircraft a,int width,int height,int view){
      int w=width*2,h=height*2;
      Bitmap canvas=new Bitmap(w,h,PixelFormat.Format32bppArgb);
      using(var g=Graphics.FromImage(canvas)){
        using(var fill=new LinearGradientBrush(new Rectangle(0,0,w,h),Color.FromArgb(32,55,72),Color.FromArgb(12,24,36),90f))g.FillRectangle(fill,0,0,w,h);
        using(var grid=new Pen(Color.FromArgb(22,145,189,208))) {
          for(int x=w/2%60;x<w;x+=60)g.DrawLine(grid,x,0,x,h);
          for(int y=h/2%60;y<h;y+=60)g.DrawLine(grid,0,y,w,y);
        }
      }
      if(a.Mode==2||a.Corners.Count==0){
        using(var g=Graphics.FromImage(canvas))using(var font=new Font("Segoe UI",22,FontStyle.Bold))
          g.DrawString("Original mesh available in game",font,Brushes.White,new PointF(w/2,h/2),new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center});
        return canvas;
      }
      var buf=new int[w*h];var depth=new float[w*h];for(int i=0;i<depth.Length;i++)depth[i]=float.NegativeInfinity;
      var rot=Matrix4x4.CreateRotationY(view==0?-.92f:view==1?-1.5707963f:0)*Matrix4x4.CreateRotationX(view==0?.48f:view==1?.04f:1.5707963f);
      var points=new Projected[a.Corners.Count];var lo=new Vector3(float.MaxValue);var hi=new Vector3(float.MinValue);
      for(int i=0;i<points.Length;i++){
        var c=a.Corners[i];var n=c.Normal;
        var pos=Vector3.Transform(a.Point(c,37.76f,-2.12f,ref n),rot);pos.Y=-pos.Y;
        points[i]=new Projected{Pos=pos,Norm=Vector3.TransformNormal(n,rot),Tint=a.Tint(c),Finish=c.Material};
        lo=Vector3.Min(lo,pos);hi=Vector3.Max(hi,pos);
      }
      float scale=Math.Min(w*.9f/Math.Max(.0001f,hi.X-lo.X),h*.85f/Math.Max(.0001f,hi.Y-lo.Y));
      for(int i=0;i<points.Length;i++)points[i].Pos=(points[i].Pos-(lo+hi)*.5f)*scale+new Vector3(w*.5f,h*.5f,0);
      var sun=Vector3.Normalize(new Vector3(-.44f,.83f,.32f));
      var halfway=Vector3.Normalize(sun+Vector3.UnitZ);
      for(int i=0;i<a.Tri.Count;i+=3){
        Projected A=points[a.Tri[i]],B=points[a.Tri[i+1]],C=points[a.Tri[i+2]];
        Vector3 p=A.Pos,u=B.Pos-p,v=C.Pos-p;
        float det=u.X*v.Y-u.Y*v.X;
        if(Math.Abs(det)<.00001f)continue;
        int top=Math.Max(0,(int)Math.Min(p.Y,Math.Min(B.Pos.Y,C.Pos.Y)));
        int bottom=Math.Min(h-1,(int)Math.Max(p.Y,Math.Max(B.Pos.Y,C.Pos.Y)));
        int left=Math.Max(0,(int)Math.Min(p.X,Math.Min(B.Pos.X,C.Pos.X)));
        int right=Math.Min(w-1,(int)Math.Max(p.X,Math.Max(B.Pos.X,C.Pos.X)));
        for(int y=top;y<=bottom;y++)for(int x=left;x<=right;x++){
          float dx=x+.5f-p.X,dy=y+.5f-p.Y;
          float b=(dx*v.Y-dy*v.X)/det,c=(dy*u.X-dx*u.Y)/det,t=1-b-c;
          if(b<0||c<0||t<0)continue;
          int j=x+y*w;float z=p.Z+b*u.Z+c*v.Z;if(z<=depth[j])continue;
          depth[j]=z; Vector3 n=Vector3.Normalize(t*A.Norm+b*B.Norm+c*C.Norm);
          if(n.Z<0)n=-n;
          float lum=.52f+.50f*Math.Max(0,Vector3.Dot(sun,n))+.13f*n.Y;
          float spec=(float)Math.Pow(Math.Max(0,Vector3.Dot(n,halfway)),44)*(A.Finish==2?112:40);
          float rim=(float)Math.Pow(1-Math.Min(1,n.Z),4)*(A.Finish==3?89:23);
          uint col=Aircraft.Pack((int)((A.Tint&255)*t+(B.Tint&255)*b+(C.Tint&255)*c+.5f),
            (int)(((A.Tint>>8)&255)*t+((B.Tint>>8)&255)*b+((C.Tint>>8)&255)*c+.5f),
            (int)(((A.Tint>>16)&255)*t+((B.Tint>>16)&255)*b+((C.Tint>>16)&255)*c+.5f));
          int red=Channel((col&255)*lum+spec+rim*.65f),green=Channel(((col>>8)&255)*lum+spec+rim*.83f),blue=Channel(((col>>16)&255)*(lum+.045f)+spec+rim);
          buf[j]=unchecked((int)0xff000000)|(red<<16)|(green<<8)|blue;
        }
      }
      var rect=canvas.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
      int[] pixels=new int[w*h];Marshal.Copy(rect.Scan0,pixels,0,pixels.Length);
      for(int i=0;i<buf.Length;i++)if(buf[i]!=0)pixels[i]=buf[i];
      Marshal.Copy(pixels,0,rect.Scan0,pixels.Length);canvas.UnlockBits(rect);
      return canvas;
    }
  }
}
