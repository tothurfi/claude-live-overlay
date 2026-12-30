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
 StackPanel list;
 static string KeyName(string k){return k=="Left"?"←":k=="Right"?"→":k=="Up"?"↑":k=="Down"?"↓":k;}
 bool Confirm(string msg){return MessageBox.Show(this,msg,"Claude",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
 void Copy(string value){try{Clipboard.SetText(value);Hint("Vágólapra másolva");}catch{Hint("A vágólap foglalt.");}}
 void SetFont(int n){opt.font=Math.Min(16,Math.Max(11,n));FontSize=opt.font;ResetFeed();Refresh();Save();}
 void Page(string name){
   if(mode<2)Mode(3,true);
   page=page==name?"":name;Refresh();
   if(page!=""){PanelPage();other.ScrollToTop();Animate(other);}
 }
 Button ActionRow(StackPanel p,string name,Action act,string color=white){
   var b=Btn("",name,act);b.Content=Text(name,color,13,false,true);
   b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.MinHeight=31;p.Children.Add(b);return b;
 }
 void SessionRows(){
   if(list==null)return;list.Children.Clear();
   foreach(var item in Ordered().Where(x=>(Label(x)+" "+x.data.title).IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0)){
     var s=item;var card=new StackPanel();
     var title=new DockPanel();Put(title,Text("   "+s.Status,ColorOf(s.Status),12),Dock.Right);
     Put(title,Text((s.unread?"•  ":"")+Label(s),s==current?accent:white,13,true));
     card.Children.Add(title);
     card.Children.Add(Margin(Text(s.Activity,muted,12),0,3,0,0));
     if(s.draft!=""||s.pending!=null)card.Children.Add(Text(s.pending!=null?"Függő kérés":"Piszkozat",amber,11));
     var b=Btn("",Label(s),()=>SelectSession(s));b.Content=card;b.Padding=new Thickness(9,8,9,8);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
     if(s==current)b.Background=Ink(surface);list.Children.Add(Margin(b,0,3,0,2));
   }
   if(list.Children.Count==0)list.Children.Add(Text("Nincs találat.",muted));
 }
 void Section(StackPanel p,string title){p.Children.Add(Margin(Text(title,accent,12,true),5,12,4,5));}
 void Info(StackPanel p,string title,object v){
   if(v==null)return;var d=new DockPanel();
   Put(d,Text(title,muted,12),Dock.Left);var x=Text(v.ToString(),white,12,true,true);x.TextAlignment=TextAlignment.Right;Put(d,x);p.Children.Add(Margin(d,6,4,6,4));
 }
 void ToggleRow(StackPanel p,string label,Func<bool> get,Action change){
   var row=new DockPanel();var check=Text("",accent,12,true);
   Put(row,check,Dock.Right);Put(row,Text(label,white,13,false,true));
   Action update=()=>{check.Text=get()?"   Be  ●":"   Ki  ○";check.Foreground=Ink(get()?accent:muted);};
   var b=ActionRow(p,label,()=>{change();Save();update();});b.Content=row;update();
 }
Button ValueRow(StackPanel p,string label,string value,Action act){
   var row=new DockPanel();Put(row,Text(value,muted,12,true),Dock.Right);Put(row,Text(label,white,13));
   var b=ActionRow(p,label+": "+value,act);b.Content=row;return b;
 }
 void Pick(StackPanel p,string label,string[] values,int index,Action<int> change){
   ValueRow(p,label,values[Math.Max(0,Math.Min(index,values.Length-1))]+"  ›",()=>{change((index+1)%values.Length);Save();PanelPage();});
 }
 void PanelPage(){
   if(page=="")return;
   var p=Margin(new StackPanel(),11,0,11,12);other.Content=p;
   var h=new DockPanel();p.Children.Add(h);
   Put(h,Icon("\uE711","Vissza az idővonalhoz",()=>Page("")),Dock.Right);
   bool settingsTab=new[]{"Megjelenés","Alsó sor","Ablak","Munkamenet és napló","Jelzések","Gyorsbillentyűk","Speciális"}.Contains(page);
   if(settingsTab)Put(h,Icon("\uE72B","Beállítások",()=>Page("Beállítások")),Dock.Left);
   Put(h,Margin(Text(page,white,15,true),5,0,0,0));p.Children.Add(Margin(Rule(),0,4,0,6));
   var s=current;
   if(page=="Munkamenetek"){
     var f=Field(filter);f.ToolTip="Keresés projekt vagy azonosító alapján";p.Children.Add(Text("Keresés név vagy azonosító alapján",muted,12));
     p.Children.Add(Margin(f,0,5,0,4));f.TextChanged+=delegate{filter=f.Text;SessionRows();};
     list=new StackPanel();p.Children.Add(list);SessionRows();return;
   }
   if(page=="Értesítések"){
     if(notices.Count==0)p.Children.Add(Text("Még nincs értesítés.",muted));
     foreach(var n in notices)p.Children.Add(Margin(Text(n,white,12,false,true),4,5,4,6));return;
   }
   if(page=="Beállítások"){
     foreach(string tab in new[]{"Megjelenés","Alsó sor","Ablak","Munkamenet és napló","Jelzések","Gyorsbillentyűk","Speciális"}){
       string item=tab;ValueRow(p,item,"›",()=>Page(item));
     }
     ActionRow(p,"Értesítési előzmények",()=>Page("Értesítések"),accent);return;
   }
   if(page=="Megjelenés"){
     ToggleRow(p,"Mélyfekete háttér",()=>opt.theme==1,()=>{opt.theme=1-opt.theme;frame.Background=Ink(opt.theme==1?"#101013":"#18181C");});
     Pick(p,"Kiemelés",new[]{"Barack","Levendula","Menta"},opt.accent,n=>{opt.accent=n;Hint("A kiemelés újranyitáskor változik.");});
     Pick(p,"Betűméret",new[]{"11","12","13","14","15","16"},opt.font-11,n=>SetFont(n+11));
     ToggleRow(p,"Sűrűbb idővonal",()=>opt.dense,()=>{opt.dense=!opt.dense;ResetFeed();});
     ToggleRow(p,"Animációk",()=>!opt.noMotion,()=>opt.noMotion=!opt.noMotion);
     Pick(p,"Indulás",new[]{"Utolsó nézet","Mini","Kompakt","Részletes","Vezérlőközpont"},opt.start+1,n=>opt.start=n-1);
     Section(p,"Átlátszatlanság");
     var slider=new Slider{Minimum=.45,Maximum=1,Value=opt.opacity,Margin=new Thickness(6)};slider.ValueChanged+=delegate{opt.opacity=slider.Value;OpacityNow();Save();};p.Children.Add(slider);
     return;
   }
   if(page=="Alsó sor"){
     p.Children.Add(Margin(Text("Mi látszódjon az ablak alján a Kompakt, a Részletes és a Vezérlőközpont nézetben.",muted,12,false,true),6,2,6,4));
     foreach(string item in footer){
       string k=item;ToggleRow(p,k,()=>!opt.hide.Contains(k),()=>{if(!opt.hide.Remove(k))opt.hide.Add(k);UpdateTime();});
     }return;
   }
   if(page=="Ablak"){
     ToggleRow(p,"Mindig felül",()=>opt.pin,Pin);
     ToggleRow(p,"Igazítás a képernyő széléhez",()=>opt.snap,()=>opt.snap=!opt.snap);
     ToggleRow(p,"Halványítás inaktív állapotban",()=>opt.fade,()=>{opt.fade=!opt.fade;OpacityNow();});
     Pick(p,"Dokkolás",new[]{"Szabad","Balra","Jobbra"},opt.dock,n=>{opt.dock=n;Fit(false);});
     Pick(p,"Automatikus mini nézet",new[]{"Ki","30 mp","1 perc","5 perc"},Array.IndexOf(new[]{0,30,60,300},opt.collapse),n=>opt.collapse=new[]{0,30,60,300}[n]);
     if(registered[6])ActionRow(p,"Átkattintás · vissza: Ctrl+Alt+Shift+"+KeyName(opt.keys[6]),Through);
     foreach(var monitor in Forms.Screen.AllScreens){
       var screen=monitor;ActionRow(p,"Áthelyezés · "+screen.DeviceName,()=>{var a=Area(screen);Left=a.Right-Width-12;Top=a.Bottom-Height-12;Dispatcher.BeginInvoke(new Action(()=>Fit(false)));});
     }
     ActionRow(p,"Alapméret és jobb alsó sarok",()=>{opt.dock=0;ResetBox();var a=Area(Forms.Screen.FromHandle(hwnd));Left=a.Right-Width-16;Top=a.Bottom-Height-16;Fit(false);});return;
   }
   if(page=="Munkamenet és napló"){
     ToggleRow(p,"Rendezés név szerint",()=>opt.alpha,()=>opt.alpha=!opt.alpha);
     ToggleRow(p,"Hívások csoportosítása",()=>!opt.noGroup,()=>{opt.noGroup=!opt.noGroup;ResetFeed();});
     ToggleRow(p,"Technikai eszköznevek",()=>opt.technical,()=>{opt.technical=!opt.technical;ResetFeed();});
     ToggleRow(p,"Küldés Ctrl+Enterrel",()=>opt.ctrl,()=>opt.ctrl=!opt.ctrl);
     Pick(p,"Események száma",new[]{"20","40","80","160"},Array.IndexOf(new[]{20,40,80,160},opt.history),n=>opt.history=new[]{20,40,80,160}[n]);
     return;
   }
   if(page=="Jelzések"){
     ToggleRow(p,"Ne zavarjanak",()=>opt.quiet,()=>opt.quiet=!opt.quiet);
     ToggleRow(p,"Windows-értesítés",()=>opt.desktop,()=>opt.desktop=!opt.desktop);
     ToggleRow(p,"Hang",()=>opt.sound,()=>opt.sound=!opt.sound);
     ToggleRow(p,"Kibontás kérésnél vagy hibánál",()=>opt.expand,()=>opt.expand=!opt.expand);
     Pick(p,"Becsült API-költség",new[]{"Ki","$1","$5","$10","$25"},Array.IndexOf(new double[]{0,1,5,10,25},opt.threshold),n=>{opt.threshold=new[]{0,1,5,10,25}[n];foreach(var item in sessions.Values)item.warned=false;});
     Section(p,"Események");
     foreach(string kind in new[]{"Új munkamenet","Engedélyre vár","Válaszra vár","Kész","Hiba","Eszközhiba","Kapcsolat megszakadt","Befejeződött","Újracsatlakozott","Költséghatár"}){
       string k=kind;ToggleRow(p,k,()=>!opt.muted.Contains(k),()=>{if(!opt.muted.Remove(k))opt.muted.Add(k);});
     }return;
   }
   if(page=="Gyorsbillentyűk"){
     p.Children.Add(Text("Ctrl + Alt + Shift + egy betű vagy nyíl. A módosításhoz kattints egy sorra, majd nyomd meg az új billentyűt. Az Esc kikapcsolja.",muted,12,false,true));
     for(int i=0;i<7;i++){
       int n=i;Button b=null;
       b=ValueRow(p,actions[n],opt.keys[n]=="None"?"Ki":"Ctrl+Alt+Shift+"+KeyName(opt.keys[n])+(registered[n]?"":"   (foglalt)"),()=>{
         b.Content=Text("Új billentyű…",accent,13);b.Focus();b.Tag=true;
       });
       b.PreviewKeyDown+=(o,e)=>{
         if(b.Tag==null)return;e.Handled=true;
         if(e.Key!=Key.Escape&&!(e.Key>=Key.A&&e.Key<=Key.Z)&&!(e.Key>=Key.Left&&e.Key<=Key.Down))return;
         b.Tag=null;opt.keys[n]=e.Key==Key.Escape?"None":e.Key.ToString();Keys();Save();PanelPage();
       };
       b.LostKeyboardFocus+=delegate{if(b.Tag!=null){b.Tag=null;PanelPage();}};
     }
     ActionRow(p,"Alapértékek",()=>{opt.keys=new Options().keys;Keys();Save();PanelPage();},accent);return;
   }
   if(page=="Speciális"){
     Info(p,"Élő kapcsolatok",sessions.Values.Count(x=>x.online));Info(p,"Frissítés","Fájlfigyelő + 5 mp");
     if(s!=null){Info(p,"Utolsó jel",s.seen.ToLocalTime().ToString("T"));Info(p,"Protokoll",s.data.protocol==2?"2":"Korábbi verzió");}
     ToggleRow(p,"Helyi eseménynapló",()=>opt.log,()=>opt.log=!opt.log);
     ActionRow(p,"Kapcsolatok újraolvasása",()=>{stamps.Clear();Scan();Hint("Újraolvasás elindítva");});
     ActionRow(p,"Beállítások törlése",()=>{if(Confirm("Törlöd a nézeteket, neveket és beállításokat? A változás újranyitáskor lép életbe.")){opt=new Options();Persist();Close();}},red);return;
   }
   if(s==null){p.Children.Add(Text("Nincs kiválasztott munkamenet.",muted));return;}
   var d=s.data;var t=d.stats;
   if(page=="Feladatok"){
     foreach(var x in d.tasks)p.Children.Add(Margin(Text((x.status=="completed"?"✓   ":x.status=="in_progress"?"›   ":"○   ")+x.text,x.status=="completed"?green:x.status=="in_progress"?accent:white,13,false,true),4,6,3,6));return;
   }
   if(page=="Kérések"){
     p.Children.Add(Text(Label(s),amber,14,true,true));
     foreach(var r in d.active.Where(x=>x.phase=="permission"||x.phase=="input")){
       Section(p,r.tool);p.Children.Add(Text(r.detail??r.text,white,13,false,true));
     }
     p.Children.Add(Text("A döntést az eredeti Claude Code-ablakban adhatod meg.",amber,13,false,true));return;
   }
   if(page=="Statisztika"){
     Section(p,"Munkamenet");
     if(d.since>0&&s.online)Info(p,"Eltelt idő",Duration(d.since.Value,Now));
     if(d.cost>=0)Info(p,"Becsült API-érték",d.cost.Value.ToString("0.0000")+" USD");
     if(d.context>=0&&d.context<=100)Info(p,"Kontextus",d.context+"%");
     foreach(var x in Limits(d)){
       DateTimeOffset reset;
       Info(p,x.Key,x.Value.percentUsed.Value.ToString("0.#")+"%"+(DateTimeOffset.TryParse(x.Value.resetsAt,out reset)?"  ·  nullázódik: "+reset.LocalDateTime.ToString("MM.dd. HH:mm"):""));
     }
     if(t!=null){
       Section(p,"Aktuális vagy utolsó kör");
       Info(p,"Modell",t.model);
       if(t.startedAt.HasValue&&(s.online||t.endedAt.HasValue))Info(p,"Időtartam",Duration(t.startedAt.Value,t.endedAt??Now));
       if(t.input>=0)Info(p,d.protocol==2?"Bemenet (cache nélkül)":"Bemenet (cache-sel)",t.input);
       if(t.output>=0)Info(p,"Kimenet",t.output);
       if(t.read>=0)Info(p,"Cache · olvasás",t.read);if(t.created>=0)Info(p,"Cache · írás",t.created);
       if(t.calls>=0)Info(p,"Hívások",t.calls);if(t.failed>=0)Info(p,"Hibás hívások",t.failed);
       if(t.usd>=0)Info(p,"Becsült API-érték",t.usd.Value.ToString("0.0000")+" USD");
     }
     p.Children.Add(Margin(Text("Csak a kapott adatok láthatók. Az API-becslés eltérhet a tényleges számlától.",muted,12,false,true),6,8,6,8));return;
   }
   if(page=="Műveletek"){
     ActionRow(p,"Üzenet",OpenChat);
     if(d.tasks.Length>0)ActionRow(p,"Feladatok",()=>Page("Feladatok"));
     if(d.active.Any(x=>x.phase=="permission"||x.phase=="input"))ActionRow(p,"Kérések",()=>Page("Kérések"),amber);
     var last=d.feed.LastOrDefault(x=>x.kind=="text");
     if(last!=null)ActionRow(p,"Legutóbbi válasz másolása",()=>Copy(last.text));
     ActionRow(p,"Munkamenet adatainak másolása",()=>Copy(d.title+"\n"+s.id+"\n"+s.Status));
     if(s.sent!=null)ActionRow(p,"Függő üzenet másolása",()=>Copy(s.sent));
     Section(p,"Egyéni név vagy szerepkör");string name;opt.names.TryGetValue(s.id,out name);var field=Field(name??"");field.MaxLength=80;p.Children.Add(field);
     ActionRow(p,"Név mentése",()=>{if(field.Text.Trim()=="")opt.names.Remove(s.id);else opt.names[s.id]=field.Text.Trim();Save();Page("");},accent);
     if(d.feed.Length>0)ActionRow(p,"Idővonal ürítése",()=>{if(Confirm("Elrejted az eddigi eseményeket ebben a nézetben?")){s.clear=s.data.feed.Last().id;Page("");}});
     if(d.protocol==2&&s.online&&d.turnId!=null&&s.pending==null)ActionRow(p,"Kör megszakítása",()=>{if(current==s&&s.data.turnId==d.turnId){Send(true);Page("");}else Hint("A kör megváltozott.");},red);
   }
 }
 public void PreviewData(int m,string tab){
   opt.noMotion=true;Mode(m,true);
   var batch=Directory.GetFiles(dir,"session-*.json").OrderBy(x=>x).Select(f=>new Reading{id=Path.GetFileNameWithoutExtension(f).Substring(8),stamp=DateTime.UtcNow,packet=Json().Deserialize<Packet>(File.ReadAllText(f))}).ToList();
   Apply(batch);
   if(tab=="min"){Width=MinWidth;Height=MinHeight;}
   else if(tab=="chat")OpenChat();
   else if(!string.IsNullOrEmpty(tab))Page(tab);
 }
}

}
