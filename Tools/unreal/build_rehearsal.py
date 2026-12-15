"""Stage 2. Run in UE after the Watching Eye environment pass.
Retain interactive actors, animation and hit surfaces. Rebuild stage props only.
"""
import math
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import build_watching_eye as art
from build_watching_eye import (quad,section,disc,lathe,surface,aperture,layout,wm,
                                sin,cos,pi,V,mats,parts,E)

TAG='OFFAIR_REHEARSAL_PROP'
actors={}


def rounded(group,mat,face,x,z,w,h,r,d0,d1,lip=0):
    """Extruded round rect, including the back for freestanding equipment."""
    def point(t,inset,d):
        sector=min(int(t*4),3)
        angle=t*2*pi
        cx=x+(w*.5-r)*(1 if sector in (0,3) else -1)
        cz=z+(h*.5-r)*(1 if sector<2 else -1)
        return face(cx+(r-inset)*cos(angle),cz+(r-inset)*sin(angle),d)
    def edge(i,rim,d):
        k=min(i//10,3)
        return point((k+(i-10*k)/9)/4 if i%10!=9 else (k+.99999)/4,rim,d)
    for i in range(40):
        j=(i+1)%40
        a=edge(i,0,d0)
        b=edge(j,0,d0)
        c=edge(j,0,d1-lip)
        e=edge(i,0,d1-lip)
        quad(group,mat,a,b,c,e)
        if lip:
            quad(group,mat,e,c,edge(j,lip,d1),edge(i,lip,d1))
    # Fill the caps with bands, avoiding coincident vertices at the centre.
    for d,t in ((d0,0),(d1,lip)):
        a=w*.5
        b=h*.5
        if r<a:
            section_face(group,mat,face,x-a+r,x+a-r,z-b+t,z+b-t,d)
        for side in (-1,1):
            for half in (-1,1):
                def cap(f,s):
                    angle=f*pi/2
                    return face(x+side*(a-r+cos(angle)*(r-t)*s),
                                z+half*(b-r+sin(angle)*(r-t)),d)
                surface(group,mat,9,1,cap)
            if r<b:
                section_face(group,mat,face,x+side*(a-r),x+side*(a-t),z-b+r,z+b-r,d)


def section_face(group,mat,face,x0,x1,z0,z1,d):
    quad(group,mat,face(x0,z0,d),face(x1,z0,d),face(x1,z1,d),face(x0,z1,d))


def arc(group,mat,f,x,z,r,width,start,span,d):
    def p(t,s):
        a=start+span*t
        return f(x+(r-width*s)*cos(a),z+(r-width*s)*sin(a),d)
    surface(group,mat,36,1,p)


def lock(g,mat,f,x,z,r,d,opened):
    # The open shackle swings to the side so status is legible without colour.
    def icon(a,b,c):
        return f(x+r*a,z+r*b,d+c*r)
    rounded(g,mat,icon,0,-.31,1.52,1.02,.15,.01,.05)
    shift=1.03 if opened else 0
    arc(g,mat,icon,shift,.5,.62,.21,0,pi,.05)
    for sign in (-1,1):
        section_face(g,mat,icon,shift+sign*.41,shift+sign*.62,.13 if not opened or sign<0 else .36,.51,.05)
    disc(g,'Graphite',icon,0,-.25,.135,.06,.002)
    section_face(g,'Graphite',icon,-.066,.066,-.6,-.24,.058)


def hide(name):
    actors[name].static_mesh_component.set_visibility(False)


def coat(name,mat):
    actors[name].static_mesh_component.set_material(0,mats[mat])


def label(name,pos,value,size,yaw=180,color=(243,230,201)):
    a=actors.get(name)
    if not a:
        a=layout.text('F_'+name,value,pos,yaw,size,color)
        tag(a,'Labels')
    a.set_actor_location(V(*pos),False,True)
    a.text_render.set_text(value)
    a.text_render.set_world_size(size)
    a.text_render.set_text_render_color(u.Color(*color,255))
    return a


def tag(a,group):
    a.set_editor_property('tags',[TAG])
    a.set_folder_path('OFFAIR_Art_F/Equipment/'+group)


def relay():
    # Offset the display towards the central aisle so the cover no longer cuts
    # through the camera sightline. Keep the original panel as the hit target.
    panel=actors['SecurityPanel']
    x=2870
    z=342
    panel.set_actor_location(V(x,46,z),False,True)
    panel.set_actor_scale3d(V(5.85,.12,2.17))
    coat('SecurityPanel','Void')
    hide('SecurityFrame')
    for side in (-1,1):
        for key in ('Live','Safe'):
            hide('Security'+key+str(side))
    f=lambda y,h,d:(x-y,52+d,z+h)
    g='Relay'
    rounded(g,'Graphite',f,0,0,683,307,66,-42,-21,6)
    rounded(g,'Porcelain',f,0,0,664,288,56,-21,-9,7)
    rounded(g,'Nickel',f,0,0,620,247,36,-9,1,4)
    rounded(g,'Void',f,0,0,605,233,32,1,5,2)
    for side in (-1,1):
        for i in range(5):
            rounded(g,'Iris',f,side*317,19*i-38,10,7,3,-8,1,1)
    label('SecurityLabel',(x-54,69,z+44),'SECURITY',77,90)
    for opened,state,ink in [(False,'Armed','Coral'),(True,'Offline','Jade')]:
        group='Relay'+state
        label('Security'+state,(x-54,69,z-52),state.upper(),47,90)
        rounded(group,ink,f,-188,0,186,187,33,6,9,1)
        lock(group,'Void',f,-200,-2,74,11,opened)
        rounded(group,ink,f,57,-9,240,5,2,6,8)
        for s in (-1,1):
            rounded(group,ink,f,278*s,0,12,138,5,6,12,1)
    art.spotlight('RelayWash',(2690,597,552),(x,42,351),520,(1,.72,.49),35)


def plinth(key,ink):
    x,y,_=actors[key+'_Plinth'].get_actor_location().to_tuple()
    f=lambda a,z,d:(x-d,y+a,z)
    top=lambda a,b,d:(x+b,y+a,d)
    g=key+'Display'
    for stem in ('Plinth','Top','AlarmOn','AlarmOff'):
        hide(key+'_'+stem)
    rounded(g,'Graphite',top,0,0,158,149,18,.5,12,4)
    rounded(g,'Nickel',top,0,0,151,143,16,12,16,2)
    rounded(g,'Porcelain',top,0,0,149,141,15,16,93,6)
    rounded(g,'Graphite',top,0,0,154,144,16,90,99,3)
    rounded(g,ink,top,0,0,145,135,15,99,101,1)
    disc(g,'Graphite',top,0,0,46,101.3)
    disc(g,'Nickel',top,0,0,41,101.5,38)
    aperture(g,ink,top,0,0,32,102)
    rounded(g,'Graphite',f,0,75,127,23,5,70,74,2)
    label(key+'_Sign',(x-75,y,75),'01 / RECOMMENDED' if key=='G1' else '02 / ALTERNATIVE',14)
    for opened,state,light,status in ((False,'Armed','Coral','ARMED'),(True,'Offline','Jade','SAFE')):
        group=key+state
        rounded(group,light,top,0,0,151,143,15,19,60,2)
        rounded(group,light,top,0,0,155,145,16,92,96,1)
        lock(group,'Void',f,-41,39,16,73,opened)
        label(group+'Mark',(x-74,y+17,39),status,20,color=(18,22,23))
    # Pickups keep their original interaction point. Present the broad side.
    a=actors[key+'_Weapon']
    a.set_actor_rotation(u.Rotator(yaw=0,pitch=0,roll=-8),False)
    a.set_actor_location(V(x,y-15,132),False,True)
    a.set_actor_scale3d(V(2.45,2.45,2.45))
    art.spotlight(key+'Pool',(x-184,y-46,302),(x,y,110),85,(1,.86,.65),25)


def camera(key):
    a=actors[key+'_Housing']
    x,y,z=a.get_actor_location().to_tuple()
    yaw=math.radians(a.get_actor_rotation().yaw)
    def face(u,v,d):
        return (x+cos(yaw)*d-sin(yaw)*u,y+sin(yaw)*d+cos(yaw)*u,z+v)
    def side(d,v,u):
        return face(u,v,d)
    def flat(u,d,h):
        return face(u,h-z,d)
    for name,b in actors.items():
        if name.startswith(key+'_') and isinstance(b,u.StaticMeshActor):
            hide(name)
    # Use the existing pivot and leave the full rotation envelope clear at the optical point.
    g=key+'Rig'
    rounded(g,'Graphite',flat,0,0,75,73,14,1,10,3)
    rounded(g,'Nickel',flat,0,0,61,62,14,10,14,2)
    rounded(g,'Porcelain',flat,0,0,48,47,10,14,64,3)
    rounded(g,'Graphite',flat,0,0,33,34,9,64,79,2)
    rounded(g,'Iris',flat,0,0,26,28,7,79,283,2)
    rounded(g,'Porcelain',flat,0,0,30,31,8,105,262,2)
    for s in (-1,1):
        rounded(g,'Graphite',face,0,-138,12,92,5,15*s,16*s)
        for i in range(4):
            section(g,'Nickel',face,-4,4,-162+i*6,-160+i*6,16*s,17*s)
        rounded(g,'Nickel',side,0,-18,24,61,11,23*s,28*s)
        lathe(g,'Graphite',side,0,0,[(10,18*s),(10,30*s),(8,32*s),(.2,32*s)],32)
        disc(g,'Nickel',side,0,0,7,33*s,5)
    rounded(g,'Graphite',face,0,-36,57,10,4,-11,11,1)
    rounded(g,'Porcelain',face,0,0,45,39,11,-35,25,4)
    rounded(g,'Iris',face,0,0,39,33,9,25,26)
    lathe(g,'Nickel',face,0,0,[(15,26),(15,29),(13,31),(13,35),(11,35)],48)
    disc(g,'Void',face,0,0,11.2,34)
    disc(g,'Aqua',face,0,0,9,34.3,7.7)
    disc(g,'Opal',face,-3,3,1.8,34.8)
    disc(g,'Tally',face,15,12,2,27)
    aperture(g,'Graphite',face,0,0,12,-36)
    for i in range(5):
        for s in (-1,1):
            section(g,'Graphite',side,-26+i*4,-24+i*4,-5,6,22*s,23*s)


def broadcast():
    # Enclose the existing reference with a freestanding studio monitor.
    f=lambda y,z,d:(6600-d,4600+y,z)
    top=lambda y,x,z:(6600+x,4600+y,z)
    g='Broadcast'
    coat('FalsePatternFrame','Void')
    coat('BroadcastHeaderPlate','Graphite')
    rounded(g,'Graphite',top,0,0,260,96,21,.2,14,5)
    rounded(g,'Nickel',top,0,0,231,70,16,14,19,2)
    rounded(g,'Iris',f,0,49,171,67,15,-26,26,4)
    for s in (-1,1):
        rounded(g,'Porcelain',f,98*s,77,25,131,10,-22,22,4)
        rounded(g,'Nickel',f,120*s,192,18,175,8,-9,10,2)
        for i in range(4):
            disc(g,'Tungsten',f,120*s,132+i*38,4,11)
    rounded(g,'Porcelain',f,0,200,273,283,25,-31,-15,6)
    rounded(g,'Graphite',f,0,190,232,230,12,-15,0,3)
    aperture(g,'Nickel',f,0,48,21,28)
    for s in (-1,1):
        for i in range(6):
            section(g,'Nickel',f,s*(32+8*i),s*(36+8*i),35,61,26,27)
    # The footing stops the player walking through the new lower section.
    base=actors.get('ReferenceFoot')
    if not base:
        base=layout.box('ReferenceFoot',(6600,4600,40),(82,242,80),'metal',True,folder='POI_Props')
    base.static_mesh_component.set_visibility(False)


def panel():
    g='Console'
    f=lambda y,z,d:(6600-d,3800+y,z)
    top=lambda y,x,z:(6600+x,3800+y,z)
    for name,mat in [('PuzzlePanelFrame','Graphite'),('TargetHeaderPlate','Iris'),
                     ('PuzzlePanelFoot','Graphite'),('PuzzleControls_Stem','Iris'),
                     ('PuzzleControls_Base','Graphite'),('PuzzleControls_Case','Graphite'),
                     ('PuzzleWarningPlate','Iris'),('SubmitGuardBack','Nickel')]:
        coat(name,mat)
    for s in (-1,1):
        rounded(g,'Porcelain',f,156*s,177,18,330,8,-24,22,4)
        rounded(g,'Nickel',f,157*s,183,6,277,2,22,25,1)
        coat('SubmitGuard'+str(s),'Nickel')
    rounded(g,'Porcelain',f,0,185,331,377,31,-31,-21,5)
    rounded(g,'Nickel',top,0,0,354,124,14,6,12,2)
    pitch=math.radians(28)
    def desk(u,v,h):
        return 6400+v*cos(pitch)-h*sin(pitch),3400+u,94+v*sin(pitch)+h*cos(pitch)
    rounded(g,'Porcelain',desk,0,0,226,88,12,-12,4,3)
    front=lambda y,z,d:(6400-d,3400+y,z)
    rounded(g,'Porcelain',front,0,39,144,37,10,21,26,3)
    aperture(g,'Graphite',front,0,39,15,27)
    for s in (-1,1):
        for i in range(6):
            section(g,'Nickel',front,s*(25+7*i),s*(28+7*i),31,47,26,27)


def fit_terminal_stem(stem):
    # Stop below the start of the bevel (93 cm), not flush with its top.
    stem.set_actor_scale3d(V(.50,.65,.80))
    stem.set_actor_location(V(9200,4650,52),False,True)
    # Keep the existing interaction targets inside the rounded cosmetic bezel.
    hide('MemoryB_Case')
    hide('MemoryB_Display')


def terminal():
    g='Recall'
    f=lambda x,z,d:(9200+x,4650-d,z)
    top=lambda x,y,d:(9200+x,4650+y,d)
    for stem,mat in [('Base','Graphite'),('Stem','Iris'),('Case','Void'),('Display','Graphite')]:
        coat('MemoryB_'+stem,mat)
    fit_terminal_stem(actors['MemoryB_Stem'])
    rounded(g,'Porcelain',f,0,138,120,95,17,-26,13,4)
    rounded(g,'Nickel',f,0,138,108,79,12,13,15,1)
    rounded(g,'Void',f,0,138,99,71,10,15,17)
    label('MemoryB_Caption',(9200,4630,124),'MEMORY / B',13,-90)
    aperture(g,'Jade',f,0,153,13,19)
    arc(g,'Opal',f,0,153,16,1,.13,pi*1.86,19)
    rounded(g,'Porcelain',top,0,0,57,70,9,25,97,4)
    rounded(g,'Nickel',top,0,0,103,97,15,16,22,2)
    for i in range(7):
        section(g,'Graphite',f,-17,17,45+i*5,47+i*5,35,36)
    art.spotlight('MemoryPool',(9200,4300,380),(9200,4630,128),142,(.7,.87,1),30)


def finish(name,accent):
    """One continuous painted casing. Coordinates are in local centimetres."""
    key='Enamel_'+name
    path=wm.ROOT+'/M_F_'+key
    m=u.load_asset(path) if wm.ASSETS.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(
        'M_F_'+key,wm.ROOT,u.Material,u.MaterialFactoryNew())
    lib=u.MaterialEditingLibrary
    lib.delete_all_material_expressions(m)
    m.set_editor_property('two_sided',False)
    uv=lib.create_material_expression(m,u.MaterialExpressionTextureCoordinate,-1100,0)
    def expr(src,param,code,x,y,out):
        n=lib.create_material_expression(m,u.MaterialExpressionCustom,x,y)
        pin=u.CustomInput()
        pin.set_editor_property('input_name',param)
        n.set_editor_property('inputs',[pin])
        n.set_editor_property('output_type',out)
        n.set_editor_property('code',code)
        assert lib.connect_material_expressions(src,'',n,param)
        return n
    # Each surface has its own non-overlapping UV range. The material index
    # selects pearl, graphite, brass or luminous enamel respectively.
    kind=expr(uv,'st',"""
        float2 p=st;
        float edge=0;
        float radius=1.43;
        if (st.x < 5) {
            float2 v=abs(p)-1.02;
            edge=length(max(v,0.0))+min(max(v.x,v.y),0.0)-1.29;
            if (edge>0) return 0;
            if (edge>-.10) return 2;
            if (abs(length(p)-1.74)<.089) return 2;
        } else if (st.x < 15) {
            p.x-=10;
            if (p.y>16.8) return 1;
            if (p.y>16.3) return 3;
            edge=length(float2(p.x,max(abs(p.y-4.45)-6.4,0.0)));
            if (edge>1.17) return 0;
            if (edge>1.02) return 2;
            p.y-=.81;
            if (length(p)<.19) return 2;
            if (length(p)<.39) return 1;
            return abs(p.y)<2.6 && abs(p.x)<.66*cos(.604*p.y) ? 3 : 1;
        } else if (st.x < 25) {
            p=float2(st.y,st.x-20);
            if (p.x>16.8) return 1;
            if (p.x>16.3) return 3;
            edge=length(float2(max(abs(p.x-4.5)-7.,0.0),p.y));
            if (edge>1.52) return 0;
            if (edge>1.36) return 2;
            float t=(p.x+.78)/12.5;
            if (t>0 && t<1 && abs(p.y-.42*sin(6.283*t))<.6*sin(3.14159*t)) return 3;
            p.x+=2.27;
            radius=.96;
        } else if (st.x < 35) {
            return st.y>16.8 ? 1 : st.y>16.3 ? 3 : 0;
        } else {
            return st.x>45 ? 2 : 1;
        }
        float r=length(p)/radius;
        if (r<.345 || r>1) return 1;
        float a=atan2(p.y,p.x)-1.435*(1.-r);
        return frac(a*.4774648+.035)<.07 ? 1 : 3;
    """,-840,0,u.CustomMaterialOutputType.CMOT_FLOAT1)
    tone='float3(%s)'%(','.join(map(str,accent)))
    prop=u.MaterialProperty
    for i,(target,code) in enumerate([
        (prop.MP_BASE_COLOR,'return k<.5 ? float3(.70,.62,.48) : k<1.5 ? float3(.034,.031,.038) : k<2.5 ? float3(.52,.29,.10) : '+tone+';'),
        (prop.MP_EMISSIVE_COLOR,'return k>2.5 ? '+tone+'*2.1 : k<.5 ? float3(.055,.04,.027) : float3(.007,.006,.005);'),
        (prop.MP_ROUGHNESS,'return k<.5 ? .27 : .39;'),
        (prop.MP_METALLIC,'return k>1.5 && k<2.5 ? .78 : .19;')]):
        n=expr(kind,'k',code,-360,i*165,u.CustomMaterialOutputType.CMOT_FLOAT3 if i<2 else u.CustomMaterialOutputType.CMOT_FLOAT1)
        assert lib.connect_material_property(n,'',target)
    lib.recompile_material(m)
    assert wm.ASSETS.save_loaded_asset(m,False)
    return m


def product():
    g='Enamel'
    end=lambda x,z,d:(x,d,z)
    top=lambda x,y,d:(x,y,d)
    def solid(k,face,x,z,w,h,r,d0,d1,lip=0):
        # The shared rounded-rectangle generator mirrors its cap strips.
        # Give every sheet outward winding so the far wall cannot draw over the face.
        stack=parts[g,k]
        first=len(stack)
        rounded(g,k,face,x,z,w,h,r,d0,d1,lip)
        center=face(x,z,(d0+d1)*.5)
        for n in range(first,len(stack)):
            cols,rows,pts=stack[n]
            stride=cols+1
            a=pts[0]
            u0,u1,u2=(b-v for b,v in zip(pts[1],a))
            v0,v1,v2=(c-v for c,v in zip(pts[stride],a))
            normal=(u1*v2-u2*v1,u2*v0-u0*v2,u0*v1-u1*v0)
            if sum(t*(p-o) for t,p,o in zip(normal,a,center))<0:
                pts[:]=[p for i in range(0,len(pts),stride) for p in reversed(pts[i:i+stride])]
    solid('Body',end,0,9.4,5.8,5.8,1.66,-6.08,18.6,.48)
    solid('Dark',end,0,5.48,3.95,2.04,.8,-4.8,16.6,.28)
    solid('Dark',lambda x,y,z:(x,y+z*.19,z),0,.5,3.1,6.1,1.35,-5.7,4.55,.29)
    solid('Gold',top,0,-.6,3.18,6.4,1.3,-5.88,-5.7)
    sheets=parts.pop((g,'Body'))
    def project(points):
        if all(y<-6 for x,y,z in points):
            return lambda p:(p[0],p[2]-9.4)
        if all(z>12.29 for x,y,z in points):
            return lambda p:(10+p[0],p[1])
        if all(abs(x)>2.89 for x,y,z in points) and max(x for x,y,z in points)-min(x for x,y,z in points)<.01:
            return lambda p:(20+p[2]-9.4,p[1])
        return lambda p:(30+p[0],p[1])
    projections=[project(points) for _,_,points in sheets]
    for k,offset in [('Dark',40),('Gold',50)]:
        pieces=parts.pop((g,k))
        sheets.extend(pieces)
        projections.extend([lambda p,u0=offset:(u0+p[0],p[1])]*len(pieces))
    mesh=art.bake(g,'Amber',sheets,pivot=(0,0,0),finishes=projections,asset_only=True)
    assert len(mesh.get_editor_property('static_materials'))==1
    for k,mat in [('G1','Amber'),('G2','Cyan')]:
        a=actors[k+'_Weapon']
        a.static_mesh_component.set_static_mesh(mesh)
        a.static_mesh_component.set_material(0,mats[mat])
        if not a.actor_has_tag('OA_DISPLAY_SHELL'):
            a.set_editor_property('tags',list(a.tags)+['OA_DISPLAY_SHELL'])


def badge_feedback():
    from build_region_loop import sound, OUT
    OUT.mkdir(parents=True,exist_ok=True)
    cue=sound('S_CredentialDrop',[(784,.125),(1174.66,.38)])
    director=actors['RegionLoopDirector']
    card=actors['CameraAccessCard']
    assert cue and director.get_editor_property('AccessCard')==card
    director.set_editor_property('CardDropSound',cue)
    name='M_F_CrewBadge'
    path=wm.ROOT+'/'+name
    material=u.load_asset(path) if wm.ASSETS.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(
        name,wm.ROOT,u.Material,u.MaterialFactoryNew())
    lib=u.MaterialEditingLibrary
    lib.delete_all_material_expressions(material)
    material.set_editor_property('two_sided',True)
    def node(cls,y):
        return lib.create_material_expression(material,cls,-730,y)
    ink=node(u.MaterialExpressionTextureSample,-160)
    tex=u.load_asset('/Game/OFFAIR/Region/Props/SM_CameraBadge/Textures/T_CameraBadgePrint')
    assert tex
    ink.set_editor_property('texture',tex)
    uv=node(u.MaterialExpressionTextureCoordinate,210)
    time=node(u.MaterialExpressionTime,360)
    glow=lib.create_material_expression(material,u.MaterialExpressionCustom,-310,160)
    glow.set_editor_property('output_type',u.CustomMaterialOutputType.CMOT_FLOAT3)
    glow.set_editor_property('code',"""
        float2 edge = min(st,1.0-st)*float2(40,56);
        float rim = 1.0-smoothstep(1.05,1.6,min(edge.x,edge.y));
        float breathe = 1.0 + .24*sin(clockSec*2.55);
        return printRGB*1.05 + rim*float3(6.2,11.,10.)*breathe;
    """)
    pins=[]
    inputs=[('printRGB',ink,'RGB'),('st',uv,''),('clockSec',time,'')]
    for param,_,_ in inputs:
        pin=u.CustomInput()
        pin.set_editor_property('input_name',param)
        pins.append(pin)
    glow.set_editor_property('inputs',pins)
    for param,src,channel in inputs:
        assert lib.connect_material_expressions(src,channel,glow,param)
    assert lib.connect_material_property(ink,'RGB',u.MaterialProperty.MP_BASE_COLOR)
    assert lib.connect_material_property(glow,'',u.MaterialProperty.MP_EMISSIVE_COLOR)
    if not material.get_editor_property('used_with_nanite'):
        lib.set_material_usage(material,u.MaterialUsage.MATUSAGE_NANITE)
    lib.recompile_material(material)
    assert wm.ASSETS.save_loaded_asset(material,False)
    card.static_mesh_component.set_material(0,material)


def refresh_details():
    """Step 3A only. Preserve manually placed equipment and all other materials."""
    assert layout.LEVELS.load_level(layout.MAP)
    actors.clear()
    parts.clear()
    actors.update({a.get_actor_label()[3:]:a for a in E.get_all_level_actors() if a.get_actor_label().startswith('OA_')})
    for k,rgb in [('Amber',(.95,.35,.03)),('Cyan',(.016,.59,.78))]:
        mats[k]=finish(k,rgb)
    fit_terminal_stem(actors['MemoryB_Stem'])
    badge_feedback()
    product()
    assert layout.LEVELS.save_current_level()
    u.log('OFFAIR_F_DETAILS_SAVED')


def build():
    assert layout.LEVELS.load_level(layout.MAP)
    actors.clear()
    parts.clear()
    for a in E.get_all_level_actors():
        if a.actor_has_tag(TAG):
            E.destroy_actor(a)
        elif a.get_actor_label().startswith('OA_'):
            actors[a.get_actor_label()[3:]]=a
    d=actors['RegionLoopDirector']
    assert d.get_editor_property('SecurityPanel')==actors['SecurityPanel']
    assert d.get_editor_property('PuzzleCamera')==actors['C2_Camera']
    layout.MATS['metal']=u.load_asset(layout.MAT_DIR+'/M_Lay_metal')
    for key in ('Opal','Tungsten','Porcelain','Nickel','Graphite','Void','Tally','Iris'):
        mats[key]=u.load_asset(wm.ROOT+'/M_F_'+key)
        assert mats[key]
    for name,rgb in [('Coral',(2.5,.36,.13)),('Jade',(.22,2.1,1.06)),('Aqua',(.03,1.9,2.9)),('Honey',(3.,1.12,.07))]:
        mats[name]=wm.material(name,rgb,unlit=True)
    for k,rgb in [('Amber',(.95,.35,.03)),('Cyan',(.016,.59,.78))]:
        mats[k]=finish(k,rgb)
    # The two sign materials share their meshes with the mechanical eye.
    art.watching_eye(lighting=False)
    art.wordmark()
    for key in ('Opal','Nickel'):
        previous=actors['F_Eye_'+key]
        E.destroy_actor(previous)
        fascia=art.bake('Fascia',key,parts['Eye',key])
        fascia.set_actor_label('OA_F_Eye_'+key)
    parts.clear()
    relay()
    plinth('G1','Honey')
    plinth('G2','Aqua')
    product()
    badge_feedback()
    camera('C1')
    camera('C2')
    panel()
    broadcast()
    terminal()
    for (group,key),sheets in parts.items():
        a=art.bake(group,key,sheets)
        tag(a,group)
    on=[actors['SecurityArmed']]
    off=[actors['SecurityOffline']]
    outlined=[]
    for a in E.get_all_level_actors():
        name=a.get_actor_label()
        if name in ('OA_F_RelayWash','OA_F_G1Pool','OA_F_G2Pool','OA_F_MemoryPool'):
            tag(a,'Light')
        if not a.actor_has_tag(TAG):
            continue
        if name.startswith('OA_F_C1Rig_'):
            outlined.append(a)
        if name.startswith(('OA_F_G1Armed','OA_F_G2Armed','OA_F_RelayArmed')):
            on.append(a)
        if name.startswith(('OA_F_G1Offline','OA_F_G2Offline','OA_F_RelayOffline')):
            off.append(a)
    assert len(on)>=9 and len(on)==len(off) and len(outlined)>=6,(len(on),len(off),len(outlined))
    for a in on+off:
        a.set_actor_hidden_in_game(a in off)
    d.set_editor_property('SecurityOnSigns',on)
    d.set_editor_property('SecurityOffSigns',off)
    d.set_editor_property('TrainingCameraParts',outlined)
    assert layout.LEVELS.save_current_level()
    u.log('REHEARSAL_SAVED %d groups, %d signs, %d C1 parts'%(len(parts),len(on),len(outlined)))


if __name__=='__main__':
    build()

