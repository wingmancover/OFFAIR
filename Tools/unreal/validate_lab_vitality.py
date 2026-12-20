"""Live melee HP and execution requirements, using engine inputs, fixed drill and positions."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,throw_for_fists


def wear_down():
    # Here the fixture has chosen unlit strikes. Every point comes from real inputs.
    blade=prop('LabDiscReady')
    loss=16 if blade else 12
    for i in range(1,6 if blade else 8):
        yield from tap('LeftMouseButton',.39 if blade else .27)
        check('Normal contact '+str(i),prop('LabSentryHealth')==100-i*loss
              and '[E]  Execute' not in prop('PromptText') and prop('Health')==100,
              [prop('LabStance'),prop('LabSentryHealth'),prop('PromptText')])


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    stage.d.set_editor_property('LabAttackDrill',1)
    pc=stage.pc
    hp=lambda:prop('LabSentryHealth')
    state=lambda:prop('LabStance')
    hint=lambda:prop('PromptText')
    can_finish=lambda:'[E]  Execute' in hint()
    free=lambda:not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
    details=lambda:[hp(),prop('Health'),state(),hint(),free(),prop('LabAlert')]
    def reset(fists=False):
        stage.d.set_editor_property('LabAttackWeights',u.Vector(1,0,0))
        yield from tap('BackSpace',.27)
        check('Fresh sentry',free() and hp()==100 and prop('Health')==100 and not can_finish(),details())
        base=sentry().get_actor_location()
        if fists:
            yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:' punch' in hint(),1.4)
    def block():
        stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,1))
        yield from stage.until(lambda:'Parry now' in hint(),2.6)
        yield from tap('LeftAlt',.12)
        check('Parry alone never opens E',state()=='PERFECT' and not can_finish() and free(),details())
    def counter():
        yield from block()
        yield from tap('LeftMouseButton',.88)
    # A counter from above the notch can still reach the standing melee floor.
    yield from reset()
    for i in range(4):
        yield from tap('LeftMouseButton',.38)
    check('Above threshold',hp()==36 and not can_finish(),details())
    yield from counter()
    check('Counter crossing to one opens standing E',hp()==1 and free() and can_finish(),details())
    yield from tap('E',.36)
    check('Standing execution from counter',not free() and state()=='RIPOSTE',details())
    yield from reset()
    yield from wear_down()
    yield from shot('weak')
    yield from block()
    down('E',True)
    try:
        yield from tap('LeftMouseButton',1.28)
        check('Low counter exposes guard but held E cannot claim it',hp()==1 and can_finish() and free(),details())
        yield from shot('exposed')
    finally:
        down('E',False)
    yield from play_time(.12)
    yield from tap('E',.2)
    check('New E starts knife execution',not free() and state()=='RIPOSTE',details())
    old=sentry()
    yield from stage.until(lambda:prop('LabAlert')=='Offline',4.5)
    check('Only completed execution cuts power',hp()==0 and not can_finish(),details())
    yield from stage.until(lambda:sentry()!=old,6)
    check('Respawn restores integrity',hp()==100 and free() and not can_finish(),details())

    for fists in (False,True):
        yield from reset(fists)
        yield from wear_down()
        yield from tap('LeftMouseButton',.38 if not fists else .27)
        yield from tap('E',.06)
        check('Four HP still needs a counter',hp()==4 and free() and not can_finish(),details())
        down('E',True)
        try:
            yield from tap('LeftMouseButton',.46)
            check('Last point permits E, never claims held E',hp()==1 and free() and can_finish(),details())
        finally:
            down('E',False)
        yield from play_time(.06)
        if not fists:
            # Wait for a committed swing so the live guard cannot close the gap
            # during the tap. Measure the separation again after the release.
            yield from stage.until(lambda:can_finish() and ' punch' in hint(),1.5)
            origin=sentry().get_actor_location()
            stage.pos(origin.x+260,origin.y)
            yield from tap('E',.05)
            gap=stage.p.get_actor_location().x-sentry().get_actor_location().x
            check('No remote last-point execution',gap>165 and hp()==1 and free() and not can_finish(),
                  [gap,details()])
            stage.pos(origin.x+112,origin.y)
            gate=prop('TutorialGate')
            saved=gate.get_actor_transform()
            try:
                gate.set_actor_location(origin+u.Vector(55,0,195),False,True)
                yield from tap('E',.05)
                check('No last-point execution through cover',hp()==1 and free() and not can_finish(),details())
            finally:
                gate.set_actor_transform(saved,False,True)
            yield from stage.until(lambda:can_finish() and ' punch' in hint(),1.5)
            check('Standing guard can attack while E is available',free() and hp()==1,details())
        yield from shot('direct-fists' if fists else 'direct-blade')
        yield from tap('E',.22)
        check('Direct manual execution without a counter',not free()
              and state()==('TAKEDOWN' if fists else 'RIPOSTE'),details())
        yield from stage.until(lambda:hp()==0,5.5)
        check('Standing extraction cuts power',prop('LabAlert')=='Offline',details())
        yield from reset(fists)
        yield from wear_down()
        yield from counter()
        yield from play_time(.64)
        check('Fresh low counter opens E',can_finish() and free() and hp()==1,details())
        if fists:
            yield from tap('E',.21)
            check('Ground extraction starts',state()=='TAKEDOWN' and not free(),details())
            yield from stage.until(lambda:hp()==0,4.5)
            check('Ground extraction cuts power',prop('LabAlert')=='Offline',details())
        else:
            yield from play_time(2.75)
            check('Last point remains executable after stun',can_finish() and hp()==1 and free(),details())
            yield from tap('E',.19)
            check('Fresh E after stun starts execution',not free() and state()=='RIPOSTE',details())
    yield from reset()
    yield from wear_down()
    yield from counter()
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(.51)
    check('Death clears HP, exposure and counter',hp()==100 and free() and not can_finish()
          and u.GameplayStatics.get_global_time_dilation(stage.w)==1,details())


if __name__=='__main__':
    stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabVitalityPIE'
    stage.report['input']='UE input events and fixed marks. No GM or health injection.'
    stage.run=run
    stage.start()
