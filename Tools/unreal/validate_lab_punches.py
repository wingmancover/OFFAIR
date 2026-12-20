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
        if kind=='plain':
            yield from play_time(.445)
        down('F',True)
        yield from play_time(.19 if kind=='plain' else .64)
        down('F',False)
        if kind=='red':
            check('Red guard chips and stuns',hp()==92 and mode()=='STUNNED'
                  and pc.is_move_input_ignored() and rate()==1,info())
            yield from shot('guard-broken')
            down('A',True)
            down('LeftShift',True)
            yield from tap('LeftMouseButton',.015)
            check('Stun blocks movement and attack',mode()=='STUNNED' and hp()==92,info())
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
    check('Blue counter without execution',mode()=='COUNTER CUT' and rate()==1,info())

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

    # Shift never converts a red hit into an escape, counter or speed burst.
    for key in ('A','D','S'):
        yield from approach('red')
        yield from play_time(.465)
        down(key,True)
        down('LeftShift',True)
        yield from play_time(.07)
        check('No burst on '+key,pawn.get_velocity().length()<=425 and mode()!='DASH',info())
        down('LeftShift',False)
        down(key,False)
        yield from play_time(.17)
        check('Shift cannot parry '+key,hp()==70 and rate()==1 and mode()!='PERFECT',info())

    # The blue input cannot deflect red. Neither can an early release.
    yield from approach('red')
    yield from play_time(.46)
    down('F',True)
    yield from play_time(.17)
    down('F',False)
    check('Late press fails against heavy',hp()==92 and rate()==1 and mode()=='STUNNED',info())
    yield from approach('red')
    down('F',True)
    yield from play_time(.31)
    down('F',False)
    yield from play_time(.34)
    check('Early release takes full damage',hp()==70 and rate()==1,info())
    yield from approach('red',True)
    down('F',True)
    down('RightMouseButton',True)
    yield from stage.until(lambda:'Release now' in prompt(),.72)
    down('F',False)
    yield from play_time(.22)
    down('RightMouseButton',False)
    check('Both guard keys must release',hp()==92 and mode()=='STUNNED' and rate()==1,info())

    def release(key):
        down(key,True)
        try:
            yield from stage.until(lambda:'Release now' in prompt(),.72)
        finally:
            down(key,False)
        yield from play_time(.21)

    for interrupt in ('turn','reset','death'):
        yield from approach('red')
        yield from release('F')
        check('Parry before '+interrupt,mode()=='PERFECT' and rate()==.5 and hp()==100,info())
        if interrupt=='turn':
            pc.set_control_rotation(u.Rotator(yaw=0))
        elif interrupt=='death':
            stage.call('RequestRegionDeath',prop('AttemptId'))
        else:
            yield from tap('BackSpace')
        yield from play_time(.42)
        check('Parry clears on '+interrupt,rate()==1 and mode() not in ('PERFECT','RIPOSTE')
              and not pc.is_move_input_ignored(),info())

    yield from approach('plain')
    attempt=prop('AttemptId')
    stage.call('ApplyRegionDamage',80.,attempt)
    yield from play_time(.8)
    check('Lethal punch resets attempt once',prop('AttemptId')==attempt+1 and hp()==100
          and rate()==1 and not lights() and not pc.is_move_input_ignored(),info())

    for fists,key in [(False,'F'),(True,'F'),(True,'RightMouseButton')]:
        side=yield from approach('red',fists)
        yield from release(key)
        check('Red perfect '+key,mode()=='PERFECT' and hp()==100 and rate()==.5
              and not lights() and not pc.is_move_input_ignored(),info())
        if not fists:
            yield from shot('red-parried')
        yield from tap('LeftMouseButton',.15)
        check('Red counter '+key,mode()==(side[0]+' UPPER' if fists else 'COUNTER CUT')
              and rate()==1 and hp()==100,info())
        if fists:
            yield from play_time(.48)
            check('Uppercut lands after parry',mode().endswith('UPPER') and pawn.character_movement.is_falling(),info())
    yield from approach('red')
    down('F',True)
    yield from play_time(.64)
    down('F',False)
    check('Reset starts in stun',mode()=='STUNNED',info())
    yield from tap('BackSpace',.22)
    check('Reset clears guard stun',hp()==100 and rate()==1 and not lights() and not pc.is_move_input_ignored(),info())
    weights('default')


if __name__=='__main__':
    stage.run=run
    stage.start()
