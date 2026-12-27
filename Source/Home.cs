using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Globalization;

namespace HLML {
  sealed class Home:StudioWindow {
    readonly CheckBox[] enabled=new CheckBox[5];
    readonly Label[] summaries=new Label[5];
    Button play;
    CheckBox report;
    bool loading;
    public Home(){
      Setup("HLML   /   Hard Landing",720,748);
      TextAt(this,"HLML",26,13,116,48,23,aqua,true);
      TextAt(this,"Hard Landing",144,20,245,34,14,white,true);
      TextAt(this,"STUDIO   /   0.12.4",562,21,130,32,10,muted,true).TextAlign=ContentAlignment.MiddleRight;
      report=new CheckBox{Bounds=new Rectangle(345,20,211,34),Text="Copy crash report",ForeColor=aqua,AccessibleName="Enable copy all details in crash reports"};
      Controls.Add(report);
      report.CheckedChanged+=delegate{
        if(loading)return;
        try{
          var t=Tuning.Load();t.ReportCopy=report.Checked;
          SaveMode(enabled[0].Checked,enabled[1].Checked,enabled[2].Checked,Studio.Rate(),enabled[3].Checked,enabled[4].Checked,t);
          RefreshState();Status(t.ReportCopy?"Use Copy all details on the report. Click JSON to switch to text.":"Report copying disabled.");
        }catch(Exception e){RefreshState();Status(e.Message);}
      };
      Card(3,76,"Response Control",delegate{return new DispatchWindow();});
      Card(4,173,"Enhanced Explosions",delegate{return new TuneWindow(true);});
      Card(1,270,"Smarter NPC AI",delegate{return new TuneWindow(false);});
      Card(2,367,"Unlimited Speed",delegate{return new SpeedWindow();});
      Card(0,464,"Aircraft Studio",delegate{return new Manager();});
      ButtonAt(this,"Game location",26,572,151,35,ChooseGame);
      ButtonAt(this,"Check installation",185,572,183,35,Inspect);
      ButtonAt(this,"Open log",376,572,147,35,OpenLog);
      ButtonAt(this,"Share ZIP",531,572,163,35,Share);
      status=TextAt(this,"",27,616,666,46,10,muted,false);
      ButtonAt(this,"Play original",26,679,215,48,delegate{StartGame(false);});
      play=ButtonAt(this,"Launch modded",253,679,441,48,delegate{StartGame(true);});
      play.Font=new Font("Segoe UI",11,FontStyle.Bold);play.BackColor=aqua;play.ForeColor=bg;
      RefreshState();
    }
    void Card(int id,int y,string title,Func<Form> make){
      var box=Box(26,y,668,91);
      box.Paint+=delegate(object sender,PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        Color ink=id==3?Color.FromArgb(255,111,93):id==4?Color.FromArgb(255,180,76):id==1?Color.FromArgb(148,185,255):aqua;
        using(var brush=new SolidBrush(ink))
        using(var pen=new Pen(ink,2.4f)){
          g.FillRectangle(brush,0,0,4,96);
          g.TranslateTransform(43,48);
          if(id==3){
            g.DrawArc(pen,-10,-9,20,20,180,180);
            g.DrawLine(pen,-10,1,-10,8);g.DrawLine(pen,10,1,10,8);
            g.DrawLine(pen,-14,9,14,9);g.DrawLine(pen,-15,14,15,14);
            g.DrawLine(pen,-5,0,-5,5);g.DrawLine(pen,0,-19,0,-14);
            g.DrawLine(pen,-16,-13,-12,-9);g.DrawLine(pen,16,-13,12,-9);
          }else if(id==4){
            g.DrawPolygon(pen,new Point[]{new Point(-2,-18),new Point(5,-6),new Point(15,-12),new Point(11,0),new Point(19,5),new Point(7,8),new Point(4,18),new Point(-3,10),new Point(-14,15),new Point(-10,3),new Point(-18,-5),new Point(-6,-5)});
            g.FillEllipse(brush,-4,-4,9,9);
          }else if(id==1){
            g.DrawEllipse(pen,3,-17,8,8);
            g.DrawLines(pen,new Point[]{new Point(-15,14),new Point(-8,12),new Point(-2,1),new Point(7,7),new Point(6,17)});
            g.DrawLines(pen,new Point[]{new Point(-2,1),new Point(2,-7),new Point(9,0),new Point(16,-4)});
            g.DrawLines(pen,new Point[]{new Point(2,-7),new Point(-9,-7),new Point(-14,0)});
          }else if(id==2){
            g.DrawArc(pen,-17,-14,34,34,150,240);
            g.DrawLine(pen,0,3,11,-8);g.FillEllipse(brush,-3,0,6,6);
          }else{
            g.FillPolygon(brush,new Point[]{new Point(0,-19),new Point(3,-15),new Point(3,-6),new Point(17,4),new Point(17,8),new Point(3,3),new Point(2,12),new Point(7,16),new Point(7,19),new Point(0,17),new Point(-7,19),new Point(-7,16),new Point(-2,12),new Point(-3,3),new Point(-17,8),new Point(-17,4),new Point(-3,-6),new Point(-3,-15)});
          }
        }
      };
      TextAt(box,title,78,13,340,36,14,white,true);
      summaries[id]=TextAt(box,"",79,49,345,29,9.5f,muted,false);
      var toggle=enabled[id]=new CheckBox{Bounds=new Rectangle(432,29,92,38),Appearance=Appearance.Button,FlatStyle=FlatStyle.Flat,TextAlign=ContentAlignment.MiddleCenter,AccessibleName=title+" enabled",Cursor=Cursors.Hand,Font=new Font("Segoe UI",9,FontStyle.Bold)};
      toggle.FlatAppearance.BorderSize=0;toggle.FlatAppearance.CheckedBackColor=Color.FromArgb(27,65,68);toggle.BackColor=soft;
      toggle.CheckedChanged+=delegate{
        if(loading)return;
        try{SaveMode(enabled[0].Checked,enabled[1].Checked,enabled[2].Checked,Studio.Rate(),enabled[3].Checked,enabled[4].Checked);}
        catch(Exception ex){RefreshState();Status(ex.Message);return;}
        RefreshState();
      };
      box.Controls.Add(toggle);
      var b=ButtonAt(box,"Configure",534,29,115,38,delegate{
        using(var form=make()){form.StartPosition=FormStartPosition.CenterParent;form.ShowDialog(this);}
        RefreshState();
      });
      b.AccessibleName="Configure "+title;
    }
    internal static void SaveMode(bool air,bool npc,bool speed,double rate,bool response,bool effects,Tuning config=null){
      string text=Studio.ModeText(air,npc,speed,rate,response,effects,config??Tuning.Load());
      if(File.Exists("Studio.ini")){
        if(File.ReadAllText("Studio.ini")==text)return;
        Directory.CreateDirectory("Backups");
        File.Copy("Studio.ini",Path.Combine("Backups","Studio-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+".ini"));
      }
      Portable.Atomic("Studio.ini",delegate(string tmp){File.WriteAllText(tmp,text);});
    }
    void RefreshState(){
      var opts=Studio.LoadMode();loading=true;
      for(int i=0;i<5;i++){
        enabled[i].Checked=opts[i];enabled[i].Text=opts[i]?"On":"Off";enabled[i].ForeColor=opts[i]?aqua:muted;
      }
      report.Checked=Tuning.Load().ReportCopy;loading=false;
      try{
        var v=Settings.Read(Settings.FileName);
        summaries[3].Text=string.Format("Fire {0}   /   EMS {1}   /   Police {2}   /   Air {3}",v.Counts[0],v.Counts[1],v.Counts[2],v.Helicopters);
      }catch{summaries[3].Text="Configure to repair response settings";}
      try{summaries[2].Text="Above 100%   /   +"+Studio.Rate().ToString("G5")+"% per second";}catch(FormatException){summaries[2].Text="Open Configure to repair the rate";}
      try{var a=Aircraft.Load(Studio.Current);summaries[0].Text=a.Name+"   /   "+Aircraft.Slots[a.Slot];}
      catch{summaries[0].Text="Configure to restore an aircraft";}
      var tune=Tuning.Load();
      summaries[1].Text=tune.Summary(false);summaries[4].Text=tune.Summary(true);
      play.Enabled=report.Checked||Array.Exists(opts,x=>x);play.Text=play.Enabled?"Launch modded":"Enable a mod to launch";
      Status(File.Exists(Portable.Game)?"Linked   /   "+Path.GetFileName(Path.GetDirectoryName(Portable.Game))+"   /   "+Path.GetFileName(Portable.Game):"Select your installed HardLanding.exe using Game location.");
    }
    void ChooseGame(){
      using(var d=new OpenFileDialog{Title="Choose your installed HardLanding.exe",Filter="Hard Landing|HardLanding.exe",RestoreDirectory=true}){
        if(File.Exists(Portable.Game))d.InitialDirectory=Path.GetDirectoryName(Portable.Game);
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        Portable.Choose(d.FileName);RefreshState();Status("Linked "+d.FileName);
      }
    }
    bool Linked(){
      if(!File.Exists(Portable.Game))ChooseGame();
      return File.Exists(Portable.Game);
    }
    void StartGame(bool modded){
      if(!Linked())return;
      if(modded)Studio.Check(false,Portable.Game);else Portable.CheckGame(Portable.Game);
      using(var p=Process.Start(new ProcessStartInfo(modded?Application.ExecutablePath:Path.GetFullPath(Portable.Game),modded?"--play":""){UseShellExecute=false,WorkingDirectory=modded?AppDomain.CurrentDomain.BaseDirectory:Path.GetDirectoryName(Portable.Game)})){}
      WindowState=FormWindowState.Minimized;
    }
    void Inspect(){
      if(!Linked())return;
      using(var p=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--check"){UseShellExecute=false,CreateNoWindow=true})){
        if(!p.WaitForExit(15000))throw new Exception("Check is taking longer than expected. See BuildCheck.log.");
        if(p.ExitCode!=0)throw new Exception("Compatibility check failed. See BuildCheck.log.");
      }
      Status("Offline check passed. The game stayed closed.");
    }
    void OpenLog(){
      string log=File.GetLastWriteTimeUtc("Studio.log")>File.GetLastWriteTimeUtc("BuildCheck.log")?"Studio.log":"BuildCheck.log";
      if(!File.Exists(log))throw new IOException("Run Check installation first.");
      Process.Start(new ProcessStartInfo("notepad.exe","\""+Path.GetFullPath(log)+"\""){UseShellExecute=false});
    }
    void Share(){
      if(MessageBox.Show(this,"Include the saved aircraft and material files, mod settings and loader? Only share aircraft you may redistribute.","Share ZIP",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
      using(var d=new SaveFileDialog{FileName=Portable.Bundle,Filter="Portable loader|*.zip",DefaultExt="zip",RestoreDirectory=true}){
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        var mode=Studio.LoadMode();Portable.Export(d.FileName,Aircraft.Load(Studio.Current),mode,Studio.Rate());Status("Created "+d.FileName);
      }
    }
  }

  sealed class DispatchWindow:StudioWindow {
    readonly TextBox[] entry=new TextBox[8];
    readonly Label summary,wait;
    readonly CheckBox active;
    readonly Button save;
    bool filling;
    public DispatchWindow(){
      Setup("HLML   /   Response Control",720,684);
      TextAt(this,"Response Control",24,12,410,50,21,white,true);
      active=new CheckBox{Bounds=new Rectangle(553,22,141,34),Text="Enabled",ForeColor=aqua,Checked=Studio.LoadMode()[3]};
      Controls.Add(active);
      var counts=Box(26,79,668,133);
      TextAt(counts,"VEHICLE REQUESTS",18,6,290,32,9,aqua,true);
      summary=TextAt(counts,"",325,6,320,32,10,white,true);summary.TextAlign=ContentAlignment.MiddleRight;
      Field(counts,0,20,41,194,"Fire engines");
      Field(counts,1,237,41,194,"Ambulances");
      Field(counts,2,454,41,194,"Police vehicles");
      var roads=Box(26,222,668,128);
      TextAt(roads,"ARRIVAL ROUTES",18,6,290,32,9,aqua,true);
      Field(roads,5,20,38,194,"Rescue helicopters");
      Field(roads,6,237,38,194,"Road approaches (0–8)");
      Field(roads,7,454,38,194,"Gap per road (seconds)");
      var timing=Box(26,360,668,155);
      TextAt(timing,"DISPATCH TIMING",18,7,212,32,9,aqua,true);
      Field(timing,3,20,40,194,"Wait multiplier");
      Field(timing,4,237,40,194,"Initial wait limit (s)");
      ButtonAt(timing,"Immediate dispatch",454,74,194,35,delegate{entry[3].Text="0";entry[4].Text="0";entry[7].Text="0";});
      wait=TextAt(timing,"",19,118,630,33,10,muted,false);
      status=TextAt(this,"",26,518,666,74,10,muted,false);
      ButtonAt(this,"Restore defaults",26,611,174,44,delegate{LoadSettings(new Settings());});
      var cancel=ButtonAt(this,"Cancel",324,611,126,44,Close);CancelButton=cancel;
      save=ButtonAt(this,"Save and return",462,611,232,44,delegate{
        var v=ReadFields();Host.ValidateFleet(v);Directory.CreateDirectory("Mods");v.Save(Settings.FileName,true);
        var modes=Studio.LoadMode();Home.SaveMode(modes[0],modes[1],modes[2],Studio.Rate(),active.Checked,modes[4]);Close();
      });
      save.BackColor=aqua;save.ForeColor=bg;AcceptButton=save;
      try{LoadSettings(Settings.Read(Settings.FileName));}
      catch(Exception e){LoadSettings(new Settings());Status("Defaults shown. Saving will back up the old file. "+e.Message);}
    }
    void Field(Control p,int i,int x,int y,int w,string caption){
      TextAt(p,caption,x,y,w,28,10,muted,false);
      entry[i]=new TextBox{Bounds=new Rectangle(x,y+33,w,36),AccessibleName=caption,Font=new Font("Segoe UI",15),BorderStyle=BorderStyle.FixedSingle,ForeColor=white,BackColor=bg};
      entry[i].TextChanged+=delegate{if(!filling)UpdateSummary();};p.Controls.Add(entry[i]);
    }
    void LoadSettings(Settings v){
      filling=true;
      for(int i=0;i<8;i++)entry[i].Text=v.Value(i);
      filling=false;UpdateSummary();
    }
    Settings ReadFields(){
      var v=new Settings();
      for(int i=0;i<8;i++)v.Set(i,i<3?entry[i].Text:entry[i].Text.Replace(',','.'));
      return v;
    }
    void UpdateSummary(){
      try{
        var v=ReadFields();
        summary.Text=v.Total.ToString("N0")+" ground vehicles requested";
        wait.Text="A 60 s initial wait becomes "+v.Wait(60).ToString("G6",CultureInfo.InvariantCulture)+" s. Road spacing is added after this.";
        save.Enabled=true;status.ForeColor=muted;
        Status("Zero roads or helicopters keeps the game’s own choices. Each road has a separate queue. Routes and parking depend on the scene. Extreme counts can freeze the game.");
      }catch(FormatException e){
        summary.Text="";wait.Text="";save.Enabled=false;status.ForeColor=Color.FromArgb(255,165,124);Status(e.Message);
      }
    }
  }
}

