"""Incremental F environment pass for Lvl_TwoRoom_Blockout. Run in UE Python.
Only the dedicated cosmetic set is rebuilt. Gameplay and collision stay on the
original actors. Run with -ExecutePythonScript in an editor with the map unlocked.
"""
import math
import sys
from pathlib import Path
from collections import defaultdict
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import build_two_room_layout as layout
import watching_eye_materials as wm

TAG='OFFAIR_ART_WATCHING_EYE'
V=u.Vector
E=layout.ACTORS
pi=math.pi
cos,sin=math.cos,math.sin
mats={}
actors={}
parts=defaultdict(list)


def spawn(cls, name, pos, folder, rot=None):
    a=E.spawn_actor_from_class(cls,V(*pos),rot or u.Rotator())
    a.set_actor_label('OA_F_'+name)
    a.set_folder_path('OFFAIR_Art_F/'+folder)
    a.set_editor_property('tags',[TAG])
    a.set_actor_enable_collision(False)
    return a


def surface(group,mat,cols,rows,point):
    """Parametric sheet. Separate sheets keep deliberate crease normals."""
    verts=[point(i/cols,j/rows) for j in range(rows+1) for i in range(cols+1)]
    parts[group,mat].append((cols,rows,verts))


def quad(group,mat,a,b,c,d):
    parts[group,mat].append((1,1,[a,b,d,c]))


def flat(group,mat,fn,x0,x1,y0,y1,h):
    quad(group,mat,fn(x0,y0,h),fn(x1,y0,h),fn(x1,y1,h),fn(x0,y1,h))


def band(group,mat,fn,points,offset,depth):
    for p,q in zip(points,points[1:]):
        quad(group,mat,fn(*p,offset),fn(*q,offset),fn(*q,offset+depth),fn(*p,offset+depth))


def disc(group,mat,fn,cx,cz,radius,depth,r0=.02,steps=56):
    def f(t,s):
        r=r0+(radius-r0)*s
        return fn(cx+r*cos(2*pi*t),cz+r*sin(2*pi*t),depth)
    surface(group,mat,steps,1,f)


def lathe(group,mat,fn,cx,cz,profile,steps=72):
    for (r,h),(r2,h2) in zip(profile,profile[1:]):
        def f(t,s):
            rad=r+(r2-r)*s
            return fn(cx+rad*cos(2*pi*t),cz+rad*sin(2*pi*t),h+(h2-h)*s)
        surface(group,mat,steps,1,f)


def section(group,mat,fn,x0,x1,z0,z1,h0,h1):
    path=[(x0,z0),(x1,z0),(x1,z1),(x0,z1),(x0,z0)]
    flat(group,mat,fn,x0,x1,z0,z1,h1)
    flat(group,mat,fn,x1,x0,z0,z1,h0)
    band(group,mat,fn,path,h0,h1-h0)


def bake(group,key,sheets,*,pivot=None,finishes=None,asset_only=False):
    verts,uvs,tris=[],[],[]
    origin=pivot or [sum(axis)/len(axis) for axis in zip(*(v for _,_,points in sheets for v in points))]
    for sheet,(width,height,points) in enumerate(sheets):
        start=len(verts)
        for i,p in enumerate(points):
            verts.append(V(*(x-y for x,y in zip(p,origin))))
            if finishes is not None:
                uvs.append(u.Vector2D(*finishes[sheet](p)))
            else:
                uvs.append(u.Vector2D((i%(width+1))/width,(i//(width+1))/height))
        for j in range(height):
            for i in range(width):
                a=start+j*(width+1)+i
                b=a+width+1
                tris.extend((u.IntVector(a,b,a+1),u.IntVector(a+1,b,b+1)))
    buffers=u.GeometryScriptSimpleMeshBuffers()
    buffers.set_editor_properties({'vertices':verts,'triangles':tris,'uv0':uvs})
    dyn=u.DynamicMesh()
    u.GeometryScript_MeshEdits.append_buffers_to_mesh(dyn,buffers)
    assert dyn.get_triangle_count()==len(tris)
    u.GeometryScript_Normals.set_per_vertex_normals(dyn)
    name=group+'_'+key
    path=wm.ROOT+'/SM_F_'+name
    if wm.ASSETS.does_asset_exist(path):
        mesh=u.load_asset(path)
        opts=u.GeometryScriptCopyMeshToAssetOptions()
        if finishes is not None:
            opts.set_editor_properties({'replace_materials':True,'new_materials':[mats[key]]})
        _,outcome=u.GeometryScript_AssetUtils.copy_mesh_to_static_mesh(dyn,mesh,opts,u.GeometryScriptMeshWriteLOD())
    else:
        opts=u.GeometryScriptCreateNewStaticMeshAssetOptions()
        opts.set_editor_property('enable_collision',False)
        opts.set_editor_property('enable_recompute_normals',False)
        mesh,outcome=u.GeometryScript_NewAssetUtils.create_new_static_mesh_asset_from_mesh(dyn,path,opts)
    assert mesh and 'SUCCESS' in str(outcome),str(outcome)
    mesh.set_material(0,mats[key])
    assert wm.ASSETS.save_loaded_asset(mesh,False)
    if asset_only:
        return mesh
    a=spawn(u.StaticMeshActor,name,origin,group)
    c=a.static_mesh_component
    c.set_static_mesh(mesh)
    c.set_collision_enabled(u.CollisionEnabled.NO_COLLISION)
    c.set_cast_shadow(key not in ('Tally','Tungsten','Opal') and group!='Horizon')
    return a


def spotlight(label,pos,target,candela,color,cone=35):
    rot=u.MathLibrary.find_look_at_rotation(V(*pos),V(*target))
    a=spawn(u.SpotLight,label,pos,'Light',rot)
    c=a.light_component
    c.set_mobility(u.ComponentMobility.MOVABLE)
    c.set_cast_shadows(False)
    c.set_editor_property('intensity_units',u.LightUnits.CANDELAS)
    c.set_editor_property('attenuation_radius',math.dist(pos,target)*1.7)
    c.set_editor_property('source_radius',14)
    c.set_editor_property('inner_cone_angle',cone*.28)
    c.set_editor_property('outer_cone_angle',cone)
    c.set_light_color(u.LinearColor(*color,1))
    c.set_intensity(candela)

def watching_eye(*,lighting=True):
    # The lens, support and porcelain lids have independent static meshes.
    def face(y,z,d):
        return (4774-d,2180+y,905+z)
    group='Eye'
    section(group,'Graphite',face,210,1270,-39,39,30,135)
    section(group,'Nickel',face,360,1160,-21,21,136,139)
    for x in (505,1130):
        lathe(group,'Graphite',face,x,0,[(69,26),(69,165),(58,180),(1,180)])
        disc(group,'Nickel',face,x,0,45,181,38)
        disc(group,'Iris',face,x,0,32,181)
    lathe(group,'Graphite',face,0,0,[(354,-15),(354,112),(334,164),(323,182),(283,186),(280,149)])
    lathe(group,'Nickel',face,0,0,[(325,176),(317,189),(306,190),(302,180)])
    lathe(group,'Void',face,0,0,[(297,178),(288,190),(279,185),(278,135),(.1,135)])
    # Separate overlapping curved blades spiralling into a dark optical centre.
    for i in range(10):
        def blade(t,s):
            r=79+198*s
            a=2*pi*(i+t*.965)/10+1.14*(1-s)**1.65
            return face(r*cos(a),r*sin(a),151+6*t+9*s)
        surface(group,'Iris' if i%2 else 'Graphite',6,18,blade)
    disc(group,'Void',face,0,0,81,158)
    disc(group,'Nickel',face,0,0,81,159,77)
    disc(group,'Iris',face,-24,22,14,160)
    lathe(group,'Graphite',face,259,130,[(38,170),(37,211),(31,217),(1,217)])
    disc(group,'Tally',face,259,130,21,219)
    disc(group,'Opal',face,254,136,5,220)
    # The opposing tips taper on different sides, like the two lids of an eye.
    for sign in (-1,1):
        def lid(t,s):
            x=1580*t-903
            bow=sin(pi*t)**1.2
            rim=21+226*bow+36*sin((t-.4)*pi)
            lip=sin(pi*t)**.74*(140+48*bow)
            roll=pi*s*.8
            return face(x*sign,sign*(rim+lip*(1-cos(roll))*.58),
                        100+162*bow+82*sin(roll)-192*s*s)
        surface(group,'Porcelain',70,12,lid)
        def lining(t,s):
            x,z,y=lid(t,0)
            return (x+48*s,z,y-sign*16*s*sin(pi*t))
        surface(group,'Nickel',70,2,lining)
    if lighting:
        spotlight('IrisWash',(3820,1640,1190),(4620,2160,940),680,(1,.7,.5),39)
        spotlight('EyeCool',(3950,3020,1080),(4670,2290,900),1100,(.53,.7,1),37)


def aperture(group,mat,face,x,z,r,d):
    # Three curved vanes around a central open aperture.
    for i in range(3):
        def vane(t,s):
            radius=r*(.345+.655*s)
            angle=2*pi*(i+.035+.93*t)/3 + (1-s)*.94
            return face(x+radius*cos(angle),z+radius*sin(angle),d)
        surface(group,mat,22,7,vane)


def wordmark():
    def face(x,z,d):
        return (4780-d,423+x*82,658+z*82)
    group='Eye'
    aperture(group,'Opal',face,-1.11,.5,.92,14)
    disc(group,'Nickel',face,-1.11,.5,1.,11,.964)
    paths={
        'R':[(0,0),(0,1),(.52,1),(.72,.83),(.72,.62),(.51,.46),(0,.46),(.38,.46),(.78,0)],
        'E':[(.7,1),(0,1),(0,.51),(.56,.51),(0,.51),(0,0),(.7,0)],
        'H':[(0,1),(0,0),(0,.5),(.73,.5),(.73,0),(.73,1)],
        'A':[(0,0),(.4,1),(.8,0),(.67,.31),(.13,.31)],
        'S':[(.7,.9),(.58,1),(.15,1),(0,.85),(0,.65),(.15,.52),(.56,.48),(.71,.35),(.71,.14),(.56,0),(.14,0),(0,.1)],
        'L':[(0,1),(0,0),(.67,0)]}
    for i,letter in enumerate('REHEARSAL'):
        for (x,y),(X,Y) in zip(paths[letter],paths[letter][1:]):
            r=.073/math.hypot(X-x,Y-y)
            a,b=(Y-y)*r,(x-X)*r
            x+=i*1.09
            X+=i*1.09
            pts=[(x+a+b,y+b-a),(X+a-b,Y+b+a),(X-a-b,Y-b+a),(x-a+b,y-b-a)]
            quad(group,'Opal',*[face(*p,13) for p in pts])
            band(group,'Nickel',face,pts+[pts[0]],1,12)


def gallery(group,fn,length):
    # An opaque dark control booth behind a curved porcelain reveal. No audience actors.
    section(group,'Stone',fn,0,length,415,966,-48,0)
    start,end=112,length-112
    section(group,'Glass',fn,start,end,506,847,3,14)
    for side in (-1,1):
        def lip(t,s):
            x=start+(end-start)*t
            edge=abs(2*t-1)**8
            return fn(x,675+side*(133-128*edge+105*s+24*sin(t*2*pi)),
                      16+(60+155*(1-edge))*sin(pi*s)**.60)
        surface(group,'Porcelain',90,12,lip)
        def inner(t,s):
            x=start+(end-start)*t
            edge=abs(2*t-1)**8
            return fn(x,675+side*(133-128*edge+24*sin(t*2*pi)-12*s),16+56*s)
        surface(group,'Nickel',80,2,inner)
    for i in range(1,int(length/146)):
        x=145*i+70
        if x>end-30:break
        section(group,'Graphite',fn,x-3,x+3,489,855,14,17)
        if i%3==1:
            disc(group,'Tally',fn,x+21,668+22*sin(i),4.4,20,steps=12)
    section(group,'Graphite',fn,0,length,955,979,-54,15)


def floodlights(group,fn,x,z):
    section(group,'Graphite',fn,x-15,x+15,480,z,-40,2)
    section(group,'Nickel',fn,x-122,x+122,z-73,z+73,-16,2)
    section(group,'Graphite',fn,x-116,x+116,z-67,z+67,3,20)
    for ix in range(-2,3):
        for iy in (-1,1):
            disc(group,'Nickel',fn,x+ix*45,z+iy*27,22,23,steps=16)
            disc(group,'Tungsten',fn,x+ix*45,z+iy*27,17,25,steps=16)


def portico(group,fn):
    # Inner edges coincide with the existing 600 cm shutter, keeping its opening clear.
    for side in (-1,1):
        def jamb(t,s):
            angle=min(1,t*1.4)*pi/2
            x=198+cos(angle)*(121+57*s)
            z=320+sin(angle)*(115+55*s)
            if t>1/1.4:x=198*(1-(t-1/1.4)*3.5)
            return fn(side*x,z,48+22*sin(pi*s))
        surface(group,'Porcelain',32,8,jamb)
        surface(group,'Porcelain',1,8,lambda t,s:fn(side*(319+57*s),t*320,48+22*sin(pi*s)))
        section(group,'Graphite',fn,side*317,side*375,0,320,14,48)
    section(group,'Tungsten',fn,-94,94,425,433,38,56)


def cover(index):
    # Rounded ceramic caps follow the original three footprints. All hit surfaces
    # remain on the layout meshes. The graphite insert stays close to the collision.
    base=actors['Cover'+str(index)]
    p=base.get_actor_location()
    for a in (base,actors['CoverCap'+str(index)],actors['CoverStripe'+str(index)]):
        a.static_mesh_component.set_visibility(False)
    def corner(t,r):
        a=2*pi*t
        def taper(x):
            return math.copysign(abs(x)**.18,x)
        return r*taper(cos(a)),r*taper(sin(a))
    def skin(t,s):
        x,y=corner(t,130-4*s)
        return (p.x+x,p.y+y,3+217*s)
    surface('Set','Graphite',128,1,skin)
    def edge(t,s):
        r=132-16*(s**4)
        x,y=corner(t,r)
        bottom=55+105*(y/264+.5)+12*cos(4*pi*t)
        return (p.x+x,p.y+y,bottom+(226-bottom)*(1-(1-s)**2))
    surface('Set','Porcelain',128,12,edge)
    surface('Set','Nickel',128,1,lambda t,s:(*edge(t,0)[:2],edge(t,0)[2]-4*s))
    surface('Set','Porcelain',128,1,lambda t,s:(p.x+corner(t,116-.999*s*116)[0],p.y+corner(t,116-.999*s*116)[1],226))
    # Fluting on the face below the ceramic lip.
    for i in range(-12,13):
        y=i*8.
        h=53+105*(y/264+.5)
        x=-130*(1-abs(y/130)**(1/.18))**.18
        quad('Set','Iris',(p.x+x-1,p.y+y,7),(p.x+x-1,p.y+y+2,7),
             (p.x+x+1,p.y+y+2,h),(p.x+x+1,p.y+y,h))


def architecture():
    east=lambda y,z,d:(4800-d,y,z)
    west=lambda y,z,d:(d,3600-y,z)
    south=lambda x,z,d:(x,d,z)
    north=lambda x,z,d:(4800-x,3600-d,z)
    gallery('Studio',south,4800)
    gallery('Studio',north,4800)
    gallery('Studio',west,3600)
    section('Studio','Stone',east,0,3600,500,999,-48,12)
    section('Studio','Graphite',east,0,3600,999,1021,-48,12)
    for x in (335,3160):
        floodlights('Studio',east,x,1225)
    for x in (980,2670):
        floodlights('Studio',west,x,1130)
    gallery('Lab',lambda y,z,d:(8800-d,y+2600,z),3600)
    gallery('Lab',lambda x,z,d:(8800-x,2600+d,z),3600)
    for n,fn in enumerate((lambda y,z,d:(5200+d,6200-y,z),lambda x,z,d:(x+5200,6200-d,z))):
        section('Lab','Stone',fn,0,3600,480,753,-45,8)
        section('Lab','Graphite',fn,0,3600,751,774,-49,14)
        for x in (520,2980):
            floodlights('Lab',fn,x,964)
    portico('Studio',lambda y,z,d:east(y+1800,z,d))
    portico('Lab',lambda y,z,d:(8800-d,4400+y,z))
    portico('Lab',lambda x,z,d:(6000+x,2600-d,z))
    for i in range(3):
        cover(i)
    # Stepped recesses on the corridor's outer wall and lighting coves at the turn.
    for x in (5010,5390,5770,6150):
        wall=lambda y,z,d:(x+y,1500+d,z)
        section('Set','Graphite',wall,-138,138,42,390,13,17)
        section('Set','Glass',wall,-131,131,56,376,17,19)
        section('Set','Porcelain',wall,-150,150,380,407,17,29)
        section('Set','Tungsten',wall,-92,92,370,378,19,24)
    turn=lambda x,z:(6280,x,z)
    for y in (1690,1760,1830):
        for s in (-1,1):
            quad('Set','Opal',turn(y,196+s*58),turn(y+23,196+s*58),turn(y+69,196),turn(y+46,196))
    watching_eye()
    wordmark()


def assign(key,mat):
    actors[key].static_mesh_component.set_material(0,mats[mat])


def dress():
    walls=('TutorialWest','TutorialSouth','TutorialNorth','TutorialEastSouth','TutorialEastNorth',
           'PuzzleWest','PuzzleNorth','PuzzleSouthWest','PuzzleSouthEast','PuzzleEastSouth','PuzzleEastNorth',
           'CorridorSouth','CorridorOuter','CorridorInnerEast','CorridorInnerNorth','BHallSouth','BHallNorth')
    for name in walls:
        assign(name,'Stone')
    for name in ('TutorialFloor','PuzzleFloor','CorridorEast','CorridorNorth','BHall','VistaPlatform','Arena_Datum'):
        assign(name,'Floor' if name!='Arena_Datum' else 'Plaza')
    for name in ('TutorialGate','RegionExitGate'):
        assign(name,'Gate')
    for name,a in actors.items():
        if not isinstance(a,u.StaticMeshActor):continue
        if name.startswith(('Dome_Rib','Dome_Ring')):
            assign(name,'Iris')
        elif name.endswith('_Band24') or name.endswith('_LocalScreen') or name.endswith('_Lintel') or '_Jamb' in name:
            assign(name,'Graphite')
        elif (name.endswith(('_Band410','_Band458')) or '_Seam' in name
              or name.startswith(('RouteA_','RouteD1_','CombatBoundary_','PuzzleRoute_','ExitRoute_'))
              or str(a.get_folder_path()).endswith('FloorDetails') or '_LED' in name):
            a.static_mesh_component.set_visibility(False)
        elif name.startswith('LabDoorLight'):
            a.static_mesh_component.set_visibility(False)
        elif name.startswith('Vista_Band'):
            assign(name,'Opal')
        elif name.startswith('Vista_Block'):
            assign(name,'Stone')
    for name in ('TitlePlate','Title','TitleSub','PuzzleTitleSub'):
        actors[name].set_actor_hidden_in_game(True)
    assign('Dome_Shell','Sky')
    # Distant buildings stay beyond the non-playable lower platform.
    for i in range(8):
        a=actors['Vista_Block'+str(i)]
        p=a.get_actor_location()
        size=a.get_actor_scale3d()*100
        def fn(y,z,d):
            return p.x-size.x*.5-d,p.y+y,z
        top=p.z+size.z*.5
        for j in range(2):
            section('Horizon','Glass',fn,-size.y*.44,size.y*.44,top-250-j*230,top-134-j*230,1,7)
            for k in range(-6,7):
                if (k*31+i*2+j*5)%8<4:
                    y=k*size.y*.059
                    section('Horizon','Porcelain',fn,y-30,y+30,top-220-j*230,top-151-j*230,9,11)
        section('Horizon','Porcelain',fn,-size.y*.51,size.y*.51,top-120,top-80,0,87)
        section('Horizon','Graphite',fn,-11,11,top,top+300,-104,-72)
        section('Horizon','Tally',fn,-17,17,top+300,top+326,-112,-62)
        spotlight('Terrace'+str(i),(p.x-size.x*.5-710,p.y,top+930),
                  (p.x-size.x*.5,p.y,top-535),2200,(.95,.64,.42),46)


def lighting():
    sun=actors['FacilityKey'].light_component
    sun.set_intensity(4.2)
    sun.set_light_color(u.LinearColor(.58,.69,1,1))
    actors['FacilityFill'].light_component.set_intensity(.87)
    warm=(1.,.53,.26)
    for i,(power,color) in enumerate(((760,warm),(920,(.95,.77,.68)),(540,warm),
                                     (280,(1,.76,.59)),(1040,(1,.82,.63)),(950,(.54,.75,1)),(640,warm))):
        c=actors['Fill'+str(i)].light_component
        c.set_light_color(u.LinearColor(*color,1))
        c.set_intensity(power)
    for i,(x,y) in enumerate(((800,1800),(1500,1200),(1500,2400),(4660,1800),(6490,3660),
                              (8540,4400),(5970,2240),(9160,4450))):
        spotlight('Pool'+str(i),(x-180,y+40,695),(x,y,0),530 if i!=0 else 430,
                  warm if i not in (1,4) else (1.,.86,.72),24 if i<3 else 34)
    for i,(x,y) in enumerate(((4800,420),(4800,1270),(4800,2330),(4800,3350),
                              (8800,3150),(8800,3980),(8800,4820),(8800,5700))):
        spotlight('Wash'+str(i),(x-155,y,24),(x,y,399),235,warm,31)
    for j,y in enumerate((0,3600,6200,2600)):
        for i,x in enumerate((650,1660,2580,3840) if j<2 else (5600,6820,8320)):
            inward=1 if j in (0,3) else -1
            spotlight('Bay%d_%d'%(j,i),(x,y+inward*155,40),(x,y,415),240,
                      warm if j<2 else (.76,.83,1),32)
    spotlight('Balcony',(9650,4320,714),(10400,4400,0),680,(1,.65,.34),48)
    spotlight('Security',(2870,551,404),(3050,42,316),290,(1,.78,.53),34)
    spotlight('C1',(3950,2540,662),(4300,2700,295),210,(1,.85,.65),23)
    settings=actors['Exposure'].get_editor_property('settings')
    settings.set_editor_property('bloom_intensity',.29)
    actors['Exposure'].set_editor_property('settings',settings)


def build(refresh_materials=True):
    assert layout.LEVELS.load_level(layout.MAP)
    actors.clear()
    parts.clear()
    for a in E.get_all_level_actors():
        if a.actor_has_tag(TAG):
            E.destroy_actor(a)
        elif a.get_actor_label().startswith('OA_'):
            actors[a.get_actor_label()[3:]]=a
    assert actors['RegionLoopDirector'].get_editor_property('SecurityPanel')==actors['SecurityPanel']
    assert actors['RegionLoopDirector'].get_editor_property('TutorialGate')==actors['TutorialGate']
    if refresh_materials:
        mats.update(wm.palette())
    else:
        for path in wm.ASSETS.list_assets(wm.ROOT):
            if '/M_F_' in path:
                mat=u.load_asset(path)
                mats[mat.get_name()[4:]]=mat
    original={a.get_path_name():(a.get_actor_transform().export_text(),a.get_actor_enable_collision())
              for a in actors.values()}
    dress()
    architecture()
    lighting()
    for (group,key),sheets in parts.items():
        bake(group,key,sheets)
    for a in actors.values():
        assert original[a.get_path_name()]==(a.get_actor_transform().export_text(),a.get_actor_enable_collision()),a.get_actor_label()
    assert layout.LEVELS.save_current_level()
    u.log('OFFAIR_F_SAVED mesh groups='+str(len(parts)))


if __name__=='__main__':
    build()
