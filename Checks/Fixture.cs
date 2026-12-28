using System;
using System.IO; using System.Reflection.Emit;
using System.Drawing;
using System.Reflection;
using System.Collections.Generic;
using System.Numerics;
using HLML;
using HarmonyLib;
public class Fixture {
 public struct Vertex {public Vector3 p,n;public Vector2 t;public uint c,w;public ushort k0,k1,k2,k3,cell,q;}
 public class Mesh {public List<Vertex> v=new List<Vertex>();public List<int> i=new List<int>();}
 public static Mesh sk;
 public static bool netOn;
 public static int plane;
 public static int nativeCount;
 static void BuildOutside() { 
   var m=new Mesh();
   for(int i=0;i<8;i++){
     m.v.Add(new Vertex{p=new Vector3(i%2==0?1:-1,i%4==0?1:-1,i<4?16:-21),n=Vector3.UnitY,t=Vector2.Zero,w=255,k0=(ushort)i,cell=65535});
   }
   m.i.AddRange(new[]{0,1,2,2,1,3}); sk=m;
 }
 static void BuildOutsideProp(){ BuildOutside(); }
 static void BuildOutsideFtr(){ BuildOutside(); }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public static void InitSkin(){
   if(plane==1)BuildOutsideProp();else if(plane==2)BuildOutsideFtr();else BuildOutside();
   nativeCount=sk.i.Count;
 }
 static void Assert(bool b,string text){if(!b)throw new Exception(text);}
 public class TestPlane { public float[] thr={1,1}; public bool autoThr,rev; }
 public class Motor {public bool run=true;public float thrust=12;}
 public static TestPlane ac=new TestPlane();
 public static bool heli;
 public static Motor motor=new Motor();
 static float sum;
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public static void AirLoads(){sum=motor.thrust+motor.thrust;}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public static void TailPush(){sum=motor.thrust;}
 static Func<float,float> TestKeys(Harmony h){
   // A compiled mock with the same local types and branch used by PilotKeys.
   var asm=AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("KeyMock"),AssemblyBuilderAccess.Run);
   var builder=asm.DefineDynamicModule("Keys").DefineType("Keys",TypeAttributes.Public);
   var m=builder.DefineMethod("Sample",MethodAttributes.Public|MethodAttributes.Static,typeof(float),new[]{typeof(float)});
   var b=m.GetILGenerator();
   for(int i=0;i<15;i++)b.DeclareLocal(i==0?typeof(TestPlane):i==12?typeof(float):typeof(bool));
   var ret=b.DefineLabel();
   b.Emit(OpCodes.Ldsfld,typeof(Fixture).GetField("ac"));b.Emit(OpCodes.Stloc_0);
   b.Emit(OpCodes.Ldc_R4,1f);b.Emit(OpCodes.Stloc_S,(byte)12);
   b.Emit(OpCodes.Ldloc_S,(byte)12);b.Emit(OpCodes.Ldc_R4,0f);b.Emit(OpCodes.Beq,ret);
   b.Emit(OpCodes.Ldloc_0);b.Emit(OpCodes.Ldfld,typeof(TestPlane).GetField("autoThr"));b.Emit(OpCodes.Pop);
   b.MarkLabel(ret);b.Emit(OpCodes.Ldloc_S,(byte)12);b.Emit(OpCodes.Ret);
   var method=builder.CreateType().GetMethod("Sample");
   h.Patch(method,transpiler:new HarmonyMethod(typeof(Host),"PowerKeys"));
   return (Func<float,float>)Delegate.CreateDelegate(typeof(Func<float,float>),method);
 }

 static void FeatureTests(){
   var flags=BindingFlags.NonPublic|BindingFlags.Static;
   var host=typeof(Host);var fixture=typeof(Fixture);netOn=false;
   foreach(string s in new[]{"craft:ac","heli:heli","lever:thr","reverse:rev","autoThrottle:autoThr","running:run"}){
     var v=s.Split(':');var field=fixture.GetField(v[1])??typeof(TestPlane).GetField(v[1])??typeof(Motor).GetField(v[1]);
     host.GetField(v[0],flags).SetValue(null,field);
   }
   var h=new Harmony("hlml.offline.features");
   h.Patch(fixture.GetMethod("AirLoads"),transpiler:new HarmonyMethod(host,"PowerForce"));
   h.Patch(fixture.GetMethod("TailPush"),transpiler:new HarmonyMethod(host,"PowerForce"));
   AirLoads();Assert(sum==24,"initial power");
   var input=TestKeys(h);Assert(input(2)==0 && Host.ThrottleText()=="300%","boost HUD");
   AirLoads();Assert(sum==72,"engine pair");
   TailPush();Assert(sum==36,"tail");
   motor.thrust=0;TailPush();Assert(sum==24,"peak at speed");
   motor.run=false;TailPush();Assert(sum==0,"stopped engine");
   motor.run=true;motor.thrust=12;
   Host.ExtraInput(-1,ac,2,0,0);
   Assert(Host.ExtraInput(-1,ac,.1f,0,0)==-1 && Host.ThrottleText()=="THROTTLE","normal throttle recovery");
   Host.ExtraInput(1,ac,5,0,0);netOn=true;AirLoads();Assert(sum==24,"online forces");
   netOn=false;ac.rev=true;Assert(Host.ExtraInput(1,ac,2,0,0)==1,"reverse");
   ac.rev=false;ac.autoThr=true;Assert(Host.ExtraInput(1,ac,2,0,0)==1,"auto throttle");
   ac.autoThr=false;ac.thr[0]=.6f;Assert(input(2)==1,"part power");
   foreach(string invalid in new[]{"-1","0","NaN","Infinity","1e999"}){
     try{Boost.Parse(invalid);throw new Exception("rate accepted "+invalid);}catch(FormatException){}
   }
   Assert(Boost.Parse("125,5")==125.5,"decimal comma");
   Console.WriteLine("Passed engine pair and tail force hooks, 300% HUD, normal recovery, reverse, auto, stopped and online exclusions.");
 }
 public class Plan {
    public List<VehiclePlan> u=new List<VehiclePlan>();
    public int kind=1;
    public bool island,sea,foot,none;
 }
 static void ResponseTests(){
    var flags=BindingFlags.NonPublic|BindingFlags.Static;
    var host=typeof(Host);
    var plugin=new ResponseControl();
    host.GetField("mod",flags).SetValue(null,plugin);
    foreach(var field in typeof(Plan).GetFields())if(field.Name!="u")host.GetField(field.Name,flags).SetValue(null,field);
    var plan=new Plan();
    netOn=false;
    string file="Test-"+Guid.NewGuid().ToString("N")+".ini";
    var s=new Settings();
    s.Set(0,"65");s.Set(1,"101");s.Set(2,"42");s.Set(3,"0");s.Set(4,"0");
    s.Save(file,false);plugin.Configure(file);
    for(int j=1;j<=3;j++)Assert(Host.More(2,plan,j)==s.Counts[j-1],"count capped");
    Assert(Host.Faster(42,plan)==0,"immediate dispatch");
    foreach(string field in new[]{"island","none","sea","foot"}){
      typeof(Plan).GetField(field).SetValue(plan,true);
      Assert(Host.More(2,plan,1)==2 && Host.Faster(40,plan)==40,"special plan "+field);
      typeof(Plan).GetField(field).SetValue(plan,false);
    }
    plan.kind=0;Assert(Host.More(2,plan,2)==2,"standby");plan.kind=1;
    netOn=true;Assert(Host.More(2,plan,3)==2 && Host.Faster(42,plan)==42,"online plan");netOn=false;
    s.Set(0,"0");s.Set(1,"16777217");s.Set(2,"2147483647");s.Set(3,"2.125");s.Set(4,"600");
    s.Save(file,true);plugin.Configure(file);
    Assert(Host.More(10,plan,1)==0 && Host.More(1,plan,2)==16777217 && Host.More(1,plan,3)==int.MaxValue,"integer fidelity");
    Assert(Host.Faster(32,plan)==68 && Host.Faster(512,plan)==600,"dispatch factor or wait capped");
    for(int j=0;j<3;j++)s.Set(j,"2147483647");
    Assert(Settings.Parse(s.ToString()).Total==6442450941L,"overflow in total");
    foreach(string invalid in new[]{"-1","1.2","2147483648","NaN","1e2",""}){
      try{s.Set(1,invalid);throw new Exception("accepted count "+invalid);}catch(FormatException){}
    }
    foreach(string invalid in new[]{"-1","Infinity","NaN","1e9999",""}){
      try{s.Set(3,invalid);throw new Exception("accepted timing "+invalid);}catch(FormatException){}
    }
    var mode=host.Assembly.GetType("HLML.Studio").GetMethod("ModeText");
    Assert((string)mode.Invoke(null,new object[]{false,false,false,100d,false,false,new Tuning()})=="Aircraft=0\r\nSpeed=0\r\nResponse=0\r\nRate=100\r\nNpcAI=0\r\nExplosions=0\r\n"+new Tuning().Text(),"disabled state");
    var ini=File.ReadAllText("Studio.ini");
    try{
      var load=host.Assembly.GetType("HLML.Studio").GetMethod("LoadMode");
      for(int mask=0;mask<32;mask++){
        var row=(string)mode.Invoke(null,new object[]{(mask&1)!=0,(mask&2)!=0,(mask&4)!=0,100d,(mask&8)!=0,(mask&16)!=0,new Tuning()});
        File.WriteAllText("Studio.ini",row);
        var toggles=(bool[])load.Invoke(null,null);
        for(int q=0;q<5;q++)Assert(toggles[q]==((mask&(1<<q))!=0),"mod toggle "+mask);
      }
      File.WriteAllText("Studio.ini","Response=1\nPedestrians=9000\nDrivers=-1\nSeconds=1\nDensity=10000\n");
      var read=Tuning.Load();Assert(read.Peds==1200&&read.Cars==0&&read.Seconds==2&&read.Text().Contains("Density=180"),"bounds");
      Assert(read.Text().Contains("VolumeQuality=3"),"volume migration");
      for(int q=-1;q<=4;q++){
        File.WriteAllText("Studio.ini","Response=1\nVolumeQuality="+q+"\n");
        Assert(Tuning.Load().Text().Contains("VolumeQuality="+Math.Max(0,Math.Min(3,q))),"volume quality clamp");
      }
      var prior=(bool[])load.Invoke(null,null);Assert(prior[1]&&!prior[4],"previous settings");
      var incident=new Incident(Vector2.Zero,0,20,0,0,5);float tx=1,tz=2;
      Assert(!incident.Flee(Vector2.UnitX,2,2,ref tx,ref tz)&&incident.Limit(15,-Vector2.UnitX,Vector2.UnitX,2)==15,"disable separated AI reactions");
      Console.WriteLine("Passed 32 mod combinations, NPC reaction switches, migration and tuning limits.");
    }finally{File.WriteAllText("Studio.ini",ini);}
    Console.WriteLine("Passed response checks for 65/101/42, zero, Int32 precision and bounds, large totals, timings, invalid inputs, disabled flags and native plan exclusions.");
 }

 public class Batch {
   public readonly int cap;
   public int n;
   public readonly float[] transforms; public readonly byte[] gpu;
   public Batch(int mesh,int material,int capacity){cap=capacity;transforms=new float[16*cap];gpu=new byte[64*cap];}
   public void Add(){if(n>=cap)return;transforms[n*16]=1;gpu[n*64]=1;n++;}
 }
 public static int[] sizes={6,6,10,6,4,4,3,5};
 public static Batch[] unI=new Batch[8];
 public static Batch wheelI,turretI,rotorI,tailRotI,discI;
 public static int UnitGeo(int n){return n;}
 public static int MakeMesh(int n){return n;}
 public class Surface {public int m;}
 public static Func<int,int,bool,Batch> make=(mesh,cap,cast)=>new Batch(mesh,1,cap);
 static Action ConstructorLoop(){
   var assembly=AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("FleetMock"),AssemblyBuilderAccess.Run);
   var builder=assembly.DefineDynamicModule("Batches").DefineType("Batches",TypeAttributes.Public);
   var method=builder.DefineMethod("Allocate",MethodAttributes.Static|MethodAttributes.Public,typeof(void),Type.EmptyTypes);
   var b=method.GetILGenerator();var type=typeof(Fixture);
   b.DeclareLocal(typeof(int[]));b.DeclareLocal(typeof(int));b.DeclareLocal(typeof(Surface));
   b.Emit(OpCodes.Ldsfld,type.GetField("sizes"));b.Emit(OpCodes.Stloc_0);
   b.Emit(OpCodes.Newobj,typeof(Surface).GetConstructor(Type.EmptyTypes));b.Emit(OpCodes.Stloc_2);
   b.Emit(OpCodes.Ldc_I4_0);b.Emit(OpCodes.Stloc_1);
   var next=b.DefineLabel();b.MarkLabel(next);
   b.Emit(OpCodes.Ldsfld,type.GetField("unI"));b.Emit(OpCodes.Ldloc_1);b.Emit(OpCodes.Ldloc_1);
   b.Emit(OpCodes.Call,type.GetMethod("UnitGeo"));b.Emit(OpCodes.Call,type.GetMethod("MakeMesh"));
   b.Emit(OpCodes.Ldloc_2);b.Emit(OpCodes.Ldfld,typeof(Surface).GetField("m"));
   b.Emit(OpCodes.Ldloc_0);b.Emit(OpCodes.Ldloc_1);b.Emit(OpCodes.Ldelem_I4);
   b.Emit(OpCodes.Newobj,typeof(Batch).GetConstructors()[0]);b.Emit(OpCodes.Stelem_Ref);
   b.Emit(OpCodes.Ldloc_1);b.Emit(OpCodes.Ldc_I4_1);b.Emit(OpCodes.Add);b.Emit(OpCodes.Stloc_1);
   b.Emit(OpCodes.Ldloc_1);b.Emit(OpCodes.Ldc_I4_8);b.Emit(OpCodes.Blt,next);
   foreach(string field in new[]{"wheelI","turretI","rotorI","tailRotI"}){
     b.Emit(OpCodes.Ldsfld,type.GetField("make"));b.Emit(OpCodes.Ldc_I4_0);
     if(field=="wheelI")b.Emit(OpCodes.Ldc_I4,190);else if(field=="turretI")b.Emit(OpCodes.Ldc_I4_8);else b.Emit(OpCodes.Ldc_I4_3);
     b.Emit(OpCodes.Ldc_I4_1);b.Emit(OpCodes.Callvirt,make.GetType().GetMethod("Invoke"));b.Emit(OpCodes.Stsfld,type.GetField(field));
   }
   b.Emit(OpCodes.Ldc_I4_0);b.Emit(OpCodes.Ldc_I4_0);b.Emit(OpCodes.Ldc_I4_3);
   b.Emit(OpCodes.Newobj,typeof(Batch).GetConstructors()[0]);b.Emit(OpCodes.Stsfld,type.GetField("discI"));
   b.Emit(OpCodes.Ret);
   return (Action)Delegate.CreateDelegate(typeof(Action),builder.CreateType().GetMethod("Allocate"));
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public static void DrawUnit(int kindId){
   unI[kindId].Add();for(int i=0;i<8;i++)wheelI.Add();if(kindId==0)turretI.Add();
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public static void CrewDraw(){
   int[] scenario={3,45,39,50};for(int kind=0;kind<scenario.Length;kind++)for(int i=0;i<scenario[kind];i++)DrawUnit(kind);
 }
 static void RenderTests(){
   var host=typeof(Host);var flags=BindingFlags.NonPublic|BindingFlags.Static;
   var type=typeof(Fixture);netOn=false;
   foreach(string s in new[]{"vehicles:unI","rotor:rotorI","tailRotor:tailRotI","disc:discI","wheels:wheelI","turrets:turretI","batchCapacity:cap","batchCount:n"}){
     var pair=s.Split(':');host.GetField(pair[0],flags).SetValue(null,type.GetField(pair[1])??typeof(Batch).GetField(pair[1]));
   }
   var mod=new ResponseControl();var settings=new Settings();
   for(int i=0;i<3;i++)settings.Set(i,"50");
   Host.ValidateFleet(settings);
   string file="Fleet-"+Guid.NewGuid().ToString("N")+".ini";settings.Save(file,false);mod.Configure(file);
   host.GetField("mod",flags).SetValue(null,mod);
   var create=ConstructorLoop();create();CrewDraw();
   Assert(unI[1].n==6&&unI[2].n==10&&unI[3].n==6&&wheelI.n==190,"stock overflow not reproduced");
   var h=new Harmony("hlml.mock.fleet");
   h.Patch(create.Method,transpiler:new HarmonyMethod(host,"VehicleBuffers"));
   h.Patch(type.GetMethod("DrawUnit"),prefix:new HarmonyMethod(host,"VehicleRequested"));
   h.Patch(type.GetMethod("CrewDraw"),prefix:new HarmonyMethod(host,"SampleBegin"),postfix:new HarmonyMethod(host,"SampleEnd"));
   create();CrewDraw();
   Assert(unI[0].n==3&&unI[1].n==45&&unI[2].n==39&&unI[3].n==50,"bodies still missing");
   Assert(wheelI.n==1096&&wheelI.cap==1390&&turretI.n==3&&turretI.cap==58,"accessories");
   Assert(unI[1].gpu.Length==56*64&&unI[1].transforms.Length==56*16&&unI[2].cap==60,"mismatched allocation");
   Assert(unI[6].cap==7&&rotorI.cap==7&&tailRotI.cap==7&&discI.cap==7,"rotor capacity");
   for(int i=4;i<8;i++)if(i!=6)Assert(unI[i].cap==sizes[i],"unrelated batch changed");
   string report=(string)host.GetField("lastCounts",flags).GetValue(null);
   Assert(report.Contains("requested=137 batched=137 missing=0"),"render counters");
   Console.WriteLine("Reproduced stock overflow. Synthetic render test: "+report);
   settings.Set(1,int.MaxValue.ToString());
   try{Host.ValidateFleet(settings);throw new Exception("overflow accepted");}catch(FormatException){}
 }

 public class Grid {
   public int w=101,h=101;
   public byte[] b=new byte[101*101];
   public float x0=-505,z0=-505,c=10;
   public Vector2 Mid(int id){return new Vector2(x0+(id%w+.5f)*c,z0+(id/w+.5f)*c);}
 }
 public class Frame {public Grid far=new Grid();public Vector2 C=Vector2.Zero;}
 public class Way {public Vector2 origin,end;public float len;}
 public class Flow {public int id;public float[] d;}
 public class VehiclePlan {
   public int kind=1,slot=-1;
   public float delay,s0,trueT;
   public Vector2 spot=Vector2.Zero;
   public Way way=new Way{origin=new Vector2(999,999),end=Vector2.Zero,len=1300};
 }
 public class LiveUnit {public byte state,kind;public Vector3 p;public bool seen;public float delay;}
 public class Live {public Plan plan;public float t;public LiveUnit[] u=new LiveUnit[0];}
 public static Live crew;
 public static Flow Spread(Grid grid,int type,List<int> src,List<float> cost){
   return new Flow{id=src[0],d=new float[grid.b.Length]};
 }
 public static List<Vector2> Trace(Grid grid,Flow flow,int goal,int role){
   return new List<Vector2>{grid.Mid(flow.id),grid.Mid(goal)};
 }
 public static Way MakeWay(List<Vector2> path,int k,float size){
   return new Way{origin=path[0],end=path[1],len=Vector2.Distance(path[0],path[1])};
 }
 public static Vector2 WayAt(Way way,float s){return Vector2.Lerp(way.origin,way.end,s/way.len);}
 public static void Pace(Way way,float speed,float turn){}
 public static float WayTime(Way way,float s){return (way.len-s)/20;}
 static void RoadTests(){
   var host=typeof(Host);var flags=BindingFlags.NonPublic|BindingFlags.Static;
   foreach(var row in new[]{"units:u","unitKind:kind","unitWait:delay","live:crew","liveClock:t","liveUnits:u","livePlan:plan","livePosition:p","liveSeen:seen","vehicleRole:kind","vehicleState:state"}){
     var key=row.Split(':');
     var t=key[0]=="units"?typeof(Plan):key[0].StartsWith("unit")?typeof(VehiclePlan):key[0]=="live"?typeof(Fixture):key[0]=="livePlan"||key[0]=="liveClock"||key[0]=="liveUnits"?typeof(Live):typeof(LiveUnit);
     host.GetField(key[0],flags).SetValue(null,t.GetField(key[1]));
   }
   host.GetMethod("BindRoads",flags).Invoke(null,new object[]{typeof(Fixture),typeof(Frame),typeof(VehiclePlan)});
   netOn=false;var p=new Plan();var f=new Frame();
   for(int i=1;i<100;i++){f.far.b[50*101+i]=16;f.far.b[i*101+50]=16;}
   for(int i=0;i<150;i++)p.u.Add(new VehiclePlan{kind=i/50+1});
   var stationed=new VehiclePlan{slot=0,kind=0};p.u.Add(stationed);
   var heli=new VehiclePlan{kind=6};p.u.Add(heli);
   Assert(Host.RescueCount(0,p)==4&&Host.RescueCount(6,p)==6,"air minimum");
   Host.PrepareRoutes(p,f);
   var origins=new Dictionary<Vector2,int>();var first=new List<Vector2>();
   var starts=new Dictionary<Vector2,float>();
   for(int i=0;i<150;i++){
     var u=p.u[i];float begin=Host.Departure(0,p,u);
     if(i<50){int k;origins.TryGetValue(u.way.origin,out k);origins[u.way.origin]=k+1;}
     if(i<20){
       Vector2 position=WayAt(u.way,u.s0);
       Assert(!first.Exists(v=>Vector2.Distance(position,v)<17.9f),"staging overlap");
       first.Add(position);
     }
     float last;
     if(starts.TryGetValue(u.way.origin,out last))Assert(begin-last>=1.49f,"shared road spacing");
     starts[u.way.origin]=begin;
   }
   Assert(origins.Count==4&&first.Count==20,"missing approaches");
   foreach(var n in origins.Values)Assert(n>=12&&n<=13,"fire trucks not balanced");
   Assert(stationed.way.origin.X==999&&heli.way.origin.X==999,"station or air route changed");
   Assert(Host.Departure(0,p,heli)==0&&Host.Departure(0,p,heli)>=2,"air spacing");
   var sparse=new Frame();var rural=new Plan();
   for(int i=0;i<16;i++)rural.u.Add(new VehiclePlan());
   Host.PrepareRoutes(rural,sparse);
   var ruralStarts=new HashSet<Vector2>();foreach(var v in rural.u)ruralStarts.Add(v.way.origin);
   Assert(ruralStarts.Count==4,"no-road distributed starts");
   var shortRoad=new Frame();
   for(int stepIndex=10;stepIndex<=14;stepIndex++){
     shortRoad.far.b[5100+stepIndex]=16;shortRoad.far.b[5100-stepIndex]=16;
   }
   var indices=Approaches.Select(shortRoad.far.b,101,101,-505,-505,10,Vector2.Zero,4);
   Assert(indices.Count==2,"short roads missed");
   var costs=new float[10201];for(int stepIndex=10;stepIndex<=14;stepIndex++)costs[5100+stepIndex]=1e9f;
   indices=Approaches.Select(shortRoad.far.b,101,101,-505,-505,10,Vector2.Zero,4,costs);
   Assert(indices.Count==1&&indices[0]<5100,"disconnected roads selected");
   float dx=0,dz=0;var blast=new Incident(Vector2.Zero,0,20);
   var witness=new Vector2(400,0);
   Assert(!blast.Flee(witness,5,.1,ref dx,ref dz)&&blast.Flee(witness,5,3,ref dx,ref dz)&&dx>0,"distant flight response");
   Assert(!blast.Flee(witness,5,13,ref dx,ref dz)&&!blast.Flee(witness*2,5,4,ref dx,ref dz),"panic bounds");
   var driver=new Vector2(-60,0);
   Assert(blast.Limit(20,driver,Vector2.UnitX,2)<5&&blast.Limit(20,driver,-Vector2.UnitX,2)==20&&blast.Limit(20,driver,Vector2.UnitX,13)==20,"traffic reaction");
   Console.WriteLine("Passed short and disconnected road checks, clear terrain, distant flight, approaching and departing cars, and expiry.");
   var only=new Frame();for(int i=60;i<100;i++)only.far.b[50*101+i]=16;
   var single=new Plan();for(int i=0;i<50;i++)single.u.Add(new VehiclePlan());
   Host.PrepareRoutes(single,only);
   for(int i=0;i<50;i++){
     var u=single.u[i];float begin=Host.Departure(0,single,u);
     Assert(begin==1.5f*i && u.way.origin==single.u[0].way.origin,"single road queue");
   }
   crew=new Live{plan=single};
   var a=single.u[30];var b=single.u[31];var s=WayAt(a.way,a.s0);
   Assert(Host.ClearToStart(0,a)==0 && Host.ClearToStart(0,b)>0,"simultaneous release");
   crew.u=new[]{new LiveUnit{state=1,p=new Vector3(s.X,0,s.Y),seen=true}};crew.t=1;
   Assert(Host.ClearToStart(-1,b)>0,"blocked road");
   crew.u[0].p.X+=15;crew.t=2;Assert(Host.ClearToStart(-2,b)>0,"gap too short");
   crew.u[0].p.X+=3;crew.t=3;Assert(Host.ClearToStart(-3,b)<=0,"road did not clear");
   var empty=new Plan();empty.u.Add(new VehiclePlan());var dead=new Frame();for(int j=0;j<dead.far.b.Length;j++)dead.far.b[j]=9;
   Host.PrepareRoutes(empty,dead);
   Assert(empty.u[0].way.origin.X==999,"native fallback");
   netOn=true;Host.PrepareRoutes(empty,f);Assert(Host.RescueCount(1,empty)==1&&empty.u[0].way.origin.X==999,"online change");netOn=false;
   var legacy=Settings.Parse("[MassiveResponse]\nFire=4\nPolice=3\nAmbulances=2\nMaxWaitSeconds=0\nDispatchFactor=0\n");
   Assert(legacy.Counts[0]==4&&legacy.Approaches==4,"legacy configuration");
   Console.WriteLine("Passed four-road 150-unit dispatch, 50 balanced fire engines, 20 distinct staging points, one-road queue, held and released spawns, helicopter spacing, native fallback and old presets.");
 }


 static void Run(){
    Type host=typeof(Host);var flags=BindingFlags.NonPublic|BindingFlags.Static;
    host.GetField("journal",flags).SetValue(null,"Fixture.log");var method=(MethodInfo)host.GetMethod("BindMesh",flags).Invoke(null,new object[]{typeof(Fixture)});
    var mod=Aircraft.Load(@"Aircraft\Active.hlplane");
    host.GetField("design",flags).SetValue(null,mod);
    var h=new Harmony("hlml.offline.mock");
    h.Patch(method,transpiler:new HarmonyMethod(host,"Exterior"));
    int expected=mod.Tri.Count;
    Assert(expected>0,"empty");
    for(int path=0;path<3;path++){
       plane=path; mod.Slot=path;
       for(int mode=0;mode<3;mode++){
         mod.Mode=mode;mod.Span=115;
         InitSkin();
         int target=mode==0?expected:mode==1?expected+6:6;
         Assert(nativeCount==target,"bad count "+nativeCount+" vs "+target);
         Assert(sk.v.Count==(mode==2?8:8+mod.Corners.Count),"vertices");
         if(mode==2)Assert(Math.Abs(sk.v[0].p.X-1.15f)<.001f,"reshape");
         foreach(int j in sk.i){Assert(j>=0&&j<sk.v.Count,"index");var v=sk.v[j];Assert(v.k0<8&&v.w==255&&v.cell==65535&&!float.IsNaN(v.n.X),"weights");}
       }
    }
    Assert(Aircraft.Slots.Length==24 && Aircraft.Slots[22]=="A319" && Aircraft.Slots[23]=="A350-900","slot table");
    mod.Mode=0;
    for(int slot=22;slot<=23;slot++){
      mod.Slot=plane=slot;
      string file="aircraft-"+slot+".hlplane";
      mod.Save(file);
      var reloaded=Aircraft.Load(file);
      Assert(reloaded.Slot==slot,"new donor round trip");
      host.GetField("design",flags).SetValue(null,reloaded);
      InitSkin();Assert(nativeCount==expected,"new slot exterior");
      plane=0;InitSkin();Assert(nativeCount==6,"new slot leaked to old slot");
    }
    host.GetField("design",flags).SetValue(null,mod);
    Console.WriteLine("Passed A319 and A350-900 donor selection, mesh, isolation and save checks.");
    mod.Mode=0;plane=0;mod.Slot=1;InitSkin();Assert(nativeCount==6,"wrong slot");
    mod.Slot=0;netOn=true;InitSkin();Assert(nativeCount==6,"online");
    mod.Name="Round trip";mod.Save("Roundtrip.hlplane");
    var second=Aircraft.Load("Roundtrip.hlplane");Assert(second.Name==mod.Name&&second.Tri.Count==expected&&second.Span==115,"package");
    var temp=new Aircraft{Obj="v 0 0 0\nv 1 0 0\nv 0 0 1\nf -3 -2 -1"};
    temp.Parse();Assert(temp.Tri.Count==3,"OBJ relative");
    temp.Obj+="\nf 1 2 7";try{temp.Parse();throw new Exception("invalid index not caught");}catch(FormatException){}
    netOn=false;plane=0;
    Directory.CreateDirectory("maps");
    using(var bitmap=new Bitmap(4,4)){
      for(int y=0;y<4;y++)for(int x=0;x<4;x++)bitmap.SetPixel(x,y,y<2?Color.Blue:Color.Red);
      bitmap.Save("maps/test one.png",System.Drawing.Imaging.ImageFormat.Png);
      using(var g=Graphics.FromImage(bitmap))g.Clear(Color.Lime);
      bitmap.Save("green.png",System.Drawing.Imaging.ImageFormat.Png);
    }
    File.WriteAllText("palette.mtl","newmtl Metal body\nmap_Kd maps/test one.png\nnewmtl Wing\nmap_Kd green.png");
    File.WriteAllText("jet.obj","mtllib palette.mtl\nv 0 0 0\nv 1 0 0\nv 1 0 1\nv 0 0 1\nvt 0 0\nvt 1 0\nvt 1 1\nusemtl Metal body\nf 1/-3 2/-2 3/-1\nusemtl Wing\nf 1/1 3/2 4/3");
    var jet=Aircraft.Load("jet.obj");var red=Aircraft.Pack(255,0,0);var blue=Aircraft.Pack(0,0,255);var green=Aircraft.Pack(0,255,0);
    Assert(jet.Corners[0].Color==red&&jet.Corners.Exists(c=>c.Color==blue)&&jet.Corners.Exists(c=>c.Color==green),"UV or map selection");
    Assert(jet.Tri.Count>6&&jet.Tri.Count<=300000,"texture subdivision budget");
    jet.Texture("green.png");Assert(jet.Corners.TrueForAll(c=>c.Color==green),"custom override");
    jet.Save("Textured.hlplane");
    File.Move("maps/test one.png","maps/renamed.png");File.Move("green.png","new-green.png");
    jet=Aircraft.Load("Textured.hlplane");Assert(jet.Corners[0].Color==green,"embedded override");
    jet.Texture(null);Assert(jet.Corners[0].Color==red&&jet.Corners.Exists(c=>c.Color==blue),"material reset");
    host.GetField("design",flags).SetValue(null,jet);InitSkin();
    Assert(nativeCount==jet.Tri.Count&&sk.v[sk.i[0]].c==red,"runtime paint");
    foreach(int j in sk.i)Assert(j>=8&&j<sk.v.Count,"baked index");
    var plain=Aircraft.Load("Aircraft/Active.hlplane");plain.Texture("new-green.png");
    Assert(plain.Tri.Count<=300000&&plain.Corners.Exists(c=>c.Color==green),"unmapped plane projection");
    Console.WriteLine("Passed multi-material OBJ, negative UVs, custom texture, portable save, reset, projection, runtime mesh colors and index budget.");
    Console.WriteLine("Passed 9 builder/mode combinations, weight and index checks, slot and online filters, file round trip, negative and invalid face indices.");
 }
 struct TestSample { public long step; public float kt; }
 static void ReportTests(){
   var data=new System.Collections.Generic.Dictionary<string,object>();
   data["firstStep"]=3000L;
   data["cockpitTranscript"]=new[]{"Mayday \"left\"","line two"};
   data["blackBox"]=new[]{new TestSample{step=4500,kt=123.5f},new TestSample{step=6000,kt=float.NaN}};
   string json=Host.FormatFlight(data,false),plain=Host.FormatFlight(data,true);
   Assert(json.Contains("\"secondsFromFirstSave\":0.5")&&json.Contains("\"kt\":null")&&json.Contains("\"kt\":123.5"),"flight sample JSON");
   Assert(plain.Contains("Mayday")&&plain.Contains("kt=123.5")&&plain.Contains("step=6000"),"flight sample text");
 }
 static void FlameTests(){
   var flags=BindingFlags.NonPublic|BindingFlags.Static;
   var count=typeof(Host).GetField("runCount",flags);
   Host.BeginRuns();Host.MarkRun(0,20);Host.MarkRun(1,20);Host.MarkRun(2,26);
   Assert((int)count.GetValue(null)==3,"adjacent and empty flame runs");
   Host.MarkRun(3,19);
   Assert((int)count.GetValue(null)<0,"backwards flame range");
   Host.BeginRuns();Host.MarkRun(1,26);
   Assert((int)count.GetValue(null)<0,"missing first flame range");
   Host.BeginRuns();
   Assert((int)count.GetValue(null)==0,"clear old runs for particle-only fire");
   var up=Vector3.UnitY;
   Host.SteadyFlame(0,1,.4f,1,up);
   Assert(Host.SteadyFlame(0,1,.4f,1,up*3)==up,"paused flame");
   var a=Host.SteadyFlame(0,1,.4f,1.1f,up*3);
   Assert(a.Y>1&&a.Y<2,"damped flame");
   Assert(Host.SteadyFlame(0,1,.4f,0,up*3)==up*3,"rewind");
   Assert(Host.SteadyFlame(0,2,.4f,.1f,up)==up,"new source");
   Assert(Host.SteadyFlame(-1,2,.4f,.1f,up)==up,"invalid slot");
 }
 static void FxTests(){
   // 0.13 deterministic volumetric FX math.
   float peak=30f,life=4f;
   Assert(FxMath.BlastRadius(peak,0,life)<FxMath.BlastRadius(peak,.4f,life),"blast grows");
   Assert(FxMath.BlastRadius(peak,.4f,life)<FxMath.BlastRadius(peak,life,life),"blast reaches peak");
   Assert(FxMath.BlastRadius(peak,100,life)<=peak+.001f&&FxMath.BlastRadius(peak,100,life)>.9f*peak,"blast bound");
   Vector3 p=new Vector3(0,100,0),v=new Vector3(-6,-7,0);
   for(int i=0;i<240;i++)FxMath.BlastStep(ref p,ref v,1f+i/60f,life,true,80f,peak,new Vector3(5,0,0),1f/60f);
   Assert(p.Y>100.5f&&p.X>-1.5f&&v.X>1f,"airborne momentum, gravity, buoyancy and wind");
   Vector3 gp=new Vector3(0,.2f,0),gv=new Vector3(4,-9,0);
   FxMath.BlastStep(ref gp,ref gv,.05f,life,false,3f,peak,Vector3.Zero,1f/60f);
   Assert(gp.Y>=3f-.001f&&gv.Y>=0f,"surface blast floor");
   Vector3 sp=new Vector3(0,10,0),sv=new Vector3(1,2,0);float sr=3f,ss=3f;Vector3 sa=Vector3.UnitY;
   for(int i=0;i<600;i++)FxMath.SmokeStep(ref sp,ref sv,ref sr,ref ss,ref sa,1f+i/60f,30f,3f,3f,new Vector3(4,0,0),1f/60f);
   Assert(sp.X>10f&&sp.Y>10f&&sr>4.5f&&ss>4.5f&&sa.Y>.5f,"smoke drift and dispersion");
   Assert(FxMath.SmokeOpacity(.8f,.02f,20f)<FxMath.SmokeOpacity(.8f,1f,20f)&&FxMath.SmokeOpacity(.8f,1f,20f)>FxMath.SmokeOpacity(.8f,17f,20f),"smoke opacity curve");
   Assert(FxMath.Sat(-1f)==0f&&FxMath.Sat(2f)==1f&&Math.Abs(FxMath.Smooth(0,1,.5f)-.5f)<1e-5f,"easing helpers");

   // Graphics presets, custom values and 0.12.x migration.
   var high=new Tuning();
   Assert(high.Preset==3&&high.RaySteps==12&&high.ShadowSteps==3&&high.MaxVolumes==128&&high.LegacyVolumeQuality==3,"high defaults");
   int[] steps={4,5,8,12,18},vols={20,48,80,128,176};
   for(int preset=0;preset<=4;preset++){
     high.SetPreset(preset);
     Assert(high.Preset==preset&&high.RaySteps==steps[preset]&&high.MaxVolumes==vols[preset],"preset "+preset);
     var fq=new FxSettings();fq.Configure(high);
     if(preset==0)Assert(!fq.VolumesEnabled&&fq.ActiveTier==-1&&fq.ActiveMaxVolumes==0,"off preset");
     else Assert(fq.VolumesEnabled&&fq.ActiveTier==preset-1&&fq.ActiveShader==preset-1&&fq.ActiveRaySteps==steps[preset]&&fq.ActiveMaxVolumes==vols[preset],"fx settings preset "+preset);
   }
   high.SetPreset(5);high.Values[7]=20;high.Values[8]=4;high.Values[15]=180;high.Values[13]=0;
   var custom=new FxSettings();custom.Configure(high);
   Assert(custom.ActiveTier==4&&custom.ActiveRaySteps==20&&custom.ActiveShadowSteps==0&&custom.ActiveMaxVolumes==180,"custom settings and shadow toggle");
   custom.CustomCompiled=true;custom.ApplyTier(4);Assert(custom.ActiveShader==4,"compiled custom shader selection");
   custom.ApplyTier(2);Assert(custom.ActiveShader==2&&custom.ActiveRaySteps==12&&custom.ActiveMaxVolumes==128,"adaptive tier metadata");
   custom.Throttle=.6f;custom.ApplyTier(0);Assert(custom.ActiveMaxVolumes<48,"adaptive volume throttle");
   var ini=File.ReadAllText("Studio.ini");
   try{
     File.WriteAllText("Studio.ini","Response=1\nVolumeQuality=1\n");
     var legacy=Tuning.Load();Assert(legacy.Preset==1&&legacy.RaySteps==5&&legacy.MaxVolumes==48,"volume quality 1 migration");
     File.WriteAllText("Studio.ini","Response=1\nVolumeQuality=0\n");Assert(Tuning.Load().Preset==0,"legacy off migration");
     File.WriteAllText("Studio.ini","Response=1\nVolumeQuality=2\n");var lb=Tuning.Load();Assert(lb.Preset==2&&lb.RaySteps==8,"legacy balanced migration");
     File.WriteAllText("Studio.ini","Response=1\nQualityPreset=4\nRaySteps=4\nMaxVolumes=20\n");var u=Tuning.Load();Assert(u.Preset==4&&u.RaySteps==18&&u.MaxVolumes==176,"preset overrides stale values");
     File.WriteAllText("Studio.ini","Response=1\nQualityPreset=5\nRaySteps=20\nMaxVolumes=180\nDebris=150\nDistortion=0\n");var c=Tuning.Load();Assert(c.Preset==5&&c.RaySteps==20&&c.MaxVolumes==180&&c.Debris==150&&c.Distortion==0,"custom tuning load");
     File.WriteAllText("Studio.ini","Response=1\nQualityPreset=99\nRaySteps=99\nShadowSteps=-4\nMaxVolumes=999\nSmokeLife=1\n");var b=Tuning.Load();Assert(b.Preset==5&&b.RaySteps==24&&b.ShadowSteps==0&&b.MaxVolumes==192&&b.SmokeLife==50,"new tuning clamps");
     Assert(b.Text().Contains("QualityPreset=5")&&b.Text().Contains("VolumetricShadows=1")&&b.Text().Contains("VolumeQuality=3"),"new keys saved");
   }finally{File.WriteAllText("Studio.ini",ini);}
   Console.WriteLine("Passed 0.13 FX math, dispersion, presets, custom overrides, adaptive metadata and migration checks.");
 }
 public static int Main(){try{ReportTests();FlameTests();FxTests();Run();FeatureTests();ResponseTests();RenderTests();RoadTests();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}




