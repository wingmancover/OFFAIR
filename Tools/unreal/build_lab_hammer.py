"""Bake the lab-only clasped hammer and shoulder throw. No other packages are saved."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, FPS, V, axis, axes, pose, world, plant, ramp, write_clip
from build_lab_knee_buckle import aim, unit

NAME = 'AS_LabOverheadDrive'
# 0..89 attack, 90 repeats contact. All reaction times below are relative to 90.
CONTACT, START, LAND, REST = 54, 90, 51, 150
SHORT = 'AS_LabOverheadShort'
HITS = (72,77,83,88,94,99,104,110,115,121,134)


def build(compact=False):
    source=u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/Attack/MM_Attack_01')
    ground=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabUppercutRoll')
    ready=pose(source,0)
    flat=pose(ground,.8)
    bones=[str(b) for b in ready.get_bone_names() if not str(b).startswith(
        ('ik_','VB ','weapon_','interaction','center_of_mass'))]
    curves={b:([],[],[]) for b in bones}
    base={b:ready.get_bone_pose(b) for b in bones}
    end={b:flat.get_bone_pose(b) for b in bones}
    model={b:world(ready,b) for b in bones}
    def rot(b): return curves[b][1][-1]
    def turn(b,q): curves[b][1][-1]=q.normalized()
    def init():
        for b,(p,q,s) in curves.items():
            p.append(base[b].translation)
            q.append(base[b].rotation)
            s.append(base[b].scale3d)
    def clasp(side,d,pitch,w):
        # The two index-to-pinky rows line up a half finger apart. Each
        # knuckle chain wraps inwards and back over the opposing hand.
        h='hand_'+side
        centre=model[h].translation
        fingers=('index','middle','ring','pinky')
        def digit(name,j): return f'{name}_0{j}_{side}'
        row=[model[digit(n,1)].translation-centre for n in fingers]
        forward=unit(V(-d*.12,math.sin(pitch),math.cos(pitch)))
        edge=V(0,-math.cos(pitch),math.sin(pitch))
        across=V(-d,0,0)
        local=model[h].rotation.inversed()
        q=axes(model[h].rotation,local.rotate_vector(row[1]),local.rotate_vector(row[0]-row[3]),forward,edge)
        for i,name in enumerate(fingers):
            # Explicit finger directions on the clenched pose, preserving bone lengths.
            parent=q*model[h].rotation.inversed()*model[name+'_metacarpal_'+side].rotation
            for j,angle in enumerate((1.02,1.67,2.40),1):
                b=digit(name,j)
                tip=base[digit(name,min(3,j+1))].translation
                target=forward*math.cos(angle)+across*math.sin(angle)+edge*(.12*d+.035*(i-1.5))
                neutral=parent*base[b].rotation
                dest=aim(neutral.rotate_vector(tip),target)*neutral
                turn(b,base[b].rotation.slerp_quat(parent.inversed()*dest,w))
                parent=dest
        thumb=digit('thumb',1)
        parent=q*base[thumb].rotation
        fold=aim(parent.rotate_vector(base[digit('thumb',2)].translation),forward*.67+across*.65+edge*.32)
        turn(thumb,base[thumb].rotation.slerp_quat(q.inversed()*fold*parent,w))
        return q

    # Frame 12 locks the hands together. The sternum opens before the
    # weight moves forward and the front boot takes the downswing.
    for f in range(START):
        init()
        fold=ramp(f,0,12)-ramp(f,62,84)
        raise_up=ramp(f,12,38)-ramp(f,42,54)
        hit=ramp(f,42,54)-ramp(f,60,84)
        step=ramp(f,35,53)-ramp(f,64,87)
        settle=ramp(f,0,10)-ramp(f,77,89)
        shift=V(0,-4*raise_up+(7 if compact else 18)*hit,8*raise_up-8*hit-3*fold)
        curves['pelvis'][0][-1]=base['pelvis'].translation+shift
        lean=.20*raise_up-(.18 if compact else .34)*hit
        hips=axis(1,0,0,lean*.35)
        turn('pelvis',hips*base['pelvis'].rotation)
        prev=hips
        for i,b in enumerate(BONES[2:],1):
            q=axis(1,0,0,lean*(.35+.65*i/5))
            turn(b,model[BONES[i]].rotation.inversed()*prev.inversed()*q*model[b].rotation)
            prev=q
        neck=model['spine_05'].rotation
        turn('neck_01',neck.inversed()*axis(1,0,0,-lean*.83)*neck*base['neck_01'].rotation)
        # Limit the common palm centre to the intersection of both reach
        # spheres. Clamping each arm independently would part the hands.
        # Drive the clasp out in front of the helmet before dropping it.
        # The hands move first, the torso follows and the elbows stay wide.
        drive=ramp(f,40,51)-ramp(f,61,82)
        lifted=ramp(f,12,38)-ramp(f,40,51)
        arc=4*lifted*(1-lifted)
        pitch=.13-.43*lifted+1.39*drive
        hands=V(0,41-34*lifted+15*arc+(12 if compact else 40)*drive,139+50*raise_up+8*hit+5*arc)
        gap=V(4.1,-.77*math.cos(pitch),.77*math.sin(pitch))
        for side,d in (('l',1),('r',-1)):
            # Elevate both shoulders with the overhead wind-up. Do not stretch the elbows.
            shoulder='clavicle_'+side
            shrug=axis(0,1,0,-d*.65*raise_up)
            turn(shoulder,neck.inversed()*shrug*neck*base[shoulder].rotation)
            centre=V(0,0,0)
            basis=base['root'].rotation
            for b in BONES[1:]+['clavicle_'+side,'upperarm_'+side]:
                centre=centre+basis.rotate_vector(curves[b][0][-1])
                basis=basis*rot(b)
            delta=hands+gap*d-centre
            reach=sum(base[b+side].translation.length() for b in ('lowerarm_','hand_'))-2.2-3.6*raise_up
            if delta.length()>reach: hands=centre+unit(delta)*reach-gap*d
        for side,d in (('l',1),('r',-1)):
            foot=model['foot_'+side]
            advance=step if d<0 else 0
            leg=['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side]
            stride=32-12*hit if compact else 32
            plant(curves,leg,foot.translation+V(0,stride*advance,8*math.sin(math.pi*advance)),
                  V(.21*d,1,0),settle,foot.rotation)
            # Pass in front of the face on the way up and arc out on release.
            target=hands+gap*d
            arm=BONES+[b+'_'+side for b in ('clavicle','upperarm','lowerarm','hand')]
            q=clasp(side,d,pitch,fold)
            plant(curves,arm,target,V(1.4*d,.9*lifted,-.48),fold,q)

    if compact:
        # The short release uses the very same lift. Branch after frame 40.
        for track in curves.values():
            for keys in track: keys.append(keys[-1])
        anim=write_clip(SHORT,source,curves,START)
        normal=u.load_asset('/Game/OFFAIR/MotionLab/'+NAME)
        at=lambda seq,f,b:world(pose(seq,f/FPS),b).translation
        for b in ('head','pelvis','hand_l','hand_r','foot_l','foot_r'):
            assert (at(anim,40,b)-at(normal,40,b)).length()<1,b
        assert at(anim,CONTACT,'middle_01_r').y<65
        assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
        u.log('LAB_HAMMER saved '+SHORT)
        return

    # Continue from the exact parry pose. Tuck at the waist, load the
    # shoulder, carry the legs overhead and finish on the existing roll's back pose.
    for f in range(REST+1):
        for p,q,s in curves.values():
            p.append(p[CONTACT])
            q.append(q[CONTACT])
            s.append(s[CONTACT])
        lift=ramp(f,8,31)
        slam=ramp(f,32,LAND)
        flip=ramp(f,11,LAND)
        side=ramp(f,1,24)-ramp(f,26,LAND)
        tuck=ramp(f,4,27)-ramp(f,29,50)
        recoil=ramp(f,51,54)-ramp(f,54,61)
        spread=ramp(f,12,46)
        # Grounded recoil peaks in the frame following each hit. No accumulated rotation.
        knock=twist=0
        for i,h in enumerate(HITS):
            hard=i==10
            amount=ramp(f,h-1,h+1)-ramp(f,h+1,h+(12 if hard else 4))
            knock+=amount*(1.85 if hard else 1)
            twist+=amount*(-1 if i%2 else 1)
        pelvis=curves['pelvis'][0]
        start=pelvis[CONTACT]
        finish=end['pelvis'].translation
        pelvis[-1]=start+(finish-start)*slam+V(36*side,44*side,
            (117*lift-12*tuck)*(1-slam)+5*recoil)
        # Take the long arc, never slerp the 270 degree throw through a backwards fall.
        delta=axis(0,0,1,-.62*side)*axis(0,1,0,.38*tuck)*axis(1,0,0,-1.5*math.pi*flip)
        turn('pelvis',delta*rot('pelvis').slerp_quat(axis(1,0,0,-math.pi/2)*end['pelvis'].rotation,flip))
        for b,(_,r,_) in curves.items():
            if b=='pelvis': continue
            w=ramp(f,15,51) if b.startswith(('thigh','calf','foot')) else spread
            curves[b][0][-1]=curves[b][0][CONTACT]+(end[b].translation-curves[b][0][CONTACT])*w
            turn(b,r[CONTACT].slerp_quat(end[b].rotation,w))
        def flex(b,q):
            m=model[b].rotation
            turn(b,rot(b)*m.inversed()*q*m)
        flex('spine_01',axis(1,0,0,-.37*tuck-.13*recoil+.032*knock))
        flex('spine_03',axis(1,0,0,-.24*tuck+.055*knock))
        flex('neck_01',axis(0,0,1,.34*twist)*axis(1,0,0,-.23*knock-.20*recoil))
        for d,s in ((1,'_l'),(-1,'_r')):
            knee=ramp(f,11+d*3,30+d*3)-ramp(f,32+d*3,50)
            flex('thigh'+s,axis(1,0,0,.86*knee))
            flex('calf'+s,axis(1,0,0,-1.19*knee))
            flex('upperarm'+s,axis(0,1,0,-d*(.68*tuck+.15*recoil+.044*knock)))

    anim=write_clip(NAME,source,curves,START+REST)
    def p(frame,b): return world(pose(anim,frame/FPS),b).translation
    xyz=lambda v:(v.x,v.y,v.z)
    # Proximity alone permits two separated fists. The distal knuckles must
    # cross to the far side of the opposite palm throughout the swing.
    for f in (12,24,40,47,54,60):
        proximal=p(f,'middle_01_l')-p(f,'middle_01_r')
        distal=p(f,'middle_03_l')-p(f,'middle_03_r')
        assert proximal.dot(distal)<0 and proximal.length()<7,(f,proximal,distal)
    for f in (12,24,40,47,54,90,114,122,132,141,149,162,225,240):
        points=[tuple(round(v,1) for v in xyz(p(f,b))) for b in ('hand_l','hand_r','head','pelvis','foot_l')]
        u.log('LAB_HAMMER '+str((f,points)))
    for b in ('head','pelvis','hand_l','hand_r','foot_l','foot_r'):
        assert (p(54,b)-p(90,b)).length()<1,b
        assert (p(240,b)-world(flat,b).translation).length()<1.2,b
    for f in range(12,62):
        assert (p(f,'hand_r')-p(f,'hand_l')).length()<10,(f,p(f,'hand_r'),p(f,'hand_l'))
    assert p(40,'hand_r').z>p(40,'head').z+30 and p(122,'pelvis').z>168
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_HAMMER saved '+NAME)


if __name__=='__main__':
    build()
    build(compact=True)
