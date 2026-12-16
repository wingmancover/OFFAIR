"""Stage-only assets. No level, Blueprint, or existing dome asset is edited."""
import math
import random
import sys
from pathlib import Path

import unreal as u
sys.path.insert(0,str(Path(__file__).parent))
import build_watching_eye as art
import watching_eye_materials as wm
from build_region_recall import ROOT, OUT
from broadcast_audio import sounds

lib=wm.LIB
mp=u.MaterialProperty
vec=u.CustomMaterialOutputType.CMOT_FLOAT3
scalar=u.CustomMaterialOutputType.CMOT_FLOAT1


def material(name,domain=None,mode=None):
    path=ROOT+'/'+name
    m=u.load_asset(path) if wm.ASSETS.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(
        name,ROOT,u.Material,u.MaterialFactoryNew())
    lib.delete_all_material_expressions(m)
    if domain:
        m.set_editor_property('material_domain',domain)
    else:
        m.set_editor_property('two_sided',True)
        m.set_editor_property('shading_model',u.MaterialShadingModel.MSM_UNLIT)
    if mode:
        m.set_editor_property('blend_mode',mode)
    return m


def expr(m,kind,y=0):
    return lib.create_material_expression(m,kind,-720,y)


def custom(m,code,inputs,dest,kind=vec,y=0):
    n=lib.create_material_expression(m,u.MaterialExpressionCustom,-320,y)
    pins=[]
    for k in inputs:
        pin=u.CustomInput()
        pin.set_editor_property('input_name',k)
        pins.append(pin)
    n.set_editor_property('inputs',pins)
    n.set_editor_property('output_type',kind)
    n.set_editor_property('code',code)
    for k,v in inputs.items():
        src,out=v if isinstance(v,tuple) else (v,'')
        assert lib.connect_material_expressions(src,out,n,k),k
    assert lib.connect_material_property(n,'',dest)


def save(m):
    lib.recompile_material(m)
    assert wm.ASSETS.save_loaded_asset(m,False)
    return m


def crt():
    m=material('M_F_Retuned',u.MaterialDomain.MD_POST_PROCESS)
    source=expr(m,u.MaterialExpressionSceneTexture)
    source.set_editor_property('scene_texture_id',u.SceneTextureId.PPI_POST_PROCESS_INPUT0)
    custom(m,wm.NOISE+"""
float2 uv=GetDefaultSceneTextureUV(Parameters,14);
float2 px=View.BufferSizeAndInvSize.zw;
float2 p=GetViewportUV(Parameters);
float row=uv.y/px.y;
float frame=floor(clockS*24.);
float wave=frac(p.y-clockS*.23);
float roll=smoothstep(.82,.96,wave)*(1.-smoothstep(.96,1.,wave));
float y=frac(p.y+.37*floor(clockS*1.7)+clockS*.04);
float band=(1.-smoothstep(.003,.036,abs(y-.34)))*smoothstep(.48,.81,sin(clockS*4.3));
float phase=n.hash21(float2(floor(row*.4),frame))-.5;
float snow=n.hash21(floor(uv/px)+frame*37.)-.5;
float edge=dot(p-.5,p-.5);
float dx=(phase*.65+band*(14.+phase*14.)+roll*(1.+phase*2.))*px.x;
float spread=(.45+edge*6.+band*4.)*px.x;
float2 lo=uv-p*View.ViewSizeAndInvSize.xy*px+px*.5;
float2 hi=lo+(View.ViewSizeAndInvSize.xy-1.)*px;
float2 at=uv+float2(dx,0.);
float3 c=SceneTextureLookup(clamp(at,lo,hi),14,true).rgb;
c.r=SceneTextureLookup(clamp(at+float2(spread,0),lo,hi),14,true).r;
c.b=SceneTextureLookup(clamp(at-float2(spread,0),lo,hi),14,true).b;
float l=dot(c,float3(.299,.587,.114));
c=lerp(c,l*float3(1.17,1.03,.82),.32);
float scan=.93+.07*cos(row*2.0944);
c*=scan*(1.-.55*edge+.12*roll+.018*sin(clockS*29.));
c+=.014+snow*(.046+.09*band)+phase*.012+roll*.023;
return max(0.,c+Source.rgb*0.);
""",dict(Source=(source,'Color'),clockS=expr(m,u.MaterialExpressionTime,220)),mp.MP_EMISSIVE_COLOR)
    save(m)


def shutters():
    m=material('M_F_Shutters',mode=u.BlendMode.BLEND_MASKED)
    slide=expr(m,u.MaterialExpressionScalarParameter,190)
    slide.set_editor_property('parameter_name','Reveal')
    links=dict(P=expr(m,u.MaterialExpressionWorldPosition),Opening=slide)
    # Advance from the camera's centre to either side along the curved glazing.
    cut="""
float2 dir=normalize(P.xy-float2(33941.,16971.)+.001);
float angle=acos(clamp(dot(dir,float2(.925,.38)),-1.,1.))/3.14159265;
float span=saturate(Opening*1.82-angle*.73);
float dist=abs((P.z-15800.)/3470.);
float seam=dist-span;
"""
    code=wm.DUSK.replace('return sky*tint*lerp(.24,1.,edge);',
        'float3 base=sky*tint*lerp(.24,1.,edge);')
    custom(m,code+cut+"""
float rim=(1.-smoothstep(.006,.037,abs(seam)))*smoothstep(0.,.055,span);
return base+rim*float3(5.,2.55,.86);
""",links,mp.MP_EMISSIVE_COLOR)
    custom(m,cut+'return step(min(span,.999),dist);',links,mp.MP_OPACITY_MASK,scalar,360)
    save(m)


def gallery_material():
    m=material('M_F_Gallery')
    lib.set_material_usage(m,u.MaterialUsage.MATUSAGE_INSTANCED_STATIC_MESHES)
    links=dict(st=expr(m,u.MaterialExpressionTextureCoordinate),clockS=expr(m,u.MaterialExpressionTime,160),
               P=expr(m,u.MaterialExpressionWorldPosition,310))
    custom(m,"""
float k=floor(st.x);
float angle=atan2(P.y-16971.,P.x-33941.);
float panel=floor(angle*15.278875+.5);
float id=frac(sin(panel*41.67+floor(P.z/1290.)*17.3)*1264.67);
float wave=.65+.35*sin(clockS*2.-panel*.35);
float3 gold=float3(1.,.47,.155);
float3 ivory=float3(1.,.82,.55);
float3 dark=float3(.02,.012,.015);
if(k<.5) return dark*(1.+.24*sin(P.z*.13));
if(k<1.5) return float3(.39,.15,.058)*(.65+.35*wave);
if(k<2.5) return gold*(2.+id+wave);
if(k<3.5) return ivory*6.;
if(k<4.5) return float3(.16,.52,.54)*2.;
if(k<5.5) return lerp(gold,ivory,.18+.45*id)*(.59+.56*id+.26*wave);
if(k<6.5) return float3(.078,.032,.02);
if(k<7.5) return float3(.009,.008,.012)*(1.+st.y*2.);
if(k<8.5){
    float twinkle=frac(clockS*.72+st.y*37.+id);
    return lerp(dark,ivory*24.,smoothstep(.951,.992,twinkle));
}
return ivory*1.35;
""",links,mp.MP_EMISSIVE_COLOR)
    # Phase and distance along each silhouette encoded at its vertices.
    custom(m,"""
float amp=frac(st.x)*step(7.,st.x);
float f=st.y*132.+clockS*(3.+3.*st.y);
return float3(5.*sin(f),7.*sin(f*.77),14.*sin(f*1.4))*amp;
""",dict(st=links['st'],clockS=links['clockS']),mp.MP_WORLD_POSITION_OFFSET,vec,430)
    return save(m)


def gallery():
    # A 3.75 degree bay, repeated around the upper circumference. Each row
    # steps back, with illuminated risers, dark seats and raised silhouettes.
    rng=random.Random(2412)
    sheets=[]
    finishes=[]
    def face(vertices,k,phase=0,foot=0):
        sheets.append((1,1,[vertices[i] for i in (0,1,3,2)]))
        if k>=7:
            finishes.append(lambda p:(k+.08+.8*max(0,min(1,(p[2]-foot)/208)),phase))
        else:
            finishes.append(lambda p:(k+.2,0.))
    def wall(r,y1,y2,z1,z2,k):
        face([(r,y1,z1),(r,y2,z1),(r,y2,z2),(r,y1,z2)],k)
    def loop(r,z,h,k):
        half=r*math.tan(math.pi/96)+.35
        wall(r,-half,half,z,z+h,k)
    def deck(r0,r1,z,k):
        a,b=[r*math.tan(math.pi/96)+.35 for r in (r0,r1)]
        face([(r0,-a,z),(r0,a,z),(r1,b,z),(r1,-b,z)],k)
    def person(r,y,z):
        phase=rng.random()
        h=rng.uniform(.86,1.11)
        lean=rng.uniform(-7,7)
        def part(a,b,c,d,k=7):
            face([(r,y+x,z+t*h) for x,t in (a,b,c,d)],k,phase,z)
        def limb(a,b,w):
            dx,dz=b[0]-a[0],b[1]-a[1]
            f=w/math.hypot(dx,dz)
            def v(p,s):return p[0]+s*dz*f,p[1]-s*dx*f
            part(v(a,1),v(b,1),v(b,-1),v(a,-1))
        # Shaped shoulders, neck, jaw, crown. Silhouettes face the arena.
        part((-19,18),(19,18),(24+lean,113),(-24+lean,113))
        part((-24+lean,113),(24+lean,113),(8+lean,123),(-8+lean,123))
        limb((lean,114),(lean,133),6)
        w=rng.uniform(10,13)
        for b,t,lo,hi in [(125,132,6,w),(132,148,w,w),(148,154,w,6)]:
            part((lean-lo,b),(lean+lo,b),(lean+hi,t),(lean-hi,t))
        for s in [-1,1]:
            up=rng.random()<.57
            elbow=(s*rng.uniform(30,51)+lean,rng.uniform(127,152) if up else 84)
            hand=(elbow[0]+rng.uniform(-21,21),elbow[1]+rng.uniform(33,46))
            limb((lean+18*s,109),elbow,6)
            limb(elbow,hand,4.8)
            limb(hand,(hand[0]+s*2,hand[1]+10),5.7)
            if up and rng.random()<.15:
                x,t=hand
                part((x-6,t),(x+6,t),(x+6,t+10),(x-6,t+10),8)
    loop(49500,10300,12400,0)
    for tier in range(4):
        z=13700+tier*1290
        r=46900+tier*190
        loop(r-270,z-406,405,0)
        loop(r-278,z-352,28,2)
        loop(r-280,z-308,4,3)
        loop(r-274,z-210,112,6)
        loop(r-280,z-58,17,4 if tier==1 else 1)
        deck(r-270,r+1290,z-408,6)
        loop(r+1340,z-15,1180,5)
        # Architectural ribs, access aisles, backlit vertical louvers.
        for y in range(-1440,1441,120):
            wall(r+1330,y-8,y+8,z,z+1170,1)
        for y in [-1490,1490]:
            wall(r+170,y-45,y+45,z-60,z+1090,0)
            wall(r+163,y-12,y+12,z+52,z+921,2)
        for row in range(5):
            d=r+row*148
            h=z+row*137
            loop(d-33,h-48,53,6)
            deck(d-33,d+114,h,0)
            for col in range(32):
                y=-1320+col*85+rng.uniform(-10,10)
                wall(d-25,y-33,y+33,h,h+45,0)
                wall(d-27,y-32,y+32,h+42,h+46,1)
                if rng.random()>.035:person(d,y,h)
            for y in [-1425,1425]:
                wall(d-41,y-32,y+32,h-13,h,3)
        for y in range(-1440,1450,320):
            wall(r-137,y-5,y+5,z-20,z+76,0)
        loop(r-139,z+60,8,0)
        loop(r-140,z+70,3,9)
        for i in range(-6,7):
            wall(r-295,i*214-69,i*214+69,z-172,z-145,3 if abs(i)>4 else 1)
    for h in (12850,18970):
        loop(46600,h,515,0)
        loop(46596,h+73,47,2)
        loop(46595,h+146,9,3)
        for j in range(-8,9):
            wall(46590,168*j-48,168*j+48,h+246,h+347,3 if j%2 else 6)
    art.mats['Gallery']=gallery_material()
    return art.bake('Upper','Gallery',sheets,pivot=(0,0,0),finishes=finishes,asset_only=True)


def beam():
    m=material('M_F_Shaft',mode=u.BlendMode.BLEND_ADDITIVE)
    uv=expr(m,u.MaterialExpressionTextureCoordinate)
    gain=expr(m,u.MaterialExpressionScalarParameter,190)
    gain.set_editor_property('parameter_name','Power')
    custom(m,'return float3(1.,.81,.53)*Gain;',dict(Gain=gain),mp.MP_EMISSIVE_COLOR)
    custom(m,'return .022*(.75+.25*sin(st.x*6.28))*smoothstep(.0,.2,st.y);',
           dict(st=uv),mp.MP_OPACITY,scalar,250)
    art.mats['Shaft']=save(m)
    # Local +X is the beam axis. Stacked shells soften the beam edges.
    group='Sweep'
    for rr in [.052,.055,.059,.062,.064,.065]:
        art.surface(group,'Shaft',32,1,lambda a,x:(100*x,rr*(8+100*x)*math.cos(math.tau*a),
                                                  rr*(8+100*x)*math.sin(math.tau*a)))
    art.bake(group,'Shaft',art.parts[group,'Shaft'],pivot=(0,0,0),asset_only=True)


def build():
    OUT.mkdir(parents=True,exist_ok=True)
    old=wm.ROOT
    wm.ROOT=ROOT
    try:
        crt()
        shutters()
        beam()
        gallery()
        sounds()
    finally:
        wm.ROOT=old
    assert u.get_editor_subsystem(u.LevelEditorSubsystem).load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    actors=u.get_editor_subsystem(u.EditorActorSubsystem).get_all_level_actors()
    shell=next(a for a in actors if a.get_actor_label()=='OA_Dome_Shell')
    assert 'OFFAIR_DOME_HALF_AREA' in [str(t) for t in shell.tags]
    assert shell.static_mesh_component.get_material(0).get_name()=='M_F_Sky'
    with (OUT/'broadcast.txt').open('w') as f:
        print(shell.get_actor_bounds(False),shell.get_actor_scale3d(),file=f)
        print([a.get_actor_label() for a in actors if 'Vista' in a.get_actor_label()][:25],file=f)


if __name__=='__main__':
    build()
