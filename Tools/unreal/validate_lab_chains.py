"""Rendered PIE for Motion Lab attack cadence and blocks, aimed breaks and timed guards."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabChainPIE'
stage.report['input']='UE key edges, controlled guard marks, drills and attack colours'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from tap('BackSpace',.22)
    pawn,pc=stage.p,stage.pc
    base=sentry().get_actor_location()
    now=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    mode=lambda:prop('LabStance')
    prompt=lambda:prop('PromptText')
    health=lambda:prop('Health')
    gap=lambda:pawn.get_actor_location().x-sentry().get_actor_location().x
    def info():
        return [mode(),prompt(),health(),round(gap(),2),prop('LabAlert'),round(rate(),3)]
    def active():
        return [str(c.get_attach_socket_name()) for c in sentry().get_components_by_class(u.PointLightComponent)
                if c.get_editor_property('intensity')>.01 and str(c.get_attach_socket_name()) =='spine_04']
    sounds={k:u.load_asset('/Game/OFFAIR/MotionLab/S_LabGuard'+k) for k in ['Clash','Servo','Slip']}
    def playing(key):
        return any(c.get_editor_property('sound')==sounds[key] and c.is_playing() for c in u.ObjectIterator(u.AudioComponent))
    def kind():
        return prompt().split(' /')[0].strip() if ' punch' in prompt() or ' kick' in prompt() or ' palm' in prompt() or ' strike' in prompt() else ''
    def colour(red):
        stage.d.set_editor_property('LabAttackWeights',u.Vector(int(not red),0,int(red)))
    def place(x):
        stage.pos(base.x+x,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    def approach(drill,red=False,x=112):
        stage.d.set_editor_property('LabAttackDrill',drill)
        colour(red)
        yield from tap('BackSpace',.25)
        check('Reset drill '+str(drill),mode()=='STAND' and not active() and health()==100
              and rate()==1 and not pc.is_move_input_ignored(),info())
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        place(x)
        yield from stage.until(lambda:bool(kind()),1.4)

    check('Audio loaded',all(s and s.duration>.2 for s in sounds.values()))
    for move,tip in [('Cross','hand_r'),('Lift','hand_l'),('Jab','hand_l'),('PlantedHeel','foot_r'),('Hammer','hand_r'),
                     ('Reel','hand_r'),('Brush','hand_l'),('Whip','hand_l'),('Press','hand_r')]:
        clip=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabGuard'+move)
        def joint(t,bone):
            pose=clip.get_anim_pose_at_time(t,u.AnimPoseEvaluationOptions())
            return pose.get_bone_pose(bone,u.AnimPoseSpaces.WORLD).translation
        point=joint(.6,tip)
        check(move+' meets forearms',abs(point.x)<13 and 73<point.y<85 and 136<point.z<156,str(point))
        check(move+' in place and returns to ready',joint(.6,'root').length()<1
              and (joint(0,tip)-joint(1,tip)).length()<.75 and abs(joint(.6,'foot_l').z-8)<3)

        if move=='Press':
            other=joint(.6,'hand_l')
            check('Press lands both palms',other.x>7 and point.x<-7 and abs(point.z-other.z)<1
                  and abs(point.y-other.y)<1,str(other))
        if move in ('Reel','Brush','Whip','Press','PlantedHeel'):
            # Read compressed playback poses, including blend-in/out. Quaternions
            # q and -q represent the same rotation, so use the absolute dot.
            last={}
            minimum=100
            worst=1
            for frame in range(61):
                p=clip.get_anim_pose_at_time(frame/60,u.AnimPoseEvaluationOptions())
                for s in 'lr':
                    for part in ('upperarm','lowerarm','hand','thigh','calf','foot','ball'):
                        b=part+'_'+s
                        tr=p.get_bone_pose(b,u.AnimPoseSpaces.WORLD)
                        if part in ('foot','ball'):
                            minimum=min(minimum,tr.translation.z)
                        q=tr.rotation
                        if b in last:
                            r=last[b]
                            worst=min(worst,abs(q.x*r.x+q.y*r.y+q.z*r.z+q.w*r.w))
                        last[b]=q
            check(move+' foot clearance and rotation continuity',minimum>=0 and
                  worst>(.85 if move=='PlantedHeel' else .96),[minimum,worst])

    plans={2:[('Quick punch',.43),('Right punch',.48)],
           3:[('Quick punch',.46),('Right punch',.43),('Left punch',.62)],
           4:[('Quick punch',.49),('Heavy punch',.94)],
           5:[('Left punch',.54),('High kick',.76)],
           6:[('Heavy punch',.88)],
           7:[('Rising punch',.54),('Brush palm',.48),('Twin palms',.82)],
           8:[('Whip punch',.49),('Rising punch',.57),('High kick',.76)],
           9:[('Whip punch',.58),('Twin palms',.71)],
           10:[('Backfist punch',.52),('Elbow strike',.55),('Knee strike',.68)],
           11:[('Quick punch',.46),('Hook punch',.47),('Chopping palm',.66),('Front kick',.79)],
           12:[('Whip punch',.56),('Backfist punch',.46),('Sweeping kick',.82)],
           13:[('Rising punch',.53),('Spear palm',.48),('Hook punch',.51),('Twin palms',.86)],
           14:[('Hook punch',.55),('Brush palm',.48),('Knee strike',.63),('Chopping palm',.71)],
           15:[('Backfist punch',.49),('Spear palm',.48),('High kick',.77)],
           16:[('Quick punch',.45),('Right punch',.47),('Elbow strike',.52),('Sweeping kick',.80)],
           17:[('Whip punch',.54),('Front kick',.67)]}
    heavy={'Heavy punch','High kick','Twin palms','Knee strike','Sweeping kick','Front kick'}
    left={'Quick punch','Left punch','Whip punch','Brush palm','Spear palm','Chopping palm'}
    sockets={'Knee strike':'calf_r','Elbow strike':'lowerarm_l','High kick':'foot_r',
             'Sweeping kick':'foot_r','Front kick':'foot_r'}
    for drill,beats in plans.items():
        yield from approach(drill,x=174 if drill==6 else 112)
        down('LeftAlt',True)
        try:
            for i,(name,delay) in enumerate(beats):
                if i:
                    yield from stage.until(lambda:bool(kind()),.65)
                start=now()
                limb=sockets.get(name,'hand_l' if name in left else 'hand_r')
                mesh=sentry().get_component_by_class(u.SkeletalMeshComponent)
                cursor=mesh.get_position()-i
                check('Unlit start '+name,0<=cursor<(.1 if i else .02)
                      and not active(),info()+[cursor])
                if i:
                    check('Overlapping return '+name,.07<start-previous_hit<.23,start-previous_hit)
                check('Move and tell '+str(drill)+' '+name,kind()==name and not active(),info()+active())
                if name in heavy:
                    check('Heavy actuator '+str(drill),playing('Servo'),info())
                if drill==6:
                    check('Heavy starts out of punching range',gap()>148,info())
                if (name in ('Heavy punch','High kick') and drill!=6) or drill==3 or drill>=7:
                    yield from play_time(delay-.22)
                    yield from shot('load-'+name.replace(' ','-'))
                yield from stage.until(lambda:mesh.get_position()-i>=.445,1.2)
                lead=now()-start
                check('Cue relative to contact '+name,abs(lead-delay+.16)<.075,[lead,delay])
                yield from stage.until(lambda:not kind(),.33)
                elapsed=now()-start
                check('Guarded once at contact '+name,abs(elapsed-delay)<.055 and mode()=='BLOCK'
                      and not active() and health()==100 and rate()==1,[elapsed,info()])
                previous_hit=now()
                if drill>=7 and name!='High kick':
                    # Check what the live mesh plays, not just the emitter or HUD.
                    point=mesh.get_socket_location(limb)-sentry().get_actor_location()
                    height={'Knee strike':100,'Sweeping kick':96,'Front kick':128}.get(name,145)
                    check(name+' striking joint reaches guard',60<point.x<88 and abs(point.y)<21
                          and abs(point.z-height)<16,str(point))
                    yield from shot('contact-'+name.replace(' ','-'))
                if drill==6:
                    check('Short approach before committed swing',101<gap()<119,info())
                if i==len(beats)-1:
                    check('Opening after finisher '+name,'Strike now' in prompt(),info())
                if name=='High kick':
                    yield from shot('heel-contact')
        finally:
            down('LeftAlt',False)

    # Blocking the first two light hits invites a delayed heavy even with adaptive play enabled.
    yield from approach(2)
    stage.d.set_editor_property('LabAttackDrill',0)
    down('LeftAlt',True)
    try:
        yield from stage.until(lambda:kind()=='Right punch',1)
        stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,0))
        yield from stage.until(lambda:prop('LabTactic')=='Feint',2.9)
        check('Feint is not a damage event',not active() and health()==100,info())
        yield from stage.until(lambda:kind()=='Heavy punch',1.4)
        check('Two guards draw out a delayed heavy',playing('Servo') and health()==100,info())
    finally:
        down('LeftAlt',False)

    yield from approach(7,red=True)
    yield from stage.until(lambda:'Parry now' in prompt(),1)
    down('LeftAlt',True)
    yield from stage.until(lambda:mode()=='PERFECT',.4)
    down('LeftAlt',False)
    check('First beat deflected with metal ring',playing('Clash') and not active() and rate()==.25,info())
    yield from shot('clash')
    yield from play_time(.17)
    check('No follow-up during slow motion',mode()=='PERFECT' and health()==100 and not active(),info())
    yield from tap('LeftMouseButton',.70)
    check('Blade counter out of fast chain',mode()=='COUNTER CUT' and rate()==1,info())

    yield from approach(5)
    down('LeftAlt',True)
    colour(True)
    yield from stage.until(lambda:kind()=='High kick',1.4)
    down('LeftAlt',False)
    yield from stage.until(lambda:'Parry now' in prompt(),1)
    check('Red finisher has a stable torso light',active()==['spine_04'] and 'RED' in prompt(),info())
    down('LeftAlt',True)
    yield from stage.until(lambda:mode()=='PERFECT',.26)
    down('LeftAlt',False)
    check('Boot parry with clash cue',playing('Clash') and health()==100 and rate()==.25,info())
    yield from tap('LeftMouseButton',.85)
    check('Heavy counter after heel',prop('LabSentryHealth')==60 and mode()=='COUNTER CUT' and rate()==1,info())

    yield from approach(9)
    down('LeftAlt',True)
    try:
        colour(True)
        yield from stage.until(lambda:kind()=='Twin palms',1.4)
        check('Press telegraphs once from torso',active()==['spine_04'] and 'RED' in prompt(),info())
        yield from stage.until(lambda:health()<100,1)
        yield from play_time(.12)
        check('Both palms cause only one guard break',health()==70 and not active()
              and pc.is_move_input_ignored() and rate()==1,info())
    finally:
        down('LeftAlt',False)
    yield from approach(9,red=True)
    yield from stage.until(lambda:'Parry now' in prompt(),1)
    down('LeftAlt',True)
    yield from stage.until(lambda:mode()=='PERFECT',.26)
    down('LeftAlt',False)
    down('LeftAlt',False)
    check('Red whip parried before press',health()==100 and not active() and rate()==.25,info())
    yield from approach(3)
    place(380)
    yield from play_time(.89)
    check('A whiff ends the chain',not active() and health()==100 and not kind(),info())
    yield from approach(6,x=180)
    gate=prop('TutorialGate')
    saved=gate.get_actor_transform()
    try:
        gate.set_actor_location(base+u.Vector(76,0,195),False,True)
        yield from play_time(1.12)
        check('Cover interrupts advance and damage',sentry().get_actor_location().x-base.x<40 and health()==100,info())
    finally:
        gate.set_actor_transform(saved,False,True)
    yield from approach(4,red=True)
    yield from tap('LeftMouseButton',.22)
    check('Red windup takes damage without losing the attack',active() and prop('LabSentryHealth')==84
          and health()==100,info())
    yield from stage.until(lambda:health()<100,.84)
    check('Red opener still connects',health()==70,info())
    yield from approach(0,red=True)
    check('Red weights select the heavy, never a coloured jab',kind()=='Heavy punch' and active()
          and prop('LabAlert')=='Chase',info())
    attempt=prop('AttemptId')
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(.71)
    check('Death cancels chain',prop('AttemptId')==attempt+1 and not active()
          and prop('LabAlert')=='Patrol' and rate()==1 and health()==100,info())


if __name__=='__main__':
    stage.run=run
    stage.start()
