using System;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;

namespace HLML {
  public sealed class Incident {
    public readonly Vector2 Center;
    public readonly double Start;
    readonly float range,drivers,duration;
    public Incident(Vector2 center,double time,float radius,int pedestrian=620,int traffic=340,int seconds=12){
      Center=center;Start=time;range=Math.Min(pedestrian, (220f+radius*12)*pedestrian/620f);drivers=Math.Min(traffic,(220f+radius*12)*traffic/340f);duration=seconds;
    }
    public bool Flee(Vector2 point,int id,double now,ref float x,ref float z){
      var delta=point-Center;float d=delta.Length();
      if(range<=0||d>range||now-Start<.2+d/340+((id*37)&15)*.055||now-Start>duration)return false;
      x=delta.X;z=delta.Y;
      if(d<.1f)x=(id%2==0?1:-1);
      return true;
    }
    public float Limit(float target,Vector2 point,Vector2 dir,double now){
      var to=Center-point;float d=to.Length();
      if(drivers<=0||d>drivers||now-Start<.25+d/340||now-Start>duration)return target;
      float ahead=Vector2.Dot(to,dir);
      if(ahead<=0||ahead<.55f*d)return target;
      float side=Math.Abs(to.X*dir.Y-to.Y*dir.X);
      if(side>85)return target;
      float cap=side<34?Math.Max(0,(ahead-38)*.13f):Math.Max(6,ahead*.12f);
      return Math.Min(target,cap);
    }
  }

  public static partial class Host {
    delegate Vector2 RoadPoint(int road,float s,float lateral,out Vector2 tangent);
    static RoadPoint roadPoint;
    static FieldInfo blastX,blastZ,simClock,menuFlag;
    static readonly object alarmLock=new object();
    static readonly List<Incident> alarms=new List<Incident>();
    [ThreadStatic] static Incident[] nearby;
    [ThreadStatic] static double currentTime;
    static bool InGame(){return !(bool)online.GetValue(null)&&!(bool)menuFlag.GetValue(null);}
    public static void HearBlast(object __0,float __1,float __2){
      if(!InGame()||!(__1>0&&__2>0))return;
      var point=new Vector2((float)(double)blastX.GetValue(__0),(float)(double)blastZ.GetValue(__0));
      double now=(double)simClock.GetValue(null);
      lock(alarmLock){
        if(alarms.Exists(a=>now>=a.Start&&now-a.Start<1&&Vector2.DistanceSquared(point,a.Center)<100))return;
        if(alarms.Count>=12)alarms.RemoveAt(0);
        alarms.Add(new Incident(point,now,__2,tuning.Peds,tuning.Cars,tuning.Seconds));
      }
    }
    public static void SampleHazards(){
      currentTime=(double)simClock.GetValue(null);
      bool enabled=InGame();
      lock(alarmLock){
        if(!enabled)alarms.Clear();
        else alarms.RemoveAll(a=>currentTime<a.Start||currentTime-a.Start>tuning.Seconds);
        nearby=alarms.Count==0?null:alarms.ToArray();
      }
    }
    public static bool RunFromBlast(Vector2 point,int id,ref float x,ref float z){
      if(nearby==null)return false;
      // Pick the closest audible threat, leaving the aircraft direction untouched when none qualify.
      float best=float.MaxValue;
      for(int i=nearby.Length-1;i>=0;i--){
        var alarm=nearby[i];float d=Vector2.DistanceSquared(point,alarm.Center);
        if(d<best&&alarm.Flee(point,id,currentTime,ref x,ref z))best=d;
      }
      return best<float.MaxValue;
    }
    public static float ApproachSpeed(float speed,int road,float distance,float offset,int dir){
      if(nearby==null)return speed;
      Vector2 heading;var point=roadPoint(road,distance,offset,out heading);
      foreach(var a in nearby)speed=a.Limit(speed,point,heading*dir,currentTime);
      return speed;
    }
    static bool Number(CodeInstruction c,float value){return c.opcode==OpCodes.Ldc_R4&&(float)c.operand==value;}
    public static IEnumerable<CodeInstruction> CivilianAlarm(IEnumerable<CodeInstruction> instructions){
      var c=new List<CodeInstruction>(instructions);int hits=0;
      for(int i=0;i<c.Count;i++){
        if(i>0&&i+14<c.Count&&Local(c[i],37)&&Number(c[i+1],230)&&c[i+3].opcode==OpCodes.Ldsfld&&((FieldInfo)c[i+3].operand).Name=="inMenu"){
          // Reuse the game's existing run state, per-frame budget and obstacle-aware PickWay.
          int jump=c.FindIndex(i,14,x=>x.opcode==OpCodes.Blt_S);
          if(jump<0||!Number(c[jump-1],40))throw new InvalidDataException("Unknown flee branch");
          yield return new CodeInstruction(OpCodes.Ldloc,29);
          yield return new CodeInstruction(OpCodes.Ldloc,23);
          yield return new CodeInstruction(OpCodes.Ldloca,35);
          yield return new CodeInstruction(OpCodes.Ldloca,36);
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("RunFromBlast"));
          yield return new CodeInstruction(OpCodes.Brtrue,c[jump].operand);hits++;
        }
        yield return c[i];
      }
      if(hits!=1)throw new InvalidDataException("Unexpected pedestrian alarm site");
    }
    public static IEnumerable<CodeInstruction> TrafficAlarm(IEnumerable<CodeInstruction> instructions){
      var c=new List<CodeInstruction>(instructions);int hits=0;
      for(int i=0;i<c.Count;i++){
        yield return c[i];
        if(i+1<c.Count&&Local(c[i],7)&&Number(c[i+1],6.8f)){
          foreach(string n in new[]{"road","s","offset","dir"}){
            if(n=="offset"){yield return new CodeInstruction(OpCodes.Ldloc,6);continue;}
            yield return new CodeInstruction(OpCodes.Ldloca_S,(byte)0);
            yield return new CodeInstruction(OpCodes.Ldfld,c.Find(v=>v.opcode==OpCodes.Ldfld&&IsField(v,n)).operand);
          }
          yield return new CodeInstruction(OpCodes.Conv_I4);
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("ApproachSpeed"));hits++;
        }
      }
      if(hits!=1)throw new InvalidDataException("Unexpected traffic speed site");
    }
    static void BindAwareness(Type g,Harmony h,bool check){
      online=Field(g,"netOn",typeof(bool));
      var blast=g.GetMethod("Blast",Any);var pos=blast.GetParameters()[0].ParameterType;
      StaticVoid(g,"Blast",pos,typeof(float),typeof(float),typeof(float));
      blastX=Field(pos,"x",typeof(double));blastZ=Field(pos,"z",typeof(double));
      simClock=Field(g,"simT",typeof(double));menuFlag=Field(g,"inMenu",typeof(bool));
      var people=StaticVoid(g,"LocalsDraw",typeof(float));
      var cars=StaticVoid(g,"Drive",typeof(int),typeof(float));
      var move=StaticVoid(g,"MoveTraffic",typeof(float));
      var road=g.GetMethod("RoadAt",Any);
      var locals=people.GetMethodBody().LocalVariables;
      if(locals[29].LocalType.AssemblyQualifiedName!=typeof(Vector2).AssemblyQualifiedName||
        locals[23].LocalType.FullName!="System.Int32"||locals[35].LocalType.FullName!="System.Single"||
        locals[36].LocalType.FullName!="System.Single")throw new InvalidDataException("Unknown pedestrian layout");
      new List<CodeInstruction>(CivilianAlarm(InspectInstructions(people)));
      new List<CodeInstruction>(TrafficAlarm(InspectInstructions(cars)));
      if(!check){
        roadPoint=(RoadPoint)Delegate.CreateDelegate(typeof(RoadPoint),road);
        h.Patch(blast,postfix:new HarmonyMethod(typeof(Host),"HearBlast"));
        h.Patch(move,prefix:new HarmonyMethod(typeof(Host),"SampleHazards"));
        h.Patch(people,prefix:new HarmonyMethod(typeof(Host),"SampleHazards"),transpiler:new HarmonyMethod(typeof(Host),"CivilianAlarm"));
        h.Patch(cars,transpiler:new HarmonyMethod(typeof(Host),"TrafficAlarm"));
      }
      Log("Smarter NPC AI | "+tuning.Summary(false)+(check?" checked":" active"));
    }
  }
}

