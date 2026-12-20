"""Rendered Motion Lab PIE with controlled attacks, positions and interruption fixtures."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,action_frame,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabPunchPIE'
stage.report['input']='UE key edges, per-round attack weights and controlled starting positions'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    stage.d.set_editor_property('LabAttackDrill',1)
    pawn,pc=stage.p,stage.pc
    hp=lambda:prop('Health')
    mode=lambda:prop('LabStance')
    prompt=lambda:prop('PromptText')
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    def info():
        return [mode(),prompt(),hp(),round(rate(),2),pc.is_move_input_ignored()]
    def lights():
        return [c for c in sentry().get_components_by_class(u.PointLightComponent)
                if str(c.get_attach_socket_name()) in ('hand_l','hand_r','foot_r')
                and c.get_editor_property('intensity')>.01]
    yield from tap('BackSpace',.18)
    base=sentry().get_actor_location()
    def weights(kind):
        stage.d.set_editor_property('LabAttackWeights',u.Vector(int(kind=='plain'),int(kind=='blue'),int(kind=='red')))
    def approach(kind,fists=False):
        weights(kind)
        yield from tap('BackSpace',.25)
        check('Reset '+kind,hp()==100 and not lights() and rate()==1 and not pc.is_move_input_ignored(),info())
        if fists:
            yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:' punch' in prompt(),1)
        return prompt().split()[0]

    for kind in ('plain','blue','red'):
        yield from approach(kind)
        yield from play_time(.24)
        active=lights()
        if kind=='plain':
            check('Plain punch has no light or parry',not active and 'Parry' not in prompt(),info())
        else:
            light,=active
            color=light.get_editor_property('light_color')
            check(kind+' warning on attacking hand',kind.upper() in prompt()
                  and str(light.get_attach_socket_name())==('hand_r' if prompt().startswith('Right') else 'hand_l')
                  and (color.b>color.r if kind=='blue' else color.r>color.b),[str(color),prompt()])
        yield from action_frame('windup-'+kind)
        yield from play_time(.36)
        check(kind+' direct damage once',hp()==(70 if kind=='red' else 80)
              and not lights() and rate()==1,info())

    for kind in ('plain','blue','red'):
        yield from approach(kind)
        if kind!='blue':
            yield from play_time(.445)
        down('F',True)
        yield from play_time(.19 if kind!='blue' else .64)
        down('F',False)
        if kind=='red':
            check('Red guard chips and stuns',hp()==92 and mode()=='STUNNED'
                  and pc.is_move_input_ignored() and rate()==1,info())
            yield from shot('guard-broken')
            down('A',True)
            down('LeftShift',True)
            yield from tap('LeftMouseButton',.015)
            check('Stun blocks dodge and attack',mode()=='STUNNED' and hp()==92,info())
            down('A',False)
            down('LeftShift',False)
            yield from play_time(.30)
            check('Stun releases move lock',mode()!='STUNNED' and not pc.is_move_input_ignored(),info())
        else:
            check(kind+' guard prevents damage without counter',mode()=='BLOCK' and hp()==100 and rate()==1,info())

    yield from approach('blue')
    yield from play_time(.445)
    yield from tap('F',.11)
    check('Blue timed parry',mode()=='PERFECT' and hp()==100 and rate()==.5 and not lights(),info())
    yield from tap('LeftMouseButton',.04)
    check('Blue riposte',mode()=='RIPOSTE' and rate()==1,info())

    side=yield from approach('blue',True)
    yield from play_time(.445)
    yield from tap('RightMouseButton',.11)
    check('Fists timed right click against blue',mode()=='PERFECT' and hp()==100 and rate()==.5,info())
    yield from tap('LeftMouseButton',.04)
    check('Blue counter uppercut',mode()==side[0]+' UPPER' and rate()==1,info())

    yield from approach('blue')
    weights('red')
    down('F',True)
    yield from play_time(.64)
    check('Attack colour locked until hit',hp()==100 and mode()=='BLOCK',info())
    yield from stage.until(lambda:'RED' in prompt(),1)
    down('F',False)
    check('Follow-up rolls its own colour',len(lights())==1,info())

    yield from approach('red')
    yield from play_time(.16)
    down('A',True)
    yield from tap('LeftShift',.065)
    down('A',False)
    yield from play_time(.40)
    check('Early escape avoids red without counter',hp()==100 and rate()==1 and mode()!='PERFECT',info())

    yield from approach('red')
    yield from play_time(.44)
    down('A',True)
    yield from tap('LeftShift',.06)
    down('A',False)
    yield from play_time(.14)
    check('Close dodge begins focus',hp()==100 and rate()==.5 and mode()=='PERFECT',info())
    pc.set_control_rotation(u.Rotator(yaw=0))
    yield from play_time(.15)
    check('Turning away cancels dodge counter',rate()==1 and mode()!='PERFECT',info())

    yield from approach('red')
    yield from play_time(.44)
    for key in ('W','S','A','LeftShift'):
        down(key,True)
    yield from play_time(.075)
    check('Even cancelled W input vetoes a red dodge',mode()!='DASH',info())
    for key in ('W','S','A','LeftShift'):
        down(key,False)
    yield from play_time(.16)
    check('No counter for a rejected dash',hp()==70 and rate()==1 and mode()!='PERFECT',info())

    for interrupt in ('cover','timeout','loss'):
        yield from approach('red')
        yield from play_time(.44)
        down('S',True)
        yield from tap('LeftShift',.07)
        down('S',False)
        yield from play_time(.26)
        check('Dodge before '+interrupt,mode()=='PERFECT' and rate()==.5,info())
        if interrupt=='cover':
            shutter=prop('TutorialGate')
            saved=shutter.get_actor_transform()
            try:
                shutter.set_actor_location(base+u.Vector(135,0,195),False,True)
                yield from tap('LeftMouseButton',.2)
                check('Dodge counter stops at cover',pawn.get_actor_location().x-base.x>190,info())
            finally:
                shutter.set_actor_transform(saved,False,True)
        elif interrupt=='loss':
            sentry().destroy_actor()
            yield from play_time(.16)
        else:
            yield from play_time(1.65)
        check('Dodge counter clears on '+interrupt,rate()==1 and mode() not in ('PERFECT','RIPOSTE')
              and hp()==100 and not pc.is_move_input_ignored(),info())

    yield from approach('plain')
    attempt=prop('AttemptId')
    stage.call('ApplyRegionDamage',80.,attempt)
    yield from play_time(.8)
    check('Lethal punch resets attempt once',prop('AttemptId')==attempt+1 and hp()==100
          and rate()==1 and not lights() and not pc.is_move_input_ignored(),info())

    for kind,key,fists in [('plain','A',False),('blue','D',False),('red','S',False),
                           ('red','A',True),('red','D',False),('red','D',True),
                           ('red','S',True),('red','A',False)]:
        side=yield from approach(kind,fists)
        yield from play_time(.44)
        down(key,True)
        down('LeftShift',True)
        yield from play_time(.076)
        check(kind+' actual dodge '+key,mode()=='DASH',info())
        down(key,False)
        down('LeftShift',False)
        yield from play_time(.135)
        if kind!='red':
            check(kind+' dodge has no counter',hp()==100 and rate()==1 and mode()!='PERFECT',info())
            continue
        check('Red dodge offers counter '+key,hp()==100 and rate()==.5 and mode()=='PERFECT'
              and not lights() and '[LMB]' in prompt(),info())
        yield from play_time(.20)
        if key=='S':
            yield from shot('dodge-counter')
        yield from tap('LeftMouseButton',.15)
        check('Red counter reaches target '+key,mode()==(side[0]+' UPPER' if fists else 'RIPOSTE')
              and rate()==1 and hp()==100,info())
        if fists:
            yield from play_time(.48)
            check('Uppercut lands after dodge',mode().endswith('UPPER') and pawn.character_movement.is_falling(),info())
    yield from approach('red')
    yield from play_time(.44)
    down('F',True)
    yield from play_time(.20)
    down('F',False)
    check('Reset starts in stun',mode()=='STUNNED',info())
    yield from tap('BackSpace',.22)
    check('Reset clears guard stun',hp()==100 and rate()==1 and not lights() and not pc.is_move_input_ignored(),info())
    weights('default')


if __name__=='__main__':
    stage.run=run
    stage.start()
