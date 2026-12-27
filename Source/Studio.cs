using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;

using System.Linq;
[assembly:AssemblyTitle("HLML Studio")]
[assembly:AssemblyProduct("Hard Landing Mod Loader")]
[assembly:AssemblyVersion("0.12.2.0")]

namespace HLML {
  internal static class Studio {
    public const string Current=@"Aircraft\Active.hlplane";
    public static bool[] LoadMode(){
      string t=File.Exists("Studio.ini")?File.ReadAllText("Studio.ini"):"Aircraft=0\nSpeed=0";
      var a=t.Replace("\r","").Split('\n');return new[]{a.Contains("Aircraft=1"),a.Contains("NpcAI=1")||(!a.Any(l=>l.StartsWith("NpcAI="))&&a.Contains("Response=1")),a.Contains("Speed=1"),a.Contains("Response=1"),a.Contains("Explosions=1")};
    }
    public static double Rate(){
      if(File.Exists("Studio.ini"))foreach(string s in File.ReadAllLines("Studio.ini"))
        if(s.StartsWith("Rate=",StringComparison.Ordinal))return Boost.Parse(s.Substring(5));
      return 100;
    }
    public static string ModeText(bool aircraft,bool npc,bool speed,double rate,bool response,bool explosions,Tuning config){
      return "Aircraft="+(aircraft?"1":"0")+"\r\nSpeed="+(speed?"1":"0")+"\r\nResponse="+(response?"1":"0")+"\r\nRate="+rate.ToString("R",CultureInfo.InvariantCulture)+"\r\nNpcAI="+(npc?"1":"0")+"\r\nExplosions="+(explosions?"1":"0")+"\r\n"+config.Text();
    }
    public static void Check(bool diagnostic,string path){
      Portable.CheckFiles();Portable.CheckGame(path);
      if(LoadMode()[2]||diagnostic)Rate();
      if(LoadMode()[3]||diagnostic)Host.ValidateFleet(Settings.Read(Settings.FileName));
      if(LoadMode()[0]||diagnostic){
        var model=Aircraft.Load(Current);
        if(LoadMode()[0]&&model.Slot>=22&&Portable.Hash(path)!=Host.Updated)
          throw new InvalidDataException("A319 and A350-900 require the 24-aircraft game build. Choose a different donor or disable Aircraft Studio.");
      }
    }
    [STAThread] public static int Main(string[] args){
      Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
      string op=args.Length==0?"":args[0];
      try{
        if(op=="--check"||op=="--play"){
          string path=op=="--check"&&args.Length==2?args[1]:Portable.Game;
          Check(op=="--check",path); return Host.Run(op=="--check",path);
        }
        if(op=="--export"){
          bool[] options=LoadMode();
          Portable.Export(Portable.Bundle,Aircraft.Load(Current),options,Rate());return 0;
        }
        if(op=="--preview"){
          using(var b=Renderer.Render(Aircraft.Load(Current),680,400,0))b.Save("Preview.png",System.Drawing.Imaging.ImageFormat.Png);return 0;
        }
        if(op!="")throw new ArgumentException("Unknown option.");
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Home());return 0;
      }catch(Exception e){
        if(op==""||op=="--play")MessageBox.Show(e.GetBaseException().Message,"HLML Studio");
        else File.AppendAllText("BuildCheck.log",e.ToString()+Environment.NewLine);
        return 1;
      }
    }
  }

  class StudioWindow:Form {
    protected static readonly Color bg=Color.FromArgb(13,22,32),panel=Color.FromArgb(24,38,53),soft=Color.FromArgb(40,58,77),
      white=Color.FromArgb(241,246,249),muted=Color.FromArgb(166,189,207),aqua=Color.FromArgb(93,220,204);
    protected void Status(string t){status.Text=t;}
    protected void Try(Action a){try{a();}catch(Exception e){Status(e.GetBaseException().Message);MessageBox.Show(this,e.GetBaseException().Message,"HLML Studio",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
    protected static Label TextAt(Control parent,string text,int x,int y,int w,int h,float size,Color c,bool bold){
      var l=new Label{Text=text,UseMnemonic=false,Bounds=new Rectangle(x,y,w,h),ForeColor=c,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),AutoEllipsis=true};parent.Controls.Add(l);return l;
    }
    protected Panel Box(int x,int y,int w,int h){var b=new Panel{Bounds=new Rectangle(x,y,w,h),BackColor=panel};Controls.Add(b);return b;}
    protected Button ButtonAt(Control p,string t,int x,int y,int w,int h,Action a){
      var b=new Button{Bounds=new Rectangle(x,y,w,h),Text=t,FlatStyle=FlatStyle.Flat,BackColor=soft,ForeColor=white,Font=new Font("Segoe UI",9,FontStyle.Bold),Cursor=Cursors.Hand};
      b.FlatAppearance.BorderSize=0;b.Click+=delegate{Try(a);};p.Controls.Add(b);return b;
    }
    protected Label status;
    protected void Setup(string title,int width,int height){
      Text=title;BackColor=bg;ForeColor=white;Font=new Font("Segoe UI",10);
      AutoScaleMode=AutoScaleMode.None;AutoScroll=true;MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedSingle;
      StartPosition=FormStartPosition.CenterScreen;
      var area=Screen.PrimaryScreen.WorkingArea;
      ClientSize=new Size(Math.Min(width+(area.Height<height+60?24:0),area.Width-32),Math.Min(height,area.Height-60));
    }
  }

  sealed class Manager:StudioWindow {
    Aircraft model; bool filling,dirty; int view;
    TextBox name;ComboBox donor,mode;NumericUpDown[] knobs=new NumericUpDown[8];
    PictureBox picture;Button accent,viewButton;Label details,tip;
    CheckBox fit,air;Timer previewTimer;
    public Manager(){
      Setup("HLML   /   Aircraft Studio",956,658);
      TextAt(this,"HLML",24,13,100,42,21,aqua,true);
      TextAt(this,"Aircraft Studio",128,16,219,38,17,white,true);
      ButtonAt(this,"Apply texture",385,18,176,34,delegate{
        ReadControls();if(model.Mode==2)throw new FormatException("Select Replace exterior or Attach to original first.");
        using(var d=new OpenFileDialog{Title="Choose a diffuse image for the imported mesh",Filter="Texture image|*.png;*.jpg;*.jpeg;*.bmp",RestoreDirectory=true}){
          if(d.ShowDialog()!=DialogResult.OK)return;
          model.Texture(d.FileName);dirty=true;RefreshImage();Status("Texture applied. Save and return to activate it. The image is included when sharing.");
        }
      });
      ButtonAt(this,"Reset texture",571,18,163,34,delegate{
        model.Texture(null);dirty=true;RefreshImage();Status("Original material colors and maps restored.");
      });
      ButtonAt(this,"Main menu",787,18,145,34,delegate{Close();});
      
      
      
      var left=Box(24,72,540,470);
      TextAt(left,"MODEL PREVIEW",16,11,190,30,9,aqua,true);
      viewButton=ButtonAt(left,"Angle  /  1 of 3",367,10,156,32,delegate{
        view=(view+1)%3;viewButton.Text=new[]{"Angle  /  1 of 3","Side  /  2 of 3","Top  /  3 of 3"}[view];RefreshImage();});
      picture=new PictureBox{Bounds=new Rectangle(14,52,512,291),SizeMode=PictureBoxSizeMode.Zoom,BackColor=bg};left.Controls.Add(picture);
      details=TextAt(left,"",16,349,510,28,10,white,true);
      tip=TextAt(left,"",16,376,510,53,9,muted,false);
      ButtonAt(left,"Restore Kestrel",14,427,149,32,delegate{if(Discard())LoadModel(Sample());});
      ButtonAt(left,"Open aircraft",172,427,166,32,delegate{OpenFile();});
      ButtonAt(left,"Save aircraft as…",348,427,178,32,delegate{SaveDesign();});
      var right=Box(580,72,352,470);
      TextAt(right,"AIRFRAME",16,10,130,26,9,aqua,true);
      accent=ButtonAt(right,"Accent",220,9,116,29,delegate{
        using(var d=new ColorDialog{Color=Aircraft.RGB(model.Accent),FullOpen=true}){
          if(d.ShowDialog()==DialogResult.OK){model.Accent=Aircraft.Pack(d.Color.R,d.Color.G,d.Color.B);Colorize();Change();}
        }});
      name=new TextBox{MaxLength=48,Bounds=new Rectangle(16,45,320,27),BackColor=bg,ForeColor=white,BorderStyle=BorderStyle.FixedSingle};
      right.Controls.Add(name);name.TextChanged+=delegate{Change();};
      TextAt(right,"Donor slot",16,81,99,27,10,muted,false);donor=Drop(right,81,Aircraft.Slots);
      TextAt(right,"Model mode",16,118,99,27,10,muted,false);mode=Drop(right,118,Aircraft.Modes);
      fit=Toggle(right,"Fit to donor length",16,150,310);
      var labels=new[]{"Scale %","Span %","Height %","Sweep %","Tip rise %","X / metres","Y / metres","Z / metres"};
      for(int i=0;i<8;i++){
        int x=16+i%2*164,y=190+i/2*58;
        TextAt(right,labels[i],x,y,149,21,9,muted,false);
        var b=new NumericUpDown{Bounds=new Rectangle(x,y+21,152,29),BackColor=bg,ForeColor=white,
          Minimum=i==0?10:i<3?50:-100,Maximum=i==0?300:i<3?175:100,DecimalPlaces=i>4?1:0,Increment=i>4?.1M:1};
        knobs[i]=b;right.Controls.Add(b);b.ValueChanged+=delegate{Change();};
      }
      ButtonAt(right,"Reset dimensions",16,427,320,32,delegate{
        filling=true;for(int i=0;i<8;i++)knobs[i].Value=i<3?100:0;filling=false;Change();
      });
      air=Toggle(this,"Custom aircraft",24,551,168);
      ButtonAt(this,"Cancel",566,551,145,39,delegate{Close();});
      var save=ButtonAt(this,"Save and return",722,551,210,39,delegate{Apply();Close();});save.BackColor=aqua;save.ForeColor=bg;
      status=TextAt(this,"",24,598,908,49,10,muted,false);
      previewTimer=new Timer{Interval=140};previewTimer.Tick+=delegate{previewTimer.Stop();Try(RefreshImage);};
      FormClosing+=delegate(object sender,FormClosingEventArgs e){if(dirty&&!Discard())e.Cancel=true;};
      FormClosed+=delegate{previewTimer.Dispose();if(picture.Image!=null)picture.Image.Dispose();};
      filling=true;
      var opts=Studio.LoadMode();air.Checked=opts[0];
      try{LoadModel(Aircraft.Load(Studio.Current));dirty=false;Status("In the plane menu, look for "+model.Name.Split(' ')[0]+" in the "+Aircraft.Slots[model.Slot]+" slot. Preview shows the OBJ only.");}
      catch(Exception e){LoadModel(Sample());Status("Could not read the active model. Kestrel restored in memory. "+e.Message);}
    }
    bool Discard(){return !dirty||MessageBox.Show("Discard unapplied changes?","HLML Studio",MessageBoxButtons.YesNo)==DialogResult.Yes;}
    CheckBox Toggle(Control p,string t,int x,int y,int w){
      var b=new CheckBox{Bounds=new Rectangle(x,y,w,35),Text=t,ForeColor=white};b.CheckedChanged+=delegate{Change();};p.Controls.Add(b);return b;
    }
    ComboBox Drop(Control p,int y,string[] values){
      var c=new ComboBox{Bounds=new Rectangle(119,y,217,27),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,ForeColor=white,BackColor=soft};
      c.Items.AddRange(values);p.Controls.Add(c);c.SelectedIndexChanged+=delegate{Change();};return c;
    }
    void Colorize(){accent.BackColor=Aircraft.RGB(model.Accent);accent.ForeColor=accent.BackColor.GetBrightness()>.53f?bg:white;}
    void Change(){if(filling||model==null)return;dirty=true;previewTimer.Stop();previewTimer.Start();}
    void ReadControls(){
      model.Name=name.Text.Trim();model.Slot=donor.SelectedIndex;model.Mode=mode.SelectedIndex;model.Fit=fit.Checked;
      int[] p=knobs.Select((b,i)=>(int)(b.Value*(i>4?10:1))).ToArray();
      model.Scale=p[0];model.Span=p[1];model.Height=p[2];model.Sweep=p[3];model.Rise=p[4];model.X=p[5];model.Y=p[6];model.Z=p[7];
    }
    void RefreshImage(){
      ReadControls();fit.Enabled=model.Mode!=2;
      details.Text=Aircraft.Slots[model.Slot]+"   /   "+Aircraft.Modes[model.Mode]+"   /   "+(model.Mode==2?"native":(model.Tri.Count/3).ToString("N0")+" triangles");
      tip.Text=model.Mode==0?"Replaces the exterior. Flight, collision, gear and crash physics come from the donor. Preview is centered on the imported mesh.":model.Mode==1?"Adds this mesh to the donor. Turn fit off for metre-sized parts. The original aircraft is visible only in game.":"Shapes the original exterior. Cabin and collision geometry stay in their original positions. Use small adjustments.";
      if(model.Mode!=2&&model.Fit&&model.Max.Z-model.Min.Z<.0001f){Status("Disable fit for flat attachments.");return;}
      if(model.Mode!=2 && model.TextureInfo!="")tip.Text=model.TextureInfo;
      var old=picture.Image;picture.Image=Renderer.Render(model,picture.Width,picture.Height,view);if(old!=null)old.Dispose();
    }
    void LoadModel(Aircraft a){
      filling=true;model=a;name.Text=a.Name;donor.SelectedIndex=a.Slot;mode.SelectedIndex=a.Mode;fit.Checked=a.Fit;
      int[] p={a.Scale,a.Span,a.Height,a.Sweep,a.Rise,a.X,a.Y,a.Z};
      for(int j=0;j<p.Length;j++)knobs[j].Value=p[j]/(j>4?10M:1M);
      Colorize();filling=false;dirty=true;RefreshImage();
    }
    static Aircraft Sample(){
      string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".hlplane");
      try{
        using(var st=Assembly.GetExecutingAssembly().GetManifestResourceStream("Kestrel"))
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))st.CopyTo(f);
        return Aircraft.Load(path);
      }finally{if(File.Exists(path))File.Delete(path);}
    }
    void OpenFile(){
      if(!Discard())return;
      using(var d=new OpenFileDialog{Filter="Aircraft or Wavefront OBJ|*.hlplane;*.obj",RestoreDirectory=true}){
        if(d.ShowDialog()!=DialogResult.OK)return;
        var a=Aircraft.Load(d.FileName);if(a.Max.Z-a.Min.Z<.0001f)a.Fit=false;
        LoadModel(a);air.Checked=true;Status("Loaded into the editor. Save changes to make this aircraft active.");
      }
    }
    void SaveDesign(){
      ReadControls();model.Validate();
      using(var d=new SaveFileDialog{FileName="MyAircraft.hlplane",Filter="HLML aircraft|*.hlplane",DefaultExt="hlplane",RestoreDirectory=true}){
        if(d.ShowDialog()!=DialogResult.OK)return;model.Save(d.FileName);Status("Aircraft file saved. Includes mesh data and active texture maps.");
      }
    }
    void Apply(){
      ReadControls();model.Validate();Directory.CreateDirectory("Aircraft");
      if(dirty||!File.Exists(Studio.Current)){
        if(File.Exists(Studio.Current)){Directory.CreateDirectory("Backups");File.Copy(Studio.Current,@"Backups\Airframe-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+".hlplane");}
        model.Save(Studio.Current);
      }
      var mode=Studio.LoadMode();Home.SaveMode(air.Checked,mode[1],mode[2],Studio.Rate(),mode[3],mode[4]);
      dirty=false;Status("Saved. "+(air.Checked?"Select "+model.Name.Split(' ')[0]+" in the "+Aircraft.Slots[model.Slot]+" slot.":"The original aircraft will be used."));
    }
  }
}
