"""Motion Lab sentry. Engine inputs with controlled start points in the isolated test map."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage, check, prop, down, play_time, tap, position, face,
                                 shot, action_frame, link_camera, mouse_aim, delta)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabSentryPIE'


def sentry():
    guard, = [a for a in u.GameplayStatics.get_all_actors_of_class(stage.w,u.SkeletalMeshActor)
              if a.get_owner()==stage.d]
    return guard


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc = stage.p,stage.pc
    lens = pawn.get_component_by_class(u.CameraComponent)
    mesh = lambda: sentry().skeletal_mesh_component
    falling = lambda: mesh().is_simulating_physics('pelvis')
    post = sentry().get_actor_location()
    center = post+u.Vector(0,0,120)

    def free():
        return pc.get_view_target()==pawn and not pc.is_look_input_ignored() and not pc.is_move_input_ignored()

    def behind():
        yield from position(post.x-120,post.y)
        if not pawn.is_crouched:
            yield from tap('LeftControl',.35)
        yield from face(center)
        check('Rear prompt','Execute sentry' in prop('PromptText'),prop('PromptText'))

    def reset():
        yield from tap('BackSpace',.42)
        check('One fresh guard and free input',free() and not falling() and
              (sentry().get_actor_location()-post).length()<1 and mesh().get_socket_location('head').z>145)

    check('Manny is solid',mesh().skeletal_mesh_asset.get_name()=='SKM_Manny_Simple'
          and sentry().get_actor_bounds(True)[1].z>80)
    yield from position(post.x-120,post.y)
    yield from face(center)
    yield from tap('F')
    check('Standing cannot execute',free() and 'Sneak' in prop('PromptText'))
    yield from tap('LeftControl',.35)
    for name,x,y in [('Distant',-185,0),('Side',0,112),('Front',140,0)]:
        yield from position(post.x+x,post.y+y)
        yield from face(center)
        yield from tap('F')
        check(name+' cannot execute',free() and not falling() and 'Execute' not in prop('PromptText'))
    yield from position(post.x+111,post.y)
    yield from play_time(.55)
    check('Front counter pushes player away',pawn.get_actor_location().x>post.x+123,pawn.get_actor_location().x)
    yield from reset()
    yield from behind()
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(post+u.Vector(-60,0,195),False,True)
        yield from tap('F')
        check('Shutter blocks execution',free() and 'Execute' not in prop('PromptText'))
    finally:
        shutter.set_actor_transform(saved,False,True)
    yield from play_time(.1)
    yield from tap('F',.24)
    check('Execution starts before reset',not free() and not falling())
    yield from reset()
    yield from behind()
    yield from tap('F',.64)
    attempt=prop('AttemptId')
    check('Contact before death',not free() and not falling())
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(1.74)
    check('Death cancels pending fall',free() and not falling() and prop('AttemptId')==attempt+1)
    yield from behind()
    yield from tap('F',.24)
    sentry().destroy_actor()
    yield from play_time(.25)
    check('Target loss releases input',free() and abs(lens.field_of_view-95)<.5)
    yield from reset()

    # Rear direction follows the live actor. Only this PIE copy is rotated.
    sentry().set_actor_rotation(u.Rotator(yaw=0),False)
    yield from position(post.x,post.y-122)
    yield from tap('LeftControl',.36)
    yield from face(center)
    check('Rotated rear accepted','Execute sentry' in prop('PromptText'))
    yield from reset()
    yield from behind()
    yield from tap('Two',.36)
    view=pc.get_control_rotation()
    yield from shot('before')
    yield from play_time(.12)
    yield from tap('F',.35)
    check('Execution locks only during action',pc.is_move_input_ignored() and pc.is_look_input_ignored()
          and prop('LabStance')=='TAKEDOWN' and lens.get_world_location().z>132 and not falling())
    yield from action_frame('reach')
    yield from tap('F',0)
    down('LeftMouseButton',True)
    try:
        yield from stage.until(lambda:falling(),1)
        check('Body enters physics before return',not free() and prop('LabDiscReady'))
        yield from stage.until(free,1.4)
        yield from play_time(1.15)
        check('Guard settles on floor',-5<mesh().get_socket_location('pelvis').z<42,
              mesh().get_socket_location('pelvis').z)
        check('Return retains crouch and weapon',pawn.is_crouched and prop('LabTool')==2 and prop('LabDiscReady')
              and max(map(abs,delta(view,pc.get_control_rotation())))<.1 and abs(lens.field_of_view-95)<.2)
    finally:
        down('LeftMouseButton',False)
    yield from face(mesh().get_socket_location('pelvis'))
    yield from tap('F')
    check('No execution on downed guard',free() and falling() and 'Execute' not in prop('PromptText'))
    yield from shot('down')
    # Occupying the post defers respawn. Leaving it restarts only the NPC.
    old=sentry()
    attempt=prop('AttemptId')
    yield from position(post.x,post.y)
    yield from play_time(3.5)
    check('Blocked post waits safely',falling() and old==sentry())
    yield from position(post.x-180,post.y)
    check('One new guard after clearing post',not falling() and sentry()!=old and
          (sentry().get_actor_location()-post).length()<1 and prop('AttemptId')==attempt
          and prop('LabTool')==2 and pawn.is_crouched)
    yield from face(center)
    yield from shot('respawn')
    yield from reset()
    disc = prop('LabDisc')
    for recover in (True,False):
        yield from position(post.x-330,post.y)
        yield from tap('Two',.37)
        yield from face(center)
        yield from tap('LeftMouseButton',1.7)
        check('Blade stays on falling guard',falling() and not prop('LabDiscReady') and
              disc.get_attach_parent_actor()==sentry())
        if recover:
            blade=disc.get_actor_location()
            yield from position(blade.x-115,blade.y)
            yield from face(disc)
            yield from tap('E',.34)
            check('Recover blade from fallen guard',prop('LabDiscReady') and not disc.get_attach_parent_actor())
        else:
            old=sentry()
            yield from play_time(2.5)
            check('No early respawn',falling() and sentry()==old)
            yield from play_time(1.45)
            blade=disc.get_actor_location()
            check('Blade remains on mat at respawn',sentry()!=old and not falling() and
                  not disc.get_attach_parent_actor() and not prop('LabDiscReady') and
                  abs(blade.z-post.z)<10 and (blade-post).length()>100,[blade.x,blade.y,blade.z])
            yield from position(blade.x,blade.y+120 if blade.y>=post.y else blade.y-120)
            yield from face(disc)
            yield from shot('returned-blade')
            yield from tap('E',.34)
            check('Blade can be retrieved after respawn',prop('LabDiscReady'))
        yield from reset()
    check('Blade reset detaches it',prop('LabDiscReady') and not disc.get_attach_parent_actor())

    yield from position(2070,0)
    yield from face(prop('LabReceiver'))
    yield from tap('E')
    yield from face(prop('TutorialCameraTarget'))
    yield from link_camera()
    yield from mouse_aim(prop('TutorialCamera'),prop('LabRelay').get_actor_location())
    yield from tap('E')
    yield from tap('Q',1)
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',.45)
    yield from position(4010,-332)
    yield from face(prop('LabCells')[0])
    yield from tap('E')
    yield from stage.until(lambda:prop('Ammo')==3,2)
    yield from position(post.x-270,post.y)
    yield from face(center)
    down('RightMouseButton',True)
    try:
        yield from play_time(.29)
        yield from tap('LeftMouseButton',.35)
        check('HUSH hits the standing guard',falling() and prop('Ammo')==2)
    finally:
        down('RightMouseButton',False)
    old=sentry()
    attempt=prop('AttemptId')
    yield from play_time(5.2)
    check('HUSH kill resets only guard',not falling() and sentry()!=old and prop('Ammo')==2
          and prop('LabTool')==3 and prop('AttemptId')==attempt and prop('SecurityDisabled'))
    yield from face(center)
    down('RightMouseButton',True)
    try:
        yield from play_time(.35)
        yield from tap('LeftMouseButton',.37)
        check('Respawned guard can be shot again',falling() and prop('Ammo')==1)
    finally:
        down('RightMouseButton',False)
    yield from reset()
    current=sentry()
    yield from play_time(5.25)
    check('Retry cancels old timer',sentry()==current and not falling())
    prop('LabDrones')[0].destroy_actor()
    yield from reset()


if __name__=='__main__':
    stage.run=run
    stage.start()
