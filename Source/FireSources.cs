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
    // Flames writes a contiguous run of sprites per source. WoodFlames runs
    // later, so only the exact ranges recorded here can ever be replaced.
    const int MaxFields=70;
    static readonly int[] runs=new int[256];
    static int runCount;
    static readonly bool[] replaced=new bool[runs.Length];
    static readonly float[] fields=new float[MaxFields*12], fieldKeys=new float[MaxFields];
    static readonly Vector4[] heatBounds=new Vector4[MaxFields];
    static bool runsReported;
    public static void BeginRuns(){runCount=0;}
    public static void MarkRun(int slot,int start){
      if(slot!=runCount||slot<0||slot>=runs.Length||start<0||(slot>0&&start<runs[slot-1])){
        runCount=-1;return;
      }
      runs[runCount++]=start;
    }
    public static IEnumerable<CodeInstruction> CaptureRuns(IEnumerable<CodeInstruction> instructions){
      var ops=new List<CodeInstruction>(instructions);
      int hits=0;
      for(int i=0;i<ops.Count;i++){
        yield return ops[i];
        if(i<4||ops[i].opcode!=OpCodes.Stloc_1||ops[i-1].opcode!=OpCodes.Ldobj||ops[i-2].opcode!=OpCodes.Ldelema||
           ops[i-3].opcode!=OpCodes.Ldloc_0||ops[i-4].opcode!=OpCodes.Ldsfld||!fireList.Equals(ops[i-4].operand))continue;
        yield return new CodeInstruction(OpCodes.Ldloc_0);
        yield return new CodeInstruction(OpCodes.Ldarg_3);
        yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("MarkRun"));
        hits++;
      }
      if(hits!=1)throw new InvalidDataException("Fire sprite loop changed");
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
      var flames=g.GetMethod("Flames",Any);
      if(flames==null||flames.GetParameters().Length!=5||flames.GetParameters()[3].ParameterType!=typeof(int)
        ||flames.GetMethodBody().LocalVariables[0].LocalType!=typeof(int))throw new InvalidDataException("Fire sprite layout changed");
      new List<CodeInstruction>(CaptureRuns(InspectInstructions(flames)));
      if(!check){
        h.Patch(flames,prefix:new HarmonyMethod(typeof(Host),"BeginRuns"),transpiler:new HarmonyMethod(typeof(Host),"CaptureRuns"));
        h.Patch(draw,transpiler:new HarmonyMethod(typeof(Host),"InsertSources"));
      }
      Log("Fire volumes | sustained sources and explosion pass "+(check?"checked":"installed"));
    }
    public static IEnumerable<CodeInstruction> InsertSources(IEnumerable<CodeInstruction> instructions){
      int hits=0,trees=0;
      foreach(var op in instructions){
        if(MethodCall(op,"WoodFlames")&&hits==1)trees++;
        yield return op;
        if(MethodCall(op,"Flames")){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("AddSources"));hits++;
        }
      }
      if(hits!=1||trees!=1)throw new InvalidDataException("Particle sorting layout changed");
    }
    // Append to the managed instance stream before the normal depth sort. The
    // extra volumes use no simulation particles, damage events or RNG draws.
    public static int AddSources(int original){
      int recorded=runCount;
      BeginRuns();
      if(sourceError||!InGame())return original;
      int n=0;
      try{
        var fires=fireList.GetValue(null) as Array;
        var blasts=boomSlots.GetValue(null) as Array;
        int num=fires==null?0:Math.Min(fires.Length,(int)fireCount.GetValue(null));
        if(num==0){
          bool any=false;
          if(blasts!=null)foreach(var b in blasts)if((bool)activeBoom.GetValue(b)){any=true;break;}
          if(!any)return original;
        }
        BeginVolumes();if(!useVolume)return original;
        var raw=(float[])streamData.GetValue(null);var keys=(float[])sortKeys.GetValue(null);var ids=(int[])sortIds.GetValue(null);
        int limit=Math.Min(3512,Math.Min(raw.Length/12,Math.Min(keys.Length,ids.Length)));
        if(original<0||original>limit)return original;
        // Build into scratch space before touching the native draw list.
        bool tracked=recorded>0&&recorded==num&&runs[recorded-1]<=original;
        if(tracked){
          for(int k=runs[0];k<original;k++){
            float id=raw[k*12+7];
            if(!(id>=6&&id<7)){tracked=false;break;}
          }
        }
        if(!tracked&&original==limit)return original;
        Array.Clear(replaced,0,replaced.Length);
        int room=limit-original;

        var org=(Vector3)viewOrigin.GetValue(null);var eyePos=(Vector3)viewEye.GetValue(null);
        float intensity=(float)Math.Sqrt(tuning.Values[3]*.01f);
        if(blasts!=null)foreach(var boom in blasts){
          if(n>=MaxFields||n>=room)break;
          if(!(bool)activeBoom.GetValue(boom))continue;
          float age=F(boomAge,boom),duration=F(boomDuration,boom);
          if(!(duration>.01f&&age>=0&&age<duration*2.35f))continue;
          float t=age/duration,r=F(boomRadius,boom);
          if(!(r>.1f))continue;
          var center=(Vector3)boomPosition.GetValue(boom)-org;
          float opacity=Math.Min(1,(2.35f-t)*1.3f)*intensity;
          var axis=Vector3.UnitY*r*(2.85f+.64f*Math.Min(1,t));
          Vector3 start=center-axis*.5f;
          heatBounds[n]=new Vector4(start+axis*.45f,r*1.69f*1.5f);
          WriteVolume(fields,fieldKeys,n++,start,axis,r*1.69f,opacity,t,8.35f,eyePos);
          if(!blastReported){Log("Fire volumes | expanding blast submitted");blastReported=true;}
        }
        for(int i=0;i<num&&n<MaxFields;i++){
          int cards=tracked?((i+1<recorded?runs[i+1]:original)-runs[i]):0;
          if(n>=room+cards)continue;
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
          // Retain the previous heat mask independently of the wider visible bed.
          heatBounds[n]=new Vector4(start+axis*(.45f*(1.54f+.25f*shape)-.12f),2.55f*Math.Max(.19f,length*.55f));
          // Buoyancy dominates near the pool. Cap wind lean and use a stable
          // upward frame, so the bed cannot turn into a horizontal exhaust.
          var up=Vector3.UnitY;
          axis=Vector3.Normalize(axis/length*.54f+up*.70f)*length;
          float extent=1.77f+.23f*shape;
          WriteVolume(fields,fieldKeys,n++,start-axis*.18f,axis*extent,Math.Max(.19f,length*.76f),
            opacity*intensity,age,7.02f+seed*.96f,eyePos);
          if(cards>0){replaced[i]=true;room+=cards;}
          if(!flameReported){Log("Fire volumes | continuous flame submitted");flameReported=true;}
        }
        if(n==0)return original;
        int end=original;
        if(tracked){
          end=runs[0];
          for(int i=0;i<recorded;i++){
            int stop=i+1<recorded?runs[i+1]:original;
            if(replaced[i])continue;
            for(int j=runs[i];j<stop;j++,end++){
              if(end!=j){Array.Copy(raw,j*12,raw,end*12,12);keys[end]=keys[j];}
              ids[end]=end;
            }
          }
        }
        // Keep the 0.12.2 particle cooling, smoke path and burst bounds.
        for(int j=0;j<end;j++){
          int k=j*12;
          if(!(raw[k+7]<1&&raw[k+6]>.02f))continue;
          for(int m=0;m<n;m++){
            var b=heatBounds[m];
            float dx=raw[k]-b.X,dy=raw[k+1]-b.Y,dz=raw[k+2]-b.Z;
            float w=1-(dx*dx+dy*dy+dz*dz)/(b.W*b.W);
            if(w<=0)continue;
            w=Math.Min(1,2*w);
            // Style 2 emits hot puffs instead of flame cards. Suppress their
            // fast luminous phase inside the bed, blending back to the same
            // smoke as they cool. The initial explosion has its own bounds.
            if(fields[m*12+7]<8){
              float hot=Math.Max(0,Math.Min(1,(raw[k+6]-.14f)*2.1f));
              raw[k+5]*=1-.97f*w*hot*hot*(3-2*hot);
            }
            raw[k+6]*=1-.78f*w;
            raw[k+5]*=1-.64f*w;break;
          }
        }
        Array.Copy(fields,0,raw,end*12,n*12);
        Array.Copy(fieldKeys,0,keys,end,n);
        for(int i=0;i<n;i++)ids[end+i]=end+i;
        if(end<original&&!runsReported){
          runsReported=true;
          Log("Fire volumes | replaced "+(original-end)+" native wreck sprites before tree pass");
        }
        return end+n;
      }catch(Exception e){sourceError=true;Log("Fire sources retained original pass: "+e.GetBaseException().Message);return original;}
    }
    static void WriteVolume(float[] data,float[] keys,int i,Vector3 start,Vector3 axis,float width,float opacity,float age,float kindId,Vector3 camera){
      int k=i*12;
      data[k]=start.X;data[k+1]=start.Y;data[k+2]=start.Z;data[k+3]=width;
      data[k+4]=age;data[k+5]=opacity;data[k+6]=axis.Length();data[k+7]=kindId;
      data[k+8]=axis.X;data[k+9]=axis.Y;data[k+10]=axis.Z;data[k+11]=tuning.Values[4]*.01f;
      keys[i]=-Vector3.DistanceSquared(start+axis*.38f,camera);
    }
  }
}

