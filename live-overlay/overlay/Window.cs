using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;
namespace Levi {

public partial class Desk {
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int n);
 [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr h,int n,int value);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out System.Drawing.Rectangle r);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder name,int max);
 IntPtr hwnd;
 HwndSource source;
 readonly bool[] registered=new bool[7];
 readonly string[] actions={"Mutatás / elrejtés","Kibontás / összecsukás","Üzenet","Következő","Előző","Rögzítés","Átkattintás"};
 int mode=-1;
 bool transparent,placing;
 double[,] dims={{248,50,206,46},{346,150,290,148},{424,372,318,280},{496,612,344,366}};
 public Desk(string folder,bool test){
   dir=folder;preview=test;settings=Path.Combine(dir,"preferences.json");
   try{opt=Json().Deserialize<Options>(File.ReadAllText(settings));}catch{opt=null;}
   if(opt==null||opt.keys==null||opt.keys.Length!=7||opt.names==null||opt.boxes==null||opt.muted==null){
     opt=new Options();
     if(File.Exists(Path.Combine(dir,"compact.txt")))opt.mode=1;
     try{
       var parts=File.ReadAllText(Path.Combine(dir,"size.txt")).Split(';').Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
       var xy=File.ReadAllText(Path.Combine(dir,"position.txt")).Split(';').Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
       double w=Math.Max(340,parts[0]),h=Math.Max(300,parts[1]+116);
       opt.boxes[opt.mode.ToString()]=new Box{x=xy[0]-w,y=xy[1]-h,w=w,h=h};
       opt.font=(int)Math.Round(13*parts[2]);
     }catch{}
   }
   if(opt.hide==null)opt.hide=new List<string>();
   opt.font=Math.Max(11,Math.Min(16,opt.font));opt.opacity=Math.Min(1,Math.Max(.45,opt.opacity));
   opt.history=Math.Min(160,Math.Max(10,opt.history));
   Title="Claude · Munkamenetek";WindowStartupLocation=WindowStartupLocation.Manual;
   WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
   ResizeMode=ResizeMode.NoResize;ShowInTaskbar=!opt.pin;ShowActivated=false;UseLayoutRounding=true;
   FontFamily=new FontFamily("Segoe UI");TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
   Topmost=opt.pin;Opacity=opt.opacity;
   timer.Interval=TimeSpan.FromMilliseconds(350);timer.Tick+=delegate{Tick();};
   saveTimer.Interval=TimeSpan.FromMilliseconds(450);saveTimer.Tick+=delegate{Persist();};
   Build();
   Mode(opt.start>=0?opt.start:opt.mode,false);
   SourceInitialized+=delegate{
     hwnd=new WindowInteropHelper(this).Handle;source=HwndSource.FromHwnd(hwnd);source.AddHook(Hook);Keys();
     if(!preview){Watch();Scan();timer.Start();}
   };
   Activated+=delegate{OpacityNow();};Deactivated+=delegate{OpacityNow();};
   MouseEnter+=delegate{OpacityNow();};MouseLeave+=delegate{OpacityNow();};
   PreviewMouseDown+=delegate{Touch();};PreviewKeyDown+=delegate{Touch();};
   PreviewMouseWheel+=(o,e)=>{Touch();if(Keyboard.Modifiers==ModifierKeys.Control){SetFont(opt.font+Math.Sign(e.Delta));e.Handled=true;}};
   SizeChanged+=delegate{Responsive();};
   Closing+=(o,e)=>{if(!preview&&HasDraft()&&!Confirm("Piszkozat vagy függő üzenet van. Bezárod az ablakot?\nA piszkozat elvész, a már elküldött kérés nem vonható vissza."))e.Cancel=true;};
   Closed+=delegate{
     closed=true;timer.Stop();if(watcher!=null)watcher.Dispose();
     if(tray!=null)tray.Dispose();
     if(source!=null)source.RemoveHook(Hook);
     for(int i=0;i<7;i++)if(registered[i])UnregisterHotKey(hwnd,i+41);
     Persist();
   };
 }
 void Touch(){lastAction=DateTime.UtcNow;automatic=-1;}
 void OpacityNow(){Opacity=opt.opacity*(transparent?.58:opt.fade&&!IsActive&&!IsMouseOver?.72:1);}
 void Keys(){
   if(preview)return;
   if(transparent)Through();
   for(int i=0;i<7;i++)if(registered[i])UnregisterHotKey(hwnd,i+41);
   // Shift too: Ctrl+Alt alone is AltGr, which types characters on a Hungarian keyboard.
   for(int i=0;i<7;i++){
     Key k;registered[i]=Enum.TryParse<Key>(opt.keys[i],out k)&&k!=Key.None&&RegisterHotKey(hwnd,41+i,0x4007,(uint)KeyInterop.VirtualKeyFromKey(k));
   }
 }
 void Through(){
   if(!registered[6]){Hint("Az átkattintáshoz szabad gyorsbillentyű kell.");return;}
   int z=GetWindowLong(hwnd,-20);
   SetWindowLong(hwnd,-20,transparent?z&~32:z|32);
   transparent=(GetWindowLong(hwnd,-20)&32)!=0;
   OpacityNow();Hint(transparent?"Átkattintás · vissza: Ctrl+Alt+Shift+"+KeyName(opt.keys[6]):"Interaktív mód");
 }
 IntPtr Hook(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool used){
   if(msg==0x7e||msg==0x2e0)Dispatcher.BeginInvoke(new Action(delegate{Fit(false);}));
   if(msg==0x312){
     used=true;int i=wp.ToInt32()-41;Touch();
     if(i==6)Through();
     else if(i==0&&IsVisible)Hide();
     else{
       Raise();
       if(i==1)Mode(mode>1?0:2,true);
       if(i==2){if(transparent)Through();OpenChat();}
       if(i==3||i==4)Next(i==3?1:-1);
       if(i==5)Pin();
     }
   }
   return IntPtr.Zero;
 }
 bool Full(){
   IntPtr h=GetForegroundWindow();System.Drawing.Rectangle r;
   if(h==hwnd||!GetWindowRect(h,out r))return false;
   var name=new StringBuilder(64);GetClassName(h,name,64);
   if(name.ToString()=="Progman"||name.ToString()=="WorkerW")return false; // the desktop itself
   var b=Forms.Screen.FromHandle(h).Bounds;
   return r.X==b.Left&&r.Y==b.Top&&r.Width==b.Right&&r.Height==b.Bottom;
 }
 // Brings an unpinned window out from behind the others, without taking the keyboard.
 void Raise(){Show();Topmost=true;Topmost=opt.pin;}
 void Pin(){Topmost=opt.pin=!opt.pin;ShowInTaskbar=!opt.pin; // unpinned it can be covered, so it must be findable
   pin.Foreground=Ink(opt.pin?accent:muted);pin.ToolTip=opt.pin?"Rögzítés feloldása":"Mindig felül";Save();}
 void Next(int n){
   var a=Ordered().ToList();if(a.Count==0)return;
   SelectSession(a[(a.IndexOf(current)+n+a.Count)%a.Count]);
 }
 void Mode(int m,bool user){
   m=Math.Max(0,Math.Min(3,m));if(user){Touch();opt.mode=m;}
   if(mode>=0)Remember();
   placing=true;
   bool first=mode<0;
   var area=first?SystemParameters.WorkArea:Area(Forms.Screen.FromHandle(hwnd));
   // The corner nearest the screen's edge stays put, so changing views never moves the overlay elsewhere.
   bool east=first||Left+Width/2>area.Left+area.Width/2,south=first||Top+Height/2>area.Top+area.Height/2;
   double right=first?area.Right-16:Left+Width,bottom=first?area.Bottom-16:Top+Height,left=Left,upper=Top;
   mode=m;Box b;opt.boxes.TryGetValue(m.ToString(),out b);
   MinWidth=dims[m,2];MinHeight=dims[m,3];MaxWidth=2000;MaxHeight=1800;
   Width=b==null?dims[m,0]:Math.Max(MinWidth,Math.Min(MaxWidth,b.w));
   Height=b==null?dims[m,1]:Math.Max(MinHeight,Math.Min(MaxHeight,b.h));
   Left=first&&b!=null?b.x:east?right-Width:left;Top=first&&b!=null?b.y:south?bottom-Height:upper;
   placing=false;Fit(false);
   page="";if(mode<2)writing=false;else if(mode==3)writing=true;
   detail.Visibility=m>=2?Visibility.Visible:Visibility.Collapsed;
   mini.Visibility=m==1?Visibility.Visible:Visibility.Collapsed;
   pill.Visibility=m==0?Visibility.Visible:Visibility.Collapsed;
   main.Visibility=m==0?Visibility.Collapsed:Visibility.Visible;
   for(int i=0;i<4;i++)modeButtons[i].Foreground=Ink(i==m?accent:muted);
   Responsive();Refresh();Animate(shell);Save();
 }
 void Remember(){
   if(!placing&&mode>=0)opt.boxes[mode.ToString()]=new Box{x=Left,y=Top,w=Width,h=Height};
 }
 Rect Area(Forms.Screen screen){
   var m=source==null?Matrix.Identity:source.CompositionTarget.TransformFromDevice;
   if(source==null)return SystemParameters.WorkArea;
   var r=screen.WorkingArea;
   return new Rect(m.Transform(new Point(r.Left,r.Top)),m.Transform(new Point(r.Right,r.Bottom)));
 }
 void Fit(bool snap){
   if(placing)return;
   var a=source==null?SystemParameters.WorkArea:Area(Forms.Screen.FromHandle(hwnd));
   if(source==null&&Left>=SystemParameters.VirtualScreenLeft&&Left+Width<=SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth&&
     Top>=SystemParameters.VirtualScreenTop&&Top+Height<=SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight)return;
   MaxWidth=Math.Max(MinWidth,a.Width);MaxHeight=Math.Max(MinHeight,a.Height);
   double x=Left,y=Top;
   if(snap&&opt.snap){
     if(Math.Abs(x-a.Left)<15)x=a.Left;if(Math.Abs(x+Width-a.Right)<15)x=a.Right-Width;
     if(Math.Abs(y-a.Top)<15)y=a.Top;if(Math.Abs(y+Height-a.Bottom)<15)y=a.Bottom-Height;
   }
   if(opt.dock==1)x=a.Left;if(opt.dock==2)x=a.Right-Width;
   Left=Math.Max(a.Left,Math.Min(x,a.Right-Width));Top=Math.Max(a.Top,Math.Min(y,a.Bottom-Height));
   Remember();Save();
 }
 void ResetBox(){
   Width=dims[mode,0];Height=dims[mode,1];Fit(false);
 }
 void MoveBar(FrameworkElement bar,bool small){
   bar.MouseLeftButtonDown+=(o,e)=>{
     if(e.Handled)return;
     var el=e.OriginalSource as DependencyObject;
     while(el!=null&&el!=bar){if(el is Button)return;el=VisualTreeHelper.GetParent(el);}
     e.Handled=true;if(e.ClickCount==2){ResetBox();return;}
     double x=Left,y=Top;
     DragMove();
     if(small&&Math.Abs(x-Left)+Math.Abs(y-Top)<3){Mode(2,true);return;}
     opt.dock=0;Fit(true);
   };
 }
 void Edges(Grid grid){
   for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++){
     if(x==0&&y==0)continue;
     int dx=x,dy=y;
     var t=new Thumb{HorizontalAlignment=x<0?HorizontalAlignment.Left:x>0?HorizontalAlignment.Right:HorizontalAlignment.Stretch,
       VerticalAlignment=y<0?VerticalAlignment.Top:y>0?VerticalAlignment.Bottom:VerticalAlignment.Stretch,
       Opacity=0,Cursor=x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW};
     if(x!=0)t.Width=y==0?5:10;if(y!=0)t.Height=x==0?5:10;
     Panel.SetZIndex(t,x*y==0?5:6);
     Point start=new Point();double w=0,h=0,l=0,top=0;
     t.DragStarted+=delegate{start=PointToScreen(Mouse.GetPosition(this));w=Width;h=Height;l=Left;top=Top;};
     t.DragDelta+=delegate{
       var v=source.CompositionTarget.TransformFromDevice.Transform(PointToScreen(Mouse.GetPosition(this))-start);
       Width=Math.Min(MaxWidth,Math.Max(MinWidth,w+dx*v.X));Height=Math.Min(MaxHeight,Math.Max(MinHeight,h+dy*v.Y));
       if(dx<0)Left=l+w-Width;if(dy<0)Top=top+h-Height;
     };
     t.DragCompleted+=delegate{Fit(true);};grid.Children.Add(t);
   }
 }
}

}
