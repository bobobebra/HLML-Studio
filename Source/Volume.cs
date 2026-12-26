using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace HLML {
  public static partial class Host {
    [DllImport("d3dcompiler_47.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int D3DCompile(byte[] code,UIntPtr size,string source,IntPtr macros,IntPtr includes,string entry,string profile,uint flags,uint flags2,out IntPtr blob,out IntPtr messages);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr BlobAccess(IntPtr blob);
    static byte[] BlobData(IntPtr blob){
      IntPtr table=Marshal.ReadIntPtr(blob);
      var address=(BlobAccess)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table,3*IntPtr.Size),typeof(BlobAccess));
      var length=(BlobAccess)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table,4*IntPtr.Size),typeof(BlobAccess));
      int size=length(blob).ToInt32();
      if(size<1||size>16000000)throw new InvalidDataException("Invalid shader bytecode length");
      byte[] data=new byte[size];Marshal.Copy(address(blob),data,0,size);return data;
    }
    static byte[] CompileVolume(byte[] text,string entry,string profile){
      IntPtr result=IntPtr.Zero,errors=IntPtr.Zero;
      try{
        int hr=D3DCompile(text,(UIntPtr)text.Length,"ParticleVolumes",IntPtr.Zero,IntPtr.Zero,entry,profile,32768,0,out result,out errors);
        if(hr<0||result==IntPtr.Zero)throw new InvalidDataException(errors==IntPtr.Zero?"D3DCompile "+hr:Encoding.ASCII.GetString(BlobData(errors)).TrimEnd('\0'));
        return BlobData(result);
      }finally{if(errors!=IntPtr.Zero)Marshal.Release(errors);if(result!=IntPtr.Zero)Marshal.Release(result);}
    }
    static byte[] volumeVS,volumePS;
    static FieldInfo gpu,makeVS,makePS;
    static IntPtr lastDevice,vertexVolume,pixelVolume;
    static bool useVolume,reported;
    static IntPtr CreateStage(FieldInfo factory,IntPtr device,byte[] code){
      var pin=GCHandle.Alloc(code,GCHandleType.Pinned);
      try{
        var args=new object[]{device,pin.AddrOfPinnedObject(),new IntPtr(code.Length),IntPtr.Zero,IntPtr.Zero};
        int hr=(int)((Delegate)factory.GetValue(null)).DynamicInvoke(args);
        if(hr<0||((IntPtr)args[4])==IntPtr.Zero)throw new InvalidOperationException("D3D11 shader creation failed "+hr);
        return (IntPtr)args[4];
      }finally{pin.Free();}
    }
    static void ReleaseStages(){
      useVolume=false;
      if(vertexVolume!=IntPtr.Zero){Marshal.Release(vertexVolume);vertexVolume=IntPtr.Zero;}
      if(pixelVolume!=IntPtr.Zero){Marshal.Release(pixelVolume);pixelVolume=IntPtr.Zero;}
    }
    public static void BeginVolumes(){
      useVolume=false;
      if(!InGame())return;
      IntPtr dev=(IntPtr)gpu.GetValue(null);
      if(dev==IntPtr.Zero)return;
      if(dev!=lastDevice){
        ReleaseStages();lastDevice=dev;
        try{
          vertexVolume=CreateStage(makeVS,dev,volumeVS);
          pixelVolume=CreateStage(makePS,dev,volumePS);
          Log("Volume | D3D11 shader pair created");
        }catch(Exception e){ReleaseStages();Log("Volume | native visuals retained: "+e.GetBaseException().Message);}
      }
      useVolume=vertexVolume!=IntPtr.Zero&&pixelVolume!=IntPtr.Zero;
    }
    public static IntPtr SelectVolumeVS(IntPtr stock){return useVolume?vertexVolume:stock;}
    public static IntPtr SelectVolumePS(IntPtr stock){return useVolume?pixelVolume:stock;}
    public static void VolumesBound(){
      if(useVolume&&!reported){reported=true;Log("Volume | VPuff and PPuff replacements bound to particle pass");}
    }
    public static IEnumerable<CodeInstruction> VolumeState(IEnumerable<CodeInstruction> instructions){
      int vs=0,ps=0;
      foreach(var c in instructions){
        yield return c;
        var field=c.operand as FieldInfo;
        if(c.opcode!=OpCodes.Ldsfld||field==null||field.FieldType!=typeof(IntPtr))continue;
        if(field.Name=="vsPuff"){vs++;yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("SelectVolumeVS"));}
        if(field.Name=="psPuff"){ps++;yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("SelectVolumePS"));}
      }
      if(vs!=1||ps!=1)throw new InvalidDataException("Unknown particle draw layout");
    }
    static void BindVolumes(Type g,Harmony h,bool check){
      try{
        int quality=tuning.Values[6];
        if(quality==0&&!check){Log("Volume | disabled");return;}
        string source,extension;
        using(var reader=new StreamReader(g.Assembly.GetManifestResourceStream("shaders.hlsl")))source=reader.ReadToEnd();
        using(var reader=new StreamReader(typeof(Host).Assembly.GetManifestResourceStream("Volume")))extension=reader.ReadToEnd();
        int steps=quality==1?6:quality==3?15:9;
        var text=Encoding.ASCII.GetBytes("#define HL_STEPS "+steps+"\n"+source+"\n"+extension);
        var state=StaticVoid(g,"PuffState",typeof(IntPtr),typeof(uint),typeof(uint));
        gpu=Field(g,"dev",typeof(IntPtr));makeVS=Field(g,"cVS",null);makePS=Field(g,"cPS",null);
        new List<CodeInstruction>(VolumeState(InspectInstructions(state)));
        volumeVS=CompileVolume(text,"HLVolumeVS","vs_5_0");
        volumePS=CompileVolume(text,"HLVolumePS","ps_5_0");
        Log("Volume | compiled "+steps+" steps, VS "+volumeVS.Length+" bytes, PS "+volumePS.Length+" bytes");
        if(check){BindSources(g,h,true);return;}
        h.Patch(state,prefix:new HarmonyMethod(typeof(Host),"BeginVolumes"),transpiler:new HarmonyMethod(typeof(Host),"VolumeState"),postfix:new HarmonyMethod(typeof(Host),"VolumesBound"));
        BindSources(g,h,false);
      }catch(Exception e){
        if(check)throw;
        Log("Volume | native visuals retained: "+e.GetBaseException().Message);
      }
    }
  }
}
