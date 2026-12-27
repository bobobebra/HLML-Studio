using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Windows.Forms;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    const BindingFlags Any = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    internal const string Updated="FAC2F2467716233199DF9462EBE9754B6975726B15BC6CD40F61AD1E35511D6F";
    internal static bool Supports(string hash){return hash==Supported||hash==Updated;}
    static bool updated;
    internal const string Supported="42F9FC728B23A2293646B4CB9C977C88F16AF0EC8F3B7E3BBF2287B0E64C35C8";
    static FieldInfo online,kind,island,sea,foot,none,units,unitKind,unitWait;
    static ResponseControl mod;

    static readonly object gate=new object();
    static string journal;
    static void Log(string text){
      try{lock(gate) File.AppendAllText(journal,DateTime.Now.ToString("HH:mm:ss")+" "+text+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static FieldInfo Field(Type t,string n,Type expected){
      var f=t.GetField(n,Any);
      if(f==null || (expected!=null && f.FieldType!=expected && !(t.Assembly.ReflectionOnly && f.FieldType.AssemblyQualifiedName==expected.AssemblyQualifiedName)))throw new InvalidDataException("Unknown field "+t.FullName+"."+n+" ("+(f==null?"missing":f.FieldType.AssemblyQualifiedName)+")");
      return f;
    }
    static bool Active(object plan) {
      return !(bool)online.GetValue(null) && (int)kind.GetValue(plan)==1 &&
        !(bool)none.GetValue(plan) && !(bool)island.GetValue(plan) &&
        !(bool)sea.GetValue(plan) && !(bool)foot.GetValue(plan);
    }
    public static int More(int vanilla,object plan,int role){
      if(!Active(plan))return vanilla;
      return mod.Target(role,vanilla);
    }
    public static float Faster(float seconds,object plan){
      if(!Active(plan)||seconds<=0)return seconds;
      float d=mod.Delay(seconds);
      return float.IsNaN(d)||float.IsInfinity(d)?seconds:Math.Max(0,d);
    }
    public static void Planned(object __0){
      try {
        if(!Active(__0)){Log("Native plan retained (online, standby, disabled or special terrain).");return;}
        activeRoutes=null;
        int[] byType=new int[9];int total=0;float last=0;
        foreach(object u in (IEnumerable)units.GetValue(__0)){
          int k=Convert.ToInt32(unitKind.GetValue(u)); if(k>=0&&k<byType.Length)byType[k]++;
          last=Math.Max(last,(float)unitWait.GetValue(u));total++;
        }
        Log(String.Format("Plan built | total={0} fire={1} ambulances={2} police={3} helicopters={4} others={5} maxDispatchWait={6:F2}s",
          total,byType[0]+byType[1],byType[2],byType[3],byType[6],total-byType[0]-byType[1]-byType[2]-byType[3]-byType[6],last));
      }catch(Exception e){Log("Plan report unavailable: "+e.Message);}
    }
    // Guard each insertion by the exact build, local slots and instruction shapes.
    static bool Local(CodeInstruction c,int n){
      if(c.opcode!=OpCodes.Ldloc_S && c.opcode!=OpCodes.Ldloc)return false;
      var loc=c.operand as LocalVariableInfo;
      return (loc==null?Convert.ToInt32(c.operand):loc.LocalIndex)==n;
    }
    public static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions){
      var code=new List<CodeInstruction>(instructions);
      int prepare=updated?3303:2881, air=updated?2477:2055;
      int frame=updated?196:173, unit=updated?180:164, rescue=updated?125:109;
      int[] limits=updated?new[]{1686,1999,2133}:new[]{1264,1577,1711};
      int[] counters=updated?new[]{78,92,103}:new[]{61,76,87};
      int[] waits=updated?new[]{3376,3488,3526}:new[]{2954,3066,3104};
      int[] kinds=updated?new[]{1651,1955,2108}:new[]{1229,1533,1686};
      var tags=new[]{OpCodes.Ldc_I4_0,OpCodes.Ldc_I4_2,OpCodes.Ldc_I4_3};
      if(code.Count<=waits[2])throw new InvalidDataException("Incomplete planner");
      for(int j=0;j<3;j++){
        int i=limits[j];
        var tag=code[kinds[j]];
        var field=tag.operand as FieldInfo;
        if(tag.opcode!=OpCodes.Stfld||field==null||field.Name!="kind"||code[kinds[j]-1].opcode!=tags[j])
          throw new InvalidDataException("Planner vehicle type mismatch at "+kinds[j]);
        if(!Local(code[i-1],counters[j])||!Local(code[i],(updated?67:50)+j)||code[i+1].opcode!=OpCodes.Blt)
          throw new InvalidDataException("Planner count mismatch "+i);
        var store=code[waits[j]];
        if(store.opcode!=OpCodes.Stfld || !unitWait.Equals(store.operand))
          throw new InvalidDataException("Planner delay mismatch "+waits[j]);
      }
      if(!Local(code[prepare],frame)||!IsField(code[prepare+1],"P")||!IsField(code[prepare+2],"u")||!MethodCall(code[prepare+10],"Sort")||
         code[air].opcode!=OpCodes.Stloc_S||!Local(new CodeInstruction(OpCodes.Ldloc_S,code[air].operand),rescue)||
         !Local(code[prepare+44],unit)||!IsField(code[prepare+45],"kind"))throw new InvalidDataException("Dispatch layout changed");
      var result=new List<CodeInstruction>();
      for(int i=0;i<code.Count;i++){
        var c=code[i];
        if(i==prepare){
          var plan=new CodeInstruction(OpCodes.Ldarg_0);
          plan.labels.AddRange(c.labels);c.labels.Clear();
          result.Add(plan);result.Add(new CodeInstruction(c.opcode,c.operand));
          result.Add(new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("PrepareRoutes")));
        }
        if(Array.IndexOf(waits,i)>=0){
          // A branch can target the store directly. Keep the helper on that path too.
          var plan=new CodeInstruction(OpCodes.Ldarg_0);
          plan.labels.AddRange(c.labels); c.labels.Clear();
          result.Add(plan);
          result.Add(new CodeInstruction(OpCodes.Ldloc_S,code[prepare+44].operand));
          result.Add(new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("Departure")));
        }
        result.Add(c);
        if(i==air){
          result.Add(new CodeInstruction(OpCodes.Ldloc_S,c.operand));
          result.Add(new CodeInstruction(OpCodes.Ldarg_0));
          result.Add(new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("RescueCount")));
          result.Add(new CodeInstruction(OpCodes.Stloc_S,c.operand));
        }
        int index=Array.IndexOf(limits,i);
        if(index>=0){
          result.Add(new CodeInstruction(OpCodes.Ldarg_0));
          result.Add(new CodeInstruction(OpCodes.Ldc_I4,index+1));
          result.Add(new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("More")));
        }
      }
      return result;
    }
    static void BindResponse(Type g,Harmony harmony,bool check){
        var planner=g.GetMethod("PlanCrash",Any);
        if(planner==null||!planner.IsStatic||planner.GetParameters().Length<1||planner.GetParameters()[0].ParameterType.IsValueType)
          throw new InvalidDataException("Unknown planner signature");
        Type p=planner.GetParameters()[0].ParameterType;
        online=Field(g,"netOn",typeof(bool));
        kind=Field(p,"kind",typeof(int)); island=Field(p,"isl",typeof(bool));
        sea=Field(p,"sea",typeof(bool)); foot=Field(p,"onFoot",typeof(bool));none=Field(p,"none",typeof(bool));
        units=Field(p,"u",null);
        Type u=units.FieldType.GetGenericArguments()[0];
        unitKind=Field(u,"kind",typeof(int));unitWait=Field(u,"delay",typeof(float));
        var tick=BindTelemetry(g);
        mod=new ResponseControl();mod.Configure(Settings.FileName);
        Log("Response Control | "+mod.Summary);
        var original=InspectInstructions(planner);
        BindRoads(g,((FieldInfo)original[updated?3304:2882].operand).DeclaringType,u);
        if(new List<CodeInstruction>(Rewrite(original)).Count!=original.Count+25)throw new InvalidDataException("Unexpected instruction count");
        BindGate(g,u,harmony,check);

        BindVehicleDrawing(g,harmony,check);
        if(!check){
          harmony.Patch(planner,transpiler:new HarmonyMethod(typeof(Host),"Rewrite"),postfix:new HarmonyMethod(typeof(Host),"Planned"));
          harmony.Patch(tick,postfix:new HarmonyMethod(typeof(Host),"SampleCrew"));
        }
        Log("PlanCrash | 3 ground counts, rescue air support, road planner and 3 delay sites "+(check?"checked":"installed"));
    }
    internal static int Run(bool check,string game){

      string dir=AppDomain.CurrentDomain.BaseDirectory;
      Directory.SetCurrentDirectory(dir);
      journal=Path.Combine(dir,check?"BuildCheck.log":"Studio.log");
      try {
        Log("HLML Studio 0.12.4 "+(check?"offline inspection":"launcher"));
        game=Path.GetFullPath(game);
        Assembly app;
        using(var held=File.OpenRead(game)){
        string fingerprint=Portable.Hash(game);
        if(!Supports(fingerprint))throw new InvalidDataException("Different Hard Landing build. No hooks applied.");
        updated=fingerprint==Updated;
        Log("Hard Landing "+fingerprint.Substring(0,12)+" | "+(updated?"24":"22")+" aircraft slots");
        if(!Environment.Is64BitProcess)throw new InvalidOperationException("64-bit launcher required.");
        if(check){
          AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve+=delegate(object sender,ResolveEventArgs args){return Assembly.ReflectionOnlyLoad(args.Name);};
          app=Assembly.ReflectionOnlyLoadFrom(game);
        }else if(updated){
          // This build may carry an Internet zone mark. No global policy changes.
          // Require a local user decision on each launch of the exact supported file.
          if(new Uri(game).IsUnc)throw new IOException("Please select a locally installed game.");
          string prompt="Run this unsigned Hard Landing build with mods for this session?\r\n\r\n"+game+
            "\r\nSHA-256\r\n"+fingerprint+"\r\n\r\nThis will run the downloaded game with your Windows account permissions. "+
            "The build check only confirms compatibility. Choose Yes only if you trust the source.";
          if(MessageBox.Show(prompt,"HLML   /   Trust this game for one session?",MessageBoxButtons.YesNo,
              MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
            Log("Modded launch cancelled before loading the game.");return 0;
          }
          app=Assembly.UnsafeLoadFrom(game);
        }else app=Assembly.LoadFrom(game);
        }
        Type g=app.EntryPoint.DeclaringType;
        var init=BindMesh(g);
        var originalSkin=InspectInstructions(init);
        if(new List<CodeInstruction>(Exterior(originalSkin)).Count!=originalSkin.Count+3)throw new InvalidDataException("Unknown skin layout");
        var mode=Studio.LoadMode();
        if(mode[0]||check){
          design=Aircraft.Load(Studio.Current);
          if(!updated && design.Slot>=22 && mode[0])throw new InvalidDataException("Choose a donor available on the 22-aircraft game build.");
          Log("Aircraft: "+design.Name+" | select "+Aircraft.Slots[design.Slot]+" | "+design.Tri.Count/3+" custom triangles");
        }
        var harmony=new Harmony("local.hlml.studio.012");
        if(check)BindLabels(g,harmony,true);

        tuning=Tuning.Load();
        if(tuning.ReportCopy||check)BindReportCopy(g,harmony,check);
        if(mode[1]||check)BindAwareness(g,harmony,check);
        if(mode[4]||check){BindEffects(g,harmony,check);BindVolumes(g,harmony,check);}
        if(mode[2]||check)BindSpeed(g,harmony,check);
        if(mode[3]||check)BindResponse(g,harmony,check);
        if(check){
          Log("OK: 3 exterior assembly sites. Mesh, throttle, dispatch and render checks passed. Offline checks only. Game entry point not invoked.");return 0;
        }
        if(mode[0]){
          harmony.Patch(init,transpiler:new HarmonyMethod(typeof(Host),"Exterior"));
          BindLabels(g,harmony,false);
          Log("InitSkin hook installed. Waiting for donor aircraft.");
        }
        Directory.SetCurrentDirectory(Path.GetDirectoryName(game));
        object rc=app.EntryPoint.Invoke(null,new object[]{new string[0]});
        return rc is int?(int)rc:0;
      } catch(Exception ex) {
        Log(ex.GetBaseException().ToString());
        if(!check)MessageBox.Show("See Studio.log beside HLML.exe.\n"+ex.GetBaseException().Message,"HLML Studio");
        return 1;
      }
    }
  }
}



