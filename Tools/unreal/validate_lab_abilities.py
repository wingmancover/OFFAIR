"""Two wheel pages, independent action input and the unique left-hand camera in Lvl_3C_Test."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage, check, prop, down, tap, position, face, play_time,
                                 shot, mouse, mouse_aim, link_camera, first_person_arms,
                                 wheel_select)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabAbilityPIE'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc = stage.p,stage.pc
    arms = first_person_arms(pawn)
    lens = pawn.get_component_by_class(u.CameraComponent)
    target = prop('TutorialCameraTarget')
    world, = [c for c in pawn.get_components_by_class(u.PoseableMeshComponent) if c!=arms]

    def anchors(parent):
        left = [c for c in pawn.get_components_by_class(u.SceneComponent)
                if c.get_attach_parent()==parent and str(c.get_attach_socket_name())=='hand_l']
        return sorted(left,key=lambda c:c.get_relative_transform().scale3d.x)
    pocket,reader = anchors(arms)
    shadow,key = anchors(world)
    def holding():
        return pocket.is_visible() and shadow.is_visible() and not reader.is_visible() and not key.is_visible()
    def scanning():
        return reader.is_visible() and key.is_visible() and not pocket.is_visible() and not shadow.is_visible()

    # Estimate distal pad centres along the actual last phalanx. Compare in cm
    # with the meridian of each round casing layer on the current rig.
    def grip(mesh,anchor):
        axis = anchor.get_world_rotation().get_forward_vector()
        scale = anchor.get_world_scale().x
        layers = ((1.1,1.2,7),(2.05,1.3,6.95),(2.9,2.05,6.75),
                  (4,2.3,5.65),(5.8,.77,3.6),(6.2,.8,2.9),(6.88,.55,1.65))
        profile = [(scale*(x+rx*math.cos(i*math.pi/72)),scale*ry*math.sin(i*math.pi/72))
                   for x,rx,ry in layers for i in range(73)]
        pads = []
        for finger,length in zip(('thumb','index','middle','ring','pinky'),(2.05,1.82,1.82,1.82,1.48)):
            name = finger+'_03_l'
            tip = mesh.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)
            tip += mesh.get_bone_rotation_by_name(name,u.BoneSpaces.WORLD_SPACE).get_forward_vector()*length
            ray = tip-anchor.get_world_location()
            depth = ray.dot(axis)
            radius = (ray-axis*depth).length()
            outside = all(((depth/scale-x)/rx)**2+(radius/(scale*ry))**2>1 for x,rx,ry in layers)
            gap = min(math.hypot(depth-x,radius-r) for x,r in profile)
            pads.append(round(gap if outside else -gap,3))
        return pads

    def check_grip(label):
        view = grip(arms,pocket)
        body = grip(world,shadow)
        check(label,holding() and all(.3<gap<1.28 for gap in view+body)
              and max(abs(a-b) for a,b in zip(view,body))<.15,[view,body])

    def choose(name,direction,keep=False,twice=False):
        before = (prop('LabTool'),prop('Ammo'),prop('LabDiscReady'))
        down('Tab',True)
        try:
            yield from play_time(.34)
            check(name+' wheel locks only the view',pc.is_look_input_ignored() and not pc.is_move_input_ignored(),
                  [prop('LabStance'),prop('LabAlert'),prop('Health'),pc.is_move_input_ignored()])
            down('RightMouseButton',True)
            yield from play_time(.21)
            if not keep:
                down('RightMouseButton',False)
                yield from play_time(.12)
            if twice:
                yield from tap('RightMouseButton')
            mouse(direction*22,0)
            yield from play_time(.16)
            mouse(0,0)
            yield from shot(name)
            # As in wheel_select, let HighResShot finish before timing the two Tab-up samples.
            yield from play_time(.10)
            if name=='ability-equip':
                check_grip('Left hand previews a closed camera grip before releasing Tab')
            if name=='ability-stow':
                check('Stow preview hides both left-hand cameras',not pocket.is_visible() and not shadow.is_visible())
            check(name+' preserves active weapon on hover',before==(prop('LabTool'),prop('Ammo'),prop('LabDiscReady')))
        finally:
            down('Mouse2D',False)
            down('Tab',False)
            try:
                yield from play_time(.40)
                check(name+' restores look with no aim or dodge',not pc.is_look_input_ignored()
                      and abs(lens.field_of_view-95)<.3 and prop('LabStance')!='DODGE',
                      [prop('LabStance'),lens.field_of_view,pc.is_look_input_ignored()])
            finally:
                down('RightMouseButton',False)
        yield from play_time(.18)

    def strafe_with_camera(mesh):
        # Use the open start lane, clear of the patrol, relay and overhead scanner.
        yield from position(540,0)
        yield from play_time(.72)
        parts = [c for c in pawn.get_components_by_class(u.StaticMeshComponent)
                 if c.static_mesh and c.static_mesh.get_name()==mesh]
        gear = [pocket,shadow]+parts
        def inventory():
            return (prop('LabTool'),prop('Ammo'),prop('LabDiscReady'))
        before = inventory()
        check(mesh+' equipped with camera',len(parts)==(2 if mesh=='SM_LabHush' else 0) and all(c.is_visible() for c in gear))
        down('D',True)
        down('LeftShift',True)
        try:
            yield from play_time(.15)
            check(mesh+' and camera stay visible in both views',prop('LabStance')=='WALK'
                  and all(c.is_visible() for c in gear) and not any(c.is_visible() for c in [reader,key]) and inventory()==before,
                  [prop('LabStance'),str(pawn.get_actor_location()),[c.is_visible() for c in gear]])
        finally:
            down('LeftShift',False)
            down('D',False)
        yield from play_time(.42)
        check(mesh+' and camera retain inventory',
              all(c.is_visible() for c in gear) and inventory()==before,inventory())
        check_grip(mesh+' restores finger contact')

    yield from position(2070,0)
    yield from choose('ability-locked',-1)
    check('Kit still required',not pocket.is_visible() and not prop('LabLinked'))
    yield from face(prop('LabReceiver'))
    yield from tap('E',1.45)
    yield from position(2640,0)
    yield from choose('ability-equip',-1,keep=True)
    check('Pocket cam in left hand and shadow, right hand free',holding()
          and not prop('LabDiscReady') and prop('LabTool')==1)
    yield from shot('pocket-fists')
    check_grip('Five fingers stay around the camera after equipping')
    yield from strafe_with_camera('SM_LabBayonet')
    # Test input ownership outside the sentry patrol while posing and switching.
    yield from position(540,0)
    yield from tap('LeftControl',.055)
    check('Dodge frees the left hand in both views',prop('LabStance')=='DODGE'
          and not pocket.is_visible() and not shadow.is_visible() and not reader.is_visible() and not key.is_visible())
    yield from play_time(.62)
    check_grip('Dodge restores camera grip and shadow')
    for pitch in (-68,65):
        pc.set_control_rotation(u.Rotator(pitch=pitch))
        yield from play_time(.24)
        check_grip('Both grips follow pitch '+str(pitch))
        yield from shot('grip-down' if pitch<0 else 'grip-up')
    pc.set_control_rotation(u.Rotator())
    yield from play_time(.28)
    for i in range(2):
        yield from tap('LeftMouseButton',.045)
        check('Jab while carrying camera '+str(i),holding() and prop('LabStance')=='R JAB',prop('LabStance'))
        if i==0:
            check_grip('Punch preserves camera contact')
            yield from shot('pocket-punch')
        yield from play_time(.54)
    yield from choose('ability-stow',1)
    check('Stowing frees left hand only',not pocket.is_visible() and not shadow.is_visible() and prop('LabTool')==1)
    yield from choose('ability-ready',-1)
    yield from position(2640,0)
    yield from face(target)
    check('Scanner temporarily takes over left hand',scanning())
    yield from link_camera()
    yield from mouse_aim(prop('TutorialCamera'),prop('LabRelay').get_actor_location())
    yield from tap('E',.94)
    yield from tap('Q',.36)
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',.65)
    yield from position(4010,-332)
    yield from face(prop('LabCells')[0])
    yield from tap('E',.36)
    check('Reload frees support hand',prop('Ammo')==0 and not pocket.is_visible())
    yield from stage.until(lambda: prop('Ammo')==3,2)
    yield from position(4430,50)
    check('Auto reload restores camera beside HUSH',holding() and prop('LabTool')==3)
    yield from strafe_with_camera('SM_LabHush')
    yield from position(4430,50)
    yield from tap('LeftMouseButton',.02)
    check('HUSH fires while left camera stays raised',prop('Ammo')==2 and holding())
    check_grip('Pistol recoil preserves camera contact')
    yield from shot('pocket-hush')
    yield from choose('ability-keep-hush',-1,keep=True)
    check('Ability wheel preserves HUSH',prop('LabTool')==3 and prop('Ammo')==2 and holding())
    yield from choose('back-to-weapons',-1,twice=True)
    check('Two clicks return to weapon page',prop('LabTool')==1 and holding())
    yield from play_time(.32)
    for i in range(2):
        yield from tap('LeftMouseButton',.045)
        check('Right jab keeps camera '+str(i),holding() and prop('LabStance')=='R JAB',prop('LabStance'))
        if i==0:
            check_grip('Right jab preserves camera contact')
            yield from shot('pocket-jab')
        yield from play_time(.34)
    yield from choose('ability-fists',-1,keep=True)
    yield from position(2640,0)
    yield from face(target)
    check('Clear view of scanner before jab',scanning() and 'Hack camera' in prop('PromptText'),prop('PromptText'))
    yield from tap('LeftMouseButton',.045)
    check('Scanner permits right jab',scanning() and prop('LabStance')=='R JAB',prop('LabStance'))
    yield from play_time(.36)
    yield from position(540,0)
    yield from wheel_select('weapons-hush',22,0,3)
    yield from play_time(.32)
    check('Weapon wheel preserves camera',holding() and prop('LabTool')==3)
    pc.set_control_rotation(u.Rotator(pitch=-60))
    yield from play_time(.24)
    down('Q',True)
    try:
        yield from tap('LeftMouseButton',.015)
        check('Right fires during left throw',prop('Ammo')==1 and holding())
        check_grip('Casting hand holds the camera until release')
    finally:
        down('Q',False)
    yield from play_time(.72)
    yield from choose('ability-deployed',-1)
    check('Cannot duplicate the deployed device by wheel',not pocket.is_visible() and not shadow.is_visible())
    deployed, = [c for c in u.GameplayStatics.get_all_actors_of_class(stage.w,u.CameraActor)
                 if isinstance(c.get_attach_parent_actor(),u.StaticMeshActor)]
    yield from face(deployed.get_attach_parent_actor())
    down('E',True)
    try:
        yield from play_time(.89)
        check_grip('Recovered camera returns to the same grip')
        check('Hold recovers to left hand without changing HUSH',holding() and prop('LabTool')==3
              and prop('Ammo')==1 and not u.SystemLibrary.is_valid(deployed) and pc.get_view_target()==pawn)
    finally:
        down('E',False)
    yield from tap('BackSpace',.58)
    check('Restart clears both hands and selection',not prop('LabLinked') and not pocket.is_visible()
          and not shadow.is_visible() and not pc.is_look_input_ignored() and prop('LabTool')==1)


if __name__=='__main__':
    stage.run=run
    stage.start()
