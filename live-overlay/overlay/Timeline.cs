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
 TextBlock opTime;
 string overviewKey;
 void Overview(){
   if(mode<2)return;
   var s=current;
   var run=s==null?null:s.Run;
   var urgent=Urgent();
   var key=(urgent==null?"":urgent.id+urgent.Status+Label(urgent))+(s==null?"":s.id+s.Status+Json().Serialize(s.data.active)+Json().Serialize(s.data.tasks)+s.Activity)+mode+(Height>460)+(Height>365)+sessions.Count+page;
   if(key==overviewKey)return;overviewKey=key;
   top.Children.Clear();opTime=null;
   if(s==null)return;
   if(urgent!=null){
     var u=Btn("",Label(urgent)+" · "+urgent.Status+" · váltás erre a munkamenetre",()=>SelectSession(urgent));
     u.Content=Text("!   "+urgent.Status+"   ·   "+Label(urgent),amber,12,true);u.Background=Ink("#392F21");
     u.HorizontalContentAlignment=HorizontalAlignment.Stretch;top.Children.Add(Margin(u,12,0,12,6));
   }
   if(mode==3&&sessions.Count>1&&Height>460){
     var tabs=new UniformGrid{Rows=1};top.Children.Add(Margin(tabs,9,0,9,6));
     foreach(var item in Ordered().Take(3)){
       var item1=item;var b=Btn("",Label(item)+" · "+item.Status,()=>SelectSession(item1));
       b.Content=Text((item.unread?"• ":"")+Label(item),item==s?accent:muted,12,true);
       b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
       if(item==s)b.Background=Ink(surface);tabs.Children.Add(b);
     }
   }
   var tasks=s.data.tasks;
   var task=tasks.FirstOrDefault(x=>x.status=="in_progress");
   bool ask=s.online&&s.data.active.Any(x=>x.phase=="permission"||x.phase=="input");
   if(ask){
     var a=Btn("","Részletek · döntés az eredeti Claude-ablakban",()=>Page("Kérések"));
     a.Content=Text("!   "+run.text+"   ·   Válasz a Claude-ban",amber,12,true);a.Background=Ink("#392F21");
     a.HorizontalContentAlignment=HorizontalAlignment.Stretch;top.Children.Add(Margin(a,12,0,12,5));
   }else if(s.online&&(task!=null||run!=null)&&Height>365){
     var row=new DockPanel();top.Children.Add(Margin(row,14,0,14,6));
     if(run!=null)Put(row,opTime=Text("",muted,11),Dock.Right);
     Put(row,Text(task!=null?task.text:run.text,white,13,true));
   }
   if(tasks.Length>0&&(Height>365||!writing)){
     int done=tasks.Count(x=>x.status=="completed");
     var bar=new DockPanel();
     var button=Btn(done+" / "+tasks.Length+"  ›","Feladatlista",()=>Page("Feladatok"));button.Foreground=Ink(muted);
     Put(bar,button,Dock.Right);
     var track=new Grid{Height=4,Background=Ink(line)};
     track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(done,GridUnitType.Star)});
     track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(tasks.Length-done,GridUnitType.Star)});
     track.Children.Add(new Border{Background=Ink(green),CornerRadius=new CornerRadius(2)});
     Put(bar,Margin(track,0,0,7,0));top.Children.Add(Margin(bar,14,-4,9,1));
   }
   top.Children.Add(Rule());
 }
 readonly Dictionary<string,FrameworkElement> rendered=new Dictionary<string,FrameworkElement>();
 readonly Dictionary<string,string> versions=new Dictionary<string,string>();
 void ResetFeed(){timeline.Children.Clear();rendered.Clear();versions.Clear();overviewKey=null;ShowEl(jump,false);}
 void Feed(){
   var s=current;
   if(s==null){timeline.Children.Clear();timeline.Children.Add(Margin(Text("Indíts egy Claude Code-munkamenetet.\nAz ablak automatikusan csatlakozik.",muted,13,false,true),5,16,5,0));return;}
   int cut=Array.FindLastIndex(s.data.feed,x=>x.id==s.clear&&s.clear!=null)+1;
   var rows=s.data.feed.Skip(Math.Max(cut,s.data.feed.Length-opt.history));
   var groups=new List<List<Row>>();
   foreach(var row in rows){
     var prev=groups.LastOrDefault();
     if(!opt.noGroup&&row.tool!=null&&row.mark=="ok"&&prev!=null&&prev[0].tool==row.tool&&prev[0].mark=="ok"&&
       (row.detail==prev[0].detail||row.text==prev[0].text))prev.Add(row);
     else groups.Add(new List<Row>{row});
   }
   if(groups.Count==0)groups.Add(new List<Row>{new Row{id="_empty",text=s.online?"Várakozás az első eseményre…":"Nincs aktív kapcsolat."}});
   int i=0;var live=new HashSet<string>();bool changed=false;
   foreach(var g in groups){
     string k=g[0].id??("#"+i);while(!live.Add(k))k+="_";
     var ver=Json().Serialize(g)+(s.opened.Contains(k)?"open":"closed");
     FrameworkElement el;
     if(!rendered.TryGetValue(k,out el)||versions[k]!=ver){
       if(el!=null)timeline.Children.Remove(el);
       el=Entry(g,k);rendered[k]=el;versions[k]=ver;changed=true;
     }
     if(i>=timeline.Children.Count||timeline.Children[i]!=el){
        timeline.Children.Remove(el);timeline.Children.Insert(i,el);
     }
     i++;
   }
   foreach(var k in rendered.Keys.Where(x=>!live.Contains(x)).ToList()){rendered.Remove(k);versions.Remove(k);s.opened.Remove(k);}
   while(timeline.Children.Count>i)timeline.Children.RemoveAt(i);
   if(changed){
     if(s.offset<0){scroll.ScrollToEnd();ShowEl(jump,false);}
     else{scroll.ScrollToVerticalOffset(s.offset);ShowEl(jump,true);}
   }
 }
 void Toggle(string k){if(!current.opened.Add(k))current.opened.Remove(k);Feed();}
 static string TimeOf(long? at){
   return !at.HasValue||at<0||at>253402300799999?"":DateTimeOffset.FromUnixTimeMilliseconds(at.Value).LocalDateTime.ToString("HH:mm");
 }
 FrameworkElement Entry(List<Row> g,string key){
   var r=g[0];bool open=current.opened.Contains(key);
   var panel=new StackPanel{Margin=new Thickness(0,opt.dense?1:4,2,1)};
   var head=new DockPanel();
   string color=r.mark=="fail"?red:r.mark=="run"?accent:muted;
   if(r.kind=="user"||r.kind=="text"){
     bool me=r.kind=="user";
     var col=me?muted:accent;
     Put(head,Icon("\uE8C8","Szöveg másolása",()=>Copy(r.text)),Dock.Right);
     Put(head,Text(TimeOf(r.at),muted,11),Dock.Right);
     Put(head,Text(me?"Te":"Claude",col,12,true));
     panel.Children.Add(head);
     bool longer=r.text.Length>650||r.text.Count(c=>c=='\n')>10;
     string text=longer&&!open?r.text.Substring(0,Math.Min(420,r.text.Length))+"…":r.text;
     if(me)panel.Children.Add(new Border{Background=Ink(surface),CornerRadius=new CornerRadius(7),Padding=new Thickness(9,6,9,7),Child=Text(text,white,0,false,true)});
     else Markdown(panel,text);
     if(longer){var b=Btn(open?"Kevesebb ↑":"Teljes üzenet ↓","Üzenet mérete",()=>Toggle(key));b.Foreground=Ink(accent);b.HorizontalAlignment=HorizontalAlignment.Left;panel.Children.Add(b);}
     return panel;
   }
   if(r.kind==null)return Text(r.text,muted,12);
   Put(head,Margin(Text((r.mark=="fail"?"×":r.mark=="run"?"›":"✓"),r.mark=="ok"?green:color,14,true),0,0,8,0),Dock.Left);
   Put(head,Text("   "+TimeOf(r.at),muted,11),Dock.Right);
   if(g.Count>1)Put(head,Text("  × "+g.Count,accent,12,true),Dock.Right);
   string label=opt.technical&&r.tool!=null?r.tool:r.text;
   Put(head,Text(label,r.mark=="ok"?"#D6D6DF":color,0,false));
   var exp=Btn("",(r.tool??r.text)+" · részletek",()=>Toggle(key));
   exp.Content=head;exp.HorizontalContentAlignment=HorizontalAlignment.Stretch;panel.Children.Add(exp);
   if(open){
     foreach(var x in g){
       string dur=x.at.HasValue&&x.end.HasValue?"   "+(x.end-x.at)+" ms":"";
       string info=TimeOf(x.at)+"  "+(x.tool??"")+dur+"\n"+x.text+(string.IsNullOrEmpty(x.detail)?"":"\n"+x.detail);
       panel.Children.Add(Margin(Text(info,muted,12,false,true),20,1,2,5));
     }
   }
   if(!string.IsNullOrEmpty(r.error))panel.Children.Add(Margin(Text(r.error,red,12,false,true),20,0,2,5));
   return panel;
 }
 void Markdown(StackPanel p,string text){
   var parts=text.Replace("\r","").Split(new[]{"\x60\x60\x60"},StringSplitOptions.None);
   for(int i=0;i<parts.Length;i++){
     if((i&1)==1){
       int n=parts[i].IndexOf('\n');string lang=n<0?"":parts[i].Substring(0,n);
       string code=parts[i].Substring(n+1).TrimEnd('\n');
       var box=new StackPanel();var h=new DockPanel();
       Put(h,Icon("\uE8C8","Kód másolása",()=>Copy(code)),Dock.Right);Put(h,Text(lang,muted,11));
       box.Children.Add(h);var block=Text(code,"#E1DED9",12,false,true);block.FontFamily=new FontFamily("Consolas");box.Children.Add(block);
       p.Children.Add(Margin(new Border{Background=Ink("#101014"),CornerRadius=new CornerRadius(6),Padding=new Thickness(10,4,8,9),Child=box},0,5,0,5));continue;
     }
     if(parts[i].Trim()=="")continue;
     var t=Text("",white,0,false,true);t.LineHeight=opt.font+6;
     bool first=true;
     foreach(string raw in parts[i].Trim('\n').Split('\n')){
       if(!first)t.Inlines.Add(new LineBreak());first=false;
       bool heading=Regex.IsMatch(raw,@"^#{1,6} ");
       string v=heading?raw.TrimStart('#',' '):Regex.Replace(raw,@"^\s*[-*] ","•  ");
       foreach(string token in Regex.Split(v,@"(\x60[^\x60]+\x60|\*\*[^*]+\*\*|\*[^*]+\*|(?<!\w)_[^_]+_(?!\w))")){
         bool inline=token.Length>1&&token[0]==96&&token.Last()==96;
         bool bold=token.Length>3&&token.StartsWith("**")&&token.EndsWith("**");
         bool italic=!bold&&token.Length>1&&(token[0]=='*'||token[0]=='_')&&token.Last()==token[0];
         int a=bold?2:inline||italic?1:0;
         var run=new Run(token.Substring(a,token.Length-2*a));
         if(bold||heading)run.FontWeight=FontWeights.SemiBold;
         if(heading)run.FontSize=opt.font+2;
         if(italic)run.FontStyle=FontStyles.Italic;
         if(inline){run.FontFamily=new FontFamily("Consolas");run.Background=Ink(surface);run.Foreground=Ink(accent);}
         t.Inlines.Add(run);
       }
     }
     p.Children.Add(t);
   }
 }
}

}
