"""PIE input tests for off-axis counters and a swept step toward a dizzy guard."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage, check, prop, down, play_time, tap, shot, position, face, solo_drill
from validate_lab_sentry import sentry

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabCounterEntryPIE'
stage.report['input']='Controlled marks, normal key edges and melee contacts in PIE.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from tap('Tab')
    yield from shot('keys')
    yield from tap('Tab')
    yield from position(2070,0)
    yield from face(prop('LabReceiver'))
    yield from tap('E',.4)
    check('Kit ready for ability glyph',prop('LabLinked'))
    down('Tab',True)
    try:
        yield from play_time(.32)
        check('Gear wheel holds look',stage.pc.is_look_input_ignored())
        yield from shot('keys-wheel')
        yield from tap('RightMouseButton',.08)
        yield from shot('keys-abilities')
    finally:
        down('Tab',False)
    yield from play_time(.12)
    check('Closing gear returns look',not stage.pc.is_look_input_ignored())
    yield from solo_drill()
    stage.d.set_editor_property('LabAttackDrill',2)
    pc=stage.pc
    post=sentry().get_actor_location()
    hp=lambda:prop('LabSentryHealth')
    mode=lambda:prop('LabStance')
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    state=lambda:[mode(),hp(),prop('PromptText'),prop('Health'),round(rate(),2),round(pc.get_control_rotation().yaw,1)]
    free=lambda:not pc.is_move_input_ignored() and not pc.is_look_input_ignored()

    def distance():
        v=stage.p.get_actor_location()-sentry().get_actor_location()
        return math.hypot(v.x,v.y)

    def reset():
        yield from tap('BackSpace',.2)
        stage.pos(post.x+112,post.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:prop('LabAlert')=='Chase',2)

    # Each full string leaves 20 HP. A front E on the raised guard used to
    # play a break, stop at 1 HP and require a second E. Use real hits, even
    # if the guard blocks an early punch and we have to start over.
    stage.d.set_editor_property('LabAttackDrill',0)
    stage.d.set_editor_property('LabStandardGuard',True)
    for gap,finish in ((112,'TAKEDOWN'),(94,'THROW')):
        for attempt in range(18):
            yield from reset()
            for expected in (86,68,48,20):
                yield from tap('LeftMouseButton',.31)
                if hp()!=expected:
                    break
            if hp()!=20 or prop('LabTactic')!='Guard':
                continue
            for _ in range(42):
                point=sentry().get_actor_location()
                stage.pos(point.x+gap,point.y)
                yield 0
                if prop('PromptText').startswith('[E]'):
                    break
            if prop('PromptText').startswith('[E]'):
                break
        check('Standing 20 HP guard offers E '+finish,hp()==20 and prop('LabTactic')=='Guard'
              and prop('PromptText').startswith('[E]'),[state(),prop('LabTactic'),attempt])
        offered=prop('PromptText')
        yield from tap('E',.21)
        start=state()
        yield from play_time(4.1 if finish=='THROW' else 2.)
        check('One E finishes a low guard without a second opening '+finish,hp()==0 and free()
              and sentry().skeletal_mesh_component.is_simulating_physics('pelvis')
              and 'Finish' in offered and start[0]==finish,[offered,start,state()])
    stage.d.set_editor_property('LabStandardGuard',False)
    stage.d.set_editor_property('LabAttackDrill',2)

    for yaw in (90,-90,0):
        yield from reset()
        pc.set_control_rotation(u.Rotator(yaw=yaw))
        yield from play_time(.325)
        yield from tap('LeftControl',.075)
        check('Perfect all around '+str(yaw),mode()=='PERFECT' and .19<rate()<.21 and hp()==100 and
              'Slap' in prop('PromptText') and prop('Health')==100,[state(),distance()])
        if yaw==90:
            check('Slow slap cue','PERFECT' in prop('PromptText'),state())
            yield from shot('counter-pulse')
        down('LeftMouseButton',True)
        try:
            yield from stage.until(lambda:mode()=='COUNTER',.30)
        finally:
            down('LeftMouseButton',False)
        if yaw==90:
            yield from play_time(.136)
            yield from shot('slap-load')
            yield from play_time(.042)
            yield from shot('slap-drive')
        yield from stage.until(lambda:hp()<100,.36)
        if yaw==90:
            yield from shot('slap-contact')
            yield from play_time(.18)
            yield from shot('slap-return')
        check('Turns to the real attacker '+str(yaw),mode()=='COUNTER' and hp()==60 and
              abs(pc.get_control_rotation().yaw%360-180)<4 and rate()==1 and free(),[state(),distance()])

    def stun():
        yield from reset()
        for _ in range(4):
            yield from tap('LeftMouseButton',.31)
        yield from play_time(.5)
        point=sentry().get_actor_location()
        stage.pos(point.x+112,point.y)
        yield from play_time(.05)
        yield from tap('LeftMouseButton',.98)
        check('Standing stun setup',hp()==25 and 'Finish' in prop('PromptText'),state())
        return sentry().get_actor_location()

    yield from stun()
    yield from tap('LeftMouseButton',.27)
    check('Punches can damage a stunned guard',hp()==11 and 'Finish' in prop('PromptText'),state())
    yield from tap('LeftMouseButton',.50)
    check('Finish by depleting the temporary pool',hp()==0 and
          sentry().skeletal_mesh_component.is_simulating_physics('pelvis') and free(),state())

    mark=yield from stun()
    def stand(gap):
        stage.pos(mark.x+gap,mark.y)
        stage.look(mark+u.Vector(0,0,106))
        yield from play_time(.06)

    yield from stand(425)
    yield from tap('E',.05)
    check('Too far to finish',free() and 'finish' not in prop('PromptText').lower() and distance()>410,state())
    yield from stand(295)
    pc.set_control_rotation(u.Rotator(yaw=150,pitch=-10))
    yield from tap('E',.05)
    check('Aim required at a distance',free() and 'finish' not in prop('PromptText').lower() and distance()>290,state())
    yield from stand(295)
    check('Step prompt on the torso','Step in' in prop('PromptText'),state())
    yield from shot('dizzy-target')
    yield from tap('E',0)
    check('A swept step, not a teleport',mode()=='STEP IN' and 125<distance()<290 and
          pc.is_move_input_ignored(),[state(),distance()])
    yield from play_time(.18)
    check('Execution waits for arrival',mode()=='TAKEDOWN' and 95<distance()<125 and hp()==25,[state(),distance()])
    yield from play_time(2)
    check('Step finish releases inputs',hp()==0 and free(),state())

    mark=yield from stun()
    yield from stand(285)
    gate=prop('TutorialGate')
    original=gate.get_actor_transform()
    try:
        gate.set_actor_location(mark+u.Vector(175,0,195),False,True)
        yield from tap('E',.23)
        check('Cover blocks activation',hp()==25 and free() and distance()>270 and 'finish' not in prop('PromptText').lower(),state())
        gate.set_actor_transform(original,False,True)
        yield from play_time(.05)
        yield from tap('E',0)
        check('Closing on the same guard',mode()=='STEP IN',state())
        gate.set_actor_location(mark+u.Vector(125,0,195),False,True)
        yield from play_time(.26)
        check('New cover aborts without damage',hp()==25 and free() and distance()>125,[state(),distance()])
    finally:
        gate.set_actor_transform(original,False,True)
    yield from stand(390)
    stage.look(mark+u.Vector(0,42,45))
    yield from play_time(.055)
    check('Reticle near the knee at 3.9m','Step in' in prop('PromptText'),[state(),distance()])
    stage.look(mark+u.Vector(0,59,45))
    yield from play_time(.06)
    check('Brief aim grace','Step in' in prop('PromptText'),state())
    yield from play_time(.16)
    check('No stale target after grace','Step in' not in prop('PromptText'),state())
    stage.look(mark+u.Vector(0,37,153))
    yield from play_time(.06)
    check('Reticle near the head at 3.9m','Step in' in prop('PromptText'),state())
    yield from tap('E',0)
    check('Retry during step',mode()=='STEP IN',state())
    yield from tap('BackSpace',.55)
    check('No stale hit or frozen movement',hp()==100 and free() and rate()==1 and mode()=='STAND',state())

    mark=yield from stun()
    yield from stand(395)
    stage.look(mark+u.Vector(0,-41,56))
    yield from play_time(.04)
    down('E',True)
    yield 0
    down('E',False)
    yield from play_time(.27)
    check('Single frame press at 3.95m starts execution',mode()=='TAKEDOWN' and
          96<distance()<120 and hp()==25,[state(),distance()])
    yield from play_time(2)
    check('Wide step finish releases inputs',hp()==0 and free(),state())

    yield from stun()
    yield from stage.until(lambda:'Finish' not in prop('PromptText'),4.)
    yield from play_time(.50)
    yield from play_time(.325)
    yield from tap('LeftControl',.075)
    yield from stage.until(lambda:mode() in ('TAKEDOWN','THROW'),.36)
    check('Recovered 25 HP auto executes on perfect dodge',rate()==1 and hp()==25 and
          pc.is_move_input_ignored(),state())
    yield from stage.until(lambda:hp()==0 and free(),4)
    check('Recovered guard stays down after finisher',hp()==0 and free(),state())

    # The nearest attacker is behind the player. Guard one is initially in
    # the reticle. The earlier implementation could only slip guard one.
    stage.d.set_editor_property('LabSoloDrill',False)
    stage.d.set_editor_property('LabAttackDrill',6)
    for lock in (False,True):
        yield from tap('BackSpace',.25)
        team=sorted((a for a in u.GameplayStatics.get_all_actors_of_class(stage.w,u.SkeletalMeshActor)
                     if a.get_owner()==stage.d),key=lambda a:a.get_actor_location().x)
        stage.pos(3100,-775)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-9))
        for actor,(x,y) in zip(team,[(118,0),(-180,0),(-640,-335)]):
            mark=u.Vector(3100+x,-775+y,post.z)
            yaw=u.MathLibrary.find_look_at_rotation(mark,stage.p.get_actor_location()).yaw-90
            actor.set_actor_location_and_rotation(mark,u.Rotator(yaw=yaw),False,True)
        red,=[c for c in team[0].get_components_by_class(u.PointLightComponent)
              if c.get_editor_property('light_color').r>c.get_editor_property('light_color').b]
        yield from stage.until(lambda:red.intensity>0,1.4)
        yield from play_time(.20)
        if lock:
            yield from tap('MiddleMouseButton',.02)
        check('Facing a bystander before the dodge '+str(lock),pc.is_look_input_ignored()==lock and
              abs(pc.get_control_rotation().yaw%360-180)<4 and hp()==100,state())
        yield from stage.until(lambda:red.intensity>39,.27)
        down('A',True)
        down('LeftControl',True)
        try:
            yield from stage.until(lambda:red.intensity<=0,.26)
        finally:
            down('LeftControl',False)
            down('A',False)
        yield from stage.until(lambda:mode()=='CLASH',.4)
        check('Off-target rear red '+str(lock),rate()==1 and hp()==100 and
              abs((pc.get_control_rotation().yaw+180)%360-180)<7 and
              pc.is_move_input_ignored() and pc.is_look_input_ignored(),state())
        # Sample on release. Waiting another half-second allows the fresh
        # attacker to land a new strike, legitimately taking movement back.
        yield from stage.until(lambda:not pc.is_move_input_ignored() and
                               team[0].skeletal_mesh_component.is_simulating_physics('pelvis'),2.7)
        fallen=[g for g in team if g.skeletal_mesh_component.is_simulating_physics('pelvis')]
        check('Rear auto clash drops only attacker '+str(lock),fallen==team[:1] and
              not pc.is_move_input_ignored() and pc.is_look_input_ignored()==lock,state())
        if lock:
            yield from tap('MiddleMouseButton',.02)
        stage.look(team[1].get_actor_location()+u.Vector(0,0,136))
        yield from play_time(.06)
        check('Bystander unhurt '+str(lock),hp()==100 and free(),state())


if __name__=='__main__':
    stage.run=run
    stage.start()
