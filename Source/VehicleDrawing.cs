using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Numerics;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    static FieldInfo vehicles,wheels,turrets,rotor,tailRotor,disc,batchCount,batchCapacity;
    static readonly int[] requests=new int[4];
    static long nextSample;
    static string lastCounts;
    static bool sampling;
    // Each Inst owns both its CPU transforms and GPU buffer. Increase the constructor
    // arguments before either allocation. Do not edit the live cap or replace GPU handles.
    static int Capacity(int original,long extra){
      long total=original+extra;
      if(total<original||total>int.MaxValue/64)throw new FormatException("This fleet exceeds the game renderer's 32-bit buffer size. Reduce the vehicle counts.");
      return (int)total;
    }
    public static void ValidateFleet(Settings s){
      Capacity(190,8L*s.Total);
      Capacity(3,s.Helicopters);
      if((s.Total+s.Helicopters)*((double)s.DepartureGap)>float.MaxValue/2)throw new FormatException("Gap is too large for the simulation clock.");
      if(s.Total+s.Helicopters>short.MaxValue)throw new FormatException("The game uses signed 16-bit vehicle IDs. Reduce the fleet total.");
    }
    public static int VehicleSlots(int original,int kindId){
      if(kindId==6)return AirSlots(original);
      if(kindId<0||kindId>3)return original;
      return Capacity(original,mod.settings.Counts[kindId<2?0:kindId-1]);
    }
    public static int AirSlots(int original){return Capacity(original,mod.settings.Helicopters);}
    public static int WheelSlots(int original){return Capacity(original,8L*mod.settings.Total);}
    public static int TurretSlots(int original){return Capacity(original,mod.settings.Counts[0]);}
    static bool StaticStore(CodeInstruction c,FieldInfo target){
      return c.opcode==OpCodes.Stsfld && target.Equals(c.operand);
    }
    static bool MethodCall(CodeInstruction c,string name){
      var m=c.operand as MethodInfo;
      return (c.opcode==OpCodes.Call||c.opcode==OpCodes.Callvirt)&&m!=null&&m.Name==name;
    }
    public static IEnumerable<CodeInstruction> VehicleBuffers(IEnumerable<CodeInstruction> instructions){
      var list=new List<CodeInstruction>(instructions);
      int bodies=0,wheel=0,turret=0,air=0;
      for(int i=0;i<list.Count;i++){
        var c=list[i];yield return c;
        if(i>=9&&i+2<list.Count&&c.opcode==OpCodes.Ldelem_I4&&list[i-1].opcode==OpCodes.Ldloc_1&&
           list[i-2].opcode==OpCodes.Ldloc_0&&list[i-9].opcode==OpCodes.Ldsfld&&vehicles.Equals(list[i-9].operand)&&
           MethodCall(list[i-6],"UnitGeo")&&MethodCall(list[i-5],"MakeMesh")&&list[i+1].opcode==OpCodes.Newobj&&
           ((ConstructorInfo)list[i+1].operand).DeclaringType==vehicles.FieldType.GetElementType()&&list[i+2].opcode==OpCodes.Stelem_Ref){
          yield return new CodeInstruction(OpCodes.Ldloc_1);
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("VehicleSlots"));bodies++;
        }
        if(c.opcode==OpCodes.Ldc_I4_3&&i+2<list.Count&&list[i+1].opcode==OpCodes.Newobj&&StaticStore(list[i+2],disc)){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("AirSlots"));air|=4;
        }
        if(c.opcode==OpCodes.Ldc_I4_3&&i+3<list.Count&&MethodCall(list[i+2],"Invoke")&&
           (StaticStore(list[i+3],rotor)||StaticStore(list[i+3],tailRotor))){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("AirSlots"));
          air|=StaticStore(list[i+3],rotor)?1:2;
        }
        if(i+3>=list.Count||list[i+1].opcode!=OpCodes.Ldc_I4_1||!MethodCall(list[i+2],"Invoke"))continue;
        if(StaticStore(list[i+3],wheels)&&c.opcode==OpCodes.Ldc_I4&&(int)c.operand==190){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("WheelSlots"));wheel++;
        }
        if(StaticStore(list[i+3],turrets)&&c.opcode==OpCodes.Ldc_I4_8){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("TurretSlots"));turret++;
        }
      }
      if(bodies!=1||wheel!=1||turret!=1||air!=7)throw new InvalidDataException("Unexpected vehicle allocator layout: "+bodies+"/"+wheel+"/"+turret);
    }
    static int Value(FieldInfo f,object batch){return batch==null?0:(int)f.GetValue(batch);}
    static string BufferReport(object batch){
      return Value(batchCount,batch)+"/"+Value(batchCapacity,batch);
    }
    public static void SampleBegin(){
      sampling=false;
      long now=DateTime.UtcNow.Ticks;
      if(now<nextSample)return;
      nextSample=now+TimeSpan.TicksPerSecond;
      if((bool)online.GetValue(null))return;
      Array.Clear(requests,0,requests.Length);sampling=true;
    }
    public static void VehicleRequested(int __0){
      if(sampling&&(uint)__0<4)requests[__0]++;
    }
    public static void SampleEnd(){
      if(!sampling)return;sampling=false;
      try{
        Array groups=vehicles.GetValue(null) as Array;
        if(groups==null||groups.Length<4||groups.GetValue(0)==null)return;
        int all=0,accepted=0,missing=0;
        var entries=new string[4];
        for(int i=0;i<4;i++){
          object group=groups.GetValue(i);
          int n=Value(batchCount,group);
          all+=requests[i];accepted+=n;
          missing+=Math.Max(0,requests[i]-n);
          entries[i]=requests[i]+"/"+BufferReport(group);
        }
        string counts="requested="+all+" batched="+accepted+" missing="+missing+
          " | requested/used/capacity fireA="+entries[0]+" fireB="+entries[1]+" ambulance="+entries[2]+" police="+entries[3]+
          " | wheels="+BufferReport(wheels.GetValue(null))+" turrets="+BufferReport(turrets.GetValue(null))+" helicopters="+(groups.Length>6?BufferReport(groups.GetValue(6)):"n/a");
        if(counts!=lastCounts){lastCounts=counts;Log("Vehicle render | "+counts);}
      }catch(Exception e){nextSample=long.MaxValue;Log("Vehicle render telemetry stopped: "+e.Message);}
    }
    static void BindVehicleDrawing(Type g,Harmony h,bool check){
      ValidateFleet(mod.settings);
      var setup=StaticVoid(g,"InitCrewLook");
      vehicles=Field(g,"unI",null);var inst=vehicles.FieldType.GetElementType();
      if(inst==null||inst.IsValueType)throw new InvalidDataException("Unknown vehicle batch class");
      wheels=Field(g,"wheelI",inst);turrets=Field(g,"turretI",inst);
      rotor=Field(g,"rotorI",inst);tailRotor=Field(g,"tailRotI",inst);disc=Field(g,"discI",inst);
      batchCount=Field(inst,"n",typeof(int));batchCapacity=Field(inst,"cap",typeof(int));
      var draw=StaticVoid(g,"CrewDraw",typeof(float));
      var unit=StaticVoid(g,"DrawUnit",typeof(int),typeof(Vector3),typeof(Vector3),typeof(Vector3),typeof(float),typeof(float),typeof(float),typeof(bool),typeof(int),typeof(float),typeof(bool));
      var source=InspectInstructions(setup);
      if(new List<CodeInstruction>(VehicleBuffers(source)).Count!=source.Count+7)
        throw new InvalidDataException("Vehicle constructor count changed");
      if(!check){
        h.Patch(setup,transpiler:new HarmonyMethod(typeof(Host),"VehicleBuffers"));
        h.Patch(draw,prefix:new HarmonyMethod(typeof(Host),"SampleBegin"),postfix:new HarmonyMethod(typeof(Host),"SampleEnd"));
        h.Patch(unit,prefix:new HarmonyMethod(typeof(Host),"VehicleRequested"));
      }
      Log("Vehicle buffers "+(check?"checked":"installed")+" | fire types="+VehicleSlots(6,0)+"/"+VehicleSlots(6,1)+" ambulance="+VehicleSlots(10,2)+" police="+VehicleSlots(6,3)+" wheels="+WheelSlots(190)+" turrets="+TurretSlots(8)+" helicopters/rotors="+AirSlots(3));
    }
  }
}
