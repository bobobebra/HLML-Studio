using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using System.Text;
namespace HLML {
  public sealed partial class Aircraft {
    sealed class Surface {
      public byte[] Data;
      public int W,H;
      public int[] Pixels;
      public Surface(Stream input){
        using(var src=Image.FromStream(input,false,true)){
          if(src.Width>8192||src.Height>8192||(long)src.Width*src.Height>33554432)throw new FormatException("Texture exceeds 32 megapixels.");
          double scale=Math.Min(1,1024.0/Math.Max(src.Width,src.Height));
          W=Math.Max(1,(int)Math.Round(src.Width*scale));H=Math.Max(1,(int)Math.Round(src.Height*scale));
          using(var b=new Bitmap(W,H,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(b)){
              g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
              g.DrawImage(src,new Rectangle(0,0,W,H),0,0,src.Width,src.Height,GraphicsUnit.Pixel);
            }
            using(var data=new MemoryStream()){b.Save(data,ImageFormat.Png);Data=data.ToArray();}
            Pixels=new int[W*H];
            var bits=b.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            System.Runtime.InteropServices.Marshal.Copy(bits.Scan0,Pixels,0,Pixels.Length);
            b.UnlockBits(bits);
          }
        }
      }
      static float Wrap(float v){return v>=-.00001f&&v<=1.00001f?Math.Min(1,Math.Max(0,v)):v-(float)Math.Floor(v);}
      public uint Sample(Vector2 uv,uint under){
        int x=(int)(Wrap(uv.X)*(W-1)+.5f),y=(int)((1-Wrap(uv.Y))*(H-1)+.5f);
        var c=Color.FromArgb(Pixels[y*W+x]);var bg=RGB(under);int a=c.A;
        return Pack((c.R*a+bg.R*(255-a))/255,(c.G*a+bg.G*(255-a))/255,(c.B*a+bg.B*(255-a))/255);
      }
    }
    readonly List<Surface> maps=new List<Surface>();
    Surface custom;
    public string TextureInfo {get;private set;}
    int missing;
    static string RelativeFile(string parent,string name){
      name=name.Trim().Trim('"').Replace('/','\\');
      if(name==""||Path.IsPathRooted(name)||name.Contains(":"))return null;
      var dir=Path.GetFullPath(parent);
      foreach(var piece in name.Split('\\')){
        if(piece=="."||piece=="")continue;
        if(piece.TrimEnd()==".."||piece.EndsWith(".")||piece.EndsWith(" "))return null;
        dir=Path.Combine(dir,piece);
        if(!File.Exists(dir)&&!Directory.Exists(dir))return null;
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return null;
      }
      return File.Exists(dir)?dir:null;
    }
    static Surface FromImage(string file){
      if(!new[]{".png",".jpg",".jpeg",".bmp"}.Contains(Path.GetExtension(file).ToLowerInvariant()))throw new FormatException("Use PNG, JPEG or BMP.");
      using(var stream=File.OpenRead(file)){
        if(stream.Length>32000000)throw new FormatException("Image file exceeds 32 MB.");
        return new Surface(stream);
      }
    }
    void Materials(string path){
      var folder=Path.GetDirectoryName(Path.GetFullPath(path));
      var libs=Lines(Obj).Where(a=>a[0]=="mtllib").Select(a=>string.Join(" ",a.Skip(1))).Distinct().Take(8).ToList();
      if(libs.Count==0)libs.Add(Path.GetFileNameWithoutExtension(path)+".mtl");
      var used=new HashSet<string>(Lines(Obj).Where(a=>a[0]=="usemtl").Select(a=>string.Join(" ",a.Skip(1))),StringComparer.OrdinalIgnoreCase);
      var known=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
      var result=new StringBuilder();
      foreach(var lib in libs){
        string file=RelativeFile(folder,lib);
        if(file==null||!file.EndsWith(".mtl",StringComparison.OrdinalIgnoreCase)){if(Lines(Obj).Any(a=>a[0]=="mtllib"))missing++;continue;}
        if(new FileInfo(file).Length>1000000)throw new FormatException("MTL exceeds 1 MB.");
        bool include=false;
        foreach(var p in Lines(File.ReadAllText(file))){
          if(p[0]=="newmtl")include=used.Contains(string.Join(" ",p.Skip(1)));
          if(!include)continue;
          if(p[0]=="newmtl"||p[0]=="Kd")result.AppendLine(string.Join(" ",p));
          if(p[0]!="map_Kd")continue;
          string image=RelativeFile(Path.GetDirectoryName(file),string.Join(" ",p.Skip(1)));
          if(image==null){missing++;continue;}
          int index;
          if(!known.TryGetValue(image,out index)){
            if(maps.Count>=8)throw new FormatException("Use at most eight diffuse images.");
            try{var surface=FromImage(image);index=maps.Count;maps.Add(surface);known.Add(image,index);}
            catch(FormatException){missing++;continue;}
            catch(ArgumentException){missing++;continue;}
          }
          result.AppendLine("map_Kd "+index);
        }
      }
      Mtl=result.ToString();
    }
    void ReadTextures(ZipArchive z){
      foreach(var e in z.Entries){
        if(!e.FullName.StartsWith("Textures/",StringComparison.Ordinal))continue;
        if(e.Length>5000000)throw new FormatException("Texture is too large.");
        bool overlay=e.FullName=="Textures/Custom.png";
        if(!overlay&&(maps.Count>=8||e.FullName!="Textures/"+maps.Count+".png"))throw new FormatException("Invalid texture entry.");
        using(var stream=e.Open())using(var bytes=new MemoryStream()){
          var buffer=new byte[32768];int n;
          while((n=stream.Read(buffer,0,buffer.Length))>0){if(bytes.Length+n>5000000)throw new FormatException("Texture exceeds limit.");bytes.Write(buffer,0,n);}
          bytes.Position=0;var surface=new Surface(bytes);if(overlay)custom=surface;else maps.Add(surface);
        }
      }
    }
    void WriteTextures(ZipArchive z){
      for(int i=0;i<maps.Count+(custom==null?0:1);i++){
        var img=i==maps.Count?custom:maps[i];
        using(var f=z.CreateEntry("Textures/"+(i==maps.Count?"Custom":i.ToString())+".png",CompressionLevel.NoCompression).Open())
          f.Write(img.Data,0,img.Data.Length);
      }
    }
    public void Texture(string file){
      var before=custom;
      try{custom=file==null?null:FromImage(file);Parse();}
      catch{custom=before;Parse();throw;}
    }
    struct Patch {public int Start;public Surface Image;public Vector2 A,B,C;public bool Auto;}
    Vector2 Project(Vector3 p){
      var size=Max-Min;var q=p-Min;
      float u=size.Z>.0001f?q.Z/size.Z:q.X/Math.Max(size.X,.0001f);
      float v=size.Y>.0001f?q.Y/size.Y:q.X/Math.Max(size.X,.0001f);
      return new Vector2(u,v);
    }
    void Bake(List<Patch> patches){
      TextureInfo=missing>0?missing+" missing or unsupported material files. Check paths or use Apply texture.":"";
      if(patches.Count==0)return;
      var original=Corners.ToArray();var indices=Tri.ToArray();Tri.Clear();Corners.Clear();
      int parts=Math.Min(160,(int)Math.Sqrt(1+(100000-indices.Length/3)/patches.Count));
      var remap=new Dictionary<int,int>();int at=0,automatic=0;
      for(int f=0;f<indices.Length;f+=3){
        if(at>=patches.Count||patches[at].Start!=f){
          for(int k=0;k<3;k++){
            int old=indices[f+k],now;
            if(!remap.TryGetValue(old,out now)){now=Corners.Count;Corners.Add(original[old]);remap[old]=now;}
            Tri.Add(now);
          }
          continue;
        }
        var patch=patches[at++];
        var a=original[indices[f]];var b=original[indices[f+1]];var c=original[indices[f+2]];
        if(patch.Auto){automatic++;patch.A=Project(a.Pos);patch.B=Project(b.Pos);patch.C=Project(c.Pos);}
        for(int i=0;i<=parts;i++){
          int row=Corners.Count;
          for(int j=0;j<=parts-i;j++){
            float u=(float)i/parts,v=(float)j/parts,w=1-u-v;
            var corner=a;corner.Pos=a.Pos*w+b.Pos*u+c.Pos*v;
            var normal=a.Normal*w+b.Normal*u+c.Normal*v;
            corner.Normal=normal.LengthSquared()>1e-10f?Vector3.Normalize(normal):a.Normal;
            if(corner.Material==1)corner.Material=0;
            corner.Color=patch.Image.Sample(patch.A*w+patch.B*u+patch.C*v,Tint(a));
            Corners.Add(corner);
            if(j==parts-i)continue;
            int first=row+j,next=first+parts-i+1;
            Tri.Add(first);Tri.Add(next);Tri.Add(first+1);
            if(j<parts-i-1){Tri.Add(first+1);Tri.Add(next);Tri.Add(next+1);}
          }
        }
      }
      TextureInfo=(custom!=null?"Custom texture":maps.Count+" diffuse map(s)")+"   /   "+(automatic>0?"Side projection on faces without UVs":"OBJ UVs")+"   /   Baked vertex colors"+(missing>0?"   /   Missing maps: "+missing:"");
    }
  }
}
