using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Numerics;
using System.Collections.Generic;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    static FieldInfo streamData,sortKeys,sortIds,viewOrigin,viewEye,fireList,fireCount,fireSize,fireNode,fireSeed,fireAge;
    static FieldInfo activeBoom,boomRadius,boomPosition,boomAge,boomDuration;
    static MethodInfo spotAt,axisFor,velocityAt;
    // Smooth only the direction and length. Positions follow the wreck without lag.
    struct FlameHistory { public float Seed,Age; public int Node; public Vector3 Axis; public bool Valid; }
    static readonly FlameHistory[] history=new FlameHistory[256];
    public static Vector3 SteadyFlame(int slot,int node,float seed,float age,Vector3 target){
      if((uint)slot>=history.Length)return target;
      var last=history[slot];
      float dt=age-last.Age;
      if(last.Valid&&last.Node==node&&last.Seed==seed&&dt>=0&&dt<1)
        target=Vector3.Lerp(last.Axis,target,1-(float)Math.Exp(-dt*3.2));
      history[slot]=new FlameHistory{Node=node,Seed=seed,Age=age,Axis=target,Valid=true};
      return target;
    }
    static bool flameReported,blastReported,sourceError;
    static void BindSources(Type g,Harmony h,bool check){
      var draw=StaticVoid(g,"DrawPuffs");
      streamData=Field(g,"rawD",typeof(float[]));sortKeys=Field(g,"pkey",typeof(float[]));sortIds=Field(g,"pidx",typeof(int[]));
      viewOrigin=Field(g,"orgF",typeof(Vector3));viewEye=Field(g,"eye",typeof(Vector3));
      fireList=Field(g,"fires",null);fireCount=Field(g,"fireN",typeof(int));
      var fire=fireList.FieldType.GetElementType();var boom=boomSlots.FieldType.GetElementType();
      fireSize=Field(fire,"size",typeof(float));fireNode=Field(fire,"node",typeof(int));
      fireAge=Field(fire,"age",typeof(float));fireSeed=Field(fire,"seed",typeof(float));
      activeBoom=Field(boom,"on",typeof(bool));boomRadius=Field(boom,"R",typeof(float));
      boomPosition=Field(boom,"c",typeof(Vector3));boomAge=Field(boom,"age",typeof(float));boomDuration=Field(boom,"dur",typeof(float));
      spotAt=g.GetMethod("FireSpot",Any);axisFor=g.GetMethod("FlameAxis",Any);velocityAt=g.GetMethod("PVel",Any);
      if(spotAt==null||axisFor==null||velocityAt==null)throw new InvalidDataException("Fire source access changed");
      new List<CodeInstruction>(InsertSources(InspectInstructions(draw)));
      if(!check)h.Patch(draw,transpiler:new HarmonyMethod(typeof(Host),"InsertSources"));
      Log("Fire volumes | sustained sources and explosion pass "+(check?"checked":"installed"));
    }
    public static IEnumerable<CodeInstruction> InsertSources(IEnumerable<CodeInstruction> instructions){
      int hits=0;
      foreach(var op in instructions){
        yield return op;
        if(MethodCall(op,"Flames")){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("AddSources"));hits++;
        }
      }
      if(hits!=1)throw new InvalidDataException("Particle sorting layout changed");
    }
    // Append to the managed instance stream before the normal depth sort. The
    // extra volumes use no simulation particles, damage events or RNG draws.
    public static int AddSources(int n){
      if(sourceError||!InGame())return n;
      int original=n;
      try{
        var fires=fireList.GetValue(null) as Array;
        var blasts=boomSlots.GetValue(null) as Array;
        int num=fires==null?0:Math.Min(fires.Length,(int)fireCount.GetValue(null));
        if(num==0){
          bool any=false;
          if(blasts!=null)foreach(var b in blasts)if((bool)activeBoom.GetValue(b)){any=true;break;}
          if(!any)return n;
        }
        BeginVolumes();if(!useVolume)return n;
        var raw=(float[])streamData.GetValue(null);var keys=(float[])sortKeys.GetValue(null);var ids=(int[])sortIds.GetValue(null);
        int limit=Math.Min(3512,Math.Min(raw.Length/12,Math.Min(keys.Length,ids.Length)));
        if(n<0||n>=limit)return n;
        var org=(Vector3)viewOrigin.GetValue(null);var eyePos=(Vector3)viewEye.GetValue(null);
        float intensity=(float)Math.Sqrt(tuning.Values[3]*.01f);
        if(blasts!=null)foreach(var boom in blasts){
          if(n>=limit)break;
          if(!(bool)activeBoom.GetValue(boom))continue;
          float age=F(boomAge,boom),duration=F(boomDuration,boom);
          if(!(duration>.01f&&age>=0&&age<duration*2.35f))continue;
          float t=age/duration,r=F(boomRadius,boom);
          if(!(r>.1f))continue;
          var center=(Vector3)boomPosition.GetValue(boom)-org;
          float opacity=Math.Min(1,(2.35f-t)*1.3f)*intensity;
          var axis=Vector3.UnitY*r*(2.85f+.64f*Math.Min(1,t));
          Vector3 start=center-axis*.5f;
          WriteVolume(raw,keys,ids,n++,start,axis,r*1.69f,opacity,t,8.35f,eyePos);
          if(!blastReported){Log("Fire volumes | expanding blast submitted");blastReported=true;}
        }
        for(int i=0;i<num&&n<limit&&n-original<70;i++){
          object fire=fires.GetValue(i);float size=F(fireSize,fire);
          if(!(size>.06f))continue;
          var args=new object[]{fire};
          Vector3 start=(Vector3)spotAt.Invoke(null,args)-org;
          if(Vector3.DistanceSquared(start,eyePos)>1800*1800)continue;
          int node=I(fireNode,fire);
          var velocity=node<0?Vector3.Zero:(Vector3)velocityAt.Invoke(null,new object[]{node});
          float speed=velocity.Length();if(speed>=11)continue;
          var axis=(Vector3)axisFor.Invoke(null,new object[]{args[0],velocity});
          float length=axis.Length();if(!(length>.12f&&length<500))continue;
          float age=F(fireAge,fire);
          axis=SteadyFlame(i,node,F(fireSeed,fire),age,axis);
          length=axis.Length();if(!(length>.12f))continue;
          float opacity=Math.Min(1,(11-speed)/6)*Math.Min(1,size*3)*Math.Min(1,.35f+F(fireAge,fire)*4);
          float seed=F(fireSeed,fire);seed-=(float)Math.Floor(seed);
          // Keep the flame foot inside the source even as wind bends the column.
          // Source-specific proportions stay fixed across frames.
          float shape=seed*13.37f;shape-=(float)Math.Floor(shape);
          float extent=1.54f+.25f*shape;
          WriteVolume(raw,keys,ids,n++,start-axis*.12f,axis*extent,Math.Max(.19f,length*.55f),
            opacity*intensity,age,7.02f+seed*.96f,eyePos);
          if(!flameReported){Log("Fire volumes | continuous flame submitted");flameReported=true;}
        }
        // Cool detached hot particles within the new fields. Keep airborne
        // smoke, sparks and distant fires outside these bounds unchanged.
        for(int j=0;j<original;j++){
          int k=j*12;float kindId=raw[k+7];
          if(!(kindId<1&&raw[k+6]>.02f||kindId>=6&&kindId<7))continue;
          for(int m=original;m<n;m++){
            int a=m*12;float radius=raw[a+3];
            float dx=raw[k]-raw[a]-.45f*raw[a+8],dy=raw[k+1]-raw[a+1]-.45f*raw[a+9],dz=raw[k+2]-raw[a+2]-.45f*raw[a+10];
            float reach=(raw[a+7]>=8?1.5f:2.55f)*radius;
            float w=1-(dx*dx+dy*dy+dz*dz)/(reach*reach);
            if(w<=0)continue;
            w=Math.Min(1,2*w);
            if(kindId<1)raw[k+6]*=1-.78f*w;
            raw[k+5]*=1-(kindId<1?.64f:.94f)*w;break;
          }
        }
        return n;
      }catch(Exception e){sourceError=true;Log("Fire sources retained original pass: "+e.GetBaseException().Message);return original;}
    }
    static void WriteVolume(float[] data,float[] keys,int[] ids,int i,Vector3 start,Vector3 axis,float width,float opacity,float age,float kindId,Vector3 camera){
      int k=i*12;
      data[k]=start.X;data[k+1]=start.Y;data[k+2]=start.Z;data[k+3]=width;
      data[k+4]=age;data[k+5]=opacity;data[k+6]=axis.Length();data[k+7]=kindId;
      data[k+8]=axis.X;data[k+9]=axis.Y;data[k+10]=axis.Z;data[k+11]=tuning.Values[4]*.01f;
      keys[i]=-Vector3.DistanceSquared(start+axis*.38f,camera);ids[i]=i;
    }
  }
}
