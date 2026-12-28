using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
namespace HLML {
  public sealed class Tuning {
    // Stable indices. 0..2 NPC tuning, 3..5 particle multipliers, 6 preset, 7..17 derived visual settings.
    internal static readonly string[] Keys={"Pedestrians","Drivers","Seconds","Density","Smoke","Embers","QualityPreset","RaySteps","ShadowSteps","Distortion","LightBoost","SmokeLife","Debris","VolumetricShadows","AdaptiveQuality","MaxVolumes","FireDetail","SmokeDetail"};
    internal static readonly int[] Min={0,0,2,30,0,0,0,4,0,0,0,50,0,0,0,16,0,0};
    internal static readonly int[] Max={1200,700,45,180,180,200,5,24,5,150,150,250,200,1,1,192,2,2};
    internal static readonly int[] Defaults={620,340,12,100,100,100,3,12,3,100,100,120,100,1,1,128,1,1};
    // Derived values for presets 0 Off, 1 Performance, 2 Balanced, 3 High, 4 Ultra. Custom (5) keeps values.
    static readonly int[][] PresetValues={
      new[]{4,0,0,0,100,0,0,1,20,0,0},
      new[]{5,1,50,70,100,60,1,1,48,0,0},
      new[]{8,2,80,90,110,85,1,1,80,1,1},
      new[]{12,3,100,100,120,100,1,1,128,1,1},
      new[]{18,4,100,115,145,125,1,1,176,1,2}
    };
    public readonly int[] Values=(int[])Defaults.Clone();
    public bool ReportCopy=true;
    public int Peds{get{return Values[0];}}
    public int Cars{get{return Values[1];}}
    public int Seconds{get{return Values[2];}}
    public int Density{get{return Values[3];}}
    public int Smoke{get{return Values[4];}}
    public int Embers{get{return Values[5];}}
    public int Preset{get{return Values[6];}}
    public int RaySteps{get{return Values[7];}}
    public int ShadowSteps{get{return Values[8];}}
    public int Distortion{get{return Values[9];}}
    public int LightBoost{get{return Values[10];}}
    public int SmokeLife{get{return Values[11];}}
    public int Debris{get{return Values[12];}}
    public int VolumetricShadows{get{return Values[13];}}
    public int AdaptiveQuality{get{return Values[14];}}
    public int MaxVolumes{get{return Values[15];}}
    public int FireDetail{get{return Values[16];}}
    public int SmokeDetail{get{return Values[17];}}
    public static string PresetName(int p){
      return p==0?"Off":p==1?"Performance":p==2?"Balanced":p==3?"High":p==4?"Ultra":"Custom";
    }
    public static string PresetHelp(int p){
      if(p==0)return "Original shading and lighting. Volumetric volumes and heat haze are off; extra particles remain.";
      if(p==1)return "Fast ray steps and fewer volumes for integrated graphics and high frame rates.";
      if(p==2)return "Balanced detail with limited self-shadowing. Good for laptop GPUs.";
      if(p==3)return "Default cinematic look: volumetric fire, smoke trails, shadows, lights and heat haze.";
      if(p==4)return "Maximum ray steps, self-shadowing, volumes and persistence for high-end GPUs.";
      return "Use the values below. Editing any value switches the preset to Custom.";
    }
    public void SetPreset(int p){
      p=Math.Max(0,Math.Min(5,p));Values[6]=p;
      if(p<5){for(int j=0;j<PresetValues[p].Length;j++)Values[7+j]=PresetValues[p][j];}
    }
    public int LegacyVolumeQuality{
      get{
        int p=Values[6];
        if(p==0)return 0;
        if(p==1)return 1;
        if(p==2)return 2;
        if(p==3||p==4)return 3;
        return Values[7]<=6?1:Values[7]<=9?2:3;
      }
    }
    public void ResetVisual(){
      for(int j=3;j<=5;j++)Values[j]=Defaults[j];
      SetPreset(3);
    }
    public static Tuning Load(){
      var t=new Tuning();bool presetSeen=false;int legacy=-1;
      if(File.Exists("Studio.ini"))foreach(var raw in File.ReadAllLines("Studio.ini")){
        string s=raw.Trim();
        if(s=="ReportCopy=0"){t.ReportCopy=false;continue;}
        if(s=="ReportCopy=1"){t.ReportCopy=true;continue;}
        var parts=s.Split('=');int n;
        if(parts.Length!=2||!int.TryParse(parts[1],out n))continue;
        if(parts[0]=="VolumeQuality"){legacy=Math.Max(0,Math.Min(3,n));continue;}
        int i=Array.IndexOf(Keys,parts[0]);
        if(i<0)continue;
        if(i==6)presetSeen=true;
        t.Values[i]=Math.Max(Min[i],Math.Min(n,Max[i]));
      }
      if(!presetSeen){
        // 0.12.x migration: VolumeQuality 0 Off, 1 Fast, 2 Balanced, 3 High.
        t.SetPreset(legacy>=0?legacy:3);
      }else if(t.Values[6]!=5)t.SetPreset(t.Values[6]);
      return t;
    }
    public string Summary(bool visual){
      return visual?PresetName(Values[6])+"   /   Density "+Density+"%   /   Smoke "+Smoke+"%   /   Embers "+Embers+"%":
        "People "+Peds+" m   /   Drivers "+Cars+" m   /   "+Seconds+" sec";
    }
    public string Text(){
      string text="ReportCopy="+(ReportCopy?"1":"0")+"\r\n";
      for(int i=0;i<6;i++)text+=Keys[i]+"="+Values[i]+"\r\n";
      text+="VolumeQuality="+LegacyVolumeQuality+"\r\n";
      for(int i=6;i<Keys.Length;i++)text+=Keys[i]+"="+Values[i]+"\r\n";
      return text;
    }
  }
  sealed class TuneWindow:StudioWindow {
    readonly bool visual; bool filling;
    Tuning config;
    ComboBox preset; Label presetHelp; CheckBox active;
    NumericUpDown peds,drivers,seconds,density,smoke,embers,raySteps,shadowSteps,maxVolumes,distortion,lightBoost,smokeLife,debris,fireDetail,smokeDetail;
    CheckBox shadows,adaptive;
    public TuneWindow(bool visual){
      this.visual=visual;
      config=Tuning.Load();
      if(visual)BuildVisual();else BuildNpc();
    }
    void BuildNpc(){
      Setup("HLML   /   Smarter NPC AI",660,442);
      var mode=Studio.LoadMode();
      TextAt(this,"Smarter NPC AI",23,12,440,48,18,white,true);
      active=new CheckBox{Bounds=new Rectangle(515,19,126,35),Text="Enabled",ForeColor=aqua,Checked=mode[1]};Controls.Add(active);
      var labels=new[]{"Pedestrian range (m)","Driver range (m)","Alert duration (s)"};
      var help=new[]{"Maximum distance for pedestrians to flee.","Approaching drivers slow down near a blast.","How long a blast affects nearby traffic and people."};
      for(int j=0;j<3;j++){
        var box=Box(24,70+j*77,612,71);
        TextAt(box,labels[j],16,6,412,30,11,white,true);
        TextAt(box,help[j],16,34,441,27,9,muted,false);
        var b=new NumericUpDown{Bounds=new Rectangle(475,21,115,29),Minimum=Tuning.Min[j],Maximum=Tuning.Max[j],Value=config.Values[j],BackColor=bg,ForeColor=white,Increment=10,AccessibleName=labels[j]};
        box.Controls.Add(b);
        if(j==0)peds=b;else if(j==1)drivers=b;else seconds=b;
      }
      status=TextAt(this,"Set either range to zero to disable that reaction. The game controls active NPCs.",25,303,612,54,10,muted,false);
      ButtonAt(this,"Restore defaults",24,369,158,43,delegate{var t=new Tuning();peds.Value=t.Values[0];drivers.Value=t.Values[1];seconds.Value=t.Values[2];});
      CancelButton=ButtonAt(this,"Cancel",290,369,120,43,Close);
      var save=ButtonAt(this,"Save and return",424,369,212,43,delegate{
        for(int j=0;j<3;j++)config.Values[j]=(int)(j==0?peds.Value:j==1?drivers.Value:seconds.Value);
        mode[1]=active.Checked;Home.SaveMode(mode[0],mode[1],mode[2],Studio.Rate(),mode[3],mode[4],config);
      });save.BackColor=aqua;save.ForeColor=bg;
    }
    void BuildVisual(){
      Setup("HLML   /   Enhanced Explosions",720,724);
      TextAt(this,"Enhanced Explosions & Fire",23,12,455,42,18,white,true);
      var mode=Studio.LoadMode();
      active=new CheckBox{Bounds=new Rectangle(574,16,126,35),Text="Enabled",ForeColor=aqua,Checked=mode[4]};Controls.Add(active);
      var top=Box(24,62,672,74);
      TextAt(top,"Graphics preset",16,5,300,27,11,white,true);
      presetHelp=TextAt(top,"",16,36,392,32,8.5f,muted,false);
      preset=new ComboBox{Bounds=new Rectangle(426,10,230,30),BackColor=bg,ForeColor=white,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,AccessibleName="Graphics preset"};
      preset.Items.AddRange(new[]{"Off  /  Original shading","Performance","Balanced","High","Ultra","Custom"});
      top.Controls.Add(preset);
      // Left column: flame and particle detail.
      int lx=24,rx=370,y0=146,step=68;
      density=NumericRow(lx,y0+step*0,"Particle density (%)","Scales the flash, explosion dust and fire puffs.",30,180,3);
      smoke=NumericRow(lx,y0+step*1,"Smoke volume (%)","Adjusts smoke puffs emitted by explosions and fires.",0,180,4);
      embers=NumericRow(lx,y0+step*2,"Ember count (%)","Controls glowing embers and burning fragments.",0,200,5);
      smokeLife=NumericRow(lx,y0+step*3,"Smoke persistence (%)","Longer smoke trails and slower atmospheric thinning.",50,250,11);
      debris=NumericRow(lx,y0+step*4,"Burning debris (%)","Scales fire and smoke trails on flying burning debris.",0,200,12);
      fireDetail=NumericRow(lx,y0+step*5,"Fire detail (0-2)","Extra turbulence layers in flame volumes.",0,2,16);
      raySteps=NumericRow(lx,y0+step*6,"Ray samples","Samples per volumetric ray. Higher is smoother and slower.",4,24,7);
      // Right column: lighting, heat haze, shadows and performance.
      int ry=140;
      shadowSteps=NumericRow(rx,ry+step*0,"Self-shadow samples","Light-march taps for smoke and soot self-shadowing.",0,5,8);
      maxVolumes=NumericRow(rx,ry+step*1,"Fire volume budget","Maximum custom volumetric sources drawn each frame.",16,192,15);
      distortion=NumericRow(rx,ry+step*2,"Heat distortion (%)","Screen-space heat shimmer above fires and blasts.",0,150,9);
      lightBoost=NumericRow(rx,ry+step*3,"Fire light (%)","Strength of dynamic fire and explosion lighting.",0,150,10);
      smokeDetail=NumericRow(rx,ry+step*4,"Smoke detail (0-2)","Extra density octaves and scattering in smoke volumes.",0,2,17);
      var row=Box(rx,ry+step*5,312,62);
      TextAt(row,"Volumetric self-shadowing",14,5,205,24,10,white,true);
      TextAt(row,"Sun and soot shadowing inside smoke and fire.",14,30,210,25,8,muted,false);
      shadows=new CheckBox{Bounds=new Rectangle(238,16,58,28),Appearance=Appearance.Button,FlatStyle=FlatStyle.Flat,TextAlign=ContentAlignment.MiddleCenter,AccessibleName="Volumetric self-shadowing"};
      shadows.FlatAppearance.BorderSize=0;row.Controls.Add(shadows);
      var row2=Box(rx,ry+step*6,312,62);
      TextAt(row2,"Adaptive performance",14,5,205,24,10,white,true);
      TextAt(row2,"Lowers visual cost briefly if frame time rises.",14,30,210,25,8,muted,false);
      adaptive=new CheckBox{Bounds=new Rectangle(238,16,58,28),Appearance=Appearance.Button,FlatStyle=FlatStyle.Flat,TextAlign=ContentAlignment.MiddleCenter,AccessibleName="Adaptive performance"};
      adaptive.FlatAppearance.BorderSize=0;row2.Controls.Add(adaptive);
      int by=y0+step*7+4;
      status=TextAt(this,"",24,by,672,42,9,muted,false);
      ButtonAt(this,"Restore defaults",24,by+46,172,42,delegate{config.ResetVisual();preset.SelectedIndex=3;Fill();});
      CancelButton=ButtonAt(this,"Cancel",360,by+46,120,42,Close);
      var save=ButtonAt(this,"Save and return",492,by+46,204,42,delegate{
        Read();
        if(preset.SelectedIndex<5)config.SetPreset(preset.SelectedIndex);
        mode[4]=active.Checked;
        Home.SaveMode(mode[0],mode[1],mode[2],Studio.Rate(),mode[3],mode[4],config);
        Close();
      });save.BackColor=aqua;save.ForeColor=bg;
      preset.SelectedIndexChanged+=delegate{if(filling)return;config.SetPreset(preset.SelectedIndex);Fill();};
      EventHandler edited=delegate{if(filling)return;filling=true;preset.SelectedIndex=5;filling=false;};
      foreach(var n in new[]{density,smoke,embers,smokeLife,debris,fireDetail,raySteps,shadowSteps,maxVolumes,distortion,lightBoost,smokeDetail})n.ValueChanged+=edited;
      shadows.CheckedChanged+=delegate{if(filling)return;SyncToggle(shadows);filling=true;preset.SelectedIndex=5;filling=false;};
      adaptive.CheckedChanged+=delegate{if(filling)return;SyncToggle(adaptive);filling=true;preset.SelectedIndex=5;filling=false;};
      Fill();
    }
    void Fill(){
      filling=true;
      try{
        preset.SelectedIndex=Math.Max(0,Math.Min(5,config.Values[6]));
        presetHelp.Text=Tuning.PresetHelp(preset.SelectedIndex);
        density.Value=config.Values[3];smoke.Value=config.Values[4];embers.Value=config.Values[5];
        density.Enabled=smoke.Enabled=embers.Enabled=preset.SelectedIndex!=0;
        raySteps.Value=config.Values[7];shadowSteps.Value=config.Values[8];maxVolumes.Value=config.Values[15];
        distortion.Value=config.Values[9];lightBoost.Value=config.Values[10];smokeLife.Value=config.Values[11];
        debris.Value=config.Values[12];fireDetail.Value=config.Values[16];smokeDetail.Value=config.Values[17];
        shadows.Checked=config.Values[13]!=0;adaptive.Checked=config.Values[14]!=0;
        SyncToggle(shadows);SyncToggle(adaptive);
        bool on=preset.SelectedIndex!=0;
        foreach(var c in new Control[]{raySteps,shadowSteps,maxVolumes,distortion,lightBoost,smokeLife,debris,fireDetail,smokeDetail,shadows,adaptive})c.Enabled=on;
        Status("Save and restart Hard Landing. Off keeps extra particles with original shading. Adaptive scaling never changes gameplay.");
      }finally{filling=false;}
    }
    void SyncToggle(CheckBox c){
      c.Text=c.Checked?"On":"Off";c.BackColor=c.Checked?Color.FromArgb(27,65,68):soft;c.ForeColor=c.Checked?aqua:muted;
    }
    void Read(){
      config.Values[3]=(int)density.Value;config.Values[4]=(int)smoke.Value;config.Values[5]=(int)embers.Value;
      config.Values[7]=(int)raySteps.Value;config.Values[8]=(int)shadowSteps.Value;config.Values[9]=(int)distortion.Value;
      config.Values[10]=(int)lightBoost.Value;config.Values[11]=(int)smokeLife.Value;config.Values[12]=(int)debris.Value;
      config.Values[13]=shadows.Checked?1:0;config.Values[14]=adaptive.Checked?1:0;config.Values[15]=(int)maxVolumes.Value;
      config.Values[16]=(int)fireDetail.Value;config.Values[17]=(int)smokeDetail.Value;
      config.Values[6]=preset.SelectedIndex;
    }
    NumericUpDown NumericRow(int x,int y,string label,string help,int min,int max,int index){
      var box=Box(x,y,332,62);
      TextAt(box,label,14,5,224,24,10,white,true);
      TextAt(box,help,14,30,224,25,8,muted,false);
      var b=new NumericUpDown{Bounds=new Rectangle(244,17,74,28),Minimum=min,Maximum=max,Value=config.Values[index],BackColor=bg,ForeColor=white,AccessibleName=label};
      box.Controls.Add(b);return b;
    }
  }
}
