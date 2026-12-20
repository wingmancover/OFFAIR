"""Side and back dodges, direct forward sprint and single-arm poses. Real UE key edges with controlled starting marks."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage,check,prop,down,tap,play_time,position,action_frame,
                                 first_person_arms,throw_for_fists)

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabDashPIE'
stage.report['input']='Engine WASD and both Shift keys, controlled positions, actual blade throw'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    move=pawn.character_movement
    lens=pawn.get_component_by_class(u.CameraComponent)
    arms=first_person_arms(pawn)
    mode=lambda:prop('LabStance')
    pos=pawn.get_actor_location
    speed=lambda:pawn.get_velocity().length()
    def stats():
        return [mode(),round(speed()),move.max_walk_speed,move.ground_friction,
                move.max_acceleration,move.braking_deceleration_walking,round(lens.field_of_view,2)]
    def curl(side):
        def joint(bone):
            return arms.get_bone_location_by_name(bone+'_'+side,u.BoneSpaces.WORLD_SPACE)
        axis=joint('middle_01')-joint('hand')
        return [round((joint(d+'_03')-joint(d+'_01')).dot(axis)/axis.length(),2)
                for d in ('index','middle','ring','pinky')]
    def keys(names,held):
        for name in names:
            down(name,held)
    def wrist(side):
        return arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
    def mark(yaw=0,y=0):
        yield from position(540,y)
        pc.set_control_rotation(u.Rotator(yaw=yaw))
        yield from play_time(.72)  # Clear the previous one-second launch interval.

    yield from play_time(.25)
    check('Test map starts in 3C on solid ground',prop('MotionLab') and prop('Initialized')
          and not move.is_falling() and 85<pos().z<110,stats())
    yield from tap('BackSpace',.42)
    normal=stats()[2:6]
    grip=curl('r')
    blades=[c for c in pawn.get_components_by_class(u.StaticMeshComponent)
            if c.static_mesh and c.static_mesh.get_name()=='SM_LabBayonet']
    def blade_state():
        return [c.is_visible() for c in blades]
    check('Bayonet visible in hand and world',blade_state()==[True,True],blade_state())
    # W never arms a dodge, even when the first input after Shift is a walk.
    yield from mark(y=820)
    keys(['W','LeftShift'],True)
    try:
        for interval in (.09,.09,.23):
            yield from play_time(interval)
            check('Forward holds the blade and normal friction',mode()!='DASH' and speed()<750
                  and stats()[3:6]==normal[1:] and all(blade_state()),stats())
        check('Direct run at full speed',mode()=='SPRINT' and speed()>720,stats())
        down('W',False)
        down('A',True)
        yield from play_time(.13)
        check('Turning during a hold never dodges',mode()!='DASH' and all(blade_state()),stats())
        down('LeftShift',False)
        yield from play_time(.11)
        down('LeftShift',True)
        yield from play_time(.11)
        check('Forward run did not spend cooldown',mode()=='DASH' and speed()>800,stats())
    finally:
        keys(['W','A','LeftShift'],False)

    yield from mark()
    down('W',True)
    yield from tap('LeftShift',.06)
    check('Quick forward tap never bursts',mode()!='DASH' and all(blade_state()) and speed()<750,stats())
    down('W',False)
    # Test the physical W key, including opposite keys that sum to zero.
    for i,buttons in enumerate(('WA','WD','WS','WSA','WSD','WAD','WSAD')):
        yield from mark()
        shift='LeftShift' if i%2==0 else 'RightShift'
        if i%2:
            down(shift,True)
            yield from play_time(.10)
        keys(buttons,True)
        if not i%2:
            down(shift,True)
        try:
            yield from play_time(.13)
            check(buttons+' blocks dodge',mode()!='DASH' and all(blade_state())
                  and stats()[3:6]==normal[1:],stats())
            if buttons in ('WA','WD'):
                yield from play_time(.21)
                check(buttons+' stays at walk speed',mode()=='WALK' and abs(speed()-420)<6,stats())
            down('W',False)
            yield from play_time(.13)
            check(buttons+' release W cannot launch',mode()!='DASH' and all(blade_state()),stats())
            down(shift,False)
            keys(buttons,False)
            yield from play_time(.11)
            down('D',True)
            down(shift,True)
            yield from play_time(.11)
            check(buttons+' leaves fresh dodge available',mode()=='DASH' and speed()>800,stats())
        finally:
            keys(buttons,False)
            keys(['D',shift],False)

    lengths=[]
    for i,(buttons,angle) in enumerate([('D',90),('SD',135),('S',180),('SA',225),('A',270)]):
        yaw=0 if i<2 else 65
        yield from mark(yaw)
        origin=pos()
        rest=lens.get_world_location()-origin
        aim=u.Rotator(yaw=yaw+angle).get_forward_vector()
        shift='LeftShift' if i%2==0 else 'RightShift'
        keys(buttons,True)
        down(shift,True)
        try:
            yield from play_time(.075)
            check(buttons+' burst on press',mode()=='DASH' and speed()>600,stats())
            down(shift,False)
            keys(buttons,False)
            yield from play_time(.03)
            lag=(lens.get_world_location()-pos()-rest).dot(aim)
            check(buttons+' camera trails movement',lag<-7 and abs(pc.get_control_rotation().yaw-yaw)<.1,round(lag,2))
            yield from play_time(.026)
            check(buttons+' tap completes after release',mode()=='DASH' and speed()>790,stats())
            visible=curl('l')+curl('r') if buttons=='S' else curl('l' if 'A' in buttons else 'r')
            check(buttons+' active hand open with blade stowed',min(visible)>1
                  and not any(blade_state()) and prop('LabDiscReady') and prop('LabTool')==2,
                  [curl('l'),curl('r'),blade_state()])
            yield from stage.until(lambda:mode()!='DASH',.36)
            delta=pos()-origin
            length=delta.dot(aim)
            lengths.append(round(length,2))
            check(buttons+' camera-relative displacement',155<length<260 and (delta-aim*length).length()<12
                  and abs(pc.get_control_rotation().yaw-yaw)<.1,[str(delta),length,stats()])
            check(buttons+' follow-through outlasts travel',not any(blade_state()),blade_state())
            yield from play_time(.2)
            check(buttons+' same blade and grip restored',all(blade_state()) and prop('LabDiscReady')
                  and prop('LabTool')==2 and max(abs(a-b) for a,b in zip(curl('r'),grip))<.28,
                  [curl('r'),grip,blade_state()])
            gap=(lens.get_world_location()-pos()-rest).dot(aim)
            check(buttons+' camera recentered',abs(gap)<3,round(gap,2))
            check(buttons+' no held sprint or movement override',stats()[2:6]==normal and speed()<5,stats())
        finally:
            down(shift,False)
            keys(buttons,False)
    check('Diagonal travel normalized',max(lengths)-min(lengths)<10,lengths)

    yield from mark()
    down('LeftShift',True)
    try:
        yield from play_time(.28)
        check('No drift while waiting for input',speed()<1 and mode()=='STAND',stats())
        down('D',True)
        yield from play_time(.145)
        check('First direction consumes armed Shift',mode()=='DASH' and pawn.get_velocity().y>800,stats())
        yield from action_frame('blade-right')
        yield from play_time(.44)
        check('Held side input walks',mode()=='WALK' and abs(pawn.get_velocity().y-420)<6,stats())
        down('RightShift',True)
        down('LeftShift',False)
        yield from play_time(.12)
        check('Second Shift does not repeat dash',mode()=='WALK' and speed()<=425,stats())
        down('D',False)
        yield from play_time(.35)
        down('S',True)
        yield from play_time(.14)
        check('Restarting movement while held does not dash',mode()!='DASH' and speed()<425,stats())
        yield from play_time(.32)
        check('Backwards walks',mode()=='WALK' and abs(pawn.get_velocity().x+420)<6,stats())
        down('RightShift',False)
        yield from play_time(.3)
        check('Sprint release keeps walk',mode()=='WALK' and abs(speed()-420)<6,stats())
    finally:
        keys(['D','S','LeftShift','RightShift'],False)

    # Back and back-diagonal holds produce one dodge, then walk.
    for buttons in ['SA','SD','S']:
        yield from mark()
        keys(buttons,True)
        down('LeftShift',True)
        try:
            yield from play_time(.145)
            check(buttons+' held starts with a dodge',mode()=='DASH',stats())
            yield from action_frame('blade-'+buttons)
            yield from play_time(.4)
            check(buttons+' no side or back sprint',mode()=='WALK' and abs(speed()-420)<6,stats())
        finally:
            keys(buttons,False)
            down('LeftShift',False)

    yield from mark()
    down('D',True)
    yield from tap('LeftShift',.26)
    check('Initial dash finishes',mode()=='WALK',stats())
    yield from tap('RightShift',.025)
    check('Cooldown blocks a second shift',mode()=='WALK' and speed()<425,stats())
    down('LeftShift',True)
    yield from play_time(.14)
    check('Cooldown blocks repeated taps',mode()=='WALK' and speed()<425,stats())
    yield from play_time(.53)
    check('No buffered dodge on expiry',mode()=='WALK' and speed()<425,stats())
    down('LeftShift',False)
    yield from play_time(.11)
    yield from tap('RightShift',.025)
    check('Fresh press after cooldown dodges',mode()=='DASH' and speed()>800,stats())
    down('D',False)
    yield from play_time(.31)

    # Leave space to the right of the vault for the second forward run.
    yield from mark(y=820)
    keys(['A','LeftShift'],True)
    yield from play_time(.34)
    keys(['A','LeftShift'],False)
    yield from play_time(.1)
    keys(['W','LeftShift'],True)
    try:
        yield from play_time(.11)
        check('Forward press during cooldown skips burst',mode()!='DASH' and speed()<750,stats())
        yield from play_time(.34)
        check('Cooldown still permits forward run',mode()=='SPRINT' and speed()>710,stats())
        down('D',True)
        yield from play_time(.35)
        check('Adding a side key stops sprint',mode()=='WALK' and abs(speed()-420)<6,stats())
        down('D',False)
        yield from play_time(.42)
        check('Forward again resumes sprint without dash',mode()=='SPRINT' and 710<speed()<750,stats())
    finally:
        keys(['W','D','LeftShift'],False)

    yield from mark()
    down('W',True)
    yield from play_time(.22)
    down('W',False)
    down('A',True)
    yield from tap('LeftShift',.02)
    check('New input beats forward momentum',pawn.get_velocity().y<-780 and abs(pawn.get_velocity().x)<20,stats())
    pc.set_control_rotation(u.Rotator(yaw=90))
    yield from play_time(.06)
    check('Turning does not steer a committed dodge',pawn.get_velocity().y<-720 and abs(pawn.get_velocity().x)<20,stats())
    down('A',False)
    yield from play_time(.4)

    yield from mark()
    keys(['A','LeftShift'],True)
    try:
        yield from play_time(.145)
        yield from action_frame('blade-left')
        yield from play_time(.33)
        yield from tap('LeftControl',.07)
        velocity=pawn.get_velocity()
        check('Lateral step cannot slide',not prop('LabSliding') and pawn.is_crouched and velocity.y<0,stats())
    finally:
        keys(['A','LeftShift'],False)
    yield from tap('BackSpace',.35)
    yield from position(845,0)
    pc.set_control_rotation(u.Rotator(yaw=-90))
    yield from play_time(.12)
    down('D',True)
    yield from tap('LeftShift',.35)
    down('D',False)
    check('Vault blocks the capsule',840<pos().x<980 and mode()!='DASH' and stats()[2:6]==normal,str(pos()))

    yield from mark()
    yield from tap('LeftControl',.22)
    keys(['W','LeftShift'],True)
    yield from play_time(.17)
    check('Crouch stays quiet',mode()=='SNEAK' and 230<speed()<270,stats())
    keys(['W','LeftShift'],False)
    yield from tap('LeftControl',.3)
    yield from mark()
    down('SpaceBar',True)
    yield from play_time(.13)
    keys(['D','LeftShift'],True)
    yield from play_time(.12)
    check('No aerial dash',move.is_falling() and mode()!='DASH' and stats()[2:6]==normal,stats())
    keys(['SpaceBar','D','LeftShift'],False)
    yield from play_time(.85)

    yield from mark()
    keys(['A','LeftShift'],True)
    try:
        yield from play_time(.14)
        check('Hidden before guard',mode()=='DASH' and not any(blade_state()),blade_state())
        down('F',True)
        yield from play_time(.07)
        check('Guard takes the blade back during travel',mode()=='DASH' and all(blade_state()),stats())
        yield from play_time(.16)
        check('Guard keeps priority on landing',mode()=='GUARD' and all(blade_state()),stats())
    finally:
        keys(['A','LeftShift','F'],False)
    yield from mark(y=420)
    yield from throw_for_fists()
    keys(['W','LeftShift'],True)
    try:
        yield from play_time(.16)
        check('Unarmed forward does not dodge',mode()!='DASH' and speed()<750,stats())
        yield from play_time(.38)
        check('Sprint fists without dash',mode()=='SPRINT' and max(curl('l')+curl('r'))<-1,
              [stats(),curl('l'),curl('r')])
    finally:
        keys(['W','LeftShift'],False)
    yield from play_time(.35)
    for buttons,name in [('S','back'),('A','left'),('D','right'),('SA','back-left'),('SD','back-right')]:
        yield from mark()
        keys(buttons,True)
        down('RightShift',True)
        try:
            yield from play_time(.18)
            left,right=wrist('l'),wrist('r')
            check('Still dodging '+name,mode()=='DASH',stats())
            if buttons=='S':
                check('Left forearm crosses above right',left.y>7 and right.y<-7 and left.z>right.z+5
                      and min(curl('l')+curl('r'))>1,[str(left),str(right)])
            else:
                active,rest,direction=('l','r',1) if 'A' in buttons else ('r','l',-1)
                check('Only same-side hand sweeps '+name,wrist(active).y*direction>5
                      and wrist(active).z>-10 and min(curl(active))>1,str(wrist(active)))
                check('Opposite hand stays low '+name,wrist(rest).z<-25 and wrist(rest).x<20,str(wrist(rest)))
            yield from action_frame('unarmed-'+name)
        finally:
            keys(buttons,False)
            down('RightShift',False)

    for event in ('BackSpace','death','O'):
        yield from mark()
        keys(['A','LeftShift'],True)
        yield from play_time(.09)
        check(event+' starts mid-dash',mode()=='DASH',stats())
        down('A',False)
        if event=='death':
            stage.call('RequestRegionDeath',prop('AttemptId'))
            yield from play_time(.13)
        else:
            yield from tap(event,.04)
        check(event+' restores movement',mode()!='DASH' and stats()[2:6]==normal,stats())
        if event=='O':
            yield from tap('O',.14)
        down('W',True)
        yield from play_time(.11)
        check(event+' no latent dash',mode()!='DASH' and speed()<750,stats())
        check(event+' releases temporary stow',prop('LabDiscReady') and all(blade_state()),blade_state())
        keys(['W','LeftShift'],False)
        yield from play_time(.12)
        keys(['D','RightShift'],True)
        yield from play_time(.1)
        if event=='O':
            check('Settings do not refresh cooldown',mode()!='DASH' and speed()<425,stats())
        else:
            check(event+' clears cooldown for a new press',mode()=='DASH' and speed()>800,stats())
        keys(['D','RightShift'],False)
        yield from play_time(.3)


if __name__=='__main__':
    stage.run=run
    stage.start()
