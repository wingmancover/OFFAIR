using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // HUD units, relative to the panel centre. Mouse and keyboard use the same five-percent steps.
    internal const int LookMin = 25, LookMax = 250, LookStep = 5;
    internal const int TrackLeft = -105, TrackWidth = 425, FirstRow = -95, RowHeight = 85;
    internal bool LabSettingsOpen { get; private set; }
    internal int LookRow { get; private set; }
    internal float LookX { get; private set; }
    internal float LookY { get; private set; }
    internal bool HoverReset => LookY is >=218 and <=278 && LookX is >=-475 and <=-265;
    internal bool HoverApply => LookY is >=218 and <=278 && LookX is >=265 and <=475;
    private bool lookDragging, lookToggleHeld, lookLeftHeld, lookRightHeld, lookUpHeld, lookDownHeld;
    internal bool LookPointer { get; private set; }
    private readonly int[] lookValues = {100,100,100,100};
    private readonly int[] lookEdit = new int[4];
    internal int LookValue(int i) => lookEdit[i];
    private float LabMonitorSpeed => lookValues[3]*.01f;
    private float baseYaw, basePitch, appliedYaw, appliedPitch;
    private bool lookInitialized;
    private static string LookFile => Path.Combine(Paths.ConvertRelativePathToFull(Paths.ProjectSavedDir(),""),
        "MotionLab","look.cfg");

    private void InitializeLabLook()
    {
        // DefaultInput.ini enables these controller-local scales. Never edit the shared mapping.
        baseYaw = appliedYaw = controller!.DeprecatedInputYawScale;
        basePitch = appliedPitch = controller.DeprecatedInputPitchScale;
        lookInitialized = true;
        try
        {
            if (!File.Exists(LookFile)) return;
            var lines = File.ReadAllLines(LookFile);
            if (lines.Length!=lookValues.Length) return;
            for (int i=0;i<lines.Length;i++)
                if (!int.TryParse(lines[i],out lookEdit[i]) || lookEdit[i] is <LookMin or >LookMax
                    || lookEdit[i]%LookStep!=0) return;
            lookEdit.CopyTo(lookValues,0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Keep defaults. */ }
    }

    private void ApplyLabLook(float focus)
    {
        float aim = 1+(lookValues[2]*.01f-1)*focus;
        SetLabLook(baseYaw*(lookValues[0]*.01f)*aim,basePitch*(lookValues[1]*.01f)*aim);
    }

    private void SetLabLook(float yaw,float pitch)
    {
        if (!lookInitialized || !Alive(controller)) return;
        if (yaw!=appliedYaw) controller!.DeprecatedInputYawScale = appliedYaw = yaw;
        if (pitch!=appliedPitch) controller!.DeprecatedInputPitchScale = appliedPitch = pitch;
    }

    private void RestoreLabLook() => SetLabLook(baseYaw,basePitch);

    private void CloseLabSettings(bool apply)
    {
        if (!LabSettingsOpen) return;
        LabSettingsOpen = lookDragging = false;
        if (Alive(controller))
        {
            controller!.IgnoreMoveInput = false;
            controller.IgnoreLookInput = false;
            if (Alive(player)) player!.EnableInput(controller);
        }
        if (!apply) return;
        lookEdit.CopyTo(lookValues,0);
        ApplyLabLook(0);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LookFile)!);
            File.WriteAllLines(LookFile,lookValues.Select(v=>v.ToString()));
            LabMessage("Look settings saved");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LabMessage("Cannot save   /   Settings active for this session");
        }
    }

    private bool TickLabSettings(bool click)
    {
        var pc = controller!;
        bool toggle = FreshPress("O",ref lookToggleHeld);
        if (!LabSettingsOpen)
        {
            if (!toggle || LabWheelOpen || RemoteActive || labTakeTarget is not null ||
                labClimbing || LabSliding || LabThrowing || LabPerfect) return false;
            CloseLabWheel();
            CancelLabSignal();
            LabControls = false;
            LabSettingsOpen = true;
            LookRow = 0;
            LookX = 0;
            LookY = FirstRow;
            LookPointer = false;
            lookLeftHeld = lookRightHeld = lookUpHeld = lookDownHeld = false;
            lookValues.CopyTo(lookEdit,0);
            pc.IgnoreMoveInput = true;
            pc.IgnoreLookInput = true;
            player!.StopJumping();
            player.CharacterMovement.StopMovementImmediately();
            player.DisableInput(pc);
            return true;
        }
        labTabHeld = pc.IsInputKeyDown(new FKey("Tab"));
        float dx = (float)pc.GetInputVectorKeyState(new FKey("MouseX")).X;
        float dy = (float)pc.GetInputVectorKeyState(new FKey("MouseY")).X;
        if (dx!=0 || dy!=0 || click) LookPointer = true;
        LookX = Math.Clamp(LookX+dx*1.5f,-510,510);
        LookY = Math.Clamp(LookY-dy*1.5f,-310,310);
        bool cancel = labTabHeld || LabPress("Tab");
        if (cancel || toggle || LabPress("Enter") || (click && HoverApply))
        {
            CloseLabSettings(!cancel);
            return true;
        }
        if (LabPress("Home") || (click && HoverReset)) Array.Fill(lookEdit,100);
        if (!labUseHeld) lookDragging = false;
        if (!lookDragging)
        {
            int row = (int)Math.Round((LookY-FirstRow)/RowHeight);
            if (row>=0 && row<lookEdit.Length && (click || dx!=0 || dy!=0))
            {
                LookRow = row;
                lookDragging = click && LookX>=TrackLeft-20 && LookX<=TrackLeft+TrackWidth+20;
            }
        }
        int rows = (FreshPress("Down",ref lookDownHeld) ? 1 : 0)-(FreshPress("Up",ref lookUpHeld) ? 1 : 0);
        int steps = (FreshPress("Right",ref lookRightHeld) ? 1 : 0)-(FreshPress("Left",ref lookLeftHeld) ? 1 : 0);
        if (!lookDragging && (rows!=0 || steps!=0))
        {
            LookRow = (LookRow+rows+lookEdit.Length)%lookEdit.Length;
            LookPointer = false;
        }
        steps += (LabPress("MouseScrollUp") ? 1 : 0)-(LabPress("MouseScrollDown") ? 1 : 0);
        if (lookDragging)
            lookEdit[LookRow] = LookMin+LookStep*(int)Math.Round(
                Math.Clamp((LookX-TrackLeft)/TrackWidth,0,1)*((LookMax-LookMin)/LookStep));
        else lookEdit[LookRow] = Math.Clamp(lookEdit[LookRow]+LookStep*steps,LookMin,LookMax);
        return true;
    }
}

public partial class ARegionHUD
{
    private static readonly string[] LookLabels = {"Horizontal","Vertical","Weapon aim","Remote camera"};
    private static readonly string[] LookHints = {"Turn left and right","Look up and down",
        "Multiplier while aiming a blade or HUSH","Camera pan and tilt, independent of body look"};

    private void DrawLabSettings(ARegionLoopDirector stage)
    {
        float x = viewW/2, y = viewH/2;
        var panel = new FLinearColor(.006f,.014f,.020f,.97f);
        var muted = new FLinearColor(.46f,.54f,.55f,1);
        var line = new FLinearColor(.10f,.16f,.18f,1);
        Box(0,0,viewW,viewH,new FLinearColor(.002f,.004f,.008f,.63f));
        Box(x-520,y-330,1040,660,panel);
        Box(x-520,y-330,1040,4,mint);
        Label("OFFAIR    /    SETTINGS",x-475,y-278,23,mint);
        Label("Look sensitivity",x-475,y-215,48,white);
        string hint = LookHints[stage.LookRow];
        Label(hint,x+475-WidthOf(hint,22),y-206,22,muted);
        Box(x-475,y-162,950,2,line);
        const int track = ARegionLoopDirector.TrackLeft, width = ARegionLoopDirector.TrackWidth;
        for (int i=0;i<LookLabels.Length;i++)
        {
            bool active = i==stage.LookRow;
            float row = y+ARegionLoopDirector.FirstRow+i*ARegionLoopDirector.RowHeight;
            float left = x+track;
            int value = stage.LookValue(i);
            float fill = width*(value-ARegionLoopDirector.LookMin)/(float)(ARegionLoopDirector.LookMax-ARegionLoopDirector.LookMin);
            if (active)
            {
                Box(x-493,row-37,986,74,new FLinearColor(.025f,.073f,.076f,1));
                Box(x-493,row-37,4,74,mint);
            }
            Label(LookLabels[i],x-470,row,29,active ? mint : white);
            Box(left,row-3,width,6,line);
            Box(left,row-3,fill,6,active ? mint : muted);
            Box(left+width/3f-1,row+7,2,7,muted);
            Dot(left+fill,row,active ? 11 : 7,active ? amber : white);
            string number = value+"%";
            Label(number,x+465-WidthOf(number,29),row,29,active ? mint : white);
        }
        Box(x-475,y+215,950,2,line);
        if (stage.HoverReset) Box(x-475,y+218,210,60,line);
        Label("Home   Defaults",x-370,y+248,23,stage.HoverReset ? mint : white,true);
        Label("Arrows   Adjust       Tab   Cancel",x,y+248,22,muted,true);
        Box(x+265,y+222,210,52,stage.HoverApply ? amber : mint);
        const string apply = "Enter   Apply";
        DrawText(apply,black,(x+370-WidthOf(apply,24)/2)*unit,(y+236)*unit,SmallPlayFont,unit*24/27);
        if (!stage.LookPointer) return;
        float px=x+stage.LookX, py=y+stage.LookY;
        Dot(px,py,8,black);
        Dot(px,py,6,white);
        Dot(px,py,3,panel);
    }
}
