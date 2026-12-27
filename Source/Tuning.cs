using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
namespace HLML {
  public sealed class Tuning {
    internal static readonly string[] Keys={"Pedestrians","Drivers","Seconds","Density","Smoke","Embers","VolumeQuality"};
    internal static readonly int[] Max={1200,700,45,180,180,200,3};
    internal static readonly int[] Min={0,0,2,30,0,0,0};
    internal readonly int[] Values={620,340,12,100,100,100,3};
    public bool ReportCopy=true;
    public int Peds{get{return Values[0];}}
    public int Cars{get{return Values[1];}}
    public int Seconds{get{return Values[2];}}
    public static Tuning Load(){
      var t=new Tuning();
      if(File.Exists("Studio.ini"))foreach(var s in File.ReadAllLines("Studio.ini")){
        if(s.Trim()=="ReportCopy=0")t.ReportCopy=false;
        if(s.Trim()=="ReportCopy=1")t.ReportCopy=true;
        var parts=s.Split('=');int i=Array.IndexOf(Keys,parts[0]),n;
        if(i>=0&&parts.Length==2&&int.TryParse(parts[1],out n))t.Values[i]=Math.Max(Min[i],Math.Min(n,Max[i]));
      }
      return t;
    }
    public string Summary(bool visual){
      return visual?new[]{"Original shading","Fast volumes","Balanced volumes","High volumes"}[Values[6]]+"   /   Density "+Values[3]+"%":
        "People "+Peds+" m   /   Drivers "+Cars+" m   /   "+Seconds+" sec";
    }
    public string Text(){
      string text="ReportCopy="+(ReportCopy?"1":"0")+"\r\n";for(int i=0;i<Keys.Length;i++)text+=Keys[i]+"="+Values[i]+"\r\n";return text;
    }
  }
  sealed class TuneWindow:StudioWindow {
    public TuneWindow(bool visual){
      var title=visual?"Enhanced Explosions":"Smarter NPC AI";
      int more=visual?82:0;Setup("HLML   /   "+title,660,442+more);
      var mode=Studio.LoadMode();int slot=visual?4:1,offset=visual?3:0;
      var config=Tuning.Load();var inputs=new NumericUpDown[3];
      TextAt(this,title,23,12,440,48,18,white,true);
      var active=new CheckBox{Bounds=new Rectangle(515,19,126,35),Text="Enabled",ForeColor=aqua,Checked=mode[slot]};Controls.Add(active);
      var labels=new[]{"Pedestrian range (m)","Driver range (m)","Alert duration (s)","Particle density (%)","Smoke volume (%)","Spark count (%)"};
      var help=new[]{"Maximum distance for pedestrians to flee.","Approaching drivers slow down near a blast.","How long a blast affects nearby traffic and people.","Scales the flash, rolling flames and ground dust.","Adjusts the rising smoke trail after ignition.","Controls the number of glowing fragments."};
      for(int j=0;j<3;j++){
        int i=j+offset;var box=Box(24,70+j*77,612,71);
        TextAt(box,labels[i],16,6,412,30,11,white,true);
        TextAt(box,help[i],16,34,441,27,9,muted,false);
        inputs[j]=new NumericUpDown{Bounds=new Rectangle(475,21,115,29),Minimum=Tuning.Min[i],Maximum=Tuning.Max[i],Value=config.Values[i],BackColor=bg,ForeColor=white,Increment=i==2?1:10,AccessibleName=labels[i]};
        box.Controls.Add(inputs[j]);
      }
      ComboBox quality=null;
      if(visual){
        var box=Box(24,301,612,76);
        TextAt(box,"Volumetric smoke and fire",16,6,330,30,11,white,true);
        TextAt(box,"More samples improve detail and cost more GPU time.",16,35,370,28,9,muted,false);
        quality=new ComboBox{Bounds=new Rectangle(394,20,196,29),BackColor=bg,ForeColor=white,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,AccessibleName="Volume quality"};
        quality.Items.AddRange(new[]{"Off  /  Original shading","Fast  /  6 samples","Balanced  /  9 samples","High  /  15 samples"});
        quality.SelectedIndex=config.Values[6];box.Controls.Add(quality);
      }
      status=TextAt(this,visual?"Extra particles scale with the blast and available space. Damage is unchanged.":"Set either range to zero to disable that reaction. The game controls active NPCs.",25,303+more,612,54,10,muted,false);
      ButtonAt(this,"Restore defaults",24,369+more,158,43,delegate{var t=new Tuning();if(visual)quality.SelectedIndex=t.Values[6];for(int j=0;j<3;j++)inputs[j].Value=t.Values[offset+j];});
      CancelButton=ButtonAt(this,"Cancel",290,369+more,120,43,Close);
      var save=ButtonAt(this,"Save and return",424,369+more,212,43,delegate{
        for(int j=0;j<3;j++)config.Values[offset+j]=(int)inputs[j].Value;
        if(visual)config.Values[6]=quality.SelectedIndex;
        mode[slot]=active.Checked;Home.SaveMode(mode[0],mode[1],mode[2],Studio.Rate(),mode[3],mode[4],config);Close();
      });save.BackColor=aqua;save.ForeColor=bg;
    }
  }
}
