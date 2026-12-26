using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;

namespace HLML{
 public static partial class Host{
   static string compact;
   public static string MenuName(string original,int slot){
     return design!=null && slot==design.Slot && !(bool)online.GetValue(null)?compact:original;
   }
   public static string NameFromTable(string[] values,int slot){
     return MenuName(values[slot],slot);
   }
   public static string HeadingFromTable(string[] values,int slot){
     return design!=null && slot==design.Slot && !(bool)online.GetValue(null)?design.Name:values[slot];
   }
   // Only change the four presentation methods. Keep identifiers, saves and network names intact.
   public static IEnumerable<CodeInstruction> Labels(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod){
     bool main=__originalMethod.Name=="MainMenu";int array=0,constant=0,found=0;
     foreach(var c in instructions){
       if(c.opcode==OpCodes.Ldsfld&&((FieldInfo)c.operand).Name=="PLANE_NAME")array=5;
       else if(array>0&&c.opcode==OpCodes.Ldelem_Ref){
         c.opcode=OpCodes.Call;c.operand=typeof(Host).GetMethod(main?"NameFromTable":"HeadingFromTable");array=0;found++;
       }else if(array>0)array--;
       yield return c;
       if(main&&c.opcode==OpCodes.Ldstr){
         var s=(string)c.operand;int k=s=="A320"?0:s=="ATR 72"?1:s=="Fighter"?2:-1;
         if(k>=0){
           yield return new CodeInstruction(OpCodes.Ldc_I4,k);
           yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("MenuName"));constant++;
         }
       }
     }
     if(found!=1||(main&&constant!=3))throw new InvalidDataException("Unknown menu layout: "+__originalMethod.Name);
   }
   static void BindLabels(Type g,Harmony h,bool check){
     compact=design.Name.Split(' ')[0]; if(compact.Length>8)compact=compact.Substring(0,8);
     foreach(var name in new[]{"MainMenu","LabPage","LoadPage","EmergPage"}){
       MethodInfo m=g.GetMethod(name,Any);
       if(check){new List<CodeInstruction>(Labels(InspectInstructions(m),m));continue;}
       try{h.Patch(m,transpiler:new HarmonyMethod(typeof(Host),"Labels"));}
       catch(Exception e){Log("Using original label on "+name+": "+e.GetBaseException().Message);}
     }
     Log("Menu display for "+Aircraft.Slots[design.Slot]+" = "+compact+" (4 label sites "+(check?"checked":"attempted")+")");
   }
 }
}

