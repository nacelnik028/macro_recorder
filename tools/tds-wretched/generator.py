# Sestavi makro "TDS – Wretched Front" z hodnot zmerenych na videu.
#   python tools/tds-wretched/generator.py vystup.makro
#   python tools/tds-wretched/generator.py --vyrezy slozka-se-snimky     znovu vyrizne obrazky (snimky 3840x2160, 2 za sekundu, 00001.jpg = zacatek)
# Vsechny souradnice jsou body obrazovky 3840x2160. Potrebuje Python s balickem Pillow.
import sys,json,io,base64,os,re
from PIL import Image
TADY=os.path.dirname(os.path.abspath(__file__)); OBR=os.path.join(TADY,'obrazky')

# obrazky: oblast na obrazovce, delsi strana predlohy, cas ve videu
VYREZY={'mapa':((640,560,700,900),320,13.0),       # kus mapy, kde nikdy nestoji vez ani nejde nepritel
        'zacatek':((1500,440,840,300),160,1.0),    # brana za postavou hned po vstupu do mapy
        'restart':((1960,1604,500,104),160,452.0), # napis Restart Match
        'slot1':((1634,2040,92,92),160,13.0),'slot2':((1754,2040,92,92),160,13.0),
        'slot3':((1874,2040,92,92),160,13.0),'slot4':((1994,2040,92,92),160,13.0)}
if len(sys.argv)<2: sys.exit('Chybi vystupni soubor: python generator.py vystup.makro')
if sys.argv[1]=='--vyrezy':
    os.makedirs(OBR,exist_ok=True)
    for jmeno,((x,y,w,h),strana,cas) in VYREZY.items():
        im=Image.open(os.path.join(sys.argv[2],'%05d.jpg'%(cas*2+1))).convert('RGB'); assert im.size==(3840,2160)
        k=min(1,strana/max(w,h)); im.crop((x,y,x+w,y+h)).resize((round(w*k),round(h*k)),Image.BOX).save(os.path.join(OBR,jmeno+'.png'),optimize=True)
    sys.exit()
src=open(os.path.join(TADY,'..','..','src','Models.cs'),encoding='utf-8').read()
en=dict((k,int(v)) for k,v in re.findall(r'(\w+) = (\d+)',src[src.index('enum ActionKind'):src.index('}',src.index('enum ActionKind'))]))
MOVE,DOWN,UP,CLICK,WHEEL,KEY,WAIT,COLOR,TURN,NUMBER,IMAGE,LABEL,JUMP,ALIGN=[en[n] for n in 'Move MouseDown MouseUp Click Wheel KeyPress Wait WaitColor Turn WaitNumber WaitImage Label Jump Align'.split()]

A=[]
def add(k,**f):
    d={'k':k}; d.update({a:b for a,b in f.items() if b not in (None,0,False,'')}); A.append(d)
def label(t): add(LABEL,t=t)
def jump(t,limit=0): add(JUMP,th=t,li=limit)
def wait(ms,n=''): add(WAIT,d=ms,n=n)
def color(p,to,n,**f): add(COLOR,x=p[0],y=p[1],c=p[2],tol=p[3],to=to,n=n,**f)
def number(r,v,to,n,**f): add(NUMBER,x=r[0],y=r[1],rw=r[2],rh=r[3],v=v,to=to,n=n,**f)
def picture(k,jmeno,mt,to,n,**f):
    (x,y,w,h)=VYREZY[jmeno][0]; im=base64.b64encode(open(os.path.join(OBR,jmeno+'.png'),'rb').read()).decode()
    add(k,x=x,y=y,rw=w,rh=h,im=im,mt=mt,to=to,n=n,**f)
def image(*a,**f): picture(IMAGE,*a,**f)
def align(tol,to,n,**f): picture(ALIGN,'mapa',60,to,n,tol=tol,**f)
SC={'1':(49,2),'2':(50,3),'3':(51,4),'4':(52,5),'Q':(81,16),'E':(69,18),'S':(83,31),'D':(68,32),' ':(32,57)}
def key(c,n='',d=0,h=100,dr=0): add(KEY,vk=SC[c][0],sc=SC[c][1],h=h,d=d,n=n,dr=dr)
# Kam se nesmi kliknout, at je na obrazovce cokoli: Return To Lobby, Restart Wave, zamek rychlosti (tiket), Sell.
ZAKAZ={'Return To Lobby':(1362,1593,1914,1718),'Restart Wave':(1678,1745,2179,1851),'zamek rychlosti':(1500,2030,1610,2140),'Sell':(1505,1895,1860,1965)}
def najet(p,d=0):
    # hra o miste kurzoru vi jen z pohybu mysi: na misto dojet malymi pohyby a chvili pockat, jinak klik padne jinam
    add(MOVE,d=d,p=[{'t':0,'x':p[0]-24,'y':p[1]-16},{'t':40,'x':p[0]-8,'y':p[1]-6},{'t':40,'x':p[0]-3,'y':p[1]-2},{'t':40,'x':p[0],'y':p[1]}])
def bezpecne(p,n):
    for co,(x1,y1,x2,y2) in ZAKAZ.items():
        assert not (x1<=p[0]<=x2 and y1<=p[1]<=y2),'%s: klik %s je v miste "%s"'%(n,p,co)
def hra(): color(HRA,60000,'hra. Peníze dole minutu nejsou vidět, hra se možná odpojila nebo ji něco zakrývá',st=True)
def click(p,n,d=130):
    # Bez viditelne hry se nikam neklika, pres ni muze byt cizi okno. Kontrola je az po dojeti mysi schvalne:
    # po ni se pauza pred klikem pocita znovu, takze ji nezkrati, kdyz se pocitac na chvili zasekne.
    bezpecne(p,n); najet(p); hra(); add(CLICK,x=p[0],y=p[1],h=90,d=d,n=n)

# ---- zmereno na videu (kontrola: kontrola.ps1)
MONEY=(2280,2036,180,56); COUNT=(2280,2092,120,48); LEVEL=(1540,1812,60,36)
HRA=(2244,2058,0x6EB918,30)            # bankovka u penez. Kdyz ji prekryje okno nebo hra spadne, barva nesedi
READY=(1940,344,0x29E800,45); READY_KLIK=((2150,344),(2100,330),(2195,352))
RESTART=(2217,1606,0x39FF47,30); RESTART_KLIK=((2223,1640),(2120,1690),(2330,1650))
PANEL=(1840,1950,0xFF3A3E,30)          # tlacitko Sell
UPG=(2200,1550,0x2A7D44,24)            # zelene vylepseni = penize staci
VEDLE=((2160,1230),(2132,1269),(2240,1208)) # prazdna zem, klik sem zavre panel
STRANOU=(2700,900)                     # kam odlozit mys
AFK_CEKANI=14; ODCHYLKA=8

# ---- veze v poradi z videa: jmeno, slot, misto
V={}
# Farma E stoji mezi tlacitky z konce zapasu (Return To Lobby a Restart Wave), smi se na ni uhybat jen do stran
def vedle(z,posuny): return [(dx+dy,0) for dx,dy in posuny] if z=='E' else posuny
def vez(z,jmeno,slot,x,y): V[z]=(jmeno,slot,(x,y))
for z,x,y in (('A',2424,1508),('B',2267,1512),('C',2123,1522),('D',1851,1540),('E',1843,1731),('F',1848,1383),('G',2046,1656),('H',2487,1358),('I',2578,1469)): vez(z,'Farma '+z,'1',x,y)
vez('BO','Boomerang','2',1989,924)
for i,(x,y) in enumerate(((1770,1294),(1595,1298),(1686,1218)),1): vez('CB%d'%i,'Crook Boss %d'%i,'3',x,y)
for i,(x,y) in enumerate(((2081,974),(1878,970),(1795,902),(1729,992),(2084,867),(2196,959)),1): vez('MG%d'%i,'Minigunner %d'%i,'4',x,y)
CENA={'1':300,'2':550,'3':2250,'4':1850}
UROVEN={'1':(200,600,1250),'2':(400,750,2500,7000),'3':(1500,2750,14000),'4':(350,1500,6500)}
# + = postavit a hned vylepsit na uvedenou uroven, = znamena vylepsit driv postavenou
PLAN='''A+1 B+1 READY C+1 D+1 E+1 BO+0 BO=1 A=2 B=2 C=2 D=2 E=2 F+1 F=2 G+2 BO=2 A=3 B=3 C=3 BO=3 H+3 CB1+2 I+3 BO=4
MG1+2 MG2+2 MG3+2 MG4+2 MG1=3 CB2+2 CB3+2 MG2=3 MG3=3 MG4=3 CB1=3 MG5+3 MG6+3'''.split()
OPS=[]; stoji=[]
for p in PLAN:
    if p=='READY': OPS.append(('READY',)); continue
    z,znak,L=re.match(r'(\w+)([+=])(\d)$',p).groups(); ma=max([o[2] for o in OPS if o[0]=='UP' and o[1]==z] or [0])
    if znak=='+': assert z not in stoji; stoji.append(z); OPS.append(('VEZ',z,len(stoji)))
    for l in range(ma+1,int(L)+1): OPS.append(('UP',z,l))
assert sorted(stoji)==sorted(V)
VSE='Všechno stojí, čeká se na konec zápasu'
def nazev(i):
    if i>=len(OPS): return VSE
    o=OPS[i]
    return 'READY' if o[0]=='READY' else 'Věž %d – %s'%(o[2],V[o[1]][0]) if o[0]=='VEZ' else '%s na úroveň %d'%(V[o[1]][0],o[2])
KONEC='Konec zápasu'
def cekani(me,znovu):
    # delsi cekani na penize: hra musi byt porad videt, obcas skok kvuli AFK (nikdy s vezi v ruce)
    label(me+', čekání')
    hra()
    key(' ','skok, ať nejsi AFK',dr=4000)
    wait(1500,'doskočit')
    jump(znovu,AFK_CEKANI)

# ---- pravidlo, ktere plati porad
color(RESTART,0,'tlačítko Restart Match',wt=True,th=KONEC)

# ---- poloha postavy
label('Kontrola hry')
color(HRA,20000,'hra TDS na celé obrazovce',st=True)
for i,n in enumerate(('Farm','Boomerang','Crook Boss','Minigunner'),1): image('slot%d'%i,70,6000,'%s ve slotu %d. Vyber ve hře stejné věže jako ve videu'%(n,i),st=True)
label('Poloha')
align(255,1500,'je vidět místo z videa?',th='Poloha – dorovnat',el='Poloha – začátek mapy')
label('Poloha – začátek mapy')
image('zacatek',58,5000,'začátek mapy?',el='Poloha – dorovnat')
label('Kamera')
najet((2028,1011),200)
add(DOWN,b=1,x=2028,y=1011,d=150)
add(TURN,p=[{'t':8,'x':0,'y':10} for _ in range(40)],d=80,n='pohled shora, dál už to nejde')
add(TURN,p=[{'t':8,'x':1,'y':0} for _ in range(2)],n='směr jako ve videu')
add(UP,b=1,x=2028,y=1011,d=150)
def oddalit():
    for i in range(12): add(WHEEL,w=-120,x=2028,y=1011,d=200 if i==0 else 25,n='úplně oddálit' if i==0 else '')
    wait(900)
oddalit()
label('Chůze na místo')
for c,h in (('S',2540),('D',207),('S',292),('D',356),('S',1148)): key(c,'jít na místo',d=450,h=h)
wait(800)
align(255,3000,'je vidět místo z videa?',th='Poloha – dorovnat',el='Chůze – dojít zbytek')
label('Chůze – dojít zbytek')  # neco chuzi prerusilo, chybi hlavne cesta dolu
key('S','dojít zbytek',h=350)
wait(300)
align(255,700,'je vidět místo z videa?',th='Poloha – dorovnat',el='Chůze – ještě kousek')
label('Chůze – ještě kousek')
jump('Chůze – dojít zbytek',9)
oddalit()
align(255,4000,'místo z videa. Postava nedošla, kam měla. Vrať se do lobby, vejdi do mapy znovu a pusť makro',st=True)
label('Poloha – dorovnat')
align(ODCHYLKA,25000,'postava na místě z videa. Pusť makro na začátku mapy hned po vstupu, nebo když už postava na místě stojí',st=True)

# ---- veze
label('Zápas')
def postavit(i):
    _,z,k=OPS[i]; jm,slot,pos=V[z]; n=nazev(i); hotovo=n+' stojí'; dal=nazev(i+1); cena=CENA[slot]
    pokracuje=OPS[i+1][0]=='UP' and OPS[i+1][1]==z
    label(n)
    number(COUNT,k,300,'věž už stojí',th=dal)
    number(MONEY,0,2500,'jdou peníze přečíst? Když ne, zkusit to naslepo',el=n+', postavit')
    number(MONEY,cena,18000,'%d $ na %s'%(cena,jm),el=n+', čekání')
    def zkusit(p,kam):
        bezpecne(p,kam)
        hra()
        key(slot,jm); najet(p,250); hra(); add(CLICK,x=p[0],y=p[1],h=90,d=200,n=kam)
        color(PANEL,2500,'panel nové věže',th=hotovo)
        number(COUNT,k,400,'věž stojí',th=hotovo)
        key('Q','zrušit pokládání')
        wait(350)
    label(n+', postavit')
    zkusit(pos,'postavit')
    click(pos,'nestojí tam už?')
    color(PANEL,900,'věž už stojí',th=hotovo)
    jump(n,2)
    label(n+', kousek vedle')
    for dx,dy in vedle(z,((0,-14),(14,0),(-14,0),(0,14))): zkusit((pos[0]+dx,pos[1]+dy),'postavit kousek vedle')
    jump(nazev(next(j for j in range(i+1,len(OPS)+1) if j==len(OPS) or OPS[j][1:2]!=(z,))))  # nejde postavit, hraje se dal bez ni
    cekani(n,n)
    jump(n+', postavit')
    label(hotovo)
    if not pokracuje: zavrit(hotovo,dal)
def zavrit(me,dal):
    label(me+', zavřít panel')
    color(PANEL,300,'panel je otevřený',el=dal)
    for i,p in enumerate(VEDLE):
        click(p,'kliknout vedle, panel se zavře')
        color(PANEL,1000,'panel zmizel',wg=True,th=dal)
    jump(me+', zavřít panel',2)
def vylepsit(i):
    _,z,L=OPS[i]; jm,slot,pos=V[z]; n=nazev(i); hotovo=n+', hotovo'; dal=nazev(i+1); cena=UROVEN[slot][L-1]
    pokracuje=i+1<len(OPS) and OPS[i+1][0]=='UP' and OPS[i+1][1]==z
    label(n)
    if OPS[i-1][1:2]==(z,): color(PANEL,700,'panel věže je otevřený',th=n+', koupit')
    label(n+', otevřít panel')
    for dx,dy in vedle(z,((0,0),(-20,-14),(16,24))):
        click((pos[0]+dx,pos[1]+dy),'kliknout na věž')
        color(PANEL,1200,'panel věže',th=n+', koupit')
    jump(n+', otevřít panel',1)
    jump(dal)  # vez tam nestoji
    label(n+', koupit')
    color(PANEL,500,'panel věže je otevřený',el=n+', otevřít panel')
    number(LEVEL,L,250,'vylepšení už je koupené',th=hotovo)
    color(UPG,18000,'%d $ na vylepšení'%cena,el=n+', čekání')
    key('E','vylepšit',d=60)
    number(LEVEL,L,3000,'úroveň %d'%L,th=hotovo)
    number(LEVEL,0,500,'jde úroveň přečíst? Když ne, brát vylepšení jako koupené',el=n+', bez čísla')
    jump(n+', koupit',4)
    jump(hotovo)
    label(n+', bez čísla')
    color(PANEL,500,'panel věže je otevřený',th=hotovo)
    jump(n+', otevřít panel',2)
    jump(hotovo)
    cekani(n,n+', koupit')
    label(hotovo)
    if not pokracuje: zavrit(n,dal)
def ready(i):
    dal=nazev(i+1)
    label('READY')
    color(READY,600,'tlačítko READY',el=dal)
    for p in READY_KLIK:
        click(p,'READY')
        color(READY,2500,'READY zmizelo',wg=True,th=dal)
    jump('READY',4)
    color(READY,5000,'tlačítko READY po kliknutí zmizí',wg=True,st=True)
for i,o in enumerate(OPS): {'READY':ready,'VEZ':postavit,'UP':vylepsit}[o[0]](i)

# ---- cekani na konec
label(VSE)
hra()
key(' ','skok, ať nejsi AFK',d=25000,dr=45000)
jump(VSE,40)
color(RESTART,60000,'konec zápasu',st=True)

# ---- konec zapasu
label(KONEC)
add(MOVE,p=[{'t':0,'x':STRANOU[0]-20,'y':STRANOU[1]},{'t':40,'x':STRANOU[0],'y':STRANOU[1]}],n='odjet myší z tlačítek')
color(RESTART,4000,'zelené tlačítko',el='Falešný poplach')
wait(1200)
image('restart',60,5000,'nápis Restart Match',el='Konec – nečitelné tlačítko')
for p in RESTART_KLIK:
    click(p,'Restart Match')
    color(RESTART,9000,'Restart Match zmizelo',wg=True,th='Nový zápas')
jump(KONEC,5)
label('Konec – nečitelné tlačítko')
color(RESTART,1000,'zelené tlačítko',el='Falešný poplach')
image('restart',60,20000,'nápis Restart Match. Hra na konci zápasu ukazuje něco jiného, klikni sám a pusť makro znovu',st=True)
jump(KONEC,2)
color(RESTART,5000,'tlačítko Restart Match po kliknutí zmizí',wg=True,st=True)
label('Falešný poplach')
jump('Zápas',20)
color(RESTART,1000,'konec zápasu',st=True)
label('Nový zápas')
color(READY,40000,'nové tlačítko READY',st=True)

m={'actions':A,'created':'/Date(1798398000000+0100)/','id':'c1f2a7d94b3e4f60a5d80e7b9c264813','name':'TDS – Wretched Front','repeat':0,'speed':1,'rp':500,'win':'RobloxPlayerBeta'}
json.dump(m,open(sys.argv[1],'w',encoding='utf-8'),ensure_ascii=False)
labels=[a['t'] for a in A if a['k']==LABEL]; assert len(labels)==len(set(l.lower() for l in labels)),[l for l in labels if labels.count(l)>1]
for a in A:
    for t in (a.get('th'),a.get('el')): assert t is None or t in labels,t
print(len(A),'kroku,',len(labels),'znacek,',len(stoji),'vezi,',sum(o[0]=='UP' for o in OPS),'vylepseni, soubor',len(json.dumps(m)),'B')
