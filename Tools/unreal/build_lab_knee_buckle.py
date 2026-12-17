"""UE Python. Bake the Motion Lab sentry buckle or pass -LabShoulderOnly / -LabStaggerOnly for a single clip.
The template skeleton and idle source are read only. Manny faces local +Y.
"""
import math
import unreal as u

FOLDER = '/Game/OFFAIR/MotionLab'
NAME = 'AS_LabKneeBuckle'
FPS = 60
FRAMES = 90
V, Q = u.Vector, u.Quat


def ramp(t, lo, hi):
    x = max(0, min(1, (t-lo)/(hi-lo)))
    return x*x*(3-2*x)


def axis(x, y, z, radians):
    s = math.sin(radians/2)
    return Q(x*s, y*s, z*s, math.cos(radians/2))


def unit(v):
    return v*(1/max(.00001,v.length()))


def aim(a, b):
    a, b = unit(a), unit(b)
    v = a.cross(b)
    return Q(v.x,v.y,v.z,1+a.dot(b)).normalized()


def bake(idle, stumble=False):
    pose = idle.get_anim_pose_at_time(0.,u.AnimPoseEvaluationOptions())
    names = ['pelvis','spine_01','spine_03','neck_01']
    for part in ('thigh','calf','foot','upperarm','lowerarm'):
        names.extend([part+'_l',part+'_r'])
    local = {b:pose.get_bone_pose(b) for b in names}
    model = {b:pose.get_bone_pose(b,u.AnimPoseSpaces.WORLD) for b in names}
    keys = {name:([],[],[]) for name in names}

    for frame in range(FRAMES+1):
        t = frame/FPS
        sink = ramp(t,.01,.385)
        catch = ramp(t,.24,.38)-ramp(t,.38,.53)
        stagger = ramp(t,0,.18)-ramp(t,.18,.46)
        hit = ramp(t,.97,1.026)-ramp(t,1.026,1.16)
        pull = ramp(t,1.20,1.34)-ramp(t,1.34,1.46)
        limp = ramp(t,1.34,1.55)
        shift = V(-3*stagger,6*sink+3*stagger, -44*sink-1.6*catch)
        lean = -.22*sink-.22*catch-.19*hit+.08*pull-.55*limp
        if stumble:
            # Two separate catches. Advance the pelvis over each planted foot.
            first = ramp(t,.01,.32)
            second = ramp(t,.32,.68)
            drop = ramp(t,.64,.96)
            pitch = ramp(t,0,.17)-ramp(t,.17,.42)
            sway = first-1.9*second+.9*drop
            shift = V(-6*sway,47*first+44*second+18*drop,
                      -10*first-4*second-22*drop+6*math.sin(math.pi*second))
            lean = -.25*first-.34*pitch-.19*second-.63*drop
        turns = {}

        def twist(name, delta):
            # A component-space delta expressed in the reference parent frame.
            rot = model[name].rotation
            turns[name] = local[name].rotation * rot.inversed() * delta * rot

        twist('spine_01',axis(1,0,0,lean*.62)*axis(0,1,0,-.19*stagger+.12*limp))
        twist('spine_03',axis(1,0,0,lean*.38)*axis(0,0,1,.11*hit-.08*stagger))
        twist('neck_01',axis(1,0,0,-.18*sink-.25*catch+.19*hit-.48*limp))
        if stumble:
            twist('spine_01',axis(1,0,0,lean*.58)*axis(0,1,0,-.15*sway))
            twist('spine_03',axis(1,0,0,lean*.42)*axis(0,0,1,.26*sway))
            twist('neck_01',axis(1,0,0,.30*pitch-.21*first-.28*drop))
        for side,sign in (('r',-1),('l',1)):
            def bone(part):
                return part+'_'+side
            thigh,calf,foot = [bone(p) for p in ('thigh','calf','foot')]
            hip,knee,ankle = [model[b].translation for b in (thigh,calf,foot)]
            # The struck knee folds first. The other boot stays planted briefly
            # before sliding back. Solve both rigid leg segments against the mat.
            fold = ramp(t,0,.29) if side=='r' else ramp(t,.14,.46)
            goal = V(hip.x+sign*4,hip.y-17,10.8)
            move = ankle+(goal-ankle)*fold+V(0,0,(2 if side=='r' else 7)*4*fold*(1-fold))
            if stumble:
                step = first if side=='r' else second
                stride = 62 if side=='r' else 111
                goal = V(hip.x+sign*6,stride,ankle.z)
                move = ankle+(goal-ankle)*step+V(0,0,15*math.sin(math.pi*step))
                # Let the trailing toe drag once the second boot has landed.
                if side=='r':
                    move += V(0,16*drop,9*drop)
                fold = .45*drop if side=='r' else .22*drop
            origin = hip+shift
            a,b = (knee-hip).length(),(ankle-knee).length()
            ray = move-origin
            d = min(ray.length(),a+b-.005)
            normal = unit(ray)
            along = (a*a-b*b+d*d)/(2*d)
            pole = V(sign*.08,1,0)
            bend = unit(pole-normal*pole.dot(normal))
            leg = normal*along+bend*math.sqrt(max(0,a*a-along*along))
            take = ramp(t,0,.125)
            leg = unit((knee-hip)*(1-take)+leg*take)*a
            upper = aim(knee-hip,leg)*model[thigh].rotation
            lower = aim(ankle-knee,normal*d-leg)*model[calf].rotation
            shoe = axis(1,0,0,-2.22*fold)*model[foot].rotation
            turns[thigh] = model['pelvis'].rotation.inversed()*upper
            turns[calf] = upper.inversed()*lower
            turns[foot] = lower.inversed()*shoe
            flail = ramp(t,0,.2)-ramp(t,.2,.54)
            twist(bone('upperarm'),axis(0,1,0,-sign*(.47*flail+.10*hit))*axis(1,0,0,.32*flail-.16*limp))
            twist(bone('lowerarm'),axis(1,0,0,.38*flail+.16*sink-.36*limp))
            if stumble:
                reach = .75*first+.26*second-.38*drop
                twist(bone('upperarm'),axis(0,1,0,-sign*reach)*axis(1,0,0,.84*sign*sway+.51*drop))
                twist(bone('lowerarm'),axis(1,0,0,.56*pitch+.32*second-.55*drop))

        for name,(pos,rot,scale) in keys.items():
            base = local[name]
            pos.append(base.translation+shift if name=='pelvis' else base.translation)
            rot.append(turns.get(name,base.rotation).normalized())
            scale.append(base.scale3d)
    return keys


def shoulder_turn(idle):
    # Seconds from the counter input. The idle endpoints match the next clip.
    pose = idle.get_anim_pose_at_time(0.,u.AnimPoseEvaluationOptions())
    bones = ('spine_01','spine_03','neck_01','upperarm_l','upperarm_r','lowerarm_l','lowerarm_r')
    keys = {bone:([],[],[]) for bone in bones}
    for bone,(pos,rot,scale) in keys.items():
        base = pose.get_bone_pose(bone)
        orientation = pose.get_bone_pose(bone,u.AnimPoseSpaces.WORLD).rotation
        parent = base.rotation*orientation.inversed()
        for i in range(FRAMES+1):
            t = i/FPS
            # Pull the left shoulder ahead of the chest. The head and the
            # free arm lag behind the shove, then catch up as the feet settle.
            pull = ramp(t,.39,.57)-ramp(t,.68,.89)
            whip = ramp(t,.69,.855)-ramp(t,.855,1.12)
            lag = ramp(t,.79,.98)-ramp(t,.98,1.32)
            catch = ramp(t,.28,.39)-ramp(t,.39,.51)
            if bone.startswith('spine'):
                amount = .46 if bone=='spine_01' else .54
                delta = axis(0,0,1,amount*(.36*pull+.56*whip-.19*lag))
                delta *= axis(1,0,0,amount*(.08*catch-.29*pull+.15*whip-.12*lag))
                delta *= axis(0,1,0,amount*(-.13*pull+.18*whip))
            elif bone=='neck_01':
                delta = axis(0,0,1,-.19*pull-.35*whip+.24*lag)*axis(1,0,0,.17*pull-.27*lag)
            else:
                sign = 1 if bone.endswith('_l') else -1
                if bone.startswith('upperarm'):
                    delta = axis(0,1,0,-sign*(.26*pull+.45*lag+.12*whip))
                    delta *= axis(1,0,0,-.33*pull-sign*(.68*whip-.32*lag))
                else:
                    delta = axis(1,0,0,.34*pull+.33*whip+.32*lag)
            pos.append(base.translation)
            rot.append((parent*delta*orientation).normalized())
            scale.append(base.scale3d)
    return keys


def build():
    idle = u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/MM_Idle')
    turn = '-LabShoulderOnly' in u.SystemLibrary.get_command_line()
    stumble = '-LabStaggerOnly' in u.SystemLibrary.get_command_line()
    assert not (stumble and turn)
    name = 'AS_LabLeftShoulderTurn' if turn else 'AS_LabStagger' if stumble else NAME
    keys = shoulder_turn(idle) if turn else bake(idle,stumble)
    lib = u.EditorAssetLibrary
    path = FOLDER+'/'+name
    if lib.does_asset_exist(path):
        anim = u.load_asset(path)
        assert isinstance(anim,u.AnimSequence) and anim.get_skeleton()==idle.get_skeleton()
    else:
        factory = u.AnimSequenceFactory()
        factory.set_editor_property('target_skeleton',idle.get_skeleton())
        anim = u.AssetToolsHelpers.get_asset_tools().create_asset(name,FOLDER,u.AnimSequence,factory)
    c = anim.controller
    c.open_bracket('Bake '+name,False)
    try:
        c.remove_all_bone_tracks(False)
        c.set_frame_rate(u.FrameRate(FPS,1),False)
        c.set_number_of_frames(u.FrameNumber(FRAMES),False)
        for name,(pos,rot,scale) in keys.items():
            assert c.add_bone_curve(name,False), name
            assert c.set_bone_track_keys(name,pos,rot,scale,False), name
    finally:
        c.close_bracket(False)
    assert abs(anim.get_play_length()-1.5)<.005
    if stumble:
        for t in (0.,.16,.32,.5,.68,.93):
            sample = anim.get_anim_pose_at_time(t,u.AnimPoseEvaluationOptions())
            def point(name):
                return sample.get_bone_pose(name,u.AnimPoseSpaces.WORLD).translation
            u.log('LabStagger '+str((t,point('pelvis'),point('foot_r'),point('foot_l'))))
            if t==.32:
                assert point('foot_r').y>55 and point('foot_l').y<30
            if t==.68:
                assert point('foot_l').y>100 and point('foot_r').y<72
        assert lib.save_loaded_asset(anim,False)
        return
    if turn:
        for t in (0.,.57,.85,1.5):
            pose = anim.get_anim_pose_at_time(t,u.AnimPoseEvaluationOptions())
            point = pose.get_bone_pose('upperarm_l',u.AnimPoseSpaces.WORLD).translation
            u.log('LabShoulder '+str((t,point)))
        assert lib.save_loaded_asset(anim,False)
        return
    for t in (0.,.21,.38,.55,1.,1.5):
        pose = anim.get_anim_pose_at_time(t,u.AnimPoseEvaluationOptions())
        def height(name):
            return round(pose.get_bone_pose(name,u.AnimPoseSpaces.WORLD).translation.z,2)
        heights = [height(b) for b in ('pelvis','calf_r','calf_l','foot_r','foot_l','ball_r','ball_l','head')]
        u.log('LabKnee sample '+str((t,heights)))
        if t>=.55:
            assert 44<heights[0]<54 and all(3<z<16 for z in heights[1:5]), heights
    assert lib.save_loaded_asset(anim,False)
    u.log('LabKnee baked '+path)


if __name__=='__main__':
    build()
