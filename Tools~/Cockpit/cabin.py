import build_cast as m
from build_coach import part as box,van
from math import sin,cos,pi
from array import array
from pathlib import Path
import struct
out=open(Path.cwd()/'Resources'/'Cockpit.bytes','wb')
def new():m.geo=m.Surface()
def save(name,mirror=False):
 g=m.geo
 out.write(struct.pack('<I',len(name))+name.encode())
 for data in (array('f',(c*(-1 if mirror and i==2 else 1) for v in g.v for i,c in enumerate(v))),array('f',(c*(-1 if mirror and i==2 else 1) for v in g.n for i,c in enumerate(m.unit(v)))),g.c,g.uv,g.idx):
  out.write(struct.pack('<I',len(data)*4));data.tofile(out)
 print(name,len(g.v))
def tube(path,r,col,rough=.62,mask=0):m.tube(path,r,col,0,12,rough,mask)
def ring(p,r,w,col,rough=.6):
 x,y,z=p
 tube([(x+cos(j*pi/48)*r,y+sin(j*pi/48)*r,z) for j in range(97)],w,col,rough)
def ball(p,r,col,power=.85):m.puff(p,r,col,0,18,10,power,.63)
metal='8b9597';ink='171b1e';black='0c1014';leather='4b3730';piping='b28b60';amber='ffb958'
new();van();save('Body',True)
new()
box((0,.89,0),(2.08,.026,4.66),'252729',.08,.86)
for j in range(-20,21):box((j*.048,.906,0),(.009,.005,4.5),'333634')
for x in [-.53,.53]:
 for z in [.87,-.65]:
  def seat(dx,y,dz,size,c,r=.25,ang=0):box((x+dx,y,z+dz),size,c,r,.75,angle=ang)
  seat(0,1,-.035,(.54,.195,.48),ink)
  for s in [-1,1]:
   seat(.235*s,.94,0,(.062,.064,.62),'505458')
   seat(.235*s,.97,0,(.032,.01,.53),metal)
   seat(.29*s,1.13,-.04,(.084,.14,.52),leather,.55)
   seat(.275*s,1.42,-.267,(.115,.57,.16),leather,.54,-.107)
   seat(.11*s,1.72,-.31,(.023,.206,.023),metal)
   seat(.324*s,1.105,-.19,(.045,.108,.078),ink)
   seat(.324*s,1.164,-.19,(.04,.013,.059),'c13e25')
  seat(0,1.125,0,(.58,.123,.56),leather,.47)
  seat(0,1.189,0,(.478,.036,.47),'634b3e',.4)
  seat(0,1.436,-.295,(.574,.58,.13),leather,.39,-.107)
  seat(0,1.44,-.232,(.442,.497,.067),'634b3e',.43,-.107)
  for k in range(-3,4):
   seat(k*.054,1.44,-.197,(.005,.45,.008),leather,.4,-.107)
   seat(k*.054,1.207,.01,(.005,.006,.399),leather)
  seat(0,1.84,-.322,(.398,.236,.176),leather,.45)
  seat(0,1.84,-.236,(.332,.173,.027),'594439',.56)
  for s in [-1,1]:
   tube([(x+s*.227,1.213,z-.235),(x+s*.227,1.65,z-.289)],.003,piping)
# Instrument binnacle, gauge faces, illuminated tick marks
for x in [-.672,-.388]:
 ball((x,1.351,1.492),(.105,.105,.017),black)
 ring((x,1.351,1.478),.099,.006,metal)
 for j in range(33):
  a=(j-16)*.139
  def dial(r):return (x+r*sin(a),1.351+r*cos(a),1.472)
  tube([dial(.072 if j%4==0 else .082),dial(.091)],.0022,amber if j<29 else 'fc5530',.7,2)
 ball((x,1.351,1.463),(.009,.009,.005),metal)
tube([(-.53,1.404,1.352),(-.53,1.317,1.545)],.047,ink)
box((0,1.026,1.14),(.24,.25,.6),ink)
tube([(0,1.1,1.22),(.005,1.29,1.13)],.015,metal)
ball((.005,1.3,1.13),(.044,.05,.044),'382e27')
for j in range(5):box((.052+j*.052,1.254,1.476),(.038,.034,.034),'9c3a2e' if j==0 else '555451')
for s in [-1,1]:
 tube([(s*.91,2.02,-1.74),(s*.87,1.975,-1.74),(s*.87,1.975,-1.48),(s*.91,2.02,-1.48)],.014,'aaa18c')
box((0,2.157,-.21),(2.04,.036,4.11),"434344",.12,.91)
for z in [-1.71,-.8,.2,1.11]:box((0,2.136,z),(2.02,.014,.028),"29292c",.2)
box((0,2.125,.1),(.29,.044,.18),ink)
box((0,2.109,.1),(.25,.018,.139),'f0ba77',.29,.55,2)
# Luggage shelf with brackets and strapped canvas bag
for s in [-1,1]:
 box((s*.93,1.09,-1.97),(.078,.4,.79),'343638')
box((.37,1.51,-1.96),(.812,.355,.532),'715338',.43,.8)
for x in [.124,.606]:
 box((x,1.51,-1.96),(.056,.37,.543),'2f2b24',.3,.74)
 box((x,1.53,-1.68),(.068,.067,.018),metal)
save('Cabin')
new()
ring((0,0,0),.189,.019,'1b2024',.52)
ring((0,0,-.017),.181,.0018,'805539')
for s in [-1,1]:
 tube([(s*.038,0,0),(s*.119,-.015,0),(s*.181,.003,0)],[.032,.021,.016],ink)
 tube([(s*.062,0,-.027),(s*.111,-.012,-.018),(s*.156,-.004,-.018)],.0035,metal)
tube([(0,-.032,.01),(0,-.184,0)],[.027,.016],ink)
box((0,0,-.009),(.163,.104,.067),'282b2c',.53,.52)
box((0,0,-.044),(.069,.044,.008),metal)
box((0,0,-.05),(.059,.033,.006),'732c22')
box((0,.19,0),(.014,.04,.04),'cb8b47',.35)
save('Wheel')
for s,label in [(-1,'Left'),(1,'Right')]:
 new()
 def P(x,y,z):return (s*x,y,z)
 def finger(path,r,color):tube([P(*p) for p in path],r,color)
 # Palm curves around outer side of the wheel. Four fingers hook behind it.
 ball(P(.026,-.007,-.022),(.037,.053,.034),'392e28',.73)
 ball(P(.027,-.002,-.047),(.029,.042,.012),'222529',.58)
 for j in range(4):
  y=.032-j*.021
  width=.0108 if j<3 else .009
  x=.025-.004*abs(j-1)
  finger([(x+.006,y,-.034),(.042,y,-.013),(.038,y,.011),(.021,y,.032),(-.002,y,.034),(-.016,y,.023),(-.018,y,.014)],[width*1.22,width*1.23,width*1.15,width,width,width*.92,.002],'312922')
  ball(P(.044,y,-.02),(.011,width,.014),'201f1e')
  finger([(.034,y,-.041),(.046,y,-.026),(.049,y,-.014)],.0016,'866243')
 finger([(.017,-.032,-.038),(-.006,-.016,-.039),(-.024,.005,-.024),(-.027,.025,-.012),(-.022,.039,-.004)],[.019,.018,.015,.014,.009],'463529')
 ball(P(-.022,.039,-.004),(.01,.011,.011),'322c25')
 finger([(.021,-.021,-.024),(.039,-.041,-.053),(.051,-.052,-.079)],[.032,.036,.031],'372c26')
 for j in [-1,1]:finger([(.026+j*.015,-.029,-.052),(.022+j*.015,.014,-.058)],.0013,'926948')
 save(label)
new()
# Sleeve axis runs from wrist to elbow in positive Z.
tube([(0,0,d) for d in [0,.014,.038,.058,.067,.097,.145,.164,.184,.215,.284,.335]],
 [.034,.039,.039,.04,.048,.046,.054,.051,.057,.055,.066,.059],'784431')
for z,r,c in [(.01,.039,'1d2022'),(.039,.041,'292725'),(.061,.049,'593421'),(.153,.055,'593421'),(.171,.055,'814f34')]:
 ring((0,0,z),r,.004,c)
tube([(0,0,.008),(0,0,.043)],.042,'282526')
box((0,.042,.029),(.031,.009,.021),'857552')
save('Sleeve')
out.close()

