"""Bake the isolated guard's shoulder throw from the existing two-hand parry pose."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, FPS, V, axis, pose, world, plant, ramp, write_clip

NAME = 'AS_LabShoulderThrow'
LAND, REST = 51, 150
HITS = (72,77,83,88,94,99,104,110,115,121,134)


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

    # Load the right shoulder before the feet leave the ground. The pelvis
    # travels across the shoulder. X is screen-right, Y is toward the player.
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
        (0,start.x,start.y,start.z,0,0,0),
        (9,5,25,71,-.055,.14,-.03),
        (17,22,21,81,-.38,.14,-.07),
        (24,39,12,102,-1.03,-.02,-.12),
        (31,50,-7,125,-1.60,.22,.23),
        (37,43,-24,116,-1.89,.40,.62),
        (43,23,-34,89,-1.42,.20,1.17),
        (48,6,-34,51,-.47,.02,1.47),
        (LAND,finish.x,finish.y,finish.z,0,0,math.pi/2)]
    wrist_keys=[(0,-4,67,160),(9,-17,65,133),(17,-30,55,110),
                (26,-37,38,88),(34,-47,12,69),(42,-51,-14,36)]
    for f in range(REST+1):
        for b,(p,q,s) in curves.items():
            p.append(base[b].translation)
            q.append(base[b].rotation)
            s.append(base[b].scale3d)
        x,y,z,bank,yaw,pitch=path(f,roll_keys)
        tuck=ramp(f,4,21)-ramp(f,28,44)
        recoil=ramp(f,LAND,54)-ramp(f,54,61)
        spread=ramp(f,10,47)
        # Grounded recoil peaks in the frame following each hit. No accumulated rotation.
        knock=twist=0
        for i,h in enumerate(HITS):
            hard=i==10
            amount=ramp(f,h-1,h+1)-ramp(f,h+1,h+(12 if hard else 4))
            knock+=amount*(1.85 if hard else 1)
            twist+=amount*(-1 if i%2 else 1)
        curves['pelvis'][0][-1]=V(x,y,z+5*recoil)
        delta=axis(0,0,1,yaw)*axis(0,1,0,bank)*axis(1,0,0,pitch)
        upright=axis(1,0,0,-math.pi/2)*end['pelvis'].rotation
        turn('pelvis',delta*rot('pelvis').slerp_quat(upright,spread))
        for b,(_,r,_) in curves.items():
            if b=='pelvis': continue
            w=ramp(f,15,51) if b.startswith(('thigh','calf','foot')) else spread
            curves[b][0][-1]=base[b].translation+(end[b].translation-base[b].translation)*w
            turn(b,base[b].rotation.slerp_quat(end[b].rotation,w))
        def flex(b,q):
            m=model[b].rotation
            turn(b,rot(b)*m.inversed()*q*m)
        flex('spine_01',axis(1,0,0,-.10*tuck-.13*recoil+.032*knock))
        flex('spine_03',axis(1,0,0,-.06*tuck+.055*knock))
        flex('neck_01',axis(0,0,1,.34*twist)*axis(1,0,0,-.23*knock-.20*recoil))
        for d,s in ((1,'_l'),(-1,'_r')):
            knee=ramp(f,14+d*3,32+d*3)-ramp(f,34+d*3,51)
            flex('thigh'+s,axis(1,0,0,.64*knee))
            flex('calf'+s,axis(1,0,0,-1.14*knee))
            flex('upperarm'+s,axis(0,1,0,-d*(.31*tuck+.15*recoil+.044*knock)))
            if 0<f<23:
                foot=world(contact,'foot'+s)
                plant(curves,['root','pelvis','thigh'+s,'calf'+s,'foot'+s],
                      foot.translation,V(.21*d,1,0),1-ramp(f,11+d*2,21+d*2),foot.rotation)
        if 0<f<35:
            # Keep the free arm clear of the player's face while the near arm is pulled.
            free=BONES+[b+'_l' for b in ('clavicle','upperarm','lowerarm','hand')]
            target=path(f,[(0,4,67,160),(12,39,53,143),(22,48,31,126),(35,30,-18,139)])
            plant(curves,free,V(*target),V(.8,-.4,-.6),ramp(f,0,10)-ramp(f,24,35))
        if 0<f<44:
            arm=BONES+[b+'_r' for b in ('clavicle','upperarm','lowerarm','hand')]
            plant(curves,arm,V(*path(f,wrist_keys)),V(-.56,-.35,-1),
                  ramp(f,0,7)-ramp(f,34,44))

    anim=write_clip(NAME,source,curves,REST)
    def p(f,b): return world(pose(anim,f/FPS),b).translation
    for b in ('head','pelvis','hand_l','hand_r','foot_l','foot_r'):
        assert (p(0,b)-world(contact,b).translation).length()<1,b
        assert (p(REST,b)-world(flat,b).translation).length()<1.2,b
    assert 115<p(31,'pelvis').z<132
    assert p(31,'head').x<p(31,'pelvis').x-40
    assert min(p(i,'head').z for i in range(LAND))>15
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_HAMMER saved '+NAME)


if __name__=='__main__':
    build()
