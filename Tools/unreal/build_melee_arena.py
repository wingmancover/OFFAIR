"""Author only the standalone five-guard sparring ring. Never save shared assets."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
import build_motion_lab as lab
from build_motion_lab import part, place, label, levels, actors, editor, library

MAP='/Game/OFFAIR/Levels/Lvl_Melee_Arena'
TAG='OFFAIR_MELEE_ARENA'
# The stripe at x=0 is 160 cm forward of the spawn. First post faces the apron.
POSTS=((250,0),(375,-237),(375,237),(565,-428),(565,428))


def loop(name,x,z,radius,width,mat,n=44):
    for i in range(n):
        a=math.tau*i/n
        part(name,(x+radius*math.cos(a),radius*math.sin(a),z),
             (width,2*radius*math.tan(math.pi/n)+.6,min(width,5)),mat,yaw=math.degrees(a))


def ring():
    # One uninterrupted collision surface for foot probes and pair finishes.
    part('Ring_Deck',(480,0,-40),(1440,1320,80),'floor',True)
    part('Ring_Apron',(-124,0,.08),(243,1320,.14),'metal')
    for x in (0,1184):
        part('Ring_Line',(x,0,.23),(12,1300,.25),'amber')
        part('Ring_Inlay',(x+(-14 if not x else 14),0,.24),(3,1300,.22),'white')
    for y in (-631,631):
        part('Ring_Border',(595,y,.21),(1180,11,.18),'metal')
        part('Ring_Edge',(589,y,.28),(1176,3,.16),'amber')
    for y in range(-555,556,74):
        part('Ring_Tick',(-29,y,.26),(22,6,.25),'amber')
    for i in (-1,1):
        for x in (-129,-76):
            part('Ring_Chevron',(x,26*i,.5),(12,63,.3),'cyan',yaw=i*32)
    loop('Ring_Centre',580,.32,222,3.0,'metal',56)
    loop('Ring_Centre',580,.55,213,2.0,'white',56)
    for side in (-1,1):
        part('Ring_Mark',(580,side*213,.98),(95,9,.36),'amber')
        part('Ring_Cross',(580+side*204,0,.93),(9,65,.36),'metal')

    for side in (-1,1):
        for axis in (0,1):
            def at(d,z):
                return (480+d,side*662,z) if axis==0 else (480+side*727,d,z)
            def size(length,width,height):
                return (length,width,height) if axis==0 else (width,length,height)
            length=1458 if axis==0 else 1328
            # Thin boundaries share the visible ropes' footprint. They also
            # contain jumps, knockback and ragdolls without a raised floor lip.
            wall=part('Ring_Bounds',at(0,190),size(length,18,390),'metal',True)
            wall.static_mesh_component.set_visibility(False,True)
            part('Ring_Sill',at(0,12),size(length,22,24),'metal')
            for z,mat in ((42,'nickel'),(79,'white'),(117,'amber')):
                part('Ring_Cord',at(0,z),size(length,5,5),mat)
            for d in (-380,0,380):
                part('Ring_Pylon',at(d,70),size(14,15,140),'metal')
                part('Ring_Cap',at(d,139),size(16,17,5),'cyan')
        for x in (-244,1206):
            part('Ring_Post',(x,side*662,80),(55,55,160),'metal',shape='Cylinder')
            for z in (44,101,147):
                part('Ring_Pad',(x,side*662,z),(57,57,24),'amber' if x>0 else 'cyan',shape='Cylinder')


def broadcast():
    # Recessed viewing booths, suspended scoreboard and the broadcast iris.
    part('Booth_Pit',(480,0,-210),(4000,3800,42),'metal')
    for side in (-1,1):
        for axis in (0,1):
            def at(d,r,z):
                return (480+d,side*r,z) if axis==0 else (480+side*r,d,z)
            def size(length,width,height):
                return (length,width,height) if axis==0 else (width,length,height)
            part('Booth_Wall',at(0,1670,350),size(3370,80,1200),'metal')
            for i in range(4):
                r=908+i*146
                part('Booth_Tier',at(0,r,-32+i*68),size(3050,154,105),'nickel')
                part('Booth_Band',at(0,r-80,-3+i*68),size(2980,7,6),'amber' if i==0 else 'white')
            for d in range(-1440,1441,320):
                part('Booth_Rib',at(d,1515,412),size(37,127,988),'nickel')
                part('Booth_Glass',at(d+160,1530,453),size(285,40,336),'seam')
                part('Booth_Strip',at(d+160,1503,592),size(243,10,10),'cyan')
                part('Booth_Vent',at(d+160,1503,731),size(235,18,141),'metal')
            part('Booth_Header',at(0,1512,656),size(3170,156,57),'metal')
            part('Booth_Fascia',at(0,1428,628),size(3170,22,8),'amber')
    for side in (-1,1):
        x=480+side*1330
        face=180 if side==1 else 0
        part('Board_Slab',(x,0,389),(45,1110,278),'metal')
        part('Board_Inset',(x-side*26,0,388),(9,1070,244),'seam')
        for z in (257,520):
            part('Board_Strip',(x-side*27,0,z),(6,1100,9),'amber')
        label('Board_Title','M E L E E    /    0 5',(x-side*34,0,417),94,face)
        label('Board_Sub','O F F A I R      +      F I G H T    S T A G E',(x-side*34,0,325),30,face)
        for y in (-710,710):
            part('Board_Pillar',(x,y,365),(105,118,890),'metal')
            for j in range(5):
                part('Board_Light',(x-side*60,y,263+j*62),(18,82,35),'amber' if j>=3 else 'cyan')
    for side in (-1,1):
        label('Board_Side','O F F A I R',(480,side*1420,424),142,-side*90)
    for z,r,w,m in ((732,570,65,'metal'),(697,552,15,'white'),(698,594,9,'amber')):
        loop('Rig_Halo',480,z,r,w,m)
    for x in (44,916):
        for side in (-1,1):
            part('Rig_Girder',(x,side*930,747),(38,1300,43),'metal')
            part('Rig_Lamp',(x,side*889,723),(27,568,9),'white')
    lab.ring('Board_Iris',1790,0,779,167,'metal',36)
    lab.ring('Board_Rim',1765,0,779,149,'red',10)
    part('Board_Lens',(1760,0,779),(105,196,196),'nickel',shape='Sphere')
    part('Board_Pupil',(1708,0,779),(60,99,99),'cyan',shape='Sphere')


def lighting():
    sun=place(u.DirectionalLight,'Rig_Sun',(450,0,1750),-56,29).light_component
    sun.set_mobility(u.ComponentMobility.MOVABLE)
    sun.set_intensity(6.4)
    sun.set_light_color(u.LinearColor(1,.81,.63,1))
    sky=place(u.SkyLight,'Rig_Sky',(450,0,1200)).light_component
    sky.set_mobility(u.ComponentMobility.MOVABLE)
    sky.set_intensity(1.24)
    sky.set_editor_property('real_time_capture',True)
    place(u.SkyAtmosphere,'Rig_Atmosphere',(0,0,0))
    for x,y in ((100,410),(100,-410),(930,410),(930,-410)):
        lamp=place(u.PointLight,'Rig_Spot',(x,y,497)).light_component
        lamp.set_mobility(u.ComponentMobility.MOVABLE)
        lamp.set_light_color(u.LinearColor(*((1,.71,.48,1) if y>0 else (.5,.84,1,1))))
        lamp.set_intensity(2750)
        lamp.set_editor_property('attenuation_radius',1360)
        lamp.set_cast_shadows(False)
    volume=place(u.PostProcessVolume,'Rig_Exposure',(450,0,300))
    volume.set_editor_property('unbound',True)
    settings=volume.get_editor_property('settings')
    for name,v in dict(auto_exposure_min_brightness=2.6,auto_exposure_max_brightness=2.6,
                       auto_exposure_bias=0,bloom_intensity=.18,motion_blur_amount=0).items():
        settings.set_editor_property('override_'+name,True)
        settings.set_editor_property(name,v)
    volume.set_editor_property('settings',settings)


def build():
    # Restore the 3C author's context even if a level assertion aborts the build.
    original=lab.TAG,lab.built,lab.shapes,lab.materials
    lab.TAG,lab.built,lab.shapes,lab.materials=TAG,[],{},{}
    try:
        author(lab.shapes,lab.materials)
    finally:
        lab.TAG,lab.built,lab.shapes,lab.materials=original


def author(shapes,materials):
    for name in ('Cube','Sphere','Cylinder'):
        shapes[name]=u.load_asset('/Engine/BasicShapes/'+name)
    for name in ('metal','floor','seam','cyan','white','amber','red'):
        materials[name]=u.load_asset('/Game/OFFAIR/Materials/Layout/M_Lay_'+name)
    for name in ('Nickel','Coral'):
        materials[name.lower()]=u.load_asset(lab.F+'M_F_'+name)
    assert all(shapes.values()) and all(materials.values())
    mode=u.load_class(None,lab.LAB+'/BP_3C_Mode.BP_3C_Mode_C')
    assert mode and u.get_default_object(mode).get_editor_property('default_pawn_class').get_name()=='BP_3C_Pawn_C'
    if library.does_asset_exist(MAP):
        assert levels.load_level(MAP)
        previous=[a for a in actors.get_all_level_actors() if TAG in a.tags]
        if not previous:
            # new_level saves an empty world first. Only resume that empty world.
            others=[a.get_class().get_name() for a in actors.get_all_level_actors()
                    if a.get_class().get_name() not in ('WorldSettings','Brush','DefaultPhysicsVolume')]
            assert not others, ('Refusing to overwrite unmarked map',others[:6])
        for a in previous: assert actors.destroy_actor(a)
    else:
        assert levels.new_level(MAP,False)
    settings=editor.get_editor_world().get_world_settings()
    settings.set_editor_property('default_game_mode',mode)
    settings.set_editor_property('force_no_precomputed_lighting',True)
    start=place(u.PlayerStart,'Match_Start',(-160,0,100))
    posts=[place(u.TargetPoint,'Match_Post'+str(i+1),(x,y,1),
                 yaw=math.degrees(math.atan2(-y,-x))-90) for i,(x,y) in enumerate(POSTS)]
    ring()
    broadcast()
    lighting()
    d=place(lab.parent('BP_RegionLoopDirector'),'Match_Director',(0,0,0))
    refs=dict(MotionLab=True,StartA=start,GuardSpawnPoints=posts,LabDamageEnabled=False,
              LabSoloDrill=False,LabAttackDrill=0,FeedbackShape=shapes['Cube'],
              PlayerTracerMaterial=materials['cyan'],GuardTracerMaterial=materials['coral'])
    for key,name in (('GuardHitSound','GuardHitConfirm'),('CardDropSound','CredentialDrop')):
        refs[key]=u.load_asset(lab.BASE+'Audio/S_'+name)
        assert refs[key]
    for key,value in refs.items():
        d.set_editor_property(key,value)
    assert d.get_editor_property('MotionLab') and len(d.get_editor_property('GuardSpawnPoints'))==5
    editor.set_level_viewport_camera_info(u.Vector(-152,0,176),u.Rotator(pitch=-6))
    assert levels.save_current_level()
    u.log('ARENA SAVED '+MAP+' '+str(len(lab.built))+' actors')


if __name__=='__main__':
    build()
