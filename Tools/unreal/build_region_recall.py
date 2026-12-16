"""Generate the first-person credential grip and short dialogue/foley cues.
No level, template, or Blueprint is saved. Coordinates are local to the held pass, in cm.
"""
import math
from pathlib import Path
import random
import struct
import sys
import wave
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import build_watching_eye as art
import watching_eye_materials as wm

ROOT = '/Game/OFFAIR/Region/Recall'
OUT = Path(__file__).resolve().parents[2]/'Saved/RegionRecall'
V = u.Vector


def glove():
    # Elliptic sections, perpendicular to each segment of the curved grip.
    sheets, inks = [], []
    def loft(rings, ink=0):
        pts=[]
        for i,(x,y,z,a,b) in enumerate(rings):
            prev,after=rings[max(0,i-1)],rings[min(i+1,len(rings)-1)]
            dy,dz=after[1]-prev[1],after[2]-prev[2]
            length=math.hypot(dy,dz)
            for j in range(25):
                angle=math.tau*j/24
                radius=b*math.sin(angle)/length
                pts.append((x+a*math.cos(angle),y-dz*radius,z+dy*radius))
        sheets.append((24,len(rings)-1,pts))
        inks.append(ink)
    loft([(2,-23,-36,5,5.3),(1,-15,-23,4.9,5),(0,-12,-17,4.3,4.5),
          (0,-10.7,-14,3.9,4.1),(0,-10,-12,3.5,3.65)],2)
    for z,w,r,ink in [(-15.5,2.6,4.6,0),(-14,.3,4.57,3),(-13.6,.55,4.3,1),(-12.5,1.1,4.05,0)]:
        loft([(0,-10+(h+12)*.45,h,sz,sz*1.02)
              for h,sz in [(z-w*.5,r-.55),(z-w*.36,r),(z+w*.36,r),(z+w*.5,r-.5)]],ink)
    loft([(0,-10.4,-13.8,3.1,3.4),(0,-9.4,-11,2.9,3.48),
          (.2,-8.1,-8,2.55,3.85),(.48,-7.3,-6,2.63,3.61),
          (.69,-6.75,-4,2.45,3.05),(.93,-6.4,-2.2,2,2.43),
          (1,-6.2,-.5,1.63,1.86),(1,-6,.2,.94,1.12),(1,-5.9,.6,.18,.25)])
    # Four fingertips sit behind the plastic. The thumb crosses the front below the portrait.
    for i,(z,end,r) in enumerate([(1.35,.9,1.08),(-.6,1.25,1.12),(-2.55,.45,1.01),(-4.4,-1.5,.87)]):
        y=-6.45-.25*i
        loft([(1,y-1.8,z-2.6,.55,.7),(1,y-1.1,z-1.5,r*1.13,r),
              (1.25,y,z-.75,r*1.1,r*1.12),(1.48,-5.2,z-.13,r,r),
              (1.53,-4.22,z,r*.95,r*.94),(1.5,end-1.1,z+.12,r*.92,r*.96),
              (1.4,end-.34,z+.05,r*.64,r*.7),(1.36,end,z,.08,.08)])
    loft([(-.86,-8.92,-8.7,.7,1),(-1.35,-8.05,-7.02,1.44,1.92),
          (-1.52,-6.8,-5.21,1.58,1.86),(-1.66,-5.9,-4.15,1.5,1.59),
          (-1.6,-5.04,-3.3,1.32,1.34),(-1.53,-4.58,-3,1.24,1.19),
          (-1.46,-4.26,-2.79,1.18,1.22),(-1.4,-3.1,-2.29,1.14,1.19),
          (-1.38,-2.43,-2.05,.93,1.04),(-1.37,-2.08,-1.95,.66,.76),
          (-1.33,-1.87,-1.87,.28,.36),(-1.31,-1.8,-1.84,.025,.02)])
    # Ribbed flex zone, embossed pad and wrist seams.
    for i in range(3):
        y,z=-5.35+i*.34,-3.61+i*.285
        r=1.48-i*.058
        loft([(-1.6,y+t,z+t*.78,r-k,r-k) for t,k in [(-.12,.12),(0,0),(.12,.12)]],1)
    loft([(-2.19,-4.29,-2.84,.12,.46),(-2.48,-3.75,-2.56,.17,.7),
          (-2.48,-3.02,-2.26,.17,.67),(-2.36,-2.56,-2.09,.09,.39)],1)
    for y,z in [(-9.4,-10.8),(-9.15,-10.15),(-8.89,-9.5)]:
        loft([(-1.6,y-2.7,z+.6,.21,.16),(-2.54,y-1.4,z+.36,.25,.2),
              (-2.84,y,z,.22,.18),(-2.47,y+1.6,z-.64,.17,.16)],1)
    mat=wm.material('Glove',(.03,.03,.03),.56,.09,(.012,.011,.012))
    lib=u.MaterialEditingLibrary
    uv=lib.create_material_expression(mat,u.MaterialExpressionTextureCoordinate,-800,40)
    n=lib.create_material_expression(mat,u.MaterialExpressionCustom,-370,0)
    pin=u.CustomInput()
    pin.set_editor_property('input_name','st')
    n.set_editor_property('inputs',[pin])
    n.set_editor_property('output_type',u.CustomMaterialOutputType.CMOT_FLOAT3)
    n.set_editor_property('code',"""
        float k=floor(st.x);
        float2 p=st*float2(215.,154.);
        float rib=.5+.5*sin(6.28318*(p.x+p.y));
        float grain=frac(sin(dot(floor(p*2.),float2(27.18,43.31)))*356.77);
        float3 tint=k<.5 ? float3(.032,.03,.036) : k<1.5 ? float3(.083,.075,.069)
                    : k<2.5 ? float3(.105,.113,.106) : float3(.62,.34,.11);
        return tint*(.74+.29*grain+.23*rib);
    """)
    assert lib.connect_material_expressions(uv,'',n,'st')
    assert lib.connect_material_property(n,'',u.MaterialProperty.MP_BASE_COLOR)
    lib.recompile_material(mat)
    assert wm.ASSETS.save_loaded_asset(mat,False)
    art.mats['Glove']=mat
    inks_uv=[lambda p,i=i:(i+.5+.012*p[1],.5+.018*p[2]) for i in inks]
    return art.bake('Grip','Glove',sheets,pivot=(0,0,0),finishes=inks_uv,asset_only=True)


def sound(name,seconds,notes,rustle=0):
    # Different envelopes as well as pitches: radio key-up vs soft internal resonance.
    sample_rate=48000
    rand=random.Random(name)
    low=0.
    samples=[]
    for i in range(round(sample_rate*seconds)):
        t=i/sample_rate
        white=rand.uniform(-1,1)
        low+=.28*(white-low)
        amp=0.
        for start,hz,gain,attack,decay,slide in notes:
            age=t-start
            if age>=0:
                env=(1-math.exp(-age/attack))*math.exp(-age/decay)
                amp+=gain*env*math.sin(math.tau*age*(hz+slide*age))
        if rustle:
            amp+=rustle*(white*.12+low)*math.sin(math.pi*t/seconds)**2*(.62+.38*math.cos(t*38))
        samples.append(amp*min(1,t/.002,(seconds-t)/.045))
    peak=max(map(abs,samples))
    path=OUT/(name+'.wav')
    with wave.open(str(path),'wb') as wav:
        wav.setparams((1,2,sample_rate,0,'NONE',''))
        wav.writeframes(struct.pack('<%dh'%len(samples),*(round(v*23200/peak) for v in samples)))
    task=u.AssetImportTask()
    task.set_editor_properties(dict(filename=str(path),destination_path=ROOT,destination_name=name,
                                    automated=True,save=True,replace_existing=True))
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    asset=u.load_asset(ROOT+'/'+name)
    assert task.imported_object_paths and abs(asset.duration-seconds)<.012,name


def build():
    OUT.mkdir(parents=True,exist_ok=True)
    old=wm.ROOT
    try:
        wm.ROOT=ROOT
        mesh=glove()
    finally:
        wm.ROOT=old
    sound('S_OnAir',.245,[(0,1340,1,.001,.009,-1350),(.021,758,.6,.003,.046,60),
                        (.081,1136,.49,.004,.04,-44)],.087)
    sound('S_Inner',.52,[(0,330,.62,.037,.118,-12),(.035,494,.39,.041,.135,-9),
                        (.07,659,.16,.038,.134,-21)])
    sound('S_PassDraw',.49,[(.08,119,.24,.01,.066,28),(.354,1386,.18,.001,.017,-30),
                            (.363,696,.29,.001,.022,-70)],.51)
    sound('S_Relay',.55,[(0,108,.95,.003,.09,-48),(.033,1990,.4,.001,.015,-40),
                       (.144,582,.46,.006,.095,0),(.213,388,.63,.013,.102,0)],.10)
    level=u.get_editor_subsystem(u.LevelEditorSubsystem)
    assert level.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    with (OUT/'assets.txt').open('w') as log:
        for actor in u.get_editor_subsystem(u.EditorActorSubsystem).get_all_level_actors():
            if actor.get_actor_label() in ['OA_G1_Weapon','OA_G2_Weapon','OA_CameraAccessCard','OA_StartA','OA_SecurityPanel','OA_C1_Housing']:
                print(actor.get_actor_label(),actor.get_actor_location(),actor.get_actor_rotation(),actor.get_actor_bounds(False),file=log)
                if actor.get_actor_label()=='OA_CameraAccessCard':
                    print(actor.static_mesh_component.static_mesh.get_bounds().box_extent,file=log)
        print(mesh.get_path_name(),file=log)


if __name__=='__main__':
    build()
