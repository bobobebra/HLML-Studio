using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Numerics;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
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
    // Legacy contiguous-run bookkeeping kept for compatibility with existing offline tests.
    static readonly int[] runs=new int[256];
    static int runCount;
    static bool runsReported;
    public static void BeginRuns(){runCount=0;}
    public static void MarkRun(int slot,int start){
      if(slot!=runCount||slot<0||slot>=runs.Length||start<0||(slot>0&&start<runs[slot-1])){runCount=-1;return;}
      runs[runCount++]=start;
    }
    public static IEnumerable<CodeInstruction> CaptureRuns(IEnumerable<CodeInstruction> instructions){
      var ops=new List<CodeInstruction>(instructions);int hits=0;
      for(int i=0;i<ops.Count;i++){
        yield return ops[i];
        if(i<4||ops[i].opcode!=OpCodes.Stloc_1||ops[i-1].opcode!=OpCodes.Ldobj||ops[i-2].opcode!=OpCodes.Ldelema||
           ops[i-3].opcode!=OpCodes.Ldloc_0||ops[i-4].opcode!=OpCodes.Ldsfld||!fireList.Equals(ops[i-4].operand))continue;
        yield return new CodeInstruction(OpCodes.Ldloc_0);yield return new CodeInstruction(OpCodes.Ldarg_3);
        yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("MarkRun"));hits++;
      }
      if(hits!=1)throw new InvalidDataException("Fire sprite loop changed");
    }
    static bool sourceError,volumesReported;
    static void BindSources(Type g,Harmony h,bool check){
      var draw=StaticVoid(g,"DrawPuffs");
      try{new List<CodeInstruction>(InsertSources(InspectInstructions(draw)));}
      catch(Exception e){throw new InvalidDataException("DrawPuffs fire layout: "+e.Message,e);}
      if(!check){h.Patch(draw,transpiler:new HarmonyMethod(typeof(Host),"InsertSources"));}
      Log("Fire volumes | sustained fires, pools, debris, trees, blasts and long smoke "+(check?"checked":"installed"));
    }
    const int MaxVolumeCandidates=640;
    struct VolumeCand {
      public int Kind;
      public Vector3 Pos,Axis;
      public float Width,Age,Opacity,Length,Seed,Aux;
      public bool NativeBacked; // source has a native kind-6 flame card that must not be lost
    }
    static readonly VolumeCand[] vcand=new VolumeCand[MaxVolumeCandidates];
    static readonly float[] vkey=new float[MaxVolumeCandidates];
    static readonly int[] vidx=new int[MaxVolumeCandidates];
    static readonly int[] vpick=new int[MaxVolumeCandidates];
    static int vcandCount,vNativeCount;static bool vNativeOverflow;
    static Vector3 vOrg,vEye;
    static void PushCand(int kind,Vector3 worldPos,float width,float age,float opacity,float length,Vector3 unitAxis,float aux,float seed,float priority,bool nativeBacked){
      if(vcandCount>=MaxVolumeCandidates){if(nativeBacked)vNativeOverflow=true;return;}
      if(!(width>.012f)||!(length>.02f)||!(opacity>.003f)||float.IsNaN(opacity)||float.IsNaN(width)||float.IsNaN(length))return;
      if(float.IsNaN(unitAxis.X)||float.IsNaN(unitAxis.Y)||float.IsNaN(unitAxis.Z)||unitAxis.LengthSquared()<1e-8f)unitAxis=Vector3.UnitY;
      unitAxis=FxMath.SafeNorm(unitAxis,Vector3.UnitY);
      if(float.IsNaN(seed))seed=.5f;
      seed=seed-(float)Math.Floor(seed);if(seed<0f)seed+=1f;
      // Keep the packed kind+seed strictly inside the kind's unit interval under float rounding.
      if(seed>.994f)seed=.994f;
      float dist=(worldPos-vOrg-vEye).Length();
      float score=priority/(1f+dist*.0032f);
      vcand[vcandCount]=new VolumeCand{Kind=kind,Pos=worldPos,Axis=unitAxis,Width=width,Age=age,Opacity=opacity,Length=length,Seed=seed,Aux=aux,NativeBacked=nativeBacked};
      vkey[vcandCount]=-score;vidx[vcandCount]=vcandCount;vcandCount++;
      if(nativeBacked)vNativeCount++;
    }
    static float PoolRadiusAt(Vector3 pos){
      for(int i=0;i<pools.Length;i++){
        if(!pools[i].Active||pools[i].Strength<=.02f)continue;
        if(Vector3.DistanceSquared(pools[i].Pos,pos)<9f)return Math.Max(pools[i].Radius,1f);
      }
      return 0f;
    }
    static Vector3 HorizontalWind(Vector3 wind){
      Vector3 h=new Vector3(wind.X,0f,wind.Z);float l=h.Length();return l>.05f?h/l:Vector3.Zero;
    }
    static float WindLean(Vector3 wind){
      float l=new Vector3(wind.X,0f,wind.Z).Length();
      return Math.Max(.12f,Math.Min(1.45f,.16f+l*.085f));
    }
    static float ApproxFlameHeight(float size){return .2f+8.8f*(float)Math.Pow(Math.Max(0f,size),1.08f);}
    public static IEnumerable<CodeInstruction> InsertSources(IEnumerable<CodeInstruction> instructions){
      int flames=0,wood=0;
      foreach(var op in instructions){
        if(MethodCall(op,"Flames"))flames++;
        yield return op;
        if(MethodCall(op,"WoodFlames"))wood++;
        if(MethodCall(op,woodList==null?"Flames":"WoodFlames")){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("AddVolumes"));
        }
      }
      // The shipped game has one draw path. Recompiled reference sources duplicate the pinned block,
      // so accept any number of matched Flames/WoodFlames pairs and instrument each pair.
      if(flames<1||wood!=(woodList==null?0:flames))throw new InvalidDataException("Particle sorting layout changed");
    }
    // Fire.seed is an animated soot counter. Never use it to orient or translate flame noise.
    static float AnchorSeed(int a,int b){
      unchecked{
        uint h=(uint)a*2654435761u ^ (uint)b*2246822519u;
        h^=h>>16;h*=3266489917u;h^=h>>16;
        return (h&65535u)/65536f;
      }
    }
    static void BuildCandidates(){
      vcandCount=0;vNativeCount=0;vNativeOverflow=false;
      if(!fxq.VolumesEnabled)return;
      vOrg=(Vector3)viewOrigin.GetValue(null);vEye=(Vector3)viewEye.GetValue(null);
      Vector3 wind=FxWind();Vector3 hwind=HorizontalWind(wind);float lean=WindLean(wind);
      float intensity=(float)Math.Sqrt(Math.Max(0f,fxq.DensityScale));
      // 1. Primary and secondary fireballs. age / aux(duration) drives the volumetric kernel.
      for(int i=0;i<blasts.Length;i++){
        BlastFx b=blasts[i];if(!b.Active)continue;
        float t=b.Age/b.FireDuration;if(t>=1.38f)continue;
        float op=FxMath.Sat((1.38f-t)/.42f)*FxMath.Sat(.55f+b.Age*30f);
        if(op<.01f)continue;
        Vector3 axis=FxMath.SafeNorm(Vector3.UnitY+wind*.035f+b.Velocity*.035f,Vector3.UnitY);
        // Enlarge the visible fireball independently of blast motion, debris and smoke.
        float visualRadius=b.Radius*(b.Depth==0?1.40f:1.13f);
        PushCand((int)VolKind.Blast,b.Center,visualRadius,b.Age,op*Math.Min(1f,.75f+b.PeakRadius*.022f),visualRadius*b.Stretch,axis,b.FireDuration,b.Seed,520f+b.PeakRadius*4f+(b.Depth==0?30f:0f)+op*40f,false);
      }
      // 2. Burning fuel pools that the game has lit but not yet converted into ground fires.
      for(int i=0;i<pools.Length;i++){
        PoolFx p=pools[i];if(!p.Active||p.Matched||p.Strength<=.04f)continue;
        float r=p.Radius*(.86f+.16f*FxMath.Smooth(0f,1.3f,p.Age));
        PushCand((int)VolKind.Pool,p.Pos,r,p.Age,p.Strength*intensity,p.Height,hwind,lean,p.Seed,430f+p.Radius*9f,false);
      }
      // 3. Persistent wreckage fires (unless an overlapping game fire already renders that bed).
      for(int i=0;i<wrecks.Length;i++){
        WreckFx w=wrecks[i];if(!w.Active||w.Strength<=.035f)continue;
        if(w.Covered)continue;
        Vector3 axis=FxMath.SafeNorm(Vector3.UnitY*1.5f+wind*lean*.55f,Vector3.UnitY);
        float h=w.Height*(.58f+.42f*FxMath.Sat(w.Strength));
        PushCand((int)VolKind.Plume,w.Pos,w.Radius*(.92f+.10f*w.Strength),w.Age,w.Strength*intensity*1.05f,h,axis,.65f,w.Seed,440f+w.Radius*13f+w.Height*.35f,false);
      }
      // 4. Live game fires: ground fuel beds, aircraft engines and wreck/structure fires.
      var fires=fireList.GetValue(null) as Array;
      if(fires!=null){
        int n=Math.Min(Math.Min(fires.Length,36),(int)fireCount.GetValue(null));
        for(int i=0;i<n;i++){
          object box=fires.GetValue(i);float size=(float)fireSize.GetValue(box);
          if(!(size>.06f)||float.IsNaN(size))continue;
          Vector3 world=FirePos(box);
          int node=(int)fireNode.GetValue(box);byte fk=(byte)fireKind.GetValue(box);
          float age=(float)fireAge.GetValue(box);float seed=AnchorSeed(node+2,fk+1);
          Vector3 vel=NodeVelocity(node);float speed=vel.Length();
          if(speed>160f)continue;
          float vis=FxMath.Sat(1.2f-(speed-25f)/110f);
          float op=FxMath.Sat(Math.Min(1f,size*2.6f)*Math.Min(1f,.32f+age*4f)*vis)*intensity;
          if(op<.012f)continue;
          if(node<0){
            float pr=PoolRadiusAt(world);
            float radius=Math.Max(1.25f,pr>0f?pr*1.08f:.88f+1.35f*size);
            float baseH=1.15f+.62f*(float)Math.Sqrt(Math.Max(0f,size*9f))+Math.Min(1.2f,Math.Max(0f,pr-2f)*.35f);
            float height=Math.Max(1.35f,Math.Min(5.3f,baseH));
            PushCand((int)VolKind.Pool,world,radius,age,op*1.06f,height,hwind,lean,seed,450f+radius*12f+size*6f,true);
          }else if(fk==1){
            // Aircraft and engine fires: compact, boiling and sooty, never a long smooth exhaust jet.
            float height=Math.Max(2.1f,Math.Min(9.5f,ApproxFlameHeight(size)*(speed>22f ? .58f : .78f)));
            Vector3 target=FxMath.SafeNorm(Vector3.UnitY*2.6f-vel*.34f+wind*.35f,Vector3.UnitY)*height;
            // The game increments Fire.seed as soot spreads, so use a stable history key for smoothing.
            target=SteadyFlame(i,node,seed,age,target);
            float width=Math.Max(.62f,Math.Min(2.45f,.58f+.42f*size));
            PushCand((int)VolKind.Engine,world,width,age,op*1.04f,target.Length(),target,.55f,seed,468f+size*11f,true);
          }else{
            float height=Math.Max(2.6f,Math.Min(17f,ApproxFlameHeight(size)*1.02f));
            // The native card axis oscillates. Only airflow bends the continuous plume.
            Vector3 raw=FxMath.SafeNorm(Vector3.UnitY*4f+wind*.22f-vel*.24f,Vector3.UnitY)*height;
            raw=SteadyFlame(i,node,seed,age,raw);
            float width=Math.Max(.9f,Math.Min(5.65f,.82f+.89f*size));
            Vector3 dir=FxMath.SafeNorm(raw,Vector3.UnitY);float len=Math.Max(2.4f,Math.Min(height*1.35f,raw.Length()));
            float pri=(fk==1?462f:452f)+size*13f+Math.Min(10f,width*2f);
            PushCand((int)VolKind.Plume,world,width,age,op,len,dir,.5f,seed,pri,true);
          }
        }
      }
      // 5. Tree and vegetation fires. Native flame cards are replaced by a crown-filling irregular volume.
      if(woodList!=null){
        IList wood=woodList.GetValue(null) as IList;
        if(wood!=null){
          int cap=wood.Count;
          for(int i=0;i<cap&&i<4096;i++){
            object item=wood[i];if(item==null)continue;
            float wet=(float)treeWet.GetValue(item);float heat=(float)treeHeat.GetValue(item)*FxMath.Sat(1f-wet);
            if(heat<.055f)continue;
            float x=(float)treeX.GetValue(item),y=(float)treeY.GetValue(item),z=(float)treeZ.GetValue(item),h=(float)treeH.GetValue(item),t=(float)treeT.GetValue(item);
            if(h<1.2f)continue;
            Vector3 world=new Vector3(x,y,z);
            float width=Math.Max(.95f,Math.Min(5.8f,h*.27f));
            float height=Math.Min(h*1.08f,h*(.46f+.36f*heat)+.7f);
            Vector3 axis=FxMath.SafeNorm(Vector3.UnitY*1.7f+wind*lean*.35f,Vector3.UnitY);
            PushCand((int)VolKind.Tree,world+Vector3.UnitY*(h*.06f),width,t,Math.Min(1f,.12f+heat*1.02f)*intensity,height,axis,FxMath.Sat(h/18f),AnchorSeed((int)(x*8),(int)(z*8)),365f+heat*40f+h*.8f,true);
          }
        }
      }
      // 6. Independently burning debris tracked from the game's own flying chunks (plus brief smouldering after landing).
      if(fxq.ActiveDebris>0)for(int i=0;i<renderChunkCount&&i<renderChunks.Length;i++){
        RenderChunkFx c=renderChunks[i];if(!c.Active||c.Burn<=0f||c.Radius<.05f)continue;
        // Use the current render pose, even between fixed simulation ticks.
        float radiusNow;bool gone;
        if(!ReadChunk(c.Index,out c.Pos,out c.Vel,out radiusNow,out c.Burn,out c.Trail,out c.Age,out gone)||gone||c.Burn<=0f)continue;
        Vector3 axis=FxMath.SafeNorm(Vector3.UnitY*1.35f-c.Vel*.32f+wind*.2f,Vector3.UnitY);
        float ds=Math.Max(.2f,Math.Min(1.6f,fxq.ActiveDebris*.01f));
        float tail=Math.Max(.45f,Math.Min(5.0f,(.42f+c.Trail*1.9f+c.Vel.Length()*.075f)*(.75f+.25f*ds)));
        float dist=(c.Pos-vOrg-vEye).Length();
        PushCand((int)VolKind.Debris,c.Pos,c.Radius,c.Age,Math.Min(1f,(.32f+c.Burn*.82f)*ds),tail,axis,FxMath.Sat(.35f+.35f*c.Burn),AnchorSeed(c.Index,11),330f+Math.Max(0f,90f-dist*.12f),false);
      }
      // 7. Long-lived dispersing volumetric smoke columns.
      for(int i=0;i<smokeFx.Length;i++){
        SmokeFx s=smokeFx[i];if(!s.Active)continue;
        float t=FxMath.Sat(s.Age/s.Life);float op=FxMath.SmokeOpacity(s.Strength,s.Age,s.Life)*Math.Max(.25f,Math.Min(1.35f,fxq.SmokeScale));
        if(op<.012f)continue;
        float dist=(s.Pos-vOrg-vEye).Length();
        float pri=248f+op*90f+Math.Min(18f,s.Radius*.45f)-t*30f-dist*.025f;
        PushCand((int)VolKind.Smoke,s.Pos,s.Radius,s.Age,Math.Min(1f,op),s.Stretch,s.Axis,s.Source==2?2f+t:t,s.Seed,pri,false);
      }
    }
    // Append custom volumes after the game's Flames + WoodFlames passes, replacing all native flame cards.
    public static int AddVolumes(int original){
      if(sourceError||!InGame())return original;
      try{
        BeginVolumes();if(!useVolume)return original;
        return BuildVolumeStream(original);
      }catch(Exception e){
        sourceError=true;Log("Fire sources retained original pass: "+e.GetBaseException().Message);return original;
      }
    }
    // Pure stream rewrite after shader availability is decided. Kept separate so offline checks can
    // exercise compaction, volume ABI and hot-puff suppression with synthetic draw lists.
    internal static int BuildVolumeStream(int original){
        var raw=(float[])rawData.GetValue(null);var keys=(float[])sortKeys.GetValue(null);var ids=(int[])sortIds.GetValue(null);
        int limit=Math.Min(3512,Math.Min(raw.Length/12,Math.Min(keys.Length,ids.Length)));
        if(original<0||original>limit)return original;
        flowVisible=false;
        BuildCandidates();
        if(vcandCount==0)return original;
        int maxVols=Math.Max(0,fxq.ActiveMaxVolumes);
        if(maxVols<=0)return original;
        int keptNoFlames=0,removedCandidates=0,nonNative=0;
        for(int i=0;i<original;i++){
          float id=raw[i*12+7];
          if(id>=6f&&id<7f)removedCandidates++;else keptNoFlames++;
        }
        for(int i=0;i<vcandCount;i++)if(!vcand[i].NativeBacked)nonNative++;
        int roomNoFlames=limit-keptNoFlames;
        // If there is not enough budget/room for every native-backed fire source, keep the game's native
        // flame cards and spend the custom budget on blasts, wrecks, spills, debris and smoke instead.
        // That guarantees no fire silently disappears in overloaded vegetation or wreck scenes.
        bool keepNative= vNativeOverflow || vNativeCount>maxVols || vNativeCount>roomNoFlames;
        int kept=keepNative?original:keptNoFlames;
        int cap=Math.Min(maxVols,limit-kept);
        if(keepNative)cap=Math.Min(cap,nonNative);
        if(cap<=0)return original;
        Array.Sort(vkey,vidx,0,vcandCount);
        int selected=0;
        if(!keepNative){
          for(int j=0;j<vcandCount&&selected<cap;j++){int id=vidx[j];if(vcand[id].NativeBacked)vpick[selected++]=id;}
        }
        for(int j=0;j<vcandCount&&selected<cap;j++){int id=vidx[j];if(!vcand[id].NativeBacked)vpick[selected++]=id;}
        if(selected<=0)return original;
        int removed=0;
        if(!keepNative){
          removed=removedCandidates;
          int w=0;
          for(int i=0;i<original;i++){
            float id=raw[i*12+7];
            if(id>=6f&&id<7f)continue;
            if(w!=i){Array.Copy(raw,i*12,raw,w*12,12);keys[w]=keys[i];}
            w++;
          }
        }
        for(int j=0;j<selected;j++){
          VolumeCand c=vcand[vpick[j]];int k=(kept+j)*12;
          if(c.Kind==7||c.Kind==9||c.Kind==10)flowVisible=true;
          Vector3 rel=c.Pos-vOrg;
          raw[k]=rel.X;raw[k+1]=rel.Y;raw[k+2]=rel.Z;raw[k+3]=c.Width;
          raw[k+4]=c.Age;raw[k+5]=c.Opacity;raw[k+6]=c.Length;raw[k+7]=(float)c.Kind+c.Seed;
          raw[k+8]=c.Axis.X;raw[k+9]=c.Axis.Y;raw[k+10]=c.Axis.Z;raw[k+11]=c.Aux;
          Vector3 sortOffset=c.Kind==(int)VolKind.Pool||c.Kind==(int)VolKind.Smoke?Vector3.UnitY*(c.Length*.32f):c.Axis*(c.Length*.32f);
          keys[kept+j]=-Vector3.DistanceSquared(rel+sortOffset,vEye);
        }
        int total=kept+selected;
        for(int i=0;i<total;i++)ids[i]=i;
        // Suppress native hot fire puffs inside selected custom flame beds so old flame blobs do not double-expose.
        for(int j=0;j<kept;j++){
          int k=j*12;float id=raw[k+7];float heat=raw[k+6];
          if(!(id<1f&&heat>.02f))continue;
          Vector3 pp=new Vector3(raw[k],raw[k+1],raw[k+2]);
          for(int m=0;m<selected;m++){
            VolumeCand c=vcand[vpick[m]];if(c.Kind>=13)continue;
            float reach=c.Kind==(int)VolKind.Pool?Math.Max(c.Width*1.65f,c.Length*1.1f):Math.Max(c.Width*2.15f,c.Length*.72f);
            Vector3 center=c.Pos-vOrg+(c.Kind==(int)VolKind.Pool?Vector3.UnitY*(c.Length*.25f):c.Axis*(c.Length*.32f));
            float d2=(pp-center).LengthSquared();float r2=reach*reach;if(!(d2<r2))continue;
            float w=Math.Min(1f,(1f-d2/r2)*1.9f);
            if(c.Kind==(int)VolKind.Blast){
              raw[k+5]*=1f-.20f*w;raw[k+6]*=1f-.90f*w;
            }else{
              float hot=Math.Max(0f,Math.Min(1f,(heat-.14f)*2.1f));
              float hide=1f-.90f*w*hot*hot*(3f-2f*hot)-.20f*w*(1f-hot);if(hide<0f)hide=0f;raw[k+5]*=hide;
              raw[k+6]*=1f-.76f*w;
            }
            break;
          }
        }
        if(!volumesReported){
          volumesReported=true;
          Log("Fire volumes | "+selected+" custom volumes submitted ("+removed+" native flame cards replaced, budget="+maxVols+(keepNative?", native fire fallback":"")+")");
        }
        if(removed>0&&!runsReported){runsReported=true;Log("Fire volumes | replaced "+removed+" native wreck/tree sprites");}
        return total;
    }
  }
  // Kept outside Host so C# and shader ABI tables can be read without reflection.
  public enum VolKind { Plume=7,Blast=8,Pool=9,Engine=10,Debris=11,Tree=12,Smoke=13 }
}
