"""Pre-bake diffuse moulded UI sprites. Run with Pillow and NumPy, no runtime shaders."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[2] / "Assets/DressSort"
OUT = ROOT / "AtlasSources/Ui3D"
S = 2


def xy(*a):
    return tuple(round(v*S) for v in a)


def canvas(w, h):
    return Image.new("RGBA", xy(w,h))


def save(im, key):
    im.resize((im.width//S, im.height//S), Image.Resampling.LANCZOS).save(OUT / f"soft_{key}.png", optimize=True)


def rgb(value):
    return np.array(list(bytes.fromhex(value)), dtype=np.float32)


def paint(im, color, mask, dy=0):
    layer = Image.new("RGBA", im.size, '#' + color)
    layer.putalpha(mask)
    im.alpha_composite(layer, (0, round(dy*S)))


def pad(w, h, r, depth, colors, bevel):
    # SDF of an extruded rounded rectangle, a broad key light and cool ambient fill.
    im = canvas(w,h)
    y,x = np.indices((im.height, im.width),dtype=np.float32)/S
    y -= (h-depth)/2
    x -= w/2
    hw,hh = w/2-5, (h-depth)/2-4
    def dist(dy):
        a,b = abs(x)-hw+r, abs(y-dy)-hh+r
        return np.hypot(a.clip(0),b.clip(0))+np.maximum(a,b).clip(max=0)-r
    d = dist(0)
    edge = np.minimum(d,dist(depth-4))
    ny,nx = np.gradient(d,1/S)
    t = ((y/hh+1)*.5).clip(0,1)
    b = ((d+bevel)/bevel).clip(0,1)**1.5
    top,mid,side,base = map(rgb,colors.split())
    face = top + (mid-top)*t[...,None]
    light = (-ny*.74-nx*.36)*b - .27*b*b
    face = face + light[...,None]*72
    face += (np.exp(-((x/hw+.36)**2*1.4+(y/hh+.47)**2*4)) * 12)[...,None]
    # soft rolled upper lip, no specular stripe
    face += (np.exp(-((d+bevel*.29)/(bevel*.24))**2) * (1-ny)*9)[...,None]
    edgecolor = side+(base-side)*((d/(depth-3)).clip(0,1)**1.4)[...,None]
    edgecolor += (-nx*18)[...,None]
    result = np.where((d<0)[...,None],face,edgecolor)
    data = np.dstack([result, (edge<0)*255]).clip(0,255).astype('uint8')
    obj = Image.fromarray(data)
    paint(im, '130d31', obj.getchannel('A').filter(ImageFilter.GaussianBlur(2*S)).point(lambda v:v*.65), 3)
    im.alpha_composite(obj)
    return im


colors = {
    "blue":"52cbff 157af0 114cbf 162c84",
    "mint":"39e8cd 00b5ad 008684 075675",
    "violet":"b489ff 8344ec 6121be 401e87",
    "mango":"ffda50 ff9416 d6620b 9a3d10",
    "lime":"9eee39 49c002 2a8d09 245907",
    "rose":"ff8299 ef305d bf174f 83164b",
    "slate":"625c92 423c72 302755 201937",
    "cream":"fff9eb ffe4bc e7b48e a87370"
}


def puff(mask, tint="fffdf3", shade="b4c6e1", reach=6):
    # Rounded rims sculpted from the coverage field.
    z = np.asarray(mask.filter(ImageFilter.GaussianBlur(S*reach)),dtype=np.float32)/255
    gy,gx = np.gradient(z)
    light = np.clip((gx*.6+gy)*S*reach*1.7,-1,1)
    c = rgb(shade)+(rgb(tint)-rgb(shade))*((z-.3)/.7).clip(0,1)[...,None]
    c += light[...,None]*84
    out = canvas(mask.width//S, mask.height//S)
    paint(out,'180e44',mask.filter(ImageFilter.GaussianBlur(S*3)).point(lambda v:v*.45),6)
    paint(out,shade,mask,3)
    out.alpha_composite(Image.fromarray(np.dstack([c,np.asarray(mask)]).clip(0,255).astype('uint8')))
    return out


def symbol(key):
    m=Image.new("L",xy(160,160))
    d=ImageDraw.Draw(m)
    def line(points,width):
        d.line([xy(*p) for p in points],255,width*S,joint='curve')
        for x,y in points:
            d.ellipse(xy(x-width/2,y-width/2,x+width/2,y+width/2),255)
    def triangle(points):
        d.polygon([xy(*p) for p in points],255)
        line(points+[points[0]],8)
    if key=="swap":
        line([(23,48),(114,48)],19)
        triangle([(101,21),(137,48),(101,75)])
        line([(46,104),(137,104)],19)
        triangle([(59,77),(23,104),(59,131)])
    if key=="undo":
        d.arc(xy(50,43,138,127),270,450,255,23*S)
        line([(58,54),(94,54)],23)
        line([(61,116),(94,116)],23)
        triangle([(61,20),(19,54),(61,88)])
    if key=="shuffle":
        d.rounded_rectangle(xy(25,21,135,131),24*S,255)
        for x,y in [(54,50),(106,50),(80,76),(54,102),(106,102)]:
            d.ellipse(xy(x-10,y-10,x+10,y+10),0)
        m=m.rotate(-14,Image.Resampling.BICUBIC)
    if key=="pause":
        for x in [38,91]:
            d.rounded_rectangle(xy(x,28,x+31,121),10*S,255)
    if key=="hook":
        d.arc(xy(61,12,99,50),180,445,255,12*S)
        line([(80,46),(80,61),(19,104),(19,113),(141,113),(141,104),(80,61)],13)
    if key=="play":
        triangle([(48,24),(125,76),(48,128)])
    if key=="star":
        path=[]
        for i in range(10):
            a=i*np.pi/5
            r=65 if i%2==0 else 35
            path.append((80+r*np.sin(a),75-r*np.cos(a)))
        d.polygon([xy(*p) for p in path],255)
        line(path+[path[0]],9)
    if key=="star":
        return puff(m,"ffda43","ff8c0a",12)
    if key=="hook":
        return puff(m,"ffdf6a","ff9122",5)
    return puff(m)


def ribbon():
    # Short, folded cloth ends, with a shallow arch and a heavyweight sewn title.
    im=canvas(860,270)
    d=ImageDraw.Draw(im)
    for flip in [False,True]:
        def pts(xs):
            return [xy(860-x if flip else x,y) for x,y in xs]
        d.polygon(pts([(14,105),(148,66),(148,246),(10,251),(50,165)]),'#9a204f')
        d.polygon(pts([(14,98),(148,65),(148,225),(10,242),(50,165)]),'#e43458')
        d.polygon(pts([(85,195),(148,246),(150,135)]),'#801d49')
    tile=pad(714,180,40,15,'ff6179 f3284a cc1948 9c164c',24)
    mask=Image.new('L',tile.size)
    font=ImageFont.truetype(str(ROOT/'Resources/Fonts/UiFont.ttf'),S*100)
    dr=ImageDraw.Draw(mask)
    for i,ch in enumerate("整理完成"):
        dr.text(xy(186+i*114,78),ch,font=font,anchor="mm",fill=255,stroke_width=1)
    paint(tile,"8c1236",mask.filter(ImageFilter.MaxFilter(15)),5)
    paint(tile,"fffdec",mask)
    src=np.asarray(tile)
    for ix in range(tile.width):
        y=round((8+38*(ix/tile.width*2-1)**2)*S)
        im.alpha_composite(tile,(ix+73*S,y),(ix,0,ix+1,tile.height))
    return im


def backdrop():
    y,x=np.indices((896,512),dtype=np.float32)
    x,y=(x-256)/256,(y-418)/280
    r=np.hypot(x,y)
    glow=np.exp(-r*r*1.1)
    c=rgb('161432')+(rgb('514684')-rgb('161432'))*glow[...,None]
    c+=(rgb('9b5370')*.48)*np.exp(-r*r*3)[...,None]
    Image.fromarray(c.astype('uint8')).save(OUT/'soft_theatre.png')
    y,x=np.indices((512,512),dtype=np.float32)
    x,y=(x-256)/256,(y-256)/256
    r=np.hypot(x,y)
    a=np.arctan2(y,x)
    beams=(.5+.5*np.cos(a*15))**.85
    opacity=np.clip(1-r,0,1)**1.7*(128+125*beams)
    layer=Image.new("RGBA",(512,512),"#ffdfac")
    layer.putalpha(Image.fromarray(opacity.astype('uint8')))
    layer.save(OUT/'soft_rays.png')


if __name__=="__main__":
    for key in ['blue','mint','violet','mango','slate']:
        save(pad(220,218,56,23,colors[key],30),key)
    for key in ['blue','lime','mango','rose','slate']:
        save(pad(508,140,39,19,colors[key],20),'bar_'+key)
    for key in ['swap','undo','shuffle','hook','pause','play','star']:
        save(symbol(key),key+'_icon')
    save(pad(296,112,42,14,colors['slate'],21),'counter')
    save(pad(90,90,39,10,colors['rose'],15),'badge')
    save(ribbon(),'ribbon')
    backdrop()
