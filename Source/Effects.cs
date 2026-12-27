using System;
using System.IO;
using System.Numerics;
using System.Reflection;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    static Tuning tuning=new Tuning();
    delegate void EmitPuff(byte kind,Vector3 position,Vector3 velocity,float size,float growth,
      float lifetime,float opacity,Vector3 color,float drag,float rise,float heat,float cool);
    static EmitPuff puff;
    static FieldInfo pool,count,last,randomState,boomSlots,groundLevel;
    static readonly Burst[] bursts=new Burst[6];
    static int queued,sequence;
    static bool fxFault;
    static readonly float[] phases={0,.065f,.16f,.32f,.58f,.92f,1.36f,1.95f,2.7f,3.55f};
    sealed class Burst {
      public Vector3 Center,Drift;
      public float Size,Floor,Age;
      public double Started;
      public int Phase,SmokeSent;
      public Random R;
      public float Range(float min,float max){return min+(float)R.NextDouble()*(max-min);}
    }
    static void BindEffects(Type g,Harmony h,bool check){
      Type v=typeof(Vector3),f=typeof(float);
      online=Field(g,"netOn",typeof(bool));menuFlag=Field(g,"inMenu",typeof(bool));simClock=Field(g,"simT",typeof(double));
      var fire=Signature(g,"Fireball",typeof(int),v,v,f);
      var tick=StaticVoid(g,"MovePuffs",f);
      MethodInfo create=null;
      Type[] expected={typeof(byte),v,v,f,f,f,f,v,f,f,f,f};
      foreach(var m in g.GetMethods(Any)){
        if(m.Name!="NewPuff"||!m.IsStatic||m.ReturnType!=typeof(void))continue;
        var ps=m.GetParameters();if(ps.Length!=expected.Length)continue;
        bool ok=true;for(int i=0;i<ps.Length;i++)ok&=ps[i].ParameterType.AssemblyQualifiedName==expected[i].AssemblyQualifiedName;
        if(ok)create=m;
      }
      pool=Field(g,"pf",null);count=Field(g,"pn",typeof(int));last=Field(g,"lastPf",typeof(int));
      randomState=Field(g,"fxr",null);boomSlots=Field(g,"booms",null);
      groundLevel=Field(boomSlots.FieldType.GetElementType(),"ground",f);
      if(create==null||!pool.FieldType.IsArray||!randomState.FieldType.IsValueType||randomState.IsInitOnly)
        throw new InvalidDataException("Unknown particle system.");
      if(!check){
        puff=(EmitPuff)Delegate.CreateDelegate(typeof(EmitPuff),create);
        h.Patch(fire,postfix:new HarmonyMethod(typeof(Host),"StartBurst"));
        h.Patch(tick,postfix:new HarmonyMethod(typeof(Host),"AdvanceBursts"));
      }
      Log("Enhanced Explosions | "+tuning.Summary(true)+(check?" checked":" active"));
    }
    static void ClearBursts(){Array.Clear(bursts,0,bursts.Length);queued=0;}
    static void StopEffects(Exception e){fxFault=true;ClearBursts();Log("Explosion visuals stopped: "+e.GetBaseException().Message);}
    public static void StartBurst(Vector3 __0,Vector3 __1,float __2,int __result){
      if(fxFault||__result<0||__result>=bursts.Length||!(__2>0))return;
      try{
        if(!InGame()){ClearBursts();return;}
        var all=(Array)boomSlots.GetValue(null);
        if(all==null||all.Length<=__result)return;
        float kg=Math.Min(12000,Math.Max(15,__2));
        float size=(float)Math.Pow(kg,1.0/3)*(2.55f+.4f*Math.Min(1,Math.Max(0,kg-400)/3000));
        var drift=new Vector3(__1.X,Math.Max(0,__1.Y),__1.Z)*.18f;
        if(drift.Length()>size)drift=Vector3.Normalize(drift)*size;
        var b=new Burst{Center=__0,Drift=drift,Size=size,Floor=(float)groundLevel.GetValue(all.GetValue(__result)),
          R=new Random(unchecked(++sequence*7919+__result)),Started=(double)simClock.GetValue(null)};
        if(bursts[__result]==null)queued++;
        bursts[__result]=b;
        int budget=Available(160),before=budget;
        RenderStage(b,0,ref budget);b.Phase=1;
        if(sequence<=4||sequence%32==0)Log("Explosion | initial particles="+(before-budget)+" size="+Math.Round(size)+" ground="+NearSurface(b));
      }catch(Exception e){StopEffects(e);}
    }
    static int Available(int limit){
      var a=pool.GetValue(null) as Array;if(a==null)return 0;
      int n=(int)count.GetValue(null);
      return n<0?0:Math.Max(0,Math.Min(limit,Math.Min(a.Length,3200)-480-n));
    }
    public static void AdvanceBursts(float __0){
      if(queued==0||fxFault)return;
      try{
        if(!InGame()){ClearBursts();return;}
        if(!(__0>0))return;
        double now=(double)simClock.GetValue(null);
        int budget=Available(128);
        for(int i=0;i<bursts.Length;i++){
          var b=bursts[i];if(b==null)continue;
          b.Age+=__0;
          if(now<b.Started-.01||now-b.Started>5||b.Age>4)b.Phase=phases.Length;
          while(b.Phase<phases.Length&&b.Age>=phases[b.Phase]){
            RenderStage(b,b.Phase,ref budget);b.Phase++;
          }
          if(now>=b.Started-.01&&now-b.Started<=5&&b.Age<=4)FeedSmoke(b,ref budget);
          if(b.Phase==phases.Length){bursts[i]=null;queued--;}
        }
      }catch(Exception e){StopEffects(e);}
    }
    // Integrate an emission rate in simulation time so smoke does not arrive in synchronized packets.
    static void FeedSmoke(Burst b,ref int budget){
      float f=Math.Min(1,Math.Max(0,(b.Age-.18f)/3.37f));
      float scale=tuning.Values[3]*.01f*(.36f+.64f*Math.Min(1,b.Size/42))*tuning.Values[4]*.01f;
      int due=(int)(scale*54*(1.55f*f-.55f*f*f));
      int countNow=Math.Min(8,Math.Min(budget,due-b.SmokeSent));
      b.SmokeSent=due;
      if(countNow<=0)return;
      object rng=randomState.GetValue(null),previous=last.GetValue(null);
      try{
        float t=b.Age,r=b.Size;
        var origin=b.Center+b.Drift*(1-(float)Math.Exp(-1.6*t))*.62f;
        for(int i=0;i<countNow;i++,budget--){
          var radial=Radial((due-i)*2.39996f+t*1.6f);
          float lift=(float)Math.Sqrt(t)*r*.42f;
          var point=origin+Vector3.UnitY*lift*b.Range(.68f,1.06f)+radial*r*b.Range(.06f,.34f);
          float shade=b.Range(.024f,.074f)*(1+t*.23f);
          puff(0,point,Vector3.UnitY*r*b.Range(.12f,.29f)+radial*.14f*r,r*b.Range(.13f,.24f),r*.089f,
            b.Range(3.6f,6.3f),.67f-t*.08f,new Vector3(shade,shade*.94f,shade*.89f),1.12f,4.5f,Math.Max(0,.42f-.53f*t),.74f);
        }
      }finally{randomState.SetValue(null,rng);last.SetValue(null,previous);}
    }
    static bool NearSurface(Burst b){return Math.Abs(b.Center.Y-b.Floor)<b.Size*.65f;}
    static Vector3 Radial(float theta){return new Vector3((float)Math.Cos(theta),0,(float)Math.Sin(theta));}
    static void RenderStage(Burst b,int stage,ref int budget){
      if(budget<=0)return;
      // Preserve the game's effect generator and its most recently emitted particle reference.
      object rng=randomState.GetValue(null),previous=last.GetValue(null);
      try{
        float r=b.Size,t=phases[stage],amount=tuning.Values[3]*.01f*(.36f+.64f*Math.Min(1,r/42));
        var up=Vector3.UnitY;
        var origin=b.Center+b.Drift*(1-(float)Math.Exp(-1.6*t))*.62f;
        if(stage==0){
          // A short incandescent core surrounded by asymmetric expanding lobes.
          puff(0,origin,b.Drift,.42f*r,1.05f*r,.49f,.94f,new Vector3(.09f,.055f,.03f),2,3,1.22f,3.8f);budget--;
          int sparks=Math.Min((int)(amount*72*tuning.Values[5]/100f),Math.Max(0,budget-(int)(amount*20)));
          for(int i=0;i<sparks&&budget>0;i++,budget--){
            var dir=Vector3.Normalize(Radial(b.Range(0,6.2832f))+up*b.Range(.08f,1.6f));
            puff(3,origin+dir*r*.07f,b.Drift+dir*b.Range(.65f,1.85f)*r,b.Range(.035f,.09f),0,
              b.Range(.55f,2.35f),b.Range(.55f,1),Vector3.Zero,.56f,0,0,0);
          }
        }
        if(stage<5){
          int n=(int)(amount*(stage==0?20:11));
          for(int i=0;i<n&&budget>0;i++,budget--){
            var radial=Radial(i*2.39996f+stage*.84f);
            var axis=radial*b.Range(.45f,1)+up*b.Range(.1f,1.05f);
            var point=origin+axis*r*(.12f+t*.55f)+up*r*t*.23f;
            float heat=b.Range(1.05f,1.26f)-.27f*t;
            puff(0,point,b.Drift*.45f+axis*r*b.Range(.35f,.86f),r*b.Range(.12f,.23f),r*.18f,
              b.Range(2.2f,4.4f),.86f,new Vector3(.042f,.035f,.031f),1.85f,4,heat,heat/b.Range(.80f,1.72f));
          }
        }
        if(stage==1&&NearSurface(b)){
          int n=(int)(amount*54);
          for(int i=0;i<n&&budget>0;i++,budget--){
            var axis=Radial((i+b.Range(-.31f,.31f))*6.283185f/n);
            var point=origin+axis*r*b.Range(.25f,.42f);point.Y=b.Floor+.06f*r;
            puff(0,point,axis*r*b.Range(1.75f,2.6f)+up*b.Range(.8f,3),.075f*r,.17f*r,b.Range(1.5f,3.2f),
              .32f,new Vector3(.21f,.175f,.135f),1.55f,.5f,0,0);
          }
        }
      }finally{randomState.SetValue(null,rng);last.SetValue(null,previous);}
    }
  }
}
