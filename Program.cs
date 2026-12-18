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
using Timer = System.Windows.Forms.Timer;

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
            Check(Motion.Frame(0,1099)>=0 && Motion.Frame(0,1100)==0 && Motion.Frame(4,Motion.Length(4))==-1, "clip timing");
            var work = new Focus();
            work.Start(false,100); Check(work.Phase==1 && work.Remaining(110)==1490,"focus start");
            work.Pause(110); Check(work.Remaining(400)==1490,"focus pause");
            work.Resume(500); Check(!work.Tick(1989) && work.Tick(1990) && work.Phase==2,"focus completion");
            var pref = new Prefs(); pref.Size=7; Check(Prefs.Parse(pref.Encode()).Size==104, "settings validation");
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
            File.WriteAllText(path,"PASS: all 74 populated cells, 16 gaze directions, animation timing, focus transitions, settings" + (desktop ? ", layered desktop launch, cancelled-close recovery, and timer badge / shortcut actions." : "."));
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

sealed class Prefs
{
    internal bool Gaze=true, Reduced=false, Top=true, TimerBadge=true, Shortcuts=false;
    internal int Size=104, X=int.MinValue, Y=int.MinValue;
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
            switch(s[0]){
                case "size": if(int.TryParse(s[1],out i) && (i==78||i==104||i==156||i==208))p.Size=i;break;
                case "x": if(int.TryParse(s[1],out i))p.X=i;break;
                case "y": if(int.TryParse(s[1],out i))p.Y=i;break;
                case "gaze": if(bool.TryParse(s[1],out b))p.Gaze=b;break;
                case "reduced": if(bool.TryParse(s[1],out b))p.Reduced=b;break;
                case "top": if(bool.TryParse(s[1],out b))p.Top=b;break;
                case "badge": if(bool.TryParse(s[1],out b))p.TimerBadge=b;break;
                case "shortcuts": if(bool.TryParse(s[1],out b))p.Shortcuts=b;break;
            }
        }
        return p;
    }
    internal string Encode()
    {
        return string.Format(CultureInfo.InvariantCulture,"size={0}\nx={1}\ny={2}\ngaze={3}\nreduced={4}\ntop={5}\nbadge={6}\nshortcuts={7}\n",Size,X,Y,Gaze,Reduced,Top,TimerBadge,Shortcuts);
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
    readonly bool testing;
    readonly ToolStripMenuItem show, pause, focusStatus, gaze, reduced, top, badge, shortcuts;
    readonly ToolStripMenuItem[] scale = new ToolStripMenuItem[4];
    static readonly int[] Sizes = {78,104,156,208};
    int state=0, lastKey=-1, direction=-1, dragRow=1, lastSecond=-1, pendingClick=-1;
    long started, gazeChanged, dragMotion, clickDue;
    bool pressed, dragging, renderingFailed, shortcutsBound;
    string drawnBadge;
    Size drawnSize;
    const int HotkeyShow=0xA150, HotkeyFocus=0xA151;
    const uint HotkeyModifiers=0x4003; // NOREPEAT | CONTROL | ALT
    Point startPointer, startLocation, lastPointer;
    internal bool Rendered {get;private set;}
    internal bool IsTicking {get{return tick.Enabled;}}
    internal bool RenderFailed {get{return renderingFailed;}}

    internal Pet(bool testing=false)
    {
        this.testing=testing;
        atlas=Sprite.Open(); icon=Sprite.Icon(); prefs=testing?new Prefs():Prefs.Load();
        AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual; Text="Aigis Desktop"; Icon=icon; TopMost=prefs.Top;
        ApplySize();
        var screen = Screen.PrimaryScreen.WorkingArea;
        Location = prefs.X==int.MinValue||prefs.Y==int.MinValue ? new Point(screen.Right-Width-24,screen.Bottom-Height-16) : Clamp(new Point(prefs.X,prefs.Y));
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
        shortcuts=Add(menu.Items,"Enable keyboard shortcuts",ToggleShortcuts);
        shortcuts.ToolTipText="Ctrl+Alt+A: show or hide. Ctrl+Alt+F: start or pause focus.";
        var sizes=new ToolStripMenuItem("Size");menu.Items.Add(sizes);
        string[] labels={"Small","Medium","Large","Extra large"};
        for(int i=0;i<Sizes.Length;i++)
        {
            int t=i;
            scale[i]=Add(sizes.DropDownItems,labels[i],delegate{Point p=Location;int bottom=Bottom;prefs.Size=Sizes[t];ApplySize();Location=Clamp(new Point(p.X,bottom-Height));Changed();});
        }
        Add(menu.Items,"Reset position",delegate{var r=Screen.PrimaryScreen.WorkingArea;Location=new Point(r.Right-Width-24,r.Bottom-Height-16);Save();});
        menu.Items.Add(new ToolStripSeparator());
        Add(menu.Items,"About Aigis",delegate{MessageBox.Show("Aigis Companion 1.1\n\nClick to wave, double-click to jump, and drag to move. The tray icon shows settings and the focus timer.\n\nUnofficial Persona 3 fan companion. Works offline; no sign-in or telemetry.","Aigis Desktop",MessageBoxButtons.OK,MessageBoxIcon.Information);});
        Add(menu.Items,"Exit",Close);
        menu.Opening+=delegate{UpdateMenu();};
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
        get{var cp=base.CreateParams;cp.ExStyle|=0x80000|0x80|0x08000000;return cp;} // layered, tool, no-activate
    }
    static ToolStripMenuItem Add(ToolStripItemCollection items,string label,Action action)
    {
        var item=new ToolStripMenuItem(label);item.Click+=delegate{action();};items.Add(item);return item;
    }
    int BadgeHeight {get{return prefs.TimerBadge && focus.Phase!=0 ? 24 : 0;}}
    void ApplySize(){Size=new Size((int)Math.Round(prefs.Size*192.0/208),prefs.Size+BadgeHeight);}
    void RefreshLayout()
    {
        int desired=prefs.Size+BadgeHeight;
        if(Height==desired)return;
        Point old=Location;
        ApplySize();Location=Clamp(old);lastKey=-1;
    }
    void StartFocus(bool rest)
    {
        focus.Start(rest,Now);lastSecond=-1;
        RefreshLayout();UpdateMenu();
        if(Visible)Play(rest?6:7);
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
        return started && paused && resumed && hidden && restored && Height==height;
    }
    Point Clamp(Point p)
    {
        Rectangle r=Screen.FromRectangle(new Rectangle(p,Size)).WorkingArea;
        return new Point(Math.Max(r.Left,Math.Min(p.X,r.Right-Width)),Math.Max(r.Top,Math.Min(p.Y,r.Bottom-Height)));
    }
    void Save(){if(testing)return;prefs.X=Left;prefs.Y=Top;prefs.Save();}
    void Changed(){pendingClick=-1;lastKey=-1;direction=-1;Save();UpdateMenu();Step();}
    void Toggle()
    {
        if(Visible){Save();Hide();tick.Interval=250;}
        else{Location=Clamp(Location);lastKey=-1;Show();tick.Interval=32;Step();}
        UpdateMenu();
    }
    void Play(int row)
    {
        if(!Visible)Toggle();if(prefs.Reduced)return;
        state=row;started=clock.ElapsedMilliseconds;lastKey=-1;
    }
    void OnDown(object sender,MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left)return;
        pressed=true;dragging=false;startPointer=lastPointer=Cursor.Position;startLocation=Location;Capture=true;
    }
    void OnMove(object sender,MouseEventArgs e)
    {
        if(!pressed || (Control.MouseButtons & MouseButtons.Left)==0)return;
        Point p=Cursor.Position;
        if(!dragging && (Math.Abs(p.X-startPointer.X)>3 || Math.Abs(p.Y-startPointer.Y)>3))
        { dragging=true;pendingClick=-1;started=clock.ElapsedMilliseconds; }
        if(dragging)
        {
            if(p.X!=lastPointer.X)dragRow=p.X<lastPointer.X?2:1;
            if(p!=lastPointer)dragMotion=clock.ElapsedMilliseconds;
            Location=Clamp(new Point(startLocation.X+p.X-startPointer.X,startLocation.Y+p.Y-startPointer.Y));lastPointer=p;
        }
    }
    void OnUp(object sender,MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left||!pressed)return;
        bool moved=dragging;pressed=false;dragging=false;Capture=false;started=clock.ElapsedMilliseconds;
        if(moved){state=0;Save();return;}
        if(pendingClick==3 && clock.ElapsedMilliseconds<=clickDue){pendingClick=-1;Play(4);}
        else{pendingClick=3;clickDue=clock.ElapsedMilliseconds+SystemInformation.DoubleClickTime;}
    }
    void UpdateMenu()
    {
        show.Text=Visible?"Hide Aigis":"Show Aigis";
        gaze.Checked=prefs.Gaze;reduced.Checked=prefs.Reduced;top.Checked=prefs.Top;
        badge.Checked=prefs.TimerBadge;shortcuts.Checked=shortcutsBound;
        for(int i=0;i<Sizes.Length;i++)scale[i].Checked=Sizes[i]==prefs.Size;
        pause.Enabled=focus.Phase!=0;pause.Text=focus.Paused?"Resume timer":"Pause timer";
        int left=(int)Math.Ceiling(focus.Remaining(Now));
        focusStatus.Text=focus.Phase==0?"No timer running":string.Format("{0}: {1:00}:{2:00}{3}",focus.Phase==1?"Focus":"Break",left/60,left%60,focus.Paused?" (paused)":"");
        tray.Text=focus.Phase==0?"Aigis Desktop":"Aigis | "+focusStatus.Text;
    }
    void Step()
    {
        long ms=clock.ElapsedMilliseconds;
        if(focus.Tick(Now))
        {
            RefreshLayout();
            if(!testing)tray.ShowBalloonTip(3000,"Aigis",focus.Phase==2?"Focus complete. Take a five-minute break.":"Break over.",ToolTipIcon.Info);
            if(Visible && !prefs.Reduced)Play(focus.Phase==2?3:4);
        }
        int secs=(int)Now;if(secs!=lastSecond){lastSecond=secs;UpdateMenu();}
        if(!Visible)return;
        if(pendingClick>=0 && ms>=clickDue){int p=pendingClick;pendingClick=-1;Play(p);}
        if(prefs.Reduced){Draw(0,6);return;}
        if(dragging && ms-dragMotion<120){Draw(dragRow,Motion.Frame(dragRow,ms-started));return;}
        if(state!=0)
        {
            int frame=Motion.Frame(state,ms-started);
            if(frame>=0){Draw(state,frame);return;}
            state=0;started=ms;
        }
        if(prefs.Gaze&&!pressed)
        {
            Point c=Cursor.Position;double x=c.X-(Left+Width*.5),y=c.Y-(Top+prefs.Size*.28);
            if(x*x+y*y>625 && x*x+y*y<122500)
            {
                if(!((direction>=0)&&(ms-gazeChanged<85)))
                {
                    int d=Motion.Direction(x,y);
                    if(d!=direction){direction=d;gazeChanged=ms;}
                }
                if(direction>=0){Draw(9+direction/8,direction%8);return;}
            }
        }
        direction=-1;Draw(0,Motion.Frame(0,ms-started));
    }
    string BadgeLabel()
    {
        if(BadgeHeight==0)return null;
        int left=(int)Math.Ceiling(focus.Remaining(Now));
        return string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}{2}",left/60,left%60,focus.Paused?" II":"");
    }
    void PaintBadge(Graphics g,string label)
    {
        int w=Math.Min(Width-4,96), x=(Width-w)/2, y=prefs.Size+2;
        var pill=new Rectangle(x,y,w,20);
        g.CompositingMode=CompositingMode.SourceOver;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var path=new GraphicsPath())
        using(var bg=new SolidBrush(Color.FromArgb(234,24,24,39)))
        using(var border=new Pen(focus.Phase==2?Color.FromArgb(103,198,211):Color.FromArgb(230,188,99)))
        using(var font=new Font("Segoe UI",9,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var layout=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })
        {
            path.AddArc(x,y,20,20,90,180);
            path.AddArc(x+w-20,y,20,20,270,180);path.CloseFigure();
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
                g.DrawImage(atlas,new Rectangle(0,0,Width,prefs.Size),Sprite.Cell(row,col),GraphicsUnit.Pixel);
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
                byte[] bytes=new byte[frame.Width*4];
                for(int y=0;y<frame.Height;y++){Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),bytes,0,bytes.Length);Marshal.Copy(bytes,0,IntPtr.Add(bits,y*bytes.Length),bytes.Length);}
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
