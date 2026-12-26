using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;

namespace HLML {
  public sealed class Boost {
    public double Extra;
    public double Rate=100;
    public static double Parse(string text){
      double v;
      if(!double.TryParse(text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out v)||
         double.IsNaN(v)||double.IsInfinity(v)||v<=0)throw new FormatException("Enter a positive, finite increase per second.");
      return v;
    }
    public float Adjust(float key,float dt,bool full){
      if(!full){Extra=0;return key;}
      if(key==0||!(dt>0)||float.IsInfinity(dt))return key;
      if(key<0&&Extra==0)return key;
      double next=Extra+(key>0?1:-1)*dt*(Rate/100.0);
      if(!double.IsInfinity(next)&&!double.IsNaN(next))Extra=Math.Max(0,next);
      return 0;
    }
    public float Force(float stock,float peak){
      if(Extra<=0||stock<0||peak<=0)return stock;
      double v=stock+peak*Extra;
      return v>float.MaxValue||double.IsNaN(v)?stock:(float)v;
    }
    public string Label(){
      double percentage=100+100*Extra;
      return percentage<1000000?percentage.ToString("0",CultureInfo.InvariantCulture)+"%":
        (1+Extra).ToString("0.##E+0",CultureInfo.InvariantCulture)+"x";
    }
  }

  public static partial class Host {
    static readonly Boost boost=new Boost();
    static readonly Dictionary<object,float> peaks=new Dictionary<object,float>();
    static FieldInfo craft,lever,reverse,autoThrottle,heli,running;
    static object boosted;
    static bool OverdriveAllowed(object c){
      if(c==null||(bool)online.GetValue(null)||(bool)heli.GetValue(null)||(bool)reverse.GetValue(c)||(bool)autoThrottle.GetValue(c))return false;
      var levers=(float[])lever.GetValue(c);
      return levers!=null && levers.Length>=2 && levers[0]>=1 && levers[1]>=1;
    }
    static void ClearBoost(){boost.Extra=0;peaks.Clear();boosted=null;}
    public static float ExtraInput(float key,object c,float dt,int left,int right){
      if(!Object.ReferenceEquals(boosted,c)||!OverdriveAllowed(c)||left!=right){
        ClearBoost();
        if(!OverdriveAllowed(c)||left!=right)return key;
        boosted=c;
      }
      var result=boost.Adjust(key,dt,true);
      if(boost.Extra<=0)peaks.Clear();
      return result;
    }
    public static float ExtraForce(object engine,float stock){
      if(boost.Extra<=0)return stock;
      if(!Object.ReferenceEquals(boosted,craft.GetValue(null))||!OverdriveAllowed(boosted)){ClearBoost();return stock;}
      if(engine==null||!(bool)running.GetValue(engine)||stock<0){if(engine!=null)peaks.Remove(engine);return stock;}
      float peak;
      if(!peaks.TryGetValue(engine,out peak)||stock>peak)peaks[engine]=peak=stock;
      return boost.Force(stock,peak);
    }
    public static string ThrottleText(){
      return boost.Extra>0&&Object.ReferenceEquals(boosted,craft.GetValue(null))&&OverdriveAllowed(boosted)?boost.Label():"THROTTLE";
    }
    static bool IsField(CodeInstruction c,string name){
      return c.opcode==OpCodes.Ldfld && c.operand is FieldInfo && ((FieldInfo)c.operand).Name==name;
    }
    static bool LocalAt(CodeInstruction c,int index){
      if(c.opcode!=OpCodes.Ldloc_S&&c.opcode!=OpCodes.Ldloc)return false;
      var info=c.operand as LocalVariableInfo;
      return (info!=null?info.LocalIndex:Convert.ToInt32(c.operand))==index;
    }
    public static IEnumerable<CodeInstruction> PowerKeys(IEnumerable<CodeInstruction> instructions){
      var list=new List<CodeInstruction>(instructions);
      int hits=0;
      for(int i=0;i<list.Count;i++){
        var c=list[i];yield return c;
        if(!LocalAt(c,12)||i+5>=list.Count||list[i+1].opcode!=OpCodes.Ldc_R4||
          (float)list[i+1].operand!=0||list[i+2].opcode!=OpCodes.Beq||list[i+3].opcode!=OpCodes.Ldloc_0||
          !IsField(list[i+4],"autoThr"))continue;
        hits++;
        yield return new CodeInstruction(OpCodes.Ldloc_0);
        yield return new CodeInstruction(OpCodes.Ldarg_0);
        yield return new CodeInstruction(OpCodes.Ldloc_S,(byte)13);
        yield return new CodeInstruction(OpCodes.Ldloc_S,(byte)14);
        yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("ExtraInput"));
        yield return new CodeInstruction(OpCodes.Dup);
        yield return new CodeInstruction(OpCodes.Stloc_S,c.operand);
      }
      if(hits!=1)throw new InvalidDataException("Throttle input layout changed");
    }
    public static IEnumerable<CodeInstruction> PowerForce(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod){
      int hits=0;
      foreach(var c in instructions){
        if(!IsField(c,"thrust")){yield return c;continue;}
        var f=(FieldInfo)c.operand;
        if(f.DeclaringType.IsValueType||f.FieldType!=typeof(float))throw new InvalidDataException("Unknown engine type");
        if(running==null)running=Field(f.DeclaringType,"run",typeof(bool));
        if(running.DeclaringType!=f.DeclaringType)throw new InvalidDataException("Engine layout mismatch");
        var dup=new CodeInstruction(OpCodes.Dup);dup.labels.AddRange(c.labels);c.labels.Clear();
        yield return dup;yield return c;
        yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("ExtraForce"));hits++;
      }
      if(hits!=(__originalMethod.Name=="TailPush"?1:2))throw new InvalidDataException("Thrust sites changed");
    }
    public static IEnumerable<CodeInstruction> PowerHud(IEnumerable<CodeInstruction> instructions){
      int hits=0;
      foreach(var c in instructions){
        if(c.opcode==OpCodes.Ldstr&&(string)c.operand=="THROTTLE"){
          c.opcode=OpCodes.Call;c.operand=typeof(Host).GetMethod("ThrottleText");hits++;
        }
        yield return c;
      }
      if(hits!=1)throw new InvalidDataException("Throttle HUD layout changed");
    }
    static void BindSpeed(Type g,Harmony h,bool check){
      craft=Field(g,"ac",null);heli=Field(g,"heli",typeof(bool));
      var ct=craft.FieldType;if(ct.IsValueType)throw new InvalidDataException("Unexpected aircraft type");
      lever=Field(ct,"thr",typeof(float[]));reverse=Field(ct,"rev",typeof(bool));autoThrottle=Field(ct,"autoThr",typeof(bool));
      boost.Rate=Studio.Rate();
      var k=StaticVoid(g,"PilotKeys",typeof(float));var a=StaticVoid(g,"AirLoads");var t=StaticVoid(g,"TailPush");var u=StaticVoid(g,"FlightHud",typeof(float));
      var locals=k.GetMethodBody().LocalVariables;
      if(locals.Count<15||locals[0].LocalType!=ct||locals[12].LocalType!=typeof(float)||locals[13].LocalType!=typeof(bool)||locals[14].LocalType!=typeof(bool))
        throw new InvalidDataException("Throttle locals changed");
      new List<CodeInstruction>(PowerKeys(InspectInstructions(k)));
      new List<CodeInstruction>(PowerForce(InspectInstructions(a),a));
      new List<CodeInstruction>(PowerForce(InspectInstructions(t),t));
      new List<CodeInstruction>(PowerHud(InspectInstructions(u)));
      if(!check){
        h.Patch(k,transpiler:new HarmonyMethod(typeof(Host),"PowerKeys"));
        h.Patch(a,transpiler:new HarmonyMethod(typeof(Host),"PowerForce"));
        h.Patch(t,transpiler:new HarmonyMethod(typeof(Host),"PowerForce"));
        h.Patch(u,transpiler:new HarmonyMethod(typeof(Host),"PowerHud"));
      }
      Log("Unlimited Speed | input, HUD and 3 force sites "+(check?"checked":"installed")+" | +"+boost.Rate+"%/s");
    }
  }
  sealed class SpeedWindow:StudioWindow {
    public SpeedWindow(){
      Setup("HLML   /   Unlimited Speed",620,396);
      TextAt(this,"Unlimited Speed",23,14,380,46,19,white,true);
      var toggle=new CheckBox{Bounds=new Rectangle(476,22,122,32),Text="Enabled",ForeColor=aqua,Checked=Studio.LoadMode()[2]};Controls.Add(toggle);
      var box=Box(24,78,572,104);
      TextAt(box,"THROTTLE ABOVE 100%",16,8,325,29,9,aqua,true);
      TextAt(box,"Extra percentage points per second",16,42,340,36,11,white,false);
      string initial;try{initial=Studio.Rate().ToString("R",CultureInfo.InvariantCulture);}catch(FormatException){initial="100";}
      var rate=new TextBox{Bounds=new Rectangle(365,40,182,34),Text=initial,BackColor=bg,ForeColor=white,Font=new Font("Segoe UI",14)};box.Controls.Add(rate);
      TextAt(this,"Hold throttle up past full power to keep increasing thrust. Hold throttle down to return to 100%, then continue normally. Watch the throttle label in the flight HUD.",24,192,572,74,10,white,false);
      status=TextAt(this,"Fixed-wing, single-player only. Extreme thrust can break the aircraft or destabilize the simulation.",24,264,572,52,10,muted,false);
      ButtonAt(this,"Cancel",246,329,128,42,Close);
      var save=ButtonAt(this,"Save and return",386,329,210,42,delegate{
        var state=Studio.LoadMode();Home.SaveMode(state[0],state[1],toggle.Checked,Boost.Parse(rate.Text),state[3],state[4]);Close();
      });save.BackColor=aqua;save.ForeColor=bg;
    }
  }
}
