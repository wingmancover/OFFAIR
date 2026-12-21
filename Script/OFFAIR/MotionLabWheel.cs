using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const float LabWheelDelay = .20f;
    private bool labTabHeld;
    internal bool LabAbilities { get; private set; }
    internal bool LabCameraEquipped { get; private set; }
    // The two pages share dial coordinates, never equipment state.
    internal int LabWheelEquipped => LabAbilities ? (LabCameraEquipped ? 2 : 3) : LabTool;
    private float labTabTime;
    private TStrongObjectPtr<UTexture2D>? labWheelSheet, labAbilitySheet;
    internal UTexture2D? LabWheelSheet => (LabAbilities ? labAbilitySheet : labWheelSheet)?.Value;
    internal bool LabWheelOpen { get; private set; }
    internal int LabWheelSlot { get; private set; }
    internal double LabWheelAngle { get; private set; }
    internal float LabWheelFade => (float)RampLab(labTabTime,LabWheelDelay,LabWheelDelay+.10);
    internal bool LabAvailable(int slot) => LabAbilities
        ? slot==3 || (slot==2 && LabLinked && !LabPuckOut)
        : slot is 1 or 2 || (slot==3 && HasGun);
    private double wheelX, wheelY;

    private void CloseLabWheel()
    {
        if (LabWheelOpen && Alive(controller)) controller!.IgnoreLookInput = false;
        LabWheelOpen = LabAbilities = false;
        LabWheelSlot = 0;
        wheelX = wheelY = labTabTime = 0;
    }

    // Only the wheel holds a look lock. A tap is resolved on release, never on key repeat.
    private bool TickLabWheel(float delta,bool alternatePressed)
    {
        bool down = controller!.IsInputKeyDown(new FKey("Tab"));
        bool pressed = !labTabHeld && (down || LabPress("Tab"));
        // Releasing the mouse can briefly mask a still-held Tab. Confirm the
        // release on a second sample before committing or resetting this page.
        bool settling = LabWheelOpen && labTabHeld && !down;
        labTabHeld = down;
        if (settling) return true;
        if (CarryingLabSentry) { CloseLabWheel(); return false; }
        if (!down)
        {
            bool wasOpen = LabWheelOpen;
            if (wasOpen)
            {
                if (LabAbilities)
                {
                    if (LabAvailable(LabWheelSlot)) LabCameraEquipped = LabWheelSlot==2;
                    else if (LabWheelSlot==2)
                        LabMessage(LabLinked ? "Recover your pocket cam first" : "Collect the earpiece + signal key");
                }
                else if (LabAvailable(LabWheelSlot)) LabTool = LabWheelSlot;
                else if (LabWheelSlot != 0)
                    LabMessage("HUSH locked   /   visit the range");
            }
            else if (labTabTime>0 || pressed) LabControls = !LabControls;
            if (wasOpen || labTabTime>0) CloseLabWheel();
            return wasOpen;
        }
        if (!pressed && labTabTime==0) return false; // Held through a reset.
        labTabTime += delta;
        if (labTabTime < LabWheelDelay) return false;
        if (RemoteActive || labClimbing || LabSliding || labTakeTarget is not null || LabWheelSheet is null)
        {
            CloseLabWheel();
            return false;
        }
        if (!LabWheelOpen)
        {
            LabControls = false;
            CancelLabSignal();
            LabWheelOpen = true;
            controller.IgnoreLookInput = true;
        }
        if (labAimButton.Held) labWaitForAimUp = true;
        if (alternatePressed)
        {
            LabAbilities = !LabAbilities;
            wheelX = wheelY = 0;
            LabWheelSlot = 0;
            return true;
        }
        wheelX += controller.GetInputVectorKeyState(new FKey("MouseX")).X;
        wheelY += controller.GetInputVectorKeyState(new FKey("MouseY")).X;
        double length = Math.Sqrt(wheelX*wheelX + wheelY*wheelY);
        if (length>64) { wheelX *= 64/length; wheelY *= 64/length; }
        LabWheelAngle = Math.Atan2(wheelX, wheelY);
        LabWheelSlot = length < 9 ? 0 : WheelSector(LabWheelAngle,LabAbilities);
        return true;
    }

    private static int WheelSector(double angle,bool abilities) =>
        !abilities && Math.Abs(angle)<Math.PI/3 ? 1 : angle<0 ? 2 : 3;

    // Each page has its own atlas. Base dial in tile 0 and one accent mask per sector.
    private static UTexture2D MakeLabWheel(bool abilities)
    {
        const int size = 704, width = size*2;
        var pixels = new byte[18+width*width*4];
        pixels[2] = 2;
        pixels[12] = pixels[14] = (byte)(width & 255);
        pixels[13] = pixels[15] = width >> 8;
        pixels[16] = 32;
        pixels[17] = 40; // Top left origin, BGRA.
        for (int y=0; y<size; ++y)
        for (int x=0; x<size; ++x)
        {
            double dx=x+.5-size/2, dy=size/2-y-.5;
            double r=Math.Sqrt(dx*dx+dy*dy);
            if (r>343) continue;
            int index=18+(y*width+x)*4;
            void Paint(byte red,byte green,byte blue,byte opacity)
            {
                pixels[index]=blue; pixels[index+1]=green;
                pixels[index+2]=red; pixels[index+3]=opacity;
            }
            if (r<137)
            {
                if (r>135 || r is > 126 and < 127) Paint(143,183,186,170);
                else Paint(7,14,20,237);
                continue;
            }
            double a=Math.Abs(Math.Atan2(dx,dy));
            double edge=abilities ? Math.Abs(dx) : r*Math.Sin(Math.Min(Math.Abs(a-Math.PI/3),Math.PI-a));
            if (edge<3 || r<144) continue;
            if (r>320)
            {
                double tick=Math.Abs(Math.IEEERemainder(a,Math.Tau/90))*r;
                if (tick<1.3 && r< (Math.Abs(Math.IEEERemainder(a,Math.Tau/18))<.015 ? 343 : 334))
                    Paint(196,219,219,200);
                continue;
            }
            if (r>316 || r<146 || edge<4.4) Paint(160,190,194,192);
            else Paint(12,25,35,(byte)(223-.19*(r-144)));
            int slot=WheelSector(Math.Atan2(dx,dy),abilities);
            index+=((slot&1)+(slot>>1)*width)*size*4;
            byte alpha = r>309 || r<147 || edge<5 ? (byte)255 : (byte)(41+.50*(r-144));
            Paint(255,255,255,alpha);
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }
}

public partial class ARegionHUD
{
    private void DrawLabWheel(ARegionLoopDirector stage,UTexture2D sheet)
    {
        float cx=viewW*.5f, cy=viewH*.5f-12, fade=stage.LabWheelFade;
        float size=704*unit;
        int hover=stage.LabWheelSlot;
        bool ability=stage.LabAbilities;
        int equipped=stage.LabWheelEquipped;
        int slot=hover==0 ? equipped : hover;
        bool ready=stage.LabAvailable(slot);
        var accent=ready ? mint : amber;
        Box(0,0,viewW,viewH,new FLinearColor(.003f,.009f,.016f,.56f*fade));
        void Layer(int tile,FLinearColor tint) =>
            DrawTexture(sheet,cx*unit-size/2,cy*unit-size/2,size,size,
                (tile%2)*.5f,(tile/2)*.5f,.5f,.5f,tint);
        Layer(0,new FLinearColor(1,1,1,1));
        Layer(slot,accent);
        Center(ability ? "ABILITIES    /    LEFT HAND" : "WEAPONS    /    RIGHT HAND",cy-391,24,accent);
        string name=ability ? (slot==2 ? "CAM" : "STOW") : slot==1 ? "FISTS" : slot==2 ? "BLADE" : "HUSH";
        string availability=slot==3 ? (stage.HasGun ? stage.LabAmmoReadout : "AT THE RANGE")
            : slot==1 ? "BOXING" : "MELEE";
        if (ability) availability=slot==3 ? "FREE HAND" : !stage.LabLinked ? "SIGNAL KEY"
            : stage.LabPuckOut ? "DEPLOYED" : "Q   /   1 OF 1";
        Center(!ready ? "UNAVAILABLE" : slot==equipped ? "EQUIPPED" : "SELECT",cy-53,20,accent);
        Center(name,cy-6,43,white);
        Stroke(cx-32,cy+26,cx+32,cy+26,accent,3);
        Center(availability,cy+57,22,white);
        for (int i=ability ? 2 : 1;i<=3;i++)
        {
            float x=cx+(i==1 ? 0 : (i==2 ? -1 : 1)*(ability ? 230 : 198));
            float y=cy+(ability ? 0 : i==1 ? -228 : 112);
            bool unlocked=stage.LabAvailable(i);
            var ink=unlocked ? white : new FLinearColor(.30f,.34f,.36f,1);
            var light=i==slot ? accent : unlocked ? mint : amber;
            if (ability) LabAbilityIcon(i,x,cy-11,ink,light);
            else LabWheelIcon(i,x,y-11,ink,light);
            var label=i==1 ? "1   FISTS" : i==2 ? "2   BLADE"
                : unlocked ? "3   HUSH" : "3   LOCKED";
            if (ability) label=i==2 ? "POCKET CAM" : "STOW";
            Label(label,x,y+40,21,unlocked ? white : amber,true);
            if (i==equipped) Box(x-13,y+65,26,4,mint);
        }
        if (hover!=0)
        {
            float vx=(float)Math.Sin(stage.LabWheelAngle), vy=-(float)Math.Cos(stage.LabWheelAngle);
            float x=cx+140*vx,y=cy+140*vy;
            Dot(x,y,10,shadow);
            Dot(x,y,7,white);
            Dot(x,y,4,accent);
        }
        Center(ability ? "RMB    /    WEAPONS" : "RMB    /    ABILITIES",cy+372,24,accent);
        Center("MOVE MOUSE TO SELECT     /     RELEASE TAB TO EQUIP",cy+410,20,white);
    }

    private void LabAbilityIcon(int slot,float x,float y,FLinearColor ink,FLinearColor light)
    {
        var dark=new FLinearColor(.015f,.036f,.051f,1);
        if (slot==2)
        {
            Box(x-40,y-8,80,16,light);
            Dot(x,y,34,ink);
            Dot(x,y,28,dark);
            Dot(x,y,19,light);
            Dot(x,y,14,dark);
            Dot(x,y,7,light);
            Dot(x-6,y-8,3,white);
            return;
        }
        Box(x-33,y-5,66,34,ink);
        Box(x-27,y,54,23,dark);
        Box(x-18,y+9,36,5,ink);
        Stroke(x,y-36,x,y-6,light,6);
        Stroke(x-13,y-19,x,y-6,light,6);
        Stroke(x+13,y-19,x,y-6,light,6);
    }

    private void LabWheelIcon(int slot,float x,float y,FLinearColor ink,FLinearColor light)
    {
        var dark=new FLinearColor(.012f,.028f,.039f,1);
        void Line(float a,float b,float c,float d,float thickness,FLinearColor color) =>
            Stroke(x+a,y+b,x+c,y+d,color,thickness);
        if (slot==1)
        {
            for(int i=0;i<4;++i)
            {
                float left=-28+15*i,top=-32+Math.Abs(i-1)*4;
                Box(x+left,y+top,12,-top+1,ink);
                Dot(x+left+6,y+top,6,ink);
            }
            Box(x-28,y+4,57,11,ink);
            Box(x-21,y+14,44,11,ink);
            Line(30,10,16,-7,15,dark);
            Line(31,10,17,-7,10,ink);
            Line(17,-7,-3,-7,13,dark);
            Line(17,-7,-3,-7,8,ink);
            Box(x-20,y+27,42,5,light);
        }
        else if (slot==2)
        {
            Line(-39,28,-12,8,13,ink);
            Line(-26,-2,-7,22,6,light);
            Line(-13,7,19,-14,17,ink);
            Line(16,-12,35,-23,10,ink);
            Line(29,-19,44,-28,4,ink);
            Line(-8,6,20,-13,4,dark);
            Line(-35,21,-28,30,3,dark);
        }
        else
        {
            Box(x-51,y-23,75,18,ink);
            Box(x-44,y-6,53,6,ink);
            Box(x+23,y-20,39,12,ink);
            Line(-31,-3,-43,29,20,ink);
            Line(-31,3,-38,23,5,dark);
            Line(-26,12,-7,12,4,ink);
            Line(-7,12,-2,-2,4,ink);
            Box(x-42,y-17,28,5,dark);
            Box(x+31,y-22,5,16,light);
        }
    }
}
