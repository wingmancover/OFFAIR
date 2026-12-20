using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private static readonly MotionProfile Traversal = new(MotionScale: 1.0);
    private FirstPersonMotion? bodyMotion;
    private bool leftShiftHeld, rightShiftHeld;
    internal bool SprintEnabled { get; private set; }
    private UCameraComponent? bodyEye;
    private FVector originalEye;
    private float restingFov, originalSpeed, originalAcceleration, originalBraking;
    private USkeletalMeshComponent? viewModel;
    private UPoseableMeshComponent? movingArms;
    private readonly List<FName> fingerBones = new();
    private readonly List<(FName Base, FName Middle, FName Tip)> leftDigits = new(), rightDigits = new();
    private bool posingArms, presentationReady;
    private int soleIndex;

    private static T? PlayerAsset<T>(string name) where T : UObject
    {
        try { return StaticLoadObject<T>($"/Game/OFFAIR/Region/Recall/Player/{name}.{name}"); }
        catch (InvalidOperationException error) { System.Diagnostics.Debug.WriteLine(error.Message); return null; }
    }

    private void InitializePlayerPresentation()
    {
        presentationReady = true;
        foreach (string name in new[] { "S_OA_Sole0", "S_OA_Sole1", "S_OA_Sole2", "S_OA_Sole3",
                                        "S_OA_Landing", "S_OA_Fabric" })
        {
            var cue = PlayerAsset<USoundBase>(name);
            if (cue is null) { MovementCues.Clear(); break; }
            MovementCues.Add(cue);
        }
        var world = PlayerAsset<USkeletalMesh>("SK_OA_Player");
        var view = PlayerAsset<USkeletalMesh>("SK_OA_View");
        var costume = PlayerAsset<UMaterialInterface>("M_OA_Player");
        if (world is null || view is null || costume is null) return;
        var stride = PlayerAsset<USkeletalMesh>("SK_OA_StrideHands") ?? PlayerAsset<USkeletalMesh>("SK_OA_Stride") ?? view;
        foreach (string side in new[] { "l", "r" })
            foreach (string finger in new[] { "thumb", "index", "middle", "ring", "pinky" })
            {
                var proximal = new FName($"{finger}_01_{side}");
                var middle = new FName($"{finger}_02_{side}");
                var distal = new FName($"{finger}_03_{side}");
                fingerBones.Add(proximal);
                fingerBones.Add(middle);
                fingerBones.Add(distal);
                if (finger != "thumb")
                {
                    // The jump animation curls the palm as well as the individual fingers.
                    if (MotionLab) fingerBones.Add(new FName($"{finger}_metacarpal_{side}"));
                    (side == "l" ? leftDigits : rightDigits).Add((proximal, middle, distal));
                }
            }
        viewModel = FirstPersonModel(player);
        if (viewModel is null) return;
        player!.Mesh.SetSkinnedAssetAndUpdate(world, true);
        viewModel.SetSkinnedAssetAndUpdate(view, true);
        player.Mesh.SetMaterial(0, costume);
        viewModel.SetMaterial(0, costume);
        viewModel.BoundsScale = 3;
        viewModel.VisibilityBasedAnimTickOption = EVisibilityBasedAnimTickOption.AlwaysTickPoseAndRefreshBones;
        movingArms = player.AddComponentByClass<UPoseableMeshComponent>(true, FTransform.Identity, component =>
        {
            component.SetSkinnedAssetAndUpdate(stride, true);
            component.SetMaterial(0, costume);
            component.BoundsScale = 3;
            component.CollisionEnabled = ECollisionEnabled.NoCollision;
            component.CastShadow = false;
            component.OnlyOwnerSee = true;
            component.VisibleInRayTracing = false;
            component.FirstPersonPrimitiveType = EFirstPersonPrimitiveType.FirstPerson;
            component.SetVisibility(false);
        });
        if (!Mount(movingArms, player.Mesh, default))
        {
            movingArms.DestroyComponent(player);
            movingArms = null;
        }
    }

    private void PlayMotionCues(FirstPersonMotion motion)
    {
        if (MovementCues.Count != 6) return;
        if (motion.Footfall)
        {
            float volume = (float)(.14 + .15 * motion.Drive + .065 * motion.Run);
            if (MotionLab && labLow) volume *= .24f;
            UGameplayStatics.PlaySound2D(MovementCues[soleIndex], volume, (float)(.94 + .13 * motion.Run));
            if (motion.Run > .35)
                UGameplayStatics.PlaySound2D(MovementCues[5], .043f, 1 + .04f * soleIndex);
            soleIndex = (soleIndex + 1) % 4;
        }
        if (motion.Takeoff) UGameplayStatics.PlaySound2D(MovementCues[5], .12f, .92f);
        if (motion.Landing > .08)
            UGameplayStatics.PlaySound2D(MovementCues[4], (float)(.12 + .38 * motion.Landing));
    }

    private void EndArmPose()
    {
        if (!posingArms) return;
        if (movingArms is not null && SystemLibrary.IsValid(movingArms)) movingArms.SetVisibility(false);
        if (viewModel is not null && SystemLibrary.IsValid(viewModel)) viewModel.SetVisibility(true, false);
        posingArms = false;
    }

    private void SwingArms(FirstPersonMotion motion, FVector right)
    {
        // Lab blends to a relaxed idle pose instead of switching meshes at low speed.
        double drive = MotionLab ? 1 : motion.Drive;
        if ((HasGun && !MotionLab) || drive < .02 || movingArms is null || viewModel is null ||
            !SystemLibrary.IsValid(movingArms) || !SystemLibrary.IsValid(viewModel))
        {
            EndArmPose();
            return;
        }
        movingArms.CopyPoseFromSkeletalComponent(viewModel);
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        FVector Joint(FName bone) => movingArms.GetBoneLocationByName(bone, space);
        double weight = Math.Clamp(drive * 1.38, 0, 1);
        double relax = Math.Min(1, weight * 1.5);
        foreach (var finger in fingerBones)
        {
            if (relax >= 1)
            {
                movingArms.ResetBoneTransformByName(finger);
                continue;
            }
            var animated = new FQuat(movingArms.GetBoneRotationByName(finger, space));
            movingArms.ResetBoneTransformByName(finger);
            var relaxed = new FQuat(movingArms.GetBoneRotationByName(finger, space));
            movingArms.SetBoneRotationByName(finger, new FRotator(FQuat.Slerp(animated, relaxed, relax)), space);
        }
        var eye = bodyEye!.GetSocketLocation(default);
        var view = controller!.ControlRotation;
        if (MotionLab)
        {
            right = MathLibrary.GetRightVector(view);
            // The template keeps its animation standing when the capsule crouches.
            // Translate only the owner-visible mesh, never the camera's source skeleton.
            var root = player!.Mesh.GetSocketLocation(default);
            double shoulderZ = .5 * (Joint("upperarm_l").Z + Joint("upperarm_r").Z);
            double localZ = shoulderZ - movingArms.GetSocketLocation(default).Z;
            // During a sentry finisher the eye passes the capsule. Keep the view-only
            // mesh bounds with the hands while the world body stays in place.
            if (ExecutingSentry) { root.X = eye.X; root.Y = eye.Y; }
            root.Z = eye.Z - 23.5 - localZ;
            movingArms.SetWorldLocation(root,false,out _,true);
        }
        var ahead = MathLibrary.GetForwardVector(view);
        var up = FVector.Cross(ahead, right);
        void AimJoint(FName bone, FName child, FVector target, double influence = 1)
        {
            var origin = Joint(bone);
            var current = FVector.Normalize(Joint(child) - origin);
            var desired = FVector.Normalize(target - origin);
            var turn = new FQuat(FVector.Cross(current, desired), 1 + FVector.Dot(current, desired));
            if (turn.Length() < .0001) return;
            var original = new FQuat(movingArms.GetBoneRotationByName(bone, space));
            var offset = FQuat.Slerp(FQuat.Identity, FQuat.Normalize(turn), weight*influence);
            movingArms.SetBoneRotationByName(bone, new FRotator(offset * original), space);
        }
        void Reach(FName upper, FName lower, FName hand, FName knuckle, int side)
        {
            if (MotionLab)
            {
                movingArms.ResetBoneTransformByName(lower);
                movingArms.ResetBoneTransformByName(hand);
            }
            var shoulder = Joint(upper);
            double humerus = (Joint(lower) - shoulder).Length();
            double forearm = (Joint(hand) - Joint(lower)).Length();
            if (humerus < 1 || forearm < 1) return;
            double lead = .5 - .5 * side * motion.Swing;
            var outside = right * side;
            var wrist = eye + ahead * (22 + lead * 13) + outside * (27 - lead * 8)
                - up * (25 - 13 * lead - 3 * motion.Run);
            var pose = MotionLab ? LabArmPose(motion,side) : default;
            var dash = MotionLab && labDashHands ? PoseLabDash(side) : default;
            if (dash.Weight>0) pose = dash.Blend(pose);
            if (MotionLab)
                wrist = eye + ahead * pose.Wrist.X + outside * pose.Wrist.Y + up * pose.Wrist.Z;
            double frame = Math.Max(pose.Token,pose.Gesture);
            // A cut and a pistol both steer the forearm from the palm. Only
            // the pistol uses a trigger finger and its own thumb placement.
            bool guided = pose.Token > 0 && pose.PistolPalm.Length() > .5;
            bool pistol = guided && labHandTool==3;
            FVector InView(FVector local) => ahead*local.X + outside*local.Y + up*local.Z;
            var palmAxis = guided ? InView(pose.PistolPalm.RotateVector(new FVector(1,0,0))) : default;
            // A blade keeps the middle knuckle in line with the forearm.
            // Only HUSH needs the lateral elbow offset for its grip.
            var forearmAxis = pistol ? FVector.Normalize(palmAxis - outside*.20) : palmAxis;
            if (guided && labStabbing)
            {
                double thrust = BladeDrive(labTakeTime);
                // Leave clearance for the forearm as the edge turns toward the lens.
                forearmAxis = FVector.Normalize(palmAxis+(up*.42-outside*.23)*thrust);
            }
            // Reach through the elbow on the pulling hand as well. Otherwise the
            // arm folds under the lens and the wrist has to take all the bend.
            bool turning = labStabbing || (KneelingExtraction && !PinFromBehind);
            bool hook = side<0 && (labStabbing || RearExtraction || (KneelingExtraction && labTakeTime<PinLoad));
            double guideWeight = hook ? pose.Brace : guided ? pose.Token : 0;
            double acrossBody = hook && turning ? CrossBodyReach(labTakeTime) : 0;
            if (hook)
            {
                forearmAxis = FVector.Normalize(ahead-outside*(turning ? .48+.08*ShoulderPull(labTakeTime)+.08*acrossBody : .23)
                    +up*(turning ? .12+.29*acrossBody : .39));
            }
            // Guide the elbow from the same side of the screen as its shoulder.
            // A low elbow pole alone would push the whole forearm across the lens.
            double sweep = dash.Weight*RampLab(-dash.Wrist.Y,-12,6);
            if (sweep>0)
            {
                bool lowerArm = labDashLocal.X<-.985 && side>0;
                var reachAxis = InView(new FVector(.51,-.8,lowerArm ? -.05 : .42));
                forearmAxis += (FVector.Normalize(reachAxis)-forearmAxis)*sweep;
                forearmAxis = FVector.Normalize(forearmAxis);
                guideWeight = Math.Max(guideWeight,sweep);
            }
            var elbowGuide = wrist - forearmAxis*forearm;
            if (MotionLab)
            {
                var rest = eye - ahead*17.5 + outside*19 - up*23.5;
                // Let the shoulder travel with a long reach, keeping both arm segments at rest length.
                if (dash.Weight>0)
                {
                    rest += (ahead*7 + up*3)*dash.Weight;
                }
                // Give the elbow room when reaching across the opponent's chest.
                if (hook && turning)
                    rest += (outside*23+up*11)*RampLab(labTakeTime,0,GrabAt)*(1-RampLab(labTakeTime,ShoveAt,TurnEnd));
                if (guideWeight>0)
                {
                    // Move the view-only shoulder on the upper-arm sphere, preserving both bone lengths.
                    var goal = elbowGuide + FVector.Normalize(rest-elbowGuide)*humerus;
                    rest += (goal-rest)*guideWeight;
                }
                shoulder = rest;
                movingArms.SetBoneLocationByName(upper,shoulder,space);
                // AimJoint preserves the source twist. Seed both segments from the same
                // view-local standing pose, independent of jump and landing animation.
                var neutral = side < 0 ? LabLeftArmRest : LabRightArmRest;
                var basis = view.ToQuaternion;
                movingArms.SetBoneRotationByName(upper,new FRotator(basis * neutral.Upper),space);
                movingArms.SetBoneRotationByName(lower,new FRotator(basis * neutral.Lower),space);
            }
            var reach = wrist - shoulder;
            double distance = Math.Clamp(reach.Length(), Math.Abs(humerus - forearm) + .1, humerus + forearm - .1);
            var axis = FVector.Normalize(reach);
            var pole = outside * (.5 + pose.Brace * .36 + frame * .75) - up;
            if (guideWeight>0)
                pole += (FVector.Normalize(elbowGuide-shoulder)-pole)*guideWeight;
            var bend = FVector.Normalize(pole - axis * FVector.Dot(pole, axis));
            double along = (humerus * humerus - forearm * forearm + distance * distance) / (2 * distance);
            var elbow = shoulder + axis * along + bend * Math.Sqrt(Math.Max(0, humerus * humerus - along * along));
            AimJoint(upper, lower, elbow);
            AimJoint(lower, hand, shoulder + axis * distance);
            double pump = pose.Fist;
            var fingers = MotionLab ? ahead - outside * (.28-.13*pose.Brace) + up*pose.Pitch
                : ahead * 8 - outside * 3 + up;
            if (pump + frame > 0)
            {
                // Follow the forearm while changing from a closed grip to an open hand.
                var fore = FVector.Normalize(Joint(hand) - Joint(lower));
                var neutral = FVector.Normalize(fore - up*.085 - outside*.06);
                var grip = guided ? palmAxis
                    : FVector.Normalize(fore - up*.14 - outside*.10);
                var reachHand = FVector.Normalize(fore - up*.14 + outside*.1);
                fingers = FVector.Normalize(fingers)*(1-pump-frame) + neutral*pump + grip*pose.Token
                    + reachHand*(frame-pose.Token);
            }
            if (hook)
                fingers += (FVector.Normalize(forearmAxis-up*.045)-fingers)*guideWeight;
            if (dash.Weight>0) fingers += (InView(dash.Fingers)-fingers)*dash.Weight;
            AimJoint(hand, knuckle, Joint(hand) + fingers);
            var palm = FVector.Normalize(Joint(knuckle) - Joint(hand));
            var edge = side < 0 ? Joint("index_01_l") - Joint("pinky_01_l")
                                : Joint("index_01_r") - Joint("pinky_01_r");
            var thumbUp = up * (1 - .95 * pose.Brace)
                - outside * (.55 + pose.Brace * .45 - .17*pump - .48*pose.Reader);
            if (guided)
                thumbUp += (InView(pose.PistolPalm.RotateVector(new FVector(0,0,1))) - thumbUp)*pose.Token;
            if (hook)
            {
                // Keep the palm against the shoulder as the wrist moves back to the left.
                var press = -outside-up*(.28-.14*acrossBody);
                thumbUp += (press-thumbUp)*guideWeight;
            }
            if (dash.Weight>0) thumbUp += (InView(dash.Thumb)-thumbUp)*dash.Weight;
            edge -= palm * FVector.Dot(palm, edge);
            thumbUp -= palm * FVector.Dot(palm, thumbUp);
            double roll = Math.Atan2(FVector.Dot(palm, FVector.Cross(edge, thumbUp)), FVector.Dot(edge, thumbUp));
            double maxRoll = MotionLab ? Math.PI : 1.4;
            var correction = FQuat.CreateFromAxisAngle(palm, Math.Clamp(roll, -maxRoll, maxRoll) * weight);
            var rotation = new FQuat(movingArms.GetBoneRotationByName(hand, space));
            double gripRoll = hook ? guideWeight : guided ? pose.Token
                : MotionLab && side < 0 ? LabReloadSupport : 0;
            gripRoll += (1-gripRoll)*dash.Weight;
            if (gripRoll > 0)
            {
                // Rotate about the elbow-wrist line, then restore the solved hand orientation
                // so both the gun grip and the support hand stay on their authored paths.
                var axisToWrist = FVector.Normalize(Joint(hand) - Joint(lower));
                var forearmRoll = FQuat.CreateFromAxisAngle(axisToWrist, roll * .85 * gripRoll);
                var forearmRotation = new FQuat(movingArms.GetBoneRotationByName(lower,space));
                movingArms.SetBoneRotationByName(lower,new FRotator(forearmRoll * forearmRotation),space);
            }
            movingArms.SetBoneRotationByName(hand, new FRotator(correction * rotation), space);
            var forward = FVector.Normalize(Joint(knuckle) - Joint(hand));
            var across = side < 0 ? Joint("index_01_l") - Joint("pinky_01_l")
                                  : Joint("index_01_r") - Joint("pinky_01_r");
            var inward = FVector.Normalize(FVector.Cross(forward, across)) * side;
            var hinge = FVector.Normalize(FVector.Cross(forward, inward));
            var axisUp = -hinge*side;
            if (MotionLab) BindLabProp(hand,side,forward,inward,axisUp);
            double tension = MotionLab ? -.16 * pose.Open : .09 * motion.Run + .06 * lead;
            double closed = pose.Fist + pose.Token + pose.Reader;
            double BlendGrip(double initial, double fist, double token, double reader) =>
                initial*(1-closed) + fist*pose.Fist + token*pose.Token + reader*pose.Reader;
            var thumb = side < 0 ? new FName("thumb_03_l") : new FName("thumb_03_r");
            var thumbRotation = new FQuat(movingArms.GetBoneRotationByName(thumb, space));
            var thumbCurl = FQuat.CreateFromAxisAngle(inward, -side * (.35+tension) * weight * (1-closed));
            movingArms.SetBoneRotationByName(thumb, new FRotator(thumbCurl * thumbRotation), space);
            if (closed > .001)
            {
                FName root = side < 0 ? "thumb_01_l" : "thumb_01_r";
                FName middle = side < 0 ? "thumb_02_l" : "thumb_02_r";
                FVector Direction(FVector fist, FVector token, FVector reader)
                {
                    var local = (fist*pose.Fist + token*pose.Token + reader*pose.Reader)/closed;
                    return forward*local.X + inward*local.Y + axisUp*local.Z;
                }
                AimJoint(root,middle,Joint(root) + Direction(new(.72,.56,.2),
                    pistol ? new(.87,.50,.16) : new(.50,.76,.36),new(-.38,.87,.30)),closed);
                AimJoint(middle,thumb,Joint(middle) + Direction(new(.48,.7,-.55),
                    pistol ? new(.92,.36,-.10) : new(.92,.25,.21),new(.39,.88,-.24)),closed);
                // The terminal bone is offset from the incoming segment. Use its actual axis
                // (+X left, -X right) for every grip.
                var tip = new FQuat(movingArms.GetBoneRotationByName(thumb,space));
                var from = tip.RotateVector(new FVector(-side,0,0));
                var to = FVector.Normalize(Direction(new(.16,-.27,-.95),
                    pistol ? new(.81,.15,-.41) : new(.84,-.16,-.48),new(.71,.12,-.69)));
                var turn = new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
                if (turn.Length() > .0001)
                {
                    var delta = FQuat.Slerp(FQuat.Identity,FQuat.Normalize(turn),closed);
                    movingArms.SetBoneRotationByName(thumb,new FRotator(delta*tip),space);
                }
            }
            double wrap = hook ? guideWeight*(RearExtraction ? RearClamp : RampLab(labTakeTime,GripAt,.39)) : 0;
            double tensionPull = hook ? (RearExtraction ? RearLoad : ShoulderPull(labTakeTime)) : 0;
            if (hook)
            {
                // The thumb stays on the near face while the fingers fold over
                // the opposite edge. Do not pinch the thumb into the index finger.
                double pinch = RearExtraction ? wrap : guideWeight*RampLab(labTakeTime,GripAt-.06,.39);
                AimJoint("thumb_01_l","thumb_02_l",Joint("thumb_01_l")+ahead*.17+right*.73-up*.29,pinch);
                AimJoint("thumb_02_l",thumb,Joint("thumb_02_l")+ahead*.79-right*.06-up*.46,pinch);
            }
            var digits = side < 0 ? leftDigits : rightDigits;
            for (int digit = 0; digit < digits.Count; digit++)
            {
                var (baseJoint, middle, tip) = digits[digit];
                double relaxed = (.54 + digit * .08) * (1 - .57 * pose.Open) + tension
                    + .09*digit*pose.Gesture;
                // The middle and ring fingers start further from the bayonet
                // than the index and little fingers. Wrap each phalanx around
                // the grip without forcing the last joint back into the palm.
                var bladeCurl = digit switch
                {
                    0 => (Base:1.34, Middle:2.91, Tip:.62),
                    1 => (Base:1.53, Middle:2.97, Tip:.60),
                    2 => (Base:1.55, Middle:2.89, Tip:.64),
                    _ => (Base:1.41, Middle:2.80, Tip:.62)
                };
                double gripCurl = pistol ? 1.50 - digit*.032 : bladeCurl.Base;
                double curl = BlendGrip(relaxed,1.61 + digit*.035,gripCurl,1.38 - digit*.12);
                if (hook)
                    curl += (.50+.055*digit+.12*tensionPull-curl)*wrap;
                var gather = FVector.Normalize(across) * ((digit - 1.5) *
                    (MotionLab ? BlendGrip(.044-.095*pose.Open-.07*pose.Gesture,.15,pistol ? .075 : .060,.036) : .095));
                var proximal = forward * Math.Cos(curl) + inward * Math.Sin(curl) + gather;
                double bendAngle = BlendGrip(relaxed + (.72 + digit*.05)*(1-.61*pose.Open) + tension,
                    3.52 + digit*.043,pistol ? 3.15 - digit*.07 : bladeCurl.Middle,1.7 - digit*.08);
                if (hook)
                    bendAngle += (1.47+.06*digit+.23*tensionPull-bendAngle)*wrap;
                var distal = forward * Math.Cos(bendAngle) + inward * Math.Sin(bendAngle) + gather;
                // The HUSH index has a separate silhouette above the three curled fingers.
                if (pistol && digit==0)
                {
                    proximal += (forward*.70 + inward*.46 - axisUp*.57 - proximal)*pose.Token;
                    distal += (inward - axisUp*.04 - distal)*pose.Token;
                }
                AimJoint(baseJoint, middle, Joint(baseJoint) + proximal);
                AimJoint(middle, tip, Joint(middle) + distal);
                var tipRotation = new FQuat(movingArms.GetBoneRotationByName(tip, space));
                var tipCurl = FQuat.CreateFromAxisAngle(hinge, BlendGrip(.23+tension,1.01,pistol ? 1.23 : bladeCurl.Tip,.74)*weight);
                movingArms.SetBoneRotationByName(tip, new FRotator(tipCurl * tipRotation), space);
            }
        }
        Reach("upperarm_l", "lowerarm_l", "hand_l", "middle_01_l", -1);
        if (labStabbing)
            SeatLabGrip(RampLab(labTakeTime,.075,GripAt)-RampLab(labTakeTime,KnifeOutAt+.025,CollapseAt+.115));
        else if (RearExtraction) SeatLabGrip(RearClamp);
        Reach("upperarm_r", "lowerarm_r", "hand_r", "middle_01_r", 1);
        if (RearExtraction)
            SeatLabGrip(RampLab(labTakeTime,.32,.56)-RampLab(labTakeTime,3.62,ThrowAt),true);
        if (posingArms) return;
        viewModel.SetVisibility(false, false);
        movingArms.SetVisibility(true);
        posingArms = true;
    }

    private bool CanDriveBodyView => Initialized && Transition == 0 && !FirstReturnActive &&
        GuideShot == 0 && !VistaActive && !RecordsOpen && !RemoteActive && !GMOpen &&
        !PuzzleSubmitting && controller!.ViewTarget == player;

    private void TickBodyMotion(float delta)
    {
        // Keep tracking key edges across view changes only for the two-room toggle.
        bool leftPressed = !MotionLab && FreshPress("LeftShift", ref leftShiftHeld);
        bool rightPressed = !MotionLab && FreshPress("RightShift", ref rightShiftHeld);
        if (!presentationReady && Initialized) InitializePlayerPresentation();
        if (!CanDriveBodyView)
        {
            StopBodyMotion();
            return;
        }
        var movement = player!.CharacterMovement;
        if (bodyMotion is null)
        {
            bodyEye = player.GetComponentsByClass<UCameraComponent>().FirstOrDefault();
            if (bodyEye is null) return;
            originalEye = bodyEye.RelativeLocation;
            restingFov = bodyEye.FieldOfView;
            originalSpeed = movement.MaxWalkSpeed;
            originalAcceleration = movement.MaxAcceleration;
            originalBraking = movement.BrakingDecelerationWalking;
            var profile = MotionLab ? LabProfile : Traversal;
            movement.MaxAcceleration = profile.Acceleration;
            movement.BrakingDecelerationWalking = profile.Braking;
            bodyMotion = new(profile);
        }
        if (bodyEye is null || !SystemLibrary.IsValid(bodyEye))
        {
            StopBodyMotion();
            return;
        }
        var yaw = new FRotator(0, player.ActorRotation.Yaw, 0);
        var ahead = MathLibrary.GetForwardVector(yaw);
        var right = MathLibrary.GetRightVector(yaw);
        if (MotionLab) TickLabDash(delta,ahead,right);
        else if (leftPressed || rightPressed) SprintEnabled = !SprintEnabled;
        var velocity = movement.Velocity;
        var frame = bodyMotion.Step(delta, velocity.X * ahead.X + velocity.Y * ahead.Y,
            velocity.X * right.X + velocity.Y * right.Y, velocity.Z, movement.IsFalling(), SprintEnabled);
        movement.MaxWalkSpeed = frame.SpeedLimit;
        if (MotionLab && labDashing) DriveLabDash();
        else PlayMotionCues(bodyMotion);
        if (!MotionLab) SwingArms(bodyMotion, right);
        bodyEye.FieldOfView = restingFov + frame.FovOffset;
        var offset = ahead * frame.Forward + right * frame.Side + new FVector(0, 0, frame.Height);
        if (MotionLab) ApplyLabView(ref offset, delta);
        var parent = bodyEye.AttachParent;
        if (parent is not null)
            offset = MathLibrary.InverseTransformDirection(parent.GetSocketTransform(bodyEye.AttachSocketName), offset);
        bodyEye.SetRelativeLocation(originalEye + offset, false, out _, true);
        if (MotionLab) SwingArms(bodyMotion, right);
    }

    private void StopBodyMotion()
    {
        SprintEnabled = false;
        if (MotionLab) ResetLabDash();
        if (bodyMotion is null) return;
        EndArmPose();
        soleIndex = 0;
        if (bodyEye is not null && SystemLibrary.IsValid(bodyEye))
        {
            bodyEye.SetRelativeLocation(originalEye, false, out _, true);
            bodyEye.FieldOfView = restingFov;
        }
        if (Alive(player))
        {
            var movement = player!.CharacterMovement;
            movement.MaxWalkSpeed = originalSpeed;
            movement.MaxAcceleration = originalAcceleration;
            movement.BrakingDecelerationWalking = originalBraking;
        }
        bodyEye = null;
        bodyMotion = null;
    }
}
