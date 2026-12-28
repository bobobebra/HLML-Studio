using System;
using System.IO;
using System.Reflection;
namespace HLML {
  public static partial class Host {
    static MethodInfo Signature(Type g,string name,Type result,params Type[] args){
      var m=g.GetMethod(name,Any);
      if(m==null||!m.IsStatic||(m.ReturnType!=result&&!(g.Assembly.ReflectionOnly&&m.ReturnType.AssemblyQualifiedName==result.AssemblyQualifiedName))||m.GetParameters().Length!=args.Length)
        throw new InvalidDataException("Unknown method "+name);
      var pars=m.GetParameters();
      for(int i=0;i<args.Length;i++)if(pars[i].ParameterType.AssemblyQualifiedName!=args[i].AssemblyQualifiedName)
        throw new InvalidDataException("Unexpected argument "+name+" "+pars[i].ParameterType);
      return m;
    }
    static MethodInfo StaticVoid(Type g,string name,params Type[] args){return Signature(g,name,typeof(void),args);}
  }
}

