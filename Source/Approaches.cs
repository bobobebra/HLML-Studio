using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace HLML {
  // Entries are road cells from the game's current navigation grid. Choose
  // separated directions and distances instead of adjacent cells on one street.
  public static class Approaches {
    public static List<int> Select(byte[] map,int w,int h,float ox,float oz,float cell,Vector2 center,int wanted,float[] reachable=null,bool terrain=false){
      var ids=new List<int>();
      if(map==null||w<3||h<3||(long)w*h!=map.Length||!(cell>0)||wanted==0)return ids;
      var points=new List<Vector2>();var directions=new List<Vector2>();
      for(int pass=0;pass<wanted;pass++){
        int choice=-1;float best=-1;Vector2 pos=Vector2.Zero,dir=Vector2.Zero;
        for(int i=0;i<map.Length;i++){
          // PassK for ground vehicles excludes bits 1 and 8. MakeNet sets bit 16 for a road.
          if((map[i]&9)!=0 || (!terrain && (map[i]&16)==0) || (terrain && (map[i]&32)!=0))continue;
          if(reachable!=null && !(reachable[i]<1e8f))continue;
          int x=i%w,y=i/w;
          if(x<1||y<1||x>=w-1||y>=h-1)continue;
          if(!terrain && ((map[i-1]|map[i+1]|map[i-w]|map[i+w]|map[i-w-1]|map[i-w+1]|map[i+w-1]|map[i+w+1])&16)==0)continue;
          var p=new Vector2(ox+(x+.5f)*cell,oz+(y+.5f)*cell);
          var delta=p-center;float distance=delta.Length();
          if(distance<100||distance>950)continue;
          var d=delta/distance;float angle=2;bool near=false;
          for(int k=0;k<ids.Count;k++){
            var gap=p-points[k];float separation=gap.Length();
            if(separation<55){near=true;break;}
            // Avoid picking a second point along the very same straight strip of pavement.
            if(!terrain && Vector2.Dot(d,directions[k])>.6f){
              int samples=Math.Max(2,(int)(separation/cell));bool same=true;
              for(int j=1;j<samples;j++){
                var test=points[k]+gap*((float)j/samples);
                int ix=(int)((test.X-ox)/cell),iz=(int)((test.Y-oz)/cell);
                if((map[iz*w+ix]&25)!=16){same=false;break;}
              }
              if(same){near=true;break;}
            }
            angle=Math.Min(angle,1-Vector2.Dot(d,directions[k]));
          }
          if(near||angle<.004f)continue;
          float score=2+angle-Math.Abs(distance-360)/550;
          if(score>best){best=score;choice=i;pos=p;dir=d;}
        }
        if(choice<0)break;
        ids.Add(choice);points.Add(pos);directions.Add(dir);
      }
      return ids;
    }
  }

  public static partial class Host {
    static FieldInfo roadGrid,impact,gridX,gridZ,gridW,gridH,cellSize,cells,distances;
    static FieldInfo unitSlot,unitWay,unitSpot,unitStart,unitTime,wayLen,livePosition,liveSeen;
    static MethodInfo spread,trace,makeWay,pace,wayTime,wayAt;
    sealed class Lane {
      public object Flow; public float[] Cost; public bool Terrain; public Vector2 Start;
      public int Uses,Fire; public float Next;
    }
    sealed class Schedule {
      public object Plan; public int Air;
      public Dictionary<object,Lane> Lanes=new Dictionary<object,Lane>();
      public List<Vector2> Spots=new List<Vector2>();
      public List<Lane> Entries=new List<Lane>();
      public Lane Fallback=new Lane();
      public byte[] Map; public int W,H; public float X,Z,Cell;
      public bool Clear(Vector2 v,bool terrain){
        int x=(int)Math.Floor((v.X-X)/Cell),y=(int)Math.Floor((v.Y-Z)/Cell);
        if(x<0||y<0||x>=W||y>=H)return false;
        int tile=Map[y*W+x];
        return terrain?(tile&41)==0:(tile&25)==16;
      }
    }
    [ThreadStatic] static Schedule activeRoutes;
    static float F(FieldInfo f,object o){return (float)f.GetValue(o);}
    static int I(FieldInfo f,object o){return (int)f.GetValue(o);}
    static Vector2 PointAt(object way,float distance){
      return (Vector2)wayAt.Invoke(null,new object[]{way,distance});
    }
    static void BindRoads(Type g,Type frame,Type u){
      roadGrid=Field(frame,"far",null);impact=Field(frame,"C",typeof(Vector2));
      Type grid=roadGrid.FieldType;
      gridX=Field(grid,"x0",typeof(float));gridZ=Field(grid,"z0",typeof(float));
      gridW=Field(grid,"w",typeof(int));gridH=Field(grid,"h",typeof(int));
      cellSize=Field(grid,"c",typeof(float));cells=Field(grid,"b",typeof(byte[]));
      unitSlot=Field(u,"slot",typeof(int));unitSpot=Field(u,"spot",typeof(Vector2));
      unitWay=Field(u,"way",null);unitStart=Field(u,"s0",typeof(float));unitTime=Field(u,"trueT",typeof(float));
      var way=unitWay.FieldType;wayLen=Field(way,"len",typeof(float));
      spread=g.GetMethod("Spread",Any);
      if(spread==null||!spread.IsStatic)throw new InvalidDataException("No road network solver.");
      spread=Signature(g,"Spread",spread.ReturnType,grid,typeof(int),typeof(List<int>),typeof(List<float>));
      distances=Field(spread.ReturnType,"d",typeof(float[]));
      trace=g.GetMethod("Trace",Any);
      if(trace==null||trace.ReturnType.AssemblyQualifiedName!=typeof(List<Vector2>).AssemblyQualifiedName)
        throw new InvalidDataException("Route trace layout changed.");
      trace=Signature(g,"Trace",trace.ReturnType,grid,spread.ReturnType,typeof(int),typeof(int));
      makeWay=Signature(g,"MakeWay",way,typeof(List<Vector2>),typeof(int),typeof(float));
      pace=g.GetMethod("Pace",Any,null,new[]{way,typeof(float),typeof(float)},null);
      if(pace==null||!pace.IsStatic||pace.ReturnType!=typeof(void))throw new InvalidDataException("Vehicle speed profile changed.");
      wayTime=Signature(g,"WayTime",typeof(float),way,typeof(float));
      wayAt=g.GetMethod("WayAt",Any);
      if(wayAt==null||wayAt.ReturnType.AssemblyQualifiedName!=typeof(Vector2).AssemblyQualifiedName)throw new InvalidDataException("WayAt changed.");
      wayAt=Signature(g,"WayAt",wayAt.ReturnType,way,typeof(float));
    }
    public static int RescueCount(int stock,object plan){
      return Active(plan)?Math.Max(stock,mod.settings.Helicopters):stock;
    }
    public static void PrepareRoutes(object plan,object context){
      activeRoutes=null;
      if(!Active(plan))return;
      var state=activeRoutes=new Schedule{Plan=plan};
      int wanted=mod.settings.Approaches;
      if(wanted==0)return;
      try{
        object grid=roadGrid.GetValue(context);Vector2 center=(Vector2)impact.GetValue(context);
        int w=I(gridW,grid),h=I(gridH,grid);
        float ox=F(gridX,grid),oz=F(gridZ,grid),cell=F(cellSize,grid);
        state.Map=(byte[])cells.GetValue(grid);state.W=w;state.H=h;state.X=ox;state.Z=oz;state.Cell=cell;
        // Seed from actual parking cells so isolated roads cannot take all the slots.
        var goals=new HashSet<int>();
        foreach(object u in (IEnumerable)units.GetValue(plan)){
          if(I(unitKind,u)>3||I(unitSlot,u)>=0)continue;
          Vector2 end=(Vector2)unitSpot.GetValue(u);
          int gx=(int)Math.Floor((end.X-ox)/cell),gz=(int)Math.Floor((end.Y-oz)/cell);
          if(gx>=0&&gz>=0&&gx<w&&gz<h&&(state.Map[gz*w+gx]&9)==0)goals.Add(gz*w+gx);
        }
        float[] reachable=null;
        if(goals.Count>0){
          object reverse=spread.Invoke(null,new object[]{grid,0,new List<int>(goals),null});
          reachable=(float[])distances.GetValue(reverse);
        }
        var ids=Approaches.Select(state.Map,w,h,ox,oz,cell,center,wanted,reachable);
        bool terrain=ids.Count==0;
        if(terrain)ids=Approaches.Select(state.Map,w,h,ox,oz,cell,center,wanted,reachable,true);
        Log("Dispatch search | connected targets="+goals.Count+" entries="+ids.Count+" surface="+(terrain?"clear terrain":"road"));
        var lanes=state.Entries;
        foreach(int id in ids){
          var flow=spread.Invoke(null,new object[]{grid,0,new List<int>{id},null});
          if(flow!=null)lanes.Add(new Lane{Terrain=terrain,Flow=flow,Cost=(float[])distances.GetValue(flow),Start=new Vector2(ox+(id%w+.5f)*cell,oz+(id/w+.5f)*cell)});
        }
        int kept=0,station=0;
        foreach(object u in (IEnumerable)units.GetValue(plan)){
          int role=I(unitKind,u);
          if(role<0||role>3)continue;
          if(I(unitSlot,u)>=0){station++;continue;}
          var dest=(Vector2)unitSpot.GetValue(u);
          int x=(int)Math.Floor((dest.X-ox)/cell),z=(int)Math.Floor((dest.Y-oz)/cell);
          if(x<0||x>=w||z<0||z>=h){kept++;continue;}
          int index=z*w+x;
          var viable=lanes.FindAll(l=>l.Cost!=null && index<l.Cost.Length && l.Cost[index]<1e8f);
          viable.Sort(delegate(Lane l,Lane r){
            if(role<=1&&l.Fire!=r.Fire)return l.Fire.CompareTo(r.Fire);
            return l.Uses!=r.Uses?l.Uses.CompareTo(r.Uses):l.Cost[index].CompareTo(r.Cost[index]);
          });
          bool routed=false;
          foreach(var lane in viable){
            var route=(List<Vector2>)trace.Invoke(null,new object[]{grid,lane.Flow,index,0});
            if(route==null||route.Count<2||Vector2.Distance(route[0],lane.Start)>cell*1.6f||
                Vector2.Distance(route[route.Count-1],dest)>cell*1.6f)continue;
            if(route.Count>2)route.RemoveAt(route.Count-1);
            if(Vector2.DistanceSquared(route[route.Count-1],dest)>.01f)route.Add(dest);
            if(route.Count<2)continue;
            object path=makeWay.Invoke(null,new object[]{route,3,2f});
            if(path==null||!(F(wayLen,path)>80f))continue;
            float k=role>=2?1.1f:1f;
            pace.Invoke(null,new object[]{path,27f*k,8.5f*k});
            float travel=(float)wayTime.Invoke(null,new object[]{path,0f});
            if(!(travel>0&&travel<600))continue;
            unitWay.SetValue(u,path);
            unitTime.SetValue(u,travel+lane.Uses*mod.settings.DepartureGap);
            state.Lanes[u]=lane;lane.Uses++;if(role<=1)lane.Fire++;
            routed=true;break;
          }
          if(!routed)kept++;
        }
        Log("Road dispatch | used="+lanes.FindAll(l=>l.Uses>0).Count+" requested="+wanted+" rerouted="+state.Lanes.Count+
          " airport="+station+" original="+kept);
        foreach(var lane in lanes)if(lane.Uses>0)Log(String.Format("Approach ({0:F0}, {1:F0}) | vehicles={2} fire={3}",lane.Start.X,lane.Start.Y,lane.Uses,lane.Fire));
      }catch(Exception e){Log("Road planning stopped. Unassigned vehicles keep native routes. "+e.GetBaseException().Message);}
    }
    public static float Departure(float native,object plan,object u){
      float delay=Faster(native,plan);
      var state=activeRoutes;
      if(state==null||!ReferenceEquals(plan,state.Plan)||!Active(plan))return delay;
      int role=I(unitKind,u);
      if(role==6)return delay+state.Air++*Math.Max(2f,mod.settings.DepartureGap);
      if(role<0||role>3||I(unitSlot,u)>=0||mod.settings.Approaches==0)return delay;
      Lane lane;
      if(!state.Lanes.TryGetValue(u,out lane))lane=state.Fallback;
      else {
        // Stage the first vehicles further along the approach. Reserve positions
        // across all lanes, including roads that merge near the incident.
        object path=unitWay.GetValue(u);float start=0;
        for(float s=Math.Min(105,(F(wayLen,path)-95)*.5f);s>=0;s-=21){
          var pos=PointAt(path,s);
          if(!state.Clear(pos,lane.Terrain)||
             state.Entries.Exists(other=>other!=lane && Vector2.DistanceSquared(pos,other.Start)<24*24)||
             state.Spots.Exists(p=>Vector2.DistanceSquared(p,pos)<18*18))continue;
          start=s;state.Spots.Add(pos);break;
        }
        unitStart.SetValue(u,start);
      }
      delay=Math.Max(delay,lane.Next);
      lane.Next=delay+mod.settings.DepartureGap;
      return delay;
    }

    // Only check a waiting unit when its native timer is ready. This also covers
    // scenes with no alternate road. Recheck the live traffic before release.
    sealed class Traffic {
      public object Crew;public float Time=float.NaN;
      public readonly List<Vector2> Occupied=new List<Vector2>();
      public readonly Dictionary<object,Vector2> Starts=new Dictionary<object,Vector2>();
      public int Holds; public HashSet<object> Waiting=new HashSet<object>();
    }
    [ThreadStatic] static Traffic traffic;
    public static float ClearToStart(float delay,object u){
      if(delay>0||I(unitKind,u)>3||I(unitSlot,u)>=0||(bool)online.GetValue(null))return delay;
      object crew=live.GetValue(null);
      if(crew==null||livePlan.GetValue(crew)==null||!Active(livePlan.GetValue(crew)))return delay;
      if(traffic==null||!ReferenceEquals(traffic.Crew,crew))traffic=new Traffic{Crew=crew};
      var t=traffic;float now=F(liveClock,crew);
      if(now!=t.Time){
        t.Time=now;t.Occupied.Clear();
        var arr=liveUnits.GetValue(crew) as Array;
        if(arr!=null)foreach(var v in arr){
          byte status=(byte)vehicleState.GetValue(v);
          if(status==4||(byte)vehicleRole.GetValue(v)==6||(status==0&&!(bool)liveSeen.GetValue(v)))continue;
          var pos=(Vector3)livePosition.GetValue(v);t.Occupied.Add(new Vector2(pos.X,pos.Z));
        }
      }
      Vector2 start;
      if(!t.Starts.TryGetValue(u,out start)){
        object path=unitWay.GetValue(u);
        if(path==null)return delay;
        start=PointAt(path,F(unitStart,u));t.Starts.Add(u,start);
      }
      for(int i=0;i<t.Occupied.Count;i++)if(Vector2.DistanceSquared(t.Occupied[i],start)<16*16){
        t.Waiting.Add(u);
        if(t.Holds++==0)Log("Road dispatch | occupied starting position, holding the next vehicle.");
        return 1f;
      }
      if(t.Waiting.Remove(u)&&t.Waiting.Count==0)Log("Road dispatch | held starts cleared.");
      t.Occupied.Add(start);
      return delay;
    }
    public static IEnumerable<CodeInstruction> Gate(IEnumerable<CodeInstruction> instructions){
      var list=new List<CodeInstruction>(instructions);int hits=0;
      for(int i=0;i<list.Count;i++){
        yield return list[i];
        if(i<2||i+2>=list.Count||list[i-2].opcode!=OpCodes.Stfld||!list[i-2].operand.Equals(list[i].operand)||
           !IsField(list[i],"delay")||list[i+1].opcode!=OpCodes.Ldc_R4||(float)list[i+1].operand!=0||list[i+2].opcode!=OpCodes.Ble_Un_S)continue;
        yield return new CodeInstruction(OpCodes.Ldloc_0);
        yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("ClearToStart"));hits++;
      }
      if(hits!=1)throw new InvalidDataException("Ground departure gate changed.");
    }
    static void BindGate(Type g,Type u,Harmony h,bool check){
      var unit=liveUnits.FieldType.GetElementType();
      livePosition=Field(unit,"p",typeof(Vector3));liveSeen=Field(unit,"seen",typeof(bool));
      var tick=StaticVoid(g,"UnitTick",unit.MakeByRefType(),typeof(int),typeof(float));
      if(tick.GetMethodBody().LocalVariables[0].LocalType!=u)throw new InvalidDataException("Unknown vehicle plan local.");
      new List<CodeInstruction>(Gate(InspectInstructions(tick)));
      if(!check)h.Patch(tick,transpiler:new HarmonyMethod(typeof(Host),"Gate"));
    }
  }
}
