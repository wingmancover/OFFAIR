"""Engine-input coverage for thrown and fixed cameras on Lvl_3C_Test."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import solo_drill
from validate_motion_lab import (stage, check, prop, down, tap, position, face, play_time,
                                 shot, mouse, mouse_aim, link_camera, first_person_arms)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabPocketPIE'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from solo_drill()
    pawn,pc = stage.p,stage.pc
    fixed = prop('TutorialCamera')
    target = prop('TutorialCameraTarget')
    gate = prop('TutorialGate')
    arms = first_person_arms(pawn)

    def actors(cls):
        return u.GameplayStatics.get_all_actors_of_class(stage.w,cls)

    baseline = set(actors(u.CameraActor))

    def nodes():
        return [c for c in actors(u.CameraActor) if c not in baseline]

    def body():
        return (not prop('RemoteActive') and pc.get_view_target()==pawn
                and not pc.is_move_input_ignored() and not pc.is_look_input_ignored())

    def current():
        cams = nodes()
        check('Single deployed camera',len(cams)==1,len(cams))
        cam = cams[0]
        shell = cam.get_attach_parent_actor()
        check('Lens attached to device',isinstance(shell,u.StaticMeshActor))
        return cam,shell

    def connect(cam,shell):
        yield from face(shell)
        check('E pocket prompt','[E]  Hack pocket cam' in prop('PromptText'),prop('PromptText'))
        yield from tap('E',.26)
        check('E enters pocket feed',pc.get_view_target()==cam and prop('RemoteActive')
              and pc.is_move_input_ignored() and not arms.is_visible())

    def rotate(pitch,yaw):
        pc.set_control_rotation(u.Rotator(0,pitch,yaw))
        yield from play_time(.18)

    yield from position(2070,0)
    yield from face(target)
    yield from tap('Q',1)
    check('No device without kit',body() and not nodes())
    yield from face(prop('LabReceiver'))
    yield from tap('E',.4)
    check('Kit collected',prop('LabLinked'))
    yield from position(2640,0)
    yield from rotate(3,0)
    down('Q',True)
    try:
        yield from play_time(.115)
        yield from shot('windup')
        check('Throw has windup',body() and not nodes())
        yield from play_time(.21)
        yield from shot('flight')
        yield from play_time(.68)
        cam,shell = current()
        p = shell.get_actor_location()
        check('Impact on shutter',shell.get_attach_parent_actor()==gate and abs(p.x-3617.5)<1
              and 110<p.z<240,str(p))
        yield from play_time(.75)
        check('Holding Q does not repeat or connect',nodes()==[cam] and body()
              and (shell.get_actor_location()-p).length()<.01)
    finally:
        down('Q',False)
    yield from play_time(.3)
    check('Weapon and bullets unchanged',not prop('LabDiscReady') and prop('LabTool')==1 and prop('Ammo')==0)
    yield from shot('stick')
    yield from tap('Q',.7)
    check('Second throw preserves the original camera',body() and nodes()==[cam]
          and (shell.get_actor_location()-p).length()<.01)
    down('E',True)
    try:
        yield from play_time(.76)
        check('Distant hold cannot recover or link',body() and nodes()==[cam])
    finally:
        down('E',False)
    yield from play_time(.22)
    check('Releasing a long press at range is not a tap',body() and nodes()==[cam])
    yield from rotate(0,180)
    yield from tap('E',.25)
    check('Looking away prevents a link',body() and nodes()==[cam])
    yield from face(shell)
    aim = pc.get_control_rotation()
    yield from rotate(aim.pitch,aim.yaw+3)
    yield from tap('E',.25)
    check('Near miss outside housing cannot link',body() and 'Hack pocket' not in prop('PromptText'))
    yield from face(shell)
    down('E',True)
    try:
        yield from play_time(.06)
        pc.set_control_rotation(u.Rotator(0,aim.pitch,aim.yaw+3))
        yield from play_time(.08)
    finally:
        down('E',False)
    yield from play_time(.18)
    check('Losing aim before releasing E cancels the tap',body() and nodes()==[cam])
    yield from position(240,0)
    yield from face(shell)
    yield from tap('E',.26)
    check('Distance still limits a direct tap',body() and nodes()==[cam])
    yield from position(3450,0)
    yield from face(shell)
    yield from play_time(.36)
    yield from shot('near')
    yield from connect(cam,shell)
    yield from tap('Q',.32)
    check('Nearby tap links without recovery',body() and nodes()==[cam])
    yield from face(shell)
    down('E',True)
    try:
        yield from play_time(.22)
        yield from rotate(0,90)
        yield from face(shell)
        yield from play_time(.66)
    finally:
        down('E',False)
    yield from play_time(.18)
    check('Looking away cancels hold without recapture',body() and nodes()==[cam])
    # An obscured device and a held E must not capture a later interaction.
    yield from position(2600,0)
    panel = prop('LabDrones')[1]
    saved = panel.get_actor_transform()
    try:
        center = (pawn.get_component_by_class(u.CameraComponent).get_world_location()+p)*.5
        panel.set_actor_location(center,False,True)
        check('Shutter sight line blocked by movable drone',(panel.get_actor_location()-center).length()<1)
        yield from face(shell)
        yield from tap('E',.25)
        check('A blocked tap stays on foot',body() and nodes()==[cam])
        down('E',True)
        yield from play_time(.22)
        check('Blocked portable lens stays disconnected',body() and 'Hack pocket' not in prop('PromptText'),
              [prop('LabStance'),prop('Health'),prop('RemoteActive'),prop('PromptText'),
               pc.is_move_input_ignored(),pc.is_look_input_ignored(),
               round((panel.get_actor_location()-center).length()),prop('LabAlert')])
        panel.set_actor_transform(saved,False,True)
        yield from play_time(.26)
        check('Held E cannot link when cover clears',body() and 'Hack pocket' in prop('PromptText'))
    finally:
        panel.set_actor_transform(saved,False,True)
        down('E',False)
    yield from position(2640,0)
    yield from connect(cam,shell)
    yield from shot('feed')
    before = cam.get_actor_rotation()
    mouse(12,4)
    try:
        yield from play_time(.24)
    finally:
        down('Mouse2D',False)
    check('Mouse controls portable camera',abs(cam.get_actor_rotation().yaw-before.yaw)>1)
    yield from mouse_aim(cam,prop('LabRelay').get_actor_location())
    yield from tap('E')
    check('Pocket feed is observation only',not prop('SecurityDisabled') and not prop('CameraLearned')
          and pc.get_view_target()==cam)
    down('Q',True)
    try:
        yield from play_time(.72)
        check('Q exits without a new throw',body() and nodes()==[cam] and arms.is_visible())
    finally:
        down('Q',False)
    yield from play_time(.2)

    yield from face(target)
    yield from shot('fixed-prompt')
    yield from link_camera()
    check('E enters fixed camera',pc.get_view_target()==fixed and prop('CameraLearned'))
    yield from mouse_aim(fixed,prop('LabRelay').get_actor_location())
    yield from tap('E',1.02)
    check('Relay works and stuck device follows moving gate',prop('SecurityDisabled')
          and shell.get_actor_location().z>p.z+420 and cam.get_actor_location().z>p.z+420)
    yield from tap('Q',.45)
    check('Back on foot after fixed camera',body())

    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',.66)
    check('E picks up the local weapon without linking',body() and prop('HasGun') and nodes()==[cam])
    yield from tap('Two',.56)

    # Return the moving test fixture to hand height in this PIE instance only.
    up = gate.get_actor_transform()
    try:
        gate.set_actor_location(gate.get_actor_location()-u.Vector(0,0,440),False,True)
        yield from position(3450,0)
        yield from face(shell)
        check('Nearby recovery prompt','Hold to recover' in prop('PromptText'),prop('PromptText'))
        down('E',True)
        try:
            yield from play_time(.32)
            check('Pending recovery stays in body',body() and nodes()==[cam])
            yield from shot('recover')
            yield from play_time(.47)
            check('Hold returns the only device',body() and not nodes()
                  and not u.SystemLibrary.is_valid(shell) and not u.SystemLibrary.is_valid(cam))
        finally:
            down('E',False)
    finally:
        gate.set_actor_transform(up,False,True)
    yield from position(2640,0)
    yield from rotate(-40,0)
    yield from tap('Q',.74)
    floor_cam,floor_shell = current()
    check('Recovered camera can be thrown on the floor',not u.SystemLibrary.is_valid(cam)
          and not u.SystemLibrary.is_valid(shell) and abs(floor_shell.get_actor_location().z)<4
          and floor_cam.get_actor_location().z>8,str(floor_shell.get_actor_location()))
    yield from connect(floor_cam,floor_shell)
    yield from shot('floor')
    floor_cam.destroy_actor()
    yield from play_time(.36)
    check('Lens loss exits feed and clears device',body() and not nodes()
          and not u.SystemLibrary.is_valid(floor_shell))

    # Q must throw even with the fixed lens in focus. The two targets can overlap.
    yield from position(2850,-420)
    yield from face(target)
    check('Fixed camera ready before throw','[E]  Hack camera' in prop('PromptText'))
    yield from tap('Q',.78)
    rig_cam,rig_shell = current()
    check('Q throws at the fixed camera without connecting',body() and rig_shell.get_attach_parent_actor()==target)
    yield from face(target)
    check('Can still target fixed lens next to attached device','[E]  Hack camera' in prop('PromptText'),prop('PromptText'))
    yield from connect(rig_cam,rig_shell)
    yield from tap('Q',.34)
    check('Nearby cameras exit without redeploying',body() and nodes()==[rig_cam])

    rig_cam.destroy_actor()
    yield from play_time(.3)
    check('Lost device restores the charge',body() and not nodes())

    # Look up into the underside of the lighting truss, then lose its host.
    yield from position(2070,420)
    yield from face(u.Vector(2350,420,814))
    yield from tap('Q',.92)
    top_cam,top_shell = current()
    check('Overhead camera points down into room',top_cam.get_actor_forward_vector().z<-.8
          and top_cam.get_actor_location().z<top_shell.get_actor_location().z,str(top_shell.get_actor_location()))
    yield from connect(top_cam,top_shell)
    yield from shot('overhead')
    host = top_shell.get_attach_parent_actor()
    host.set_actor_hidden_in_game(True)
    try:
        yield from play_time(.4)
        check('Missing host disconnects and releases input',body() and not nodes())
    finally:
        host.set_actor_hidden_in_game(False)

    yield from position(2750,850)
    yield from rotate(2,90)
    yield from tap('Q',.86)
    cam,shell = current()
    check('Wall cladding catches throw',1578<shell.get_actor_location().y<1582
          and cam.get_actor_location().y<1572,str(shell.get_actor_location()))
    yield from connect(cam,shell)
    attempt = prop('AttemptId')
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(.6)
    check('Death restores body and removes equipment',body() and not nodes() and prop('LabLinked')
          and not u.SystemLibrary.is_valid(shell) and prop('AttemptId')==attempt+1)
    yield from position(2640,0)
    yield from rotate(3,0)
    yield from tap('Q',.01)
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(.94)
    check('Death before release cancels cast',not nodes() and body())
    yield from position(2640,0)
    yield from rotate(3,0)
    yield from tap('Q',.215)
    yield from tap('BackSpace',1.2)
    check('Restart in flight has no late attachment',body() and not nodes() and not prop('LabLinked'))


if __name__=='__main__':
    stage.run=run
    stage.start()
