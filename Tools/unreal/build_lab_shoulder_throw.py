"""Bake the isolated guard's shoulder throw over the near shoulder and onto the back."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, FPS, V, axis, pose, world, plant, ramp, write_clip

NAME = 'AS_LabShoulderPivot'
LAND, REST = 63, 162
HITS = (84,89,95,100,106,111,116,122,127,133,146)


def build():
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

    # +Y leads past the player. The right shoulder takes the weight, with
    # the captured arm across the picture. Pitch about the lane rather than
    # the turning pelvis so the head never swings away from the grip.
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
    # Pelvis, turn into the grip, forward pitch and side tilt in degrees.
    # A step, a short compressive hold, then a much faster diagonal roll.
    roll_keys=[
        (0,start.x,start.y,start.z,0,0,0),
        (8,3,9,91,7,-4,0),
        (14,10,26,87,24,-9,-4),
        (21,29,59,84,53,-7,-11),
        (27,39,89,85,91,9,-15),
        (33,38,108,84,122,36,-16),
        (36,35,110,86,135,50,-14),
        (40,32,106,104,154,63,-10),
        (45,30,95,141,169,87,-4),
        (48,26,78,159,178,118,-6),
        (51,16,51,166,185,153,-13),
        (54,7,17,151,188,194,-15),
        (58,1,-34,106,186,234,-11),
        (61,0,-65,55,182,257,-5),
        (LAND,0,-77,finish.z,180,270,0)]
    wrist_keys=[(0,23,23,134),(8,16,45,140),(13,2,58,140),
                (19,-8,67,130),(23,-9,60,121),(28,-8,44,113),(35,-10,26,108),
                (41,-12,18,112),(47,-18,10,109),(51,-22,3,95),
                (56,-26,-13,75),(60,-33,-37,47),(63,-36,-62,22)]
    for f in range(REST+1):
        for b,(p,q,s) in curves.items():
            p.append(base[b].translation)
            q.append(base[b].rotation)
            s.append(base[b].scale3d)
        x,y,z,yaw,pitch,lean=path(f,roll_keys)
        tuck=ramp(f,22,37)-ramp(f,47,62)
        recoil=ramp(f,LAND,66)-ramp(f,66,73)
        spread=ramp(f,8,36)
        # Grounded recoil peaks in the frame following each hit. No accumulated rotation.
        knock=twist=0
        for i,h in enumerate(HITS):
            hard=i==10
            amount=ramp(f,h-1,h+1)-ramp(f,h+1,h+(12 if hard else 4))
            knock+=amount*(1.85 if hard else 1)
            twist+=amount*(-1 if i%2 else 1)
        curves['pelvis'][0][-1]=V(x,y,z+5*recoil)
        delta=(axis(0,1,0,math.radians(lean))*axis(1,0,0,math.radians(pitch))*
               axis(0,0,1,math.radians(yaw)))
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
            # Keep the trailing knee folded as the other leg clears.
            knee=ramp(f,33+d*3,46+d*3)-ramp(f,51+d*3,LAND)
            flex('thigh'+s,axis(1,0,0,(.94+.17*d)*knee))
            flex('calf'+s,axis(1,0,0,-(1.25+.23*d)*knee))
            flex('upperarm'+s,axis(0,1,0,-d*(.31*tuck+.15*recoil+.044*knock)))
            if 0<f<44:
                foot=model['foot'+s]
                step=ramp(f,4,23) if d>0 else ramp(f,10,31)
                end_step=V(33,116,9) if d>0 else V(55,113,9)
                goal=foot.translation+(end_step-foot.translation)*step+V(0,0,13*math.sin(step*math.pi))
                swivel=axis(0,0,1,math.radians(69 if d>0 else 111)*step)
                plant(curves,['root','pelvis','thigh'+s,'calf'+s,'foot'+s],
                      goal,axis(0,0,1,math.radians(yaw)).rotate_vector(V(.34*d,1,0)),
                      1-ramp(f,33+d*2,42+d*2),swivel*foot.rotation)
        if 0<f<LAND:
            arm=BONES+[b+'_l' for b in ('clavicle','upperarm','lowerarm','hand')]
            # Keep the elbow outside the chest during entry. Carry it below
            # the wrist, then straighten across the loaded shoulder.
            scoop=ramp(f,8,17)-ramp(f,18,26)
            plant(curves,arm,V(*path(f,wrist_keys)),V(.58,.18+.85*scoop,-1),
                  ramp(f,0,8)-ramp(f,58,LAND))
            free=BONES+[b+'_r' for b in ('clavicle','upperarm','lowerarm','hand')]
            target=path(f,[(0,-18,25,136),(10,-18,28,134),(22,11,34,109),
                           (32,49,43,98),(42,60,27,101),(51,56,12,79),
                           (59,57,-26,34),(63,42,-67,16)])
            plant(curves,free,V(*target),V(.78,.83,-.28),ramp(f,0,12)-ramp(f,59,LAND))

    anim=write_clip(NAME,source,curves,REST)
    def p(f,b): return world(pose(anim,f/FPS),b).translation
    for b in ('head','pelvis','hand_l','hand_r','foot_l','foot_r'):
        assert (p(0,b)-world(ready,b).translation).length()<1,b
        final=V(0,-77,finish.z)+axis(0,0,1,-math.pi).rotate_vector(world(flat,b).translation-finish)
        assert (p(REST,b)-final).length()<1.2,b
    for f in [0,8,13,19,25,31,36,42,47,51,55,59,62,63,73]:
        u.log('LAB_CAST '+str(f)+' '+str({b:tuple(round(v) for v in (p(f,b).x,p(f,b).y,p(f,b).z))
            for b in ('head','upperarm_l','lowerarm_l','pelvis','hand_l','foot_l','foot_r')}))
    assert p(19,'hand_l').y>p(19,'pelvis').y+12
    assert p(19,'lowerarm_l').y>p(19,'pelvis').y+20
    assert (p(28,'foot_l')-p(23,'foot_l')).length()<2
    assert (p(34,'foot_l')-p(31,'foot_l')).length()<2
    assert p(36,'pelvis').y>90 and p(42,'head').y<p(42,'pelvis').y-40
    assert all(p(f+1,'pelvis').y<p(f,'pelvis').y for f in range(36,LAND))
    assert p(51,'pelvis').z>p(51,'head').z+40
    assert min(p(51,b).z for b in ('foot_l','foot_r'))>p(51,'pelvis').z+28
    assert min(p(i,'head').z for i in range(LAND))>14
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_HAMMER saved '+NAME)


if __name__=='__main__':
    build()
