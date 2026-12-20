"""Rendered PIE. Read the live warning light, pose, game time and mixer, not combat timers."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,action_frame

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabWindupPIE'
stage.report['input']='Fixed marks, weighted drills and key edges. No forced hits or parries.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    now=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    hp=lambda:prop('Health')
    hint=lambda:prop('PromptText')
    sounds={k:u.load_asset('/Game/OFFAIR/MotionLab/S_LabGuard'+k) for k in ('Charge','Load','Snap')}
    def playing(key):
        return any(c.get_editor_property('sound')==sounds[key] and c.is_playing()
                   for c in u.ObjectIterator(u.AudioComponent))
    bank=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabWindups')
    check('Charge and release cues',all(sounds.values()) and bank is not None)
    yield from tap('BackSpace',.25)
    base=sentry().get_actor_location()
    def approach(red,drill=None):
        stage.d.set_editor_property('LabAttackDrill',drill or (6 if red else 3))
        weights=u.Vector(0,int(not red),int(red))
        stage.d.set_editor_property('LabAttackWeights',u.Vector(1,0,0) if drill==5 else weights)
        yield from tap('BackSpace',.25)
        actor=sentry()
        actor.set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        stage.pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        def light():
            return max([c.get_editor_property('intensity') for c in actor.get_components_by_class(u.PointLightComponent)
                        if str(c.get_attach_socket_name()) =='spine_04']+[0])
        if drill==5:
            yield from stage.until(lambda:' punch' in hint(),1.4)
            down('LeftAlt',True)
            try:
                stage.d.set_editor_property('LabAttackWeights',weights)
                yield from stage.until(lambda:'High kick' in hint(),1.4)
            finally:
                down('LeftAlt',False)
        yield from stage.until(lambda:light()>0,1.6)
        return light,actor.get_component_by_class(u.SkeletalMeshComponent)

    for red in (False,True):
        label='red' if red else 'blue'
        duration=.90 if red else .75
        lead=.22 if red else .16
        light,mesh=yield from approach(red)
        start=now()
        levels=[]
        peak=None
        heard=False
        snap=False
        poses=[]
        while light() and now()-start<1.1:
            t=now()-start
            levels.append(light())
            if peak is None and light()>=(80.99 if red else 65.99):
                peak=t
                check(label+' peak agrees with timed guard',('Parry now' in hint())==red,hint())
            if .05<t<.23 and not heard:
                heard=playing('Load' if red else 'Charge')
            if t>duration-lead and not snap:
                snap=playing('Snap')
            if (duration-lead)*.55<=t<duration-lead:
                poses.append(mesh.get_socket_location('pelvis').z)
            yield 0
        elapsed=now()-start
        check(label+' steadily brightens',len(levels)>20 and levels[0]<8 and
              all(x<=y+.001 for x,y in zip(levels,levels[1:])),[round(x,1) for x in levels])
        check(label+' peak lasts until contact',peak is not None and abs(elapsed-peak-lead)<.04 and
              abs(elapsed-duration)<.05 and not light() and hp()==(70 if red else 80),[peak,elapsed,hp()])
        check(label+' moves into a loaded stance',len(poses)>5 and poses[0]-min(poses)>(8 if red else 2),poses)
        check(label+' motor and release',heard and snap==red,[heard,snap])

    yield from tap('H',.08)
    for red in (False,True):
        label='red' if red else 'blue'
        light,mesh=yield from approach(red)
        check(label+' can read the light with prompts hidden',not hint(),hint())
        yield from play_time(.09)
        yield from action_frame(label+'-start')
        yield from stage.until(lambda:light()>=(45 if red else 30),.7)
        yield from action_frame(label+'-load')
        yield from stage.until(lambda:light()>=(80.99 if red else 65.99),.48)
        yield from action_frame(label+'-release')
        check(label+' no text at peak',not hint() and hp()==100,hint())

    light,mesh=yield from approach(True)
    yield from stage.until(lambda:light()>=80.99,.87)
    yield from tap('LeftAlt',.07)
    yield from stage.until(lambda:prop('LabStance')=='PERFECT',.27)
    check('Parry from red light alone',not light() and hp()==100)
    light,mesh=yield from approach(False)
    yield from stage.until(lambda:light()>=20,.58)
    yield from tap('LeftMouseButton',.22)
    check('Blue cut stops the motor and strike',not light() and not playing('Charge')
          and hp()==100 and prop('LabSentryHealth')==72)
    light,mesh=yield from approach(True)
    yield from play_time(.18)
    yield from tap('BackSpace',.13)
    check('Mid-load reset stops both layers',not playing('Load') and not playing('Snap') and hp()==100)
    yield from tap('H',.13)
    light,mesh=yield from approach(True)
    check('Attack prompts can be restored','RED' in hint(),hint())
    light,mesh=yield from approach(True,5)
    yield from stage.until(lambda:light()>35,.8)
    yield from action_frame('heel-load')
    yield from stage.until(lambda:light()>=80.99,.5)
    yield from action_frame('heel-release')
    check('Red finisher uses the same central cue as the punch','Parry now' in hint() and hp()==100,hint())


if __name__=='__main__':
    stage.run=run
    stage.start()
