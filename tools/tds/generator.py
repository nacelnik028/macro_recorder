# Sestavi makro "TDS – Unknown Garden" z hodnot zmerenych na videu.
#   python tools/tds/generator.py vystup.makro        hra na 2x, kazdy zapas stoji 1 Timescale Ticket
#   python tools/tds/generator.py vystup.makro bez    hra na 1x, rychlosti ani tiketu se nedotkne
# Souradnice jsou body obrazovky 3840x2160 (= 2x body videa 1920x1080). Oblasti obrazku (GARDEN, BTN, SPD, DLG, TXT)
# jsou v bodech videa, na obrazovku je prepocita image(). Potrebuje Python s balickem Pillow.
import sys,json,io,base64,os,re
from PIL import Image
if len(sys.argv)<2: sys.exit('Chybi vystupni soubor: python generator.py vystup.makro [bez]')
TADY=os.path.dirname(os.path.abspath(__file__)); out=sys.argv[1]
TIKETY='bez' not in sys.argv[2:]  # bez = na rychlost vubec nesahat, hrat na 1x
src=open(os.path.join(TADY,'..','..','src','Models.cs'),encoding='utf-8').read()
en=dict((k,int(v)) for k,v in re.findall(r'(\w+) = (\d+)',src[src.index('enum ActionKind'):src.index('}',src.index('enum ActionKind'))]))
MOVE,DOWN,UP,CLICK,WHEEL,KEY,WAIT,COLOR,TURN,NUMBER,IMAGE,LABEL,JUMP=[en[n] for n in 'Move MouseDown MouseUp Click Wheel KeyPress Wait WaitColor Turn WaitNumber WaitImage Label Jump'.split()]
A=[]
def add(k,**f):
    d={'k':k}; d.update({a:b for a,b in f.items() if b not in (None,0,False,'')}); A.append(d)
def label(t): add(LABEL,t=t)
def jump(t,limit=0,d=0): add(JUMP,th=t,li=limit,d=d)
def crop(jmeno,box):
    # vyrez z videa zmenseny na delsi stranu 160 bodu, tak ho uklada i sama Makra
    x,y,w,h=box; m=max(w,h); size=(round(160*w/m),round(160*h/m)); src=Image.open(os.path.join(TADY,'obrazky',jmeno+'.png')).convert('RGB')
    assert src.size==(w,h),'obrazek %s ma jinou velikost nez jeho oblast'%jmeno
    b=io.BytesIO(); src.resize(size,Image.BOX).save(b,'PNG',optimize=True); return base64.b64encode(b.getvalue()).decode()
def color(p,c,tol,to,n,**f): add(COLOR,x=p[0],y=p[1],c=c,tol=tol,to=to,n=n,**f)
def number(r,v,to,n,**f): add(NUMBER,x=r[0],y=r[1],rw=r[2],rh=r[3],v=v,to=to,n=n,**f)
def image(box,im,mt,to,n,**f): add(IMAGE,x=box[0]*2,y=box[1]*2,rw=box[2]*2,rh=box[3]*2,im=im,mt=mt,to=to,n=n,**f)
def click(p,d=0,n='',h=90,najet=True):
    # hra o miste kurzoru vi jen z pohybu mysi: vzdycky na misto prijet a chvili pockat, jinak klik padne jinam
    if najet:
        add(MOVE,d=d,p=[{'t':0,'x':p[0]-18,'y':p[1]-12},{'t':40,'x':p[0]-6,'y':p[1]-4},{'t':40,'x':p[0],'y':p[1]}]); d=130
    add(CLICK,x=p[0],y=p[1],h=h,d=d,n=n)
SC={'1':(49,2),'2':(50,3),'3':(51,4),'4':(52,5),'5':(53,6),'Q':(81,16),'E':(69,18),' ':(32,57)}
def key(c,d=0,n='',dr=0): add(KEY,vk=SC[c][0],sc=SC[c][1],h=100,d=d,n=n,dr=dr)
def turn(dx,dy,times=1,t=8,d=0,n=''): add(TURN,p=[{'t':0 if times==1 else t,'x':dx,'y':dy} for _ in range(times)],d=d,n=n)

MONEY=(2280,2036,180,56); COUNT=(2280,2092,120,48); LEVEL=(1540,1812,60,36)
READY=((1940,344),0x29E800,45); READY_CLICK=(2020,367)
RESTART=((1950,1612),0x29DA43,35); RESTART_CLICK=((2385,1622),(2215,1676),(2060,1690))
PANEL=((1840,1950),0xFF3A3E,30); UPG=((2200,1550),0x2A7D44,24)
HOLD=(1933,761)
GARDEN=(1410,430,300,190); garden=crop('zacatek_mapy',GARDEN)
BTN=(1010,795,230,62); btn=crop('restart_match',BTN)
END='Konec zápasu'
SPD=(762,1026,36,44); x2=crop('rychlost_2x',SPD); SPD_CLICK=(1556,2092); UNLOCKED=((1528,2100),0x3EBA65,30)
DLG=(858,508,204,66); dlg=crop('okno_odemknout',DLG); TXT=(860,551,150,20); txt=crop('text_1_tiket',TXT); CONFIRM=(1914,1224); CANCEL=(1914,1302)
def away(d=150): add(MOVE,d=d,p=[{'t':0,'x':HOLD[0],'y':HOLD[1]}])
def switch(lbl,done,limit):
    # klikat na tlacitko, dokud neukazuje x2; zamceneho se to nedotkne
    label(lbl)
    image(SPD,x2,74,300,'hra jede na 2×',th=done)
    color(*UNLOCKED,400,'rychlost je odemčená',el=done)
    click(SPD_CLICK,100,'přepnout rychlost')
    away()
    image(SPD,x2,74,1500,'hra jede na 2×',th=done)
    jump(lbl,limit)
    jump(done)
# veze: jmeno, klavesa, misto, cena, ceny vylepseni, kam kliknout pro zavreni panelu
T=[('Shotgunner','3',(1291,1594),1500,(750,1500),(1576,1384)),
   ('Shotgunner','3',(1377,1620),1500,(750,1500),(1667,1138)),
   ('Shotgunner','3',(1467,1648),1500,(750,1500),(1483,1414)),
   ('Military Base','2',(1635,1386),1400,(),(1623,1239)),
   ('Crook Boss','1',(1385,1050),2250,(),(1379,1159)),
   ('Scout','4',(1375,1256),250,(),(1497,1141)),
   ('Minigunner','5',(2349,1724),1850,(350,),(2542,1576))]
name=lambda k: 'Věž %d – %s'%(k,T[k-1][0]) if k<=len(T) else 'Všechno stojí, čeká se na konec zápasu'

# ---- pravidla, ktera plati porad
color(*RESTART,0,'tlačítko Restart Match',wt=True,th=END)
image(BTN,btn,85,0,'tlačítko Restart Match',wt=True,th=END)

# ---- kamera
label('Kamera')
image(GARDEN,garden,65,1500,'kamera je jako ve videu',th='Zápas')
label('Kamera – sklopit a oddálit')
add(DOWN,b=1,x=HOLD[0],y=HOLD[1],d=100)
turn(0,10,60,8,80,'pohled úplně shora')
add(UP,b=1,x=HOLD[0],y=HOLD[1],d=150)
add(WHEEL,w=-2400,x=HOLD[0],y=HOLD[1]+5,d=200,n='úplně oddálit')
image(GARDEN,garden,80,1500,'kamera je jako ve videu',th='Zápas')
label('Kamera – najít směr')
add(DOWN,b=1,x=HOLD[0],y=HOLD[1],d=100)
add(WAIT,d=80)
turn(15,0,n='kousek zpátky, ať se směr najde na obě strany')
add(WAIT,d=250)
label('Kamera – otáčet')
image(GARDEN,garden,60,45,'správný směr',th='Kamera – doladit')
turn(-1,0)
jump('Kamera – otáčet',1500)
add(UP,b=1,x=HOLD[0],y=HOLD[1],d=100)
image(GARDEN,garden,65,3000,'kamera jako ve videu. Musíš stát na začátku mapy Unknown Garden a nehýbat se',st=True,th='Zápas')
label('Kamera – doladit')
image(GARDEN,garden,80,200,'přesný směr',th='Kamera – pustit')
turn(-1,0)
jump('Kamera – doladit',3)
label('Kamera – doladit zpět')
image(GARDEN,garden,80,200,'přesný směr',th='Kamera – pustit')
turn(1,0)
jump('Kamera – doladit zpět',16)
label('Kamera – stačí přibližně')
image(GARDEN,garden,65,200,'směr',th='Kamera – pustit')
turn(-1,0)
jump('Kamera – stačí přibližně',16)
label('Kamera – pustit')
add(UP,b=1,x=HOLD[0],y=HOLD[1],d=100)
add(WAIT,d=900)
image(GARDEN,garden,65,600,'kamera zůstala stát správně',th='Zápas')
jump('Kamera – najít směr',4)
image(GARDEN,garden,65,3000,'kamera jako ve videu. Zkontroluj, že se hra neseká a postava stojí na začátku mapy',st=True)

# ---- zacatek zapasu
label('Zápas')
color(*READY,5000,'tlačítko READY',th='Rychlost' if TIKETY else 'Zápas – READY')
number(COUNT,1,300,'věže už stojí',th='Rychlost – v zápase' if TIKETY else name(1))
jump('Zápas – READY')
def rychlost():
    label('Rychlost')
    away(0)
    image(SPD,x2,74,400,'hra už jede na 2×',th='Zápas – READY')
    color(*UNLOCKED,300,'rychlost je odemčená',th='Rychlost – přepnout')
    label('Rychlost – odemknout')
    click(SPD_CLICK,200,'zámek u rychlosti')
    image(DLG,dlg,75,2500,'okno Unlock Time Scale za 1 tiket',th='Rychlost – potvrdit')
    away()
    color(*UNLOCKED,300,'rychlost je odemčená',th='Rychlost – přepnout')
    color(*READY,300,'žádné okno nepřekáží',el='Rychlost – neznámé okno')
    jump('Rychlost – odemknout',3)
    jump('Rychlost – nejisté')
    label('Rychlost – neznámé okno')
    image(DLG,dlg,75,1500,'okno Unlock Time Scale za 1 tiket',th='Rychlost – potvrdit')
    color(*READY,3000,'tlačítko READY. Hra ukázala jiné okno než odemčení rychlosti za 1 tiket, možná došly tikety. Zavři ho a pusť makro znovu',st=True)
    jump('Zápas – READY')
    label('Rychlost – potvrdit')
    for o in (0,-1,1,-2,2,-3,3,4):  # text je na stred, s poctem tiketu se posune
        image((TXT[0]+o,)+TXT[1:],txt,60,500 if o==0 else 60,'odemčení stojí 1 Timescale Ticket',th='Rychlost – Confirm')
    image(TXT,txt,60,1000,'text „for 1 Timescale Ticket“. Okno teď chce něco jiného než 1 tiket, zavři ho a pusť makro znovu',st=True)
    label('Rychlost – Confirm')
    click(CONFIRM,350,'Confirm, stojí 1 tiket')
    away()
    color(*UNLOCKED,4000,'rychlost se odemkla',th='Rychlost – přepnout')
    image(DLG,dlg,75,300,'okno je pořád otevřené',el='Rychlost – nejisté')
    jump('Rychlost – potvrdit',2)
    label('Rychlost – zrušit okno')
    click(CANCEL,200,'Cancel, tikety asi došly, hraje se na 1×')
    away()
    image(DLG,dlg,75,1500,'okno zmizelo',wg=True,th='Zápas – READY')
    jump('Rychlost – zrušit okno',3)
    jump('Zápas – READY')
    label('Rychlost – nejisté')
    color(*UNLOCKED,5000,'odemčená rychlost. Hra ji neodemkla, možná došly tikety. Zavři okno, které hra ukázala, a pusť makro znovu',st=True)
    switch('Rychlost – přepnout','Zápas – READY',3)
if TIKETY: rychlost()
label('Zápas – READY')
click(READY_CLICK,500,'READY')
color(*READY,2500,'READY zmizelo',wg=True,th='Rychlost – v zápase' if TIKETY else name(1))
jump('Zápas – READY',10)
if TIKETY: switch('Rychlost – v zápase',name(1),6)

# ---- veze
for i,(nm,kc,pos,price,ups,close) in enumerate(T):
    k=i+1; n=name(k); built=n+' stojí'; shut=n+', zavřít panel'
    label(n)
    if k<len(T): number(COUNT,k+1,200,'další věž už stojí',th=name(k+1))
    number(COUNT,k,200,'věž už stojí',th=built)
    number(MONEY,0,2500,'jdou peníze přečíst? Když ne, zkusit to naslepo',el=n+', postavit')
    number(MONEY,price,20000,'peníze na %s'%nm,el=n+', čekání')
    label(n+', postavit')
    key(kc,250,nm)
    add(MOVE,d=300,p=[{'t':0,'x':pos[0]-40,'y':pos[1]-24},{'t':60,'x':pos[0]-10,'y':pos[1]-6},{'t':60,'x':pos[0],'y':pos[1]}])
    click(pos,300,'postavit %s'%nm,najet=False)
    color(*PANEL,2500,'panel věže se otevřel',th=built)
    number(COUNT,k,500,'věž stojí',th=built)
    key('Q',0,'zrušit pokládání')
    add(WAIT,d=300)
    jump(n,5)
    jump('Kamera',2)
    jump(n)
    label(n+', čekání')
    key(' ',0,'skok, ať nejsi AFK',2000)
    add(WAIT,d=1500,n='doskočit')
    jump(n,8)
    jump(n+', postavit')
    label(built)
    for L,cost in enumerate(ups,1):
        me='%s, vylepšení %d'%(n,L); nxt='%s, vylepšení %d'%(n,L+1) if L<len(ups) else shut; op='%s, otevřít panel %d'%(n,L)
        label(me)
        color(*PANEL,1500,'panel věže je otevřený',el=op)
        number(LEVEL,L,200,'vylepšení už je koupené',th=nxt)
        color(*UPG,20000,'%d $ na vylepšení'%cost,el=me)
        key('E',100,'vylepšit')
        number(LEVEL,L,3000,'úroveň %d'%L,th=nxt)
        number(LEVEL,0,400,'jde úroveň přečíst? Když ne, brát vylepšení jako koupené',el=nxt)
        jump(me,3)
        jump(nxt)
        label(op)
        for dx,dy in ((0,0),(-20,-14),(16,-24)):
            click((pos[0]+dx,pos[1]+dy),200,'kliknout na věž')
            color(*PANEL,1200,'panel věže se otevřel',th=me)
        jump(me,4)
    label(shut)
    color(*PANEL,1200,'panel věže je otevřený')
    label(shut+' (klik)')
    click(close,200,'kliknout vedle')
    color(*PANEL,1200,'panel zmizel',wg=True,th=name(k+1))
    jump(shut+' (klik)',4)

# ---- konec zapasu
label(name(len(T)+1))
key(' ',25000,'skok, ať nejsi AFK',45000)
jump(name(len(T)+1),150)
color(*RESTART,60000,'konec zápasu',st=True)
label(END)
color(*RESTART,3000,'tlačítko Restart Match')
add(WAIT,d=1200)
for p in RESTART_CLICK:
    click(p,0,'Restart Match')
    color(*RESTART,9000,'Restart Match zmizelo',wg=True,th='Nový zápas')
jump(END,5)
color(*RESTART,5000,'tlačítko Restart Match po kliknutí zmizí',wg=True,st=True)
label('Nový zápas')
color(*READY,30000,'nové tlačítko READY')
m={'actions':A,'created':'/Date(1798376186000+0100)/' if TIKETY else '/Date(1798383900000+0100)/','id':'7d5c0b6e4f2a4c0f9a3b1e58d2c7a641' if TIKETY else 'b36f19c2a07e4d58935c6be1f4d08a72','name':'TDS – Unknown Garden' if TIKETY else 'TDS – Unknown Garden bez tiketů','repeat':40,'speed':1,'rp':500,'win':'RobloxPlayerBeta'}
json.dump(m,open(out,'w',encoding='utf-8'),ensure_ascii=False)
labels=[a['t'] for a in A if a['k']==LABEL]; assert len(labels)==len(set(l.lower() for l in labels))
for a in A:
    for t in (a.get('th'),a.get('el')): assert t is None or t in labels,t
print(len(A),'kroku,',len(labels),'znacek, soubor',len(json.dumps(m)),'B')
