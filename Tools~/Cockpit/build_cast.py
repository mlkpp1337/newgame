"""Build the road cast in metres, facing +Z. Feed the buffers to bake_cast.gd."""
from array import array
from math import sin, cos, sqrt, pi, copysign, exp
from pathlib import Path
import struct
from random import Random

OUT = Path(__file__).resolve().parents[1] / '.godot'
OUT.mkdir(exist_ok=True)
def add(a,b): return tuple(x+y for x,y in zip(a,b))
def sub(a,b): return tuple(x-y for x,y in zip(a,b))
def scale(v,k): return tuple(x*k for x in v)
def unit(v): return scale(v,1/max(1e-10,sqrt(sum(x*x for x in v))))
def cross(a,b):
    x,y,z=a; X,Y,Z=b
    return (y*Z-z*Y,z*X-x*Z,x*Y-y*X)
def signed(x,p): return copysign(abs(x)**p,x)
def smooth(t):
    t=min(1,max(0,t))
    return t*t*(3-2*t)

ink='191e23'; rubber='15171a'; strap='393738'; brass='c39b58'; piping='a69d84'
steel='718084'; leather='55392b'; reflector='e5ecdb'; black='090d13'

class Surface:
    def __init__(self):
        self.v=[]; self.n=[]; self.c=array('f'); self.uv=array('f')
        self.ids=array('i'); self.w=array('f'); self.idx=array('i')
    def patch(self,rows,material,joint,rough=.8,mask=0):
        start=len(self.v)
        count=len(rows[0])
        rgb=[(int(material[i:i+2],16)/255)**2.2 for i in (0,2,4)]
        for j,row in enumerate(rows):
            for i,p in enumerate(row):
                self.v.append(p); self.n.append((0,0,0))
                self.c.extend((*(complexion(p,rgb) if mask==3 else rgb),1))
                self.uv.extend((rough,mask))
                a,b,f=joint(p) if callable(joint) else (joint,0,0)
                self.ids.extend((a,b,0,0)); self.w.extend((1-f,f,0,0))
            if j==0: continue
            for i in range(count):
                r=start+(j-1)*count
                k,l=r+i,r+(i+1)%count
                for x,y,z in ((k,l,k+count),(l,l+count,k+count)):
                    normal=cross(sub(self.v[y],self.v[x]),sub(self.v[z],self.v[x]))
                    self.idx.extend((x,z,y))
                    for h in (x,y,z): self.n[h]=add(self.n[h],normal)
    def write(self,name):
        with (OUT/(name+'.cast')).open('wb') as f:
            for buf in (array('f',(c for p in self.v for c in p)),array('f',(c for p in self.n for c in unit(p))),
                        self.c,self.uv,self.ids,self.w,self.idx):
                f.write(struct.pack('<I',len(buf)*4)); buf.tofile(f)
        print(name,len(self.v),len(self.idx)//3)

def form(rows,color,joint,n=18,power=1,fold=0,rough=.8,mask=0,sculpt=None):
    rings=[]
    for y,x,z,w,d in rows:
        ring=[]
        for i in range(n):
            a=2*pi*i/n
            ripple=1+fold*(sin(6*a+12*y)+.5*cos(11*a-7*y)+.6*sin(5*a+37*y))
            point=(x+w*signed(sin(a),power)*ripple,y+fold*.28*sin(a*3+8*y),z+d*signed(cos(a),power)*ripple)
            ring.append(sculpt(point,a) if sculpt else point)
        rings.append(ring)
    geo.patch(rings,color,joint,rough,mask)

def puff(center,radii,color,joint,n=12,steps=8,power=1,rough=.76,mask=0):
    x,y,z=center; w,h,d=radii
    rows=[]
    for i in range(steps+1):
        t=(i/steps-.5)*(pi-.002)
        r=.00001 if i==0 or i==steps else cos(t)**power
        rows.append((y+h*signed(sin(t),power),x,z,w*r,d*r))
    form(rows,color,joint,n,power,rough=rough,mask=mask)

def tube(points,r,color,joint,n=7,rough=.7,mask=0):
    rings=[]
    u=(1,0,0)
    for j,p in enumerate(points):
        axis=unit(sub(points[min(j+1,len(points)-1)],points[max(0,j-1)]))
        if abs(sum(x*y for x,y in zip(axis,u)))>.98: u=(0,0,1)
        v=unit(cross(u,axis)); u=unit(cross(axis,v))
        size=r[j] if isinstance(r,list) else r
        rings.append([add(p,scale(add(scale(u,sin(i*2*pi/n)),scale(v,cos(i*2*pi/n))),size)) for i in range(n)])
    geo.patch(rings,color,joint,rough,mask)

def plate(p,size,c,bone,rough=.68,mask=0):
    puff(p,size,c,bone,8,4,.22,rough,mask)

def blend(a,b,y,width):
    return lambda p:(a,b,smooth((p[1]-y)/width+.5))

def legs():
    for s,k in ((-1,3),(1,9)):
        x=.145*s
        def knee(pt):
            y=pt[1]
            if y>.69: return k,0,smooth((y-.69)/.12)
            if y<.29: return k+2,k+1,smooth((y-.18)/.105)
            return k+1,k,smooth((y-.383)/.134)
        rings=[(.17,.073,.081),(.214,.074,.085),(.226,.086,.09),(.24,.079,.081),
               (.262,.087,.095),(.29,.078,.09),(.35,.084,.094),(.407,.081,.083),
               (.423,.089,.099),(.443,.092,.103),(.474,.098,.102),(.493,.09,.1),(.512,.1,.114),
               (.58,.106,.12),(.66,.112,.133),(.735,.117,.127),(.82,.112,.124),(.867,.076,.09)]
        form([(y,x-s*.053*smooth((y-.43)/.36),.01*sin(y*15),w,d) for y,w,d in rings],
             pants,knee,16,.85,.032)
        # stitched cargo pocket, kneepad, thick cuffs
        plate((s*.208,.609,.022),(.031,.081,.074),trim,k)
        plate((s*.218,.656,.024),(.033,.027,.077),pants,k)
        for z in (-.022,.068): puff((s*.252,.65,z),(.005,.007,.007),brass,k,6,4)
        if not female:
            puff((x,.45,.09),(.078,.095,.031),strap,knee,12,6,.6)
            for row in range(3):
                plate((x,.42+.028*row,.121),(.059,.004,.006),ink,knee)
        foot=k+2
        form([(y,x,z,w,d) for y,z,w,d in [(.027,.042,.079,.147),(.068,.045,.08,.144),(.094,.039,.078,.142),
             (.113,.023,.075,.11),(.15,.006,.07,.086),(.189,-.005,.072,.079),(.22,-.007,.074,.076)]],
             leather if female else '312a26',foot,18,.7,rough=.54)
        puff((x,.031,.044),(.084,.026,.154),rubber,foot,16,6,.45)
        for z in range(7): plate((x,.014,-.08+.041*z),(.076,.011,.013),'282727',foot)
        puff((x,.077,.145),(.076,.035,.054),ink,foot,12,5,.54)
        for j in range(5):
            y=.117+j*.018; z=.115-.011*j
            tube([(x-.045,y,z-.018),(x,y+.006,z+.004),(x+.045,y+.012,z-.018)],.0037,piping,foot,5)
        plate((x,.205,-.01),(.076,.017,.081),ink,foot)

def torso():
    global chest
    chest=blend(0,1,.95,.18)
    hem=.614 if female else .788
    waist=.17 if female else .194
    params=[(hem,.239,.17),(hem+.015,.245,.171),(.814,.22,.153),(.89,.21,.15),(.922,.207,.151),
            (.95,waist,.137),(.98,waist+.014,.144),(1.014,waist+.002,.136),(1.072,.202,.144),
            (1.141,.212,.152),(1.21,.212,.147),(1.269,.223,.126),(1.29,.22,.12),(1.326,.16,.114),(1.358,.1,.093)]
    form([(y,0,.006,w,d) for y,w,d in params],shell,chest,32,.84,.021,rough=.58,mask=1)
    puff((0,1.364,-.001),(.143,.092,.128),trim,1,24,10,.75)
    tube([(0,y,.014+d) for y,w,d in params],.013,ink,chest)
    tube([(0,y,.024+d) for y,w,d in params],.0035,steel,chest,5)
    for s in (-1,1):
        for y,w,d in [(.867,.22,.15),(1.147,.214,.154)]:
            x=s*.113
            plate((x,y,.144),(.073,.057,.018),shell,chest,.69,1)
            plate((x,y+.042,.16),(.075,.018,.01),trim,chest)
            puff((x,y+.038,.172),(.007,.007,.003),brass,chest,8,4,.7,.36)
        tube([(s*.053,1.398,.125),(s*.072,1.26,.16),(s*.062,1.19,.165)],.004,ink,1)
        plate((s*.062,1.194,.167),(.007,.015,.007),steel,1)
    if female:
        for y in (.756,1.234):
            form([(y+i,0,.008,.24 if y<1 else .221,.168 if y<1 else .158) for i in (0,.036)],
                 reflector,chest,28,.84,.014,.33,2)
    else:
        plate((0,.96,.001),(.212,.033,.156),strap,chest)
        plate((0,.96,.159),(.044,.023,.011),steel,chest,.32)
        for z in (.01,-.09):
            plate((.21,.924,z),(.043,.057,.05),leather,chest)
        plate((-.117,1.23,.145),(.065,.017,.011),piping,1)
        # Hiking pack and webbing.
        if not mechanic:
            puff((0,1.107,-.187),(.195,.257,.102),trim,1,20,10,.44)
            plate((0,1.02,-.279),(.155,.101,.041),strap,1)
            for s in (-1,1):
                tube([(s*.21,1.019,.034),(s*.16,1.08,.13),(s*.141,1.26,.125),(s*.149,1.33,0),
                      (s*.164,1.267,-.171)],.033,strap,1,8)
                plate((s*.147,1.16,.161),(.025,.035,.012),ink,1)

def arms():
    for s,k in [(-1,6),(1,12)]:
        def elbow(pt):
            y=pt[1]
            if y<.9: return k+2,k+1,smooth((y-.802)/.092)
            return k+1,k,smooth((y-.941)/.146)
        params=[(.794,.055),(.83,.061),(.858,.058),(.876,.076),(.9,.072),(.936,.085),(.964,.079),
             (.99,.09),(1.018,.083),(1.043,.091),(1.06,.086),(1.091,.094),(1.18,.101),
             (1.236,.103),(1.278,.086),(1.31,.055),(1.322,.007)]
        def section(y,w):
            t=smooth((1.25-y)/.32)
            return (y,s*(.208+.1*t),.085*smooth((1.04-y)/.218),w*.9,w)
        form([section(y,w) for y,w in params],shell,elbow,18,.87,.026,.62,1)
        form([section(y,.066) for y in (.802,.862)],trim,elbow,16,.92,.009)
        form([section(y,.1) for y in (1.106,1.141)],reflector if female else trim,k,18,.87,.018,.44,2 if female else 0)
        plate((.322*s,1.18,-.006),(.013,.046,.059),ink,k)
        for r in range(3): plate((.338*s,1.156+r*.021,-.004),(.004,.005,.034),piping,k)
        puff((s*.31,.775,.095),(.045,.074,.061),strap,k+2,14,7,.72)
        for j in range(4):
            z=.141-j*.03
            tube([(s*.312,.759,z),(s*.31,.716,z),(s*.29,.676+.007*abs(j-1),z),(s*.28,.678,z)],
                  [.019,.017,.014,.003],ink,k+2,7)
        tube([(s*.29,.799,.121),(s*.263,.751,.15),(s*.265,.722,.154)],[.03,.019,.011],ink,k+2,8)
def complexion(p,rgb):
    x,y,z=p
    def area(u,v,w,h): return exp(-((abs(x)-u)/w)**2-((y-v)/h)**2)
    shade=1-.52*area(.037,1.546,.023,.019)-.36*area(0,1.482,.021,.008)
    shade-=.21*area(.028,1.464,.01,.016)+.23*area(0,1.434,.02,.008)
    shade*=1-.27*smooth((y-1.58)/.05)-.41*smooth((abs(x)-.06)/.033)
    flush=area(.051,1.51,.022,.02)+.57*area(0,1.492,.019,.014)
    return rgb[0]*shade*(1+.16*flush),rgb[1]*shade*(1-.26*flush),rgb[2]*shade*(1-.13*flush)

def face():
    skin='cc8c6b' if female else 'b27b5a'
    hair='402521' if female else '33241c'
    lid='ae6e58' if female else '965941'
    rng=Random(7)
    puff((0,1.408,.013),(.074,.116,.08),skin,2,16,10)
    # Horizontal sections, with brow ridges, orbital hollows, cheeks and bridge.
    params=[(1.411,.014,.084,.022),(1.419,.044,.068,.046),(1.44,.065,.041,.074),
            (1.47,.078,.019,.096),(1.5,.085,.008,.1),(1.527,.092,.008,.104),
            (1.551,.092,.005,.103),(1.572,.091,.003,.104),(1.586,.092,.004,.107),
            (1.608,.093,.003,.106),(1.645,.091,-.003,.102),(1.68,.072,-.008,.085),
            (1.701,.047,-.009,.055),(1.71,.001,-.01,.001)]
    def features(p,a):
        x,y,z=p
        if cos(a)<0: return p
        def spot(cx,cy,w,h):
            return exp(-((abs(x)-cx)/w)**2-((y-cy)/h)**2)
        z+=.011*spot(.05,1.522,.027,.022)-.011*spot(.036,1.55,.021,.018)
        z+=.005*spot(.04,1.575,.029,.014)+.011*spot(0,1.504,.016,.053)
        return x,y,z
    sections=[]
    for low,high in zip(params,params[1:]):
        for j in range(3):
            y,w,z,d=[a+(b-a)*j/3 for a,b in zip(low,high)]
            sections.append((y,0,z,w,d))
    form(sections+[(1.71,0,-.01,.001,.001)],skin,2,56,.85,rough=.62,mask=3,sculpt=features)
    form([(1.477,0,.114,.007,.003),(1.488,0,.121,.016,.018),(1.497,0,.124,.015,.019),
          (1.513,0,.117,.012,.016),(1.547,0,.108,.009,.012),(1.578,0,.101,.012,.008)],
         skin,2,20,rough=.53,mask=3)
    for s in (-1,1):
        puff((s*.088,1.512,.001),(.016,.033,.021),skin,2)
        puff((s*.014,1.49,.12),(.01,.007,.009),skin,2,mask=3)
        puff((s*.012,1.485,.129),(.0045,.0018,.0028),'573124',2,8,4)
        x=s*.037
        puff((x,1.546,.098),(.017,.0074,.007),'cec4ab',2,16,8,.88,.28)
        puff((x,1.546,.1043),(.0065,.0066,.002),'33504b' if female else '59442c',2,12,7,1,.18)
        puff((x,1.546,.106),(.0033,.0034,.001),black,2,10,6,1,.14)
        puff((x-.002,1.548,.107),(.0012,.001,.0007),reflector,2,6,4)
        tube([(x+s*u,1.546+v,z) for u,v,z in [(-.02,0,.106),(-.009,.006,.106),(.001,.007,.105),(.013,.005,.102),(.02,.001,.097)]],
             [.002,.002,.0025,.0027,.001],hair,2)
        tube([(x+s*u,1.546+v,z) for u,v,z in [(-.017,0,.105),(-.01,-.005,.105),(.004,-.008,.104),(.018,.001,.099)]],.002,lid,2)
        tube([(s*.013,1.57,.112),(s*.033,1.574,.111),(s*.051,1.576,.103),(s*.07,1.566,.083)],
             [.0028,.0044,.0033,.0004],hair,2)
        tube([(s*.021,1.556,.103),(s*.036,1.557,.103),(s*.053,1.555,.1),(s*.061,1.551,.094)],
             [.0002,.0011,.001,.0002],lid,2)
    if female:
        puff((0,1.456,.115),(.023,.0053,.006),'ae6054',2,18,7)
        tube([(-.027,1.459,.111),(-.008,1.464,.118),(0,1.463,.119),(.008,1.464,.118),(.027,1.459,.111)],
             [.0007,.0034,.003,.0034,.0007],'843e38',2)
        tube([(-.025,1.459,.112),(0,1.459,.122),(.025,1.459,.112)],.00095,'652c2a',2)
        # Rooted fringe and loose strands across the hairline.
        for i in range(48):
            t=i/47
            x=-.088+.176*t
            h=1.64-.042*(abs(x/.088)**1.65)+.006*sin(t*7)
            z=.112-.034*(x/.088)**2
            tube([(x*.58+.019,1.681,.058),(x*.7+.018,1.666,z-.008),(x, h,z),
                  (x-.011,h-rng.uniform(.004,.03),z+.003)],
                 [.012,.013,.008,.00025],rng.choice([hair,'5c3728','362221','784937']),2,6)
    else:
        # Stubble silhouette around the jaw and a parted moustache.
        form([(1.386,0,.083,.008,.009),(1.406,0,.064,.058,.059),(1.436,0,.042,.081,.085),
              (1.462,0,.03,.085,.087),(1.477,0,.026,.084,.087)],hair,2,28,.78,.008)
        for i in range(52):
            t=rng.uniform(-1.43,1.43)
            p=(.081*sin(t),rng.uniform(1.434,1.468),.031+.094*cos(t))
            tube([p,add(p,(-p[0]*.23,-rng.uniform(.018,.04),.003))],[.004,.0002],rng.choice([hair,'614634','463327']),2,4)
        for s in [-1,1]:
            tube([(0,1.477,.122),(.017*s,1.47,.123),(.037*s,1.458,.116),(.048*s,1.441,.109)],
                 [.008,.011,.008,.003],hair,2)
    # Wind-blown locks beside the cheeks.
    for s in [-1,1]:
        for j in range(13):
            x=rng.uniform(.065,.085)
            reach=rng.uniform(.12,.25) if female else rng.uniform(.075,.11)
            tube([(s*.046,1.65,.052),(s*x,1.601,.072),(s*(x+.009),1.555,.064),
                  (s*(x+.013),1.6-reach,.084)],[.018,.011,.006,.0007],rng.choice([hair,'4d3125','2d2119']),2,6)
    if not mechanic:
        # Hood sections run from brim to nape. Open front around the face.
        rings=[]
        for z,w,h,cy in [(.126,.112,.163,1.54),(.106,.13,.173,1.54),(.071,.139,.178,1.545),
                         (.018,.15,.185,1.541),(-.055,.143,.172,1.542),(-.112,.113,.14,1.527),(-.147,.06,.081,1.523),(-.158,.002,.002,1.521)]:
            rings.append([(w*sin(t)*(1+.022*sin(5*t+11*z)),cy+h*cos(t),z+.017*cos(t)) for t in [i*pi/16 for i in range(32)]])
        geo.patch(rings,shell,2,.48,1)
        inner=[(x*.86,y*.9+.154,z-.029) for x,y,z in rings[0]]
        geo.patch([inner,rings[0]],trim,2)
        tube(rings[0]+[rings[0][0]],.004,trim,2,6)
        for s in [-1,1]:
            tube([(s*.102,1.486,.116),(s*.093,1.403,.131),(s*.08,1.31,.154)],.004,ink,2,7)
        if not female:
            puff((0,1.458,.108),(.092,.072,.06),ink,2,20,8,.7)
            for s in [-1,1]:
                plate((s*.07,1.46,.151),(.034,.034,.025),trim,2)
                for i in range(4):
                    plate((s*.07,1.441+i*.012,.177),(.024,.002,.002),steel,2)
    else:
        form([(1.595,0,0,.104,.12),(1.61,0,0,.109,.121),(1.669,0,-.005,.11,.12),
              (1.692,0,-.005,.09,.098),(1.707,0,-.004,.047,.057),(1.714,0,0,.001,.002)],trim,2,24,.91,.01)
        puff((0,1.601,.097),(.114,.012,.092),trim,2,24,6,.85)
        plate((0,1.652,.116),(.043,.024,.003),leather,2)
        for i in range(3): plate((-.014+.014*i,1.65,.121),(.003,.013,.002),brass,2)
        for s in [-1,1]:
            puff((s*.112,1.526,.005),(.028,.062,.054),ink,2,14,9,.65)
            tube([(s*.11,1.5,.022),(s*.102,1.46,.091),(s*.046,1.464,.13)],.004,steel,2)
        puff((.041,1.467,.131),(.02,.012,.009),ink,2)

def apparition():
    # Sealed breathing hood. The collector carries the punched ticket archive.
    pale=name=='collector'
    fabric='957553' if pale else '182226'
    puff((0,1.52,-.007),(.133,.199,.144),fabric,2,26,16,.8,.51)
    puff((0,1.548,.103),(.123,.105,.071),ink,2,20,9,.6)
    for s in [-1,1]:
        for y,h in [(1.59,.008),(1.46,.013)]:
            tube([(s*.071,y,.139),(s*.135,y,.065),(s*.129,y,-.064),(s*.085,y,-.119),(0,y,-.148)],
                  h,strap,2,6)
        for z,r,c in [(.162,.049,steel),(.17,.043,rubber),(.18,.032,black)]:
            puff((s*.052,1.566,z),(r,r,.015),c,2,18,8,.9,.26)
        puff((s*.052,1.566,.195),(.011,.017,.005),'ff561e' if pale else '9cffff',2,10,7,1,.19,4)
        tube([(s*.055,1.439,.171),(s*.129,1.411,.179),(s*.17,1.391,.082),(s*.16,1.37,-.123),
              (s*.104,1.249,-.205)],.022,ink,1,10)
    puff((0,1.458,.144),(.062,.072,.065),rubber,2,14,10,.62)
    for i in range(7):
        plate((0,1.428+.009*i,.209),(.041,.002,.004),steel,2)
    if pale:
        plate((0,1.144,-.35),(.282,.387,.139),leather,1)
        for i in range(9):
            plate((-.248+i*.062,1.14,-.51),(.009,.369,.016),brass,1)
        for h in [.807,1.13,1.481]:
            plate((0,h,-.517),(.288,.019,.015),strap,1)
        for i in range(6):
            plate((-.21+i*.085,1.421-i*.021,-.517),(.02,.046,.002),piping,1)
    else:
        for i in [-1,1]:
            puff((i*.1,1.125,-.28),(.085,.32,.08),steel,1,16,12,.51,.39)
            for h in [.95,1.27]:
                plate((i*.1,h,-.28),(.086,.027,.083),ink,1)

if __name__ == '__main__':
    for name,shell,trim,pants in [('lida','bd771d','584531','283136'),('semyon','3f574f','293d3a','3c4040'),
                                  ('traveller','7b4834','293134','333737'),('runner','233138','182020','181f24'),
                                  ('collector','694b35','352b23','322d2c')]:
        female=name=='lida'; mechanic=name=='semyon'
        geo=Surface()
        legs(); torso(); arms()
        if name in ('runner','collector'): apparition()
        else: face()
        geo.write(name)

