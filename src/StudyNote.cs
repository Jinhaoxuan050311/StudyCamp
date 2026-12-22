using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Timer=System.Windows.Forms.Timer;

// One desktop window. The dashboard is created on demand and exits with the note.
internal sealed partial class StudyNote : Form {
 readonly Store store;
 LocalDashboard dashboard;
 readonly string positionFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StudyCampOpen","position.txt");
 readonly Timer refresh=new Timer { Interval=2000 };
 State data;
 NotifyIcon tray;
 int page;
 int Pages { get { return (data.courses.Length+2)/3; } }
 int Rows { get { return Math.Min(3,data.courses.Length-page*3); } }
 int H { get { return StartY+Rows*Step+13; } }
 Course Row(int i){return data.courses[page*3+i];}
 bool readError;
 float scale=1;
 IntPtr parentView;
 Point dragOrigin,startPoint;
 bool moving,dragged;
 const int W=318,StartY=46,Step=59,PanelH=136;
 int selected=-1,hover=-1,pressed=-1;
 int reveal,fromHeight,toHeight;
 Point anchor;
 readonly Timer tween=new Timer{Interval=15};
 readonly Stopwatch clock=new Stopwatch();
 int NoteHeight{get{return H+reveal;}}
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")]static extern IntPtr FindWindowEx(IntPtr h,IntPtr after,string klass,string caption);
 [DllImport("user32.dll")]static extern IntPtr SetParent(IntPtr win,IntPtr parent);
 [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr win);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr win,int index);
 [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr win,int index,int value);
 [DllImport("user32.dll")]static extern bool ScreenToClient(IntPtr win,ref Point point);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr win,IntPtr insert,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr win);
 [DllImport("user32.dll")]static extern bool IsWindow(IntPtr win);
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr hIcon);
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {get{var cp=base.CreateParams;cp.ExStyle|=0x80;return cp;}}

 [STAThread] static int Main(){
   SetProcessDPIAware();
   Application.EnableVisualStyles();
   Application.SetCompatibleTextRenderingDefault(false);
   try{
     bool first;
     using(var singleton=new Mutex(true,@"Local\StudyCampOpen.UI.1",out first))
     using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\StudyCampOpen.Show.1")){
       if(!first){show.Set();return 0;}
       bool welcome=!File.Exists(AppData.FileName);
       using(var form=new StudyNote(new Store(AppData.FileName),false)){
         var listener=ThreadPool.RegisterWaitForSingleObject(show,delegate(object sender,bool timed){
           try{if(form.IsHandleCreated)form.BeginInvoke((Action)form.OpenDashboard);}
           catch(InvalidOperationException){/* window closed */}
         },null,-1,false);
         if(welcome)form.Shown+=delegate{form.OpenDashboard();};
         try{Application.Run(form);}finally{listener.Unregister(null);}
       }
     }
     return 0;
   }catch(Exception ex){
     MessageBox.Show("无法启动学习营地。\n"+ex.Message+"\n请检查数据文件和备份。","StudyCamp");
     return 1;
   }
 }

 void OpenDashboard(){
   try{
     if(dashboard==null)dashboard=new LocalDashboard(store);
     Process.Start(new ProcessStartInfo(dashboard.Url){UseShellExecute=true});
   }catch(Exception e){
     MessageBox.Show("无法打开本机面板，请检查默认浏览器。\n"+e.Message,"StudyCamp");
   }
 }

 void NextPage(){
   if(Pages<2)return;
   page=(page+1)%Pages;
   ResetPanel();
 }

 void ResetPanel(){
   tween.Stop();selected=hover=pressed=-1;
   reveal=-1;toHeight=0;
   ResizePanel(0);
 }

 void Reload(){
   if(moving)return;
   try{
     var incoming=store.Read();
     var previous=selected<0?null:Row(selected).id;
     int count=data.courses.Length;
     data=incoming;
     page=Math.Min(page,Pages-1);
     if(count!=incoming.courses.Length||selected>=Rows||(selected>=0&&Row(selected).id!=previous))
        ResetPanel();
     readError=false;
   }catch(Exception){
     // A damaged or temporarily unavailable file must never replace the last good state.
     readError=true;
   }
   Invalidate();
 }

 internal StudyNote(Store source,bool preview){
   store=source;data=store.Read();
  Text="StudyCamp · 学习营地";FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Hex("#FFF8D8");Icon=IconStar();
  using(var screen=Graphics.FromHwnd(IntPtr.Zero))scale=Math.Max(1f,screen.DpiX/96f);
  ClientSize=new Size(Px(W),Px(H));
  CutCorner();tween.Tick+=Animate;
   Rectangle work=Screen.PrimaryScreen.WorkingArea;
   Point p=new Point(work.Right-Width-30,work.Top+54);
   if(!preview&&File.Exists(positionFile))try{
     var a=File.ReadAllText(positionFile).Split(',');
     p=new Point(int.Parse(a[0]),int.Parse(a[1]));
   }catch(Exception){/* use the default position */}
   Location=Clamp(p);anchor=Location;
   if(preview)return;
   var menu=new ContextMenuStrip();
   menu.Items.Add("打开学习看板",null,delegate{OpenDashboard();});
   menu.Items.Add("下一页",null,delegate{NextPage();});
   menu.Items.Add("重新读取进度",null,delegate{Reload();});
   menu.Items.Add("打开数据目录",null,delegate{
      try{Process.Start(new ProcessStartInfo(AppData.Folder){UseShellExecute=true});}
      catch(Exception e){MessageBox.Show(e.Message,"StudyCamp");}
   });
   menu.Items.Add("移回右上角",null,delegate{Locate();});
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("退出便签",null,delegate{Close();});
   ContextMenuStrip=menu;
   tray=new NotifyIcon{Icon=Icon,Text="StudyCamp · 双击打开看板",ContextMenuStrip=menu,Visible=true};
   tray.DoubleClick+=delegate{OpenDashboard();};
   refresh.Tick+=delegate{Reload();};
   Shown+=delegate{DockOnDesktop();refresh.Start();};
 }

 protected override void OnFormClosing(FormClosingEventArgs e){
   refresh.Stop();tween.Stop();
   if(tray!=null){tray.Visible=false;tray.Dispose();}
   if(dashboard!=null)dashboard.Dispose();
   if(parentView!=IntPtr.Zero){SetParent(Handle,IntPtr.Zero);parentView=IntPtr.Zero;}
   base.OnFormClosing(e);
 }

 // Explorer owns the desktop. A normal, non-topmost window remains the fallback.
 Point Clamp(Point p){
   var w=Screen.FromPoint(p).WorkingArea;
   return new Point(Math.Max(w.Left,Math.Min(w.Right-Width,p.X)),Math.Max(w.Top,Math.Min(w.Bottom-Height,p.Y)));
 }
 void DockOnDesktop(){
   Point p=Location;IntPtr host=IntPtr.Zero;
   foreach(string name in new[]{"Progman","WorkerW"}){
    IntPtr shell=IntPtr.Zero;
    while((shell=FindWindowEx(IntPtr.Zero,shell,name,null))!=IntPtr.Zero){
     host=FindWindowEx(shell,IntPtr.Zero,"SHELLDLL_DefView",null);
     if(host!=IntPtr.Zero&&IsWindowVisible(host))break;
     host=IntPtr.Zero;
    }
    if(host!=IntPtr.Zero)break;
   }
   if(host!=IntPtr.Zero){
    int style=GetWindowLong(Handle,-16);
    SetWindowLong(Handle,-16,(style&0x7FFFFFFF)|0x40000000);
    SetParent(Handle,host);
    if(GetParent(Handle)==host)parentView=host;else SetWindowLong(Handle,-16,style);
   }
   Place(p,false);anchor=PointToScreen(Point.Empty);
 }
 void Place(Point p,bool persist){
   p=Clamp(p);
   if(persist)anchor=p;
   if(persist)try{Directory.CreateDirectory(Path.GetDirectoryName(positionFile));File.WriteAllText(positionFile,p.X+","+p.Y);}catch{}
   if(parentView!=IntPtr.Zero)ScreenToClient(parentView,ref p);
   SetWindowPos(Handle,parentView==IntPtr.Zero?new IntPtr(1):IntPtr.Zero,p.X,p.Y,Width,Height,0x50);
 }
 void Locate(){
   var r=Screen.PrimaryScreen.WorkingArea;
   FinishTransition();Place(new Point(r.Right-Width-30,r.Top+54),true);

 }
 int Px(int v){return (int)Math.Round(v*scale);}
 void CutCorner(){
  using(var shape=new GraphicsPath()){
   int w=ClientSize.Width,h=ClientSize.Height,q=Px(19);
   shape.AddPolygon(new[]{new Point(0,0),new Point(w,0),new Point(w,h-q),new Point(w-q,h),new Point(0,h)});
   Region=new Region(shape);
  }
 }
 void ResizePanel(int size){
   if(reveal==size){Invalidate();return;}
   reveal=size;
   int w=Px(W),h=Px(NoteHeight);
   Rectangle area=Screen.FromPoint(anchor).WorkingArea;
   Point pos=new Point(Math.Max(area.Left,Math.Min(anchor.X,area.Right-w)),Math.Max(area.Top,Math.Min(anchor.Y,area.Bottom-h)));
   if(parentView!=IntPtr.Zero)ScreenToClient(parentView,ref pos);
   SetWindowPos(Handle,IntPtr.Zero,pos.X,pos.Y,w,h,0x0014);
   CutCorner();Invalidate();
 }
 void FinishTransition(){
   tween.Stop();clock.Stop();ResizePanel(toHeight);
   if(toHeight==0)selected=-1;
   Invalidate();
 }
 void Animate(object s,EventArgs e){
   double t=clock.Elapsed.TotalMilliseconds/(toHeight==0?120:175);
   if(t>=1){FinishTransition();return;}
   ResizePanel((int)Math.Round(toHeight+(fromHeight-toHeight)*Math.Pow(1-t,3)));
 }
 void Toggle(int index){
   if(index<0||index>=Rows)return;
   if(selected<0)anchor=PointToScreen(Point.Empty);
   int target=(index==selected&&toHeight>0)?0:PanelH;
   tween.Stop();selected=index;fromHeight=reveal;toHeight=target;
   hover=-1;clock.Restart();
   if(fromHeight==toHeight||!SystemInformation.IsMenuAnimationEnabled)FinishTransition();else tween.Start();
   Invalidate();
 }
 int Hit(Point p){
   if(p.X<Px(8)||p.X>=Px(W-8))return -1;
   for(int i=0;i<Rows;i++)if(p.Y>=Px(RowY(i))&&p.Y<Px(RowY(i)+Step-3))return i;
   return -1;
 }
 bool IsDashboard(Point p){return p.Y>=0&&p.Y<Px(42)&&p.X>=Px(220)&&p.X<Width;}
 bool IsPage(Point p){return Pages>1&&p.Y>=0&&p.Y<Px(42)&&p.X>=Px(124)&&p.X<Px(220);}
 void Highlight(Point p){
   int at=Hit(p);if(hover!=at){hover=at;Invalidate();}
   Cursor=at>=0||IsDashboard(p)||IsPage(p)?Cursors.Hand:Cursors.Default;
 }
 protected override void OnMouseLeave(EventArgs e){
  base.OnMouseLeave(e);hover=-1;Cursor=Cursors.Default;Invalidate();
 }
 protected override void OnMouseDown(MouseEventArgs e){
  base.OnMouseDown(e);
  if(e.Button!=MouseButtons.Left)return;
  pressed=IsDashboard(e.Location)?-2:IsPage(e.Location)?-3:Hit(e.Location);
  moving=true;dragged=false;startPoint=PointToScreen(Point.Empty);dragOrigin=Cursor.Position;Capture=true;
 }
 protected override void OnMouseMove(MouseEventArgs e){
  base.OnMouseMove(e);
  if(!moving){Highlight(e.Location);return;}
  int dx=Cursor.Position.X-dragOrigin.X,dy=Cursor.Position.Y-dragOrigin.Y;
  if(!dragged&&Math.Abs(dx)+Math.Abs(dy)>Px(4)){
   dragged=true;FinishTransition();hover=-1;Cursor=Cursors.SizeAll;
  }
  if(dragged)Place(new Point(startPoint.X+dx,startPoint.Y+dy),false);
 }
 protected override void OnMouseCaptureChanged(EventArgs e){
  base.OnMouseCaptureChanged(e);
  if(moving&&!Capture){moving=false;pressed=-1;dragged=false;}
 }
 protected override void OnMouseUp(MouseEventArgs e){
  base.OnMouseUp(e);if(!moving||e.Button!=MouseButtons.Left)return;
  int down=pressed;pressed=-1;moving=false;Capture=false;
  if(dragged)Place(PointToScreen(Point.Empty),true);
  else if(down==-2&&IsDashboard(e.Location))OpenDashboard();
  else if(down==-3&&IsPage(e.Location))NextPage();
  else if(down>=0&&Hit(e.Location)==down)Toggle(down);
  Highlight(e.Location);
 }
}
