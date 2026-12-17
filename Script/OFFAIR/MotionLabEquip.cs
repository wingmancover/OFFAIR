using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // LabTool is the player's choice. The hand changes sockets only below the frame.
    // Keep the existing Blueprint slot IDs. Both old melee keys now select
    // slot 2. Only the physical blade's presence determines its move set.
    private bool labMeleeHeld, labAltMeleeHeld, labPistolHeld;
    private int labHandTool = 2;
    private bool LabMeleeEquipped => LabTool==2;
    private bool LabBladeEquipped => LabMeleeEquipped && LabDiscReady;
    private bool LabFistsEquipped => LabMeleeEquipped && !LabDiscReady;
    private bool LabHandHasProp => labHandTool==2 ? LabDiscReady : labHandTool==3 && HasGun;
    private double labDraw = 1;
    private LabHand? labCarryPose;
    internal bool LabSwitching => labHandTool != LabTool || labDraw < 1;

    // Sample even when the wheel or camera owns input. Preserve held edges across retries.
    private int ReadLabSlot()
    {
        bool melee = FreshPress("One",ref labMeleeHeld);
        bool alternate = FreshPress("Two",ref labAltMeleeHeld);
        bool pistol = FreshPress("Three",ref labPistolHeld);
        return pistol ? 3 : melee || alternate ? 2 : 0;
    }

    private void ResetLabSwitch()
    {
        labHandTool = LabTool;
        labDraw = 1;
        labCarryPose = null;
    }

    private void RecoverLabBlade()
    {
        ReleaseLabDisc();
        CancelLabThrow();
        LabDiscReady = true;
        // Don't take a pistol away or interrupt a draw already in progress.
        if (!LabMeleeEquipped || labHandTool!=2) return;
        ClearLabFight();
        labWaitForAimUp = labAimButton.Held;
        labCarryPose = null;
        labDraw = 0;
        labEquip = 1;
    }

    private void TickLabSwitch(double seconds)
    {
        if (labHandTool != LabTool)
        {
            // Re-selecting the outgoing slot reverses the same curve. Never queue stale draws.
            double stow = labHandTool switch { 3 => .18, 2 when LabDiscReady => .16, _ => .075 };
            if (seconds < labDraw*stow)
            {
                labDraw -= seconds/stow;
                return;
            }
            seconds -= labDraw*stow;
            labHandTool = LabTool;
            labCarryPose = null;
            labDraw = 0;
            labEquip = LabHandHasProp ? 1 : 0;
            if (MovementCues.Count == 6)
                UGameplayStatics.PlaySound2D(MovementCues[5],.14f,labHandTool == 3 ? .93f : 1.15f);
        }
        double draw = labHandTool switch { 3 => .26, 2 when LabDiscReady => .235, _ => .145 };
        labDraw = Math.Min(1,labDraw+seconds/draw);
    }

    private LabHand PoseLabSwitch(LabHand pose)
    {
        if (!LabSwitching)
        {
            // Capture the actual pose, including an interrupted reload or aimed hold.
            labCarryPose = pose;
            return pose;
        }
        if (labHandTool != LabTool && labCarryPose is { } carry) pose = carry;

        // A short lift leads the stow and settles the draw. The grip stays closed until
        // both long silhouettes are clear, even while the running hand swings forward.
        // Spend the fast part of the arc below the frame, leaving time for the visible draw.
        double lower = Math.Max(0,1-labDraw/.82);
        double drop = lower*lower;
        double lift = RampLab(labDraw,.45,.82)-RampLab(labDraw,.82,1);
        double arc = 4*drop*(1-drop);
        bool pistol = labHandTool == 3;
        var rest = pistol ? new FVector(21,26,-39) : new FVector(20,29,-45);
        var wrist = pose.Wrist + (rest-pose.Wrist)*drop
            + new FVector(1.8*arc+.35*lift, -1.65*arc-.38*lift, 1.8*arc+1.12*lift);
        if (!pistol || pose.PistolPalm.Length() < .5) return pose with { Wrist = wrist };

        // Turn the whole grip, letting the arm solver follow the palm and the attached mesh.
        var tucked = new FRotator(-32,9,29).ToQuaternion*LabPistolPalm;
        return pose with { Wrist = wrist, PistolPalm = FQuat.Slerp(pose.PistolPalm,tucked,drop) };
    }
}
