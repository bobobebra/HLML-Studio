using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Numerics;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    static FieldInfo plane,skin,verts,indices,position,normal,material,paint,flags,weight;
    static Aircraft design;
    static MethodInfo BindMesh(Type g){
      online=Field(g,"netOn",typeof(bool));
      plane=Field(g,"plane",typeof(int));skin=Field(g,"sk",null);
      verts=Field(skin.FieldType,"v",null);indices=Field(skin.FieldType,"i",typeof(List<int>));
      Type vertex=verts.FieldType.GetGenericArguments()[0];
      if(!vertex.IsValueType||skin.FieldType.IsValueType)throw new InvalidDataException("Unknown skin layout");
      position=Field(vertex,"p",typeof(Vector3));normal=Field(vertex,"n",typeof(Vector3));
      material=Field(vertex,"t",typeof(Vector2));paint=Field(vertex,"c",typeof(uint));
      flags=Field(vertex,"q",typeof(ushort));weight=Field(vertex,"w",typeof(uint));
      Field(vertex,"cell",typeof(ushort));
      for(int j=0;j<4;j++)Field(vertex,"k"+j,typeof(ushort));
      MethodInfo init=g.GetMethod("InitSkin",Any);
      if(init==null||!init.IsStatic||init.GetParameters().Length!=0)throw new InvalidDataException("Unknown InitSkin");
      return init;
    }
    // Insert at all three exterior builder exits, before the stock code counts indices and adds the cabin.
    public static IEnumerable<CodeInstruction> Exterior(IEnumerable<CodeInstruction> instructions){
      var list=new List<CodeInstruction>();var found=new HashSet<string>();
      foreach(var c in instructions){
        list.Add(c);
        MethodInfo m=c.operand as MethodInfo;
        if(c.opcode!=OpCodes.Call||m==null||m.DeclaringType!=skin.DeclaringType)continue;
        if(m.Name!="BuildOutside"&&m.Name!="BuildOutsideProp"&&m.Name!="BuildOutsideFtr")continue;
        if(!found.Add(m.Name)||m.ReturnType!=typeof(void)||m.GetParameters().Length!=0)
          throw new InvalidDataException("Unknown exterior builder");
        list.Add(new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("ApplyExterior")));
      }
      if(found.Count!=3)throw new InvalidDataException("Exterior builder missing");
      return list;
    }
    struct Anchor {
      public Vector3 Pos;
      public int Index;
      public int Axis;
    }
    sealed class Order:IComparer<Anchor>{
      public int Axis;
      public int Compare(Anchor a,Anchor b){return Coord(a.Pos,Axis).CompareTo(Coord(b.Pos,Axis));}
    }
    static float Coord(Vector3 p,int axis){return axis==0?p.X:axis==1?p.Y:p.Z;}
    static readonly Order[] orders={new Order{Axis=0},new Order{Axis=1},new Order{Axis=2}};
    static void Split(Anchor[] a,int lo,int hi,int axis){
      if(lo>=hi)return;
      Array.Sort(a,lo,hi-lo,orders[axis]);int mid=(lo+hi)/2;a[mid].Axis=axis;
      Split(a,lo,mid,(axis+1)%3);Split(a,mid+1,hi,(axis+1)%3);
    }
    static void Nearest(Anchor[] a,int lo,int hi,Vector3 p,ref float d,ref int result){
      if(lo>=hi||d==0)return;
      int mid=(lo+hi)/2; Anchor c=a[mid]; Vector3 v=p-c.Pos;
      float delta=Coord(v,c.Axis),s=v.LengthSquared();
      if(s<d){d=s;result=c.Index;}
      if(delta<0)Nearest(a,lo,mid,p,ref d,ref result);else Nearest(a,mid+1,hi,p,ref d,ref result);
      if(delta*delta>=d)return;
      if(delta<0)Nearest(a,mid+1,hi,p,ref d,ref result);else Nearest(a,lo,mid,p,ref d,ref result);
    }
    public static void ApplyExterior(){
      try{
        if(design==null||(bool)online.GetValue(null)||(int)plane.GetValue(null)!=design.Slot)return;
        var geo=skin.GetValue(null); var src=(IList)verts.GetValue(geo); var ix=(List<int>)indices.GetValue(geo);
        if(src.Count==0||ix.Count<3||ix.Count%3!=0)throw new InvalidDataException("Invalid donor mesh");
        IList v=(IList)Activator.CreateInstance(verts.FieldType);
        List<int> faces=design.Mode==0?new List<int>():new List<int>(ix);
        float lo=float.MaxValue,hi=float.MinValue,r=.01f,bodyMin=lo,bodyMax=hi;
        // Limit the lookup grid to one joint sample per small cell. Preserve the stock
        // skinning weights and cell ownership, without attaching to moving control surfaces.
        var seen=new HashSet<Tuple<int,int,int>>();
        var anchors=new List<Anchor>();
        for(int j=0;j<src.Count;j++){
          var item=src[j];v.Add(item);
          var p=(Vector3)position.GetValue(item);
          lo=Math.Min(lo,p.Z);hi=Math.Max(hi,p.Z);r=Math.Max(r,Math.Abs(p.X));
          if(((Vector2)material.GetValue(item)).X==0){bodyMin=Math.Min(bodyMin,p.Z);bodyMax=Math.Max(bodyMax,p.Z);}
          if(design.Mode==2||((ushort)flags.GetValue(item)>>8)!=0||(uint)weight.GetValue(item)==0)continue;
          if(seen.Add(Tuple.Create((int)Math.Floor(p.X*6),(int)Math.Floor(p.Y*6),(int)Math.Floor(p.Z*6))))
            anchors.Add(new Anchor{Pos=p,Index=j});
        }
        if(bodyMax-bodyMin>(hi-lo)*.65f){hi=bodyMax;lo=bodyMin;}
        if(!(hi-lo>.1f))throw new InvalidDataException("No fuselage extent");
        if(design.Mode==2){
          for(int j=0;j<src.Count;j++){
            object item=src[j];var p=(Vector3)position.GetValue(item);var n=(Vector3)normal.GetValue(item);
            if(n.LengthSquared()<1e-10f)n=Vector3.UnitY;
            var moved=design.Warp(p,ref n,r)*(.01f*design.Scale)+design.Offset;
            position.SetValue(item,moved);normal.SetValue(item,n);v[j]=item;
          }
        }else{
          if(anchors.Count<3)throw new InvalidDataException("No usable donor weights");
          Anchor[] a=anchors.ToArray();Split(a,0,a.Length,0);
          int first=v.Count;
          var bindings=new Dictionary<Vector3,int>();
          foreach(var vertex in design.Corners){
            Vector3 n=vertex.Normal; Vector3 p=design.Point(vertex,hi-lo,(hi+lo)/2,ref n);
            if(!(p.LengthSquared()<250000))throw new InvalidDataException("Vertex exceeds the 500 m safety bound");
            int donor;
            if(!bindings.TryGetValue(p,out donor)){
              float d=float.MaxValue;donor=-1;Nearest(a,0,a.Length,p,ref d,ref donor);
              bindings.Add(p,donor);
            }
            // Indexing a List<SVtx> through IList returns a boxed value copy.
            object item=src[donor];
            position.SetValue(item,p);normal.SetValue(item,n);
            material.SetValue(item,new Vector2(vertex.Material==2?18:17,vertex.Rough));
            paint.SetValue(item,design.Tint(vertex)); flags.SetValue(item,(ushort)((ushort)flags.GetValue(item)&3));
            v.Add(item);
          }
          foreach(var i in design.Tri)faces.Add(first+i);
        }
        // Keep the original buffers untouched until every replacement vertex is valid.
        try{verts.SetValue(geo,v);indices.SetValue(geo,faces);}
        catch{verts.SetValue(geo,src);indices.SetValue(geo,ix);throw;}
        Log("Exterior applied | "+design.Name+" | "+Aircraft.Slots[design.Slot]+" | "+Aircraft.Modes[design.Mode]+" | triangles="+faces.Count/3);
      }catch(Exception e){Log("Exterior skipped: "+e.GetBaseException().Message);}
    }
  }
}
