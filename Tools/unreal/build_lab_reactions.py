"""Bake Motion Lab reactions only. The guard faces +Y. No root motion or shared asset edits."""
import math
from pathlib import Path
import random
import struct
import wave as wav
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, FPS, V, Q, axis, pose, world, plant, ramp, write_clip
from build_lab_impacts import RATE, import_sounds

# Pelvis offset, spine pitch, lateral lean, yaw, extra neck pitch and yaw, trailing boot.
# Positive pitch opens the chest. The neck leads, then the shoulder, hip and support leg.
REACTIONS = {
    'Left':  ((-3,-3,-2), .13,-.16,.31, .10,.43,0),
    'Right': (( 3,-3,-2), .13, .16,-.31,.10,-.43,0),
    'Body':  (( 1,-9,-9),-.54, .09,.20,-.17,.10,0),
    'Heavy': ((-5,-17,-8),.42,-.15,.38, .24,.25,25),
    'Lift':  ((-2,-6,.8),.32,-.075,.15,.32,.12,0),
    'Stumble':((3,-10,-10),.44,.12,-.17,.18,-.12,0),
    'Slam':  ((-5,-6,-26),-.46,-.24,.27,-.27,.16,12),
    'Open':  (( 3,-11,-7),.28,.11,-.22,.19,-.08,17),
    'Dizzy': ((0,0,-5),-.16,.0,.0,-.24,.0,0),
}


# Separate clips so old callers and the shared mannequin remain unchanged.
# Local +X is screen right when the sentry faces the player. A left punch
# throws the chin to that side. The boot placement follows the game clock.
BOXING = {
    'BoxJab':    (( 3,-8,-4), .31, .14,-.21, .27,-.26,0),
    'BoxCross':  ((-6,-13,-8),.43,-.23, .36, .30, .38,0),
    'BoxHookL':  (( 6,-10,-3),.49, .30,-.40, .41,-.38,0),
    'BoxHookR':  ((-6,-10,-3),.49,-.30, .40, .41, .38,0),
    'BoxSwingL': ((13,-6,-11),.17, .48,-.74, .14,-.56,0),
    'BoxSwingR': ((-13,-6,-11),.17,-.48,.74, .14, .56,0),
    'BoxDrive':  ((-3,-18,-15),.72,-.20,.31, .29,.16,0),
}


def bake(clip,ready,bones,kind):
    slap=kind=='Slap'
    boxing=kind in BOXING or slap
    if slap:
        # Head first, then the near shoulder folds and the knees give.
        # Keep the stance planted without translating the gameplay capsule.
        offset,pitch,lean,yaw,nod,turn,step=(-18,-10,-14),.22,-.69,1.03,.15,.87,0
    else:
        offset,pitch,lean,yaw,nod,turn,step=(BOXING if boxing else REACTIONS)[kind]
    drive=kind=='BoxDrive'
    hook=kind.startswith('BoxHook')
    swing=slap or kind.startswith('BoxSwing')
    fault=kind=='Dizzy'
    base={b:ready.get_bone_pose(b) for b in bones}
    model={b:world(ready,b) for b in bones}
    tracks={b:([],[],[]) for b in bones}
    frames=90 if fault else FPS
    for f in range(frames+1):
        for b,(p,q,s) in tracks.items():
            p.append(base[b].translation)
            q.append(base[b].rotation)
            s.append(base[b].scale3d)
        if f==0 or (not fault and f==frames):
            continue

        def wave(delay,peak,end):
            return ramp(f,delay,peak)-(0 if fault else ramp(f,end,60))

        head=wave(0,9,17)
        torso=wave(2,17,24)
        hips=wave(6,24,32)
        hands=wave(5,22,27)
        if boxing:
            # At contact (.11) the neck has snapped, while the trailing arms
            # still have to clear the line. The shoulder follows, then the knees.
            # Keep the contact pose near the fist at frame 6.6. Accelerate
            # the neck first, then let the shoulders and hips overtake it.
            head=wave(1,9,15)-.42*ramp(f,16,30)*(1-ramp(f,30,51))
            torso=wave(5,17 if drive else 13,25)-.29*ramp(f,27,41)*(1-ramp(f,41,57))
            hips=wave(6,20,32)
            hands=wave(8,23,32)
            late=ramp(f,18,31)*(1-ramp(f,31,49))
        if slap:
            # Keep contact near the palm at frame 6.6. The head turns before
            # the torso catches it, then the hands trail into a low recovery.
            head=wave(2,9,10)-.74*ramp(f,10,20)*(1-ramp(f,24,53))
            torso=wave(6,15,28)-.17*ramp(f,34,47)*(1-ramp(f,47,59))
            hips=wave(8,21,33)
            hands=wave(8,20,33)
            late=ramp(f,18,31)*(1-ramp(f,33,52))
        drift=math.sin(math.tau*(f-30)/60)*ramp(f,16,30) if fault else 0
        shift=V(*offset)*hips+V(1.4*drift,0,.85*drift)
        if fault:
            # Frame 30 and 90 share a planted, looping sway. The head lags
            # behind the rib cage and shakes twice per weight transfer.
            phase=math.tau*(f-30)/60
            # Hips change support first. Let the chest and finally the loose neck
            # swing through the turn. The slight double dip keeps the knees soft.
            weight=math.sin(phase+.36)*ramp(f,12,30)
            shift=V(7.2*weight,1.1*hips,1.25*hips+.65*drift*drift)
            pitch=-.055+.044*math.cos(phase-.35)
            lean=.22*drift
            yaw=-.19*math.sin(phase-.25)
            turn=.51*math.sin(2*phase-.74)
            nod=-.13+.14*math.cos(2*phase+.15)
        if kind=='Lift':
            # Release the folded torso first, then let the chin lead the lift.
            head=wave(3,13,20)
            torso=wave(6,19,27)
            release=1-ramp(f,3,19)
            shift+=V(0,-4,-6)*release
            shift.z+=2.6*wave(10,22,25)-4.5*wave(26,36,39)
        if boxing:
            # Knees give after the head snap. Roll into the outside hip on
            # a swing. For the hook, extend the legs before settling.
            shift.z-=(11 if drive else 8 if swing or hook else 6)*late
            if swing:
                shift.x+=math.copysign(3.5,lean)*late
            if hook:
                shift.z+=4.2*ramp(f,3,11)*(1-ramp(f,14,24))
                shift.y-=4.5*late
        if kind=='Stumble' or drive:
            shift.x+=5*wave(10,22,24)-6*wave(27,41,42)
            shift.z-=4*wave(34,43,44)
        tracks['pelvis'][0][-1]=base['pelvis'].translation+shift
        hip=axis(0,0,1,yaw*.33*hips)
        tracks['pelvis'][1][-1]=hip*base['pelvis'].rotation
        chest=axis(0,1,0,lean*torso)*axis(1,0,0,pitch*torso)*axis(0,0,1,yaw*torso)
        if drive:
            # Fold on the chest hit and then fling both shoulders back.
            chest=axis(1,0,0,-.38*wave(0,6,7)*(1-ramp(f,7,15)))*chest
        if kind=='Lift':
            chest=axis(1,0,0,-.36*release)*chest
        prev=hip
        for i,b in enumerate(BONES[2:],1):
            rot=hip.slerp_quat(chest,i/5)
            tracks[b][1][-1]=(model[BONES[i]].rotation.inversed()*prev.inversed()*rot*model[b].rotation).normalized()
            prev=rot
        neck=axis(0,0,1,turn*head)*axis(1,0,0,nod*head+.05*drift)*axis(0,1,0,lean*.7*head)
        if kind=='Lift':
            neck=axis(1,0,0,-.09*release)*neck
        if fault:
            neck=axis(0,1,0,.16*head*math.sin(phase-.7))*neck
        q=model['spine_05'].rotation
        tracks['neck_01'][1][-1]=(q.inversed()*neck*q*base['neck_01'].rotation).normalized()
        for side,d in [('l',1),('r',-1)]:
            foot=model['foot_'+side]
            weight=wave(0,7,56) if boxing else wave(0,9,45)
            travel=wave(5,24,34) if d<0 and step else 0
            boot=foot.translation+V(0,-step*travel,6*math.sin(math.pi*travel))
            if slap:
                # Match the 16 cm lateral, 18 cm retreat in MotionLabSentry.
                # Step out with the trailing-side foot, then bring the other in.
                frac=(f/FPS-.11)/.89
                stride=ramp(frac,.015,.47) if d<0 else ramp(frac,.38,.86)
                boot=foot.translation+V(16,18,0)*(ramp(frac,0,.82)-stride)+V(0,0,6*math.sin(math.pi*stride))
            if kind=='Stumble' or drive:
                # Counter the runtime root displacement while each boot bears weight.
                phase=(f/FPS-.11)/.89
                travel=ramp(phase,.015,.51) if d<0 else ramp(phase,.36,.88)
                boot=foot.translation+V(0,60*(ramp(phase,0,.82)-travel),9*math.sin(math.pi*travel))
            plant(tracks,['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side],
                  boot,V(d*.32,1,0),weight,foot.rotation)
            target={
                'Body':V(9*d,26,116+5*d),
                'Lift':V(37*d,21,106+5*d),
                'Stumble':V(53*d,15,120-9*d),
                'Heavy':V(44*d,17,126+9*d),
                'Open':V(55*d,9,145-7*d),
                'Slam':V(39*d,36,93+9*d),
                'Dizzy':V(35*d+13*drift,16+9*d*drift,88+4*d+9*d*drift)
            }.get(kind,V(28*d,24,134+35*d*lean))
            if boxing:
                push=1 if lean>0 else -1
                trailing=d!=push
                if swing:
                    target=V(53*d-14*push,14,91 if trailing else 140)
                    if slap:
                        target=V(51,6,100) if trailing else V(-42,22,119)
                elif hook:
                    target=V(46*d-9*push,16,99 if trailing else 120)
                elif drive:
                    target=V(64*d,-1,124+18*d)
                else:
                    target=V((42 if kind=='BoxCross' else 34)*d,19,114 if trailing else 140)
                # Hands trail the turning rib cage, then drop as the legs absorb the blow.
                target+=V(6*push*late,9*late,-(23 if drive else 15)*late)
            chain=BONES+[part+'_'+side for part in ('clavicle','upperarm','lowerarm','hand')]
            plant(tracks,chain,target+shift,V(.9*d,.10,-1),hands)
    # Separate packages keep the previous seven clips available to a running PIE.
    name='AS_LabReact'+('Snap'+kind[3:] if kind in BOXING else kind)
    if fault: name+='Sway'
    if slap: name+='Step'
    anim=write_clip(name,clip,tracks,frames)
    ref=world(ready,'head').translation
    hit=pose(anim,.45)
    delta=world(hit,'head').translation-ref
    assert world(hit,'root').translation.length()<1,kind
    if not fault: assert delta.length()>5,kind
    assert abs(world(hit,'foot_l').translation.z-world(ready,'foot_l').translation.z)<(7 if slap else 2),kind
    if fault:
        samples=[pose(anim,.5+i/12) for i in range(13)]
        heads=[world(p,'head').translation for p in samples]
        assert (heads[0]-heads[-1]).length()<1 and min(h.z for h in heads)>145,heads
        assert max(h.x for h in heads)-min(h.x for h in heads)>36,heads
        for p in samples:
            for foot in ('foot_l','foot_r'):
                assert (world(p,foot).translation-world(ready,foot).translation).length()<2
        u.log('LAB_DIZZY '+str(heads))
    if not fault:
        assert (world(pose(anim,1.),'head').translation-ref).length()<1,kind
    if boxing:
        peak=world(pose(anim,.26),'head').translation-ref
        u.log('BOX_PEAK '+kind+' '+str(peak))
        if slap:
            normal=pose(u.load_asset('/Game/OFFAIR/MotionLab/AS_LabReactSnapSwingR'),.26)
            old=world(normal,'head').translation-ref
            u.log(f'LAB_SLAP head at 26% old={old} new={peak}')
            assert peak.x<old.x-8,(peak,old)
        if swing or hook:
            assert peak.x*(1 if lean>0 else -1)>(31 if swing else 18),(kind,peak)
        if not swing:
            limit=42 if drive else 20 if kind=='BoxJab' else 29
            assert peak.y < -limit,(kind,peak)
        for t in (.11,.26,.42,.67,.85):
            frame=pose(anim,t)
            assert world(frame,'root').translation.length()<1,(kind,t)
            for foot in ('foot_l','foot_r'):
                dz=world(frame,foot).translation.z-world(ready,foot).translation.z
                assert -2<dz<(12 if drive else 7 if slap else 3),(kind,t,foot,dz)
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_REACT '+name+' head delta '+str(delta))


# Tune the plate modes separately from the motor and secondary latch noises.
# Pitch glides in cycles/sec, click and tail timings in seconds.
def shell(seed,hz,decay,seconds,rings,latches,servo):
    rng=random.Random(seed)
    n=round(RATE*seconds)
    out=[]
    slow=fast=0.
    for i in range(n):
        t=i/RATE
        x=rng.uniform(-1,1)
        slow+=.065*(x-slow)
        fast+=.65*(x-fast)
        v=0.
        for at,weight in latches:
            a=t-at
            if a<0: continue
            def tone(cycles):
                return math.sin(math.tau*cycles)
            attack=min(1,a*5500)
            ping=sum(g*tone(f*a)*math.exp(-a/tau) for f,g,tau in rings)
            transient=(fast-slow)*1.4*math.exp(-a/.008)+2*slow*math.exp(-a/.048)
            bass=tone(hz*a+.84*(1-math.exp(-a/.009)))*math.exp(-a/decay)
            v+=weight*attack*(ping+transient+bass)
        if servo and t>.035:
            a=t-.035
            w=math.sin(math.pi*a/(seconds-.035))**2
            v+=.32*w*(math.sin(math.tau*(servo*a-.30*servo*a*a/seconds))+.62*slow)*(1+.45*math.sin(73*t))
        out.append(math.tanh(v)*min(1,(n-i-1)/850))
    scale=27400/max(map(abs,out))
    return struct.pack('<%dh'%n,*(round(scale*v) for v in out))


def build():
    clip=u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/Attack/MM_Attack_01')
    ready=pose(clip,0)
    bones=[str(b) for b in ready.get_bone_names() if not str(b).startswith(
        ('ik_','VB ','weapon_','interaction','center_of_mass'))]
    if '-labcombatposes' in u.SystemLibrary.get_command_line().lower().split():
        for kind in ('Dizzy','Slap'):
            bake(clip,ready,bones,kind)
        return
    if '-labdizzyonly' in u.SystemLibrary.get_command_line().lower().split():
        bake(clip,ready,bones,'Dizzy')
        return
    flags=u.SystemLibrary.get_command_line().lower().split()
    if '-labslaponly' in flags or '-labslapsoundonly' in flags:
        if '-labslapsoundonly' not in flags:
            bake(clip,ready,bones,'Slap')
        source=Path(__file__).resolve().parents[1]/'audio/MotionLab/S_LabSlapHeavy.wav'
        with wav.open(str(source),'rb') as stream:
            assert (stream.getnchannels(),stream.getsampwidth(),stream.getframerate())==(1,2,RATE)
            import_sounds({'S_LabSlapHeavy':stream.readframes(stream.getnframes())})
        u.log('LAB_SLAP saved')
        return
    # -LabBoxOnly writes only the seven isolated skeletal clips. No map or audio.
    if '-labboxonly' in u.SystemLibrary.get_command_line().lower().split():
        for kind in BOXING:
            bake(clip,ready,bones,kind)
        u.log('LAB_BOX saved')
        return
    combo_only='-labcomboonly' in u.SystemLibrary.get_command_line().lower().split()
    for kind in (('Lift','Stumble') if combo_only else REACTIONS):
        bake(clip,ready,bones,kind)
    ceramic=[(715,.28,.056),(1619,.36,.08),(2661,.21,.035),(4176,.15,.025)]
    plate=[(180,.39,.095),(365,.26,.071),(878,.21,.062),(2239,.19,.033)]
    import_sounds({
        'S_LabReactLift':shell(347,92,.067,.35,ceramic+[(343,.41,.04)],[(0,1),(.024,.31),(.095,.14)],695),
        'S_LabReactPalm':shell(348,61,.114,.57,plate+[(117,.38,.077),(1855,.20,.031)],
                               [(0,1),(.041,.43),(.112,.21),(.194,.12)],401)
    })
    u.log('LAB_COMBO saved')
    if combo_only: return
    import_sounds({
        'S_LabReactHead':shell(332,113,.042,.32,ceramic,[(0,1),(.037,.19)],964),
        'S_LabReactBody':shell(333,84,.071,.36,plate,[(0,1),(.056,.23)],306),
        'S_LabReactHeavy':shell(334,63,.103,.50,plate+ceramic,[(0,1),(.033,.41),(.104,.19)],522),
        'S_LabReactBlock':shell(335,145,.03,.23,ceramic,[(0,1),(.019,.56)],0),
        'S_LabReactFault':shell(336,80,.057,.91,plate,[(0,.35),(.138,.29),(.38,.19),(.45,.23)],421)
    })


if __name__=='__main__':
    build()
