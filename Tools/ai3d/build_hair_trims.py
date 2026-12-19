"""Add non-dyeable ornaments to the two legacy hair templates in Blender.
Run from the project root with blender -b -t 4 --python build_hair_trims.py
Optionally pass -- <original Heads folder>. No atlas or expression changes.
"""
import sys
from math import cos, sin, pi
from pathlib import Path
import bmesh
import bpy
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from process_hy3d_assets import export_rigged_fbx


def trim(src, dest):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(src))
    obj = next(o for o in bpy.context.scene.objects if o.type == 'MESH')
    mesh = obj.data
    rig = obj.find_armature()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    expr = bm.loops.layers.uv["UVFaceExpr"]
    atlas = bm.loops.layers.uv["UVMap"]
    tint = bm.loops.layers.color.get("Col")
    if tint is None:
        tint = bm.loops.layers.float_color["Col"]
    weights = bm.verts.layers.deform.verify()
    head = obj.vertex_groups['Head'].index
    old = {lp.vert for f in bm.faces for lp in f.loops if lp[expr].uv.x < -.5}
    if old:
        bmesh.ops.delete(bm, geom=list(old), context='VERTS')
    cap = BVHTree.FromBMesh(bm)

    def part(points, tris, col):
        vs = [bm.verts.new(co) for co in points]
        for v in vs:
            v[weights][head] = 1.
        c = [(n/255)**1.18 for n in bytes.fromhex(col)]
        for ids in tris:
            f = bm.faces.new([vs[j] for j in ids])
            f.smooth = True
            for lp in f.loops:
                lp[atlas].uv = (0.5, 0.5)
                lp[expr].uv = (-1, 0)
                lp[tint] = (*c, 1)
    def basis(x, z):
        p, _, _, _ = cap.ray_cast(Vector((x,-1,z)),Vector((0,1,0)))
        yaw = x * 3.1
        frame = Matrix.Rotation(yaw,3,'Z') @ Matrix.Rotation(-.32,3,'X')
        return p,frame

    def bead(p, frame, sizes, col):
        # A rounded raised petal, embedded in the hair at its base.
        pts, faces = [], []
        for j in range(5):
            a = pi*(j/4-.5)
            for i in range(1 if j in (0,4) else 7):
                d = 2*pi*i/7
                pts.append(p+frame@Vector((sizes[0]*cos(d)*cos(a),
                                           sizes[1]*sin(d)*cos(a),sizes[2]*sin(a))))
        for i in range(7):
            a,b = 1+i,1+(i+1)%7
            faces.extend([(0,b,a),(22,a+14,b+14)])
            for n in (0,7):
                faces.append((n+a,n+b,n+b+7,n+a+7))
        part(pts, faces, col)
    if src.stem == "head_french_bob":
        p, axes = basis(-.194,1.228)
        axes = axes @ Matrix.Rotation(.28,3,'Y')
        points, faces = [], []
        for i in range(24):
            t = i*pi/12
            axis = Vector((cos(t),0,sin(t)))
            for j in range(8):
                a = j*pi/4
                q = Vector((.058*cos(t),-.014+.007*cos(t)**2,.024*sin(t)))
                points.append(p + axes @ (q + .009*(axis*cos(a)+Vector((0,sin(a),0)))))
                u,v=i*8+j,i*8+(j+1)%8
                faces.append((u,v,(v+8)%192,(u+8)%192))
        part(points, faces, 'FFBB3B')
        bead(p+axes@Vector((.039,-.017,0)),axes,(.013,.013,.013),'FFEFBE')
    else:
        flowers = ['FFF3DC','FF8FB1','FFDE91','FFF8E6','FF98BF','FFF4E0','FFCB63','FFB9C9','FFF8E7']
        for j in range(24):
            col=flowers[j%len(flowers)]
            t = (j-4)*pi/12
            out = Vector((sin(t),-cos(t),0))
            h = 1.307+.047*cos(t)+.012*cos(2*t)
            p = cap.ray_cast(Vector((0,0,h))+out,-out)[0]
            if p is None:
                raise RuntimeError("Flower has no attachment at "+str(j))
            axes = Matrix.Rotation(t,3,'Z') @ Matrix.Rotation(-.28,3,'X')
            for k in range(5):
                a = j*1.9+k*2*pi/5
                frame = axes @ Matrix.Rotation(a,3,'Y')
                bead(p+frame@Vector((0,-.005,.024)),frame,(.017,.014,.023),col)
            bead(p+axes@Vector((0,-.019,0)),axes,(.016,.014,.016),'FFBD32')
            if j%2==0:
                m = axes @ Matrix.Rotation(.94 if sin(t)>0 else -.94,3,'Y')
                bead(p+m@Vector((0,.005,.042)),m,(.015,.011,.028),'8DD898')
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    print("SEWN", src.stem, len(mesh.vertices), export_rigged_fbx(rig,[obj],dest))


if __name__ == '__main__':
    heads = Path("Assets/DressSort/ArtCdn/Heads")
    original = Path(sys.argv[-1]) if '--' in sys.argv else heads
    for name in ('head_french_bob','head_flower_crown'):
        asset = Path(name)/(name+'.fbx')
        trim(original/asset, heads/asset)

