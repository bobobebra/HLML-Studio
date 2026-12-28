using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;

namespace HLML {
  // Pure, deterministic helpers used by the runtime FX simulation and offline checks.
  public static class FxMath {
    public static float Sat(float v){return v<0f?0f:(v>1f?1f:v);}
    public static float Smooth(float a,float b,float x){
      if(b<=a)return x>=b?1f:0f;
      float t=Sat((x-a)/(b-a));return t*t*(3f-2f*t);
    }
    public static float Damp(float rate,float dt){return 1f-(float)Math.Exp(-rate*dt);}
    public static Vector3 SafeNorm(Vector3 v,Vector3 fallback){
      float l=v.Length();return l>1e-5f?v/l:fallback;
    }
    public static float BlastRadius(float peak,float age,float duration){
      float tau=Math.Max(.06f,duration*.15f);
      float k=1f-(float)Math.Exp(-Math.Max(0f,age)/tau);
      return peak*(.12f+.88f*(float)Math.Pow(k,.62f));
    }
    // Hot gas centre: inherited momentum, drag toward wind + buoyancy, heavy-core gravity, ground lift.
    // Returns the buoyant lift speed used at this age so callers can drive secondary effects.
    public static float BlastStep(ref Vector3 pos,ref Vector3 vel,float age,float fireDuration,bool airborne,
      float minY,float peak,Vector3 wind,float dt){
      if(dt<=0f)return 0f;
      float t=fireDuration>1e-4f?Sat(age/fireDuration):1f;
      float lift=(airborne ? .24f : .13f)*peak*(.22f+.78f*Sat(t*1.25f))*Sat(1.35f-.5f*t);
      Vector3 target=wind*(.25f+.35f*t)+Vector3.UnitY*lift;
      float drag=airborne?1.35f:1.95f;
      float k=Sat(drag*dt*(.55f+t));
      vel+=(target-vel)*k;
      if(airborne&&age<.5f)vel.Y-=9.81f*.30f*dt*Sat(1f-age/.5f);
      pos+=vel*dt;
      if(pos.Y<minY){pos.Y=minY;if(vel.Y<0f)vel.Y=0f;}
      return lift;
    }
    public static void SmokeStep(ref Vector3 pos,ref Vector3 vel,ref float radius,ref float stretch,ref Vector3 axis,
      float age,float life,float baseRadius,float baseStretch,Vector3 wind,float dt){
      float t=Sat(age/Math.Max(life,.01f));
      float lift=Math.Max(.8f,baseRadius*.10f)*(1.15f-t*.55f);
      Vector3 target=wind*.95f+Vector3.UnitY*lift;
      vel+=(target-vel)*Sat((.42f+.35f*t)*dt);
      pos+=vel*dt;
      radius=baseRadius*(1f+2.35f*(float)Math.Pow(t,.85f));
      stretch=baseStretch*(1f+1.55f*t);
      Vector3 want=wind*.25f+Vector3.UnitY*1.5f+vel*.08f;
      Vector3 n=SafeNorm(want,Vector3.UnitY);
      axis=SafeNorm(Vector3.Lerp(axis,n,Damp(.4f,dt)),n);
    }
    public static float SmokeOpacity(float strength,float age,float life){
      float t=Sat(age/Math.Max(life,.01f));
      return strength*Smooth(0f,.55f,age)*(float)Math.Pow(Math.Max(0f,1f-t),1.15f);
    }
    public static float FireCurve(float age,float life){
      float t=Sat(age/Math.Max(life,.01f));
      float up=Smooth(0f,1.1f,age);
      float down=1f-Smooth(life-12f,life,age);
      return up*down;
    }
  }

  public static partial class Host {
    const int MaxFxBlasts=16,MaxFxSubs=24,MaxFxSmoke=56,MaxFxWrecks=24,MaxFxPools=20,MaxFxChunks=48;
    const int MaxFxLights=12,MaxGameFires=36,MaxGameSpills=96;
    static readonly float[] SmokeVolThresholds={.32f,1.18f,2.75f,5.4f,8.9f};
    struct BlastFx {
      public bool Active,Airborne,GroundRing;
      public Vector3 Center,Velocity;
      public float Floor,PeakRadius,Radius,Age,FireDuration,Stretch,Seed,Kg,Rise;
      public int Slot,Depth,SmokeVols;
      public uint Id;
    }
    struct SubFx {
      public bool Active;
      public float Delay,Age,PeakKg,PeakFraction,PeakRadius,Floor,FireDuration;
      public Vector3 Offset,ParentCenter,ParentVelocity;
      public byte Depth;
    }
    struct SmokeFx {
      public bool Active;
      public Vector3 Pos,Vel,BaseWind,Axis;
      public float Age,Life,Radius,BaseRadius,Stretch,BaseStretch,Strength,Seed;
      public byte Source;
    }
    struct WreckFx {
      public bool Active,Linked,Covered;
      public Vector3 Pos;
      public float Radius,Height,Age,Life,Strength,Want,Seed,LostGame,NextSmokeAt,PuffTimer,EmberTimer;
      public int Depth;
    }
    struct PoolFx {
      public bool Active,SeenThisTick,Matched,Water;
      public int SpillIndex;
      public Vector3 Pos;
      public float Radius,Age,Strength,Want,Seed,SeenAge,Height,SmokeTimer,NextSmokeAt,EmberTimer,Lean;
    }
    struct RenderChunkFx {
      public bool Active;
      public int Index;
      public Vector3 Pos,Vel;
      public float Radius,Burn,Trail,Age;
    }
    struct LightCand {
      public Vector3 Pos,Color;
      public float Range,Heat,Priority;
    }
    struct NativeLight {
      public Vector3 Pos,Dir,Color;
      public float Range,Outer,Inner;
    }
    struct FireSnap {
      public Vector3 Pos;
      public float Size;
      public int Node;
      public byte Kind;
    }
    static readonly BlastFx[] blasts=new BlastFx[MaxFxBlasts];
    static readonly SubFx[] subs=new SubFx[MaxFxSubs];
    static readonly SmokeFx[] smokeFx=new SmokeFx[MaxFxSmoke];
    static readonly WreckFx[] wrecks=new WreckFx[MaxFxWrecks];
    static readonly PoolFx[] pools=new PoolFx[MaxFxPools];
    static readonly RenderChunkFx[] renderChunks=new RenderChunkFx[MaxFxChunks];
    static readonly FireSnap[] fireSnaps=new FireSnap[MaxGameFires];
    static readonly LightCand[] lightCands=new LightCand[MaxFxLights];
    static readonly NativeLight[] keptLights=new NativeLight[MaxFxLights];
    static int fireSnapCount,renderChunkCount,trackedChunkCount;
    static readonly int[] trackedChunkIndices=new int[MaxFxChunks];
    static readonly float[] trackedChunkLinger=new float[MaxFxChunks];
    static readonly object[] fireArg=new object[1];
    static readonly object[] axisArg=new object[2];
    static readonly object[] nodeArg=new object[1];
    static uint fxRngState=0x51A7C0DEu;
    static float fxClock,fxGameTime,fxNightValue,fxWindLen,lastSimClock=-1f;
    static int fxSequence,adaptiveFrames;
    static double adaptiveEma=1.0/60.0,adaptiveSlow,adaptiveFast,adaptiveCooldown;
    static bool lightsFault;
    static int activeBlastCount,activeSmokeCount,activeWreckCount,activePoolCount;
    static float fxLastReportTime=-100f;

    static float Rand01(){
      uint x=fxRngState;x^=x<<13;x^=x>>17;x^=x<<5;fxRngState=x;
      return (x&0xFFFFFF)/(float)0x1000000;
    }
    static float Rand(float a,float b){return a+(b-a)*Rand01();}
    static int RandInt(int n){int v=(int)(Rand01()*n);return v<0?0:(v>=n?n-1:v);}
    static Vector3 RandVector(){
      for(int i=0;i<4;i++){
        Vector3 v=new Vector3(Rand(-1f,1f),Rand(-1f,1f),Rand(-1f,1f));float l=v.Length();
        if(l>.08f&&l<=1f)return v/l;
      }
      return Vector3.UnitY;
    }
    static Vector3 Radial(float theta){return new Vector3((float)Math.Cos(theta),0f,(float)Math.Sin(theta));}
    static float FxTime(){return fxGameTime;}
    static Vector3 FxWind(){
      try{return windBase!=null?(Vector3)windBase.GetValue(null):Vector3.Zero;}catch{return Vector3.Zero;}
    }
    static float FxNight(){
      try{return nightField!=null?FxMath.Sat((float)nightField.GetValue(null)):0f;}catch{return 0f;}
    }
    static int FxBudget(int limit){
      var a=pool==null?null:pool.GetValue(null) as Array;if(a==null)return 0;
      int n=(int)count.GetValue(null);
      return n<0?0:Math.Max(0,Math.Min(limit,Math.Min(a.Length,3200)-520-n));
    }
    static Vector3 FirePos(object box){
      fireArg[0]=box;return (Vector3)spotAt.Invoke(null,fireArg);
    }
    static Vector3 NodeVelocity(int node){
      if(node<0)return Vector3.Zero;
      nodeArg[0]=node;return (Vector3)velocityAt.Invoke(null,nodeArg);
    }
    static void ResetFx(){
      Array.Clear(blasts,0,blasts.Length);Array.Clear(subs,0,subs.Length);Array.Clear(smokeFx,0,smokeFx.Length);
      Array.Clear(wrecks,0,wrecks.Length);Array.Clear(pools,0,pools.Length);Array.Clear(renderChunks,0,renderChunks.Length);
      trackedChunkCount=0;renderChunkCount=0;fireSnapCount=0;activeBlastCount=activeSmokeCount=activeWreckCount=activePoolCount=0;
      Array.Clear(trackedChunkLinger,0,trackedChunkLinger.Length);
      adaptiveFrames=0;adaptiveSlow=adaptiveFast=adaptiveCooldown=0;adaptiveEma=1.0/60.0;
      fxLastReportTime=-100f;lastSimClock=-1f;
    }
    static bool AnyFxActive(){
      if(trackedChunkCount>0||renderChunkCount>0)return true;
      for(int i=0;i<blasts.Length;i++)if(blasts[i].Active)return true;
      for(int i=0;i<smokeFx.Length;i++)if(smokeFx[i].Active)return true;
      for(int i=0;i<wrecks.Length;i++)if(wrecks[i].Active)return true;
      for(int i=0;i<pools.Length;i++)if(pools[i].Active)return true;
      for(int i=0;i<subs.Length;i++)if(subs[i].Active)return true;
      return false;
    }
    static void SnapshotFires(){
      fireSnapCount=0;
      var arr=fireList.GetValue(null) as Array;if(arr==null)return;
      int n=Math.Min(Math.Min(arr.Length,MaxGameFires),(int)fireCount.GetValue(null));
      for(int i=0;i<n;i++){
        object b=arr.GetValue(i);float size=(float)fireSize.GetValue(b);
        if(size<.06f)continue;
        Vector3 p=FirePos(b);
        fireSnaps[fireSnapCount]=new FireSnap{Pos=p,Size=size,Node=(int)fireNode.GetValue(b),Kind=(byte)fireKind.GetValue(b)};
        fireSnapCount++;
      }
    }
    static int NearbyFire(Vector3 p,float reach,bool groundOnly){
      for(int i=0;i<fireSnapCount;i++){
        FireSnap f=fireSnaps[i];if(groundOnly&&f.Node>=0)continue;
        if(Vector3.DistanceSquared(f.Pos,p)<reach*reach)return i;
      }
      return -1;
    }
    static int BlastSlot(){
      for(int i=0;i<blasts.Length;i++)if(!blasts[i].Active)return i;
      // Prefer recycling a slot whose fireball stage is already over (it may only be waiting to launch a late smoke column).
      int post=0;float bestLeft=float.MaxValue;bool anyPost=false;int oldest=0;float oldestProgress=-1f;
      for(int i=0;i<blasts.Length;i++){
        float fd=Math.Max(blasts[i].FireDuration,.01f);
        float t=blasts[i].Age/fd;
        if(t>=1.36f){float left=fd*1.62f-blasts[i].Age;if(left<bestLeft){bestLeft=left;post=i;anyPost=true;}}
        if(t>oldestProgress){oldestProgress=t;oldest=i;}
      }
      return anyPost?post:oldest;
    }
    static int SubSlot(){
      for(int i=0;i<subs.Length;i++)if(!subs[i].Active)return i;return -1;
    }
    static int SmokeSlot(){
      int best=-1;float bestLeft=float.MaxValue;
      for(int i=0;i<smokeFx.Length;i++){
        if(!smokeFx[i].Active)return i;
        float left=smokeFx[i].Life-smokeFx[i].Age;if(left<bestLeft){bestLeft=left;best=i;}
      }
      // When all columns are in use, recycle the most mature one rather than refusing new smoke.
      return bestLeft>.5f?best:-1;
    }
    static void QueueSub(int parent,Vector3 origin,float delay,float kg,float peakFraction,byte depth){
      int s=SubSlot();if(s<0)return;
      BlastFx b=blasts[parent];
      subs[s]=new SubFx{Active=true,Delay=delay,Offset=origin,PeakKg=kg,PeakFraction=peakFraction,Depth=depth,
        PeakRadius=Math.Max(3.2f,b.PeakRadius*peakFraction),Floor=b.Floor,FireDuration=b.FireDuration,
        ParentCenter=b.Center,ParentVelocity=b.Velocity};
    }
    static float BlastSize(float kg){
      float k=Math.Max(15f,Math.Min(12000f,kg));
      return (float)Math.Pow(k,1.0/3)*(2.55f+.40f*FxMath.Sat((k-400f)/3000f));
    }
    static void SeedBlast(Vector3 p,Vector3 v,float kg,int slot,float floor,float gameDur){
      int idx=BlastSlot();if(idx<0)return;
      fxSequence++;
      float k=Math.Max(15f,Math.Min(12000f,kg));
      float big=BlastSize(k);
      bool surface=p.Y-floor<big*.8f;
      float fd=Math.Max(.62f,Math.Min(4.8f,gameDur*.90f+.45f));
      float peak=big*(surface?1.42f:1.62f)*(.92f+.08f*FxMath.Sat((k-400f)/3000f));
      if(fxq.ActiveTier==0&&!fxq.Custom)peak*=.94f;
      Vector3 vel=new Vector3(v.X,Math.Max(0f,v.Y),v.Z)*.34f;
      float cap=big*1.35f;
      if(vel.Length()>cap&&cap>0.01f)vel=vel*(cap/vel.Length());
      if(surface)vel.Y=Math.Max(vel.Y,big*.16f/Math.Max(fd,.7f));
      else vel.Y=Math.Max(vel.Y,big*.03f);
      BlastFx b=new BlastFx{Active=true,Airborne=!surface,Center=p,Velocity=vel,Floor=floor,PeakRadius=peak,
        Radius=Math.Max(.45f,big*.10f),Age=0f,FireDuration=fd,Stretch=surface ? .95f : 1.2f,Seed=Rand01(),Kg=k,Slot=slot,Depth=0,Id=(uint)fxSequence};
      blasts[idx]=b;
      // Only a stationary contact can leave a short ground burn. Moving fires belong to FireSpot.
      if(surface&&Math.Abs(p.Y-floor)<1.5f&&v.LengthSquared()<9f)
        SpawnWreck(p,floor,k,false,0,0f);
      int tier=fxq.ActiveTier;
      int maxSubs=k>=900f?3:k>=250f?2:k>=90f?1:0;
      if(tier==0)maxSubs=Math.Min(maxSubs,1);else if(tier==1)maxSubs=Math.Min(maxSubs,2);
      if(tier==4)maxSubs=Math.Min(4,maxSubs+1);
      float delay=.16f;
      for(int i=0;i<maxSubs;i++){
        float ang=Rand(0f,6.283185f);float off=peak*(.20f+.48f*Rand01());
        Vector3 op=p+new Vector3((float)Math.Cos(ang)*off,Math.Max(0f,p.Y-floor)*Rand(.15f,.45f)+big*.03f,(float)Math.Sin(ang)*off);
        QueueSub(idx,op,delay,Math.Max(30f,k*Rand(.06f,.19f)),Rand(.30f,.52f),(byte)1);
        delay+=Rand(.22f,.52f);
      }
      if(++fxSequence<=4||fxSequence%24==0)
        Log("Explosion | seeded kg="+Math.Round(k)+" "+(surface?"surface":"airborne")+" peak="+Math.Round(peak)+" s="+Math.Round(fd,2)+" sub="+maxSubs+" slot="+slot);
    }
    static void SpawnSecondary(SubFx s){
      int idx=BlastSlot();if(idx<0)return;
      float peak=Math.Max(3.2f,s.PeakRadius);
      Vector3 origin=s.Offset;
      if(origin.Y<s.Floor+.2f)origin.Y=s.Floor+.2f;
      Vector3 radial=origin-s.ParentCenter;radial.Y=0f;radial=FxMath.SafeNorm(radial,Vector3.UnitX);
      Vector3 vel=s.ParentVelocity*.42f+radial*peak*.34f+Vector3.UnitY*peak*.12f;
      bool surface=origin.Y-s.Floor<peak*.75f;
      fxSequence++;
      blasts[idx]=new BlastFx{Active=true,Airborne=!surface,Center=origin,Velocity=vel,Floor=s.Floor,PeakRadius=peak,
        Radius=Math.Max(.35f,peak*.10f),Age=0f,FireDuration=Math.Max(.45f,s.FireDuration*Rand(.42f,.62f)),
        Stretch=surface ? .95f : 1.18f,Seed=Rand01(),Kg=s.PeakKg,Slot=-1,Depth=s.Depth,Id=(uint)fxSequence};
      // Secondary pops always throw a bright ember fan.
      EmitSparkFan(origin,vel,peak,Math.Max(8,(int)(10+peak*.7f)));
      if(++fxSequence<=6||fxSequence%24==0)Log("Explosion | secondary kg="+Math.Round(s.PeakKg)+" peak="+Math.Round(peak)+" delay="+Math.Round(s.Age,2)+" depth="+s.Depth);
    }
    static void SpawnWreck(Vector3 p,float floor,float kg,bool satellite,int depth,float radiusOverride){
      int idx=-1;
      for(int i=0;i<wrecks.Length;i++)if(!wrecks[i].Active){idx=i;break;}
      if(idx<0){
        float oldest=-1f;for(int i=0;i<wrecks.Length;i++){float f=wrecks[i].Age/wrecks[i].Life;if(f>oldest){oldest=f;idx=i;}}
        if(oldest>0f&&oldest<0.75f&&depth>0)return;
        if(oldest<0f)idx=0;
      }
      float k=Math.Max(15f,Math.Min(12000f,kg));
      float r=radiusOverride>0f?radiusOverride:(1.15f+.19f*(float)Math.Pow(k,1.0/3));
      if(satellite)r*=.62f;
      r=Math.Max(1.25f,Math.Min(5.9f,r));
      float h=r*(3.15f+1.05f*Rand01());
      float life=Math.Max(30f,Math.Min(155f,25f+(float)Math.Pow(k,1.0/3.0)*5.3f));
      if(satellite)life*=.82f;
      wrecks[idx]=new WreckFx{Active=true,Pos=new Vector3(p.X,floor+.01f,p.Z),Radius=r,Height=h,
        Age=0f,Life=Math.Min(10f,life),Strength=0f,Want=1f,Seed=Rand01(),LostGame=0f,NextSmokeAt=Rand(1.2f,3.2f),Depth=depth};
    }
    static bool WreckCoveredByGameFire(ref WreckFx w){
      float reach=w.Radius*1.7f+2.8f;
      return NearbyFire(w.Pos,reach,false)>=0;
    }
    static int LaunchSmoke(Vector3 pos,Vector3 vel,float radius,float life,float strength,byte source){
      int s=SmokeSlot();if(s<0)return -1;
      float stretch=radius*Rand(1.05f,1.3f);
      smokeFx[s]=new SmokeFx{Active=true,Pos=pos,Vel=vel,BaseWind=FxWind(),Axis=FxMath.SafeNorm(Vector3.UnitY+vel*.05f,Vector3.UnitY),
        Age=0f,Life=Math.Max(4f,life),Radius=radius,BaseRadius=radius,Stretch=stretch,BaseStretch=stretch,
        Strength=Math.Max(.05f,Math.Min(1.2f,strength)),Seed=Rand01(),Source=source};
      return s;
    }
    static void TrackChunk(int index){
      for(int i=0;i<trackedChunkCount;i++)if(trackedChunkIndices[i]==index){trackedChunkLinger[i]=0f;return;}
      if(trackedChunkCount<trackedChunkIndices.Length){trackedChunkIndices[trackedChunkCount]=index;trackedChunkLinger[trackedChunkCount]=0f;trackedChunkCount++;}
    }
    static bool ReadChunk(int index,out Vector3 p,out Vector3 v,out float radius,out float burn,out float trail,out float age,out bool gone){
      p=Vector3.Zero;v=Vector3.Zero;radius=0f;burn=0f;trail=0f;age=0f;gone=true;
      var arr=chunkList.GetValue(null) as Array;if(arr==null||index<0||index>=arr.Length)return false;
      int n=(int)chunkCount.GetValue(null);if(index>=n)return false;
      object c=arr.GetValue(index);p=(Vector3)chunkP.GetValue(c);v=(Vector3)chunkV.GetValue(c);
      float s=(float)chunkS.GetValue(c);burn=(float)chunkBurn.GetValue(c);trail=(float)chunkTrail.GetValue(c);age=(float)chunkAge.GetValue(c);
      gone=(bool)chunkGone.GetValue(c);radius=Math.Max(.16f,Math.Min(1.35f,.22f+.30f*s));
      return true;
    }
    static void EmitSmokePuff(Vector3 p,Vector3 v,float size,float growth,float life,float opacity,Vector3 color,float drag,float rise,float heat,float cool){
      if(FxBudget(1)<=0)return;
      puff(0,p,v,size,growth,Math.Max(.5f,life),opacity,color,drag,rise,heat,cool);
    }
    static void EmitEmber(Vector3 p,Vector3 v,float size,float life,float glow){
      if(FxBudget(1)<=0)return;
      float seed=Rand01();
      if(seed<.24f){
        puff(4,p,v,size*Rand(1.3f,2.2f),0f,life*Rand(.55f,1f),Math.Max(.3f,glow),new Vector3(1f,.42f+seed*.25f,.11f+seed*.1f),.5f,Rand(-.15f,.25f),0f,0f);
      }else{
        puff(3,p,v,size,0f,life,Rand(.55f,1f),Vector3.Zero,Rand(.25f,.7f),Rand(.02f,.16f),0f,0f);
      }
    }
    static void EmitSparkFan(Vector3 origin,Vector3 baseVel,float scale,int count){
      int em=Math.Max(0,Math.Min(count,(int)(count*Math.Max(.15f,fxq.EmberScale))));
      for(int i=0;i<em&&FxBudget(1)>0;i++){
        Vector3 d=RandVector();d.Y=Math.Abs(d.Y)*.85f+.08f;d=FxMath.SafeNorm(d,Vector3.UnitY);
        Vector3 p=origin+d*scale*Rand(.05f,.18f);
        Vector3 v=baseVel*.35f+d*scale*Rand(.38f,1.15f)+Vector3.UnitY*scale*.18f;
        EmitEmber(p,v,Rand(.025f,.06f)*Math.Max(.7f,Math.Min(1.8f,scale*.06f)),Rand(2.6f,7.5f),Rand(.6f,1.05f));
      }
    }
    static void EmitGroundRing(Vector3 center,float floor,float peak,int count){
      int n=Math.Max(8,Math.Min(count,(int)(count*.9f*Math.Max(.25f,fxq.DensityScale))));
      int budget=FxBudget(96);if(budget<=0)return;if(n>budget)n=budget;
      float r0=Math.Max(.8f,peak*.16f);
      for(int i=0;i<n;i++){
        float a=((float)i+Rand(-.4f,.4f))*6.283185f/n;
        Vector3 rad=Radial(a);
        Vector3 p=new Vector3(center.X+rad.X*r0,Math.Max(floor+.35f,center.Y-peak*.05f),center.Z+rad.Z*r0);
        float speed=peak*Rand(.34f,.95f);
        Vector3 v=rad*speed+Vector3.UnitY*peak*Rand(.04f,.16f);
        bool water=false;
        float size=Math.Max(.35f,peak*Rand(.045f,.085f));
        float life=Rand(1.7f,3.8f);
        puff(water?(byte)2:(byte)1,p,v,size,size*Rand(1.2f,2.0f),life,Rand(.34f,.56f),new Vector3(.22f,.19f,.155f)*Rand(.75f,1.2f),Rand(1.4f,2.0f),Rand(.5f,1.6f),0f,0f);
      }
    }
    static void AdvanceFx(float dt){
      dt=Math.Min(.1f,dt);if(dt<=0f)return;
      fxClock+=dt;
      float clockNow=simTime!=null?(float)simTime.GetValue(null):fxClock;
      if(lastSimClock>=0f&&clockNow<lastSimClock-.25f)ResetFx(); // scenario retry/reload without passing through the menu
      lastSimClock=clockNow;fxGameTime=clockNow;fxNightValue=FxNight();
      Vector3 wind=FxWind();fxWindLen=wind.Length();
      object savedRng=randomState.GetValue(null),savedLast=last.GetValue(null);
      try{
        SnapshotFires();
        // Scheduled secondary bursts first so their blast slots are live in the same frame.
        for(int i=0;i<subs.Length;i++){
          if(!subs[i].Active)continue;
          SubFx s=subs[i];s.Age+=dt;subs[i]=s;
          if(s.Age>=s.Delay){
            subs[i].Active=false;
            SpawnSecondary(s);
          }
        }
        activeBlastCount=0;activeSmokeCount=0;activeWreckCount=0;activePoolCount=0;
        for(int i=0;i<blasts.Length;i++){
          if(!blasts[i].Active)continue;
          AdvanceBlast(i,dt,wind);
          if(blasts[i].Active)activeBlastCount++;
        }
        for(int i=0;i<wrecks.Length;i++){
          if(!wrecks[i].Active)continue;
          AdvanceWreck(i,dt,wind);
          if(wrecks[i].Active)activeWreckCount++;
        }
        ScanPools(dt,wind);
        for(int i=0;i<smokeFx.Length;i++){
          if(!smokeFx[i].Active)continue;
          SmokeFx s=smokeFx[i];s.Age+=dt;
          if(s.Age>=s.Life){s.Active=false;smokeFx[i]=s;continue;}
          FxMath.SmokeStep(ref s.Pos,ref s.Vel,ref s.Radius,ref s.Stretch,ref s.Axis,s.Age,s.Life,s.BaseRadius,s.BaseStretch,wind,dt);
          smokeFx[i]=s;activeSmokeCount++;
        }
        AdvanceTrackedChunks(dt,wind);
        if(fxClock-fxLastReportTime>20f&&(activeBlastCount+activeWreckCount+activePoolCount+activeSmokeCount+trackedChunkCount)>0){
          fxLastReportTime=fxClock;
          Log("FX | blasts="+activeBlastCount+" wrecks="+activeWreckCount+" pools="+activePoolCount+" smoke="+activeSmokeCount+" burningChunks="+trackedChunkCount+" tier="+fxq.ActiveTier+" samples="+fxq.ActiveRaySteps);
        }
      }finally{
        if(savedRng!=null)randomState.SetValue(null,savedRng);
        if(savedLast!=null)last.SetValue(null,savedLast);
      }
    }
    static void AdvanceBlast(int i,float dt,Vector3 wind){
      BlastFx b=blasts[i];b.Age+=dt;
      float fd=b.FireDuration;
      float t=b.Age/fd;
      b.Radius=FxMath.BlastRadius(b.PeakRadius,b.Age,fd);
      float minY=b.Airborne?b.Floor+Math.Max(.35f,b.PeakRadius*.16f):b.Floor+.34f*b.Radius;
      b.Rise=FxMath.BlastStep(ref b.Center,ref b.Velocity,b.Age,fd,b.Airborne,minY,b.PeakRadius,wind,dt);
      if(b.Airborne)b.Center.Y=Math.Max(b.Center.Y,minY);
      b.Stretch=b.Airborne?1.15f+.55f*FxMath.Sat(t):.95f+.35f*FxMath.Sat(t);
      if(!b.GroundRing&&!b.Airborne&&b.Age>=.035f){
        b.GroundRing=true;
        int tier=fxq.ActiveTier;int ring=(int)(32f+b.PeakRadius*(tier==0?1.5f:tier==4?3.2f:2.3f));
        EmitGroundRing(b.Center,b.Floor,b.PeakRadius,ring);
      }
      // Long-lived native smoke puffs preserve the stock smoke look while the volumetric column ages for a minute.
      if(b.Age<fd*2.5f+2.5f){
        int tier=fxq.ActiveTier;
        float rate=(tier==0?4.5f:tier==1?6.5f:tier==2?8f:tier==3?9.5f:11f)*fxq.SmokeScale*fxq.ActiveSmokeLife/100f*(.55f+.45f*Math.Min(1f,b.PeakRadius/28f));
        float f=Math.Min(1f,Math.Max(0f,(b.Age-.18f)/(fd*1.3f+1.2f)));
        float cool=fxq.ActiveSmokeLife/100f;
        int count=(int)(rate*(1.15f-f*.35f)*dt+Rand01());
        int budget=FxBudget(Math.Min(8,count));if(count>budget)count=budget;
        for(int k=0;k<count;k++){
          float a=Rand(0f,6.283185f);float rr=b.Radius*Rand(.08f,.38f);
          Vector3 p=b.Center+Radial(a)*rr+Vector3.UnitY*b.Radius*Rand(.15f,.55f);
          float life=Rand(11f,21f)*cool*(.65f+.35f*Math.Min(1.5f,b.PeakRadius/24f));
          float shade=Rand(.035f,.075f)*(1f+.22f*f);
          Vector3 v=b.Velocity*.30f+wind*Rand(.2f,.6f)+Vector3.UnitY*(b.PeakRadius*Rand(.06f,.16f)+.8f)+Radial(a)*Rand(-.4f,.8f);
          EmitSmokePuff(p,v,b.Radius*Rand(.20f,.36f),b.Radius*Rand(.06f,.12f),life,Rand(.45f,.68f),new Vector3(shade,shade*.94f,shade*.89f),.72f,Rand(1.8f,3.4f),Math.Max(0f,.24f-.3f*f),.6f);
        }
      }
      // Embers and burning fragments fill the blast cloud and arc down under gravity.
      if(b.Age<Math.Min(3.2f,fd+.9f)){
        float rate=(fxq.ActiveTier==0?18f:34f)*fxq.EmberScale*Math.Max(.2f,fxq.ActiveDebris/100f);
        float rateNow=rate*(1f-.55f*FxMath.Sat(b.Age/(fd+.8f)));
        int count=(int)(rateNow*dt+Rand01());
        int budget=FxBudget(Math.Min(6,count));if(count>budget)count=budget;
        for(int k=0;k<count;k++){
          Vector3 d=RandVector();d.Y=Math.Abs(d.Y)*.8f+.05f;d=FxMath.SafeNorm(d,Vector3.UnitY);
          Vector3 p=b.Center+d*b.Radius*Rand(.10f,.72f);
          Vector3 v=b.Velocity*.45f+d*b.PeakRadius*Rand(.16f,.62f)+Vector3.UnitY*b.PeakRadius*Rand(.08f,.28f);
          EmitEmber(p,v,Rand(.025f,.06f)*Math.Max(.7f,Math.Min(1.8f,b.PeakRadius*.05f)),Rand(3.0f,8.5f),Rand(.55f,1.05f));
        }
      }
      // Volumetric smoke columns: staged launches keep the trail fed for many seconds.
      int maxVols=b.PeakRadius>24f?5:b.PeakRadius>12f?4:b.PeakRadius>6f?3:2;
      int tierq=fxq.ActiveTier;if(tierq==0)maxVols=Math.Min(maxVols,2);else if(tierq==1)maxVols=Math.Min(maxVols,3);
      float ts=Math.Max(.45f,Math.Min(1.35f,fd*.6f));
      while(b.SmokeVols<maxVols&&b.Age>=SmokeVolThresholds[b.SmokeVols]*ts){
        Vector3 a=RandVector();a.Y=Math.Abs(a.Y)*.5f;a=FxMath.SafeNorm(a,Vector3.UnitY);
        float launchT=b.Age;
        float r0=Math.Max(3.2f,b.PeakRadius*Rand(.40f,.56f));
        Vector3 p=b.Center+a*b.Radius*Rand(.12f,.35f)+Vector3.UnitY*b.Radius*Rand(.10f,.35f);
        Vector3 v=b.Velocity*.22f+wind*.25f+Vector3.UnitY*(1.8f+b.PeakRadius*.055f)+a*.5f;
        float life=(19f+(float)Math.Pow(b.Kg,1.0/3)*3.1f)*Rand(.82f,1.18f)*fxq.ActiveSmokeLife/100f;
        float strength=Rand(.62f,.86f)*Math.Min(1.1f,.55f+b.PeakRadius*.018f)*(launchT<fd?1f:.75f);
        if(LaunchSmoke(p,v,r0,life,strength,0)<0)break;
        b.SmokeVols++;
      }
      // Hold the slot only through the fireball stage and the next pending smoke-column launch.
      float keep=fd*1.42f;
      if(b.SmokeVols<maxVols)keep=Math.Max(keep,SmokeVolThresholds[Math.Min(b.SmokeVols,SmokeVolThresholds.Length-1)]*ts+.2f);
      if(b.Age>keep)b.Active=false;
      blasts[i]=b;
    }
    static void AdvanceWreck(int i,float dt,Vector3 wind){
      WreckFx w=wrecks[i];w.Age+=dt;
      bool covered=WreckCoveredByGameFire(ref w);w.Covered=covered;
      if(w.Linked&&!covered){w.Active=false;wrecks[i]=w;return;}
      if(covered){w.Linked=true;w.LostGame=0f;if(w.Age<w.Life-5f)w.Want=1f;}
      else if(w.Linked){w.LostGame+=dt;if(w.LostGame>.35f)w.Want=0f;}
      if(w.Age>w.Life-5f)w.Want=0f;
      w.Strength+=(w.Want-w.Strength)*FxMath.Damp(w.Want>.5f?1.6f:.42f,dt);
      if(w.Want<=0f&&w.Strength<.025f&&w.Age>2f){w.Active=false;wrecks[i]=w;return;}
      Vector3 windLean=wind*Math.Max(.12f,Math.Min(1.1f,.075f+fxWindLen*.012f));
      Vector3 axis=FxMath.SafeNorm(Vector3.UnitY*1.55f+windLean,Vector3.UnitY);
      if(w.Strength>.04f){
        float rate=(.9f+w.Radius*.42f)*fxq.SmokeScale*fxq.ActiveSmokeLife/100f*(.35f+.65f*w.Strength)*(covered ? .26f : 1f);
        w.PuffTimer+=dt*rate;
        int made=0;
        while(w.PuffTimer>=1f&&made<3){
          w.PuffTimer-=1f;made++;
          Vector3 p=w.Pos+Vector3.UnitY*w.Height*Rand(.46f,.72f)+Radial(Rand(0f,6.283185f))*w.Radius*Rand(.1f,.65f);
          float life=Rand(13f,24f)*fxq.ActiveSmokeLife/100f;
          float shade=Rand(.042f,.078f);
          Vector3 v=axis*w.Height*Rand(.10f,.18f)+wind*Rand(.35f,.7f)+Vector3.UnitY*Rand(.8f,1.9f);
          EmitSmokePuff(p,v,Math.Max(.5f,w.Radius*Rand(.42f,.72f)),Math.Max(.25f,w.Radius*Rand(.10f,.18f)),life,Rand(.42f,.64f),new Vector3(shade,shade*.94f,shade*.89f),.52f,Rand(1.9f,3.2f),Rand(.02f,.10f),.35f);
        }
        if(w.Age>=w.NextSmokeAt&&w.Strength>.32f){
          float r0=Math.Max(2.5f,w.Radius*Rand(1.15f,1.5f));
          Vector3 p=w.Pos+Vector3.UnitY*w.Height*Rand(.58f,.76f);
          Vector3 v=axis*w.Height*.12f+wind*.45f+Vector3.UnitY*(2.1f+w.Radius*.45f);
          LaunchSmoke(p,v,r0,Rand(17f,27f)*fxq.ActiveSmokeLife/100f,Rand(.55f,.78f)*w.Strength,1);
          w.NextSmokeAt=w.Age+Rand(3.4f,6.2f)/Math.Max(.45f,Math.Min(1.35f,w.Radius*.25f));
        }
        w.EmberTimer+=dt*(2.8f+w.Radius*1.2f)*fxq.EmberScale*w.Strength*(covered ? .45f : 1f);
        int embers=0;
        while(w.EmberTimer>=1f&&embers<4){
          w.EmberTimer-=1f;embers++;
          Vector3 p=w.Pos+Vector3.UnitY*w.Height*Rand(.06f,.42f)+Radial(Rand(0f,6.283185f))*w.Radius*Rand(0f,.8f);
          Vector3 v=axis*w.Height*Rand(.10f,.28f)+RandVector()*w.Radius*Rand(.1f,.32f)+wind*.35f;
          EmitEmber(p,v,Rand(.03f,.065f)*Math.Max(.8f,Math.Min(1.6f,w.Radius*.22f)),Rand(3.2f,8.5f),Rand(.5f,1f));
        }
        if(w.EmberTimer>4f)w.EmberTimer=0f;
        if(w.PuffTimer>4f)w.PuffTimer=0f;
      }
      wrecks[i]=w;
    }
    static void ScanPools(float dt,Vector3 wind){
      // Mark all known pools unseen, then refresh from the game's fuel spill list.
      for(int i=0;i<pools.Length;i++)if(pools[i].Active){PoolFx p=pools[i];p.SeenThisTick=false;pools[i]=p;}
      var arr=spillList.GetValue(null) as Array;int n=arr==null?0:Math.Min(arr.Length,(int)spillCount.GetValue(null));
      for(int si=0;si<n;si++){
        object box=arr.GetValue(si);
        float lit=(float)spillLit.GetValue(box),kg=(float)spillKg.GetValue(box);
        if(!(lit>.01f)||!(kg>=.5f))continue;
        Vector3 pos=(Vector3)spillP.GetValue(box);float radius=Math.Max(1.0f,(float)spillR.GetValue(box));bool water=(bool)spillWater.GetValue(box);
        int idx=-1;
        for(int j=0;j<pools.Length;j++)if(pools[j].Active&&pools[j].SpillIndex==si){idx=j;break;}
        if(idx<0)for(int j=0;j<pools.Length;j++)if(!pools[j].Active){idx=j;break;}
        if(idx<0)continue;
        if(!pools[idx].Active){
          pools[idx]=new PoolFx{Active=true,SpillIndex=si,Pos=pos,Radius=radius,Age=0f,Strength=0f,Want=1f,Seed=Rand01(),SeenAge=0f,NextSmokeAt=Rand(.7f,1.8f)};
        }
        PoolFx q=pools[idx];q.Pos=pos;q.Radius=Math.Max(q.Radius*0.92f,radius);q.Water=water;q.SeenThisTick=true;q.SeenAge=0f;q.Want=1f;
        pools[idx]=q;
      }
      for(int i=0;i<pools.Length;i++){
        if(!pools[i].Active)continue;
        PoolFx p=pools[i];p.Age+=dt;
        if(!p.SeenThisTick){p.SeenAge+=dt;if(p.SeenAge>2.2f)p.Want=0f;}
        bool wasMatched=p.Matched;p.Matched=NearbyFire(p.Pos,Math.Max(2.6f,p.Radius*1.3f),true)>=0;
        p.Strength+=(p.Want-p.Strength)*FxMath.Damp(p.Want>.5f?2.4f:.7f,dt);
        if(p.Want<=0f&&p.Strength<.03f){p.Active=false;pools[i]=p;continue;}
        p.Lean=Math.Max(.15f,Math.Min(1.35f,fxWindLen*.09f));
        p.Height=Math.Max(1.15f,Math.Min(6.4f,1.0f+p.Radius*(.62f+p.Lean*.35f)))*FxMath.Smooth(.05f,.55f,p.Strength);
        if(!p.Matched&&p.Strength>.04f){
          p.SmokeTimer+=dt*(1.4f+p.Radius*1.05f)*fxq.SmokeScale*p.Strength;
          int made=0;
          while(p.SmokeTimer>=1f&&made<3){
            p.SmokeTimer-=1f;made++;
            float a=Rand(0f,6.283185f);float rr=p.Radius*Rand(0f,.7f);
            Vector3 pt=p.Pos+new Vector3((float)Math.Cos(a)*rr,0f,(float)Math.Sin(a)*rr)+Vector3.UnitY*Rand(.3f,1.2f);
            float shade=Rand(.014f,.032f);
            Vector3 v=wind*Rand(.35f,.65f)+Vector3.UnitY*Rand(1.2f,2.8f)+Radial(a)*.4f;
            EmitSmokePuff(pt,v,Rand(.55f,1.15f)*Math.Min(2.2f,p.Radius*.55f),Rand(.35f,.65f),Rand(10f,19f)*fxq.ActiveSmokeLife/100f,Rand(.42f,.68f),new Vector3(shade,shade*.95f,shade*.9f),.6f,Rand(1.5f,2.8f),0f,.5f);
          }
          if(p.SmokeTimer>4f)p.SmokeTimer=0f;
          if(p.Age>=p.NextSmokeAt&&p.Strength>.28f){
            float r0=Math.Max(1.9f,p.Radius*1.15f);
            LaunchSmoke(p.Pos+Vector3.UnitY*(p.Height*.45f+1.2f),wind*.4f+Vector3.UnitY*(1.7f+p.Radius*.35f),r0,Rand(15f,24f)*fxq.ActiveSmokeLife/100f,Rand(.5f,.72f)*p.Strength,2);
            p.NextSmokeAt=p.Age+Rand(3.8f,6.5f);
          }
          p.EmberTimer+=dt*(1.8f+p.Radius*.8f)*fxq.EmberScale*p.Strength;
          int madeE=0;
          while(p.EmberTimer>=1f&&madeE<2){
            p.EmberTimer-=1f;madeE++;
            Vector3 pt=p.Pos+Radial(Rand(0f,6.283185f))*p.Radius*Rand(0f,.8f)+Vector3.UnitY*Rand(.1f,.6f);
            EmitEmber(pt,wind*.35f+Vector3.UnitY*Rand(1.2f,4.2f)+RandVector()*Rand(.4f,1.4f),Rand(.028f,.058f),Rand(2.6f,6.5f),Rand(.5f,1f));
          }
          if(p.EmberTimer>4f)p.EmberTimer=0f;
        }
        pools[i]=p;
        if(p.Strength>.05f)activePoolCount++;
      }
    }
    static void AdvanceTrackedChunks(float dt,Vector3 wind){
      renderChunkCount=0;
      for(int i=trackedChunkCount-1;i>=0;i--){
        int ci=trackedChunkIndices[i];Vector3 p,v;float radius,burn,trail,age;bool gone;
        if(!ReadChunk(ci,out p,out v,out radius,out burn,out trail,out age,out gone)||gone){
          trackedChunkIndices[i]=trackedChunkIndices[--trackedChunkCount];trackedChunkLinger[i]=trackedChunkLinger[trackedChunkCount];continue;
        }
        bool smolder=burn<=0f;
        if(smolder){
          // Game burn timers are short. Keep a charred, glowing remnant smouldering for several seconds
          // after the game flame goes out, then release the chunk slot.
          if(trackedChunkLinger[i]<=0f)trackedChunkLinger[i]=Rand(4.5f,8.5f);
          trackedChunkLinger[i]-=dt;
          if(trackedChunkLinger[i]<=0f){
            trackedChunkIndices[i]=trackedChunkIndices[--trackedChunkCount];trackedChunkLinger[i]=trackedChunkLinger[trackedChunkCount];continue;
          }
          burn=.06f+.30f*FxMath.Sat(trackedChunkLinger[i]/6f);
          if(trail>1.5f)trail=1.5f;
        }
        if(renderChunkCount<renderChunks.Length){
          renderChunks[renderChunkCount++]=new RenderChunkFx{Active=true,Index=ci,Pos=p,Vel=v,Radius=radius,Burn=burn,Trail=trail,Age=age};
        }
        float rate=(smolder?.8f:(2.4f+Math.Min(3.2f,burn)*1.2f))*fxq.EmberScale*fxq.ActiveDebris*.01f;
        if(Rand01()<rate*dt&&FxBudget(1)>0){
          Vector3 d=RandVector();d.Y=Math.Abs(d.Y)*.4f;
          EmitEmber(p+d*radius*.5f,v*.25f+d*Rand(1f,4f)+Vector3.UnitY*Rand(.6f,2.4f),Rand(.022f,.05f),Rand(1.4f,3.8f),Rand(.45f,.95f));
        }
        float srate=(smolder?.55f:1.5f)*fxq.SmokeScale*fxq.ActiveDebris*.01f;
        if(Rand01()<srate*dt&&FxBudget(1)>0){
          float life=Rand(6f,12f)*fxq.ActiveSmokeLife/100f;float shade=Rand(.045f,.08f);
          EmitSmokePuff(p-v*Rand(.02f,.18f)+RandVector()*.12f,v*.12f+wind*.3f+Vector3.UnitY*Rand(.6f,1.4f),Math.Max(.3f,radius*Rand(1.2f,2f)),Math.Max(.2f,radius*.8f),life,Rand(.32f,.5f),new Vector3(shade,shade*.95f,shade*.9f),.75f,1.4f,Rand(.02f,.08f),.45f);
        }
      }
    }
    // -------- Dynamic fire lighting (SetFrame prefix) --------
    static int lightCandCount;
    static void PushLight(Vector3 pos,Vector3 color,float intensity,float range,float heat,float priority){
      if(!(intensity>.003f)||!(range>.8f)||float.IsNaN(intensity))return;
      LightCand c=new LightCand{Pos=pos,Color=color*intensity,Range=range,Heat=FxMath.Sat(heat),Priority=priority};
      if(lightCandCount<MaxFxLights){
        int j=lightCandCount++;
        while(j>0&&lightCands[j-1].Priority<priority){lightCands[j]=lightCands[j-1];j--;}
        lightCands[j]=c;
      }else if(priority>lightCands[MaxFxLights-1].Priority){
        int k=MaxFxLights-1;
        while(k>0&&lightCands[k-1].Priority<priority){lightCands[k]=lightCands[k-1];k--;}
        lightCands[k]=c;
      }
    }
    static void InjectFireLights(){
      if(fxFault||lightsFault||!InGame())return;
      try{PrepareLights();}catch(Exception e){lightsFault=true;Log("Dynamic fire lighting stopped: "+e.GetBaseException().Message);}
    }
    static void PrepareLights(){
      if(!fxq.VolumesEnabled)return;
      int oldN=Math.Min(12,(int)lightCount.GetValue(null));Array arr=lightsField.GetValue(null) as Array;if(arr==null||arr.Length<12)return;
      lightCandCount=0;
      Vector3 org=(Vector3)viewOrigin.GetValue(null);
      float day=.42f+.90f*fxNightValue;
      float boost=fxq.ActiveLightBoost/100f;
      float gt=fxGameTime;
      // Candidate explosions and secondaries.
      for(int i=0;i<blasts.Length;i++){
        BlastFx b=blasts[i];if(!b.Active)continue;
        float t=b.Age/b.FireDuration;
        float flash=(float)Math.Exp(-b.Age*6.5f)*(b.Depth==0?1f:.62f);
        float glow=t<1.35f?(float)Math.Pow(FxMath.Sat(1.25f-t),1.15f):0f;
        if(flash<.004f&&glow<.015f)continue;
        float accent=b.Depth==0?1.28f:1f;
        float inten=(6.8f*flash+1.55f*glow)*day*boost*accent;
        float range=Math.Max(8f,Math.Min(135f,b.PeakRadius*accent*(1.55f+2.5f*flash+.72f*glow)));
        Vector3 pos=b.Center+Vector3.UnitY*b.Radius*.22f-org;
        float heat=FxMath.Sat(.25f+.75f*flash+.55f*glow);
        PushLight(pos,new Vector3(1f,.50f+.10f*flash,.16f+.15f*flash),inten,range,heat,200f+b.PeakRadius*3.5f+flash*120f);
      }
      // Visible persistent wreck fires.
      for(int i=0;i<wrecks.Length;i++){
        WreckFx w=wrecks[i];if(!w.Active||w.Strength<=.03f)continue;
        if(w.Covered)continue;
        float pulse=.84f+.16f*(float)Math.Sin(gt*11f+w.Seed*31f)+.08f*(float)Math.Sin(gt*27f+w.Seed*7f);
        float inten=(1.15f+.62f*w.Radius)*pulse*w.Strength*day*boost;
        float range=(17f+9.8f*w.Radius)*(.92f+.32f*fxNightValue);
        Vector3 pos=w.Pos+Vector3.UnitY*w.Height*.32f-org;
        PushLight(pos,new Vector3(1f,.38f,.10f),inten,range,w.Strength*pulse*.86f,95f+w.Radius*6.5f*w.Strength+w.Height*.3f);
      }
      // Active game fires: ground fuel pools, engines and wreck/structure fires.
      for(int i=0;i<fireSnapCount;i++){
        FireSnap f=fireSnaps[i];
        float pulse=.84f+.16f*(float)Math.Sin(gt*13f+i*5.3f)+.08f*(float)Math.Sin(gt*31f+i*2.1f);
        float inten=(.82f+f.Size*.96f)*pulse*day*boost;
        float range=Math.Min(86f,(16f+13f*f.Size)*(.94f+.34f*fxNightValue));
        float height=f.Node<0?Math.Max(1.4f,1.0f+Math.Min(2.2f,(float)Math.Sqrt(f.Size)*1.3f)*1.5f):1.6f+.8f*f.Size+2.5f*(float)Math.Pow(f.Size,1.08f);
        Vector3 pos=f.Pos+Vector3.UnitY*Math.Min(12f,height*.58f)-org;
        float pri=f.Node<0?80f+f.Size*7f:(f.Kind==1?88f+f.Size*7f:82f+f.Size*7f);
        float heat=FxMath.Sat(.45f+.32f*(float)Math.Sqrt(f.Size));
        PushLight(pos,new Vector3(1f,f.Kind==1 ? .40f : .385f,.10f),inten,range,heat*pulse,pri);
      }
      // Unmatched burning fuel pools (before the game turns them into ground fires).
      for(int i=0;i<pools.Length;i++){
        PoolFx p=pools[i];if(!p.Active||p.Matched||p.Strength<=.05f)continue;
        float pulse=.86f+.14f*(float)Math.Sin(gt*15f+p.Seed*23f);
        float inten=(.95f+.48f*p.Radius)*pulse*p.Strength*day*boost;
        float range=Math.Min(55f,(11f+5.5f*p.Radius)*(.94f+.3f*fxNightValue));
        Vector3 pos=p.Pos+Vector3.UnitY*(.45f+p.Height*.35f)-org;
        PushLight(pos,new Vector3(1f,.345f,.085f),inten,range,p.Strength*pulse*.82f,84f+p.Radius*5f);
      }
      // Tree and vegetation fires.
      if(woodList!=null){
        IList wood=woodList.GetValue(null) as IList;
        if(wood!=null){
          int cap=Math.Min(wood.Count,160);
          for(int i=0;i<cap;i++){
            object item=wood[i];if(item==null)continue;
            if((bool)treeDead.GetValue(item))continue;
            float heat=(float)treeHeat.GetValue(item)*FxMath.Sat(1f-(float)treeWet.GetValue(item));
            if(heat<.16f)continue;
            float x=(float)treeX.GetValue(item),y=(float)treeY.GetValue(item),z=(float)treeZ.GetValue(item),h=(float)treeH.GetValue(item);
            float pulse=.82f+.18f*(float)Math.Sin(gt*9.5f+i*3.7f);
            float inten=(.72f+1.05f*heat)*pulse*day*boost;
            float range=Math.Min(52f,(12f+h*.44f)*(.92f+.28f*fxNightValue));
            PushLight(new Vector3(x,y+h*.52f,z)-org,new Vector3(1f,.39f,.10f),inten,range,heat*.72f*pulse,56f+heat*h*.55f);
          }
        }
      }
      // Strongest burning flying chunk gets a small moving ember light.
      float bestChunk=0f;Vector3 chunkPos=Vector3.Zero;
      for(int i=0;i<renderChunkCount&&i<8;i++){
        RenderChunkFx c=renderChunks[i];float v=c.Burn*Math.Max(.35f,Math.Min(1.5f,c.Radius));if(v>bestChunk){bestChunk=v;chunkPos=c.Pos;}
      }
      if(bestChunk>0f)PushLight(chunkPos-org,new Vector3(1f,.40f,.11f),bestChunk*1.1f*day*boost,Math.Max(5f,4f+bestChunk*4f),.32f,30f+bestChunk);
      if(lightCandCount==0)return;
      // Keep non-fire native lights such as cockpit lamps and landing lights; drop warm omni fire lights that FireLights added.
      int kept=0;
      for(int i=0;i<oldN&&kept<MaxFxLights;i++){
        object b=arr.GetValue(i);Vector3 c=(Vector3)lightC.GetValue(b);float range=(float)lightRange.GetValue(b),outer=(float)lightOuter.GetValue(b);
        // Game fire/explosion lights use (1,.35-.40,.08-.11) and flashes (1,.56,.22).
        // Keep warmer native afterburner, rocket and gunfire lights (blue ratio >= .28).
        if(outer<-1.5f&&range>=6.5f&&c.Z<c.X*.25f&&c.Y<c.X*.585f)continue;
        keptLights[kept++]=new NativeLight{Pos=(Vector3)lightP.GetValue(b),Dir=(Vector3)lightD.GetValue(b),Color=c,Range=range,Outer=outer,Inner=(float)lightInner.GetValue(b)};
      }
      // Keep the most valuable native lights (spotlights first, then brightness x range) when slots are tight.
      for(int i=1;i<kept;i++){
        NativeLight item=keptLights[i];float score=NativeLightScore(ref item);int j=i;
        while(j>0&&NativeLightScore(ref keptLights[j-1])<score){keptLights[j]=keptLights[j-1];j--;}
        keptLights[j]=item;
      }
      // Leave at least a couple of slots for cockpit/landing lights when any non-fire lights exist;
      // fire and explosion lights still take priority over decorative lamps.
      int maxOurs=kept>=2?MaxFxLights-2:(kept==1?MaxFxLights-1:MaxFxLights);
      int ourCount=Math.Min(lightCandCount,maxOurs);
      int keepBudget=Math.Max(0,MaxFxLights-ourCount);
      if(kept>keepBudget)kept=keepBudget;
      int slot=0;
      for(int i=0;i<kept;i++){
        NativeLight n=keptLights[i];WriteLight(arr,slot++,n.Pos,n.Dir,n.Color,n.Range,n.Outer,n.Inner);
      }
      float heatScale=fxq.ActiveDistortion/100f;
      for(int i=0;i<ourCount&&slot<MaxFxLights;i++){
        LightCand c=lightCands[i];
        float marker=c.Heat*heatScale;
        WriteLight(arr,slot++,c.Pos,Vector3.Zero,c.Color,c.Range,-2f,marker);
      }
      lightCount.SetValue(null,slot);
    }
    static float NativeLightScore(ref NativeLight n){
      float lum=Math.Max(n.Color.X,Math.Max(n.Color.Y,n.Color.Z))*Math.Max(n.Range,.01f);
      return n.Outer>-1.5f?1000f+lum:lum;
    }
    static void WriteLight(Array arr,int slot,Vector3 pos,Vector3 dir,Vector3 color,float range,float outer,float inner){
      object box=arr.GetValue(slot);
      lightP.SetValue(box,pos);lightD.SetValue(box,dir);lightC.SetValue(box,color);lightRange.SetValue(box,range);lightOuter.SetValue(box,outer);lightInner.SetValue(box,inner);
      arr.SetValue(box,slot);
    }
    // -------- Adaptive performance --------
    public static void NoteRenderFrame(double seconds){
      if(!fxq.AdaptiveOn||!fxq.VolumesEnabled||fxFault)return;
      if(double.IsNaN(seconds)||seconds<=0.0||seconds>0.30)return;
      if(++adaptiveFrames<12)return;
      if(adaptiveEma<=0.0)adaptiveEma=seconds;else adaptiveEma=adaptiveEma*.93+seconds*.07;
      adaptiveCooldown=Math.Max(0,adaptiveCooldown-seconds);
      if(adaptiveEma>0.0205&&adaptiveCooldown<=0.0){
        adaptiveSlow+=seconds;adaptiveFast=0;
        if(adaptiveSlow>1.8){
          adaptiveSlow=0;
          int next=fxq.LowerTier();
          if(next<fxq.ActiveTier){
            fxq.Throttle=1f;fxq.ApplyTier(next);
            if(fxq.ActiveShader!=next&&next<4)fxq.ActiveShader=next;
            adaptiveCooldown=4.5;Log("Adaptive quality | slower frames ("+Math.Round(adaptiveEma*1000.0,1)+" ms) | tier="+next+" samples="+fxq.ActiveRaySteps);
          }else if(fxq.Throttle>0.56f){
            fxq.Throttle=Math.Max(.55f,fxq.Throttle-.15f);fxq.ApplyTier(fxq.ActiveTier);
            adaptiveCooldown=4.5;Log("Adaptive quality | lighter volume budget ("+Math.Round(adaptiveEma*1000.0,1)+" ms) | budget="+fxq.ActiveMaxVolumes);
          }
        }
      }else if(adaptiveEma<0.0125&&adaptiveCooldown<=0.0){
        adaptiveFast+=seconds;adaptiveSlow=0;
        if(adaptiveFast>7.0){
          adaptiveFast=0;
          if(fxq.Throttle<.999f){fxq.Throttle=Math.Min(1f,fxq.Throttle+.15f);fxq.ApplyTier(fxq.ActiveTier);adaptiveCooldown=5.0;Log("Adaptive quality | recovering volume budget="+fxq.ActiveMaxVolumes);}
          else if(fxq.ActiveTier<fxq.BaseTier){
            // A custom profile may be cheaper than an intermediate default tier, so restore it directly.
            int next=fxq.BaseTier==4?4:Math.Min(fxq.BaseTier,fxq.ActiveTier+1);fxq.ApplyTier(next);adaptiveCooldown=5.0;Log("Adaptive quality | fast frames | tier="+next+" samples="+fxq.ActiveRaySteps);
          }
        }
      }else{adaptiveSlow=adaptiveFast=0;}
    }
    internal static string FxDebugSummary(){
      return "tier="+fxq.ActiveTier+"/"+fxq.BaseTier+" shader="+fxq.ActiveShader+" maxVolumes="+fxq.ActiveMaxVolumes+" blasts="+activeBlastCount+" wrecks="+activeWreckCount+" smoke="+activeSmokeCount+" pools="+activePoolCount+" chunks="+trackedChunkCount;
    }
  }
}
