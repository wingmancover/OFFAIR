using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double CutContact = .175, CutLength = .425, RiposteContact = .235, RiposteLength = .59;
    private int labNextCut = 1;

    // Both directions use the same right-hand grip. The wrist drives the blade
    // socket, and the existing palm-guided arm solve carries the twist to the elbow.
    private LabHand PoseLabCut(LabHand pose)
    {
        double guard = SmoothLab(labHighGuard);
        double load = LabGuardLoad;
        var ready = new FVector(30,20,-14+.25*Math.Sin(labTime*3));
        var cover = new FVector(24,13,-7)+new FVector(-2,-2,-3)*load;
        var wrist = ready+(cover-ready)*guard;
        var palm = new FRotator(9+guard*9,-16-guard*12,-23+guard*39).ToQuaternion;
        // Leave the first cut low across the body briefly. A quick backhand
        // then starts here rather than crossing the frame twice between hits.
        double carry = labStrikeSide==0 ? (labNextCut<0 ? RampLab(labReadyTime,0,.19) : 0)
            : labCounterStrike ? 0 : labStrikeSide>0 ? RampLab(labStrikeAge,.25,CutLength) : labJabFlow;
        carry *= 1-guard;
        wrist += (new FVector(28,-7,-16)-wrist)*carry;
        palm = FQuat.Slerp(palm,new FRotator(-8,-42,-14).ToQuaternion,carry);
        if (labStrikeSide!=0)
        {
            double hit = LabStrikeContact;
            double t = labStrikeAge;
            // A short catch at contact is visual only. It cannot re-trigger the hit.
            if (labImpact is LabImpact.Cut or LabImpact.Riposte && t>hit)
                t -= Math.Min(.032,t-hit)*(1-RampLab(t-hit,.032,.122));
            bool rise = labCounterStrike;
            bool right = labStrikeSide>0;
            double wind = rise ? .115 : .072;
            double end = hit+(rise ? .135 : .09);
            double weight = RampLab(t,0,wind)-RampLab(t,end,LabStrikeLength);
            double sweep = RampLab(t,wind,end);
            double drive = 4*sweep*(1-sweep);
            var from = rise ? new FVector(26,right ? 18 : -6,-24)
                : right ? new FVector(26,27,-8) : new FVector(29,-10,-13);
            var to = rise ? new FVector(29,right ? -7 : 19,1)
                : right ? new FVector(30,-11,-16) : new FVector(25,26,-14);
            var arc = from+(to-from)*sweep+new FVector(11*drive,0,(right && !rise ? 5 : 2)*drive);
            wrist += (arc-wrist)*weight;
            double pitch = (rise ? -17+32*sweep : 11-19*sweep)-7*drive;
            double yaw = (right ? -9-34*sweep : -42+46*sweep);
            double roll = rise ? -22*labStrikeSide : right ? -29-34*drive : 17+23*drive;
            palm = FQuat.Slerp(palm,new FRotator(pitch,yaw,roll).ToQuaternion,weight);
        }
        double amount = SmoothLab(labGuard);
        return pose with {
            Wrist = pose.Wrist+(wrist-pose.Wrist)*amount,
            Token = 1, Fist = 0, Gesture = 0, Open = 0,
            PistolPalm = FQuat.Slerp(new FRotator(14,-10,-21).ToQuaternion,palm,amount)
        };
    }
}
