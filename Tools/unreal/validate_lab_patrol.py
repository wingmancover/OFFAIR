"""Stealth patrol on Lvl_3C_Test. Use engine inputs and controlled player positions."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import solo_drill
from validate_motion_lab import stage,prop,check,play_time,tap,shot

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabPatrolPIE'
stage.report['input']='Physical pawn positions, engine key edges and a movable shutter in PIE'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from solo_drill()
    pawn,pc=stage.p,stage.pc
    # The patrol can already be in motion by the end of the editor startup wait.
    yield from tap('BackSpace',.20)
    post=sentry().get_actor_location()
    state=lambda:prop('LabAlert')
    meter=lambda:prop('LabDetection')
    now=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    loc=lambda:sentry().get_actor_location()-post
    def info():
        p=loc()
        return [state(),round(meter(),3),round(p.x,1),round(p.y,1),round(sentry().get_actor_rotation().yaw,2)]

    def place(x,y,z=100):
        stage.pos(post.x+x,post.y+y,z)
        pc.set_control_rotation(u.MathLibrary.find_look_at_rotation(
            pawn.get_actor_location()+u.Vector(0,0,64),sentry().get_actor_location()+u.Vector(0,0,119)))

    def reset():
        yield from tap('BackSpace',.4)
        check('Reset patrol',meter()==0 and state()=='Patrol' and loc().length()<1 and not pawn.is_crouched,info())

    # Travel on real geometry, no test navigation overrides.
    check('New patrol starts unaware',state()=='Patrol' and meter()==0,info())
    yield from play_time(3.5)
    check('Patrol leaves the post',loc().x>80 and loc().y>40 and state()=='Patrol',info())
    yield from play_time(3.55)
    check('Waits on the far mark',abs(loc().x-620)<4 and meter()==0,info())
    yield from play_time(3.1)
    check('Turns and walks back',loc().x<550 and sentry().get_actor_right_vector().x<-.7,info())
    yield from play_time(8.1)
    check('Reaches second mark',abs(loc().x+465)<5 and meter()==0,info())
    yield from play_time(3.7)
    check('Starts another leg',loc().x>-385 and sentry().get_actor_right_vector().x>.7,info())

    for label,x,y in [('rear',-400,0),('flank',10,420),('outside cone',200,350),('out of range',-2100,0)]:
        yield from reset()
        if label=='out of range':
            sentry().set_actor_rotation(u.Rotator(yaw=90),False)
        place(x,y)
        yield from play_time(.5)
        check(label+' cannot charge',meter()==0 and state()=='Patrol',info())
        if label=='rear':
            yield from shot('quiet')
    yield from reset()
    place(370,315)
    yield from play_time(.20)
    check('Inside view cone gains suspicion',0<meter()<1 and state()=='Suspicious',info())

    readings=[]
    for name,dist,low in [('far',860,False),('near',290,False),('low',290,True)]:
        yield from reset()
        if low:
            yield from tap('C',.28)
            check('Crouch input',pawn.is_crouched)
        place(dist,0)
        yield from play_time(.35)
        readings.append(meter())
        check(name+' fills before pursuit',0<meter()<1 and state()=='Suspicious' and loc().length()<1,info())
        yield from shot(name)
    far,near,low=readings
    check('Near faster than far and crouch slower',near>2*far and .40<low/near<.65,readings)
    place(-320,0)
    yield from play_time(1.2)
    check('Breaking brief sight cools to zero',meter()<.02 and state()=='Patrol',info())

    yield from reset()
    gate=prop('TutorialGate')
    saved=gate.get_actor_transform()
    try:
        gate.set_actor_location(post+u.Vector(320,0,200),False,True)
        place(690,0)
        yield from play_time(.75)
        check('Closed shutter blocks vision',meter()==0 and state()=='Patrol',info())
        yield from shot('hidden')
        gate.set_actor_transform(saved,False,True)
        start=now()
        yield from stage.until(lambda:state()=='Chase',2.7)
        check('Confirmed before moving',meter()==1 and 1.2<now()-start<2.1,info())
        yield from shot('alert')
        yield from play_time(.34)
        check('Runs at visible target',loc().x>75 and abs(loc().y)<10,info())
        gate.set_actor_location(post+u.Vector(440,0,200),False,True)
        place(-360,-315)
        yield from play_time(.58)
        check('Follows last sighting instead of hidden player',state()=='Investigate'
              and loc().x>175 and abs(loc().y)<10 and meter()<1,info())
        yield from stage.until(lambda:state()=='Search',3)
        check('Obstacle stops guard',loc().x<392 and loc().x>330 and abs(loc().y)<10,info())
        yaw=sentry().get_actor_rotation().yaw
        yield from play_time(.72)
        check('Looks around on losing sight',abs(sentry().get_actor_rotation().yaw-yaw)>25,info())
        yield from shot('search')
        place(-2100,820)
        yield from stage.until(lambda:state()=='Return',4)
        yield from stage.until(lambda:state()=='Patrol',6)
        check('Retraces safe route and resumes unaware',meter()==0 and loc().length()<7,info())
    finally:
        gate.set_actor_transform(saved,False,True)

    yield from reset()
    place(112,0)
    yield from play_time(.16)
    check('No instant punch on entering range',prop('LabTactic')!='Attack' and meter()<1,info())
    yield from stage.until(lambda:prop('LabTactic')=='Attack',1.1)
    check('Punch needs full detection',meter()==1 and state()=='Chase',info())
    yield from stage.until(lambda:prop('Health')<100,1.2)
    yield from play_time(.12)
    check('Confirmed opponent can still hit',pawn.get_actor_location().x-post.x>122,info())
    attempt=prop('AttemptId')
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(.5)
    check('Death clears pursuit and charge',prop('AttemptId')==attempt+1 and state()=='Patrol'
          and meter()==0 and loc().length()<1,info())

    yield from tap('C',.34)
    place(-120,0)
    pc.set_control_rotation(u.Rotator(yaw=0,pitch=5))
    yield from play_time(.16)
    check('Rear approach stays silent',meter()==0 and 'Silent takedown' in prop('PromptText'),[info(),prop('PromptText')])
    yield from tap('F',.46)
    check('Silent takedown owns the guard',prop('LabStance')=='TAKEDOWN' and meter()==0,info())
    yield from play_time(.72)
    check('Offline guard has no awareness',state()=='Offline' and meter()==0,info())
    place(-2100,820)
    yield from stage.until(lambda:state()=='Patrol',5)
    check('Fresh sentry starts a clean patrol',loc().length()<2 and meter()==0,info())

    # Approach during a stride, rather than only during the spawn pause.
    yield from stage.until(lambda:loc().x>170,5)
    # A rear execution preserves the crouch on return.
    if not pawn.is_crouched:
        yield from tap('C',.28)
    mark=sentry().get_actor_location()
    tail=mark-sentry().get_actor_right_vector()*103
    stage.pos(tail.x,tail.y,63)
    # Let the camera move off the previous (distant) viewpoint before aiming.
    yield from play_time(.075)
    stage.look(sentry().get_actor_location()+u.Vector(0,0,122))
    yield from play_time(.10)
    check('Moving rear still offers a takedown',meter()==0 and 'Silent takedown' in prop('PromptText')
          and (sentry().get_actor_location()-mark).length()>12,
          [info(),prop('PromptText'),str(pawn.get_actor_location()),pawn.is_crouched,str(pc.get_control_rotation())])
    yield from tap('F',.18)
    hold=sentry().get_actor_location()
    yield from play_time(.20)
    check('Patrol stops for execution',prop('LabStance')=='TAKEDOWN'
          and (sentry().get_actor_location()-hold).length()<1,info())

    # A glimpse above the investigation threshold should prompt a search.
    yield from reset()
    place(290,0)
    yield from stage.until(lambda:meter()>.52,1)
    place(-420,0)
    yield from play_time(.46)
    check('Unconfirmed sighting prompts investigation',state()=='Investigate' and 0<meter()<1,info())
    yield from stage.until(lambda:state()=='Search',3.5)
    front=sentry().get_actor_right_vector()
    spot=loc()+front*285
    place(spot.x,spot.y)
    yield from play_time(.16)
    check('Spotted again during search',state()=='Suspicious' and 0<meter()<1,info())
    yield from stage.until(lambda:state()=='Chase',1)
    check('Reacquired after confirming new sighting',meter()==1 and state()=='Chase',info())


if __name__=='__main__':
    stage.run=run
    stage.start()
