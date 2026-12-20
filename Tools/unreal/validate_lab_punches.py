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
            check('Plain punch has no light or parry prompt',not active and 'Parry' not in prompt(),info())
        else:
            light,=active
            color=light.get_editor_property('light_color')
            check(kind+' warning on attacking hand',kind.upper() in prompt()
                  and str(light.get_attach_socket_name())==('hand_r' if prompt().startswith('Right') else 'hand_l')
                  and (color.b>color.r if kind=='blue' else color.r>color.b),[str(color),prompt()])
        yield from action_frame('windup-'+kind)
        yield from stage.until(lambda:hp()<100,.86)
        check(kind+' direct damage once',hp()==(70 if kind=='red' else 80)
              and not lights() and rate()==1,info())

    for kind in ('plain','blue','red'):
        yield from approach(kind)
        down('F',True)
        try:
            yield from stage.until(lambda:mode() in ('STUNNED','BLOCK'),.95)
            if kind!='red':
                check('Sustained guard blocks '+kind,mode()=='BLOCK' and hp()==100 and rate()==1,info())
                if kind=='blue': yield from shot('blue-guarded')
                continue
            damage=30
            check(kind+' breaks held guard',hp()==100-damage and mode()=='STUNNED'
                  and pc.is_move_input_ignored() and rate()==1,info())
            yield from play_time(.08)
            yield from shot('guard-broken-'+kind)
            down('A',True)
            down('LeftShift',True)
            yield from tap('LeftMouseButton',.015)
            check('Stun blocks movement and attack',mode()=='STUNNED' and hp()==100-damage,info())
            down('A',False)
            down('LeftShift',False)
            check('Guard break forces a real retreat',pawn.get_actor_location().x>base.x+144,
                  [pawn.get_actor_location().x-base.x,info()])
            yield from play_time(.43)
            check('Stun releases move lock',mode()!='STUNNED' and not pc.is_move_input_ignored(),info())
        finally:
            down('F',False)

    for fists in (False,True):
        key='RightMouseButton' if fists else 'F'
        yield from approach('plain',fists)
        yield from play_time(.445)
        yield from tap(key,.09)
        check('Unlit deflection has no time change',hp()==100 and rate()==1 and mode()=='DEFLECT',info())
        yield from tap('LeftMouseButton',.23)
        check('Ordinary follow-up only',prop('LabSentryHealth')==(88 if fists else 84) and
              hp()==100 and rate()==1 and 'Execute' not in prompt(),info())

        yield from approach('blue',fists)
        yield from play_time(.14)
        check('Blue offers both responses without aim','Interrupt' in prompt() and 'Guard' in prompt()
              and 'square' not in prompt(),info())
        yield from shot('blue-'+('fists' if fists else 'blade'))
        down('LeftMouseButton',True)
        yield 0
        yield 0
        down('LeftMouseButton',False)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from play_time(.32)
        check('Blue click commits before the hit frame',prop('LabSentryHealth')==72 and hp()==100
              and rate()==1 and not lights() and 'Execute' not in prompt(),info())
        yield from play_time(.72)
        check('Broken joint cannot complete the strike',hp()==100 and not lights() and rate()==1,info())

    yield from approach('blue')
    weights('red')
    yield from play_time(.625)
    down('F',True)
    try:
        yield from stage.until(lambda:mode()=='BLOCK',.28)
        check('Late guard blocks blue without parry',hp()==100 and rate()==1,info())
    finally:
        down('F',False)
    yield from stage.until(lambda:'RED' in prompt(),1.5)
    check('Follow-up rolls its own colour',len(lights())==1,info())

    # Shift never converts a red hit into an escape, counter or speed burst.
    for key in ('A','D','S'):
        yield from approach('red')
        yield from play_time(.785)
        down(key,True)
        down('LeftShift',True)
        yield from play_time(.07)
        check('No burst on '+key,pawn.get_velocity().length()<=425 and mode()!='DASH',info())
        down('LeftShift',False)
        down(key,False)
        yield from play_time(.17)
        check('Shift cannot parry '+key,hp()==70 and rate()==1 and mode()!='PERFECT',info())

    yield from approach('red')
    down('F',True)
    yield from play_time(.31)
    down('F',False)
    yield from play_time(.66)
    check('Early release takes full damage',hp()==70 and rate()==1,info())
    yield from approach('red',True)
    down('F',True)
    yield from stage.until(lambda:'Parry now' in prompt(),.88)
    down('RightMouseButton',True)
    down('F',False)
    yield from play_time(.22)
    down('RightMouseButton',False)
    check('Overlapping guard keys cannot fake a press',hp()==70 and mode()=='STUNNED' and rate()==1,info())

    def parry(key):
        yield from stage.until(lambda:'Parry now' in prompt(),.88)
        down(key,True)
        try:
            yield from stage.until(lambda:mode()=='PERFECT',.3)
        finally:
            down(key,False)

    for interrupt in ('turn','reset','death'):
        yield from approach('red')
        yield from parry('F')
        check('Parry before '+interrupt,mode()=='PERFECT' and rate()==.25 and hp()==100,info())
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
        yield from parry(key)
        check('Red perfect '+key,mode()=='PERFECT' and hp()==100 and rate()==.25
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
    yield from play_time(.96)
    down('F',False)
    check('Reset starts in stun',mode()=='STUNNED',info())
    yield from tap('BackSpace',.22)
    check('Reset clears guard stun',hp()==100 and rate()==1 and not lights() and not pc.is_move_input_ignored(),info())
    weights('default')


if __name__=='__main__':
    stage.run=run
    stage.start()
