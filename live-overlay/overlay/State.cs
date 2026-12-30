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

public class Row {
 public string id, text, kind, mark, tool, detail, error, phase, status, name, reason;
 public long? at,end;
 public bool ok;
}
public class Stats {
 public long? startedAt,endedAt,input,output,created,read,calls,failed;
 public double? usd;
 public string model;
}
public class Limit {public string kind,resetsAt;public double? percentUsed;}
public class Packet {
 public string title,state,step,turnId;
 public int protocol;
 public long? since;
 public double? cost,context;
 public bool chatEnabled;
 public Stats stats;
 public Limit[] limits;
 public Row[] tasks={},feed={},receipts={},active={};
}
public class Box {public double x,y,w,h;}
public class Options {
 public int mode=2, start=-1, font=13, history=80, collapse, dock, theme, accent;
 public double opacity=1, threshold;
 public bool pin=true, snap=true, fade, quiet, sound, desktop, expand, technical, dense, noMotion, ctrl, alpha, noGroup, log;
 public string selected="";
 public Dictionary<string,Box> boxes=new Dictionary<string,Box>();
 public Dictionary<string,string> names=new Dictionary<string,string>();
 public string[] keys={"O","E","M","Right","Left","P","T"};
 public List<string> hide=new List<string>{"Kontextus"}; // bottom line items switched off
 public List<string> muted=new List<string>(); // JavaScriptSerializer cannot read a HashSet back
}
public class Session {
 public string id, draft="", pending, sent, feedback="", signature="", lastEvent="", clear, mark;
 public DateTime seen, queued;
 public Packet data;
 public bool online, ended, unread, warned;
 public double offset=-1;
 public HashSet<string> opened=new HashSet<string>();
 public Row Run { get {return data.active.FirstOrDefault(x=>x.phase=="permission"||x.phase=="input")??data.active.LastOrDefault()??data.feed.LastOrDefault(x=>x.mark=="run" && data.state=="working");} }
 public string Status {get{
   if(!online)return ended?"Befejeződött":"Kapcsolat megszakadt";
   var r=Run;
   if(r!=null && r.phase=="permission")return "Engedélyre vár";
   if(r!=null && r.phase=="input")return "Válaszra vár";
   if(data.step=="Megszakítva")return "Leállítva";
   if(data.step=="Hiba történt")return "Hiba";
   if(data.state=="done")return "Kész";
   if(data.state=="idle")return "Tétlen";
   if(r!=null)return r.phase=="running"?"Eszközt futtat":"Dolgozik";
   return data.step=="Gondolkodik…"?"Gondolkodik":"Dolgozik";
 }}
 public string Activity { get {
    var r=Run??data.feed.LastOrDefault();
    return r==null?data.step:(r.text??"").Trim().Split('\n')[0];
 }}
}
public partial class Desk : Window {
 readonly string dir,settings;
 readonly Dictionary<string,Session> sessions=new Dictionary<string,Session>();
 readonly Dictionary<string,DateTime> stamps=new Dictionary<string,DateTime>();
 readonly List<string> notices=new List<string>();
 readonly DispatcherTimer timer=new DispatcherTimer(), saveTimer=new DispatcherTimer();
 readonly bool preview;
 Options opt;
 Session current;
 DateTime lastAction=DateTime.UtcNow,lastLive=DateTime.UtcNow,lastNotice, lastScan, lastCheck;
 int dirty=1, automatic=-1;
 bool busy,closed;
 DateTime code;
 public string Source;
 public bool Outdated;
 public System.Threading.EventWaitHandle Wake;
 FileSystemWatcher watcher;
 Forms.NotifyIcon tray;
 static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();}}
 static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=4000000};}
 static void Atomic(string path,string value){
   string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   File.WriteAllText(tmp,value,new UTF8Encoding(false));
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
 }
 void Save(){ if(preview)return; saveTimer.Stop();saveTimer.Start(); }
 void Persist(){
   saveTimer.Stop();if(preview)return;
   try{Atomic(settings,Json().Serialize(opt));}catch(Exception e){Hint("Mentési hiba · "+e.Message);}
 }
 void Log(string value){
   if(!opt.log)return;
   try{var p=Path.Combine(dir,"diagnostics.log");if(File.Exists(p)&&new FileInfo(p).Length>128000)File.WriteAllText(p,"");
     File.AppendAllText(p,DateTime.Now.ToString("s")+" "+value+Environment.NewLine);}catch(IOException){}
 }
 string Label(Session s){
   string name=NameOf(s);
   // The id only tells apart sessions of one name.
   return sessions.Values.Any(x=>x!=s&&NameOf(x)==name)?name+" · "+s.id.Substring(0,Math.Min(6,s.id.Length)):name;
 }
 string NameOf(Session s){string name;return opt.names.TryGetValue(s.id,out name)?name:s.data.title??"Claude";}
 Session Urgent(){return sessions.Values.FirstOrDefault(x=>x!=current&&x.online&&Asking(x.Status));}
 static bool Asking(string state){return state=="Engedélyre vár"||state=="Válaszra vár";}
 IEnumerable<Session> Ordered(){
   var q=sessions.Values.OrderByDescending(x=>x.online);
   return opt.alpha?q.ThenBy(Label):q.ThenByDescending(x=>x.data.since).ThenBy(x=>x.id);
 }
 void Watch(){
   watcher=new FileSystemWatcher(dir,"session-*.json");
   watcher.NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName|NotifyFilters.Size;
   watcher.Changed+=delegate{System.Threading.Interlocked.Exchange(ref dirty,1);};
   watcher.Created+=delegate{System.Threading.Interlocked.Exchange(ref dirty,1);};
   watcher.Deleted+=delegate{System.Threading.Interlocked.Exchange(ref dirty,1);};
   watcher.Renamed+=delegate{System.Threading.Interlocked.Exchange(ref dirty,1);};
   watcher.EnableRaisingEvents=true;
 }
 class Reading {public string id;public DateTime stamp;public Packet packet;}
 void Scan(){
   if(busy)return;
   busy=true;lastScan=DateTime.UtcNow;
   System.Threading.Interlocked.Exchange(ref dirty,0);
   var known=new Dictionary<string,DateTime>(stamps);
   System.Threading.Tasks.Task.Run(delegate(){
     var batch=new List<Reading>();
     try{
       foreach(var file in new DirectoryInfo(dir).GetFiles("session-*.json")){
         var id=Path.GetFileNameWithoutExtension(file.Name).Substring(8);
         if(!Regex.IsMatch(id,@"^[a-zA-Z0-9_-]{1,128}$"))continue;
         var stamp=file.LastWriteTimeUtc;
         if((DateTime.UtcNow-stamp).TotalSeconds>3600){try{file.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}continue;}
         if((DateTime.UtcNow-stamp).TotalSeconds>20||file.Length>3500000)continue;
         var item=new Reading{id=id,stamp=stamp};batch.Add(item);
         DateTime old;
         if(known.TryGetValue(id,out old)&&old==stamp)continue;
         try {
           var raw=File.ReadAllText(file.FullName);
           var j=Json();
           var doc=j.Deserialize<Dictionary<string,object>>(raw);
           if(!doc.ContainsKey("title")||!doc.ContainsKey("state"))continue;
           Packet d;
           try{d=j.ConvertToType<Packet>(doc);}
           catch{foreach(string k in new[]{"stats","since","cost","context","limits"})doc.Remove(k);d=j.ConvertToType<Packet>(doc);}
           if(d.feed==null||d.tasks==null||d.active==null||d.receipts==null)continue;
           d.feed=d.feed.Where(x=>x!=null&&x.text!=null).ToArray();
           d.tasks=d.tasks.Where(x=>x!=null&&x.text!=null).ToArray();
           d.active=d.active.Where(x=>x!=null&&x.text!=null).ToArray();
           item.packet=d;
         }catch(Exception){/* Retry partial writes on the next change or sweep. */}
       }
     }catch(IOException){return (List<Reading>)null;}catch(UnauthorizedAccessException){return null;}
     return batch;
   }).ContinueWith(t=>Dispatcher.BeginInvoke(new Action(delegate{
     busy=false;if(closed||t.IsFaulted||t.Result==null)return;
     Apply(t.Result);
   })));
 }
 void Apply(List<Reading> batch){
   bool change=false;
   foreach(var b in batch){
     if(b.packet==null)continue;
     Session s;bool fresh=!sessions.TryGetValue(b.id,out s);
     if(fresh){s=new Session{id=b.id};sessions.Add(b.id,s);}
     var before=fresh?"":s.Status;
     var d=b.packet;
     var prev=s.data;
     s.data=d;s.seen=b.stamp;stamps[b.id]=b.stamp;s.online=true;s.ended=false;
     string state=s.Status;
     var last=d.feed.LastOrDefault();
     var signature=state+"|"+d.step+"|"+d.feed.Length+"|"+(last==null?"":last.id+last.mark+last.text)+"|"+Json().Serialize(d.tasks)+"|"+Json().Serialize(d.stats)+"|"+d.cost+"|"+d.context+"|"+Json().Serialize(d.active);
     if(signature!=s.signature||fresh||before!=state){
       change=true;s.signature=signature;s.unread=s!=current&&!fresh;
       if(fresh)Notify(s,"Új munkamenet");
       else if(before=="Kapcsolat megszakadt"||before=="Befejeződött")Notify(s,"Újracsatlakozott");
       if((state!=before||(!fresh&&d.stats!=null&&prev.stats!=null&&d.stats.endedAt!=prev.stats.endedAt))&&
          (Important(state)||(!fresh&&state=="Kész")))Notify(s,state);
       if(last!=null&&last.mark=="fail"&&s.lastEvent!=last.id){s.lastEvent=last.id;Notify(s,"Eszközhiba");}
     }
     if(!s.warned&&opt.threshold>0&&d.cost>=opt.threshold){s.warned=true;Notify(s,"Költséghatár");}
     if(s.pending!=null){
       var ack=d.receipts.FirstOrDefault(x=>x!=null&&x.name==s.pending);
       if(ack!=null){
         s.feedback=ack.ok?(s.sent==null?"Leállítás elfogadva":"Claude átvette az üzenetet."):"Sikertelen · "+ack.reason;
         if(!ack.ok&&s.sent!=null){s.draft=s.sent;if(s==current)input.Text=s.draft;}
         s.pending=null;s.sent=null;change=true;
         if(!ack.ok)Notify(s,"Hiba");
       }
     }
   }
   foreach(var s in sessions.Values.ToArray()){
     if(s.online&&((DateTime.UtcNow-s.seen).TotalSeconds>20||!batch.Any(x=>x.id==s.id))){
       // A session that ends removes its own file; one that dies leaves it behind.
       s.online=false;s.ended=!File.Exists(Path.Combine(dir,"session-"+s.id+".json"));stamps.Remove(s.id);Notify(s,s.Status);change=true;
     }
     if(!s.online&&s!=current&&s.draft==""&&s.pending==null&&(DateTime.UtcNow-s.seen).TotalMinutes>2){sessions.Remove(s.id);change=true;}
   }
   if(current==null&&sessions.Count>0){
     Session s;if(!sessions.TryGetValue(opt.selected,out s))s=Ordered().First();
     SelectSession(s);return;
   }
   // After /clear the same window goes on under a new id.
   if(current!=null&&current.ended&&current.draft==""&&current.pending==null&&page==""){
     var next=Ordered().FirstOrDefault(x=>x.online);
     if(next!=null){SelectSession(next);return;}
   }
   if(change)Refresh();
 }
 static bool Important(string state){return state=="Engedélyre vár"||state=="Válaszra vár"||state=="Hiba";}
 void Notify(Session s,string kind){
   if(opt.muted.Contains(kind))return;
   var msg=kind+"  ·  "+Label(s);
   notices.Insert(0,DateTime.Now.ToString("HH:mm")+"   "+msg);if(notices.Count>50)notices.RemoveAt(50);
   Log(kind);
   if(opt.quiet||preview||Full())return;
   if(opt.expand&&Important(kind)&&mode<2&&s==current&&!IsMouseOver&&!IsActive){
     automatic=mode;Mode(2,false);
   }
   if((DateTime.UtcNow-lastNotice).TotalSeconds<3)return;
   lastNotice=DateTime.UtcNow;Hint(msg);
   if(opt.sound)System.Media.SystemSounds.Asterisk.Play();
   if(opt.desktop){
     if(tray==null)tray=new Forms.NotifyIcon{Icon=System.Drawing.SystemIcons.Information,Visible=true,Text="Claude"};
     tray.ShowBalloonTip(3500,"Claude",msg,Forms.ToolTipIcon.Info);
   }
 }
 void Tick(){
   var now=DateTime.UtcNow;
   if(Wake!=null&&Wake.WaitOne(0)){if(transparent)Through();Raise();}
   // Its own clock: busy sessions keep the scan from ever being 5 s old.
   if((now-lastCheck).TotalSeconds>=5){lastCheck=now;if(Replaced()&&!HasDraft()){Outdated=true;Close();return;}}
   if(dirty!=0||(now-lastScan).TotalSeconds>=5)Scan();
   if(sessions.Values.Any(x=>x.online))lastLive=now;
   else if(!preview&&page==""&&!IsActive&&!IsMouseOver&&(now-lastLive).TotalSeconds>30&&!HasDraft()){Close();return;}
   if(opt.collapse>0&&mode>0&&!IsActive&&!IsMouseOver&&page==""&&!HasDraft()&&(now-lastAction).TotalSeconds>opt.collapse&&
       !sessions.Values.Any(x=>x.online&&Important(x.Status)))Mode(0,false);
   if(automatic>=0&&!sessions.Values.Any(x=>x.online&&Important(x.Status))&&!IsActive&&!IsMouseOver&&!HasDraft()){int m=automatic;automatic=-1;Mode(m,false);}
   if(current!=null&&current.pending!=null&&(now-current.queued).TotalSeconds>12&&current.feedback.StartsWith("Sor")){
     current.feedback="Nincs visszaigazolás · kattints a másoláshoz";UpdateComposer();
   }
   UpdateTime();
 }
 // An updated plugin replaces this window, once its files have settled.
 bool Replaced(){
   if(Source==null)return false;
   var newest=new DirectoryInfo(Source).GetFiles().Max(x=>x.LastWriteTimeUtc);
   if(code==DateTime.MinValue)code=newest;
   return newest!=code&&(DateTime.UtcNow-newest).TotalSeconds>3;
 }
 bool HasDraft(){return sessions.Values.Any(x=>x.draft!=""||x.pending!=null);}
 void Send(bool stop){
   Session s=current;
   if(s==null||!s.online||!s.data.chatEnabled||s.pending!=null)return;
   string content=stop?s.data.turnId:input.Text;
   if(string.IsNullOrWhiteSpace(content))return;
   if(stop&&!Confirm("Leállítod ezt a kört?\n"+Label(s)))return;
   if(current!=s||!s.online||s.data.turnId!=(stop?content:s.data.turnId))return;
   try{
     var file=new FileInfo(Path.Combine(dir,"session-"+s.id+".json"));
     if(!file.Exists||(DateTime.UtcNow-file.LastWriteTimeUtc).TotalSeconds>20)throw new IOException("A munkamenet nem elérhető.");
     string name=(stop?"stop-":"msg-")+s.id+"-"+Guid.NewGuid().ToString("N")+".txt";
     Atomic(Path.Combine(dir,name),content);
     if(s.data.protocol>=2){s.pending=name;s.sent=stop?null:content;s.queued=DateTime.UtcNow;}
     s.feedback=s.pending==null?"Sorba állítva · régi kapcsolat":"Sorban · visszaigazolásra vár";
     if(!stop){input.Clear();s.draft="";}
     UpdateComposer();Hint(s.feedback);
   }catch(Exception e){s.feedback="Sikertelen · "+e.Message;UpdateComposer();Hint(s.feedback);}
 }
}

}
