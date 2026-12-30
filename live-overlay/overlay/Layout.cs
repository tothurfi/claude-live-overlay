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
 const string white="#F2F2F5",muted="#AEAEB9",line="#39393F",surface="#25252B",green="#79D3A3",red="#FF8989",amber="#F0C273";
 string accent="#F4A785",page="",filter="";
 bool writing,changing;
 Grid shell=new Grid(),content=new Grid(),body=new Grid();
 DockPanel main=new DockPanel(),detail=new DockPanel(),pill=new DockPanel(),header,statsBar,feed;
 StackPanel mini=new StackPanel(),timeline=new StackPanel(),top=new StackPanel(),compose=new StackPanel();
 Border frame,editor;
 Button[] modeButtons=new Button[4];
 Button pin,gear,bell,project,send,jump,sessionBtn,chat,more;
 TextBlock miniTitle,miniActivity,miniTime,miniStatus,pillTitle,pillState,clock,status,recipient,feedback,brand;
 TextBox input;
 ScrollViewer scroll,other;
 DispatcherTimer hintTimer=new DispatcherTimer();
 Border toast;
 static Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
 static Brush Ink(string c){
   Brush b;if(!brushes.TryGetValue(c,out b)){b=(Brush)new BrushConverter().ConvertFromString(c);b.Freeze();brushes.Add(c,b);}return b;
 }
 static void Put(DockPanel p,UIElement e,Dock d=Dock.Top){DockPanel.SetDock(e,d);p.Children.Add(e);}
 static T Margin<T>(T e,double l,double t,double r,double b) where T:FrameworkElement {e.Margin=new Thickness(l,t,r,b);return e;}
 static TextBlock Text(string value,string color=white,double size=0,bool strong=false,bool wrap=false){
   var t=new TextBlock{Text=value,Foreground=Ink(color),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
    TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap};
   if(size>0)t.FontSize=size;if(strong)t.FontWeight=FontWeights.SemiBold;
   if(!wrap&&value!=null&&value.Length>14)t.ToolTip=value;
   return t;
 }
 static Button Btn(string caption,string tip,Action act,bool icon=false){
   var b=new Button{Content=caption,Foreground=Ink(white),ToolTip=tip,FontSize=12};
   if(icon){b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.Width=28;b.FontSize=13;}
   System.Windows.Automation.AutomationProperties.SetName(b,tip);
   b.Click+=delegate{act();};return b;
 }
 static Button Icon(string code,string tip,Action act){return Btn(code,tip,act,true);}
 static Border Rule(){return new Border{Background=Ink(line),Height=1};}
 static ScrollViewer View(UIElement e){return new ScrollViewer{Content=e,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,PanningMode=PanningMode.VerticalOnly};}
 static TextBox Field(string text){
   return new TextBox{Text=text,Background=Ink(surface),Foreground=Ink(white),BorderBrush=Ink("#4A4A53"),BorderThickness=new Thickness(1),Padding=new Thickness(6,4,6,4),CaretBrush=Ink(white),VerticalContentAlignment=VerticalAlignment.Center};
 }
 static void ShowEl(UIElement e,bool on){e.Visibility=on?Visibility.Visible:Visibility.Collapsed;}
 UIElement Logo(){
   var g=new Grid{Width=22,Height=22,Margin=new Thickness(0,0,7,0)};
   for(int i=0;i<12;i++){
     var p=new System.Windows.Shapes.Path{Data=Geometry.Parse("M10,11 L9.5,1.3 L11.7,0.5 L12,11 Z"),Fill=Ink(accent),RenderTransform=new RotateTransform(i*30+9,11,11)};
     g.Children.Add(p);
   }
   return g;
 }
 void Animate(UIElement e){if(!opt.noMotion)e.BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,TimeSpan.FromMilliseconds(155)){FillBehavior=FillBehavior.Stop});}
 string ColorOf(string state){
   switch(state){case "Hiba":return red;case "Kész":return green;case "Gondolkodik":return "#C4A5F1";
   case "Válaszra vár":case "Engedélyre vár":return amber;case "Dolgozik":case "Eszközt futtat":return accent;default:return muted;}
 }
 string IconOf(string state){return state=="Kész"?"✓ ":Important(state)?"!  ":state=="Gondolkodik"?"◌ ":"● ";}
 void Build(){
   accent=new[]{"#F4A785","#C1ADF2","#83D5C2"}[Math.Min(2,Math.Max(0,opt.accent))];
   FontSize=opt.font;
   Content=shell;frame=new Border{Background=Ink(opt.theme==1?"#101013":"#18181C"),BorderBrush=Ink("#414148"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(13),Child=content};
   shell.Children.Add(frame);Edges(shell);
   content.Children.Add(main);content.Children.Add(pill);
   pill.Background=Brushes.Transparent;pill.Margin=new Thickness(11,3,11,3);pill.Cursor=Cursors.Hand;MoveBar(pill,true);
   Put(pill,Logo(),Dock.Left);Put(pill,pillState=Text("",accent,12,true),Dock.Right);Put(pill,pillTitle=Text("",white,13,true));
   header=Margin(new DockPanel{Height=34,Background=Brushes.Transparent},11,4,6,3);MoveBar(header,false);
   Put(main,header);Put(header,Logo(),Dock.Left);
   Put(header,brand=Text("Claude",white,15,true),Dock.Left);
   Put(header,Icon("\uE711","Bezárás · a munkamenet tovább fut",Close),Dock.Right);
   Put(header,gear=Icon("\uE713","Beállítások",()=>Page("Beállítások")),Dock.Right);
   Put(header,pin=Icon("\uE718",opt.pin?"Rögzítés feloldása":"Mindig felül",Pin),Dock.Right);pin.Foreground=Ink(opt.pin?accent:muted);
   Put(header,bell=Icon("\uEA8F","Értesítések",()=>Page("Értesítések")),Dock.Right);
   string[] codes={"\uE921","\uE8C4","\uE740","\uE8A9"},names={"Mini","Kompakt","Részletes","Vezérlőközpont"};
   for(int i=3;i>=0;i--){int n=i;Put(header,modeButtons[i]=Icon(codes[i],names[i],()=>Mode(n,true)),Dock.Right);}
   Put(header,new Border());Put(main,Rule());
   Grid centre=new Grid();Put(main,centre);centre.Children.Add(mini);centre.Children.Add(detail);
   mini.Margin=new Thickness(13,5,13,3);
   var m=new DockPanel();mini.Children.Add(m);
   Put(m,miniStatus=Text("",accent,12,true),Dock.Right);Put(m,miniTitle=Text("",white,14,true));
   miniTitle.Cursor=Cursors.Hand;miniTitle.MouseLeftButtonUp+=delegate{Next(1);};
   mini.Children.Add(Margin(miniActivity=Text("",white,13),0,4,0,1));
   var foot=new DockPanel();mini.Children.Add(foot);
   Put(foot,Icon("\uE8BD","Üzenet",OpenChat),Dock.Right);Put(foot,Icon("\uE8AB","Következő munkamenet",()=>Next(1)),Dock.Right);
   Put(foot,miniTime=Text("",muted,12,false,true));
   var strip=Margin(new DockPanel(),8,5,9,4);Put(detail,strip);
   Put(strip,sessionBtn=Icon("\uE8AB","Munkamenetek",()=>Page("Munkamenetek")),Dock.Left);
   Put(strip,more=Icon("\uE712","Műveletek",()=>Page("Műveletek")),Dock.Right);
   Put(strip,Margin(status=Text("",accent,12,true),3,0,4,0),Dock.Right);
   project=Btn("","Munkamenet kiválasztása",()=>Page("Munkamenetek"));
   project.HorizontalContentAlignment=HorizontalAlignment.Stretch;Put(strip,project);
   Put(detail,compose,Dock.Bottom);compose.Margin=new Thickness(11,0,11,9);
   compose.Children.Add(Margin(recipient=Text("",muted,11,true),2,0,2,4));
   var composeLine=new DockPanel();editor=new Border{CornerRadius=new CornerRadius(8),Background=Ink(surface),BorderBrush=Ink(line),BorderThickness=new Thickness(1),Padding=new Thickness(2),Child=composeLine};
   compose.Children.Add(editor);
   send=Icon("\uE724","Üzenet küldése",()=>Send(false));send.Background=Ink(accent);send.Foreground=Ink("#211A17");send.VerticalAlignment=VerticalAlignment.Bottom;
   Put(composeLine,Margin(send,3,2,2,2),Dock.Right);
   input=Field("");input.BorderThickness=new Thickness(0);input.MinHeight=31;input.TextWrapping=TextWrapping.Wrap;input.AcceptsReturn=true;input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
   input.TextChanged+=delegate{if(!changing&&current!=null){current.draft=input.Text;if(current.pending==null)current.feedback="";UpdateComposer();}};
   input.GotKeyboardFocus+=delegate{editor.BorderBrush=Ink(accent);};input.LostKeyboardFocus+=delegate{editor.BorderBrush=Ink(line);};
   input.PreviewKeyDown+=(o,e)=>{
    if(e.Key==Key.Escape){writing=false;UpdateComposer();e.Handled=true;}
    if(e.Key==Key.Return&&Keyboard.Modifiers==(opt.ctrl?ModifierKeys.Control:ModifierKeys.None)){e.Handled=true;Send(false);}
   };
   Put(composeLine,input);
   compose.Children.Add(feedback=Text("",muted,11));feedback.Cursor=Cursors.Hand;
   feedback.MouseLeftButtonUp+=delegate{if(current!=null&&current.sent!=null)Copy(current.sent);};
   statsBar=Margin(new DockPanel(),13,3,8,4);Put(detail,statsBar,Dock.Bottom);
   Put(statsBar,chat=Icon("\uE8BD","Üzenet írása / elrejtése",()=>{if(writing){writing=false;UpdateComposer();}else OpenChat();}),Dock.Right);
   Put(statsBar,Icon("\uE9D2","Statisztika",()=>Page("Statisztika")),Dock.Right);
   Put(statsBar,clock=Text("",muted,12,false,true));Put(detail,Rule(),Dock.Bottom);
   Put(detail,body);feed=new DockPanel();body.Children.Add(feed);
   Put(feed,top);
   scroll=View(timeline);Put(feed,scroll);
   jump=Btn("↓   Legfrissebb","Ugrás a legújabb eseményre",()=>{scroll.ScrollToEnd();ShowEl(jump,false);});
   jump.Background=Ink("#494950");jump.VerticalAlignment=VerticalAlignment.Bottom;jump.HorizontalAlignment=HorizontalAlignment.Center;
   body.Children.Add(Margin(jump,0,0,0,5));ShowEl(jump,false);
   scroll.ScrollChanged+=(o,e)=>{if(current!=null&&!changing&&e.VerticalChange!=0&&e.ExtentHeightChange==0){
      current.offset=scroll.ScrollableHeight-scroll.VerticalOffset<3?-1:scroll.VerticalOffset;
      if(current.offset<0)ShowEl(jump,false);
   }};
   other=View(null);body.Children.Add(other);
   toast=new Border{VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,Background=Ink("#43434C"),CornerRadius=new CornerRadius(7),Padding=new Thickness(10,6,10,6),Margin=new Thickness(6),IsHitTestVisible=false};
   shell.Children.Add(toast);ShowEl(toast,false);hintTimer.Interval=TimeSpan.FromSeconds(3);hintTimer.Tick+=delegate{ShowEl(toast,false);hintTimer.Stop();};
   Loaded+=delegate{Fit(false);};
 }
 void Hint(string text){if(closed)return;toast.Child=Text(text,white,12,false,true);ShowEl(toast,true);hintTimer.Stop();hintTimer.Start();Animate(toast);}
 void Responsive(){
   if(mode<0)return;
   ShowEl(brand,Width>=334);ShowEl(bell,Width>=307);
   status.MaxWidth=Width*.40;pillState.MaxWidth=Width*.47;
   input.MaxHeight=Math.Max(34,Math.Min(180,Height*.19));timeline.Margin=new Thickness(12,2,9,9);
   frame.CornerRadius=new CornerRadius(mode==0?21:12);
   if(mode>=2)Overview();
 }
 void OpenChat(){
   if(mode<2)Mode(2,true);page="";writing=true;Refresh();Activate();input.Focus();Animate(compose);
 }
 void UpdateComposer(){
   bool show=writing&&mode>=2&&page=="";
   ShowEl(compose,show);chat.Foreground=Ink(show?accent:muted);
   if(!show)return;
   var s=current;bool ready=s!=null&&s.online&&s.data.chatEnabled;
   recipient.Text=s==null?"Nincs címzett":"Címzett   "+Label(s);recipient.ToolTip=recipient.Text;
   input.IsEnabled=s!=null;input.IsReadOnly=s==null||s.pending!=null;
   send.IsEnabled=ready&&s.pending==null&&!string.IsNullOrWhiteSpace(input.Text);
   feedback.Text=!ready?"Indíts Claude Code-munkamenetet a bővítménnyel.":s.feedback!=""?s.feedback:
      (opt.ctrl?"Ctrl+Enter":"Enter")+" · küldés   /   "+(s.data.state=="working"?"Átvétel a következő lépésnél":"Shift+Enter · új sor");
   feedback.ToolTip=feedback.Text;
 }
 void SelectSession(Session s){
   changing=true;current=s;s.unread=false;opt.selected=s.id;input.Text=s.draft;input.CaretIndex=input.Text.Length;
   changing=false;page="";Save();ResetFeed();Refresh();Animate(body);
 }
 void UpdateTime(){
   if(current==null){clock.Text=miniTime.Text="Nincs aktív kapcsolat";return;}
   var d=current.data;var t=d.stats;List<string> parts=new List<string>();
   Action<string,string> add=(item,value)=>{if(!opt.hide.Contains(item))parts.Add(value.Replace(' ','\u00A0'));};
   if(t!=null&&t.startedAt.HasValue&&(current.online||t.endedAt.HasValue))add("Idő",Duration(t.startedAt.Value,t.endedAt??Now));
   if(t!=null&&t.input>=0&&t.output>=0)add("Tokenek","↑"+Count(t.input.Value)+" ↓"+Count(t.output.Value));
   if(d.cost>=0)add("Költség","≈$"+d.cost.Value.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture));
   foreach(var x in Limits(d))add(x.Key,(x.Key=="Heti keret"?"heti ":"5 ó ")+x.Value.percentUsed.Value.ToString("0")+"%");
   if(d.context>=0&&d.context<=100)add("Kontextus","ctx "+d.context.Value.ToString("0")+"%");
   miniTime.Text=clock.Text=string.Join("\u00A0· ",parts);
   clock.ToolTip=miniTime.ToolTip="Kör ideje · kör tokenjei gyorsítótár nélkül · munkamenet becsült API-költsége (nem számla) · előfizetési keretből elhasznált rész · kontextus telítettsége\nKi-be kapcsolás: Beállítások › Alsó sor";
   if(opTime!=null&&current.online&&current.Run!=null&&current.Run.at.HasValue)opTime.Text=Duration(current.Run.at.Value,Now);
 }
 static readonly string[] footer={"Idő","Tokenek","Költség","5 órás keret","Heti keret","Kontextus"};
 // A window that has reset since the last reply says nothing about now.
 static IEnumerable<KeyValuePair<string,Limit>> Limits(Packet d){
   foreach(var x in d.limits??new Limit[0]){
     string name=x==null?null:x.kind=="five_hour"?"5 órás keret":x.kind=="seven_day"?"Heti keret":null;
     DateTimeOffset reset;
     if(name==null||!(x.percentUsed>=0)||DateTimeOffset.TryParse(x.resetsAt,out reset)&&reset<DateTimeOffset.UtcNow)continue;
     yield return new KeyValuePair<string,Limit>(name,x);
   }
 }
 static string Count(long n){return n<1000?n.ToString():n<1000000?(n/1000d).ToString("0.#")+"k":(n/1000000d).ToString("0.#")+"M";}
 static string Duration(long a,long b){
   long sec=Math.Max(0,(b-a)/1000);return (sec>=3600?sec/3600+":":"")+(sec/60%60).ToString("00")+":"+(sec%60).ToString("00");
 }
 void Refresh(){
   var s=current;
   string st=s==null?"Tétlen":s.Status,name=s==null?"Nincs munkamenet":Label(s);
   var urgent=Urgent();
   string tag=IconOf(st)+st;
   miniStatus.Text=status.Text=tag;pillState.Text=urgent==null?tag:IconOf(urgent.Status)+urgent.Status;
   miniStatus.Foreground=status.Foreground=Ink(ColorOf(st));pillState.Foreground=Ink(urgent!=null?amber:ColorOf(st));
   miniTitle.Text=name;miniTitle.ToolTip=name;pillTitle.Text=urgent==null?name:Label(urgent);pillTitle.ToolTip=pillTitle.Text;
   miniActivity.Text=urgent!=null?"!  "+urgent.Status+" · "+Label(urgent):s==null?"Indítsd el a Claude Code-ot.":s.Activity;miniActivity.Foreground=Ink(urgent!=null?amber:white);miniActivity.ToolTip=miniActivity.Text;
   project.Content=Text(name,white,14,true);project.ToolTip=name;
   sessionBtn.Foreground=Ink(sessions.Values.Any(x=>x.unread)?accent:muted);
   bell.Foreground=Ink(urgent!=null||s!=null&&s.online&&Asking(st)?amber:muted);
   ShowEl(other,page!="");ShowEl(feed,page=="");ShowEl(statsBar,page=="");UpdateComposer();
   if(page==""){Overview();if(mode>=2)Feed();}
   else if(page=="Munkamenetek")SessionRows();
   else if(page=="Statisztika"||page=="Értesítések")PanelPage();
   UpdateTime();
 }
}

}
