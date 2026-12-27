// Zjednodusena hra TDS pro zkouseni makra. Makro prehrava skutecny Player z Makry, jen misto mysi, klavesnice
// a obrazovky dostane tridu Game (IInputSink, IScreen). Na skutecnou mys ani hru nesaha.
// Spousti se pres simulace.ps1 (Simulator.exe makro slozka-pro-zaznamy [nejvys-sekund, 0 = podle scenare] [text v nazvu scenare]).
// Scenare jsou v P.Main, co umi pokazit, je ve tride Opt.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Threading;
using Makra;
class Opt { public string Name; public double Deg=0.36, StartYaw=7, Drop, Lag; public double Income=1500, MatchSec=70; public bool NoNumbers, NoMoney, WrongMap, Switch, Midway, BadColor, Slow, NoTicket, OtherWindow, OnlyInMatch, Robux, OtherText; public double Stale; public double[] Speeds={1,1.5,2}; public int Matches=2, MaxSec=175; }
class Tower { public int Type,X,Y,Level; }
class Game : IInputSink, IScreen {
  readonly Opt o; readonly Random rnd; readonly object L=new object(); readonly Stopwatch sw=Stopwatch.StartNew();
  readonly List<KeyValuePair<double,Action>> later=new List<KeyValuePair<double,Action>>();
  static readonly int[] Price={0,2250,1400,1500,250,1850}; static readonly int[][] Up={null,new int[]{900},new int[]{800},new int[]{750,1500,3000,6000},new int[]{200},new int[]{350,2000,5000}};
  double yaw,seenYaw,pitch,money,shown,lastT,matchT,wheelT=-9; int zoom,cx,cy,placing; bool right; string phase="ready"; List<Tower> towers=new List<Tower>(); Tower panel; bool front=true;
  public List<string> Errors=new List<string>(); public List<string> Results=new List<string>(); public int Done; double jumpT=-9,placedJump; public List<double> Jumps=new List<double>(); public double LastClick; public double BuiltAt; bool locked=true; int spd; string dlg=""; double prog; public int Tickets; int spent; double Speed{get{return locked?1:o.Speeds[spd];}}
  public Game(Opt opt,int seed){o=opt;rnd=new Random(seed);yaw=seenYaw=opt.StartYaw*opt.Deg;money=shown=1150; if(o.Midway){Begin();money=9000;towers.Add(new Tower{Type=3,X=1291,Y=1594,Level=2});towers.Add(new Tower{Type=3,X=1377,Y=1620,Level=1});pitch=600;zoom=20;yaw=0;}}
  double T{get{return sw.Elapsed.TotalSeconds;}}
  double lastIn; void Inp(double s,Action a){lastIn=Math.Max(lastIn+0.0001,T+s+Math.Min(o.Lag,0.15)*rnd.NextDouble());later.Add(new KeyValuePair<double,Action>(lastIn,a));}
  void Later(double s,Action a){later.Add(new KeyValuePair<double,Action>(T+s+o.Lag*rnd.NextDouble(),a));}
  bool Lost(){return rnd.NextDouble()<o.Drop;}
  void Begin(){phase="play";matchT=T;BuiltAt=0;prog=0;}
  void Dialog(int x,int y){ if(dlg=="robux"){ if(In(x,y,1400,700,2440,1560))Errors.Add("KLIK DO NAKUPU"); return; } if(dlg=="jine"){ if(In(x,y,1700,1000,2130,1360))Errors.Add("klik do neznameho okna"); return; } if(In(x,y,1792,1186,2038,1258)){ if(o.OtherText)Errors.Add("Confirm u jineho textu"); if(o.Robux){dlg="robux";return;} if(o.NoTicket)return; dlg="";spent++;Tickets++; if(spent>1)Errors.Add("vic tiketu za zapas"); Later(0.6,()=>{locked=false;spd=0;}); } else if(In(x,y,1792,1266,2038,1336))dlg=""; }
  void Tick(){
    double t=T,dt=t-lastT;lastT=t;
    while(true){ int b=-1; for(int i=0;i<later.Count;i++) if(later[i].Key<=t&&(b<0||later[i].Key<later[b].Key))b=i; if(b<0)break; var a=later[b].Value;later.RemoveAt(b);a(); }
    if(phase=="play"){ money+=o.Income*dt*Speed; prog+=dt*Speed; if(BuiltAt==0&&Complete())BuiltAt=t-matchT; if(prog>o.MatchSec)End(); }
    shown+=(money-shown)*Math.Min(1,dt*4); if(Math.Abs(shown-money)<3)shown=money;
    if(o.Switch){ double c=t%17; front=!(c>9&&c<11); }
  }
  bool Complete(){ return towers.Count==7 && string.Join(",",towers.Select(w=>w.Type+":"+w.Level))=="3:2,3:2,3:2,2:0,1:0,4:0,5:1"; }
  void End(){ phase="end0"; panel=null; placing=0; double sp=Speed; string s=string.Join(" ",towers.Select(w=>w.Type+":"+w.Level));
    int[][] P={new[]{1291,1594},new[]{1377,1620},new[]{1467,1648},new[]{1635,1386},new[]{1385,1050},new[]{1375,1256},new[]{2349,1724}};
    bool pos=towers.Count<=7; for(int i=0;i<towers.Count&&pos;i++) pos=Math.Abs(towers[i].X-P[i][0])<3&&Math.Abs(towers[i].Y-P[i][1])<3;
    Results.Add((Complete()&&pos?"OK za "+BuiltAt.ToString("0")+" s":"NEDOKONCENO ("+s+")"+(pos?"":" SPATNE MISTO"))+", rychlost "+sp+"x, tiketu "+spent);
    Later(1,()=>phase="end"); }
  // ---- vstup
  public void MoveSmooth(int x,int y){MoveExact(x,y);}
  int osx=-1,osy=-1,prevx,prevy; double moveT=-9; // skutecna aplikace pri stejnem miste zadny pohyb neposle
  public void MoveExact(int x,int y){lock(L){Tick();if(right||(osx==x&&osy==y))return;osx=x;osy=y;moveT=T;Inp(0.02,()=>{prevx=cx;prevy=cy;cx=x;cy=y;});}}
  public void MoveBy(int dx,int dy){lock(L){Tick();if(!right){Errors.Add("otaceni bez praveho tlacitka");return;} yaw+=dx*o.Deg;pitch=Math.Max(-100,Math.Min(255,pitch+dy)); double y=yaw;Inp(0.03,()=>seenYaw=y);}}
  public void Wheel(int d,bool h){lock(L){Tick();if(!Lost()){zoom=Math.Max(0,Math.Min(8,zoom-d/120));wheelT=T;}}}
  public void Button(int b,bool down){lock(L){Tick(); if(b==1){right=down;return;} if(!down||Lost())return; bool miss=T-moveT<0.03&&rnd.NextDouble()<o.Stale; Inp(0.02,()=>{ if(miss){cx=prevx;cy=prevy;} Click(); });}}
  static bool In(int x,int y,int a,int b,int c,int d){return x>=a&&x<=c&&y>=b&&y<=d;}
  void Click(){ int x=cx,y=cy;
    if(dlg!=""){ Dialog(x,y); return; }
    if((phase=="ready"||phase=="play")&&placing==0&&In(x,y,1514,2046,1596,2132)){ if(locked)Later(0.15,()=>{dlg=o.OtherWindow?"jine":"odemknout";}); else if(!o.OnlyInMatch||phase=="play")Later(0.1,()=>spd=(spd+1)%o.Speeds.Length); return; }
    if(phase=="ready"){ if(In(x,y,1880,280,2250,460))Later(0.3,Begin); return; }
    if(phase=="end"){ if(In(x,y,1920,1590,2520,1720)){phase="restart";Later(2.1,()=>{phase="wait";towers.Clear();money=shown=1150;Done++;locked=true;spd=0;spent=0;Later(3,()=>phase="ready");});} else if(In(x,y,1300,1590,1900,1720))Errors.Add("odchod do lobby"); else if(In(x,y,1680,1740,2180,1850))Errors.Add("restart vlny"); return; }
    if(phase!="play")return;
    if(placing!=0){ int ty=placing; if(T-jumpT<1)Errors.Add("stavi ve skoku"); if(CamError()>0.6){Errors.Add("stavi pri spatne kamere "+CamError());} if(money<Price[ty]||towers.Exists(w=>Math.Abs(w.X-x)+Math.Abs(w.Y-y)<40))return; placing=0; money-=Price[ty]; var n=new Tower{Type=ty,X=x,Y=y}; Later(0.1,()=>towers.Add(n)); Later(0.5,()=>{if(phase=="play")panel=n;}); return; }
    if(panel!=null&&In(x,y,1270,1490,2400,1980)){ if(In(x,y,1500,1900,1860,1980)){Errors.Add("prodana vez");towers.Remove(panel);panel=null;} return; }
    var hit=towers.FirstOrDefault(w=>Math.Abs(w.X-x)<35&&Math.Abs(w.Y-y)<35); Later(0.1,()=>panel=hit); }
  public void Key(int vk,int sc,bool e,bool down){lock(L){Tick(); if(!down||Lost()||phase!="play"||dlg!="")return; Inp(0.03,()=>{ if(phase!="play")return;
      if(vk==32){ if(placing!=0)Errors.Add("skok pri pokladani"); jumpT=T; Jumps.Add(T); } else if(vk>=49&&vk<=53)placing=vk-48; else if(vk==81)placing=0; else if(vk==88)Errors.Add("X");
      else if(vk==69&&panel!=null){var u=Up[panel.Type]; if(panel.Level<u.Length&&money>=u[panel.Level]){money-=u[panel.Level];var p=panel;Later(0.15,()=>p.Level++);}} });}}
  public void Char(char c){Errors.Add("text");} public bool ModifiersHeld{get{return false;}} public void ReleaseModifiers(){}
  // ---- obrazovka
  bool Over{get{return In(cx,cy,1514,2046,1596,2132);}}
  double CamError(){ if(dlg!="")return 99; double e=Math.Abs(((seenYaw%360)+540)%360-180); return o.WrongMap||T-jumpT<0.9?99:pitch<255||zoom<8?99:e; }
  public bool? Contains(int x,int y,int w,int h,int c,int tol){lock(L){Tick(); if(o.BadColor&&(c==0x29DA43||c==0x29E800))return false;
      if(c==0x3EBA65)return !locked&&dlg==""&&!Over; if(dlg!=""&&!(dlg=="robux"&&c==0x29E800))return false; if(c==0x29E800)return phase=="ready"; if(c==0x29DA43)return phase=="end"||phase=="restart"||(phase=="end0"); if(c==0xFF3A3E)return panel!=null;
      if(c==0x2A7D44){ if(panel==null)return false; var u=Up[panel.Type]; return panel.Level<u.Length&&money>=u[panel.Level]; } throw new Exception("neznama barva"); }}
  public int? ReadNumber(int x,int y,int w,int h){lock(L){Tick(); if(dlg!=""||o.NoNumbers||rnd.NextDouble()<0.05)return null; if(phase.StartsWith("end")||phase=="restart")return null;
      if(y==2036)return o.NoMoney?(int?)null:(int)shown; if(y==2092)return towers.Count; if(y==1812)return panel==null?(int?)null:panel.Level; throw new Exception("neznama oblast"); }}
  static readonly double[] A={0,.1,.18,.36,.5,.72,1,1.5,3,6},V={99.7,92.4,81.4,61.2,51.6,40,32.5,26.8,7.2,5};
  public double? Similarity(int x,int y,int w,int h,ImagePattern p){lock(L){Tick(); if(x==1524)return dlg==""&&!Over&&!locked?(Speed==2?95:55):22; if(w==300)return dlg=="odemknout"?(o.OtherText?25:85):5; if(x==1716)return dlg=="odemknout"?96:13; if(x==2020)return phase=="end"?95:20; if(x!=2820)throw new Exception("neznamy obrazek"); double e=CamError(); if(e>6||T-wheelT<0.6)return 20; int i=1; while(e>A[i])i++; return V[i-1]+(V[i]-V[i-1])*(e-A[i-1])/(A[i]-A[i-1]); }}
  public string FrontApp(){lock(L){Tick();return front?"RobloxPlayerBeta":"chrome";}}
}
static class P {
  static int a_max=0; static void Main(string[] a){ if(a.Length>2)a_max=int.Parse(a[2]);
    var m=Storage.Import(a[0]); string dir=a[1];
    var all=new List<Opt>{ new Opt{Name="dva zapasy, 1-1.5-2x",MatchSec=52,StartYaw=-7,Matches=2}, new Opt{Name="jen 1x a 2x",Speeds=new double[]{1,2},MatchSec=80,Matches=1}, new Opt{Name="prepnout jde az v zapase",OnlyInMatch=true,MatchSec=80,Matches=1}, new Opt{Name="15 % kliku se ztrati",Drop=0.15,MatchSec=110,Matches=1}, new Opt{Name="zpozdeni",Drop=0.05,Lag=0.5,MatchSec=110,Matches=1},
      new Opt{Name="skutecne prijmy",Income=200,MatchSec=100,Matches=1}, new Opt{Name="spusteno uprostred",Midway=true,MatchSec=70,Matches=1}, new Opt{Name="zadne cislo nejde precist",NoNumbers=true,MatchSec=170,Matches=1}, new Opt{Name="prepinani do jineho okna",Switch=true,MatchSec=90,Matches=1}, new Opt{Name="dosly tikety, stejne okno",NoTicket=true,MatchSec=45,Matches=1}, new Opt{Name="dosly tikety, nabidka Robuxu",Robux=true,MatchSec=45,Matches=1,MaxSec=60}, new Opt{Name="hra prehledne posledni pohyb A",Stale=0.5,MatchSec=70,Matches=1}, new Opt{Name="hra prehledne posledni pohyb B",Stale=0.5,MatchSec=70,Matches=1}, new Opt{Name="hra prehledne posledni pohyb C",Stale=1,MatchSec=70,Matches=1}, new Opt{Name="okno s jinou cenou",OtherText=true,MatchSec=45,Matches=1,MaxSec=60}, new Opt{Name="dosly tikety, jine okno",OtherWindow=true,MatchSec=45,Matches=1,MaxSec=60} };
    if(a.Length>3) all=all.Where(q=>q.Name.Contains(a[3])).ToList();
    var th=all.Select((opt,i)=>{ var t=new Thread(()=>Run(m,opt,i,dir)); t.Start(); return t; }).ToList(); foreach(var t in th)t.Join(); }
  static void Run(Macro m,Opt o,int seed,string dir){
    var g=new Game(o,seed+1); var pl=new Player(g,g); var log=new List<string>(); var sw=Stopwatch.StartNew(); PlayResult end=null; int last=0;
    pl.Traced+=s=>{lock(log)log.Add(sw.Elapsed.TotalSeconds.ToString("0.0")+" "+s);}; pl.StepStarted+=(r,i)=>last=i; pl.Finished+=r=>end=r;
    pl.Start(new PlayRequest{Actions=m.Actions,Repeat=0,RepeatPause=m.RepeatPause,Speed=1,OnlyIn=m.OnlyIn});
    if(a_max>0)o.MaxSec=a_max; while(end==null&&g.Done<o.Matches&&sw.Elapsed.TotalSeconds<o.MaxSec)Thread.Sleep(100);
    double tt=sw.Elapsed.TotalSeconds; pl.Stop(); while(end==null)Thread.Sleep(20);
    File.WriteAllLines(Path.Combine(dir,"log"+seed+".txt"),log);
    lock(typeof(P))Console.WriteLine("{0,-34} {1,4:0} s  {2}{3}{4}",o.Name,tt,(g.Done<o.Matches?"RESTART NEPROBEHL ("+g.Done+") ":"")+string.Join(" | ",g.Results)+"  skoky: "+string.Join(", ",g.Jumps.Zip(g.Jumps.Skip(1),(q,w)=>(w-q).ToString("0")))+" s",g.Errors.Count>0?"  CHYBY: "+string.Join(", ",g.Errors.Distinct().Take(4)):"",end.Outcome!=PlayOutcome.Stopped?"  -> "+end.Outcome+" krok "+(end.Step+1)+": "+m.Actions[end.Step].Note+" / "+end.Error:""); }
}
