"""Author only the standalone 3C rehearsal stage and its pawn and mode subclasses."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
from graph_builder import compile_bp, create_bp, generated_class, save

LAB = '/Game/OFFAIR/MotionLab'
MAP = '/Game/OFFAIR/Levels/Lvl_3C_Test'
BASE = '/Game/OFFAIR/Region/'
F = '/Game/OFFAIR/Environment/WatchingEye/'
levels = u.get_editor_subsystem(u.LevelEditorSubsystem)
actors = u.get_editor_subsystem(u.EditorActorSubsystem)
editor = u.get_editor_subsystem(u.UnrealEditorSubsystem)
library = u.get_editor_subsystem(u.EditorAssetSubsystem)


def parent(name):
    return u.load_class(None, BASE + name + '.' + name + '_C')


def classes():
    pawn = create_bp(LAB + '/BP_3C_Pawn', parent('BP_RegionShooterCharacter'))
    defaults = u.get_default_object(generated_class(pawn))
    movement = defaults.character_movement
    assert movement.get_outer() == defaults
    nav = movement.get_editor_property('nav_agent_props')
    nav.set_editor_property('can_crouch', True)
    movement.set_editor_property('nav_agent_props', nav)
    movement.set_editor_property('crouched_half_height', 60)
    movement.set_editor_property('max_walk_speed_crouched', 180)
    movement.set_editor_property('jump_z_velocity', math.sqrt(2 * 980 * movement.gravity_scale * 85))
    save(pawn)
    assert u.get_default_object(generated_class(pawn)).character_movement.get_editor_property('nav_agent_props').get_editor_property('can_crouch')
    mode = create_bp(LAB + '/BP_3C_Mode', parent('BP_RegionGameMode'))
    u.get_default_object(generated_class(mode)).set_editor_property('default_pawn_class', generated_class(pawn))
    save(mode)
    return generated_class(mode)


TAG = 'OA_3C_AUTHORED'
materials = {}
shapes = {}
built = []


def place(cls, name, pos, pitch=0, yaw=0):
    item = actors.spawn_actor_from_class(cls, u.Vector(*pos), u.Rotator(pitch=pitch, yaw=yaw, roll=0))
    assert item, name
    item.tags = [TAG]
    item.set_folder_path('OA_3C/' + name.split('_')[0])
    item.set_actor_label('Lab_' + name)
    built.append(item)
    return item


def part(name, pos, size, mat='metal', solid=False, moving=False, shape='Cube', pitch=0, yaw=0):
    actor = place(u.StaticMeshActor, name, pos, pitch, yaw)
    mesh = actor.static_mesh_component
    mesh.set_static_mesh(shapes[shape])
    mesh.set_material(0, materials[mat])
    actor.set_actor_scale3d(u.Vector(*(value / 100 for value in size)))
    if moving:
        mesh.set_mobility(u.ComponentMobility.MOVABLE)
    if not solid:
        actor.set_actor_enable_collision(False)
        mesh.set_collision_enabled(u.CollisionEnabled.NO_COLLISION)
    return actor


def label(name, value, pos, size=27, yaw=180):
    actor = place(u.TextRenderActor, name, pos, yaw=yaw)
    text = actor.text_render
    text.set_text(value)
    text.set_world_size(size)
    text.set_horizontal_alignment(u.HorizTextAligment.EHTA_CENTER)
    text.set_vertical_alignment(u.VerticalTextAligment.EVRTA_TEXT_CENTER)
    text.set_text_render_color(u.Color(255,242,207,255))
    actor.set_actor_enable_collision(False)


def ring(name, x, y, z, radius, mat, width=9):
    for index in range(40):
        angle = math.tau * index / 40
        part(name,(x,y + radius * math.sin(angle),z + radius * math.cos(angle)),
             (math.tau * radius / 40 + 1,width,width),mat,pitch=-math.degrees(angle),yaw=90)


def lights():
    sun = place(u.DirectionalLight,'Rig_Sun',(500,0,1800),-46,27).light_component
    sun.set_mobility(u.ComponentMobility.MOVABLE)
    sun.set_intensity(7.4)
    sun.set_light_color(u.LinearColor(1,.74,.52,1))
    sky = place(u.SkyLight,'Rig_Sky',(1000,0,1400)).light_component
    sky.set_mobility(u.ComponentMobility.MOVABLE)
    sky.set_intensity(1.15)
    sky.set_editor_property('real_time_capture',True)
    place(u.SkyAtmosphere,'Rig_Atmosphere',(0,0,0))
    for index, pos in enumerate([(550,-650,530),(1520,410,670),(2590,-170,530),(3260,960,420),
                                 (4020,0,480),(5020,-760,650),(5050,760,650)]):
        lamp = place(u.PointLight,'Rig_Pool',pos).light_component
        lamp.set_mobility(u.ComponentMobility.MOVABLE)
        lamp.set_intensity(2550)
        lamp.set_light_color(u.LinearColor(*((1,.69,.46) if index%2 else (.46,.8,1)),1))
        lamp.set_editor_property('attenuation_radius',1450)
        lamp.set_cast_shadows(False)
    volume = place(u.PostProcessVolume,'Rig_Exposure',(300,0,320))
    volume.set_editor_property('unbound',True)
    settings = volume.get_editor_property('settings')
    for key, value in dict(auto_exposure_min_brightness=2.6,auto_exposure_max_brightness=2.6,
                           auto_exposure_bias=0,bloom_intensity=.21,motion_blur_amount=0).items():
        settings.set_editor_property('override_'+key,True)
        settings.set_editor_property(key,value)
    volume.set_editor_property('settings',settings)


def studio():
    part('Hall_Deck',(2900,0,-35),(5840,3240,70),'floor',True)
    for x in range(0,5801,400):
        part('Hall_Joint',(x,0,.1),(2,3200,.15),'seam')
    for y in range(-1400,1500,400):
        part('Hall_Joint',(2900,y,.2),(5800,2,.15),'seam')
    for x in (0,5800):
        part('Hall_End',(x,0,430),(40,3210,860),'metal',True)
    for side in (-1,1):
        part('Hall_Wall',(2900,side*1620,430),(5800,44,860),'metal',True)
        for x in range(200,5801,400):
            part('Hall_Panel',(x,side*1590,309),(385,20,605),'stone')
            part('Hall_Louver',(x,side*1572,460),(369,18,210),'metal')
            part('Hall_Strip',(x,side*1557,576),(350,8,6),'amber')
            part('Hall_Support',(x-195,side*1560,420),(22,70,840),'nickel')
        for height in (32,650,793):
            part('Hall_Rail',(2900,side*1550,height),(5780,26,18),'nickel')
        for x in (410,1380,2350,3360,4300,5390):
            part('Hall_Truss',(x,side*750,836),(46,1500,44),'metal')
            part('Hall_PanelLight',(x,side*670,811),(29,970,6),'white')
        for y in (360,1210):
            part('Hall_Line',(1770,side*y,.45),(3470,6,.45),'white')
        for x in range(520,3350,180):
            part('Hall_Tick',(x,side*1285,.55),(10,58,.55),'amber')
    label('Signs_Wall','O F F A I R     /     P E R F O R M A N C E    L A B',(24,0,275),60,0)
    label('Signs_End','03    /    END OF STAGE',(5775,0,410),82)
    label('Signs_End','BACKSPACE    /    RESTART',(5775,0,278),35)
    for y in (-880,880):
        part('Hall_Column',(3650,y,404),(84,1120,808),'metal',True)
        part('Hall_Panel',(3604,y,352),(10,1085,678),'stone')
        part('Hall_Inset',(3595,y,403),(15,860,452),'metal')
    for y in (-1515,1515):
        part('Hall_Jamb',(3650,y,395),(84,180,790),'metal',True)
    part('Hall_Header',(3650,0,636),(84,700,472),'metal',True)
    part('Hall_HeaderLine',(3603,0,416),(13,642,12),'amber')
    label('Signs_Gate','03    /    RANGE',(3598,0,535),56)
    for y in (-315,315):
        part('Hall_GateStrip',(3600,y,203),(18,10,404),'amber')
    ring('Hall_Iris',3560,0,1010,333,'metal',46)
    ring('Hall_Iris',3532,0,1010,318,'red',17)
    part('Hall_IrisCore',(3540,0,1010),(220,220,75),'metal',shape='Cylinder',pitch=90)
    part('Hall_Eye',(3490,0,1010),(85,135,135),'amber',shape='Sphere')
    for x in (1080,2260,4610):
        for y in (-1460,1460):
            part('Hall_Pier',(x,y,155),(154,154,310),'ivory',True,shape='Cylinder')
            part('Hall_Belt',(x,y,239),(158,158,24),'amber',shape='Cylinder')
    for x in (390,1970,4100):
        for side in (-1,1):
            part('Hall_Dash',(x,side*45,.7),(105,10,.4),'cyan',yaw=side*-34)


def path():
    for y in (-1120,-520):
        part('Course_LeftSide',(1280,y,113),(640,38,226),'ivory',True)
    part('Course_Crawl',(1280,-820,179),(640,610,94),'metal',True)
    for x in (955,1604):
        part('Course_Rim',(x,-820,133),(5,558,6),'cyan')
    label('Signs_Low','C    /    LOW PASS',(954,-820,186),34)
    for y in (-1060,-580):
        part('Course_Guide',(1280,y,1),(860,6,.6),'cyan')
    obstacles = []
    for name,x,width,height,action in [('Vault',1050,88,98,'VAULT'),('Climb',1650,285,153,'CLIMB')]:
        obstacles.append(part('Course_'+name,(x,0,height/2),(width,520,height),'metal',True))
        part('Course_Top',(x,0,height+.5),(width,520,1),'ivory')
        part('Course_Line',(x-width/2-1,0,height-8),(3,516,8),'amber')
        label('Signs_'+name,'SPACE    /    '+action,(x-width/2-2,0,height*.48),24)
    for x,y,title in [(1470,-820,'01 A   /   SNEAK'),(1470,0,'01 B   /   VAULT'),(1470,820,'01 C   /   SPRINT')]:
        part('Signs_Panel',(x,y,315),(17,526,86),'metal')
        label('Signs_Track',title,(x-10,y,315),34)
        for side in (-1,1):
            part('Rig_Wire',(x,y+side*221,586),(4,4,458),'nickel')
        part('Signs_Rule',(x-10,y,276),(4,517,5),'cyan' if y<0 else 'amber')
    for x in (1550,2490):
        part('Course_Jump',(x,820,29),(105,520,58),'ivory',True)
        part('Course_JumpEdge',(x-53,820,43),(6,520,7),'amber')
    label('Signs_Jump','SPACE    /    JUMP',(1494,820,20),18)
    return obstacles


def devices():
    part('Kit_Base',(2320,0,46),(138,210,92),'metal',True)
    part('Kit_Trim',(2320,0,85),(141,212,3),'cyan')
    label('Signs_Kit','SIGNAL   KEY',(2249,0,55),22)
    receiver = part('Kit_Receiver',(2310,0,111),(25,62,38),'metal',True,True)
    part('Signs_Pickup',(2485,0,202),(8,472,66),'metal')
    label('Signs_Key','02    /    SIGNAL KEY',(2479,0,202),30)
    for y in (-199,199):
        part('Signs_Post',(2485,y,102),(9,9,204),'nickel')
    part('Rig_CameraRod',(3140,-780,620),(22,22,441),'metal')
    part('Rig_Shell',(3140,-780,395),(92,140,140),'ivory',shape='Sphere')
    part('Rig_Ring',(3100,-780,395),(104,104,43),'metal',shape='Cylinder',pitch=90)
    lens = part('Rig_Lens',(3073,-780,395),(48,79,79),'cyan',True,shape='Sphere')
    label('Signs_Cam','E    /    CAMERA',(3050,-780,277),32)
    camera = place(u.CameraActor,'Rig_View',(3180,-742,382),-10,56)
    camera.camera_component.set_field_of_view(84)
    camera.camera_component.set_editor_property('constrain_aspect_ratio',False)
    relay = part('Rig_Relay',(3540,548,270),(98,132,165),'amber',True)
    label('Signs_Relay','RELAY',(3487,548,397),38)
    gate = part('Rig_Shutter',(3650,0,200),(65,633,400),'nickel',True,True)
    return dict(LabReceiver=receiver,TutorialCamera=camera,TutorialCameraTarget=lens,TutorialGate=gate,LabRelay=relay)


def range_props():
    bots = []
    for index,(x,y) in enumerate([(1930,-820),(3060,820),(4890,-705),(5160,-70),(5350,662)]):
        part('Target_Plinth',(x,y,18),(125,125,36),'metal',True,shape='Cylinder')
        part('Target_Trim',(x,y,37),(119,119,5),'amber',shape='Cylinder')
        bots.append(part('Target_Drone'+str(index+1),(x,y,124),(86,86,86),'ivory',True,True,shape='Sphere'))
    label('Signs_Sneak','F   /   IN SNEAK',(2120,-820,199),24)
    part('Range_Bench',(4120,0,46),(130,190,92),'metal',True)
    label('Signs_Range','SIMULATOR',(4052,0,55),22)
    item = part('Range_Unlock',(4110,0,110),(47,76,35),'metal',True,True)
    cells = []
    for index,y in enumerate((-332,332)):
        cells.append(part('Range_Cell'+str(index+1),(4190,y,16),(64,54,32),'metal',True,True))
        label('Signs_Rounds','+ 3',(4190,y,75),28)
    disc = part('Range_Disc',(360,0,40),(36,16,7),'cyan',False,True)
    disc.set_actor_hidden_in_game(True)
    return dict(LabDisc=disc,LabUnlock=item,LabCells=cells,LabDrones=bots)


def build():
    mode = classes()
    for name in ('Cube','Cylinder','Sphere'):
        shapes[name] = u.load_asset('/Engine/BasicShapes/'+name)
    for key in ('floor','seam','ivory','metal','amber','cyan','white','red'):
        materials[key] = u.load_asset('/Game/OFFAIR/Materials/Layout/M_Lay_'+key)
    for name in ('Stone','Nickel','Coral'):
        materials[name.lower()] = u.load_asset(F+'M_F_'+name)
    assert all(materials.values()) and all(shapes.values())
    if library.does_asset_exist(MAP):
        assert levels.load_level(MAP)
        previous = [item for item in actors.get_all_level_actors() if TAG in item.tags]
        assert previous, 'Map exists without generated content'
        for item in previous:
            assert actors.destroy_actor(item)
    else:
        assert levels.new_level(MAP,False)
    settings = editor.get_editor_world().get_world_settings()
    settings.set_editor_property('default_game_mode', mode)
    settings.set_editor_property('force_no_precomputed_lighting',True)
    start = place(u.PlayerStart,'Spawn',(218,0,100))
    studio()
    refs = dict(MotionLab=True,LabDamageEnabled=True,StartA=start,LabObstacles=path())
    refs.update(devices())
    refs.update(range_props())
    lights()
    refs['BaselineActors'] = [refs[key] for key in ('LabReceiver','TutorialGate','TutorialCamera','LabUnlock','LabDisc')] + refs['LabCells'] + refs['LabDrones']
    for key,sound in dict(CameraEnterSound='CameraEnter',CameraExitSound='CameraExit',SaveSound='MemorySaved',
                          GuardHitSound='GuardHitConfirm',CardDropSound='CredentialDrop').items():
        refs[key] = u.load_asset(BASE+'Audio/S_'+sound)
    refs.update(FeedbackShape=shapes['Cube'],PlayerTracerMaterial=materials['cyan'],GuardTracerMaterial=materials['coral'])
    for bp in ('BP_RegionLoopDirector','BP_RegionHUD'):
        compile_bp(u.load_asset(BASE+bp))
    director = place(parent('BP_RegionLoopDirector'),'Director',(100,0,0))
    for key,value in refs.items():
        assert value, key
        director.set_editor_property(key,value)
    assert director.get_editor_property('MotionLab')
    editor.set_level_viewport_camera_info(u.Vector(225,0,181),u.Rotator())
    assert levels.save_current_level()
    u.log('OA LAB AUTHORED ' + str(len(built)))


if __name__ == '__main__':
    build()
