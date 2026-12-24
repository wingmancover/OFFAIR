"""Verify the player shadow caster and hacked camera on Lvl_3C_Test in rendered PIE."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import solo_drill
from validate_motion_lab import (stage, check, prop, down, play_time, tap, position, face,
                                 shot, first_person_arms, link_camera, mouse_aim)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabWorldPIE'
stage.report['input'] = 'Engine key events, controlled positions, Mouse2D pan and inspection zoom'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from solo_drill()
    # Keep the AI active but off the test deck for this static pose comparison.
    # In melee range a hit before camera entry can displace the whole pawn.
    guard = sentry()
    guard.set_actor_location(guard.get_actor_location()+u.Vector(0,0,-600),False,True)
    pawn,pc = stage.p,stage.pc
    cam,target = prop('TutorialCamera'),prop('TutorialCameraTarget')
    lens = target.static_mesh_component
    arms = first_person_arms(pawn)
    world = u.FirstPersonPrimitiveType.WORLD_SPACE_REPRESENTATION
    body, = [c for c in pawn.get_components_by_class(u.PoseableMeshComponent)
             if c.get_editor_property('first_person_primitive_type')==world]
    parts = [c for c in pawn.get_components_by_class(u.StaticMeshComponent)
             if c.static_mesh and c.get_editor_property('first_person_primitive_type')==world]
    check('No physical or first-person blade',not any(c.static_mesh and c.static_mesh.get_name()=='SM_LabBayonet'
          for c in pawn.get_components_by_class(u.StaticMeshComponent)))
    pistol, = [c for c in parts if c.static_mesh.get_name()=='SM_LabHush']
    reader = [c for c in parts if str(c.get_attach_parent().get_attach_socket_name())=='hand_l'
              and c.get_attach_parent().get_relative_transform().scale3d.x>.95]
    bone = lambda name: body.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)
    def gear():
        return [pistol.is_visible(),all(c.is_visible() for c in reader)]
    def snapshot():
        return [bone(k) for k in ('head','hand_l','hand_r','foot_l','foot_r')]
    def displacement(before):
        return [round((p-q).length(),2) for p,q in zip(before,snapshot())]
    def observe(label):
        yield from mouse_aim(cam,pawn.get_actor_location()+u.Vector(0,0,28))
        yield from shot(label+'-wide')
        # Only the close-up uses a test lens. The optical centre and aim stay unchanged.
        fov = cam.camera_component.field_of_view
        try:
            cam.camera_component.set_field_of_view(30)
            yield from play_time(.22)
            yield from shot(label)
        finally:
            cam.camera_component.set_field_of_view(fov)

    yield from position(540,0)
    down('LeftShift',True)
    down('A',True)
    try:
        yield from play_time(.18)
        left,right = bone('hand_l'),bone('hand_r')
        wrist = arms.get_bone_location_by_name('hand_l',u.BoneSpaces.WORLD_SPACE)
        check('Strafing stays unarmed and tracks the shadow wrist',
              prop('LabStance')=='WALK' and prop('LabTool')==1 and not pistol.is_visible() and (left-wrist).length()<8,
              [str(left),str(right),str(wrist)])
    finally:
        down('A',False)
        down('LeftShift',False)
    yield from play_time(.8)
    yield from position(255,820)
    down('LeftShift',True)
    down('W',True)
    try:
        yield from play_time(.10)
        check('Forward sprint stays unarmed',
              prop('LabStance')!='DASH' and prop('LabTool')==1 and not pistol.is_visible(),prop('LabStance'))
        yield from play_time(.25)
        feet,wrists = [],[]
        for _ in range(24):
            feet.append((bone('foot_r')-bone('foot_l')).x)
            wrists.append((bone('hand_r')-bone('hand_l')).x)
            yield 0
        spans = [round(max(s)-min(s),2) for s in (feet,wrists)]
        check('Sprint animates legs and arms in the shadow',prop('LabStance')=='SPRINT'
              and spans[0]>30 and spans[1]>10,spans)
    finally:
        down('W',False)
        down('LeftShift',False)
    yield from position(255,820)
    yield from tap('C',.18)
    yield from tap('LeftControl',.035)
    check('Crouch rejects dodge',pawn.is_crouched and prop('LabStance')=='SNEAK' and
          not pc.is_move_input_ignored(),prop('LabStance'))
    speed=lambda: pawn.get_velocity().length()
    down('W',True)
    try:
        yield from tap('LeftShift',.42)
        check('One tap uncrouches and runs',not pawn.is_crouched and speed()>650 and
              prop('LabStance')=='SPRINT',[speed(),prop('LabStance')])
        yield from tap('LeftShift',.07)
        check('Repeated tap keeps sprint',speed()>650,speed())
        yield from tap('LeftControl',.04)
        check('Standing dodge after rejected crouch input',prop('LabStance')=='DODGE',prop('LabStance'))
        yield from play_time(.59)
        check('Sprint resumes after dodge without Shift',speed()>650 and prop('LabStance')=='SPRINT',
              [speed(),prop('LabStance')])
    finally:
        down('W',False)
    yield from play_time(.42)
    yield from position(255,820)
    down('W',True)
    try:
        yield from play_time(.45)
        check('Walking after a stop requires a fresh tap',395<speed()<440,speed())
        yield from tap('RightShift',.36)
        check('Right Shift starts a new sprint',speed()>640,speed())
    finally:
        down('W',False)
    yield from play_time(.35)
    yield from position(1890,-410)
    check('Single visible full body, first person arms cast no shadow',body.is_visible()
          and not pawn.mesh.is_visible() and arms.is_visible() and not arms.get_editor_property('cast_shadow'))
    check('Only visual world parts under hand sockets',reader and all(c.get_attach_parent().get_attach_parent()==body
          for c in parts) and all(c.get_editor_property('cast_shadow')
          and c.get_collision_enabled()==u.CollisionEnabled.NO_COLLISION for c in [body]+parts),len(parts))
    check('Start unarmed',gear()==[False,False],gear())
    pc.set_control_rotation(u.Rotator(yaw=38,pitch=-41))
    yield from play_time(.42)
    yield from shot('shadow')
    # HighResShot can add a 400 ms frame. Let that frame finish before timing input.
    yield from play_time(.12)
    idle = snapshot()
    yield from tap('LeftControl',.075)
    moved = displacement(idle)
    check('Dodge shifts head and wrists in the world',prop('LabStance')=='DODGE' and min(moved[:3])>55,moved)
    yield from shot('shadow-dodge')
    yield from play_time(.48)
    start = snapshot()
    yield from tap('LeftMouseButton',.055)
    jab = displacement(start)
    check('Left jab reaches the shadow',jab[1]>10 and prop('LabStance')=='L JAB',jab)
    yield from shot('shadow-jab')
    yield from play_time(.7)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.88)
        loaded=snapshot()
        gaps=[(loaded[i]-arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)).length()
              for i,side in enumerate('lr',1)]
        check('Shadow follows the guard and raised palm',prop('LabStance')=='CHARGED' and max(gaps)<8,
              [gaps,prop('LabStance')])
        yield from shot('shadow-wind')
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.16)
    drive=displacement(loaded)
    check('Heavy release drives the torso and leads with the right palm',prop('LabStance')=='HEAVY' and
          drive[0]>3 and drive[2]>drive[1]+8,drive)
    yield from shot('shadow-drive')
    yield from play_time(.64)
    yield from position(2070,0)
    yield from face(prop('LabReceiver'))
    yield from tap('E')
    yield from position(1890,-410)
    yield from face(target)
    yield from play_time(1.3)
    high = bone('head')-bone('neck_01')
    pc.set_control_rotation(u.Rotator(yaw=pc.get_control_rotation().yaw,pitch=-43))
    yield from play_time(.35)
    delta = (bone('head')-bone('neck_01')-high).length()
    check('Head follows vertical look at the same yaw',delta>2,round(delta,2))
    yield from face(target)
    yield from play_time(.48)
    check('Scanning with empty right hand',gear()==[False,True],gear())
    down('LeftMouseButton',True)
    try:
        yield from play_time(.50)
        check('Reader remains in the left hand while charging',
              prop('LabStance')=='CHARGED' and gear()==[False,True],[prop('LabStance'),gear()])
        single=snapshot()
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.15)
    drive=displacement(single)
    check('Occupied left hand keeps the right cross',gear()==[False,True] and
          prop('LabStance')=='HEAVY' and drive[2]>drive[1]+6,[gear(),prop('LabStance'),drive])
    yield from play_time(.65)
    upright = snapshot()
    yield from tap('C',.36)
    yield from face(target)
    yield from play_time(.33)
    low = snapshot()
    origin = pawn.get_actor_location()
    drop = [round(a.z-b.z,2) for a,b in zip(upright,low)]
    check('Crouch lowers head and wrists while both feet stay planted',
          all(40<x<80 for x in drop[:3]) and max(map(abs,drop[3:]))<3,drop)
    yield from link_camera()
    check('Link hides first person and camera housing only',
          not arms.is_visible() and not lens.is_visible() and body.is_visible()
          and gear()==[False,True],gear())
    yield from observe('self')
    drift = displacement(low)
    check('No external displacement during camera pan',(pawn.get_actor_location()-origin).length()<1 and prop('Health')==100)
    check('Camera pan keeps crouch and entry pose',max(drift)<6,drift)
    yield from tap('Q',.48)
    check('Q restores lens and first person',not prop('RemoteActive') and arms.is_visible()
          and lens.is_visible() and prop('LabStance')=='SNEAK')
    yield from tap('C',.35)
    yield from face(target)
    yield from link_camera()
    yield from observe('self-up')
    check('Standing in feed matches pre-crouch height',abs(bone('head').z-upright[0].z)<4)
    yield from mouse_aim(cam,prop('LabRelay').get_actor_location())
    yield from tap('E')
    check('Relay still works with hidden housing',prop('SecurityDisabled'))
    yield from tap('Q',.95)
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',.64)
    check('HUSH equipped',gear()==[True,False],gear())
    yield from position(1890,-410)
    yield from face(target)
    yield from play_time(.6)
    yield from link_camera()
    yield from observe('self-pistol')
    check('Camera keeps HUSH and signal key',gear()==[True,True],gear())
    target.set_actor_hidden_in_game(True)
    yield from play_time(.48)
    check('Lost camera restores component without undoing actor invalidation',
          not prop('RemoteActive') and target.get_editor_property('hidden') and lens.is_visible()
          and arms.is_visible() and gear()==[True,False],gear())
    # Turn away before bringing the camera back online. A scan owns the slot input.
    yield from position(1890,-410)
    target.set_actor_hidden_in_game(False)
    yield from tap('One',.62)
    check('Fists stow the physical HUSH',gear()==[False,False],gear())
    yield from face(target)
    yield from play_time(.6)
    yield from link_camera()
    yield from observe('self-no-blade')
    check('Camera preserves the free right hand',gear()==[False,True],gear())
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(.8)
    check('Death exits remote and clears equipment poses',not prop('RemoteActive') and lens.is_visible()
          and arms.is_visible() and gear()==[False,False],gear())
    yield from position(1890,-410)
    yield from face(target)
    yield from link_camera()
    yield from tap('BackSpace',.55)
    check('Restart releases camera, keeps a single shadow body',not prop('RemoteActive')
          and lens.is_visible() and not prop('LabLinked') and gear()==[False,False]
          and len(pawn.get_components_by_class(u.PoseableMeshComponent))==2,gear())


if __name__=='__main__':
    stage.run=run
    stage.start()
