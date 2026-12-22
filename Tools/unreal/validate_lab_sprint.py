"""Forward sprint and normal walking for every other Shift direction."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage,check,prop,down,tap,play_time,position)

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabSprintPIE'
stage.report['input']='Engine WASD and both Shift keys, controlled positions, fists and C slide'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    move=pawn.character_movement
    lens=pawn.get_component_by_class(u.CameraComponent)
    mode=lambda:prop('LabStance')
    pos=pawn.get_actor_location
    speed=lambda:pawn.get_velocity().length()
    def stats():
        return [mode(),round(speed()),move.max_walk_speed,move.ground_friction,
                move.max_acceleration,move.braking_deceleration_walking,round(lens.field_of_view,2)]
    def keys(names,held):
        for name in names:
            down(name,held)
    def mark(yaw=0,y=0):
        yield from position(540,y)
        pc.set_control_rotation(u.Rotator(yaw=yaw))
        yield from play_time(.15)

    yield from play_time(.25)
    check('Test map starts in 3C on solid ground',prop('MotionLab') and prop('Initialized')
          and not move.is_falling() and 85<pos().z<110,stats())
    yield from tap('BackSpace',.42)
    normal=stats()[2:6]
    blades=[c for c in pawn.get_components_by_class(u.StaticMeshComponent)
            if c.static_mesh and c.static_mesh.get_name()=='SM_LabBayonet']
    check('No bayonet in hand or shadow',not blades and prop('LabTool')==1)

    for i,buttons in enumerate(('A','S','D','SA','SD','WA','WD','W')):
        yield from mark(y=820 if buttons=='W' else 0)
        shift='RightShift' if i%2 else 'LeftShift'
        down(shift,True)
        keys(buttons,True)
        try:
            for interval in (.1,.14,.19):
                yield from play_time(interval)
                check(buttons+' preserves friction and gear',mode()!='DODGE' and prop('LabTool')==1
                      and stats()[3:6]==normal[1:] and speed()<(750 if buttons=='W' else 425),stats())
            check('Speed '+buttons,(mode()=='SPRINT' and speed()>720) if buttons=='W'
                  else (mode()=='WALK' and abs(speed()-420)<6),stats())
        finally:
            down(shift,False)
            keys(buttons,False)

    yield from mark(y=820)
    keys(['W','LeftShift'],True)
    try:
        yield from play_time(.44)
        check('Left shift held forward',mode()=='SPRINT' and speed()>720,stats())
        down('LeftShift',False)
        yield from play_time(.38)
        check('Release returns to walk',mode()=='WALK' and abs(speed()-420)<6,stats())
    finally:
        keys(['W','LeftShift'],False)
    yield from mark(y=420)
    keys(['W','LeftShift'],True)
    try:
        yield from play_time(.45)
        yield from tap('LeftControl',.04)
        check('Ctrl dodges forward from sprint',mode()=='DODGE' and not pawn.is_crouched,stats())
        yield from play_time(.38)
        check('Held W and Shift resume sprint',mode()=='SPRINT' and speed()>650,stats())
    finally:
        keys(['W','LeftShift'],False)

    yield from mark(y=420)
    keys(['W','LeftShift'],True)
    try:
        yield from play_time(.45)
        yield from tap('C',.045)
        check('C slides during sprint',mode()=='SLIDE' and pawn.is_crouched,stats())
    finally:
        keys(['W','LeftShift'],False)
    yield from play_time(.7)
    check('Slide ends crouched',mode()=='SNEAK' and pawn.is_crouched,stats())
    yield from tap('C',.42)
    check('C stands after slide',not pawn.is_crouched,stats())

    yield from mark()
    for key in ('LeftShift','RightShift'):
        yield from tap(key,.12)
        check('No impulse at rest '+key,mode()=='STAND' and speed()<1 and prop('LabTool')==1,stats())


if __name__=='__main__':
    stage.run=run
    stage.start()
