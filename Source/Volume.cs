using System;
using System.Diagnostics;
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
    static byte[] CompileShader(byte[] text,string entry,string profile){
      IntPtr result=IntPtr.Zero,errors=IntPtr.Zero;
      try{
        int hr=D3DCompile(text,(UIntPtr)text.Length,"HLML0.14",IntPtr.Zero,IntPtr.Zero,entry,profile,32768,0,out result,out errors);
        if(hr<0||result==IntPtr.Zero)throw new InvalidDataException(errors==IntPtr.Zero?"D3DCompile "+entry+" "+hr:Encoding.ASCII.GetString(BlobData(errors)).TrimEnd('\0'));
        return BlobData(result);
      }finally{if(errors!=IntPtr.Zero)Marshal.Release(errors);if(result!=IntPtr.Zero)Marshal.Release(result);}
    }
    static string gameShaderText,volumeExtensionText,postExtensionText;
    static byte[] volumeVS;
    static readonly byte[][] volumePS=new byte[5][];
    static byte[] pixelPostCode;
    static FieldInfo gpu,makeVS,makePS,psPostField,depthMsField,depthSrvField;
    static MethodInfo bindSlotMethod;
    static MethodInfo renderFrameMethod;
    static IntPtr lastDevice,vertexVolume,pixelPostStage;
    static readonly IntPtr[] pixelVolume=new IntPtr[5];
    static bool useVolume,usePost,reported,postError,frameError;
    static long frameStamp;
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
      ReleaseFlow();
      useVolume=false;usePost=false;
      if(vertexVolume!=IntPtr.Zero){Marshal.Release(vertexVolume);vertexVolume=IntPtr.Zero;}
      for(int i=0;i<pixelVolume.Length;i++)if(pixelVolume[i]!=IntPtr.Zero){Marshal.Release(pixelVolume[i]);pixelVolume[i]=IntPtr.Zero;}
      if(pixelPostStage!=IntPtr.Zero){Marshal.Release(pixelPostStage);pixelPostStage=IntPtr.Zero;}
    }
    static string DefineLine(string name,int value){return "#define "+name+" "+value+"\n";}
    static string VolumeDefines(int tier){
      if(tier==4)return DefineLine("HL_STEPS",fxq.BaseRaySteps)+DefineLine("HL_SHADOW_STEPS",fxq.VolumetricShadows!=0?fxq.BaseShadowSteps:0)+
        DefineLine("HL_FIRE_DETAIL",fxq.BaseFireDetail)+DefineLine("HL_SMOKE_DETAIL",fxq.BaseSmokeDetail);
      return DefineLine("HL_STEPS",FxSettings.TierSteps[tier])+DefineLine("HL_SHADOW_STEPS",fxq.VolumetricShadows!=0?FxSettings.TierShadow[tier]:0)+
        DefineLine("HL_FIRE_DETAIL",FxSettings.TierFireDetail[tier])+DefineLine("HL_SMOKE_DETAIL",FxSettings.TierSmokeDetail[tier]);
    }
    static byte[] Assemble(string prefix,string game,string extension){
      return Encoding.ASCII.GetBytes(prefix+game+"\n"+extension);
    }
    public static void BeginVolumes(){
      useVolume=false;
      if(!InGame()||!fxq.VolumesEnabled)return;
      IntPtr dev=(IntPtr)gpu.GetValue(null);
      if(dev==IntPtr.Zero)return;
      if(dev!=lastDevice){
        ReleaseStages();lastDevice=dev;
        try{
          vertexVolume=CreateStage(makeVS,dev,volumeVS);
          for(int i=0;i<volumePS.Length;i++)if(volumePS[i]!=null)pixelVolume[i]=CreateStage(makePS,dev,volumePS[i]);
          if(pixelPostCode!=null){try{pixelPostStage=CreateStage(makePS,dev,pixelPostCode);}catch(Exception e){pixelPostStage=IntPtr.Zero;Log("Heat distortion retained native post: "+e.GetBaseException().Message);}}
          usePost=pixelPostStage!=IntPtr.Zero;
          Log("Volume | D3D11 shader stages created | variants="+VariantCount()+" steps="+fxq.ActiveRaySteps+" shadow="+fxq.ActiveShadowSteps+" post="+(usePost?"custom":"stock"));
        }catch(Exception e){ReleaseStages();Log("Volume | native visuals retained: "+e.GetBaseException().Message);}
      }
      useVolume=vertexVolume!=IntPtr.Zero&&VariantCount()>0;
      for(int i=0;i<volumePS.Length;i++)if(volumePS[i]!=null&&pixelVolume[i]==IntPtr.Zero)useVolume=false;
    }
    static int VariantCount(){int n=0;for(int i=0;i<volumePS.Length;i++)if(volumePS[i]!=null)n++;return n;}
    public static IntPtr SelectVolumeVS(IntPtr stock){return useVolume?vertexVolume:stock;}
    public static IntPtr SelectVolumePS(IntPtr stock){
      if(!useVolume)return stock;
      int i=fxq.ActiveShader;
      if(i<0||i>=pixelVolume.Length||pixelVolume[i]==IntPtr.Zero)i=0;
      return pixelVolume[i]!=IntPtr.Zero?pixelVolume[i]:stock;
    }
    public static void VolumesBound(){
      if(useVolume)DrawFlow();
      if(useVolume&&!reported){reported=true;Log("Volume | HLVolumeVS and HLVolumePS bound to particle pass | tier="+fxq.ActiveShader);}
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
        psPostField=Field(g,"psPost",typeof(IntPtr));
        depthMsField=Field(g,"depthMS",null);
        depthSrvField=Field(depthMsField.FieldType,"srv",typeof(IntPtr));
        bindSlotMethod=g.GetMethod("Bind",Any);
        if(bindSlotMethod==null||!bindSlotMethod.IsStatic||bindSlotMethod.ReturnType!=typeof(void)||bindSlotMethod.GetParameters().Length!=2)
          throw new InvalidDataException("Unknown depth bind layout");
        gpu=Field(g,"dev",typeof(IntPtr));makeVS=Field(g,"cVS",null);makePS=Field(g,"cPS",null);
        var state=StaticVoid(g,"PuffState",typeof(IntPtr),typeof(uint),typeof(uint));
        new List<CodeInstruction>(VolumeState(InspectInstructions(state)));
        renderFrameMethod=StaticVoid(g,"RenderFrame");
        var post=StaticVoid(g,"PostPass");
        new List<CodeInstruction>(PostState(InspectInstructions(post)));
        bool enabled=fxq.VolumesEnabled;
        if(!enabled&&!check){Log("Volume | disabled by preset");return;}
        using(var reader=new StreamReader(g.Assembly.GetManifestResourceStream("shaders.hlsl")))gameShaderText=reader.ReadToEnd();
        using(var reader=new StreamReader(typeof(Host).Assembly.GetManifestResourceStream("Volume")))volumeExtensionText=reader.ReadToEnd();
        using(var reader=new StreamReader(typeof(Host).Assembly.GetManifestResourceStream("Post")))postExtensionText=reader.ReadToEnd();
        try{CompileFlow();}catch(Exception e){if(check)throw;Log("Flow unavailable: "+e.Message);}
        long compileStart=Stopwatch.GetTimestamp();
        Array.Clear(volumePS,0,volumePS.Length);
        volumeVS=CompileShader(Assemble("",gameShaderText,volumeExtensionText), "HLVolumeVS","vs_5_0");
        // Check mode validates every preset variant so installation checks catch shader regressions.
        // Runtime compiles the active tier and every cheaper tier needed by adaptive scaling.
        int compiled=0;
        if(check){
          pixelPostCode=CompileShader(Assemble(DefineLine("HL_POST",1),gameShaderText,postExtensionText),"HLPost","ps_5_0");
        }
        if(enabled){
          int maxTier=check?3:Math.Min(3,Math.Max(0,fxq.BaseTier));
          for(int i=0;i<=maxTier;i++){
            try{volumePS[i]=CompileShader(Assemble(VolumeDefines(i),gameShaderText,volumeExtensionText),"HLVolumePS","ps_5_0");compiled++;}
            catch(Exception e){volumePS[i]=null;Log("Volume | tier "+i+" compile failed: "+e.GetBaseException().Message);if(check)throw;}
          }
          if(fxq.Custom){
            try{
              volumePS[4]=CompileShader(Assemble(VolumeDefines(4),gameShaderText,volumeExtensionText),"HLVolumePS","ps_5_0");
              fxq.CustomCompiled=true;if(fxq.ActiveTier==4)fxq.ApplyTier(4);
            }catch(Exception e){
              fxq.CustomCompiled=false;fxq.CustomCompileFailed=true;fxq.ApplyTier(fxq.ActiveTier);
              Log("Volume | custom shader compile failed, using nearest preset: "+e.GetBaseException().Message);
              if(check)throw;
            }
          }
        }else if(check){
          for(int i=0;i<4;i++)volumePS[i]=CompileShader(Assemble(VolumeDefines(i),gameShaderText,volumeExtensionText),"HLVolumePS","ps_5_0");
        }
        int postDist=fxq.Preset==0?100:fxq.BaseDistortion;
        if(!check&&enabled&&postDist>0){
          try{pixelPostCode=CompileShader(Assemble(DefineLine("HL_POST",1),gameShaderText,postExtensionText),"HLPost","ps_5_0");}
          catch(Exception e){pixelPostCode=null;Log("Heat distortion | post shader compile failed: "+e.GetBaseException().Message);}
        }
        byte[] activePs=volumePS[2]!=null?volumePS[2]:(volumePS[0]!=null?volumePS[0]:volumePS[3]);
        double compileMs=(Stopwatch.GetTimestamp()-compileStart)*1000.0/Stopwatch.Frequency;
        Log("Volume | compiled "+compiled+" preset variants"+(fxq.Custom?" + custom":"")+", VS "+volumeVS.Length+" bytes"+(activePs!=null?", PS "+activePs.Length+" bytes":"")+(pixelPostCode!=null?", post "+pixelPostCode.Length+" bytes":"")+" in "+Math.Round(compileMs)+" ms (before game entry)");
        if(check){BindSources(g,h,true);return;}
        h.Patch(state,prefix:new HarmonyMethod(typeof(Host),"BeginVolumes"),transpiler:new HarmonyMethod(typeof(Host),"VolumeState"),postfix:new HarmonyMethod(typeof(Host),"VolumesBound"));
        h.Patch(post,transpiler:new HarmonyMethod(typeof(Host),"PostState"));
        h.Patch(renderFrameMethod,prefix:new HarmonyMethod(typeof(Host),"FrameTimerBegin"),postfix:new HarmonyMethod(typeof(Host),"FrameTimerEnd"));
        BindSources(g,h,false);
      }catch(Exception e){
        if(check)throw;
        Log("Volume | native visuals retained: "+e.GetBaseException().Message);
      }
    }
    // Substitute only the shader pointer consumed by this draw. The game
    // retains ownership of psPost across menus, online sessions and device resets.
    public static IEnumerable<CodeInstruction> PostState(IEnumerable<CodeInstruction> instructions){
      int hits=0;
      foreach(var op in instructions){
        yield return op;
        if(op.opcode==OpCodes.Ldsfld&&psPostField.Equals(op.operand)){
          yield return new CodeInstruction(OpCodes.Call,typeof(Host).GetMethod("SelectHeatPost"));
          hits++;
        }
      }
      if(hits!=1)throw new InvalidDataException("Unknown post shader layout");
    }
    public static IntPtr SelectHeatPost(IntPtr stock){
      if(postError||fxFault||!InGame()||!fxq.VolumesEnabled||fxq.ActiveDistortion<=0)return stock;
      try{
        IntPtr dev=(IntPtr)gpu.GetValue(null);
        if(dev==IntPtr.Zero)return stock;
        if(dev!=lastDevice)BeginVolumes();
        if(!usePost||pixelPostStage==IntPtr.Zero)return stock;
        object dm=depthMsField.GetValue(null);
        if(dm==null)return stock;
        IntPtr depth=(IntPtr)depthSrvField.GetValue(dm);
        if(depth==IntPtr.Zero)return stock;
        bindSlotMethod.Invoke(null,new object[]{9,depth});
        return pixelPostStage;
      }catch(Exception e){postError=true;Log("Heat distortion disabled: "+e.GetBaseException().Message);return stock;}
    }
    public static void FrameTimerBegin(){frameStamp=Stopwatch.GetTimestamp();}
    public static void FrameTimerEnd(){
      if(fluid!=null)fluid.Restore();
      if(frameError)return;
      try{
        long now=Stopwatch.GetTimestamp();double seconds=(now-frameStamp)/(double)Stopwatch.Frequency;
        // Severe frame hitches count as slow frames (clamped so one load spike does not dominate the average).
        if(seconds>0.0&&fxq.AdaptiveOn){if(seconds>0.25)seconds=0.25;NoteRenderFrame(seconds);}
      }catch(Exception e){frameError=true;Log("Adaptive quality disabled: "+e.GetBaseException().Message);}
    }
  }
}
