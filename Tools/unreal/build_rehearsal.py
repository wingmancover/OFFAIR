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
    # Keep the collision inside the ceramic base, below the MEMORY / B label.
    stem.set_actor_scale3d(V(.50,.65,.85))
    stem.set_actor_location(V(9200,4650,54.5),False,True)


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
    """Store the selected finish in UV.x so both colourways share one shell."""
    path=wm.ROOT+'/M_F_'+name
    m=u.load_asset(path) if wm.ASSETS.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(
        'M_F_'+name,wm.ROOT,u.Material,u.MaterialFactoryNew())
    lib=u.MaterialEditingLibrary
    lib.delete_all_material_expressions(m)
    m.set_editor_property('two_sided',True)
    uv=lib.create_material_expression(m,u.MaterialExpressionTextureCoordinate,-670,0)
    tone='float3(%s)'%(','.join(map(str,accent)))
    prop=u.MaterialProperty
    for i,(target,code) in enumerate([
        (prop.MP_BASE_COLOR,'return uv.x < .16 ? float3(.70,.62,.48) : uv.x < .4 ? float3(.034,.031,.038) : uv.x < .63 ? float3(.52,.29,.10) : '+tone+';'),
        (prop.MP_EMISSIVE_COLOR,'return uv.x > .63 ? '+tone+'*2.1 : uv.x < .16 ? float3(.055,.04,.027) : float3(.007,.006,.005);'),
        (prop.MP_ROUGHNESS,'return uv.x < .16 ? .27 : .39;'),
        (prop.MP_METALLIC,'return uv.x > .4 && uv.x < .63 ? .78 : .19;')]):
        n=lib.create_material_expression(m,u.MaterialExpressionCustom,-340,i*167)
        pin=u.CustomInput()
        pin.set_editor_property('input_name','uv')
        n.set_editor_property('inputs',[pin])
        n.set_editor_property('output_type',u.CustomMaterialOutputType.CMOT_FLOAT3 if i<2 else u.CustomMaterialOutputType.CMOT_FLOAT1)
        n.set_editor_property('code',code)
        assert lib.connect_material_expressions(uv,'',n,'uv') and lib.connect_material_property(n,'',target)
    lib.recompile_material(m)
    assert wm.ASSETS.save_loaded_asset(m,False)
    return m


def product():
    # Decorative outer silhouette in the local coordinates of the animated game prop.
    g='Showpiece'
    end=lambda x,z,d:(x,d,z)
    top=lambda x,y,d:(x,y,d)
    rounded(g,'Dark',end,0,8.4,5.06,6.3,1.6,-5.35,18.7,.43)
    rounded(g,'Pearl',end,0,9.4,5.8,5.8,1.66,-5.85,16.8,.52)
    rounded(g,'Gold',end,0,9.4,5.82,5.83,1.68,14.5,15.15,.07)
    rounded(g,'Dark',end,0,9.4,5.46,5.39,1.48,16.8,18.35,.2)
    rounded(g,'Color',end,0,9.4,5.6,5.52,1.5,16.84,17.22,.07)
    rounded(g,'Dark',end,0,9.4,4.65,4.55,1.3,-5.68,-6.07)
    disc(g,'Gold',end,0,9.4,1.87,-6.13,1.63)
    aperture(g,'Color',end,0,9.4,1.38,-6.17)
    rounded(g,'Dark',top,0,4.6,2.5,15,1.18,12.19,12.54,.1)
    rounded(g,'Gold',top,0,4.6,1.74,14,.79,12.54,12.61)
    rounded(g,'Dark',top,0,4.6,1.34,13.6,.62,12.61,12.66)
    for j in range(4):
        section(g,'Color',top,-.38,.38,-1+j*1.28,-.35+j*1.28,12.65,12.7)
    for s in (-1,1):
        side=lambda y,z,x:(s*x,y,z)
        rounded(g,'Gold',side,4.5,9.33,16.7,2.81,1.38,2.86,3.01)
        rounded(g,'Dark',side,4.5,9.33,16.32,2.48,1.22,3.01,3.06)
        aperture(g,'Color',side,-2.27,9.33,.94,3.08)
        for i in range(7):
            section(g,'Color' if i<3 else 'Gold',side,.25+i*1.51,.94+i*1.51,8.66,9.96,3.05,3.1)
    # Lower display shape sits inside the original animated grip when held.
    rounded(g,'Dark',lambda x,y,z:(x,y+z*.19,z),0,.5,3.1,6.1,1.35,-5.7,6.2,.29)
    rounded(g,'Gold',top,0,-.6,3.18,6.4,1.3,-5.88,-5.54)
    rounded(g,'Dark',end,0,5.09,4.4,2.25,.75,0,15.2,.34)
    sheets=[]
    ids=[]
    for k,idx in [('Pearl',0),('Dark',.25),('Gold',.5),('Color',.75)]:
        s=parts.pop((g,k))
        sheets+=s
        ids.extend([idx]*len(s))
    mesh=art.bake(g,'Amber',sheets,pivot=(0,0,0),finishes=ids,asset_only=True)
    for k,mat in [('G1','Amber'),('G2','Cyan')]:
        a=actors[k+'_Weapon']
        a.static_mesh_component.set_static_mesh(mesh)
        a.static_mesh_component.set_material(0,mats[mat])
        if not a.actor_has_tag('OA_DISPLAY_SHELL'):
            a.set_editor_property('tags',list(a.tags)+['OA_DISPLAY_SHELL'])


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

