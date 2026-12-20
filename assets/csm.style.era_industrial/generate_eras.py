#!/usr/bin/env python3
"""SPDX-License-Identifier: CC0-1.0
Original era architecture by KooshaPari. Shared mesh/export/schema/preview utilities
adapted from the operator-supplied CC0 ref/generate_american.py, not game assets.
Run using Blender 4.4.3 --background --factory-startup --python generate_eras.py.
"""
import sys, math, json, hashlib, shutil
from pathlib import Path
import bpy
ROOT=Path(__file__).resolve().parent
if ROOT.name.startswith('csm.style.era_'):
    ROOT=ROOT.parent
sys.path.insert(0,str(ROOT/'ref'))
try:
    import generate_american as ref
except ImportError:
    import reference_cc0_helpers as ref
MB=ref.MeshBuilder
W,A,T,M,D,R,G=ref.UV_WALL,ref.UV_ACCENT_STONE,ref.UV_ACCENT_TRIM,ref.UV_METAL,ref.UV_WOOD,ref.UV_ROOF,ref.UV_WIN_UPPER
SPECS={
'medieval':('e1b00001000040008000000000000001','Era_Medieval_HalfTimber','Era 0-1: Medieval Half-Timber & Timbered Burgage Style'),
'industrial':('e2b00001000040008000000000000002','Era_Industrial_RedBrick','Era 2: Early Industrial Red-Brick Mill & Tenement Style'),
'midcentury':('e3b00001000040008000000000000003','Era_MidCentury_Panelka','Era 3: Mid-20th W&R Prefab Panel & Modernist Style')}

def beam(mb,side,s0,z0,s1,z1,width=.12):
    dx,dz=s1-s0,z1-z0
    length=math.hypot(dx,dz)
    ox,oz=-dz/length*width/2,dx/length*width/2
    p=[ref.wall_to_world(side,s,d,z) for s,d,z in [(s0+ox,.15,z0+oz),(s1+ox,.15,z1+oz),(s1-ox,.15,z1-oz),(s0-ox,.15,z0-oz)]]
    mb.add_quad(*p,D)

def roof(mb,style,sub,shape,lod):
    sides=ref.EXPOSED_SIDES[shape]
    if style=='medieval':
        # Ridge follows Y. Seam edges stay exactly on the six metre grid.
        mb.add_quad((-3,-3,0),(0,-3,2.8),(0,3,2.8),(-3,3,0),R)
        mb.add_quad((0,-3,2.8),(3,-3,0),(3,3,0),(0,3,2.8),R)
        for side in ('S','N'):
            if side in sides:
                p=[ref.wall_to_world(side,s,0,z) for s,z in [(-3,0),(3,0),(0,2.8)]]
                mb.add_quad(p[0],p[1],p[2],p[2],W)
                if not lod:
                    beam(mb,side,-2.9,.05,0,2.75,.18)
                    beam(mb,side,0,2.75,2.9,.05,.18)
                    mb.add_wall_box(side,-.08,.08,0,.17,0,2.7,D)
        if not lod:
            for y in [i*.25-3 for i in range(24)]:
                mb.add_world_box(-.1,.1,y,y+.10,2.8,2.86,R,R)
    elif style=='industrial' and sub==6:
        # Factory north-light sawtooth, three identical 2m bays.
        for x in (-3,-1,1):
            mb.add_quad((x,-3,0),(x+1.7,-3,1.3),(x+1.7,3,1.3),(x,3,0),R)
            mb.add_quad((x+1.7,-3,1.3),(x+2,-3,0),(x+2,3,0),(x+1.7,3,1.3),G)
            if not lod:
                for y in (-2.98,2.98):
                    mb.add_quad((x,y,0),(x+2,y,0),(x+1.7,y,1.3),(x+1.7,y,1.3),W)
    else:
        mb.add_quad((-3,-3,.05),(3,-3,.05),(3,3,.05),(-3,3,.05),R)
        for side in sides:
            if lod: mb.add_wall_quad(side,-3,3,0,.65,0,A)
            else:
                mb.add_wall_box(side,-3,3,-.18,0,0,.65,A,uv_top=R)
                mb.add_wall_box(side,-3,3,-.22,.02,.65,.75,T)
        if style=='midcentury':
            mb.add_world_box(-1.2,1.2,-1,1,.05,2.4,A,R)
            if not lod:
                for x in (-2,2):
                    mb.add_world_box(x-.25,x+.25,-.3,.3,.05,.9,M,R)
                    mb.add_world_box(x-.35,x+.35,-.4,.4,.9,1.05,M,R)
    if not lod and style != 'medieval':
        # Raised standing seams on mill roofs, paver expansion strips on flat roofs.
        for i in range(12):
            x=-2.95+i*.5
            if style=='industrial' and sub==6:
                continue
            mb.add_world_box(x,x+.025,-3,3,.055,.08,R,R)
            mb.add_world_box(-3,3,x,x+.025,.055,.08,R,R)
    if not lod and style=='industrial' and sub==6:
        for start in (-3,-1,1):
            for y in [i*.25-2.95 for i in range(24)]:
                p=[(start,y,.015),(start+1.7,y,1.315),(start+1.7,y+.025,1.315),(start,y+.025,.015)]
                mb.add_quad(*p,M)
    if not lod:
        # Roof trim retained as geometry, not baked photo detail.
        for side in sides:
            mb.add_wall_box(side,-2.98,2.98,0,.06,0,.12,T)

def wall(mb,style,sub,shape,lod):
    for side in ref.EXPOSED_SIDES[shape]:
        mb.add_wall_quad(side,-3,3,0,6,0,W)
        if not lod:
            mb.add_wall_box(side,-3,3,0,.12,-.25 if sub<2 else 0,.45 if sub<2 else .18,A)
        for st in range(2):
            z=3*st
            for cx in (-1.5,1.5):
                isdoor=sub<2 and st==0 and cx<0
                z0=z+(.0 if isdoor else .85)
                z1=z+2.4
                uv=ref.UV_DOOR if isdoor else G
                # Midcentury recesses: true setback glazed back, slab and sidewalls.
                recess=style=='midcentury' and sub in (2,3,5) and cx<0
                depth=.025 if not recess else .035
                mb.add_wall_quad(side,cx-.65,cx+.65,z0,z1,depth,uv)
                if lod: continue
                if recess:
                    mb.add_wall_box(side,cx-.82,cx+.82,.03,.75,z+.18,z+.34,A,uv_top=R)
                    for edge in (cx-.82,cx+.72):
                        mb.add_wall_box(side,edge,edge+.10,.04,.75,z+.34,z+2.7,A)
                    mb.add_wall_box(side,cx-.82,cx+.82,.68,.75,z+1.25,z+1.33,M)
                    for k in range(7):
                        sx=cx-.75+k*.25
                        mb.add_wall_box(side,sx,sx+.025,.69,.73,z+.34,z+1.25,M)
                else:
                    mb.add_wall_box(side,cx-.75,cx+.75,0,.14,z1,z1+.13,M if style=='industrial' else D if style=='medieval' else A)
                    mb.add_wall_box(side,cx-.76,cx+.76,0,.18,z0-.12,z0,A)
                if style=='medieval':
                    for edge in (cx-.96,cx+.68):
                        mb.add_wall_box(side,edge,edge+.28,.02,.10,z+.8,z+2.4,D)
                        for dz in (1.05,1.75):
                            mb.add_wall_box(side,edge,edge+.28,.10,.13,z+dz,z+dz+.07,M)
                elif style=='industrial':
                    # Segmental brick arch with iron spring-line lintel.
                    for k in range(11):
                        a0=math.pi*k/11
                        a1=math.pi*(k+1)/11
                        pts=[ref.wall_to_world(side,cx+r*math.cos(a),.18,z1+r*.48*math.sin(a)) for r,a in [(.84,a0),(.84,a1),(.65,a1),(.65,a0)]]
                        mb.add_quad(*pts,A)
                    for edge in (cx-.8,cx+.7):
                        mb.add_wall_box(side,edge,edge+.1,0,.12,z0,z1,W)
            if not lod:
                if style=='medieval':
                    mb.add_wall_box(side,-3,3,0,.15,z+2.82,z+3,D)
                    for x in (-2.9,0,2.78):
                        mb.add_wall_box(side,x,x+.12,0,.15,z,z+2.85,D)
                    for x in (-2.8,.10):
                        beam(mb,side,x,z+.45,x+1.05,z+2.72)
                elif style=='industrial':
                    mb.add_wall_box(side,-3,3,0,.18,z+2.8,z+3,A)
                    for x in (-2.95,2.72):
                        mb.add_wall_box(side,x,x+.22,0,.18,z,z+2.8,W)
                else:
                    mb.add_wall_box(side,-3,3,0,.10,z+2.85,z+3,A)
                    for x in (-2.98,-.03,2.92):
                        mb.add_wall_box(side,x,x+.06,.005,.025,z,z+2.85,M)
                    if sub%2:
                        mb.add_wall_box(side,.1,.5,0,.03,z+.3,z+2.8,T)

def run(style):
    ident,item,title=SPECS[style]
    folder=ROOT/('csm.style.era_'+style)
    source=folder/'Source'
    source.mkdir(parents=True,exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for sub,shapes in ref.SHAPES_BY_ROW.items():
        for i,shape in enumerate(shapes):
            for lod in (False,True):
                mb=MB()
                (roof if sub>=6 else wall)(mb,style,sub,shape,lod)
                obj=mb.to_object(f's{sub}_{shape}'+('_LOD1' if lod else ''),(i*10+(60 if lod else 0),sub*10,0))
                if not lod:
                    if sub<6:
                        for side in ref.EXPOSED_SIDES[shape]:
                            ref.add_anchor(obj,'Facade',1,ref.wall_to_world(side,0,.2,3.2),ref.SIDE_ANCHOR_RZ[side])
                    elif style=='midcentury':
                        ref.add_anchor(obj,'Roof',1,(2,2,.06),0)
    path=str(source/'Blocks.fbx')
    bpy.ops.export_scene.fbx(filepath=path,object_types={'MESH','EMPTY'},add_leaf_bones=False,bake_anim=False)
    stats=ref.verify_fbx(path)
    assert stats['max_lod1_ratio_pct'] <= 10, stats
    cfg=dict(mod_id=ident,item_name=item,title=title,description='Clean-room CC0-1.0 procedural '+title+' for Citystate Metropolis.',family='estate:MC:MidRise',template='0',height=6.0,storeys=2,allow_flora=False,preview_wall_tint=(1,1,1),preview_accent_tint=(1,1,1),preview_roof_tint=(1,1,1))
    size=ref.render_cycles_preview(style,cfg,str(folder),str(source))
    if size>=1048576:
        import subprocess
        subprocess.run(['/Applications/Xcode.app/Contents/Developer/usr/bin/python3','-c',
            'from PIL import Image; import sys; p=sys.argv[1]; im=Image.open(p); im.quantize(colors=192).save(p,optimize=True)',str(folder/'preview.png')],check=True)
        size=(folder/'preview.png').stat().st_size
    assert size<1048576, size
    for file in (Path(__file__),ROOT/'gen_textures_era.py'):
        shutil.copy2(file,folder/file.name)
    shutil.copy2(ROOT/'ref'/'generate_american.py',folder/'reference_cc0_helpers.py')
    # Copies are self-contained: source script imports the local helper when ref/ absent.
    copied=folder/Path(__file__).name
    copied.write_text(copied.read_text().replace('try:
    import generate_american as ref
except ImportError:
    import reference_cc0_helpers as ref','try:\n    try:
    import generate_american as ref
except ImportError:
    import reference_cc0_helpers as ref\nexcept ImportError:\n    import reference_cc0_helpers as ref'))
    ref.write_manifests_and_evidence(style,cfg,str(folder),str(source),stats,size)
    evidence=folder/'LICENSE-EVIDENCE.md'
    text=evidence.read_text().replace('Blender 5.3.0','Blender 4.4.3')
    text+='\n## Dedication and source disclosure\nTo the extent permitted by law, KooshaPari dedicates these original procedural outputs to the public domain under CC0 1.0 Universal: https://creativecommons.org/publicdomain/zero/1.0/ . No warranty. No external mesh, texture, photograph, or game content was used. Operator-supplied CC0 reference code provided mesh, schema, export, verification and preview utilities, not imported building assets. Era geometry and atlas synthesis are original. This is not a claim of independent reimplementation of those utility functions.\n'
    evidence.write_text(text)
    (ROOT/(style+'-verification.json')).write_text(json.dumps(stats,indent=2))
    print('ERA COMPLETE',style,flush=True)

if __name__=='__main__':
    # Blender 4.4 uses Nishita rather than the later multiple scattering enum.
    import inspect
    code=inspect.getsource(ref.render_cycles_preview).replace('"MULTIPLE_SCATTERING"','"NISHITA"').replace('scene.cycles.samples = 32','scene.cycles.samples = 16')
    exec(code,ref.__dict__)
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    for style in (args or list(SPECS)):
        run(style)
