"""Opaque coachwork in metres. Bake with tools/bake_cast.gd -- --coach."""
from math import cos, sin, pi
import build_cast as mesh

trim='151e24'
chrome='a2aeb0'
rubber='16181b'
paint='d5c6ac'
stripe='a0392a'
car='345b60'

def part(center,size,color,power=.19,rough=.37,finish=0,angle=0,detail=16):
    start=len(mesh.geo.v)
    mesh.puff(center,tuple(x*.5 for x in size),color,0,detail,8,power,rough,finish)
    if angle:
        def turn(p):
            x,y,z=p
            return x,y*cos(angle)-z*sin(angle),z*cos(angle)+y*sin(angle)
        for i in range(start,len(mesh.geo.v)):
            mesh.geo.v[i]=mesh.add(center,turn(mesh.sub(mesh.geo.v[i],center)))
            mesh.geo.n[i]=turn(mesh.geo.n[i])

def rod(points,width,color,metal=0):
    mesh.tube(points,width,color,0,8,.34,metal)

def wheel():
    # Axle along Y in the local rotating frame.
    rings=[(-.156,.001),(-.158,.28),(-.146,.36),(-.11,.395),(-.075,.4),
           (.075,.4),(.11,.395),(.146,.36),(.158,.285),(.155,.001)]
    mesh.form([(y,0,0,r,r) for y,r in rings],rubber,0,36,rough=.82)
    for y in [-.09,-.026,.026,.09]:
        mesh.form([(y-.006,0,0,.401,.401),(y+.006,0,0,.401,.401)],'090d10',0,32)
    for y,r,c,finish in [(.154,.245,chrome,1),(.163,.213,trim,0),(.17,.153,'849193',1),(.18,.084,chrome,1)]:
        part((0,y,0),(2*r,.027,2*r),c,.96,.36,finish,detail=32)
    for i in range(12):
        a=pi*i/6
        part((.18*sin(a),.173,.18*cos(a)),(.035,.012,.035),chrome,.85,.29,1,detail=8)
        if i%2==0:
            part((.108*sin(a),.187,.108*cos(a)),(.027,.032,.027),trim,.76,detail=8)

def van():
    # Lower pan, pillars, gutters and a bead-rolled roof.
    part((0,.595,0),(2.17,.57,5.1),paint,.135,.32,detail=32)
    part((0,1.014,-2.185),(2.17,.44,.82),paint,.21,.29,detail=32)
    part((0,1.225,-2.17),(2.06,.063,.78),paint,.21,.27)
    part((0,2.27,.25),(2.2,.21,4.66),paint,.155,.29,detail=32)
    part((0,2.208,.25),(2.23,.044,4.72),trim,.16)
    part((0,2.238,.25),(2.24,.045,4.73),stripe,.15)
    for i in range(-4,5):
        part((i*.194,2.37,.3),(.064,.052,3.94),paint,.25)
    for s in [-1,1]:
        part((s*1.015,1.735,-1.91),(.121,1.03,.127),paint,.28,angle=.13)
        part((s*1.026,1.677,.61),(.093,1.09,.152),paint)
        part((s*1.027,1.697,2.391),(.121,1.097,.255),paint)
        part((s*.991,1.206,1.53),(.17,.79,1.88),paint)
        part((s*1.07,1.005,1.53),(.028,.219,1.88),stripe)
        part((s*1.083,.663,.02),(.035,.067,4.89),trim)
        part((s*1.096,.677,.02),(.024,.013,4.83),chrome,finish=1)
        part((s*1.09,.286,-.1),(.19,.057,1.99),trim)
        for z in [-1.65,1.65]:
            rod([(s*1.091,.4+.442*sin(i*pi/18),z+.448*cos(i*pi/18)) for i in range(19)],.039,trim)
            part((s,.282,z+.45),(.287,.39,.041),rubber)
        for i in range(6):
            part((s*1.086,1.287+i*.035,2.07),(.024,.025,.47),trim)
        for z in [2.61,-2.61]:
            part((0,.46,z),(2.254,.205,.22),trim,.27) if s==1 else None
            part((s*.755,.46,z),(.153,.253,.258),rubber,.25)
        part((s*.76,.995,-2.582),(.523,.31,.082),chrome,.33,.26,1)
        part((s*.76,.995,-2.613),(.473,.273,.047),trim,.29)
        part((s*.897,.728,-2.585),(.204,.109,.047),'84391a')
        part((s*.97,2.22,-1.901),(.124,.075,.16),'ff9a41',.31,.25,2)
        part((s*.91,.98,2.572),(.24,.47,.058),trim)
        part((s*.91,1.218,2.588),(.22,.077,.039),'d87d2c',finish=2)
    part((0,.967,-2.597),(1.02,.392,.057),chrome,finish=1)
    part((0,.96,-2.62),(.968,.342,.043),trim)
    for i in range(7):
        part((0,.817+i*.045,-2.645),(.929,.015,.018),'7c8789',finish=1)
    part((0,.958,-2.657),(.149,.149,.023),chrome,.94,.22,1,pi/2)
    part((0,.958,-2.674),(.116,.116,.019),'813126',.95,.26,0,pi/2)
    for z in [2.576,-2.734]:
        part((0,.49 if z<0 else .79,z),(.684,.186,.025),'151b20')
    # Dashboard, padded rim, ventilation and glove compartment.
    part((0,1.153,-1.723),(2.06,.327,.455),'282929',.25,.63)
    part((-.53,1.319,-1.655),(.632,.242,.278),trim,.32,.73)
    for i in range(4):
        part((.708,1.2+i*.022,-1.486),(.391,.013,.023),trim)
    for x in [-.142,.456]:
        part((x,1.141,-1.49),(.017,.228,.021),rubber)

def wagon():
    part((0,.625,0),(2.27,.784,4.42),car,.163,.27,detail=32)
    part((0,1.348,-.657),(2,.77,2.5),'13232d',.24,.153,1,detail=32)
    part((0,1.741,-.644),(2.15,.137,2.626),car,.23)
    part((0,.312,2.283),(2.32,.21,.212),trim,.26)
    part((0,.396,2.354),(2.23,.038,.074),chrome,finish=1)
    part((0,.728,2.221),(.82,.267,.05),trim)
    part((0,.586,2.218),(1.98,.034,.054),chrome,finish=1)
    part((0,.969,1.497),(1.89,.129,1.36),trim)
    part((0,1.95,1.35),(2.1,.106,1.7),car,.2,angle=-.25)
    part((0,1.915,1.358),(1.951,.102,1.46),trim,.24,angle=-.25)
    part((0,2.025,1.985),(.42,.045,.186),'ffe7ae',finish=2,angle=-.25)
    for s in [-1,1]:
        part((s*.915,.79,2.2),(.392,.329,.062),trim,.29)
        part((s*.916,.815,2.23),(.349,.199,.069),'b01a12',.31,.25,2)
        part((s*.915,.675,2.227),(.341,.068,.05),'cc7424',.32,.26)
        for i in range(6):
            part((s*.92,.748+.027*i,2.267),(.34,.008,.008),'741b14')
        for z in [-1.47,-.4,.463]:
            part((s*.993,1.34,z),(.056,.712,.111),car,.27)
        part((s*1.12,.628,.016),(.054,.043,4.01),trim)
        for z in [-1.35,1.35]:
            rod([(s*1.116,.394+.456*sin(i*pi/14),z+.459*cos(i*pi/14)) for i in range(15)],.036,trim)

if __name__=='__main__':
    for label,fn in [('wheel',wheel),('wagon',wagon),('van',van)]:
        mesh.geo=mesh.Surface()
        fn()
        mesh.geo.write(label)

