using System;
using System.IO;
using System.Reflection;
using System.Globalization;
using System.Text;
namespace HLML {
  public static partial class Host {
    static FieldInfo live,livePlan,liveUnits,liveClock,vehicleState,vehicleRole;
    static object lastCrew;
    static float lastTime=-1;
    static int cooldown;
    static bool telemetryError;
    static MethodInfo BindTelemetry(Type g){
      live=Field(g,"crew",null);
      var ct=live.FieldType;
      livePlan=Field(ct,"plan",kind.DeclaringType);
      liveClock=Field(ct,"t",typeof(float));
      liveUnits=Field(ct,"u",null);
      var item=liveUnits.FieldType.GetElementType();
      vehicleState=Field(item,"state",typeof(byte));
      vehicleRole=Field(item,"kind",typeof(byte));
      var tick=g.GetMethod("CrewTick",Any);
      if(tick==null||!tick.IsStatic||tick.ReturnType!=typeof(void)||tick.GetParameters().Length!=1||
          tick.GetParameters()[0].ParameterType!=typeof(float))throw new InvalidDataException("Unknown crew update.");
      return tick;
    }
    // Snapshot one tick per simulated second. No changes to unit state.
    public static void SampleCrew(){
      if(telemetryError||--cooldown>0)return;
      cooldown=20;
      try{
        if((bool)online.GetValue(null))return;
        object c=live.GetValue(null);
        if(c==null)return;
        var plan=livePlan.GetValue(c);
        if(plan==null||!Active(plan))return;
        var arr=liveUnits.GetValue(c) as Array;
        if(arr==null)return;
        float clock=(float)liveClock.GetValue(c);
        bool newRun=!Object.ReferenceEquals(c,lastCrew)||clock<lastTime;
        lastCrew=c; lastTime=clock;
        int waiting=0,driving=0,scene=0,leaving=0,other=0,air=0;
        foreach(object v in arr){
          byte role=(byte)vehicleRole.GetValue(v);
          if(role==6&&(byte)vehicleState.GetValue(v)>0&&(byte)vehicleState.GetValue(v)<4)air++;
          if(role>3)continue;
          switch((byte)vehicleState.GetValue(v)){
            case 0:waiting++;break; case 1:driving++;break; case 2:scene++;break;
            case 3:case 4:leaving++;break;default:other++;break;
          }
        }
        var counts=String.Format("Waiting {0}   /   En route {1}   /   On scene {2}   /   Returning or done {3}   /   Helicopters active {4}",waiting,driving,scene,leaving,air);
        if(newRun||counts!=previous){
          previous=counts; Log(String.Format("[Fleet {0:0}s] {1}",clock,counts));
        }
      }catch(Exception e){telemetryError=true;Log("Fleet monitor stopped: "+e.Message);}
    }
    static string previous;
  }
}
