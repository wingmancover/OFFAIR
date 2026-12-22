"""Bake the isolated guard's shoulder throw over the near shoulder and onto the back."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, FPS, V, axis, pose, world, plant, ramp, write_clip

NAME = 'AS_LabForwardCast'
LAND, REST = 63, 162
HITS = (84,89,95,100,106,111,116,122,127,133,146)


def build():
    source=u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/Attack/MM_Attack_01')
    ground=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabUppercutRoll')
    hammer=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabRedHammer')
    contact=pose(hammer,.90)
    ready=pose(source,0)
    flat=pose(ground,.8)
    bones=[str(b) for b in ready.get_bone_names() if not str(b).startswith(
        ('ik_','VB ','weapon_','interaction','center_of_mass'))]
    curves={b:([],[],[]) for b in bones}
    base={b:contact.get_bone_pose(b) for b in bones}
    end={b:flat.get_bone_pose(b) for b in bones}
    model={b:world(ready,b) for b in bones}
    def rot(b): return curves[b][1][-1]
    def turn(b,q): curves[b][1][-1]=q.normalized()

    # +Y runs back past the player. Slip inside the leading arm, load the
    # guard behind the right shoulder and pitch down the original sightline (-Y).
    # Once loaded, yaw is fixed. A trailing boot crosses the shoulder last.
    def path(f,keys):
        # Cubic Hermite through the poses with a hard stop at impact.
        for i,(a,b) in enumerate(zip(keys,keys[1:])):
            if f>b[0]: continue
            before=keys[max(i-1,0)]
            after=keys[min(i+2,len(keys)-1)]
            dt=b[0]-a[0]
            t=(f-a[0])/dt
            def value(j):
                a1=(b[j]-before[j])*dt/(b[0]-before[0]) if i else 0.
                b1=(after[j]-a[j])*dt/(after[0]-a[0])
                return a[j]+(b[j]-a[j])*t*t*(3-2*t)+t*(1-t)*((1-t)*a1-t*b1)
            return tuple(value(j) for j in range(1,len(a)))
        return keys[-1][1:]

    start=base['pelvis'].translation
    finish=end['pelvis'].translation
    roll_keys=[
        (0,start.x,start.y,start.z,0,0),
        (7,9,33,80,-12,-8),
        (13,28,54,87,-36,-9),
        (19,44,78,89,-82,-10),
        (25,46,99,87,-132,-18),
        (31,36,111,91,-171,-39),
        (36,29,110,105,-180,-57),
        (42,25,99,133,-180,-82),
        (47,21,79,162,-180,-111),
        (51,16,51,171,-180,-143),
        (55,10,5,148,-180,-191),
        (59,4,-43,95,-180,-231),
        (62,1,-71,40,-180,-259),
        (LAND,0,-77,finish.z,-180,-270)]
    wrist_keys=[(0,4,67,160),(7,18,72,141),(15,26,64,117),
                (25,17,43,108),(35,6,24,111),(42,5,12,116),
                (49,-1,-7,90),(57,-12,-21,49)]
    for f in range(REST+1):
        for b,(p,q,s) in curves.items():
            p.append(base[b].translation)
            q.append(base[b].rotation)
            s.append(base[b].scale3d)
        x,y,z,yaw,pitch=path(f,roll_keys)
        tuck=ramp(f,22,37)-ramp(f,50,62)
        recoil=ramp(f,LAND,66)-ramp(f,66,73)
        spread=ramp(f,2,34)
        # Grounded recoil peaks in the frame following each hit. No accumulated rotation.
        knock=twist=0
        for i,h in enumerate(HITS):
            hard=i==10
            amount=ramp(f,h-1,h+1)-ramp(f,h+1,h+(12 if hard else 4))
            knock+=amount*(1.85 if hard else 1)
            twist+=amount*(-1 if i%2 else 1)
        curves['pelvis'][0][-1]=V(x,y,z+5*recoil)
        delta=axis(0,0,1,math.radians(yaw))*axis(1,0,0,math.radians(pitch))
        upright=axis(1,0,0,-math.pi/2)*end['pelvis'].rotation
        turn('pelvis',delta*rot('pelvis').slerp_quat(upright,spread))
        for b,(_,r,_) in curves.items():
            if b=='pelvis': continue
            w=ramp(f,23,LAND) if b.startswith(('thigh','calf','foot')) else spread
            curves[b][0][-1]=base[b].translation+(end[b].translation-base[b].translation)*w
            turn(b,base[b].rotation.slerp_quat(end[b].rotation,w))
        def flex(b,q):
            m=model[b].rotation
            turn(b,rot(b)*m.inversed()*q*m)
        flex('spine_01',axis(1,0,0,-.20*tuck-.13*recoil+.032*knock))
        flex('spine_03',axis(1,0,0,-.12*tuck+.055*knock))
        flex('neck_01',axis(0,0,1,.34*twist)*axis(1,0,0,-.32*tuck-.23*knock-.20*recoil))
        for d,s in ((1,'_l'),(-1,'_r')):
            knee=ramp(f,29+d*2,46+d*2)-ramp(f,51+d*2,LAND)
            flex('thigh'+s,axis(1,0,0,.85*knee))
            flex('calf'+s,axis(1,0,0,-1.32*knee))
            flex('upperarm'+s,axis(0,1,0,-d*(.31*tuck+.15*recoil+.044*knock)))
            if 0<f<40:
                foot=world(contact,'foot'+s)
                # The lead boot takes a recovery step past the player's right foot.
                step=ramp(f,1,17) if d>0 else ramp(f,8,27)
                end_step=V(54,84,9) if d>0 else V(46,117,9)
                goal=foot.translation+(end_step-foot.translation)*step+V(0,0,16*math.sin(step*math.pi))
                twist=axis(0,0,1,math.radians(-96 if d>0 else -162)*step)
                plant(curves,['root','pelvis','thigh'+s,'calf'+s,'foot'+s],
                      goal,axis(0,0,1,math.radians(yaw)).rotate_vector(V(.25*d,1,0)),
                      1-ramp(f,24-d*3,36-d*3),twist*foot.rotation)
        if 0<f<58:
            arm=BONES+[b+'_l' for b in ('clavicle','upperarm','lowerarm','hand')]
            plant(curves,arm,V(*path(f,wrist_keys)),V(.48,.25,-1),
                  ramp(f,0,7)-ramp(f,49,58))
            free=BONES+[b+'_r' for b in ('clavicle','upperarm','lowerarm','hand')]
            target=path(f,[(0,-4,67,160),(10,17,67,132),(21,70,67,126),
                           (32,80,44,113),(45,74,16,97),(56,54,-15,52)])
            plant(curves,free,V(*target),V(.2,1,-.6),ramp(f,0,12)-ramp(f,48,58))

    anim=write_clip(NAME,source,curves,REST)
    def p(f,b): return world(pose(anim,f/FPS),b).translation
    for b in ('head','pelvis','hand_l','hand_r','foot_l','foot_r'):
        assert (p(0,b)-world(contact,b).translation).length()<1,b
        final=V(0,-77,finish.z)+axis(0,0,1,-math.pi).rotate_vector(world(flat,b).translation-finish)
        assert (p(REST,b)-final).length()<1.2,b
    for f in [0,12,19,25,31,36,42,47,51,55,59,62,63,73]:
        u.log('LAB_CAST '+str(f)+' '+str({b:tuple(round(v) for v in (p(f,b).x,p(f,b).y,p(f,b).z))
            for b in ('head','upperarm_l','pelvis','hand_l','foot_l','foot_r')}))
    assert p(36,'pelvis').y>90 and p(42,'head').y<p(42,'pelvis').y-40
    assert all(p(f+1,'pelvis').y<p(f,'pelvis').y for f in range(36,LAND))
    assert p(51,'pelvis').z>p(51,'head').z+40
    assert min(p(51,b).z for b in ('foot_l','foot_r'))>p(51,'pelvis').z+28
    assert min(p(i,'head').z for i in range(LAND))>14
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_HAMMER saved '+NAME)


if __name__=='__main__':
    build()
