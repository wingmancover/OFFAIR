"""UE Python. Retarget CMU 12_04 (Tai Chi) to the isolated Motion Lab guard.

See docs/engineering/first-person-motion.md for input, credits and replay.
Source frames are zero-based, including the BVH reference pose.
"""
import hashlib
import math
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_guard_strikes import FPS, V, Q, plant, pose, world, ramp, sample, save_clip
from build_lab_knee_buckle import axis

SOURCE = Path(__file__).resolve().parents[2]/'Saved/LabExchange/12_04.bvh'
DIGEST = '147279923f2390fd782a0ca52ddd3373fd8f90b063cdd32b2aa0287d303c5d74'
# Forward in BVH XZ, contact wrist(s) in Manny space, and authored time warp.
# Each mapping preserves the recorded wind-up, sweep and follow-through,
# compressing the original slow form around the lab's 0.16 s defence window.
FORMS = {
    'Reel': ((-.72,-.69), {'r': V(-7,77,148)},
             [(0,11220),(16,11325),(27,11405),(36,11594),(44,11665),(60,11796)]),
    'Brush': ((.28,.96), {'l': V(7,77,144)},
              [(0,14665),(17,14797),(27,14904),(36,15172),(45,15246),(60,15430)]),
    'Whip': ((0,1), {'l': V(6,79,150)},
             [(0,8800),(18,8970),(27,9080),(36,9322),(45,9445),(60,9580)]),
    'Press': ((0,-1), {'r': V(-10,76,143),'l': V(10,76,143)},
              [(0,6390),(17,6520),(27,6620),(36,6904),(44,6960),(60,7110)]),
}


def capture():
    """Read only this recorded take. Evaluate intrinsic ZYX before changing axes."""
    data = SOURCE.read_bytes().replace(b'\r\n',b'\n')
    assert hashlib.sha256(data).hexdigest()==DIGEST, 'Expected CMU 12_04, cgspeed BVH'
    header,body = data.decode('ascii').split('MOTION')
    stack,links = [],[]
    for line in header.splitlines():
        row = line.split()
        if not row:
            continue
        if row[0] in ('ROOT','JOINT','End'):
            name = row[1]
        elif row[0]=='{':
            stack.append(name)
        elif row[0]=='}':
            stack.pop()
        elif row[0]=='OFFSET' and stack[-1]!='Site':
            links.append((stack[-1],stack[-2] if len(stack)>1 else None,V(*map(float,row[1:]))))
        elif row[0]=='CHANNELS':
            assert row[-3:]==['Zrotation','Yrotation','Xrotation']
    rows = body.strip().splitlines()[2:]
    assert len(rows)==17800
    def read(index,forward):
        values = list(map(float,rows[index].split()))
        assert len(values)==3+3*len(links)
        points,rotations = {},{}
        for i,(name,parent,offset) in enumerate(links):
            z,y,x = map(math.radians,values[3+3*i:6+3*i])
            local = axis(0,0,1,z)*axis(0,1,0,y)*axis(1,0,0,x)
            if parent:
                points[name] = points[parent]+rotations[parent].rotate_vector(offset)
                rotations[name] = rotations[parent]*local
            else:
                points[name],rotations[name] = V(*values[:3]),local
        fx,fy = forward
        return {name:V(fy*v.x-fx*v.z,fx*v.x+fy*v.z,v.y)*5.9 for name,v in points.items()}
    return read


def mix(a,b,w):
    return a+(b-a)*w


def limit(x,n):
    return max(-n,min(x,n))


def turn(vector):
    return math.atan2(vector.y,vector.x)


def tracks(ready,read,move,forward,targets,warp):
    bones = [str(n) for n in ready.get_bone_names()
             if not str(n).startswith(('ik_', 'VB ', 'weapon_', 'interaction', 'center_of_mass'))]
    base = {b:ready.get_bone_pose(b) for b in bones}
    model = {b:world(ready,b) for b in bones}
    curves = {b:([],[],[]) for b in bones}
    spine = ['root','pelvis']+['spine_0'+str(i) for i in range(1,6)]
    start = read(warp[2][1],forward)['Hips']
    for frame in range(FPS+1):
        points = read(round(sample(warp,frame)[0]),forward)
        for b,(ps,rs,ss) in curves.items():
            ps.append(base[b].translation)
            rs.append(base[b].rotation)
            ss.append(base[b].scale3d)
        if frame in (0,FPS):
            continue

        w = ramp(frame,0,15)-ramp(frame,44,60)
        push = ramp(frame,25,36)-ramp(frame,38,53)
        strike = ramp(frame,27,36)-ramp(frame,38,49)
        delta = points['Hips']-start
        # Keep the actor and ankles anchored. Drive weight transfer from the
        # recorded hip trajectory and add a short final drive into the block.
        hips = V(limit(delta.x*.34,6),limit(delta.y*.4,6)+9*push,
                 limit(delta.z*.9,3)-6-2*math.sin(math.pi*push))
        curves['pelvis'][0][-1] = base['pelvis'].translation+hips*w
        waist = turn(points['LeftUpLeg']-points['RightUpLeg'])
        chest = turn(points['LeftArm']-points['RightArm'])
        twist = limit(chest,.96)*.84-.15
        yaw = axis(0,0,1,limit(waist-.56,.93)*.55*w)
        lean = axis(1,0,0,-(.06+.24*push)*w)
        upper = lean*axis(0,0,1,twist*w)
        curves['pelvis'][1][-1] = yaw*base['pelvis'].rotation
        # Distribute the turn over the spine. Counter-turn the neck to keep
        # the guard looking at the player through the circular hand motions.
        prev = yaw
        for i,b in enumerate(spine[2:],1):
            target = yaw.slerp_quat(upper,i/5)
            parent = model[spine[i]].rotation
            curves[b][1][-1] = parent.inversed()*prev.inversed()*target*model[b].rotation
            prev = target
        neck = model['spine_05'].rotation
        curves['neck_01'][1][-1] = neck.inversed()*upper.inversed().slerp_quat(Q(0,0,0,1),.27)*neck*base['neck_01'].rotation
        for s,side,sign in [('l','Left',1),('r','Right',-1)]:
            foot = model['foot_'+s]
            leg = ['root','pelvis','thigh_'+s,'calf_'+s,'foot_'+s]
            knee = points[side+'Leg']-points[side+'UpLeg']
            plant(curves,leg,foot.translation,V(sign*.29+limit(knee.x*.012,.23),1,0),1,foot.rotation)
            arm = spine+[part+'_'+s for part in ('clavicle','upperarm','lowerarm','hand')]
            # Use measured shoulder-to-wrist and elbow trajectories on both
            # sides, including the retracting arm. Only constrain the attacking
            # wrist at impact. Manny retains its own segment lengths.
            shoulder = points[side+'Arm']
            wrist = points[side+'Hand']
            elbow = points[side+'ForeArm']
            reach = wrist-shoulder
            pole = elbow-mix(shoulder,wrist,.5)+V(sign*9,0,-11)
            root = model['spine_05'].translation
            origin = root+hips+upper.rotate_vector(model['upperarm_'+s].translation-root)
            goal = origin+reach*1.13
            if move=='Reel' and s=='l':
                # The trailing arm of this turn reaches behind the fighter.
                # Keep it in front of the elbow through the ready blend, so
                # that it never rotates through the opposite forearm axis.
                goal = mix(V(24,34,132),goal,.48)
            if s in targets:
                goal = mix(goal,targets[s],strike)
            plant(curves,arm,goal,pole,w)
            if move in ('Brush','Press') and s in targets:
                # The capture contains wrist positions but no articulated
                # fingers. Open Manny's grip and turn the palm toward +Y.
                for b in bones:
                    if b.endswith('_'+s) and b.startswith(('index_','middle_','ring_','pinky_','thumb_')):
                        amount = .37 if b.startswith('thumb_') else .90
                        curves[b][1][-1] = base[b].rotation.slerp_quat(Q(0,0,0,1),amount*w)
                palm = axis(1,0,0,-.26)*axis(0,1,0,-sign*math.pi/2)*axis(1,0,0,math.pi if sign>0 else 0)
                parent = Q(0,0,0,1)
                for bone in arm[:-1]:
                    parent = parent*curves[bone][1][-1]
                hand = curves['hand_'+s][1]
                hand[-1] = hand[-1].slerp_quat(parent.inversed()*palm,w*(.32+.68*push))
    return curves


def build():
    read = capture()
    clip = u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/Attack/MM_Attack_01')
    ready = pose(clip,0.)
    for move,(forward,targets,warp) in FORMS.items():
        curves = tracks(ready,read,move,forward,targets,warp)
        tip = 'hand_'+next(iter(targets))
        save_clip(ready,move,clip,tip,curves)


if __name__=='__main__':
    build()
