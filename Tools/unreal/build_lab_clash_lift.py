"""Bake only the isolated fist clash with a rising kick and a protective fall.

The first 88 frames come from the existing straight. The red attack still
uses the original clip. Manny faces local +Y, distances are centimetres.
"""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, V, FPS, axis, pose, world, plant, ramp, write_clip
from build_lab_knee_buckle import aim, FOLDER

HIT, AIR, END = 88, 24, 140
NAME = 'AS_LabClashLift'


def build():
    source=u.load_asset(FOLDER+'/AS_LabBlueClash')
    seat=pose(source,HIT/FPS)
    bones=[str(n) for n in seat.get_bone_names()
           if not str(n).startswith(('ik_', 'VB ', 'weapon_', 'interaction', 'center_of_mass'))]
    curves={b:([],[],[]) for b in bones}
    model={b:world(seat,b) for b in bones}
    for frame in range(END+1):
        p=pose(source,frame/FPS) if frame<HIT else seat
        for b,(ps,rs,ss) in curves.items():
            local=p.get_bone_pose(b)
            ps.append(local.translation)
            rs.append(local.rotation)
            ss.append(local.scale3d)
        f=frame-HIT
        if f<=0:
            continue

        # The pelvis leads the takeoff. A brief lag in the chest gives way
        # to a protective fold. Flex the knees on the way down, then buckle.
        t=min(f,AIR)/FPS
        rise=490*t*(AIR/FPS-t)
        tuck=ramp(f,2,12)-ramp(f,14,AIR)
        jolt=ramp(f,0,4)-ramp(f,4,12)
        fold=ramp(f,5,22)
        absorb=ramp(f,20,30)-ramp(f,30,39)
        sink=ramp(f,27,53)
        tip=ramp(f,32,54)
        pull=ramp(f,0,13)
        shift=V(5*pull+27*tip,-7*pull-5*absorb-7*sink,
                rise+4*jolt-10*absorb-46*sink)
        hips=model['pelvis'].translation+shift
        curves['pelvis'][0][-1]=hips
        twist=axis(0,0,1,.19*fold-.16*tip)
        tilt=axis(0,1,0,1.39*tip)
        pelvis=axis(0,1,0,.94*tip)*axis(0,0,1,.12*fold)
        curves['pelvis'][1][-1]=pelvis*model['pelvis'].rotation
        torso=tilt*twist*axis(1,0,0,.35*jolt-.62*fold-.16*absorb-.19*sink)
        previous=pelvis
        for i,b in enumerate(BONES[2:],1):
            q=pelvis.slerp_quat(torso,i/5)
            curves[b][1][-1]=model[BONES[i]].rotation.inversed()*previous.inversed()*q*model[b].rotation
            previous=q
        neck=model['spine_05'].rotation
        nod=axis(1,0,0,.29*jolt-.38*fold-.12*sink)
        curves['neck_01'][1][-1]=neck.inversed()*nod*neck*curves['neck_01'][1][-1]

        for side,d in (('r',-1),('l',1)):
            # Both feet leave the ground. Bring the knees in and land with
            # one foot slightly ahead, then keep each sole planted.
            foot=model['foot_'+side]
            leg=['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side]
            goal=foot.translation+V((5-8*d)*pull,(-8-7*d)*pull-8*tuck,
                                     rise+(12-3*d)*tuck)
            plant(curves,leg,goal,V(.16*d,1,0),ramp(f,0,6),
                  axis(1,0,0,-.30*tuck)*foot.rotation)

            # Open the elbows on impact, then overlap the two hands in
            # front of the pelvis. Offset one wrist to avoid interpenetration.
            arm=BONES+[b+'_'+side for b in ('clavicle','upperarm','lowerarm','hand')]
            close=ramp(f,4 if d<0 else 6,16 if d<0 else 19)
            spread=ramp(f,0,5)*(1-close)
            wrist=model['hand_'+side]
            guard=hips+pelvis.rotate_vector(V(d*9,17+3*d,5+3*d))
            target=wrist.translation+shift
            goal=target+(guard-target)*close+V(d*20,6,5)*spread
            knuckles=model['middle_01_'+side].translation-wrist.translation
            aim_hand=aim(knuckles,pelvis.rotate_vector(V(-d*.78,-.26,-.82)))*wrist.rotation
            plant(curves,arm,goal,V(d*.95,-.45,-.36),ramp(f,0,6),
                  wrist.rotation.slerp_quat(aim_hand,close))

    anim=write_clip(NAME,source,curves,END)
    def mark(frame,b):
        return world(pose(anim,frame/FPS),b).translation
    for b in ('middle_01_r','pelvis','head','foot_l','foot_r'):
        for frame in (36,60,HIT):
            assert (mark(frame,b)-world(pose(source,frame/FPS),b).translation).length()<1,(frame,b)
    for f in (0,5,12,20,24,31,40,49):
        def at(b):
            v=mark(HIT+f,b)
            return tuple(round(n,1) for n in (v.x,v.y,v.z))
        u.log('LAB_UPKICK '+str(f)+' '+str({b:at(b) for b in (
            'pelvis','head','foot_l','foot_r','hand_l','hand_r','middle_01_l','middle_01_r')}))
    for side in ('l','r'):
        assert mark(HIT+12,'foot_'+side).z>30
        assert abs(mark(HIT+AIR,'foot_'+side).z-model['foot_'+side].translation.z)<1
        for f in (20,30,40,49):
            gap=mark(HIT+f,'middle_01_'+side)-mark(HIT+f,'pelvis')
            assert gap.length()<25,(f,side,gap)
    assert 25<mark(END,'head').z<68 and mark(END,'head').x>38
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_UPKICK saved '+NAME)


if __name__=='__main__':
    build()
