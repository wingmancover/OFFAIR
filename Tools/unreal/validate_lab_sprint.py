"""Forward and diagonal starts, lateral stride retention and two-axis Ctrl travel."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage,check,prop,down,tap,play_time,position,first_person_arms,shot)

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
                move.max_acceleration,move.braking_deceleration_walking,round(lens.field_of_view,2),str(pos())]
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

    # Check actual world travel, independent of the hand or HUD animation.
    for buttons,late in [(b,d) for d in (False,True) for b in ('WA','WD','SA','SD')]:
        label=buttons+('-late' if late else '')
        yield from mark()
        start=pos()
        keys(buttons[:1] if late else buttons,True)
        down('LeftControl',True)
        try:
            if late:
                yield 0
                yield 0
                down(buttons[1],True)
            yield from play_time(.09)
            check('Diagonal start '+label,mode()=='DODGE',stats())
            if not late: yield from shot('dodge-'+label)
        finally:
            down('LeftControl',False)
            keys(buttons,False)
        yield from play_time(.30)
        offset=pos()-start
        f=offset.x*(1 if 'W' in buttons else -1)
        r=offset.y*(1 if 'D' in buttons else -1)
        check('Diagonal direction '+label,f>80 and r>80 and abs(f-r)<6
              and 118<offset.length()<137 and not pc.is_move_input_ignored(),[f,r,offset.length()])

    for i,buttons in enumerate(('A','S','D','SA','SD','WA','WD','W')):
        yield from mark(y=820 if 'W' in buttons else 0)
        shift='RightShift' if i%2 else 'LeftShift'
        down(shift,True)
        keys(buttons,True)
        try:
            for interval in (.1,.14,.19):
                yield from play_time(interval)
                check(buttons+' preserves friction and gear',mode()!='DODGE' and prop('LabTool')==1
                      and stats()[3:6]==normal[1:] and speed()<(750 if 'W' in buttons else 425),stats())
            check('Speed '+buttons,(mode()=='SPRINT' and speed()>720) if 'W' in buttons
                  else (mode()=='WALK' and abs(speed()-420)<6),stats())
        finally:
            down(shift,False)
            keys(buttons,False)

    # Snap the facing without releasing W. Sample the actual deceleration,
    # HUD and speed limit rather than inferring sprint from the final velocity.
    yield from mark(yaw=90,y=-200)
    down('W',True)
    try:
        yield from tap('LeftShift',.42)
        for yaw in (-90,90,-90):
            pc.set_control_rotation(u.Rotator(yaw=yaw))
            samples=[]
            for _ in range(29):
                yield 0
                samples.append([mode(),round(speed()),round(move.max_walk_speed)])
            check('180 turn brakes and resumes '+str(yaw),
                  min(s[1] for s in samples)<420 and samples[-1][1]>710 and
                  all(s[0]=='SPRINT' and s[2]>=739 for s in samples),samples)
        # Simulate sustained loss of ground velocity while movement is held.
        for _ in range(17):
            move.stop_movement_immediately()
            yield 0
        check('Held input survives prolonged slowdown',mode()=='SPRINT' and move.max_walk_speed>730,stats())
        yield from play_time(.38)
        check('No second Shift needed',mode()=='SPRINT' and speed()>710,stats())
    finally:
        down('W',False)
    yield from play_time(.32)
    check('Neutral cancels after input grace',mode()=='STAND' and move.max_walk_speed<425,stats())

    # Run across the open apron. The sprint lane has a hurdle at x=1550.
    yield from mark(yaw=90,y=-920)
    keys(['W','LeftShift'],True)
    try:
        yield from play_time(.44)
        check('Left shift held forward',mode()=='SPRINT' and speed()>720,stats())
        down('LeftShift',False)
        yield from play_time(.38)
        check('Release keeps sprint',mode()=='SPRINT' and speed()>720,stats())
        down('A',True)
        yield from play_time(.38)
        check('WA keeps sprint',mode()=='SPRINT' and speed()>720,stats())
        down('A',False)
        down('D',True)
        yield from play_time(.32)
        check('WD keeps sprint',mode()=='SPRINT' and speed()>720,stats())
        down('W',False)
        yield from play_time(.24)
        check('D keeps an established sprint',mode()=='SPRINT' and speed()>700,stats())
        down('W',True)
        down('D',False)
        for _ in range(19):
            yield 0
            check('Turn retains the run limit',move.max_walk_speed>720,stats())
        check('W resumes directly after D',mode()=='SPRINT' and speed()>700,stats())
    finally:
        keys(['W','A','D','LeftShift'],False)
    yield from mark()
    keys('WA',True)
    try:
        yield from tap('RightShift',.32)
        down('W',False)
        yield from play_time(.26)
        check('A keeps an established sprint',mode()=='SPRINT' and speed()>700,stats())
        down('S',True)
        yield from play_time(.42)
        check('Backing up cancels sprint',mode()=='WALK' and abs(speed()-420)<6,stats())
        down('S',False)
        down('W',True)
        yield from play_time(.41)
        check('Forward again needs a new Shift',mode()=='WALK' and abs(speed()-420)<6,stats())
    finally:
        keys('WAS',False)
    yield from mark(y=420)
    keys(['W','LeftShift'],True)
    try:
        yield from play_time(.45)
        down('LeftShift',False)
        yield from tap('LeftControl',.04)
        check('Ctrl dodges forward from sprint',mode()=='DODGE' and not pawn.is_crouched,stats())
        yield from play_time(.38)
        check('W alone resumes sprint',mode()=='SPRINT' and speed()>650,stats())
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
    # Sample the actual pose at three vertical speeds, independent of jump duration.
    arms=first_person_arms(pawn)
    def wrist(side):
        v=arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        return [round(v.dot(axis),2) for axis in (lens.get_forward_vector(),lens.get_right_vector(),lens.get_up_vector())]
    rest=wrist('l'),wrist('r')
    yield from tap('SpaceBar',.05)
    drive=wrist('l'),wrist('r')
    check('Jump drives the left hand ahead',mode()=='AIR' and move.velocity.z>0 and
          drive[0][0]>drive[1][0]+3 and drive[0][2]>drive[1][2]+4,drive)
    yield from shot('jump-drive')
    yield from stage.until(lambda: move.velocity.z<-260,1.6)
    spread=wrist('l'),wrist('r')
    check('Both hands open on descent',spread[1][2]>drive[1][2]+4 and
          spread[1][1]-spread[0][1]>40,spread)
    yield from shot('jump-catch')
    yield from stage.until(lambda: not move.is_falling(),1.6)
    yield from play_time(.06)
    absorb=wrist('l'),wrist('r')
    check('Landing compresses wrists',all(a[2]<b[2]-5 for a,b in zip(absorb,spread)),absorb)
    yield from shot('jump-land')
    yield from play_time(.32)
    check('Landing releases pose',mode()=='STAND' and all(abs(a-b)<1 for side,base in zip('lr',rest)
          for a,b in zip(wrist(side),base)),[rest,wrist('l'),wrist('r')])
    yield from tap('SpaceBar',.06)
    yield from tap('BackSpace',.34)
    check('Restart in flight clears pose',not move.is_falling() and
          abs(wrist('l')[2]-rest[0][2])<1 and not pc.is_move_input_ignored(),stats())
    yield from mark()
    for key in ('LeftShift','RightShift'):
        yield from tap(key,.12)
        check('No impulse at rest '+key,mode()=='STAND' and speed()<1 and prop('LabTool')==1,stats())


if __name__=='__main__':
    stage.run=run
    stage.start()
