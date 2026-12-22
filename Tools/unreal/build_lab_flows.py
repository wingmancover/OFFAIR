"""Bake Motion Lab attack strings in UE Python. No map or skeleton changes.

Pass -LabPlainOnly for just the regular combo, or -LabJabOnly to include
every authored combination whose first strike is a jab.
Frames 0..59 make one strike with an optional exit. A link takes the pose
at frame 42 into the next slot, then overlaps the old return and new attack.
"""
import math
from pathlib import Path
import re
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_guard_strikes import FOLDER, FPS, V, Q, pose, world, ramp, plant, sample, write_clip
from build_lab_knee_buckle import axis, aim, unit

# New strikes use local centimetres with Manny facing +Y. Keys describe a
# wind-up, loaded pose, passage, impact and follow-through, not root motion.
# Hip travel and striking-arm targets are independent of guard distance.
# name: side, torso yaw at load and impact, five wrist targets
ARMS = {
    'BlueDrive': ('r',.56,-.79, [
        (-30,10,125),(-30,-3,111),(-19,31,137),(-11,64,155),(-12,50,143)]),
    'Probe': ('l',-.16,.51, [
        (17,33,142),(19,28,144),(12,61,146),(6,91,148),(12,57,145)]),
    'Straight': ('r', .23,-.56, [
        (-18,32,142),(-21,27,144),(-13,61,146),(-6,91,148),(-12,57,145)]),
    'LeftHook': ('l',-.42,1.05, [
        (32,25,132),(54,23,138),(47,52,146),(5,76,148),(-26,62,141)]),
    'Fan': ('r', .48,-.91, [
        (0,27,137),(29,29,152),(19,52,151),(-6,77,149),(-39,60,143)]),
    'Hook': ('r', .32,-1.10, [
        (-38,21,127),(-56,25,134),(-47,56,143),(-6,76,144),(24,62,134)]),
    'Split': ('l',-.49,.89, [
        (31,14,158),(28,7,189),(17,48,181),(8,77,140),(-6,55,108)]),
    'Thrust': ('l',-.41,.61, [
        (18,28,126),(14,22,112),(7,50,127),(6,79,146),(5,68,144)]),
    'Elbow': ('l',-.32,1.02, [
        (17,22,141),(3,25,155),(-3,36,156),(-12,47,153),(-19,40,135)]),
}
# Right leg lifts, chambers and extends. The left boot always supports it.
# Knee strike uses the calf origin for contact, not the ankle.
LEGS = {
    'Knee': [(1,-18,20),(-17,1,45),(-10,11,69),(-6,27,86),(-9,21,70)],
    'FrontKick': [(-12,-10,20),(-6,10,55),(-6,41,90),(-7,80,128),(-8,54,96)],
    'Wheel': [(-12,-24,15),(-40,-3,54),(-56,31,86),(-4,83,96),(36,48,87)],
}
BONES = ['root','pelvis']+['spine_0'+str(n) for n in range(1,6)]


def target(frame,points):
    keys = [(i,*xyz) for i,xyz in zip((15,27,32,36,43),points)]
    return V(*sample(keys,max(15,min(frame,43))))


def mix(a,b,w):
    return a+(b-a)*w


def axes(q,a,b,forward,edge):
    # Map two non-collinear axes to the desired wrist frame, without Euler flips.
    result=aim(q.rotate_vector(a),forward)*q
    ref=unit(forward)
    def plane(v): return unit(v-ref*v.dot(ref))
    old,new=plane(result.rotate_vector(b)),plane(edge)
    return axis(ref.x,ref.y,ref.z,math.atan2(ref.dot(old.cross(new)),old.dot(new)))*result


def straight_arm(curves,arm,model,base,side,d,goal,w,release):
    """Keep a soft elbow and the fist in line with the forearm. Manny faces +Y."""
    pos,rot=V(0,0,0),Q(0,0,0,1)
    for b in arm[:-2]:
        pos+=rot.rotate_vector(curves[b][0][-1])
        rot=rot*curves[b][1][-1]
    reach=sum(base[b].translation.length() for b in arm[-2:])-.65
    ray=goal-pos
    plant(curves,arm,pos+unit(ray)*min(ray.length(),reach),V(.22*d,-.6,-1),w)
    # Use the solved forearm rather than rotating the palm toward a camera.
    parent=rot*curves[arm[-2]][1][-1]
    hand=arm[-1]
    neutral=model[hand]
    def local(name):
        return neutral.rotation.inversed().rotate_vector(model[name+'_01_'+side].translation-neutral.translation)
    forward=parent.rotate_vector(base[hand].translation)
    edge=V(-d,.7*(1-release),.15*(1-release))
    grip=axes(neutral.rotation,local('middle'),local('index')-local('pinky'),forward,edge)
    curves[hand][1][-1]=base[hand].rotation.slerp_quat(parent.inversed()*grip,w)


def power_tracks(ready,move,bones,stance=None):
    """Author contrasting arm paths, counterweight and planted-foot leg work."""
    model={b:world(ready,b) for b in bones}
    base={b:ready.get_bone_pose(b) for b in bones}
    curves={b:([],[],[]) for b in bones}
    straight=move in ('Probe','Straight')
    kick=move in LEGS
    knee=move=='Knee'
    side,coil,drive,path=ARMS.get(move,('r',.37,-.73 if move=='Wheel' else -.32,()))
    if stance=='standing' and straight:
        path=[(x,y,z+lift) for (x,y,z),lift in zip(path,(0,0,6,17,5))]
    if stance=='crouched':
        # Follow the lowered head with a level change, not just a bent wrist.
        path=[(x,y,z-drop) for (x,y,z),drop in zip(path,(10,14,26,42,20))]
    sign=1 if side=='l' else -1
    for f in range(61):
        for b,(ps,rs,ss) in curves.items():
            ps.append(base[b].translation)
            rs.append(base[b].rotation)
            ss.append(base[b].scale3d)
        if f in (0,60):
            continue
        w=ramp(f,0,15)-ramp(f,43,60)
        release=ramp(f,24,36)
        effort=release-ramp(f,38,54)
        angle=w*mix(coil,drive,release)
        if kick:
            shift=V(12*w,14*w+(14 if knee else 5)*effort,2*w)
            pitch=.17*effort if not knee else -.10*effort
        else:
            shift=V(sign*(3*effort-3*w),-5*w+(27 if move=='Elbow' else 19)*effort,-7*w+2*effort)
            pitch=-.34*effort+.05*w
            if move=='BlueDrive':
                # Leave the forearm room to extend past the chest before contact.
                shift-=V(0,9*effort,0)
                pitch=-.17*effort+.05*w
            if straight:
                shift=V(sign*(2*effort-w),-3*w+16*effort,-3*w+2*effort)
                pitch=.035*w-.21*effort
            if stance=='crouched':
                shift-=V(0,0,12*w+10*effort)
                pitch-=.08*w+.10*effort
        curves['pelvis'][0][-1]=base['pelvis'].translation+shift
        hips=axis(0,0,1,angle*.57)
        curves['pelvis'][1][-1]=hips*base['pelvis'].rotation
        torso=axis(0,1,0,sign*(.025 if straight else .12)*w)*axis(1,0,0,pitch)*axis(0,0,1,angle)
        previous=hips
        for i,b in enumerate(BONES[2:],1):
            q=hips.slerp_quat(torso,i/5)
            curves[b][1][-1]=model[BONES[i]].rotation.inversed()*previous.inversed()*q*model[b].rotation
            previous=q
        chest=model['spine_05'].rotation
        curves['neck_01'][1][-1]=chest.inversed()*torso.inversed().slerp_quat(Q(0,0,0,1),.2)*chest*base['neck_01'].rotation
        for s,d in (('l',1),('r',-1)):
            foot=model['foot_'+s]
            leg=['root','pelvis','thigh_'+s,'calf_'+s,'foot_'+s]
            if s=='r' and kick:
                pole=V(-.29,1,.25) if knee else V(-.22,1,1.6)
                if move=='Wheel':
                    pole=V(-.24,1,.65)
                boot=axis(1,0,0,.72*effort if not knee else -.65*w)*foot.rotation
                plant(curves,leg,target(f,LEGS[move]),pole,w,boot)
            else:
                step=(ramp(f,12,33)-ramp(f,42,58)) if s=='r' else 0.
                place=foot.translation+V(0,32*step,7*math.sin(math.pi*step))
                plant(curves,leg,place,V(d*.23,1,0),1,foot.rotation)
            arm=BONES+[part+'_'+s for part in ('clavicle','upperarm','lowerarm','hand')]
            # Opposite fist protects the jaw before being pulled back for torque.
            goal=V(d*21,33,141)+shift+V(d*7,-20,-8)*effort
            pole=V(d*.84,.05,-1)
            if straight:
                if s==side:
                    straight_arm(curves,arm,model,base,s,d,target(f,path),w,release)
                    continue
                goal=V(23*d,32,139)+shift+V(0,3,1)*effort
                pole=V(.36*d,-.33,-1)
            elif kick:
                if s=='l':
                    goal=V(6,36,137)+shift
                else:
                    goal=V(-30,28,137)+shift+V(-10,-12,-11)*effort
            elif s==side:
                goal=target(f,path)
                if move=='Elbow':
                    pole=V(1,2,-.6)
                elif move=='LeftHook':
                    pole=V(1,.29,-.29)
                elif move in ('Fan','Hook'):
                    pole=V(-1,.28,-.34 if move=='Hook' else -.67)
            plant(curves,arm,goal,pole,w)
            if move in ('Thrust','Split') and s==side:
                for b in bones:
                    if b.endswith('_l') and b.startswith(('index_','middle_','ring_','pinky_','thumb_')):
                        t=.26 if b.startswith('thumb_') else .93
                        curves[b][1][-1]=base[b].rotation.slerp_quat(Q(0,0,0,1),t*w)
    # The backfist crosses the shoulder line. Near extension the IK bend
    # plane is ambiguous, so carry the twist across release on a short arc.
    if move=='Fan':
        for b in ('upperarm_r','lowerarm_r'):
            rotations=curves[b][1]
            for i in range(30,36):
                rotations[i]=rotations[29].slerp_quat(rotations[36],ramp(i,29,36))
    return curves


def plans():
    # Keep a single source of truth for the authored routes and order.
    src=Path(__file__).resolve().parents[2]/'Script/OFFAIR/MotionLabChains.cs'
    table=src.read_text('utf-8').split('GuardBeat[][] GuardChains =')[1].split('};')[0]
    routes=[re.findall(r'GuardMove\.(\w+)',line) for line in re.findall(r'new GuardBeat\[\]\s*{([^}]+)}',table)]
    assert routes and all(routes) and sum(map(len,routes))==table.count('GuardMove.')
    return routes


def sequence(move,bones):
    clip=u.load_asset(FOLDER+'/AS_LabGuard'+move)
    assert clip,move
    frames=[pose(clip,i/FPS) for i in range(61)]
    curves={}
    for b in bones:
        data=[p.get_bone_pose(b) for p in frames]
        curves[b]=([t.translation for t in data],[t.rotation for t in data],[t.scale3d for t in data])
    return curves


def joined(route,sources,bones,anchor):
    curves={b:([],[],[]) for b in bones}
    for beat,move in enumerate(route):
        current=sources[move]
        old=sources[route[beat-1]]
        for f in range(60):
            for b,(ps,rs,ss) in curves.items():
                pos,rot,scale=current[b]
                if beat==0 or f>=27:
                    ps.append(pos[f])
                    rs.append(rot[f])
                else:
                    # Pull back the striking arm while the next hip and shoulder
                    # already load. For the first six frames only the old blow
                    # moves, so the next colour can be read before its wind-up.
                    hip=b.startswith(('pelvis','thigh','calf','spine_0','foot'))
                    delayed=b.endswith('_l' if route[beat-1] in LEFT else '_r') and not hip
                    alpha=ramp(f,6 if hip else 10 if delayed else 7,21 if hip else 27 if delayed else 24)
                    tail=42+min(f,6)*.66+max(0,f-6)*.54
                    a=int(tail)
                    p,q,_=old[b]
                    end=mix(p[a],p[a+1],tail-a)
                    back=q[a].slerp_quat(q[a+1],tail-a)
                    ps.append(mix(end,pos[f],alpha))
                    rs.append(back.slerp_quat(rot[f],alpha))
                ss.append(scale[f])
            # Re-solve the support after joint-space blending. On the other
            # side retain the strike or step, correcting only ground penetration.
            left=['root','pelvis','thigh_l','calf_l','foot_l']
            if f>0 and f<59:
                plant(curves,left,anchor.translation,V(.21,1,0),1,anchor.rotation)
            right=['root','pelvis','thigh_r','calf_r','foot_r']
            v,q=V(0,0,0),Q(0,0,0,1)
            for b in right:
                v=v+q.rotate_vector(curves[b][0][-1])
                q=q*curves[b][1][-1]
            toe=v+q.rotate_vector(curves['ball_r'][0][-1])
            under=min(v.z-7.95,toe.z-.46)
            if under<0:
                plant(curves,right,v+V(0,0,-under),V(-.22,1,0),1,q)
    # Whole seconds align to UE's 30 fps compression grid. Leave the last
    # key available to the tail of the last strike.
    for b,tracks in curves.items():
        for keys,source in zip(tracks,current[b]):
            keys.append(source[60])
    return curves


PLAIN=['Probe','Straight','LeftHook']
LEFT={'LeftHook','Probe','Jab','Lift','Whip','Brush','Elbow','Split','Thrust'}


def add_parry_poses(curves):
    """One optional second. Slots start at frames 180, 200 and 220.
    Each entry matches contact. Deflections rejoin frame 42 of the same
    punch, while the hook recoils to the open, twisted shoulder pose.
    """
    for channels in curves.values():
        for track in channels:
            track.pop()  # replace the final neutral key with the first contact
    for beat,side in enumerate(('l','r','l')):
        d=1 if side=='l' else -1
        arm=BONES+[part+'_'+side for part in ('clavicle','upperarm','lowerarm','hand')]
        for k in range(21 if beat==2 else 20):
            start=beat*60+36
            at=start+(-9 if beat==2 else 6)*ramp(k,0,16)
            i=int(at)
            for ps,rs,ss in curves.values():
                ps.append(mix(ps[i],ps[i+1],at-i))
                rs.append(rs[i].slerp_quat(rs[i+1],at-i))
                ss.append(ss[i])
            weight=ramp(k,0,8)
            if beat<2:
                weight-=ramp(k,8,16)
            if weight>0:
                goal=V(d*38,64,148) if beat<2 else V(62,15,158)
                plant(curves,arm,goal,V(d,.28,-.42),weight)


def flow_name(route):
    # Isolate the adjusted first-person strike set from the older source clips.
    prefix='AS_LabBoxing' if route[0] in ('Jab','Probe') else 'AS_LabFlow'
    return prefix+'_'.join(route)


def build(plain_only=False,jab_only=False,stance=None):
    clip=u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/Attack/MM_Attack_01')
    ready=pose(clip,0.)
    anchor=world(ready,'foot_l')
    bones=[str(b) for b in ready.get_bone_names()
           if not str(b).startswith(('ik_', 'VB ', 'weapon_', 'interaction', 'center_of_mass'))]
    routes=[PLAIN] if plain_only else plans()+[PLAIN]
    if jab_only:
        routes=[r for r in routes if r==PLAIN or r[0]=='Jab']
    # Standard AI and fixed attack drills must use the same left lead.
    sources={}
    for m in sorted({m for route in routes for m in route}):
        name='Probe' if m=='Jab' else m
        sources[m]=power_tracks(ready,name,bones) if name in ARMS or name in LEGS else sequence(name,bones)
    # The three heights share timing, beat links and recovery.
    clips=[(r,flow_name(r),sources) for r in routes] if stance is None else []
    for level in ('standing','crouched'):
        if stance is not None and level!=stance: continue
        tracks={m:power_tracks(ready,m,bones,level) for m in PLAIN}
        clips.append((PLAIN,'AS_Lab'+level.title()+'Jab',tracks))
    for i,(route,name,tracks) in enumerate(clips):
        curves=joined(route,tracks,bones,anchor)
        if route==PLAIN:
            add_parry_poses(curves)
        anim=write_clip(name,clip,curves,(len(route)+int(route==PLAIN))*60)
        for j,m in enumerate(route):
            p=pose(anim,(j*60+36)/FPS)
            limb={'Knee':'calf_r','Elbow':'lowerarm_l','Wheel':'foot_r',
                  'FrontKick':'foot_r','PlantedHeel':'foot_r'}.get(m,'hand_l' if m in LEFT else 'hand_r')
            v=world(p,limb).translation
            u.log(f'LAB_CONTACT {i} {m} {v.x:.1f} {v.y:.1f} {v.z:.1f}')
            if m in ('Jab','Probe','Straight'):
                side=limb[-1]
                elbow=world(p,'lowerarm_'+side).translation
                fist=world(p,'middle_01_'+side).translation
                assert v.y-elbow.y>20 and fist.y>v.y+6 and abs(fist.x)<13,(name,m,elbow,v,fist)
            if route==PLAIN:
                loaded=world(pose(anim,(j*60+23)/FPS),limb).translation
                u.log(f'LAB_LOAD {m} {loaded.x:.1f} {loaded.y:.1f} {loaded.z:.1f} travel={v.y-loaded.y:.1f}')
                assert v.y-loaded.y>32,(m,loaded,v)
            if j:
                old=pose(anim,(j*60-18)/FPS)
                new=pose(anim,j*60/FPS)
                for b in ('hand_l','hand_r','head','pelvis','foot_l','foot_r'):
                    assert (world(old,b).translation-world(new,b).translation).length()<1,(name,b)
        if route==PLAIN:
            for j,side in enumerate(('l','r','l')):
                hand='hand_'+side
                def point(frame):
                    return world(pose(anim,frame/FPS),hand).translation
                slot=180+20*j
                contact=point(j*60+36)
                assert (contact-point(slot)).length()<1,(name,j,'contact')
                if j<2:
                    assert (point(slot+16)-point(j*60+42)).length()<1,(name,j,'join')
                travel=(point(slot+(8 if j<2 else 16))-contact).length()
                assert travel>14,(name,j,travel)
                u.log(f'LAB_PARRY {j} {travel:.2f} cm')
        assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
        u.log('LAB_BAKE '+name)


if __name__=='__main__':
    flags=u.SystemLibrary.get_command_line()
    build(plain_only='-LabPlainOnly' in flags,jab_only='-LabJabOnly' in flags)
