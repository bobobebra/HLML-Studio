using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    // Metadata-only inspection. No game code or attributes are instantiated.
    // These records are for checking instruction shapes only, never for emission.
    static List<CodeInstruction> InspectInstructions(MethodInfo method){
      if(method==null)throw new InvalidDataException("Required method missing.");
      if(!method.Module.Assembly.ReflectionOnly)return PatchProcessor.GetOriginalInstructions(method);
      var ops=new Dictionary<ushort,OpCode>();
      foreach(var f in typeof(OpCodes).GetFields(BindingFlags.Static|BindingFlags.Public)){
        if(f.FieldType==typeof(OpCode)){
          var op=(OpCode)f.GetValue(null);ops[unchecked((ushort)op.Value)]=op;
        }
      }
      var list=new List<CodeInstruction>();
      var body=method.GetMethodBody();
      var m=method.Module;
      using(var stream=new MemoryStream(body.GetILAsByteArray()))
      using(var r=new BinaryReader(stream)){
        while(stream.Position<stream.Length){
          ushort key=r.ReadByte();
          if(key==254)key=(ushort)(0xfe00|r.ReadByte());
          var op=ops[key];
          object x=null;
          switch(op.OperandType){
            case OperandType.InlineNone:break;
            case OperandType.ShortInlineVar:x=(int)r.ReadByte();break;
            case OperandType.InlineVar:x=(int)r.ReadUInt16();break;
            case OperandType.ShortInlineI:case OperandType.ShortInlineBrTarget:x=r.ReadSByte();break;
            case OperandType.InlineField:x=m.ResolveField(r.ReadInt32());break;
            case OperandType.InlineMethod:x=m.ResolveMethod(r.ReadInt32());break;
            case OperandType.InlineString:x=m.ResolveString(r.ReadInt32());break;
            case OperandType.InlineType:case OperandType.InlineTok:case OperandType.InlineSig:
            case OperandType.InlineI:case OperandType.InlineBrTarget:x=r.ReadInt32();break;
            case OperandType.ShortInlineR:x=r.ReadSingle();break;
            case OperandType.InlineR:x=r.ReadDouble();break;
            case OperandType.InlineI8:x=r.ReadInt64();break;
            case OperandType.InlineSwitch:
              int n=r.ReadInt32();
              if(n<0||n>(stream.Length-stream.Position)/4)throw new InvalidDataException("Bad switch table");
              stream.Position+=4L*n;break;
            default:throw new InvalidDataException("Unknown operand in "+method.Name);
          }
          list.Add(new CodeInstruction(op,x));
        }
      }
      return list;
    }
  }
}
