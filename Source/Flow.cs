using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
namespace HLML {
  public static partial class Host {
    static readonly byte[][] flowCode=new byte[4][];
    static void CompileFlow(){
      using(var r=new StreamReader(typeof(Host).Assembly.GetManifestResourceStream("Flow"))){
        byte[] source=Encoding.ASCII.GetBytes(r.ReadToEnd());
        string[] names={"Advect","Divergence","Relax","Project"};
        for(int i=0;i<4;i++)flowCode[i]=CompileShader(source,names[i],"cs_5_0");
      }
    }
    static FlowGrid fluid;
    static bool flowFailed,flowVisible;
    static double flowTime;
    static void ReleaseFlow(){
      if(fluid!=null)fluid.Dispose();
      fluid=null;flowFailed=false;flowTime=0;
    }
    static void DrawFlow(){
      if(flowFailed||flowCode[3]==null||!flowVisible||fxq.ActiveTier<2)return;
      try{
        if(fluid==null){
          fluid=new FlowGrid();fluid.Init(lastDevice);
          Log("Fire | GPU flow ready, 40x56x40, D3D11 compute");
        }
        int steps=Math.Min(4,(int)(flowTime*60));
        flowTime-=steps/60.0;
        fluid.Run(steps);
      }catch(Exception e){
        ReleaseFlow();flowFailed=true;Log("Fire | procedural fallback: "+e.GetBaseException().Message);
      }
    }
    // Own the compute pipeline on a deferred context. Execute with state restoration
    // and save the game's PS resource across the particle pass.
    sealed class FlowGrid : IDisposable {
      delegate int CreateTex(IntPtr d,int[] desc,IntPtr data,out IntPtr tex);
      delegate int CreateView(IntPtr d,IntPtr tex,IntPtr desc,out IntPtr view);
      delegate int CreateCS(IntPtr d,byte[] code,IntPtr size,IntPtr link,out IntPtr cs);
      delegate int CreateSampler(IntPtr d,int[] desc,out IntPtr sampler);
      delegate int Deferred(IntPtr d,int flags,out IntPtr ctx);
      delegate void Immediate(IntPtr d,out IntPtr ctx);
      delegate void Set(IntPtr ctx,int slot,int n,ref IntPtr ptr);
      delegate void Get(IntPtr ctx,int slot,int n,out IntPtr ptr);
      delegate void SetOutput(IntPtr ctx,int slot,int n,ref IntPtr ptr,IntPtr init);
      delegate void SetCS(IntPtr ctx,IntPtr cs,IntPtr classes,int count);
      delegate void Dispatch(IntPtr ctx,int x,int y,int z);
      delegate void Clear(IntPtr ctx,IntPtr uav,float[] color);
      delegate int Finish(IntPtr ctx,int restore,out IntPtr list);
      delegate void Execute(IntPtr ctx,IntPtr list,int restore);
      static T Fn<T>(IntPtr p,int index) where T:class {
        return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),index*IntPtr.Size),typeof(T));
      }
      static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
      IntPtr dc,ic,sampler,saved;
      readonly IntPtr[] srv=new IntPtr[4],uav=new IntPtr[4],cs=new IntPtr[4];
      Set read,bind;Get get;SetOutput write;SetCS kernel;Dispatch dispatch;Finish finish;Execute execute;
      bool bound;
      public void Init(IntPtr d){
        Fn<Immediate>(d,40)(d,out ic);
        Check(Fn<Deferred>(d,27)(d,0,out dc));
        for(int i=0;i<4;i++){
          byte[] code=flowCode[i];
          Check(Fn<CreateCS>(d,18)(d,code,(IntPtr)code.Length,IntPtr.Zero,out cs[i]));
          // R16G16B16A16_FLOAT velocity/temperature, R32G32_FLOAT pressure/divergence.
          IntPtr tex;
          Check(Fn<CreateTex>(d,6)(d,new[]{40,56,40,1,i<2?10:16,0,136,0,0},IntPtr.Zero,out tex));
          try{
            Check(Fn<CreateView>(d,7)(d,tex,IntPtr.Zero,out srv[i]));
            Check(Fn<CreateView>(d,8)(d,tex,IntPtr.Zero,out uav[i]));
          }finally{Marshal.Release(tex);}
        }
        Check(Fn<CreateSampler>(d,23)(d,new[]{21,1,3,1,0,1,1,0,0,0,0,0,0},out sampler));
        read=Fn<Set>(dc,67);write=Fn<SetOutput>(dc,68);kernel=Fn<SetCS>(dc,69);
        dispatch=Fn<Dispatch>(dc,41);finish=Fn<Finish>(dc,114);execute=Fn<Execute>(ic,58);
        bind=Fn<Set>(ic,8);get=Fn<Get>(ic,73);
        Fn<Clear>(dc,52)(dc,uav[0],new float[4]);
        Step(2);
      }
      void Pass(int k,int a,int b,int dest){
        IntPtr nil=IntPtr.Zero;
        int slot=dest<2?0:1;
        kernel(dc,cs[k],IntPtr.Zero,0);
        if(a>=0)read(dc,0,1,ref srv[a]);
        if(b>=0)read(dc,1,1,ref srv[b]);
        write(dc,slot,1,ref uav[dest],IntPtr.Zero);
        dispatch(dc,10,14,10);
        write(dc,slot,1,ref nil,IntPtr.Zero);
        if(a>=0)read(dc,0,1,ref nil);
        if(b>=0)read(dc,1,1,ref nil);
      }
      void Step(int steps){
        Fn<Set>(dc,70)(dc,0,1,ref sampler);
        for(int i=0;i<steps;i++){
          Pass(0,0,-1,1);Pass(1,1,-1,2);
          Pass(2,-1,2,3);Pass(2,-1,3,2);Pass(2,-1,2,3);
          Pass(3,1,3,0);
        }
        IntPtr list;Check(finish(dc,0,out list));
        try{execute(ic,list,1);}finally{Marshal.Release(list);}
      }
      public void Run(int steps){
        Restore();
        if(steps>0)Step(steps);
        get(ic,120,1,out saved);bind(ic,120,1,ref srv[0]);bound=true;
      }
      public void Restore(){
        if(!bound)return;
        bind(ic,120,1,ref saved);Drop(ref saved);bound=false;
      }
      static void Drop(ref IntPtr p){if(p!=IntPtr.Zero)Marshal.Release(p);p=IntPtr.Zero;}
      public void Dispose(){
        Restore();Drop(ref dc);Drop(ref ic);Drop(ref sampler);
        for(int i=0;i<4;i++){Drop(ref cs[i]);Drop(ref srv[i]);Drop(ref uav[i]);}
      }
    }
  }
}