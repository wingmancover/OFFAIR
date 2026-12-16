using UnrealSharp.Attributes;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

/// <summary>Compact gameplay HUD, single subtitle channel, and a hard-cut OFFAIR title over live play.</summary>
[UClass]
public partial class ARegionHUD : AHUD
{
    [UProperty(PropertyFlags.EditAnywhere)] public partial UFont PlayFont { get; set; }
    [UProperty(PropertyFlags.EditAnywhere)] public partial UFont SmallPlayFont { get; set; }
    [UProperty(PropertyFlags.EditAnywhere)] public partial UFont TitleFont { get; set; }
    [UProperty(PropertyFlags.EditAnywhere)] public partial UTexture2D TitleWordmark { get; set; }
    [UProperty(PropertyFlags.BlueprintReadOnly)] public partial int CanvasWidth { get; set; }
    [UProperty(PropertyFlags.BlueprintReadOnly)] public partial int CanvasHeight { get; set; }
    private ARegionLoopDirector? director;
    public override void ReceiveDrawHUD(int sizeX,int sizeY)
    {
        CanvasWidth=sizeX;CanvasHeight=sizeY;
        if(director is null || !SystemLibrary.IsValid(director))
        { UGameplayStatics.GetAllActorsOfClass<ARegionLoopDirector>(out var found);director=found.FirstOrDefault(); }
        if(director is null) return;
        var d=director;
        float s=Math.Clamp(Math.Min(sizeX/1600f,sizeY/900f),.5f,1.6f),m=32*s;
        if(sizeX<=0 || sizeY<=0) return;
        unit=Math.Min(sizeX/1600f,sizeY/900f);
        viewW=sizeX/unit; viewH=sizeY/unit;
        if (d.MotionLab) { DrawMotionLab(d); return; }
        if(d.TitleActive && d.Transition==0)
        {
            // Original A wordmark, authored at 6400px; downsample rather than enlarge a font atlas.
            if(TitleWordmark is not null)
            {
                float w=Math.Min(sizeX*.86f,sizeY*.5f*(1600f/300f)),h=w*(300f/1600f);
                DrawTexture(TitleWordmark,(sizeX-w)/2,(sizeY-h)/2,w,h,0,0,1,1,new FLinearColor(1,1,1,1));
            }
            else
            {
                // Readable fallback if the authored UI asset is missing.
                const string title="OFFAIR";
                var font=TitleFont ?? PlayFont;
                const float tracking=18;
                float width=tracking*(title.Length-1),height=0;
                var widths=new List<float>();
                foreach(char c in title)
                {
                    GetTextSize(c.ToString(),out var w,out var h,font,1);
                    widths.Add(w);width+=w;height=Math.Max(height,h);
                }
                float scale=Math.Min(sizeX*.86f/Math.Max(1,width),sizeY*.5f/Math.Max(1,height));
                float x=(sizeX-width*scale)/2,y=(sizeY-height*scale)/2;
                for(int i=0;i<title.Length;i++)
                {
                    DrawText(title[i].ToString(),new FLinearColor(1,1,1,1),x,y,font,scale);
                    x+=(widths[i]+tracking)*scale;
                }
            }
            // Explicitly opened GM remains available for death testing; ordinary HUD stays hidden.
            if(!d.GMOpen) return;
        }
        void Text(string text,float x,float y,FLinearColor color,bool small=false)
            => DrawText(text,color,x,y,small ? SmallPlayFont : PlayFont,s);

        if(d.RecordsOpen)
        {
            Records(d);
            return;
        }
        if(!d.VistaActive && !d.TitleActive && !d.FirstReturnActive && d.GuideShot==0 && d.Transition==0)
        {
            ShadeEdge(false);
            ShadeEdge(true);
            if(d.RemoteActive) Feed(d);
            else Body(d);
        }
        if(d.InMemory)
        {
            if(d.MemoryShade>0)
            {
                Box(0,0,viewW,viewH,new FLinearColor(.012f,.005f,.002f,d.MemoryShade));
                ShadeEdge(false);
                ShadeEdge(true);
            }
            if(d.MemoryFlash>0) Box(0,0,viewW,viewH,new FLinearColor(1,.84f,.59f,d.MemoryFlash));
            float bar=viewH/18*d.MemoryBars;
            Box(0,0,viewW,bar,black);
            Box(0,viewH-bar,viewW,bar,black);
        }
        if(d.VistaActive)
        {
            float bar=viewH/18;
            Box(0,0,viewW,bar,black);
            Box(0,viewH-bar,viewW,bar,black);
            Label("MEMORY B SECURED",48,bar/2,22,mint);
            Key("SPACE","Skip view",viewW-235,bar/2);
        }
        if(d.Transition==0 && !d.TitleActive && !string.IsNullOrEmpty(d.SubtitleText)) Subtitle(d);
        if(d.GMOpen && !d.FirstReturnActive && d.GuideShot==0)
        {
            string[] rows={"GM  /  F1 CLOSE",$"Attempt {d.AttemptId}   Deaths {d.DeathCount}   HP {d.Health:0}   B {d.CheckpointSaved}",
                $"Gun {d.HasGun}  Card {d.HasAccessCard}  Camera {d.CameraLearned}  Puzzle {d.PuzzleSolved}",
                "1 Die / retry     2 TEST ONLY: grant B prerequisites","3 Teleport near B (does not save)",
                "4 Add guard     5 Remove guard (NO reward)","6 Training camera     7 Puzzle camera",
                $"Kills {d.KilledGuards}  Alive {d.LivingGuards}  Reward {d.WaveRewardEligible}",
                $"Dialogue queued {d.DialogueQueueCount}  Vista {d.VistaActive} / played {d.VistaPlayed}"};
            float w=Math.Min(820*s,sizeX-2*m),y=140*s;
            DrawRect(new FLinearColor(.005f,.012f,.02f,.98f),m,y,w,(rows.Length*30+24)*s);
            for(int i=0;i<rows.Length;i++) Text(rows[i],m+14*s,y+(12+i*30)*s,white,true);
        }
        if(d.Transition!=0) Rewind(d);
        if(!string.IsNullOrEmpty(d.FailureText)) Center(d.FailureText,viewH*.3f,24,coral);
    }

    // All positions are in a 1600 x 900 safe area. Anchor to the actual edges on wider displays.
    private float unit, viewW, viewH;
    private static readonly FLinearColor white=new(.95f,.89f,.78f,1);
    private static readonly FLinearColor mint=new(.39f,.77f,.68f,1);
    private static readonly FLinearColor amber=new(1,.54f,.13f,1);
    private static readonly FLinearColor coral=new(1,.15f,.09f,1);
    private static readonly FLinearColor black=new(0,0,0,1);
    private static readonly FLinearColor shadow=new(.002f,.001f,.001f,.85f);
    private void Box(float x,float y,float w,float h,FLinearColor color)
        => DrawRect(color,x*unit,y*unit,w*unit,h*unit);
    private void Stroke(float x,float y,float x2,float y2,FLinearColor color,float weight=2)
        => DrawLine(x*unit,y*unit,x2*unit,y2*unit,color,Math.Max(1,weight*unit));
    private void ShadeEdge(bool bottom)
    {
        const int steps=32;
        for(int i=0;i<steps;i++)
        {
            float amount=1-i/(float)steps;
            Box(0,bottom ? viewH-7*(i+1) : 7*i,viewW,7,new FLinearColor(0,0,0,.6f*amount*amount));
        }
    }
    private void Outline(float x,float y,float width,float height,FLinearColor color,float corner=4)
    {
        Stroke(x+corner,y,x+width-corner,y,color);
        Stroke(x+corner,y+height,x+width-corner,y+height,color);
        Stroke(x,y+corner,x,y+height-corner,color);
        Stroke(x+width,y+corner,x+width,y+height-corner,color);
        for(int i=0;i<4;i++)
        {
            float px=x+(i%2)*width,py=y+(i/2)*height;
            Stroke(px+(i%2==0?corner:-corner),py,px,py+(i<2?corner:-corner),color);
        }
    }
    private void Dot(float x,float y,float r,FLinearColor color)
    {
        int count=Math.Max(5,(int)Math.Ceiling(r*2));
        for(int i=0;i<count;i++)
        {
            float t=2*(i+.5f)/count-1,dx=r*MathF.Sqrt(1-t*t);
            Box(x-dx,y-r+i*2*r/count,2*dx,2*r/count,color);
        }
    }
    private void Frame(ARegionLoopDirector d,int frame,float diameter,float offsetY=0)
    {
        if(d.FeedbackAtlas is null) return;
        DrawTexture(d.FeedbackAtlas,(viewW-diameter)*unit/2,((viewH-diameter)/2+offsetY)*unit,
            diameter*unit,diameter*unit,frame%8/8f,frame/8/16f,1f/8,1f/16,new FLinearColor(1,1,1,1));
    }

    // Use one scale for measurement and drawing, including the font's baseline space.
    // Keep the caches on this HUD only. A stream of varying numeric readouts
    // must not grow them indefinitely. Widths are in virtual, not screen, units.
    private readonly Dictionary<(string,float),float> labelWidths=new();
    private readonly Dictionary<(string,float,float),List<string>> wrappedLabels=new();
    private float WidthOf(string text,float height)
    {
        if(labelWidths.TryGetValue((text,height),out var width)) return width;
        GetTextSize(text,out width,out _,height<=24 ? SmallPlayFont : PlayFont,height<=24 ? height/27 : height/35);
        if(labelWidths.Count>=512) labelWidths.Clear();
        labelWidths[(text,height)]=width;
        return width;
    }
    private void Label(string text,float x,float y,float height,FLinearColor color,bool centered=false)
    {
        if(centered) x-=WidthOf(text,height)/2;
        float scale=unit*(height<=24 ? height/27 : height/35);
        var font=height<=24 ? SmallPlayFont : PlayFont;
        float left=x*unit,top=(y-height/2)*unit;
        // A narrow contour keeps lettering readable over the pale console and stage lamps.
        float edge=Math.Max(1,unit);
        DrawText(text,shadow,left-edge,top,font,scale);
        DrawText(text,shadow,left,top-edge,font,scale);
        DrawText(text,shadow,left+edge,top,font,scale);
        DrawText(text,shadow,left+unit,top+2*unit,font,scale);
        DrawText(text,color,left,top,font,scale);
    }
    private void Center(string text,float y,float height,FLinearColor color)
        => Label(text,viewW/2,y,height,color,true);
    private List<string> Lines(string text,float width,float height)
    {
        if(wrappedLabels.TryGetValue((text,width,height),out var cached)) return cached;
        var lines=new List<string>();
        foreach(string paragraph in text.Split('\n'))
        {
            string line="";
            foreach(var word in paragraph.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                string next=line.Length==0 ? word : line+" "+word;
                if(line.Length>0 && WidthOf(next,height)>width) { lines.Add(line);line=word; }
                else line=next;
            }
            if(line.Length>0) lines.Add(line);
        }
        if(wrappedLabels.Count>=64) wrappedLabels.Clear();
        wrappedLabels[(text,width,height)]=lines;
        return lines;
    }
    private float Cap(string key,float x,float y,float h)
    {
        float w=Math.Max(h+5,WidthOf(key,h*.73f)+22);
        Box(x+1,y-h/2+1,w-2,h-2,new FLinearColor(0,0,0,.46f));
        Outline(x,y-h/2,w,h,mint);
        Label(key,x+w/2,y,h*.73f,white,true);
        return x+w;
    }
    private float Key(string key,string action,float x,float y,float h=28,bool active=false)
    {
        x=Cap(key,x,y,h)+12;
        Label(action,x,y,h*.8f,active ? mint : white);
        return x+WidthOf(action,h*.8f)+26;
    }
    private void Prompt(string text,float y,string key="E",bool hold=false)
    {
        const float height=29;
        float lead=hold ? WidthOf("Hold",height)+12 : 0;
        float x=(viewW-WidthOf(text,height)-58-lead)/2;
        if(!hold) ShadeText(y,viewW-2*x,20);
        if(hold) Label("Hold",x,y,height,white);
        float end=Cap(key,x+lead,y,40);
        Label(text,end+12,y,height,white);
    }

    private void ShadeText(float y,float width,float height)
    {
        for(int i=0;i<12;i++)
        {
            float w=width+12*i,h=height+6*i;
            Box((viewW-w)/2,y-h/2,w,h,new FLinearColor(0,0,0,.032f));
        }
    }

    private void Pass(float right,float y)
    {
        const string label="A C C E S S   C A R D";
        float x=right-WidthOf(label,21)-65;
        Outline(x,y-14,45,28,white);
        Dot(x+9,y-6,3,white);
        Stroke(x+27,y-6,x+38,y-6,white);
        Stroke(x+6,y+2,x+38,y+2,white);
        Stroke(x+6,y+8,x+31,y+8,white);
        Label(label,x+65,y,21,white);
    }
    private void Eye(float x,float y)
    {
        for(int i=-8;i<8;i++)
        {
            float a=7*(1-i*i/64f),b=7*(1-(i+1)*(i+1)/64f);
            Stroke(x+2*i,y-a,x+2*i+2,y-b,white);
            Stroke(x+2*i,y+a,x+2*i+2,y+b,white);
        }
    }
    private void Body(ARegionLoopDirector d)
    {
        string objective=d.CheckpointSaved ? (d.VistaPlayed ? "Explore the overlook." : "Step onto the overlook.")
            : !d.MemoryExperienced ? "Find the red note."
            : !d.HasGun && d.SecurityDisabled ? "Security offline. Choose a pistol."
            : !d.HasGun && d.HasAccessCard ? "Use the camera to bypass combat,\nor take a pistol to fight."
            : !d.HasGun ? "Choose a pistol."
            : d.LivingGuards>0 ? $"Clear the room.  {d.LivingGuards} remaining."
            : !d.HasAccessCard ? "Collect the access card."
            : d.DoorOpening ? "Opening the Signal Lab door..."
            : !d.CameraLearned ? "Hack the training camera."
            : d.PuzzleSolved ? "Recover memory B beyond the door."
            : d.InPuzzleRoom ? "Find the pattern. Reproduce it. Submit." : "Enter the Signal Lab.";
        // The newest result owns the same slot as contextual help. A fast B save supersedes Lab.
        bool rejected=d.PuzzleSubmitting && !string.IsNullOrEmpty(d.PuzzleStatus);
        if(rejected) objective="Pattern rejected. Loop resetting...";
        string detail=rejected ? "" : !string.IsNullOrEmpty(d.NoticeText) ? d.NoticeText
            : d.PuzzleSolved && !d.CheckpointSaved ? d.PuzzleStatus
            : d.InPuzzleRoom && !d.PuzzleSolved ? "Shoot tiles to toggle. Press E at the console." : "";
        bool hasDetail=!string.IsNullOrEmpty(detail);
        var accent=rejected ? coral : mint;
        var lines=Lines(objective,viewW*.46f,31);
        Stroke(47,50,47,97+(lines.Count-1)*34+(hasDetail ? 32 : 0),accent,1.5f);
        Eye(82,50);
        string heading=rejected ? "S I G N A L   L A B" : "O B J E C T I V E";
        Label(heading,119,50,21,accent);
        Dot(135+WidthOf(heading,21),50,3.5f,accent);
        for(int i=0;i<lines.Count;i++) Label(lines[i],65,87+34*i,31,white);
        if(hasDetail) Label(detail,65,87+34*lines.Count,23,mint);
        if(d.HasAccessCard) Pass(viewW-48,61);
        if(d.HitMarkerTime>0) Frame(d,66,34+8*d.HitMarkerTime/.23f);
        Frame(d,65,10);

        float hp=Math.Clamp(d.Health/Math.Max(1,d.MaximumHealth),0,1);
        var color=hp<.25f ? coral : white;
        float y=viewH-147;
        Box(47,y-4,26,8,color);
        Box(56,y-13,8,26,color);
        Label($"{Math.Ceiling(d.Health)}",89,y,54,color);
        Box(47,y+32,274,4,shadow);
        if(hp>0) Box(47,y+32,274*hp,3,color);
        Dot(47+274*hp,y+33.5f,4,color);
        if(d.HasGun)
        {
            string count=$"{d.Ammo:00}";
            Label(count,viewW-48-WidthOf(count,47),viewH-87,47,white);
            const string name="A M M O";
            Label(name,viewW-48-WidthOf(name,19),viewH-48,19,mint);
        }
        if(!d.GMOpen && !d.PuzzleSubmitting)
        {
            y=viewH-56;
            float x=Key("WASD","Move",47,y);
            x=Key("SPACE","Jump",x,y);
            x=Key("E","Interact",x,y);
            if(d.RedNoteRead) x=Key("TAB","Records",x,y);
            Key("SHIFT",d.SprintEnabled ? "Walk" : "Sprint",x,y,active:d.SprintEnabled);
        }
        if(!d.PuzzleSubmitting && !string.IsNullOrEmpty(d.PromptText))
        {
            if(d.PromptText.StartsWith("[E] ")) Prompt(d.PromptText[4..],viewH*.625f);
            else if(!d.PuzzleSolved) Center(d.PromptText,viewH*.625f,26,white);
        }
    }
    private void CameraIcon()
    {
        Stroke(50,45,55,35,white,3);
        Stroke(55,35,108,49,white,3);
        Stroke(108,49,104,59,white,3);
        Stroke(104,59,50,45,white,3);
        Stroke(55,47,51,64,white,3);
        Stroke(51,64,91,75,white,3);
        Stroke(91,75,96,57,white,3);
        Stroke(72,70,68,86,white,3);
        Stroke(68,86,48,86,white,3);
        Stroke(48,78,48,94,white,4);
        Dot(99,67,4,white);
    }
    private void Gauge(ARegionLoopDirector d,float progress,float dy)
    {
        Dot(viewW/2,viewH/2+dy,49,shadow);
        Frame(d,(int)MathF.Round(progress*64),116,dy);
        Center($"{(int)(progress*100)}%",viewH/2+dy,31,white);
    }
    private void Feed(ARegionLoopDirector d)
    {
        float cx=viewW/2,cy=viewH/2;
        CameraIcon();
        Stroke(132,40,132,100,white);
        Label(d.PuzzleRemote ? "S I G N A L   L A B   C A M E R A" : "T R A I N I N G   C A M E R A",154,50,24,mint);
        string task=d.PuzzleRemote ? (d.PatternAligned ? "Signal aligned." : "Align the fragments.")
            : d.CameraLearned ? "Signal Lab door open."
            : d.DoorOpening ? "Opening the Signal Lab door..."
            : !d.HasGun ? (d.SecurityDisabled ? "Security offline. Choose a pistol." : "Aim at the security panel.")
            : !d.CanOpenLab ? "Clear the room first." : "Aim at the Signal Lab door.";
        Label(task,154,87,31,white);
        bool connecting=d.FeedConnection<1;
        float live=viewW-106;
        string state=connecting ? "CONNECTING" : "L I V E";
        float status=live-WidthOf(state,27);
        Dot(status-26,58,8,connecting ? amber : coral);
        Label(state,status,58,27,white);
        for(int i=0;i<4;i++) Box(live+18+i*11,68-7*(i+1),6,7*(i+1),white);
        float bottom=viewH-62;
        Outline(48,bottom-18,26,36,white,8);
        Stroke(48,bottom-2,74,bottom-2,white);
        Stroke(61,bottom-18,61,bottom-2,white);
        Label("Look",87,bottom,26,white);
        Key("Q","Return",182,bottom,34);

        if(connecting) { Gauge(d,d.FeedConnection,0); return; }
        if(d.PuzzleRemote)
        {
            var color=d.PatternAligned ? mint : white;
            Stroke(cx-23,cy-23,cx-11,cy-23,color);
            Stroke(cx-23,cy-23,cx-23,cy-11,color);
            Stroke(cx+23,cy+23,cx+11,cy+23,color);
            Stroke(cx+23,cy+23,cx+23,cy+11,color);
            return;
        }
        if(d.DoorOpening) { Gauge(d,1,0); return; }
        if(d.CameraLearned)
        {
            Frame(d,67,55);
            Prompt("Return to body",cy+80,"Q");
            return;
        }
        Frame(d,65,9);
        if(d.SecurityInSight)
        {
            // Keep the sign legible in the gap between the gauge and the input prompt.
            for(int i=0;i<4;i++)
            {
                int dx=i%2==0 ? -1 : 1,dy=i<2 ? -1 : 1;
                float x=cx+dx*126,y=cy+dy*58;
                Stroke(x,y,x-dx*21,y,white,2.5f);
                Stroke(x,y,x,y-dy*21,white,2.5f);
            }
            if(d.SecurityDisabled) { Frame(d,67,52,-126); Prompt("Return to body",cy+112,"Q"); }
            else if(d.HasGun) Center(d.LivingGuards>0 ? "Encounter active. Override locked." : "Encounter complete.",cy+112,28,white);
            else if(d.OverrideLearned) Prompt("Disable security",cy+112);
            else { Gauge(d,d.SecurityCharge,-130); Prompt("to disable security",cy+112,"E",true); }
        }
        else if(d.DoorInSight && d.CanOpenLab)
        {
            Gauge(d,d.DoorCharge,0);
            Prompt("to open door",cy+99,"E",true);
        }
        else if(d.DoorInSight && !d.HasGun) Center("Take a pistol before opening the door.",cy+94,27,white);
        else if(d.SecurityDisabled && !d.HasGun) Prompt("Return to body",cy+94,"Q");
    }
    private void Subtitle(ARegionLoopDirector d)
    {
        bool host=d.SubtitleSpeaker==1;
        string speaker=host ? "H O S T" : "I N N E R   V O I C E";
        var color=host ? amber : mint;
        var lines=Lines(d.SubtitleText,Math.Min(viewW*.58f,904),31);
        float y=viewH-(d.StandDetail ? 100 : d.InMemory ? 141 : d.RemoteActive ? 155 : 204)-(lines.Count-1)*36;
        float x=(viewW-WidthOf(speaker,21)-34)/2;
        float span=lines.Count*36;
        ShadeText(y+span/2,Math.Max(260,lines.Max(line=>WidthOf(line,31))),span+25);
        if(host)
        {
            Outline(x-4,y-13,10,17,color,4);
            Stroke(x-9,y-3,x-7,y+5,color);
            Stroke(x+11,y-3,x+9,y+5,color);
            Stroke(x-7,y+5,x+9,y+5,color);
            Stroke(x+1,y+5,x+1,y+12,color);
            Stroke(x-5,y+12,x+7,y+12,color);
        }
        else
        {
            for(int i=-2;i<=2;i++)
            {
                float h=i==0 ? 11 : Math.Abs(i)==1 ? 7 : 3;
                Stroke(x+i*5,y-h,x+i*5,y+h,color,2.5f);
            }
        }
        Label(speaker,x+26,y,21,color);
        for(int i=0;i<lines.Count;i++) Center(lines[i],y+36*(i+1),31,white);
    }

    private void Records(ARegionLoopDirector d)
    {
        Box(0,0,viewW,viewH,new FLinearColor(.004f,.003f,.002f,.79f));
        bool carried=d.CardCollected && d.HasAccessCard;
        float extra=carried ? 150 : 0;
        float x=viewW/2-332,y=viewH/2-172-extra/2;
        Box(x-44,y-44,752,432+extra,new FLinearColor(.012f,.012f,.011f,.96f));
        Label(d.RedNoteRead ? "R E C O R D S" : "R E C O V E R E D   D O C U M E N T",x,y+10,21,mint);
        Box(x,y+50,664,1,mint);
        Box(x,y+83,6,35,coral);
        Label("Red note",x+23,y+99,42,white);
        var lines=Lines("When the lights came on, I knew what the voice would say. I wish I could remember how.",660,31);
        for(int i=0;i<lines.Count;i++) Label(lines[i],x,y+166+i*40,31,white);
        if(carried)
        {
            Box(x,y+275,664,1,mint);
            Label("C A R R I E D   I T E M S",x,y+316,21,mint);
            Pass(x+664,y+316);
            string use=d.CheckpointSaved ? "Camera access is active."
                : d.PuzzleSolved ? "The Lab exit is open."
                : d.CameraLearned ? "Use the Signal Lab camera to find the pattern."
                : d.HasGun ? "Use the training camera to open the Lab after combat."
                : d.SecurityDisabled ? "Security offline. Both stands are safe."
                : "Use the camera to disable security before choosing.";
            string status=d.CheckpointSaved ? "Saved with memory B." : d.PassRevealed ? "Kept across loops." : "Camera access granted.";
            Label(status,x,y+366,26,white);
            Label(use,x,y+400,24,white);
            y+=extra;
        }
        if(d.RedNoteRead) x=Cap("TAB",x,y+327,28)+10;
        Key("E",d.RedNoteRead ? "Close" : "Continue",x,y+327);
    }
    private void Rewind(ARegionLoopDirector d)
    {
        Box(0,0,viewW,viewH,new FLinearColor(.004f,.003f,.002f,.96f));
        float cx=viewW/2,cy=viewH/2;
        bool overload=d.Transition==1;
        var color=overload ? coral : mint;
        if(overload) Eye(cx,cy-82);
        else
        {
            for(int i=0;i<2;i++)
            {
                float x=cx-22+i*22;
                Stroke(x,cy-82,x+19,cy-95,mint,4);
                Stroke(x,cy-82,x+19,cy-69,mint,4);
            }
            // These marks run right to left on the actual rewind clock, including quicker retries.
            float cursor=cx+220-440*d.RewindProgress;
            for(int i=-20;i<=20;i++)
            {
                float x=cx+i*11, h=i%5==0 ? 9 : 4;
                Stroke(x,cy+105-h,x,cy+105+h,x>=cursor ? mint : new FLinearColor(.11f,.1f,.09f,1));
            }
            Stroke(cursor,cy+88,cursor,cy+122,white,3);
        }
        Center(overload ? "M E M O R Y   O V E R L O A D" : "R E W I N D I N G",cy-18,35,color);
        Center(overload ? "The memory is tearing through me..." :
            (d.CheckpointSaved ? "Returning to memory B..." : "Returning to memory A..."),cy+36,28,white);
    }
}
