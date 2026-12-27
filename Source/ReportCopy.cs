using System;
using System.IO;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
using HarmonyLib;

namespace HLML {
 public static partial class Host {
    static Type reportGame;
    static MethodInfo reportButton;
    static bool asText,reportFault;
    static int copying;
    static volatile string copyStatus;
    static long statusUntil;
    static readonly Action switchFormat=delegate{if(copying==0){asText=!asText;copyStatus=null;}};
    static readonly Action exportReport=CopyFlight;
    static void BindReportCopy(Type g,Harmony h,bool check){
      var report=StaticVoid(g,"ReportPage");
      var file=StaticVoid(g,"FilePage");
      StaticVoid(g,"MakeStory");
      var f=typeof(float);
      reportButton=Signature(g,"Btn",typeof(bool),f,f,f,f,typeof(string),typeof(Action),typeof(bool),typeof(int),f);
      foreach(string name in "vw netOn storyOld lg rFacts rTitle rCause tape evs cvr spoke news firstSave".Split(' '))Field(g,name,null);
      reportGame=g;
      if(!check){
        h.Patch(report,postfix:new HarmonyMethod(typeof(Host),"DrawReportCopy"));
        h.Patch(file,postfix:new HarmonyMethod(typeof(Host),"DrawFileCopy"));
      }
      Log("Report copy | report, flight recorder and cockpit transcript "+(check?"checked":"enabled"));
    }
    static object ReadReport(string key){
      var f=reportGame.GetField(key,Any);
      return f==null?null:f.GetValue(null);
    }
    static object MemberValue(object row,string key){
      if(row==null)return null;
      var f=row.GetType().GetField(key,Any);
      return f==null?null:f.GetValue(row);
    }
    public static void DrawReportCopy(){ReportControls(false);}
    public static void DrawFileCopy(){ReportControls(true);}
    static void ReportControls(bool file){
      if(reportFault)return;
      try{
        if((bool)ReadReport("netOn"))return;
        if(file){
          object state=ReadReport("lg");
          if(!true.Equals(MemberValue(state,"hurt"))&&!true.Equals(MemberValue(state,"done"))&&!true.Equals(MemberValue(state,"touched")))return;
        }
        float w=(float)ReadReport("vw");
        float x=(w+Math.Min(w-76,file?1420:1010))*.5f-302;
        float y=file?875:374,height=file?24:40;
        string label=copying!=0?"Copying...":DateTime.UtcNow.Ticks<Interlocked.Read(ref statusUntil)?copyStatus:null;
        reportButton.Invoke(null,new object[]{x,y,210f,height,label??"Copy all details",exportReport,false,1,.5f});
        reportButton.Invoke(null,new object[]{x+216,y,86f,height,asText?"Text":"JSON",switchFormat,false,0,.5f});
      }catch(Exception e){reportFault=true;Log("Report controls: "+e.GetBaseException().Message);}
    }
    static void FinishCopy(string status){
      copyStatus=status;
      Interlocked.Exchange(ref statusUntil,DateTime.UtcNow.AddSeconds(3).Ticks);
      Interlocked.Exchange(ref copying,0);
    }
    static void CopyFlight(){
      if(Interlocked.CompareExchange(ref copying,1,0)!=0)return;
      try{
        if((bool)ReadReport("netOn")){FinishCopy(null);return;}
        // Match the flight file's lazy initialization before reading its data.
        if(true.Equals(ReadReport("storyOld")))StaticVoid(reportGame,"MakeStory").Invoke(null,null);
        var data=SnapshotReport();
        bool text=asText;
        var worker=new Thread(delegate(){
          try{
            var output=FormatFlight(data,text);
            Clipboard.SetDataObject(output,true,10,75);
            FinishCopy(text?"Copied text":"Copied JSON");
          }catch(Exception e){Log("Report clipboard: "+e.GetBaseException().Message);FinishCopy("Retry copy");}
        });
        worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
      }catch(Exception e){Log("Report capture: "+e.GetBaseException().Message);FinishCopy("Retry copy");}
    }
    // Only copy flight fields. Never walk game objects, callbacks or unrelated logs.
    static object RecordValue(object value){
      if(value==null||value is string)return value;
      if(value is float&&(float.IsInfinity((float)value)||float.IsNaN((float)value)))return null;
      if(value is double&&(double.IsInfinity((double)value)||double.IsNaN((double)value)))return null;
      if(value.GetType().IsPrimitive||value.GetType().IsEnum)return value;
      if(value is IEnumerable){
        var items=new List<object>();
        foreach(object item in (IEnumerable)value)items.Add(RecordValue(item));
        return items;
      }
      return RecordFields(value);
    }
    static Map RecordFields(object row){
      var result=new Map();
      if(row!=null)foreach(var f in row.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)){
        Type t=f.FieldType;
        if(t.IsPrimitive||t.IsEnum||t==typeof(string)||t==typeof(List<string>)||t.Name=="D3"||t==typeof(System.Numerics.Vector3))
          result[f.Name]=RecordValue(f.GetValue(row));
      }
      return result;
    }
    static Map SelectedFields(params string[] keys){
      var result=new Map();
      foreach(string key in keys)result[key]=RecordValue(ReadReport(key));
      return result;
    }
    static Map SnapshotReport(){
      var data=new Map();
      data["schema"]="hlml.flight.v1";
      data["flightNumber"]=ReadReport("flightNo");
      int slot=(int)ReadReport("plane");
      var names=ReadReport("PLANE_NAME") as string[];
      data["aircraftSlot"]=slot;
      if(names!=null&&slot>=0&&slot<names.Length)data["aircraft"]=NameFromTable(names,slot);
      data["scenario"]=RecordFields(ReadReport("cur"));
      data["report"]=SelectedFields("rTag","rTitle","rCause","rFacts");
      data["analysis"]=SelectedFields("aShort","aCause","aRoot","aRootId","aWhy","aTips");
      data["flightState"]=RecordFields(ReadReport("lg"));
      var counts=SelectedFields("nOk","nHurt","nLost","seat_","seatCause","seatWhy","crewSt");
      var notes=new List<string>();
      foreach(string key in "AboardN AllAlive AllLost AllHurt SEATN CrewKnown PilotFate CabinFate WorstPart RescueText".Split(' ')){
        try{
          var m=reportGame.GetMethod("get_"+key,Any)??reportGame.GetMethod(key,Any);
          if(m!=null&&m.GetParameters().Length==0)counts[key]=m.Invoke(null,null);
        }catch{notes.Add(key+" unavailable");}
      }
      data["occupantsAndRescue"]=counts;
      data["firstStep"]=MemberValue(ReadReport("firstSave"),"step");
      data["stepsPerSecond"]=3000;
      var events=RecordValue(ReadReport("evs")) as List<object>;
      if(events!=null)foreach(Map ev in events)AddFlightTime(ev,data);
      data["events"]=events;
      data["cockpitTranscript"]=RecordValue(ReadReport("cvr"));
      data["spokenLines"]=RecordValue(ReadReport("spoke"));
      data["news"]=RecordValue(ReadReport("news"));
      data["unavailable"]=notes;
      // The tape contains value types. Snapshot it on the game thread and
      // expand each sample on the worker, keeping long flights off the UI.
      var tape=ReadReport("tape");
      data["blackBox"]=tape==null?new object[0]:tape.GetType().GetMethod("ToArray",Type.EmptyTypes).Invoke(tape,null);
      return data;
    }
    static void AddFlightTime(Map row,Map data){
      object start,step;
      if(data.TryGetValue("firstStep",out start)&&start is long&&row.TryGetValue("step",out step)&&step is long)
        row["secondsFromFirstSave"]=((long)step-(long)start)/3000.0;
    }
    static void WritePlain(StringBuilder s,object value,int depth){
      var map=value as Map;
      if(map!=null){
        foreach(var entry in map){
          s.Append(' ',depth*2).Append(entry.Key).Append(": ");
          if(entry.Value is IEnumerable&&!(entry.Value is string))s.AppendLine();
          WritePlain(s,entry.Value,depth+1);
        }
      }else if(value is IEnumerable&&!(value is string)){
        int i=0;
        foreach(object item in (IEnumerable)value){
          s.Append(' ',depth*2).Append("[").Append(i++).Append("] ");
          if(item is Map)s.AppendLine();
          WritePlain(s,item,depth+1);
        }
        if(i==0)s.AppendLine("[]");
      }else s.AppendLine(value==null?"(unavailable)":Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture));
    }
    public static string FormatFlight(Map data,bool text){
      var encoder=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
      var s=new StringBuilder();
      if(!text)s.Append('{');
      foreach(var pair in data){
        if(!text){if(s.Length>1)s.Append(',');s.Append(encoder.Serialize(pair.Key)).Append(':');}
        else s.AppendLine().Append("=== ").Append(pair.Key).AppendLine(" ===");
        if(pair.Key!="blackBox"){
          if(text)WritePlain(s,pair.Value,0);else encoder.Serialize(pair.Value,s);
          continue;
        }
        if(!text)s.Append('[');
        int i=0;
        foreach(var sample in (IEnumerable)pair.Value){
          var row=RecordFields(sample);AddFlightTime(row,data);
          if(text){
            s.Append(i).Append("  ");
            foreach(var kv in row)s.Append(kv.Key).Append('=').Append(Convert.ToString(kv.Value,System.Globalization.CultureInfo.InvariantCulture)).Append("  ");
            s.AppendLine();
          }else{if(i>0)s.Append(',');encoder.Serialize(row,s);}
          i++;
        }
        if(!text)s.Append(']');
      }
      if(!text)s.Append('}');
      return s.ToString();
    }
 }
}
