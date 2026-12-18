using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Globalization;
using System.Collections.Generic;
using System.Text;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("Aigis Companion")]
[assembly: AssemblyProduct("Aigis Companion")]
[assembly: AssemblyDescription("An unofficial Persona 3-inspired Windows desktop pet")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--self-test")
            return Test(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "Aigis-self-test.txt"), args.Length > 2 && args[2] == "--desktop");
        using (var mutex = new Mutex(false, @"Local\AigisDesktop-0a793ce3"))
        {
            bool owns;
            try { owns = mutex.WaitOne(0); } catch (AbandonedMutexException) { owns = true; }
            if (!owns) { MessageBox.Show("Aigis is already running. Look for her icon in the Windows notification area.", "Aigis Desktop"); return 0; }
            try
            {
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using (var pet = new Pet()) Application.Run(pet);
                return 0;
            }
            catch (Exception e) { MessageBox.Show(e.Message, "Aigis Desktop couldn’t start", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
            finally { mutex.ReleaseMutex(); }
        }
    }

    static int Test(string path, bool desktop)
    {
        try
        {
            using (var atlas = Sprite.Open())
            {
                Check(atlas.Width == 1536 && atlas.Height == 2288, "sprite layout");
                for (int row=0; row<11; row++) for (int col=0; col<8; col++)
                {
                    bool occupied = false;
                    Rectangle area = Sprite.Cell(row,col);
                    using (Bitmap cell = atlas.Clone(area,PixelFormat.Format32bppArgb))
                        for (int y=0; y<cell.Height && !occupied; y+=4)
                            for (int x=0; x<cell.Width; x+=4) if(cell.GetPixel(x,y).A > 24) { occupied=true; break; }
                    Check(occupied == (col<Sprite.Count[row] || (row==0 && col==6)), "sprite occupancy "+row+":"+col);
                }
            }
            for(int i=0;i<16;i++) { double a=i*Math.PI/8; Check(Motion.Direction(Math.Sin(a),-Math.Cos(a))==i,"gaze "+i); }
            Check(Motion.NextDirection(15,2)==0 && Motion.NextDirection(0,14)==15 && Motion.NextDirection(-1,5)==5,"shortest gaze arc");
            Check(Motion.GroundedFrame(1)==1 && Motion.GroundedFrame(6)==5,"grounded stop frames");
            var panel=new Rectangle(1920,0,1920,1080);
            Check(DesktopCover.Covers(panel,panel,false) && !DesktopCover.Covers(panel,panel,true) &&
                !DesktopCover.Covers(new Rectangle(0,0,1920,1080),panel,false) &&
                !DesktopCover.Covers(new Rectangle(1920,0,1920,1040),panel,false),"fullscreen monitor geometry");
            Check(Motion.Frame(0,1099)>=0 && Motion.Frame(0,1100)==0 && Motion.Frame(4,Motion.Length(4))==-1, "clip timing");
            var routineTest=new Routine();
            Check(routineTest.Tick(80000,0,true,true)==1,"walk starts");
            Check(routineTest.Tick(81000,120001,true,true)==2,"rest");
            Check(routineTest.Tick(82000,0,true,true)==3,"return greeting");
            Check(routineTest.Tick(180000,0,false,true)==0 && routineTest.Tick(181000,0,true,true)==0,"quiet mode and cooldown");
            var work = new Focus();
            work.Start(false,100); Check(work.Phase==1 && work.Remaining(110)==1490,"focus start");
            work.Pause(110); Check(work.Remaining(400)==1490,"focus pause");
            work.Resume(500); Check(!work.Tick(1989) && work.Tick(1990) && work.Phase==2,"focus completion");
            Check(PetSizing.Fit(1040,new Size(1700,1200),true)==1040,"full 5x size");
            int fit=PetSizing.Fit(1040,new Size(800,560),true);
            Check(fit<1040 && fit+PetSizing.BadgeHeight(fit)+16<=560 && PetSizing.Width(fit)+16<=800,"fit short display");
            Check(PetSizing.Width(PetSizing.Fit(1040,new Size(350,1000),true))+16<=350,"fit narrow display");
            Check(Prefs.Parse("size=832").Size==832 && Prefs.Parse("size=104").Size==104,"old and new preferences");
            var saved=new Prefs { Personality=false, PassThrough=true, Fullscreen=false };
            saved.Spots["DISPLAY_TEST"]=new Point(140,360);
            var copy=Prefs.Parse(saved.Encode());
            Check(!copy.Personality && copy.PassThrough && !copy.Fullscreen && copy.Spots["DISPLAY_TEST"]==new Point(140,360),"companion settings round trip");
            var pref = new Prefs(); pref.Size=7; Check(Prefs.Parse(pref.Encode()).Size==156, "settings validation");
            if (desktop)
            {
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using (var pet = new Pet(true))
                using (var quit = new Timer { Interval=500 })
                {
                    bool survivedCancelledClose=false, controlsPassed=false;
                    quit.Tick += delegate
                    {
                        quit.Stop();
                        controlsPassed=pet.RunControlSmoke();
                        FormClosingEventHandler cancel=delegate(object sender, FormClosingEventArgs e){e.Cancel=true;};
                        pet.FormClosing+=cancel;
                        pet.Close();
                        survivedCancelledClose=pet.IsTicking && !pet.IsDisposed;
                        pet.FormClosing-=cancel;
                        pet.Close();
                    };
                    pet.Shown += delegate { quit.Start(); };
                    Application.Run(pet);
                    Check(pet.Rendered && !pet.RenderFailed,"layered desktop rendering");
                    Check(survivedCancelledClose,"cancelled close leaves animation running");
                    Check(controlsPassed,"timer badge and shortcut actions");
                }
            }
            File.WriteAllText(path,"PASS: all 74 populated cells, 16 gaze directions, animation timing, gaze path, fullscreen geometry, focus transitions, companion routines, settings" + (desktop ? ", layered desktop launch, cancelled-close recovery, and timer badge / shortcut actions, large-size fitting, and click-through recovery and fullscreen visibility." : "."));
            return 0;
        }
        catch(Exception e) { File.WriteAllText(path,"FAIL: "+e); return 1; }
    }
    static void Check(bool pass,string name) { if(!pass) throw new InvalidOperationException(name); }
}

static class Sprite
{
    internal static readonly int[] Count = {6,8,8,4,5,8,6,6,6,8,8};
    internal static Rectangle Cell(int row,int col) { return new Rectangle(col*192,row*208,192,208); }
    internal static Bitmap Open()
    {
        using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Aigis.Sprite"))
        using (var image = Image.FromStream(source)) return new Bitmap(image);
    }
    internal static Icon Icon()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Aigis.Icon"))
        using (var icon = new Icon(stream,32,32)) return (Icon)icon.Clone();
    }
}

static class Motion
{
    // Milliseconds per authored pose. Hold blink briefly, ease the hop around its apex.
    static readonly int[][] Timing = {
        new[]{300,130,85,95,140,350}, new[]{80,75,80,80,80,75,80,80},
        new[]{80,75,80,80,80,75,80,80}, new[]{105,120,125,115}, new[]{95,75,130,75,125},
        new[]{120,115,115,135,150,130,110,175},new[]{155,145,150,200,250,160},
        new[]{150,140,170,170,150,150},new[]{150,140,170,125,170,190}
    };
    internal static int Length(int row) { int t=0; foreach(int d in Timing[row])t+=d;return t; }
    internal static int Frame(int row,long age)
    {
        int length=Length(row);
        if(row==0 || row==1 || row==2) age%=length;
        if(age>=length) return -1;
        for(int i=0;i<Timing[row].Length;i++){ if(age<Timing[row][i])return i; age-=Timing[row][i]; }
        return 0;
    }
    internal static int Direction(double x,double y) { return ((int)Math.Round(Math.Atan2(x,-y)*8/Math.PI)+16)%16; }
    internal static int NextDirection(int current,int target)
    {
        if(current<0 || current==target)return target;
        int delta=(target-current+16)%16;
        return (current+(delta<=8?1:15))%16;
    }
    internal static int GroundedFrame(int last){return last<4?1:5;}
}

static class DesktopCover
{
    internal static bool Covers(Rectangle window,Rectangle screen,bool normalMaximized)
    {
        if(normalMaximized || screen.Width<1 || screen.Height<1)return false;
        const int tolerance=2;
        return window.Left<=screen.Left+tolerance && window.Top<=screen.Top+tolerance &&
            window.Right>=screen.Right-tolerance && window.Bottom>=screen.Bottom-tolerance;
    }
}

sealed class Focus
{
    internal int Phase; // 0 off, 1 focus, 2 break; ready at zero without restarting
    internal bool Paused;
    double end, held;
    internal void Start(bool rest,double now) { Phase=rest?2:1; Paused=false; end=now + (rest?300:1500); held=0; }
    internal void Pause(double now) { if(Phase==0||Paused)return;held=Remaining(now);Paused=true; }
    internal void Resume(double now) { if(!Paused)return;end=now+held;Paused=false; }
    internal void Reset() { Phase=0;Paused=false; }
    internal double Remaining(double now){return Phase==0?0:Math.Max(0,Paused?held:end-now);}
    internal bool Tick(double now)
    {
        if(Phase==0 || Paused || now<end)return false;
        if(Phase==1)Start(true,now); else Reset();
        return true;
    }
}

sealed class Routine
{
    long nextWalk=75000;
    bool resting;
    internal void Defer(long now) { nextWalk=Math.Max(nextWalk,now+45000); }
    // 0 passive, 1 walk, 2 rest, 3 greet.
    internal int Tick(long now,uint idle,bool enabled,bool canWalk)
    {
        if(!enabled){resting=false;Defer(now);return 0;}
        if(idle>=120000){resting=true;Defer(now);return 2;}
        if(resting){resting=false;Defer(now);return 3;}
        if(canWalk && now>=nextWalk){nextWalk=now+90000;return 1;}
        return 0;
    }
}

sealed class Prefs
{
    internal bool Gaze=true, Reduced=false, Top=true, TimerBadge=true, Shortcuts=false, Personality=true, PassThrough=false, Fullscreen=true;
    internal readonly Dictionary<string,Point> Spots=new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase);
    internal int Size=156, X=int.MinValue, Y=int.MinValue;
    static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AigisDesktop");
    static readonly string PathName = Path.Combine(DirectoryPath,"settings.txt");
    internal static Prefs Load()
    {
        try { return Parse(File.ReadAllText(PathName)); }
        catch (IOException) {return new Prefs();} catch (UnauthorizedAccessException) {return new Prefs();}
    }
    internal static Prefs Parse(string text)
    {
        var p=new Prefs();
        foreach(string line in text.Split('\n'))
        {
            string[] s=line.Trim().Split('='); int i; bool b;
            if(s.Length!=2)continue;
            if(s[0].StartsWith("monitor:",StringComparison.Ordinal))
            {
                string[] xy=s[1].Split(',');
                int x,y;
                if(xy.Length==2 && int.TryParse(xy[0],out x) && int.TryParse(xy[1],out y) &&
                   x>=0 && x<=32768 && y>=0 && y<=32768)
                    p.Spots[s[0].Substring(8)]=new Point(x,y);
                continue;
            }
            switch(s[0]){
                case "size": if(int.TryParse(s[1],out i) && Array.IndexOf(PetSizing.Presets,i)>=0)p.Size=i;break;
                case "x": if(int.TryParse(s[1],out i))p.X=i;break;
                case "y": if(int.TryParse(s[1],out i))p.Y=i;break;
                case "gaze": if(bool.TryParse(s[1],out b))p.Gaze=b;break;
                case "reduced": if(bool.TryParse(s[1],out b))p.Reduced=b;break;
                case "top": if(bool.TryParse(s[1],out b))p.Top=b;break;
                case "badge": if(bool.TryParse(s[1],out b))p.TimerBadge=b;break;
                case "shortcuts": if(bool.TryParse(s[1],out b))p.Shortcuts=b;break;
                case "personality": if(bool.TryParse(s[1],out b))p.Personality=b;break;
                case "passthrough": if(bool.TryParse(s[1],out b))p.PassThrough=b;break;
                case "fullscreen": if(bool.TryParse(s[1],out b))p.Fullscreen=b;break;
            }
        }
        return p;
    }
    internal string Encode()
    {
        var encoded=new StringBuilder(string.Format(CultureInfo.InvariantCulture,
            "size={0}\nx={1}\ny={2}\ngaze={3}\nreduced={4}\ntop={5}\nbadge={6}\nshortcuts={7}\npersonality={8}\npassthrough={9}\nfullscreen={10}\n",
            Size,X,Y,Gaze,Reduced,Top,TimerBadge,Shortcuts,Personality,PassThrough,Fullscreen));
        foreach(var spot in Spots)
            encoded.AppendFormat(CultureInfo.InvariantCulture,"monitor:{0}={1},{2}\n",spot.Key,spot.Value.X,spot.Value.Y);
        return encoded.ToString();
    }
    internal void Save()
    {
        try {
            Directory.CreateDirectory(DirectoryPath);
            string temp=PathName+".new";
            File.WriteAllText(temp,Encode());
            if(File.Exists(PathName))File.Replace(temp,PathName,null);else File.Move(temp,PathName);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}

static class PetSizing
{
    internal static readonly int[] Presets={78,104,156,208,312,416,624,832,1040};
    internal static int Width(int artHeight){return Math.Max(1,(int)Math.Round(artHeight*192.0/208));}
    internal static int BadgeHeight(int artHeight){return Math.Max(24,Math.Min(44,artHeight/12));}
    internal static int Fit(int preferred,Size work,bool reserveBadge)
    {
        int h=Math.Min(preferred,Math.Max(1,work.Height-16));
        while(h>1 && (Width(h)>Math.Max(1,work.Width-16) ||
              h+(reserveBadge ? BadgeHeight(h) : 0)>Math.Max(1,work.Height-16))) h--;
        return h;
    }
}

sealed class Pet : Form
{
    readonly Bitmap atlas;
    readonly Icon icon;
    readonly Prefs prefs;
    readonly Timer tick;
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Focus focus=new Focus();
    readonly Routine routine=new Routine();
    readonly ToolStripMenuItem screens, personality, passthrough, fullScreenSetting;
    bool wantVisible=true, sheltered;
    long nextCoverCheck, actionReady, neutralUntil, settleUntil;
    int settleRow=1, settleFrame=1, lastDragFrame;
    string deferredNotice;
    bool roaming;
    Point roamOrigin;
    long roamStarted;
    int roamDistance;
    readonly bool testing;
    readonly ToolStripMenuItem show, pause, focusStatus, gaze, reduced, top, badge, shortcuts;
    static readonly int[] Sizes=PetSizing.Presets;
    readonly ToolStripMenuItem[] scale=new ToolStripMenuItem[PetSizing.Presets.Length];
    int artHeight;
    double grabX,grabY;
    int state=0, lastKey=-1, direction=-1, dragRow=1, lastSecond=-1, pendingClick=-1;
    long started, gazeChanged, dragMotion, clickDue;
    bool pressed, dragging, renderingFailed, shortcutsBound;
    string drawnBadge;
    Size drawnSize;
    const int HotkeyShow=0xA150, HotkeyFocus=0xA151;
    const uint HotkeyModifiers=0x4003; // NOREPEAT | CONTROL | ALT
    Point startPointer,lastPointer;
    internal bool Rendered {get;private set;}
    internal bool IsTicking {get{return tick.Enabled;}}
    internal bool RenderFailed {get{return renderingFailed;}}

    internal Pet(bool testing=false)
    {
        this.testing=testing;
        atlas=Sprite.Open(); icon=Sprite.Icon(); prefs=testing?new Prefs():Prefs.Load();
        AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual; Text="Aigis Desktop"; Icon=icon; TopMost=prefs.Top;
        bool saved=prefs.X!=int.MinValue && prefs.Y!=int.MinValue;
        Point savedPoint=new Point(prefs.X,prefs.Y);
        Screen selected=saved?Screen.FromPoint(savedPoint):Screen.PrimaryScreen;
        Rectangle screen=selected.WorkingArea;
        ApplySize(screen);
        Point remembered;
        Location=ClampTo(TryGetSpot(selected,out remembered)?remembered:(saved?savedPoint:new Point(screen.Right-Width-24,screen.Bottom-Height-16)),screen);
        menu=new ContextMenuStrip();
        show=Add(menu.Items,"Hide Aigis",Toggle);
        var interact=new ToolStripMenuItem("Play animation");menu.Items.Add(interact);
        Add(interact.DropDownItems,"Wave",delegate{Play(3);}); Add(interact.DropDownItems,"Jump",delegate{Play(4);});
        Add(interact.DropDownItems,"Oops",delegate{Play(5);}); Add(interact.DropDownItems,"Waiting",delegate{Play(6);});
        Add(interact.DropDownItems,"Thinking",delegate{Play(7);}); Add(interact.DropDownItems,"Reviewing",delegate{Play(8);});
        var pom=new ToolStripMenuItem("Focus timer");menu.Items.Add(pom);
        focusStatus=Add(pom.DropDownItems,"No timer running",delegate{});focusStatus.Enabled=false;
        Add(pom.DropDownItems,"Start 25-minute focus",delegate{StartFocus(false);});
        Add(pom.DropDownItems,"Start 5-minute break",delegate{StartFocus(true);});
        pause=Add(pom.DropDownItems,"Pause timer",delegate{if(focus.Paused)focus.Resume(Now);else focus.Pause(Now);UpdateMenu();});
        Add(pom.DropDownItems,"Reset timer",delegate{focus.Reset();RefreshLayout();UpdateMenu();});
        badge=Add(pom.DropDownItems,"Show countdown on desktop",delegate{prefs.TimerBadge=!prefs.TimerBadge;RefreshLayout();Changed();});
        menu.Items.Add(new ToolStripSeparator());
        gaze=Add(menu.Items,"Follow cursor",delegate{prefs.Gaze=!prefs.Gaze;Changed();});
        reduced=Add(menu.Items,"Reduced motion",delegate{prefs.Reduced=!prefs.Reduced;Changed();});
        top=Add(menu.Items,"Always on top",delegate{prefs.Top=!prefs.Top;TopMost=prefs.Top;Changed();});
        personality=Add(menu.Items,"Companion routines",delegate{prefs.Personality=!prefs.Personality;Changed();});
        passthrough=Add(menu.Items,"Click-through (use tray to turn off)",delegate{SetPassThrough(!prefs.PassThrough);});
        fullScreenSetting=Add(menu.Items,"Hide during fullscreen",delegate{prefs.Fullscreen=!prefs.Fullscreen;nextCoverCheck=0;Changed();});
        screens=new ToolStripMenuItem("Move to display");menu.Items.Add(screens);
        screens.DropDownOpening+=delegate{FillScreens();};FillScreens();
        shortcuts=Add(menu.Items,"Enable keyboard shortcuts",ToggleShortcuts);
        shortcuts.ToolTipText="Ctrl+Alt+A: show or hide. Ctrl+Alt+F: start or pause focus.";
        var sizes=new ToolStripMenuItem("Size");menu.Items.Add(sizes);
        string[] labels={"Tiny","Small","Medium","Large (1×)","XL (1.5×)","XXL (2×)","Giant (3×)","Colossal (4×)","Titan (5×)"};
        for(int i=0;i<Sizes.Length;i++)
        {
            int t=i;
            scale[i]=Add(sizes.DropDownItems,labels[i]+" · "+Sizes[i]+" px",delegate{ChooseSize(Sizes[t]);});
        }
        Add(menu.Items,"Reset position",delegate{var r=Screen.PrimaryScreen.WorkingArea;ApplySize(r);Location=ClampTo(new Point(r.Right-Width-24,r.Bottom-Height-16),r);Changed();});
        menu.Items.Add(new ToolStripSeparator());
        Add(menu.Items,"About Aigis",delegate{MessageBox.Show("Aigis Companion 1.4\n\nClick to wave, double-click to jump, and drag to move. The tray icon shows settings and the focus timer.\n\nUnofficial Persona 3 fan companion. Works offline; no sign-in or telemetry.","Aigis Desktop",MessageBoxButtons.OK,MessageBoxIcon.Information);});
        Add(menu.Items,"Exit",Close);
        menu.Opening+=delegate{StopRoam(true);routine.Defer(clock.ElapsedMilliseconds);FillScreens();UpdateMenu();};
        ContextMenuStrip=menu;
        tray=new NotifyIcon{Icon=icon,Text="Aigis Desktop",ContextMenuStrip=menu,Visible=!testing};
        tray.MouseDoubleClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)Toggle();};
        tick=new Timer{Interval=32};tick.Tick+=delegate{Step();};
        Shown+=delegate
        {
            if(prefs.Shortcuts && !testing && !RegisterShortcuts())
            {
                prefs.Shortcuts=false;Save();
                tray.ShowBalloonTip(3200,"Aigis","Keyboard shortcuts are already in use; tray controls still work.",ToolTipIcon.Info);
            }
            Step();if(!renderingFailed)tick.Start();
        };
        MouseDown+=OnDown; MouseMove+=OnMove; MouseUp+=OnUp;
        MouseCaptureChanged+=delegate{if(!Capture && pressed){pressed=false;dragging=false;Save();}};
        UpdateMenu();
    }
    double Now { get{return clock.Elapsed.TotalSeconds;} }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams
    {
        get{var cp=base.CreateParams;cp.ExStyle|=0x80000|0x80|0x08000000;
            if(prefs!=null && prefs.PassThrough) cp.ExStyle|=Native.TransparentStyle;
            return cp;} // layered, tool, no-activate
    }
    static ToolStripMenuItem Add(ToolStripItemCollection items,string label,Action action)
    {
        var item=new ToolStripMenuItem(label);item.Click+=delegate{action();};items.Add(item);return item;
    }
    int BadgeHeight {get{return prefs.TimerBadge && focus.Phase!=0 ? PetSizing.BadgeHeight(artHeight) : 0;}}
    void ApplySize(Rectangle area)
    {
        artHeight=PetSizing.Fit(prefs.Size,area.Size,prefs.TimerBadge);
        var next=new Size(PetSizing.Width(artHeight),artHeight+BadgeHeight);
        if(Size!=next){Size=next;lastKey=-1;}
    }
    bool TryGetSpot(Screen screen,out Point pos)
    {
        Point offset;
        Rectangle r=screen.WorkingArea;
        if(prefs.Spots.TryGetValue(screen.DeviceName,out offset))
        {
            pos=new Point(r.Left+offset.X,r.Top+offset.Y-artHeight);return true;
        }
        pos=Point.Empty;return false;
    }
    void FillScreens()
    {
        while(screens.DropDownItems.Count>0)
        {
            var old=screens.DropDownItems[0];screens.DropDownItems.RemoveAt(0);old.Dispose();
        }
        Screen[] available=Screen.AllScreens;
        for(int i=0;i<available.Length;i++)
        {
            Screen target=available[i];
            Add(screens.DropDownItems,"Display "+(i+1)+(target.Primary?" (primary)":""),delegate{MoveTo(target);});
        }
    }
    void MoveTo(Screen target)
    {
        StopRoam(true);Save();
        Rectangle r=target.WorkingArea;
        ApplySize(r);
        Point remembered;
        Location=ClampTo(TryGetSpot(target,out remembered)?remembered:new Point(r.Right-Width-24,r.Bottom-Height-16),r);
        Changed();
    }
    bool SetPassThrough(bool enabled)
    {
        StopRoam(true);
        if(!Native.ChangePassThrough(Handle,enabled))
        {
            if(!testing)tray.ShowBalloonTip(3500,"Aigis","Could not change click-through. Try again from the tray.",ToolTipIcon.Warning);
            return false;
        }
        prefs.PassThrough=enabled;
        pressed=false;dragging=false;Capture=false;Changed();
        return true;
    }
    Rectangle CurrentWorkArea()
    {
        return Screen.FromRectangle(Bounds).WorkingArea;
    }
    void ChooseSize(int preference)
    {
        StopRoam(true);
        Rectangle area=CurrentWorkArea();
        Point old=Location;
        int foot=old.Y+artHeight;
        int center=old.X+Width/2;
        prefs.Size=preference;
        ApplySize(area);
        Location=ClampTo(new Point(center-Width/2,foot-artHeight),area);Changed();
    }
    void RefreshLayout()
    {
        if(dragging)return;
        Rectangle area=CurrentWorkArea();
        Point old=Location;
        ApplySize(area);
        Point next=ClampTo(old,area);
        if(next!=old)Location=next;
    }
    void StartFocus(bool rest)
    {
        StopRoam(true);focus.Start(rest,Now);lastSecond=-1;
        RefreshLayout();UpdateMenu();
        if(Visible){state=0;Step();}
    }
    bool RegisterShortcuts()
    {
        if(shortcutsBound)return true;
        if(!Native.RegisterHotKey(Handle,HotkeyShow,HotkeyModifiers,(uint)Keys.A))return false;
        if(!Native.RegisterHotKey(Handle,HotkeyFocus,HotkeyModifiers,(uint)Keys.F))
        { Native.UnregisterHotKey(Handle,HotkeyShow);return false; }
        shortcutsBound=true;return true;
    }
    void ReleaseShortcuts()
    {
        if(!shortcutsBound)return;
        if(IsHandleCreated) { Native.UnregisterHotKey(Handle,HotkeyShow);Native.UnregisterHotKey(Handle,HotkeyFocus); }
        shortcutsBound=false;
    }
    void ToggleShortcuts()
    {
        if(shortcutsBound)ReleaseShortcuts();
        else if(!RegisterShortcuts())
            tray.ShowBalloonTip(3200,"Aigis","Keyboard shortcuts are already in use; tray controls still work.",ToolTipIcon.Info);
        prefs.Shortcuts=shortcutsBound;Save();UpdateMenu();
    }
    void UseShortcut(int id)
    {
        if(id==HotkeyShow)Toggle();
        if(id==HotkeyFocus)
        {
            if(focus.Phase==0)StartFocus(false);
            else if(focus.Paused)focus.Resume(Now);
            else focus.Pause(Now);
            UpdateMenu();
        }
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x312 && shortcutsBound)
        {
            int id=m.WParam.ToInt32();
            if(id==HotkeyShow || id==HotkeyFocus){UseShortcut(id);return;}
        }
        base.WndProc(ref m);
    }
    internal bool RunControlSmoke()
    {
        int height=Height;
        UseShortcut(HotkeyFocus);bool started=focus.Phase==1 && Height==height+24 && BadgeLabel().StartsWith("25:");
        UseShortcut(HotkeyFocus);bool paused=focus.Paused && BadgeLabel().EndsWith(" II");
        UseShortcut(HotkeyFocus);bool resumed=!focus.Paused;
        UseShortcut(HotkeyShow);bool hidden=!Visible;
        UseShortcut(HotkeyShow);bool restored=Visible;
        focus.Reset();RefreshLayout();Step();
        bool reset=Height==height;
        ChooseSize(1040);
        Step();
        Rectangle area=CurrentWorkArea();
        bool largeFits=area.Contains(Bounds) && artHeight>156 && prefs.Size==1040 && Rendered && drawnSize==Size;
        ChooseSize(156);
        Point hit=new Point(Left+Width/2,Top+artHeight/3);
        bool initiallyHit=Native.WindowAt(hit)==Handle;
        bool passes=SetPassThrough(true) && Native.IsPassThrough(Handle) &&
            (!initiallyHit || Native.WindowAt(hit)!=Handle);
        bool recovered=SetPassThrough(false) && !Native.IsPassThrough(Handle) &&
            (!initiallyHit || Native.WindowAt(hit)==Handle);
        Rectangle screen=CurrentWorkArea();
        Location=ClampTo(new Point(screen.Left+(screen.Width-Width)/2,screen.Bottom-Height-14),screen);
        Point home=Location;
        routine.Tick(0,0,false,false);
        bool walked=CompanionStep(120000,0,false) && CompanionStep(120600,0,false) && Location!=home;
        bool settled=CompanionStep(122500,0,false) && !roaming && Location==home && settleUntil>clock.ElapsedMilliseconds;
        if(!passes || !recovered)throw new InvalidOperationException("Layered click-through toggle or recovery failed.");
        if(!walked || !settled)throw new InvalidOperationException("Companion walk or settle failed: "+walked+"/"+settled);
        Shelter(true);bool hidForFullscreen=!Visible && wantVisible;
        Toggle();Shelter(false);bool respectedManualHide=!Visible && !wantVisible;
        Toggle();Shelter(true);Shelter(false);bool reappeared=Visible;
        return started && paused && resumed && hidden && restored && reset && largeFits && hidForFullscreen && respectedManualHide && reappeared;
    }
    Point ClampTo(Point p,Rectangle r)
    {
        return new Point(Math.Max(r.Left,Math.Min(p.X,r.Right-Width)),Math.Max(r.Top,Math.Min(p.Y,r.Bottom-Height)));
    }
    void Save()
    {
        if(testing)return;
        Point pos=roaming?roamOrigin:Location;
        var monitor=Screen.FromRectangle(new Rectangle(pos,Size));
        Rectangle r=monitor.WorkingArea;
        prefs.X=pos.X;prefs.Y=pos.Y;
        prefs.Spots[monitor.DeviceName]=new Point(Math.Max(0,pos.X-r.Left),Math.Max(0,pos.Y-r.Top+artHeight));
        prefs.Save();
    }
    void Changed(){StopRoam(true);routine.Defer(clock.ElapsedMilliseconds);pendingClick=-1;lastKey=-1;direction=-1;Save();UpdateMenu();Step();}
    void Toggle()
    {
        wantVisible=!wantVisible;
        if(!wantVisible){StopRoam(true);Save();}
        UpdateVisibility();
        if(Visible)Step();
        UpdateMenu();
    }
    void Shelter(bool enabled)
    {
        if(sheltered==enabled)return;
        sheltered=enabled;
        if(enabled)
        {
            StopRoam(true);pendingClick=-1;pressed=dragging=false;Capture=false;
            state=0;direction=-1;settleUntil=neutralUntil=0;
        }
        UpdateVisibility();UpdateMenu();
        if(!enabled && deferredNotice!=null)
        {
            if(!testing)tray.ShowBalloonTip(3000,"Aigis",deferredNotice,ToolTipIcon.Info);
            deferredNotice=null;
        }
    }
    void UpdateVisibility()
    {
        bool shouldShow=wantVisible && !sheltered;
        if(shouldShow && !Visible){RefreshLayout();lastKey=-1;Show();}
        if(!shouldShow && Visible)Hide();
        tick.Interval=shouldShow?32:220;
    }
    void Play(int row)
    {
        if(!wantVisible)Toggle();
        if(!Visible || prefs.Reduced)return;
        StopRoam(true);
        long ms=clock.ElapsedMilliseconds;
        routine.Defer(ms);settleUntil=neutralUntil=0;
        actionReady=ms+(state==0 && direction<0 ? 0 : 55);
        state=row;started=actionReady;direction=-1;lastKey=-1;
    }
    void OnDown(object sender,MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left || prefs.PassThrough)return;
        StopRoam(false);routine.Defer(clock.ElapsedMilliseconds);settleUntil=neutralUntil=0;
        pressed=true;dragging=false;startPointer=lastPointer=Cursor.Position;
        grabX=(double)e.X/Math.Max(1,Width);grabY=(double)e.Y/Math.Max(1,Height);
        Capture=true;
    }
    void OnMove(object sender,MouseEventArgs e)
    {
        if(!pressed || (Control.MouseButtons & MouseButtons.Left)==0)return;
        Point p=Cursor.Position;
        if(!dragging && (Math.Abs(p.X-startPointer.X)>3 || Math.Abs(p.Y-startPointer.Y)>3))
        { Save();dragging=true;pendingClick=-1;started=clock.ElapsedMilliseconds; }
        if(dragging)
        {
            if(p.X!=lastPointer.X)dragRow=p.X<lastPointer.X?2:1;
            if(p!=lastPointer)dragMotion=clock.ElapsedMilliseconds;
            Rectangle work=Screen.FromPoint(p).WorkingArea;
            ApplySize(work);
            Location=ClampTo(new Point(p.X-(int)Math.Round(grabX*Width),p.Y-(int)Math.Round(grabY*Height)),work);
            lastPointer=p;
        }
    }
    void OnUp(object sender,MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left||!pressed)return;
        bool moved=dragging;pressed=false;dragging=false;Capture=false;started=clock.ElapsedMilliseconds;
        if(moved){state=0;BeginSettle(dragRow,lastDragFrame);Save();return;}
        if(pendingClick==3 && clock.ElapsedMilliseconds<=clickDue){pendingClick=-1;Play(4);}
        else{pendingClick=3;clickDue=clock.ElapsedMilliseconds+SystemInformation.DoubleClickTime;}
    }
    void UpdateMenu()
    {
        show.Text=wantVisible?(sheltered?"Hide Aigis (paused for fullscreen)":"Hide Aigis"):"Show Aigis";
        gaze.Checked=prefs.Gaze;reduced.Checked=prefs.Reduced;top.Checked=prefs.Top;
        badge.Checked=prefs.TimerBadge;shortcuts.Checked=shortcutsBound;
        personality.Checked=prefs.Personality;passthrough.Checked=prefs.PassThrough;fullScreenSetting.Checked=prefs.Fullscreen;
        for(int i=0;i<Sizes.Length;i++)scale[i].Checked=Sizes[i]==prefs.Size;
        pause.Enabled=focus.Phase!=0;pause.Text=focus.Paused?"Resume timer":"Pause timer";
        int left=(int)Math.Ceiling(focus.Remaining(Now));
        focusStatus.Text=focus.Phase==0?"No timer running":string.Format("{0}: {1:00}:{2:00}{3}",focus.Phase==1?"Focus":"Break",left/60,left%60,focus.Paused?" (paused)":"");
        tray.Text=focus.Phase==0?"Aigis Desktop":"Aigis | "+focusStatus.Text;
    }
    void Step()
    {
        long ms=clock.ElapsedMilliseconds;
        if(!testing && ms>=nextCoverCheck)
        {
            nextCoverCheck=ms+240;
            Shelter(prefs.Fullscreen && Native.IsFullscreenOver(Screen.FromRectangle(Bounds).Bounds));
        }
        if(focus.Tick(Now))
        {
            RefreshLayout();
            string notice=focus.Phase==2?"Focus complete. Take a five-minute break.":"Break over.";
            if(sheltered)deferredNotice=notice;
            else if(!testing)tray.ShowBalloonTip(3000,"Aigis",notice,ToolTipIcon.Info);
            if(Visible && !prefs.Reduced && focus.Phase==2)Play(3);
        }
        int secs=(int)Now;if(secs!=lastSecond){lastSecond=secs;RefreshLayout();UpdateMenu();}
        if(!Visible)return;
        if(pendingClick>=0 && ms>=clickDue){int p=pendingClick;pendingClick=-1;Play(p);}
        if(prefs.Reduced){Draw(0,6);return;}
        if(dragging && ms-dragMotion<120){lastDragFrame=Motion.Frame(dragRow,Math.Max(0,ms-started));Draw(dragRow,lastDragFrame);return;}
        if(state!=0)
        {
            if(ms<actionReady){Draw(0,6);return;}
            int frame=Motion.Frame(state,ms-started);
            if(frame>=0){Draw(state,frame);return;}
            state=0;started=ms;neutralUntil=ms+80;
        }
        if(ms<settleUntil){Draw(settleRow,settleFrame);return;}
        if(ms<neutralUntil){Draw(0,6);return;}
        if(CompanionStep(ms,testing?0:Native.IdleMilliseconds(),!testing && Rectangle.Inflate(Bounds,48,36).Contains(Cursor.Position)))return;
        if(prefs.Gaze&&!pressed)
        {
            Point c=Cursor.Position;double x=c.X-(Left+Width*.5),y=c.Y-(Top+artHeight*.28);
            double near=Math.Max(25,artHeight*.10), far=Math.Max(350,artHeight*.85);
            if(x*x+y*y>near*near && x*x+y*y<far*far)
            {
                if(direction<0 || ms-gazeChanged>=45)
                {
                    int d=Motion.Direction(x,y);
                    if(d!=direction){direction=Motion.NextDirection(direction,d);gazeChanged=ms;}
                }
                if(direction>=0){Draw(9+direction/8,direction%8);return;}
            }
        }
        direction=-1;Draw(0,Motion.Frame(0,ms-started));
    }
    void BeginSettle(int row,int last)
    {
        settleRow=row;settleFrame=Motion.GroundedFrame(last);
        settleUntil=clock.ElapsedMilliseconds+90;neutralUntil=settleUntil+80;
    }
    void StopRoam(bool returnHome)
    {
        if(!roaming)return;
        roaming=false;
        if(returnHome)Location=ClampTo(roamOrigin,Screen.FromPoint(roamOrigin).WorkingArea);
    }
    bool CompanionStep(long ms,uint idle,bool nearby)
    {
        if(focus.Phase==1){StopRoam(true);routine.Tick(ms,0,false,false);Draw(0,6);return true;}
        bool active=prefs.Personality && !pressed && pendingClick<0 && !menu.Visible;
        if(!active){StopRoam(true);routine.Tick(ms,0,false,false);return false;}
        Rectangle r=CurrentWorkArea();
        bool canWalk=artHeight<=416 && r.Bottom-(Top+artHeight)<=74;
        int action=routine.Tick(ms,idle,true,canWalk && !nearby && !roaming);
        if(action==2){StopRoam(true);Draw(0,3);return true;}
        if(action==3){Play(3);Draw(3,0);return true;}
        if(action==1)
        {
            int max=Math.Min(72,Math.Max(30,artHeight/3));
            int left=Left-r.Left,right=r.Right-Right;
            int amount=Math.Min(max,Math.Max(left,right));
            if(amount>=24)
            {
                roamOrigin=Location;roamDistance=right>=left?amount:-amount;
                roamStarted=ms;roaming=true;
            }
        }
        if(!roaming)return false;
        long elapsed=ms-roamStarted;
        if(!canWalk || elapsed>=2400){int r0=roamDistance>0?2:1;StopRoam(true);BeginSettle(r0,Motion.Frame(r0,elapsed));Draw(settleRow,settleFrame);return true;}
        bool outbound=elapsed<1200;
        double fraction=outbound?elapsed/1200.0:(2400-elapsed)/1200.0;
        double ease=fraction*fraction*(3-2*fraction);
        Location=ClampTo(new Point(roamOrigin.X+(int)Math.Round(roamDistance*ease),roamOrigin.Y),r);
        int row=(outbound==(roamDistance>0))?1:2;
        Draw(row,Motion.Frame(row,elapsed));
        return true;
    }
    string BadgeLabel()
    {
        if(BadgeHeight==0)return null;
        int left=(int)Math.Ceiling(focus.Remaining(Now));
        return string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}{2}",left/60,left%60,focus.Paused?" II":"");
    }
    void PaintBadge(Graphics g,string label)
    {
        int h=BadgeHeight-4;
        int w=Math.Min(Width-4,Math.Max(88,h*4)), x=(Width-w)/2, y=artHeight+2;
        if(w<h || h<4)return;
        var pill=new Rectangle(x,y,w,h);
        g.CompositingMode=CompositingMode.SourceOver;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var path=new GraphicsPath())
        using(var bg=new SolidBrush(Color.FromArgb(234,24,24,39)))
        using(var border=new Pen(focus.Phase==2?Color.FromArgb(103,198,211):Color.FromArgb(230,188,99)))
        using(var font=new Font("Segoe UI",Math.Max(10,(float)(h*.53)),FontStyle.Bold,GraphicsUnit.Pixel))
        using(var layout=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })
        {
            path.AddArc(x,y,h,h,90,180);
            path.AddArc(x+w-h,y,h,h,270,180);path.CloseFigure();
            g.FillPath(bg,path);g.DrawPath(border,path);
            g.DrawString(label,font,Brushes.White,pill,layout);
        }
    }
    void Draw(int row,int col)
    {
        int key=row*8+col;
        string label=BadgeLabel();
        if(renderingFailed || (key==lastKey && label==drawnBadge && drawnSize==Size))return;
        using (var frame=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb))
        {
            using (Graphics g=Graphics.FromImage(frame))
            {
                g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(atlas,new Rectangle(0,0,Width,artHeight),Sprite.Cell(row,col),GraphicsUnit.Pixel);
                if(label!=null)PaintBadge(g,label);
            }
            try { Native.Draw(Handle,Location,frame); }
            catch(System.ComponentModel.Win32Exception e)
            {
                HandleRenderFailure(e); return;
            }
            catch(InvalidOperationException e)
            {
                HandleRenderFailure(e); return;
            }
        }
        lastKey=key;drawnSize=Size;drawnBadge=label;Rendered=true;
    }
    void HandleRenderFailure(Exception error)
    {
        renderingFailed=true;tick.Stop();
        BeginInvoke((Action)delegate
        {
            if(!testing)MessageBox.Show("Aigis could not draw on the desktop. You can relaunch her from Aigis.exe.\n\n"+error.Message,
                "Aigis Desktop",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            Close();
        });
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    { Save();base.OnFormClosing(e); }
    protected override void OnFormClosed(FormClosedEventArgs e)
    { ReleaseShortcuts();tick.Stop();tray.Visible=false;base.OnFormClosed(e); }
    protected override void Dispose(bool disposing)
    {
        if(disposing){ReleaseShortcuts();if(tick!=null)tick.Dispose();if(tray!=null)tray.Dispose();if(menu!=null)menu.Dispose();if(atlas!=null)atlas.Dispose();if(icon!=null)icon.Dispose();}
        base.Dispose(disposing);
    }
}

static class Native
{
    internal const int TransparentStyle=0x20;
    const int ExtendedStyle=-20;
    [StructLayout(LayoutKind.Sequential)] struct WinRect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out WinRect bounds);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out WinRect bounds,int size);
    internal static bool IsFullscreenOver(Rectangle screen)
    {
        IntPtr hwnd=GetForegroundWindow();
        if(hwnd==IntPtr.Zero || hwnd==GetShellWindow() || hwnd==GetDesktopWindow() || IsIconic(hwnd))return false;
        uint pid;
        if(GetWindowThreadProcessId(hwnd,out pid)==0 || pid==GetCurrentProcessId())return false;
        WinRect w;
        if(DwmGetWindowAttribute(hwnd,9,out w,Marshal.SizeOf(typeof(WinRect)))!=0 && !GetWindowRect(hwnd,out w))return false;
        bool normalMaximized=IsZoomed(hwnd) && (GetWindowLong(hwnd,-16)&0x00C00000)!=0;
        return DesktopCover.Covers(Rectangle.FromLTRB(w.Left,w.Top,w.Right,w.Bottom),screen,normalMaximized);
    }
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW",SetLastError=true)] static extern int SetWindowLong(IntPtr hwnd,int index,int style);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pt pt);
    internal static IntPtr WindowAt(Point p){return WindowFromPoint(new Pt(p.X,p.Y));}
    internal static uint IdleMilliseconds()
    {
        var info=new LastInput{Size=(uint)Marshal.SizeOf(typeof(LastInput))};
        return GetLastInputInfo(ref info)?unchecked((uint)Environment.TickCount-info.Time):0;
    }
    internal static bool IsPassThrough(IntPtr hwnd)
    {return (GetWindowLong(hwnd,ExtendedStyle)&TransparentStyle)!=0;}
    internal static bool ChangePassThrough(IntPtr hwnd,bool enabled)
    {
        int prior=GetWindowLong(hwnd,ExtendedStyle);
        int updated=enabled?prior|TransparentStyle:prior&~TransparentStyle;
        if(prior!=updated)SetWindowLong(hwnd,ExtendedStyle,updated);
        return IsPassThrough(hwnd)==enabled;
    }
    [StructLayout(LayoutKind.Sequential)] struct Pt { public int X,Y; public Pt(int x,int y){X=x;Y=y;} }
    [StructLayout(LayoutKind.Sequential)] struct Sz { public int W,H; public Sz(int w,int h){W=w;H=h;} }
    [StructLayout(LayoutKind.Sequential, Pack=1)] struct Blend { public byte Operation,Flags,Alpha,Format; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo {
        public uint Header;public int Width,Height;public ushort Planes,Depth;public uint Comp,Image;
        public int XP,YP;public uint Used,Important,Colors;
    }
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref Pt to,ref Sz size,IntPtr source,ref Pt from,uint key,ref Blend blend,uint flags);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr hWnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool UnregisterHotKey(IntPtr hWnd,int id);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("kernel32.dll", EntryPoint="RtlMoveMemory")]
    static extern void CopyMemory(IntPtr destination,IntPtr source,UIntPtr length);
    internal static void Draw(IntPtr hwnd,Point location,Bitmap frame)
    {
        IntPtr hdc=CreateCompatibleDC(IntPtr.Zero),bits,bmp=IntPtr.Zero,prior=IntPtr.Zero;
        if(hdc==IntPtr.Zero)throw new InvalidOperationException("Could not initialize the desktop surface.");
        try
        {
            var info=new BitmapInfo{Header=40,Width=frame.Width,Height=-frame.Height,Planes=1,Depth=32};
            bmp=CreateDIBSection(hdc,ref info,0,out bits,IntPtr.Zero,0);
            if(bmp==IntPtr.Zero||bits==IntPtr.Zero)throw new InvalidOperationException("Could not allocate the desktop surface.");
            var data=frame.LockBits(new Rectangle(Point.Empty,frame.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try
            {
                int rowBytes=frame.Width*4;
                if(data.Stride==rowBytes)
                    CopyMemory(bits,data.Scan0,new UIntPtr((uint)(rowBytes*frame.Height)));
                else for(int y=0;y<frame.Height;y++)
                    CopyMemory(IntPtr.Add(bits,y*rowBytes),IntPtr.Add(data.Scan0,y*data.Stride),new UIntPtr((uint)rowBytes));
            }
            finally{frame.UnlockBits(data);}
            prior=SelectObject(hdc,bmp);
            if(prior==IntPtr.Zero || prior==new IntPtr(-1))throw new InvalidOperationException("Could not bind the desktop surface.");
            var to=new Pt(location.X,location.Y);var from=new Pt(0,0);var size=new Sz(frame.Width,frame.Height);
            var blend=new Blend{Alpha=255,Format=1};
            if(!UpdateLayeredWindow(hwnd,IntPtr.Zero,ref to,ref size,hdc,ref from,0,ref blend,2))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally {if(prior!=IntPtr.Zero && prior!=new IntPtr(-1))SelectObject(hdc,prior);if(bmp!=IntPtr.Zero)DeleteObject(bmp);DeleteDC(hdc);}
    }
}
