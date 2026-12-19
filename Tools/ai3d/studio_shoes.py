"""Build the shoe pairs in Blender's background mode. Pass the Resources/Studio folder after --.
Model in millimeters in the rig's Y-up front-facing frame. Store one foot, indexed by permanent item id.
"""
import bpy
from math import sin, cos, pi, sqrt
from pathlib import Path
from struct import pack
import sys

CREAM, GOLD, DARK, PINK, GREEN = "fff1dc", "ffb42c", "542638", "ff668a", "5bb853"
styles = {
    0: ("96d9ac", CREAM, "button"), 1: ("ffcc36", "ffab16", "flower"),
    3: ("ffbfb0", PINK, "bunny"), 5: ("ee3c62", CREAM, "cherry"),
    6: ("c8794b", "773325", "donut"), 7: ("b17bda", "985cce", "puff"),
    9: ("b88fd6", PINK, "rose"), 10: ("ff873d", CREAM, "fox"),
    12: ("ffcb1a", "ff8622", "duck"), 13: ("3163bb", "f64850", "sailor"),
    15: ("40b8b4", "f3ccff", "shell"), 17: ("f48199", "ffd050", "scale"),
    18: ("57b4fa", CREAM, "sneaker"), 19: ("ffefdc", "73b6f3", "ballet"),
    21: ("60ddd9", "ffa481", "star"), 22: ("bb97ff", "f6e3ff", "snow"),
    24: ("ed3847", "432737", "ladybird"), 25: ("f79824", "bd5425", "pumpkin"),
    27: ("c81b36", GOLD, "phoenix"), 29: ("8c45bd", "ffce41", "moon"),
    30: ("12674d", GOLD, "bow"), 31: ("464484", GOLD, "night"),
    33: ("e33541", CREAM, "sneaker"), 34: ("9ccb76", "ffcb3d", "clover"),
    36: ("fe5581", CREAM, "berry"), 37: ("87e7ce", "3bc8b3", "bunny"),
    38: ("fff0d9", "ff937d", "ballet")
}

def tint(col,f):
    return bytes(min(255,round(x*f)) for x in bytes.fromhex(col)).hex()

def rings(rows, colour):
    n = len(rows[0])
    for k, row in enumerate(rows):
        start = len(verts)
        verts.extend(row)
        swatch = colour if isinstance(colour,str) else colour[k]
        colours.extend([bytes.fromhex(swatch)] * n)
        if not k: continue
        for i in range(n):
            u, v = start+i, start+(i+1)%n
            faces.extend([(u-n, v-n, u), (u, v-n, v)])

def loft(rows, col, n=22, ripple=0):
    # Taper the heel and roll up the toe, keeping a broad planted contact patch.
    out=[]
    for y,rx,rz,z in rows:
        row=[]
        for i in range(n):
            a=i*2*pi/n
            f=cos(a)
            toe=(max(0,f-.54)/.46)**2 * 4 if rz>85 else 0
            row.append((rx*sin(a)*(1+.115*f if rz>81 else 1),
                        y+toe+ripple*cos(12*a), z+rz*f))
        out.append(row)
    rings(out,col)

def gem(x,y,z,a,b,c,col,rot=0,n=8):
    rows=[]
    for j in range(6):
        lat=(j/5-.5)*pi
        row=[]
        for i in range(n):
            t=i*2*pi/n
            u,v,w=a*sin(t)*cos(lat),b*sin(lat),c*cos(t)*cos(lat)
            row.append((x+u*cos(rot)-v*sin(rot),y+u*sin(rot)+v*cos(rot),z+w))
        rows.append(row)
    rings(rows,col)

def tube(path,r,col,n=6):
    from mathutils import Vector
    path=[Vector(p) for p in path]
    rows=[]
    up=Vector((0,0,1))
    for i,p in enumerate(path):
        axis=(path[min(i+1,len(path)-1)]-path[max(0,i-1)]).normalized()
        if abs(axis.dot(up))>.96:up=Vector((0,1,0))
        right=axis.cross(up).normalized()
        up=right.cross(axis)
        rows.append([tuple(p+r*(cos(j*2*pi/n)*up+sin(j*2*pi/n)*right)) for j in range(n)])
    rings(rows,col)

def relief(x,y,z,r,col,count=5,depth=.47,side=False):
    # Bevel the outline of a genuine five point star. The outer patch wraps onto the quarter.
    rows=[]
    for scale,h in ((.78,-.38),(1,0),(.86,.22),(.35,.38),(0,.4)):
        row=[]
        for j in range(count*2):
            a=pi*j/count
            k=r*scale*(depth if j%2 else 1)
            u,v=-sin(a)*k,cos(a)*k
            row.append((x+h*r,y+v,z-u) if side else (x+u,y+v,z+h*r-v*.45))
        rows.append(row)
    rings(rows,[tint(col,.67),tint(col,.92),col,col,tint(col,1.1)])

def bow(y,z,col,trim,width=1,x=0):
    w=width
    for s in (-1,1):
        gem(x+s*25*w,y+3*w,z,27*w,18*w,13*w,col,.32*s)
        gem(x+s*18*w,y-14*w,z+6*w,10*w,19*w,7*w,col,.58*s)
        gem(x+s*23*w,y+3*w,z+11*w,13*w,4*w,3*w,tint(col,.76),.32*s,n=6)
    gem(x,y,z+12*w,13*w,14*w,10*w,trim)

def flower(x,y,z,col,heart,lobes=6,r=1):
    for j in range(lobes):
        a=j*2*pi/lobes
        gem(x-sin(a)*20*r,y+cos(a)*20*r,z-cos(a)*10*r,12*r,18*r,10*r,col,a)
    gem(x,y,z+11*r,14*r,14*r,10*r,heart)

def moon(y,z):
    path=[(29*cos(a),y+28*sin(a),z-11*sin(a)) for a in [1.36+.37*j for j in range(13)]]
    tube(path,10,'ffce48',8)
    gem(15,y+3,z,10,12,7,'ffe88a')

def model(i,base,accent,kind):
    boot=kind in ('duck','night','bunny','pumpkin','puff')
    sport=kind in ('sneaker','fox','star')
    mary=i in (0,6,9,13,15,24,36)
    frosted=i in (0,5,6,9,36)
    sole=CREAM if sport or i in (0,5,7,9,13,36) else tint(base,.76)
    if i==21:sole='49baca'
    if i==6:sole='99512f'
    welt=accent if i in (17,27,29,31,34) else sole
    loft([(0,0,0,64),(0,59,103,64),(4,70,112,64),(11,73,115,64),
          (18,73,115,64),(23,70,111,64),(23,0,0,64)],
         [tint(sole,.6),tint(sole,.6),tint(sole,.85),sole,sole,tint(sole,.77),sole])
    loft([(12,72,114,64),(15,74,116,64),(19,74,116,64),(22,71,112,64)],welt)
    # Model the white stocking through the opening of low courts and slippers.
    loft([(29,59,99,62),(58,60,94,61),(75,54,80,51),(91,51,64,34),
          (112,54,57,21),(149,65,65,19),(169,69,68,19),(177,66,66,19),(181,47,48,19),(181,0,0,19)],
         ['ead4ce','ead4ce','fce8df','fff6ec','faebe4','fff2e9','fff2ea','fff6ef','f2ded9','f2ded9'],18)
    high=boot or sport
    throat=103 if high else 79 if mary else 74
    vamp=[(17,69,111,65),(24,73,115,65),(38,74,115,65),(54,71,109,64),
          (64,68,101,61),(throat,65,90,49) if not high else (80,67,96,55),
          (throat+6,62,78,36) if not high else (100,64,79,38),
          (throat+5,53,63,32) if not high else (110,60,63,22)]
    loft(vamp,[tint(base,m) for m in (.62,.78,.97,1,1,1,.95,.68)])
    if high:
        loft([(81,65,82,35),(109,66,74,24),(157 if boot else 130,68,70,20),
              (160 if boot else 134,54,54,20)],base)
        cuff=(CREAM if i!=37 else '94e8cb') if i in (3,7,25,37) else base
        h=154 if boot else 125
        loft([(h-19,64,70,21),(h-15,73,78,21),(h-2,77,80,21),
              (h+11,75,77,21),(h+15,66,67,21),(h+10,51,53,21)],
             [tint(cuff,m) for m in (.72,.92,1,1,.91,.67)])
        if i in (3,7,25,37):
            for j in range(12):
                a=j*pi/6
                gem(63*sin(a),155,21+66*cos(a),18,17,17,cuff,n=6)
        if i==31:loft([(119,65,73,22),(122,68,75,22),(129,67,75,22),(131,64,72,22)],GOLD)
    else:
        piping=GOLD if i in (17,27,29) else CREAM if i in (13,30,34) else tint(base,1.12)
        loft([(throat-3,65,96,50),(throat+1,67,87,46),(throat+7,62,78,36),
              (throat+5,55,68,35)],piping)
        if mary:
            h=101
            tube([(-64,h-36,35),(-62,h-18,61),(-45,h-4,84),(-21,h,92),
                  (0,h+1,96),(24,h,92),(46,h-4,84),(61,h-18,61),(64,h-36,35)],12,base,8)
            gem(55,h-6,82,17,17,12,GOLD)
            gem(55,h-6,92,10,10,5,base)
            if i==13:tube([(-47,97,94),(0,103,110),(47,97,94)],4,CREAM)
    if frosted:
        c='edaa76' if i==6 else 'ffe3be' if i==9 else CREAM
        loft([(23,72,114,65),(28,76,117,65),(34,76,117,65),(40,72,112,65)],c,72,4)
    if sport:
        if i!=10:
            loft([(22,69,42,139),(32,69,44,139),(50,60,40,139),
                  (63,50,32,139),(72,0,0,139)],'b1f7f8' if i==21 else CREAM,18)
        for j in range(3):
            y,z=84+15*j,151-18*j
            tube([(-47,y-4,z-13),(-22,y,z),(22,y+6,z-4),(47,y+7,z-19)],5,CREAM)
            for s in (-1,1):gem(s*44,y,z-16,8,8,6,CREAM,n=6)
    relief_start=len(verts)
    if kind=='button':
        gem(37,92,103,24,23,13,CREAM)
        gem(37,92,113,18,18,10,'8dce9f')
        for dy in (-6,6):gem(37,92+dy,122,3,3,2,'47775c',n=6)
    if kind=='bunny':
        # Rounded face, blush and folded ear lining, matched to the two distinct palettes.
        fur=CREAM if i==3 else '8ce0bc'
        gem(0,56,163,59,40,24,fur,n=12)
        for s in (-1,1):
            gem(s*24,144,110,19,50,15,fur,-s*.23)
            gem(s*24,149,121,10,34,7,base if i==3 else '48b599',-s*.23)
            gem(s*23,62,186,6,8,6,DARK)
            gem(s*35,48,181,9,5,4,'ff9e99')
        gem(0,54,188,6,4,4,DARK)
        bow(121,99,accent,accent,.48,53)
        gem(74,88,77,20,20,18,fur)
    elif kind=='fox':
        for s in (-1,1):
            gem(s*31,49,166,34,21,16,CREAM,s*.25)
            gem(s*43,126,108,16,33,12,base,-s*.32)
            gem(s*43,129,118,9,21,6,'fb8c91',-s*.32)
            tube([(s*14,54,182),(s*27,61,183),(s*40,54,178)],3,DARK)
        gem(0,45,184,9,7,6,DARK)
        gem(70,65,64,9,30,35,CREAM)
        for j in range(3):gem(79,74+5*(j%2),50+14*j,4,6,6,base,n=6)
        gem(79,56,64,5,10,13,base)
    elif kind=='duck':
        gem(0,49,179,30,13,18,accent)
        for s in (-1,1):gem(s*27,73,158,7,9,6,DARK)
        for y,z in ((90,66),(110,31),(72,24)):
            gem(65,y,z,7,14,10,'79dfff')
    elif kind=='ladybird':
        gem(0,49,169,43,30,21,accent)
        for s in (-1,1):
            gem(s*20,55,188,5,6,4,CREAM)
            gem(s*49,68,141,11,11,11,accent)
            for z in (25,87):gem(s*69,49,z,9,13,15,accent)
        flower(53,104,94,CREAM,GOLD,5,.54)
    elif kind=='sneaker':
        relief(72,75,68,33,GOLD,side=True)
        if i==18:
            for j in range(3):
                gem(69+j*3,92+j*14,9-j*9,12,16,41-j*4,CREAM,0)
            bow(112,120,CREAM,CREAM,.72)
    elif kind=='puff':
        bow(122,114,'dbc1ff','eccfff')
        for s in (-1,1):
            tube([(0,119,117),(s*23,82,157)],4,CREAM)
            gem(s*23,74,159,23,24,23,CREAM)
    elif kind=='ballet':
        for s in (-1,1):
            tube([(s*53,47,144),(s*38,72,134),(0,102,104),(-s*42,122,72),(-s*52,134,24)],12,accent,8)
        bow(139,90,accent,tint(accent,1.12))
    elif kind=='sailor':
        bow(62,162,accent,accent)
    elif kind=='bow':
        for j in range(-3,4):gem(j*14,64-abs(j)*2,159-j*j*2,12,12,10,CREAM,n=6)
        bow(75,148,'156446',GOLD)
        for s in (-1,1):tube([(s*24,64,161),(s*35,94,156)],4,GOLD)
    elif kind=='flower':
        flower(0,58,163,CREAM,GOLD,7,1.04)
        bow(130,79,'ffd343','ffb325')
        tube([(-54,122,38),(-40,131,67),(0,133,88),(40,131,67),(54,122,38)],8,base)
    elif kind=='clover':
        flower(0,62,166,'72b37f','ffdc74',4)
        for s in (-1,1):gem(s*11,65,179,7,7,7,CREAM)
    elif kind=='rose':
        for j in range(6):
            a=j*pi/3
            gem(21*sin(a),70+20*cos(a),169-cos(a)*9,17,16,12,'fc7499',a)
        gem(0,70,180,24,21,12,'df416b')
        gem(2,70,190,12,11,5,'ff9cb5')
        for s in (-1,1):gem(s*35,57,157,22,10,10,GREEN,.45*s)
    elif kind=='snow':
        for j in range(6):
            a=j*pi/3
            tube([(0,61,164),(38*sin(a),61+38*cos(a),164-19*cos(a))],4,'f6edff')
            gem(23*sin(a),61+23*cos(a),166-12*cos(a),9,5,4,'b7ebff',-a,n=6)
        gem(0,61,175,11,11,9,'fffceb')
    elif kind=='star':
        relief(39,80,152,32,accent,depth=.56)
        relief(71,65,67,29,accent,depth=.56,side=True)
    elif kind=='night':
        tube([(42,129,84),(44,84,130)],4,GOLD)
        relief(42,81,135,29,GOLD)
        for x,y,z in ((-29,65,165),(9,47,179),(-6,86,140)):
            relief(x,y,z,10,'ffebac',4)
    elif kind=='phoenix':
        for s in (-1,1):
            for j in range(3):
                gem(s*(16+13*j),58+j*7,177-j*8,6,19,9,GOLD,-s*.72)
        tube([(0,44,184),(-6,63,176),(0,84,141),(11,89,133)],6,GOLD)
        gem(8,86,142,9,9,9,GOLD)
        tube([(43,119,74),(55,95,90),(66,64,71),(71,44,46)],5,GOLD)
    elif kind in ('cherry','berry'):
        if i==5:bow(54,179,'d62a4e','f24155',.82)
        for j in range(7):
            a=j*pi*2/7
            gem(28*sin(a),75+15*cos(a),161-11*cos(a),13,13,13,CREAM,a,n=6)
        y,z=(98,148) if i==5 else (82,169)
        gem(0,y,z,25,24,24,'ea2239')
        for s in (-1,1):gem(s*17,y+20,z-2,17,7,9,'62a936',.44*s)
        if i==36:
            for x in (-11,0,11):gem(x,y+5-abs(x)*.4,z+19,2,3,2,'ffe394',n=5)
            gem(0,y-10,z+18,2,3,2,'ffe394',n=5)
    elif kind=='donut':
        loft([(38,73,115,65),(43,76,116,65),(55,73,111,62),(71,69,95,54),(78,65,86,47),(79,52,63,30)],'74382c',48,4)
        gem(48,95,100,25,24,13,'63301e')
        gem(48,95,112,12,11,6,'eba25e')
        for j,col in enumerate(('ffbad5','d5f7ff','ffd257','f7ede6','ee76b5')):
            gem(22*(j-2),62+(-1)**j*8,182-5*(j-2)**2-10*(j%2),6,10,7,col,.5*(-1)**j,n=6)
    elif kind=='moon':
        bow(62,164,'c789f6','f7c845')
        moon(86,143)
    elif kind=='shell':
        for j in range(-2,3):gem(j*15,79-3*abs(j),158-abs(j)*4,12,32,15,accent if j%2 else CREAM,-j*.39)
        gem(0,61,172,17,17,14,CREAM)
    elif kind=='scale':
        for j in range(3):
            for x in range(-42+j%2*14,48,28):
                z=174-j*21-x*x*.009
                gem(x,44+j*18,z,17,16,11,GOLD)
                gem(x,47+j*18,z+3,14,13,10,base)
        for s in (-1,1):gem(s*18,99,114,15,33,12,GOLD,-s*.62)
    elif kind=='pumpkin':
        for j in range(-2,3):gem(j*26,58,156-j*j*7,20,37,27,base,-j*.17)
        bow(111,127,'ac5424','92401e',.8)
        gem(48,103,114,26,13,8,'81a63a',.7)
        for s in (-1,1):gem(s*21,78,168,12,13,13,CREAM)

    # Pull the backing of raised embellishments towards the shoe at the instep.
    # Only the back is eased around the last, preserving the embroidered relief.
    if not high:
        for j in range(relief_start,len(verts)):
            x,y,z=verts[j]
            if z>106 and y>65:
                verts[j]=(x,y,z-min(34,(y-65)*.56)*min(1,(z-106)/44))

def compact(vertices,colors,triangles):
    # The poles and sole caps have one centre vertex after quantization.
    # Weld only identical colours, and remove zero-area triangles before
    # the runtime calculates smooth normals on the compressed mesh.
    lookup,remap,points,swatches,faces={},{},[],[],[]
    for j,(v,c) in enumerate(zip(vertices,colors)):
        key=tuple(round(q*10) for q in v),c
        if key not in lookup:
            lookup[key]=len(points)
            points.append(v)
            swatches.append(c)
        remap[j]=lookup[key]
    for tri in triangles:
        abc=tuple(remap[t] for t in tri)
        if len(set(abc))==3: faces.append(abc)
    return points,swatches,faces


out=bytearray(40*4)
for i,args in styles.items():
    verts,faces,colours=[],[],[]
    model(i,*args)
    verts,colours,faces=compact(verts,colours,faces)
    mesh=bpy.data.meshes.new("spool_%02d"%i)
    mesh.from_pydata(verts,[],faces)
    assert not mesh.validate() and len(colours)==len(mesh.vertices)
    out[i*4:i*4+4]=pack('<I',len(out))
    out.extend(pack('<2H',len(verts),len(faces)))
    for v,c in zip(mesh.vertices,colours):
        out.extend(pack('<3h',*(round(x*10) for x in v.co)))
        out.extend(c)
    for face in mesh.polygons:
        out.extend(pack('<3H',*face.vertices))
path=Path(sys.argv[-1])/'shoes.bytes'
path.write_bytes(out)
print('Validated',len(styles),'shoe styles:',len(out),'bytes')
