using System;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;

namespace HLML {
  public sealed class Settings {
    public static readonly string[] Keys={"Fire","Ambulances","Police","DispatchFactor","MaxWaitSeconds","Helicopters","Approaches","DepartureGap"};
    public const string FileName=@"Mods\ResponseControl.ini";
    public readonly int[] Counts={50,50,50};
    public int Helicopters=4, Approaches=4;
    public float DepartureGap=1.5f;
    public float Factor=.05f, Maximum=2.5f;
    public long Total {get{return (long)Counts[0]+Counts[1]+Counts[2];}}
    public float Wait(float normal){return Math.Min(Maximum,normal*Factor);}
    public string Value(int i){
      if(i==5||i==6)return (i==5?Helicopters:Approaches).ToString(CultureInfo.InvariantCulture);
      if(i==7)return DepartureGap.ToString("R",CultureInfo.InvariantCulture);
      return i<3?Counts[i].ToString(CultureInfo.InvariantCulture):(i==3?Factor:Maximum).ToString("R",CultureInfo.InvariantCulture);
    }
    public void Set(int i,string value){
      value=value.Trim();
      if(i<3||i==5||i==6){
        int n;
        if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n))
          throw new FormatException(Keys[i]+" needs a whole number from 0 to 2147483647.");
        if(i==5)Helicopters=n;
        else if(i==6){
          if(n>8)throw new FormatException("Choose 0 to 8 road approaches. Zero keeps native routes.");
          Approaches=n;
        }else Counts[i]=n;
      }else{
        float f;
        if(!float.TryParse(value,NumberStyles.AllowDecimalPoint|NumberStyles.AllowExponent,CultureInfo.InvariantCulture,out f)
           ||f<0||float.IsNaN(f)||float.IsInfinity(f))
          throw new FormatException(Keys[i]+" needs a finite, nonnegative number.");
        if(i==3)Factor=f;else if(i==7)DepartureGap=f;else Maximum=f;
      }
    }
    public static Settings Parse(string text){
      var s=new Settings();var seen=new HashSet<int>();
      foreach(string part in text.Split('\n')){
        string t=part.Trim();
        if(t==""||t.StartsWith(";")||t=="[ResponseControl]"||t=="[MassiveResponse]")continue;
        int pos=t.IndexOf('=');
        if(pos<=0)throw new FormatException("Expected a setting and a value.");
        int index=Array.IndexOf(Keys,t.Substring(0,pos).Trim());
        if(index<0||!seen.Add(index))throw new FormatException("Unknown or duplicate setting. Check the response file.");
        s.Set(index,t.Substring(pos+1));
      }
      if(seen.Count!=Keys.Length && !(seen.Count==5&&seen.SetEquals(new[]{0,1,2,3,4})))throw new FormatException("Missing Response Control settings.");
      return s;
    }
    public static Settings Read(string path){
      if(new FileInfo(path).Length>16384)throw new InvalidDataException("Preset file is too large.");
      return Parse(File.ReadAllText(path));
    }
    public override string ToString(){
      var text=new StringBuilder("[ResponseControl]\r\n; Placement attempts on eligible crash plans. Actual arrivals depend on the scene.\r\n");
      for(int i=0;i<Keys.Length;i++){
        if(i==3)text.AppendLine("; Dispatch wait = smaller of original wait times factor and maximum seconds.");
        if(i==5)text.AppendLine("; Minimum rescue helicopters. Zero keeps native air support.");
        if(i==6)text.AppendLine("; Road approaches 0-8. Spacing in seconds per approach follows the initial wait.");
        text.AppendLine(Keys[i]+"="+Value(i));
      }
      return text.ToString();
    }
    public void Save(string path,bool backup){
      string text=ToString(); Parse(text);
      if(File.Exists(path)&&File.ReadAllText(path)==text)return;
      if(backup&&File.Exists(path)){
        Directory.CreateDirectory("Backups");
        File.Copy(path,Path.Combine("Backups","Dispatch-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+".ini"));
      }
      Portable.Atomic(path,delegate(string tmp){File.WriteAllText(tmp,text,new UTF8Encoding(false));});
    }
  }

  internal static class Portable {
    public const string Version="0.14";
    public const string Bundle="HLML-Studio-0.14.zip";
    static readonly string LocalFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HLML","GamePath-0.14.txt");
    public static string Game {
      get {
        string path=File.Exists(LocalFile)?LocalFile:Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.4.1.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.5.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.5.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.6.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.6.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.7.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.7.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.8.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.8.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.9.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.9.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.10.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.10.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.11.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.11.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.1.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.1.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.2.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.2.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.3.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.3.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.4.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.12.4.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.13.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.13.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.13.1.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.13.1.txt");
        if(!File.Exists(LocalFile)&&File.Exists(Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.13.2.txt")))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath-0.13.2.txt");
        if(!File.Exists(path))path=Path.Combine(Path.GetDirectoryName(LocalFile),"GamePath.txt");
        return File.Exists(path)?File.ReadAllText(path).Trim():"";
      }
    }
    public static void Choose(string file){
      CheckGame(file);
      Directory.CreateDirectory(Path.GetDirectoryName(LocalFile));
      Atomic(LocalFile,delegate(string tmp){File.WriteAllText(tmp,Path.GetFullPath(file));});
    }
    public static string Hash(string path){
      using(var sha=SHA256.Create())using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    public static void CheckGame(string path){
      if(!File.Exists(path)||!Path.GetFileName(path).Equals("HardLanding.exe",StringComparison.OrdinalIgnoreCase))throw new FileNotFoundException("Choose your installed HardLanding.exe in Game location.");
      if(!Host.Supports(Hash(path)))throw new InvalidDataException("Unsupported Hard Landing build. Modded play is disabled.");
    }
    public static void CheckFiles(){
      if(Hash("0Harmony.dll")!=Pins.Library||Hash("Harmony-LICENSE.txt")!=Pins.Notice)
        throw new InvalidDataException("A loader component differs from this build. Extract a clean copy of the ZIP.");
    }
    public static void Atomic(string path,Action<string> write){
      string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
      try{
        write(temp);
        if(File.Exists(path)) File.Replace(temp,path,null);
        else File.Move(temp,path);
      }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void Add(ZipArchive z,string name,byte[] content){
      var entry=z.CreateEntry(name,CompressionLevel.Optimal);
      using(var stream=entry.Open())stream.Write(content,0,content.Length);
    }
    static byte[] Embedded(string name){
      using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
      using(var b=new MemoryStream()){s.CopyTo(b);return b.ToArray();}
    }
    public static void Export(string path,Aircraft model,bool[] options,double rate){
      CheckFiles();
      if(!String.Equals(Path.GetExtension(path),".zip",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Choose a .zip file.");

      Atomic(path,delegate(string tmp){
        using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))
        using(var z=new ZipArchive(file,ZipArchiveMode.Create)){
          Add(z,"HLML.exe",File.ReadAllBytes(Assembly.GetExecutingAssembly().Location));
          Add(z,"0Harmony.dll",File.ReadAllBytes("0Harmony.dll"));
          Add(z,"Harmony-LICENSE.txt",File.ReadAllBytes("Harmony-LICENSE.txt"));
          Add(z,"Aircraft/Active.hlplane",model.Bytes());
          Add(z,"Mods/ResponseControl.ini",Encoding.UTF8.GetBytes(Settings.Read(Settings.FileName).ToString()));
          Add(z,"Studio.ini",Encoding.UTF8.GetBytes(Studio.ModeText(options[0],options[1],options[2],rate,options[3],options[4],Tuning.Load())));
          Add(z,"README.txt",Embedded("Guide"));
        }
      });
    }
  }
}
