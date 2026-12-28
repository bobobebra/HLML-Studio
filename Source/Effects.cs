using System;
using System.Collections;
using System.IO;
using System.Numerics;
using System.Reflection;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    static Tuning tuning=new Tuning();
    static FxSettings fxq=new FxSettings();
    delegate void EmitPuff(byte kind,Vector3 position,Vector3 velocity,float size,float growth,
      float lifetime,float opacity,Vector3 color,float drag,float rise,float heat,float cool);
    static EmitPuff puff;
    // online (Launcher), simClock and menuFlag (Awareness) are shared partial-class fields.
    static FieldInfo pool,count,last,randomState,boomSlots,groundLevel;
    static FieldInfo rawData,sortKeys,sortIds,viewOrigin,viewEye,windBase,simTime,nightField;
    static FieldInfo fireList,fireCount,fireNode,fireSize,fireKind,fireAge,fireSeed,fireFuel;
    static FieldInfo activeBoom,boomRadius,boomPosition,boomAge,boomDuration;
    static FieldInfo woodList,treeX,treeY,treeZ,treeH,treeT,treeHeat,treeWet,treeDead;
    static FieldInfo spillList,spillCount,spillP,spillR,spillKg,spillLit,spillShown,spillWater;
    static FieldInfo chunkList,chunkCount,lastChunk,chunkP,chunkV,chunkS,chunkBurn,chunkTrail,chunkAge,chunkGone;
    static FieldInfo lightsField,lightCount,lightP,lightD,lightC,lightRange,lightOuter,lightInner;
    static MethodInfo spotAt,axisFor,velocityAt,setFrameMethod;
    static bool fxFault,chunkHookOk;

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
      var boom=boomSlots.FieldType.GetElementType();
      groundLevel=Field(boom,"ground",f);activeBoom=Field(boom,"on",typeof(bool));boomRadius=Field(boom,"R",f);
      boomPosition=Field(boom,"c",v);boomAge=Field(boom,"age",f);boomDuration=Field(boom,"dur",f);
      rawData=Field(g,"rawD",typeof(float[]));sortKeys=Field(g,"pkey",typeof(float[]));sortIds=Field(g,"pidx",typeof(int[]));
      viewOrigin=Field(g,"orgF",v);viewEye=Field(g,"eye",v);windBase=Field(g,"windBase",v);simTime=Field(g,"gTime",f);
      nightField=Field(g,"night",f);
      fireList=Field(g,"fires",null);fireCount=Field(g,"fireN",typeof(int));
      var fireType=fireList.FieldType.GetElementType();
      fireNode=Field(fireType,"node",typeof(int));fireSize=Field(fireType,"size",f);fireKind=Field(fireType,"kind",typeof(byte));
      fireAge=Field(fireType,"age",f);fireSeed=Field(fireType,"seed",f);fireFuel=Field(fireType,"fuel",f);
      spotAt=Signature(g,"FireSpot",v,fireType.MakeByRefType());axisFor=g.GetMethod("FlameAxis",Any);velocityAt=g.GetMethod("PVel",Any);
      if(axisFor==null||velocityAt==null)throw new InvalidDataException("Fire source access changed");
      // The supported 22-aircraft build predates WoodFlames.
      woodList=g.GetField("wood_",Any);
      if(woodList==null){
        if(updated||g.GetMethod("WoodFlames",Any)!=null)throw new InvalidDataException("Unknown tree fire layout");
        Log("FX | older build without tree fires");
      }else{
        var tree=woodList.FieldType.GetGenericArguments()[0];
        treeX=Field(tree,"x",f);treeY=Field(tree,"y",f);treeZ=Field(tree,"z",f);treeH=Field(tree,"h",f);
        treeT=Field(tree,"t",f);treeHeat=Field(tree,"heat",f);treeWet=Field(tree,"wet",f);treeDead=Field(tree,"dead",typeof(bool));
      }
      spillList=Field(g,"spl",null);spillCount=Field(g,"splN",typeof(int));
      var spill=spillList.FieldType.GetElementType();
      spillP=Field(spill,"p",v);spillR=Field(spill,"r",f);spillKg=Field(spill,"kg",f);spillLit=Field(spill,"lit",f);
      spillShown=Field(spill,"shown",f);spillWater=Field(spill,"water",typeof(bool));
      chunkList=Field(g,"ch",null);chunkCount=Field(g,"cn",typeof(int));lastChunk=Field(g,"lastCh",typeof(int));
      var chunk=chunkList.FieldType.GetElementType();
      chunkP=Field(chunk,"p",v);chunkV=Field(chunk,"v",v);chunkS=Field(chunk,"s",f);chunkBurn=Field(chunk,"burn",f);
      chunkTrail=Field(chunk,"trail",f);chunkAge=Field(chunk,"age",f);chunkGone=Field(chunk,"gone",typeof(bool));
      lightsField=Field(g,"lights",null);lightCount=Field(g,"lightN",typeof(int));
      var light=lightsField.FieldType.GetElementType();
      lightP=Field(light,"p",v);lightD=Field(light,"d",v);lightC=Field(light,"c",v);lightRange=Field(light,"range",f);
      lightOuter=Field(light,"outer",f);lightInner=Field(light,"inner",f);
      setFrameMethod=g.GetMethod("SetFrame",Any);
      if(setFrameMethod==null||!setFrameMethod.IsStatic||setFrameMethod.ReturnType!=typeof(void)||setFrameMethod.GetParameters().Length!=3)
        throw new InvalidDataException("Unknown frame setup");
      if(create==null||!pool.FieldType.IsArray||!randomState.FieldType.IsValueType||randomState.IsInitOnly)
        throw new InvalidDataException("Unknown particle system.");
      var thrown=StaticVoid(g,"Throw",v,v,typeof(int),f,v,f);
      fxq.Configure(tuning);
      if(!check){
        puff=(EmitPuff)Delegate.CreateDelegate(typeof(EmitPuff),create);
        h.Patch(fire,postfix:new HarmonyMethod(typeof(Host),"StartBurst"));
        h.Patch(tick,postfix:new HarmonyMethod(typeof(Host),"AdvanceBursts"));
        h.Patch(thrown,postfix:new HarmonyMethod(typeof(Host),"Thrown"));
        h.Patch(setFrameMethod,prefix:new HarmonyMethod(typeof(Host),"InjectFireLights"));
        chunkHookOk=true;
        Log("FX 0.14 | "+fxq.Summary+" | dynamic fire lighting active");
      }else Log("FX 0.14 | "+fxq.Summary+" | signatures checked");
    }
    static void StopEffects(Exception e){fxFault=true;ResetFx();Log("Fire visuals stopped: "+e.GetBaseException().Message);}
    public static void StartBurst(Vector3 __0,Vector3 __1,float __2,int __result){
      if(fxFault||__result<0)return;
      try{
        if(!InGame()){ResetFx();return;}
        if(!(__2>0)||float.IsNaN(__2)||float.IsInfinity(__2))return;
        var all=(Array)boomSlots.GetValue(null);
        if(all==null||all.Length<=__result)return;
        float floor=(float)groundLevel.GetValue(all.GetValue(__result));
        float dur=0;
        try{dur=(float)boomDuration.GetValue(all.GetValue(__result));}catch{}
        if(!(dur>0.02f))dur=(float)Math.Pow(Math.Min(12000,Math.Max(15,__2)),0.66)*1.05f;
        SeedBlast(__0,__1,__2,__result,floor,dur);
      }catch(Exception e){StopEffects(e);}
    }
    public static void AdvanceBursts(float __0){
      if(fxFault)return;
      try{
        if(!InGame()){if(AnyFxActive())ResetFx();return;}
        if(!(__0>0)||float.IsNaN(__0)||float.IsInfinity(__0))return;
        flowTime=Math.Min(4.0/60,flowTime+__0);
        AdvanceFx(__0);
      }catch(Exception e){StopEffects(e);}
    }
    public static void Thrown(Vector3 __0,Vector3 __1,int __2,float __3,Vector3 __4,float __5){
      if(fxFault||!chunkHookOk||!(__5>0)||!InGame())return;
      try{
        int index=(int)lastChunk.GetValue(null);
        var arr=(Array)chunkList.GetValue(null);
        if(arr==null||index<0||index>=arr.Length)return;
        object item=arr.GetValue(index);
        Vector3 p=(Vector3)chunkP.GetValue(item);
        float burn=(float)chunkBurn.GetValue(item);
        if(burn<=0||Vector3.DistanceSquared(p,__0)>.02f)return;
        TrackChunk(index);
      }catch(Exception e){StopEffects(e);}
    }
  }
}
