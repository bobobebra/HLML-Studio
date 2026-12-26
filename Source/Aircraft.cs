using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.IO.Compression;
using System.Globalization;
using System.Numerics;
using System.Drawing;
using System.Linq;
namespace HLML {
  public struct Corner {
    public Vector3 Pos,Normal;
    public uint Color;
    public byte Material;
    public float Rough;
  }
  public sealed partial class Aircraft {
    public static readonly string[] Slots={"A320","ATR 72","Fighter jet","777","A380","Concorde","737-200","SAAB 340","727-200","DC-10","707-320B","Business jet","MD-11","MD-11F","A300-600R","Il-76","737 MAX 8","Mi-17","EC135","747-200","Super Puma","787-9","A319","A350-900"};
    public static readonly string[] Modes={"Replace exterior","Attach to original","Reshape original"};
    public int Slot, Mode, Scale=100, Span=100, Height=100, Sweep, Rise, X,Y,Z;
    public bool Fit=true;
    public string Name="Custom aircraft", Obj="", Mtl="";
    public uint Accent=0xff1a68ff;
    public readonly List<Corner> Corners=new List<Corner>();
    public readonly List<int> Tri=new List<int>();
    public Vector3 Min,Max;
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    public static uint Pack(int r,int g,int b){return 0xff000000u|(uint)r|((uint)g<<8)|((uint)b<<16);}
    public static Color RGB(uint c){return Color.FromArgb((int)c&255,(int)(c>>8)&255,(int)(c>>16)&255);}
    public uint Tint(Corner c){return c.Material==1?Accent:c.Color;}
    static float F(string s){
      float f=float.Parse(s,NumberStyles.Float,Inv);
      if(float.IsNaN(f)||float.IsInfinity(f)||Math.Abs(f)>100000)throw new FormatException("Invalid mesh number.");
      return f;
    }
    static int Channel(string s){return Math.Max(0,Math.Min(255,(int)Math.Round(F(s)*255)));}
    static int Index(string s,int n){
      int a=int.Parse(s,Inv);a=a<0?n+a:a-1;
      if(a<0||a>=n)throw new FormatException("Face references a missing vertex or normal.");
      return a;
    }
    static IEnumerable<string[]> Lines(string s){
      using(var r=new StringReader(s)){
        string line;
        while((line=r.ReadLine())!=null){
          if(line.Length>65536)throw new FormatException("Overlong OBJ line. Triangulate before exporting.");
          int k=line.IndexOf('#');if(k>=0)line=line.Substring(0,k);
          var a=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
          if(a.Length>0)yield return a;
        }
      }
    }
    // Only carry the geometry and diffuse colour records. Drop exporter paths, comments and texture references.
    static string Clean(string text,bool palette){
      var s=new StringBuilder();
      foreach(var p in Lines(text)){
        if(palette?(p[0]=="newmtl"||p[0]=="Kd"||p[0]=="map_Kd"):(p[0]=="v"||p[0]=="vn"||p[0]=="vt"||p[0]=="f"||p[0]=="usemtl"))
          s.AppendLine(string.Join(" ",p));
      }
      return s.ToString();
    }
    public void Parse(){
      Corners.Clear();Tri.Clear();
      Min=new Vector3(float.MaxValue);Max=new Vector3(float.MinValue);
      if(Obj.Length==0&&Mode==2)return;
      var palette=new Dictionary<string,uint>(StringComparer.OrdinalIgnoreCase);
      var materials=new Dictionary<string,Surface>(StringComparer.OrdinalIgnoreCase);
      var uv=new List<Vector2>();var patches=new List<Patch>();
      string key=""; foreach(var a in Lines(Mtl)){
        if(a[0]=="newmtl"&&a.Length>=2)key=string.Join(" ",a.Skip(1));
        if(a[0]=="map_Kd"&&a.Length==2){
          int id;if(int.TryParse(a[1],out id)&&id>=0&&id<maps.Count)materials[key]=maps[id];
        }
        if(a[0]=="Kd"&&a.Length>=4)palette[key]=Pack(Channel(a[1]),Channel(a[2]),Channel(a[3]));
      }
      var points=new List<Vector3>();var normals=new List<Vector3>();var colors=new List<uint>();
      string mat="";var map=new Dictionary<Tuple<int,int,uint,byte>,int>();
      int faces=0;
      foreach(var a in Lines(Obj)){
        if(a[0]=="v"||a[0]=="vn"){
          if(points.Count+normals.Count>=350000)throw new FormatException("Simplify this model to fewer than 350,000 positions and normals.");
          if(a.Length<4)throw new FormatException("Expected three coordinates.");
          var pt=new Vector3(F(a[1]),F(a[2]),F(a[3]));
          if(a[0]=="vn"){normals.Add(pt.LengthSquared()>1e-14f?Vector3.Normalize(pt):Vector3.Zero);continue;}
          points.Add(pt);colors.Add(a.Length==7?Pack(Channel(a[4]),Channel(a[5]),Channel(a[6])):0);continue;
        }
        if(a[0]=="usemtl"&&a.Length>1){mat=string.Join(" ",a.Skip(1));continue;}
        if(a[0]=="vt"){
          if(a.Length<3||uv.Count>=350000)throw new FormatException("Invalid UV coordinates or too many UVs.");
          uv.Add(new Vector2(F(a[1]),F(a[2])));continue;
        }
        if(a[0]!="f")continue;
        if(a.Length<4||a.Length>257)throw new FormatException("Use triangulated or convex faces of up to 256 corners.");
        uint tint;if(!palette.TryGetValue(mat,out tint))tint=Pack(211,219,228);
        string tag=mat.ToLowerInvariant();
        byte type=(byte)(tag=="accent"?1:tag.StartsWith("metal")?2:tag.StartsWith("glass")?3:tag.StartsWith("rubber")?4:0);
        Surface image;
        if(!materials.TryGetValue(mat,out image))image=null;
        if(custom!=null)image=custom;
        int[] v=new int[a.Length-1],n=new int[v.Length],tex=new int[v.Length];
        for(int j=0;j<v.Length;j++){
          var f=a[j+1].Split('/');
          tex[j]=f.Length>1&&f[1]!=""?Index(f[1],uv.Count):-1;
          v[j]=Index(f[0],points.Count);n[j]=f.Length>2&&f[2]!=""?Index(f[2],normals.Count):-1;
        }
        for(int j=1;j<v.Length-1;j++){
          if(++faces>100000)throw new FormatException("Maximum 100,000 triangles.");
          var face=Vector3.Cross(points[v[j]]-points[v[0]],points[v[j+1]]-points[v[0]]);
          if(face.LengthSquared()<1e-16f)continue;
          face=Vector3.Normalize(face);
          if(image!=null){
            var patch=new Patch{Image=image,Start=Tri.Count,Auto=tex[0]<0||tex[j]<0||tex[j+1]<0};
            if(!patch.Auto){patch.A=uv[tex[0]];patch.B=uv[tex[j]];patch.C=uv[tex[j+1]];}
            patches.Add(patch);
          }
          for(int k=0;k<3;k++){
            int t=k==0?0:j+k-1,pi=v[t],ni=n[t];
            uint color=colors[pi]!=0?colors[pi]:tint;
            if(ni>=0&&normals[ni]==Vector3.Zero)ni=-1;
            var pair=Tuple.Create(pi,ni<0?-faces:ni,color,type);
            int ci;
            if(!map.TryGetValue(pair,out ci)){
              ci=Corners.Count;map.Add(pair,ci);
              var p=points[pi];
              Min=Vector3.Min(Min,p);Max=Vector3.Max(Max,p);
              Corners.Add(new Corner{Pos=p,Normal=ni<0?face:normals[ni],Color=color,Material=type,
                 Rough=type==2?.235f:type==3?.115f:type==4?.84f:.305f});
            }
            Tri.Add(ci);
          }
        }
      }
      Bake(patches);
      if(Tri.Count==0)throw new InvalidDataException("No usable faces in OBJ.");
    }
    public void Validate(){
      if(Name.Trim().Length<1||Name.Length>48||Name.Any(char.IsControl))throw new FormatException("Use a name of 1 to 48 characters.");
      if(Slot<0||Slot>=Slots.Length||Mode<0||Mode>2||Scale<10||Scale>300||Span<50||Span>175||Height<50||Height>175||Math.Abs(Sweep)>100||Math.Abs(Rise)>100||
        Math.Abs(X)>1000||Math.Abs(Y)>1000||Math.Abs(Z)>1000)throw new FormatException("An airframe setting is outside its permitted range.");
      if(Mode!=2&&Tri.Count==0)throw new FormatException("Import an OBJ or choose Reshape original.");
      if(Mode!=2 && Fit && Max.Z-Min.Z<.0001f)throw new FormatException("Auto fit requires depth on the Z axis. For flat attachments turn Auto fit off.");
    }
    // Y up, nose along +Z. Apply the inverse transpose to normals.
    public Vector3 Warp(Vector3 p,ref Vector3 normal,float halfSpan){
      float r=Math.Max(.01f,halfSpan),u=Math.Min(1,Math.Abs(p.X)/r);
      float bend=r*u*u*.01f, deriv=2*u*Math.Sign(p.X)*.01f;
      float w=Span*.01f,h=Height*.01f;
      float ny=normal.Y/h;
      normal=Vector3.Normalize(new Vector3((normal.X-deriv*(Rise*ny-Sweep*normal.Z))/w,ny,normal.Z));
      return new Vector3(p.X*w,p.Y*h+Rise*bend,p.Z-Sweep*bend);
    }
    public Vector3 Offset { get{return new Vector3(X,Y,Z)*.1f;} }
    public Vector3 Point(Corner c,float length,float midZ,ref Vector3 normal){
      Vector3 center=Fit?(Max+Min)*.5f:Vector3.Zero;
      center.Y=0;
      float k=.01f*Scale*(Fit?length/(Max.Z-Min.Z):1f);
      var p=(c.Pos-center)*k;
      return Warp(p,ref normal,(Max.X-Min.X)*.5f*k)+Offset+new Vector3(0,0,Fit?midZ:0);
    }
    static string ReadPart(ZipArchive z,string name,int max){
      var e=z.GetEntry(name);if(e==null)return "";
      if(e.Length>max)throw new InvalidDataException("Oversized aircraft file.");
      using(var st=e.Open())using(var b=new MemoryStream()){
        var buf=new byte[32768]; int n;
        while((n=st.Read(buf,0,buf.Length))>0){if(b.Length+n>max)throw new InvalidDataException("Aircraft entry too large."); b.Write(buf,0,n);}
        return new UTF8Encoding(false,true).GetString(b.ToArray()).TrimStart('\uFEFF');
      }
    }
    public static Aircraft Load(string path){
      var a=new Aircraft();
      if(new FileInfo(path).Length>24000000)throw new InvalidDataException("File limit is 24 MB.");
      if(Path.GetExtension(path).Equals(".obj",StringComparison.OrdinalIgnoreCase)){
        a.Name=Path.GetFileNameWithoutExtension(path);
        if(a.Name.Length>48)a.Name=a.Name.Substring(0,48);
        a.Obj=File.ReadAllText(path);
        a.Materials(path);
      }else{
        using(var z=ZipFile.OpenRead(path)){
          if(z.Entries.Count>12)throw new FormatException("Expected an HLML aircraft package.");
          var pairs=ReadPart(z,"Aircraft.ini",4096).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
            .Select(t=>t.Split(new[]{'='},2)).ToDictionary(t=>t[0],t=>t[1]);
          if(pairs["Format"]=="2")a.ReadTextures(z);
          else if(pairs["Format"]!="1")throw new FormatException("Unknown aircraft format.");
          a.Name=pairs["Name"];a.Accent=uint.Parse(pairs["Accent"],NumberStyles.HexNumber,Inv)|0xff000000;
          a.Fit=bool.Parse(pairs["Fit"]);
          foreach(var f in typeof(Aircraft).GetFields())if(!f.IsStatic&&f.FieldType==typeof(int))f.SetValue(a,int.Parse(pairs[f.Name],Inv));
          a.Obj=ReadPart(z,"Model.obj",20000000);a.Mtl=ReadPart(z,"Model.mtl",1000000);
        }
      }
      a.Obj=Clean(a.Obj,false);a.Mtl=Clean(a.Mtl,true);
      a.Parse();if(!path.EndsWith(".obj",StringComparison.OrdinalIgnoreCase))a.Validate();return a;
    }
    public byte[] Bytes(){
      Validate();
      string text="Format="+(custom!=null||maps.Count>0?"2":"1")+"\nName="+Name.Trim()+"\nAccent="+Accent.ToString("X8")+"\nFit="+Fit+"\n";
      foreach(var f in typeof(Aircraft).GetFields())if(!f.IsStatic&&f.FieldType==typeof(int))text+=f.Name+"="+((int)f.GetValue(this)).ToString(Inv)+"\n";
      using(var b=new MemoryStream()){
        using(var z=new ZipArchive(b,ZipArchiveMode.Create,true)){
          Add(z,"Aircraft.ini",text,4096);Add(z,"Model.obj",Obj,20000000);Add(z,"Model.mtl",Mtl,1000000);WriteTextures(z);
        }
        if(b.Length>24000000)throw new FormatException("Aircraft package exceeds 24 MB. Reduce texture or mesh size.");
        return b.ToArray();
      }
    }
    static void Add(ZipArchive z,string name,string text,int limit){
      if(text.Length==0)return;
      byte[] content=Encoding.UTF8.GetBytes(text); if(content.Length>limit)throw new InvalidDataException(name+" is too big.");
      using(var s=z.CreateEntry(name).Open())s.Write(content,0,content.Length);
    }
    public void Save(string path){
      if(!path.EndsWith(".hlplane",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use .hlplane");
      var data=Bytes();Portable.Atomic(path,delegate(string tmp){File.WriteAllBytes(tmp,data);});
    }
  }
}
