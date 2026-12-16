"""Rendered Motion Lab PIE. Inject UE keys and reset test positions between stations."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as stage
from validate_remote_look import aim as mouse_aim

stage.OUT = Path(__file__).resolve().parents[2] / 'Saved/LabPIE'
stage.report['input'] = 'Engine keys and Mouse2D, controlled body positions and death fixture'
check, prop, down = stage.check, stage.prop, stage.input_down


def tap(name, delay=.18):
    down(name,True)
    try:
        yield .08
    finally:
        down(name,False)
    yield delay


def position(x,y,z=100):
    stage.pos(x,y,z)
    stage.pc.set_control_rotation(u.Rotator())
    yield .35


def face(actor):
    stage.look(actor)
    yield .24


def shot(name):
    if 'nullrhi' in u.SystemLibrary.get_command_line().lower():
        return
    path = stage.OUT/(name+'.png')
    previous = path.stat().st_mtime_ns if path.exists() else 0
    u.SystemLibrary.execute_console_command(stage.w, f'HighResShot 960x540 filename="{path.as_posix()}"')
    yield from stage.until(lambda: path.exists() and path.stat().st_mtime_ns > previous,8)
    stage.report['captures'].append(str(path))


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc = stage.p,stage.pc
    movement = pawn.character_movement
    lens = pawn.get_component_by_class(u.CameraComponent)
    def height():
        return lens.get_world_location().z
    def state():
        point = pawn.get_actor_location()
        return [prop('LabStance'),prop('PromptText'),round(point.x),round(point.y),round(point.z),
                round(height()),movement.max_walk_speed,round(lens.field_of_view,2)]
    def hidden(actor):
        return actor.get_editor_property('hidden')
    check('Lab starts',prop('Initialized') and prop('MotionLab'),[prop('FailureText'),state()])
    check('Isolated pawn',pawn.get_class().get_name()=='BP_3C_Pawn_C',pawn.get_class().get_name())
    check('Default profile',movement.max_walk_speed==420 and abs(lens.field_of_view-95)<.1,state())
    yield from shot('entry')
    yield from tap('Tab')
    yield from shot('help')
    yield from tap('Tab')
    yield from tap('LeftShift')
    down('W',True)
    try:
        yield .68
        check('Sprint',pawn.get_velocity().x>640 and lens.field_of_view>99,state())
        yield from tap('LeftControl',.12)
        check('Sliding',prop('LabSliding') and pawn.is_crouched,state())
    finally:
        down('W',False)
    yield .8
    check('Slide finishes crouched',prop('LabStance')=='SNEAK' and 93<height()<119,state())
    yield from tap('LeftControl',.5)
    check('Stand up',not pawn.is_crouched and height()>148,state())
    yield from position(755,-820)
    down('W',True)
    yield .62
    down('W',False)
    check('Standing capsule blocked',pawn.get_actor_location().x<963,state())
    yield from tap('LeftControl',.4)
    down('W',True)
    yield 1.2
    down('W',False)
    yield .2
    check('Sneak enters low pass',1000<pawn.get_actor_location().x<1550 and height()<121,state())
    yield from shot('sneak')
    yield from tap('LeftControl',.32)
    check('Ceiling prevents standing',pawn.is_crouched,state())
    down('W',True)
    yield 3.2
    down('W',False)
    yield .4
    check('Walk through and stand',pawn.get_actor_location().x>1640 and not pawn.is_crouched,state())
    yield from position(905,0)
    check('Vault prompt','Vault' in prop('PromptText'),state())
    yield from tap('SpaceBar',.08)
    yield from tap('BackSpace',.35)
    check('Reset interrupts traversal',not pc.is_move_input_ignored() and not movement.is_falling()
          and pawn.get_actor_location().x<310,state())
    yield from position(905,0)
    yield from tap('SpaceBar',.13)
    check('Vault starts',prop('LabStance')=='VAULT',state())
    yield .78
    check('Vault crosses',pawn.get_actor_location().x>1130 and not pc.is_move_input_ignored(),state())
    yield from position(1415,0)
    check('Climb prompt','Climb' in prop('PromptText'),state())
    yield from tap('SpaceBar',.17)
    check('Climb starts',prop('LabStance')=='CLIMB',state())
    yield 1
    check('Climb lands',pawn.get_actor_location().z>235 and not pc.is_move_input_ignored(),state())
    yield from position(2030,0)
    yield from tap('SpaceBar')
    check('Free jump',movement.is_falling(),state())
    yield .95
    yield from position(1790,-820)
    bot = prop('LabDrones')[0]
    yield from face(bot)
    yield from tap('F')
    check('No standing takedown',not hidden(bot),state())
    yield from tap('LeftControl',.4)
    yield from face(bot)
    yield from tap('F')
    check('Sneak interaction',hidden(bot),state())
    yield from tap('LeftControl',.4)
    yield from position(2070,0)
    receiver = prop('LabReceiver')
    camera = prop('TutorialCamera')
    target = prop('TutorialCameraTarget')
    yield from face(target)
    yield from tap('Q')
    check('Camera requires key',not prop('RemoteActive'))
    yield from face(receiver)
    yield from shot('kit')
    yield from tap('E')
    check('Pair picked up together',prop('LabLinked') and hidden(receiver),state())
    yield from face(target)
    yield from shot('camera')
    yield from tap('Q')
    check('Q opens camera',pc.get_view_target()==camera and prop('RemoteActive') and pc.is_move_input_ignored(),state())
    yield from shot('feed')
    yield from tap('E')
    check('Off-axis relay does not open gate',not prop('SecurityDisabled'),state())
    yield from mouse_aim(camera,prop('LabRelay').get_actor_location())
    check('Mouse acquires relay','Lift gate' in prop('PromptText'),state())
    yield from shot('relay')
    yield from tap('E')
    check('Relay toggled',prop('SecurityDisabled'),state())
    yield from tap('Q')
    yield .94
    check('Q returns and gate clears',pc.get_view_target()==pawn and not pc.is_move_input_ignored()
          and prop('TutorialGate').get_actor_location().z>580,state())
    yield from position(2690,820)
    yield from tap('Two')
    yield .28
    yield from shot('blade')
    bot = prop('LabDrones')[1]
    yield from face(bot)
    yield from tap('LeftMouseButton',.53)
    disc = prop('LabDisc')
    check('Single recoverable item',hidden(bot) and not prop('LabDiscReady') and not hidden(disc),
          [state(),str(disc.get_actor_location())])
    initial = disc.get_actor_location()
    yield from tap('LeftMouseButton',.38)
    check('No duplicate',not prop('LabDiscReady') and (disc.get_actor_location()-initial).length()<1)
    yield from position(2880,820)
    yield from face(disc)
    yield from tap('E')
    check('Physical recovery',prop('LabDiscReady') and hidden(disc),state())
    yield from position(3380,0)
    down('W',True)
    yield 1.19
    down('W',False)
    yield .3
    check('Walk through raised gate',pawn.get_actor_location().x>3700,state())
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E')
    check('Late range starts empty',prop('HasGun') and prop('Ammo')==0 and prop('LabTool')==3,state())
    yield from position(4010,-332)
    cell=prop('LabCells')[0]
    yield from face(cell)
    yield from tap('E')
    yield from tap('E')
    check('Floor pickup once',prop('Ammo')==3 and hidden(cell),state())
    yield from position(4430,-705)
    bot = prop('LabDrones')[2]
    yield from face(bot)
    down('RightMouseButton',True)
    yield .4
    check('Focus',lens.field_of_view<85,state())
    yield from shot('range')
    down('RightMouseButton',False)
    yield .3
    for _ in range(4):
        yield from tap('LeftMouseButton',.3)
    yield 1.3
    check('No refill',prop('Ammo')==0 and hidden(bot),state())
    yield from position(2560,0)
    yield from face(target)
    yield from tap('Q')
    check('Reconnect',prop('RemoteActive'),state())
    previous=prop('AttemptId')
    stage.call('RequestRegionDeath',previous)
    yield .45
    check('Camera death restores control',not prop('RemoteActive') and not pc.is_move_input_ignored()
          and pc.get_view_target()==pawn and prop('AttemptId')==previous+1,state())
    stage.call('RequestRegionDeath',previous)
    yield .15
    check('Old attempt ignored',prop('AttemptId')==previous+1,state())
    check('Death keeps receiver only',prop('LabLinked') and not prop('HasGun') and not hidden(cell)
          and not hidden(bot) and not prop('SecurityDisabled') and prop('LabDiscReady'),state())
    yield from tap('BackSpace',.5)
    check('Full restart',not prop('LabLinked') and not hidden(receiver) and pawn.get_actor_location().x<310,state())
    yield from position(2100,0)
    yield from face(receiver)
    yield from tap('E')
    yield from face(target)
    yield from tap('Q')
    check('Linked before invalidation',prop('RemoteActive'))
    camera.destroy_actor()
    yield .3
    check('Missing camera restores control',not prop('RemoteActive') and pc.get_view_target()==pawn
          and not pc.is_move_input_ignored(),state())


if __name__=='__main__':
    stage.run=run
    stage.start()
