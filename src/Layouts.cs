// Layouts - one press sets up your three monitors.
// The program looks at its own file name: "Coding.exe" does Coding, "Show Brave.exe" brings up Brave.
// Sliver holds the windows. The zones of each layout are in Coding.ini, Testing.ini and so on, and change from Sliver's settings window.
// This opens the apps that are closed, tells Sliver which layout to use, tidies up, and lets OBS know.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class Win {
    public IntPtr H; public string Exe = "", Cls = "", Title = "";
    public char State = 'n';           // n normal, x maximized, m minimized
    public Rectangle R; public bool Top, Front, Game, Launcher, Full;   // Full = covers a whole monitor, like a game or a full-screen video
}

// An app the layouts know how to find and open. Name is what Windows calls it in the Start menu.
class App {
    public string Name, Short; public string[] Exes;
    public App(string name, string sh, params string[] exes) { Name = name; Short = sh; Exes = exes; }
    public bool Is(string exe) { return Array.Exists(Exes, x => exe == x || (x.EndsWith("*") && exe.StartsWith(x.TrimEnd('*')))); }
}

class Plan { public string[] Open; public string Front, Obs; public bool ClearMain, Split, Game; }

static class Program {
    public static readonly string[] Names = { "Coding", "Testing", "Gaming", "Everyday", "Design" };
    static readonly string[] Labels = { "Code", "Test", "Game", "Day", "Design" };
    public static readonly Color[] Colors = { Color.FromArgb(203,166,247), Color.FromArgb(137,180,250), Color.FromArgb(250,179,135), Color.FromArgb(166,227,161), Color.FromArgb(245,194,231) };
    static readonly App[] Apps = {
        new App("T3 Code", "T3 Code", "t3 code*"), new App("ChatGPT", "ChatGPT", "chatgpt", "codex"), new App("Claude", "Claude", "claude"),
        new App("Brave", "Brave", "brave"), new App("Discord", "Discord", "discord"), new App("OBS Studio", "OBS", "obs64") };
    static readonly Plan[] Plans = {
        new Plan { Open = new[] { "T3 Code", "Claude", "ChatGPT", "OBS", "Discord", "Brave" }, Front = "T3 Code", Obs = "Coding" },
        new Plan { Open = new[] { "T3 Code", "OBS", "Brave" }, Front = "T3 Code", Obs = "Coding", Game = true },      // Game = bring up the game if there is one
        new Plan { Open = new[] { "OBS", "Discord", "Brave" }, Front = "Brave", Obs = "Gaming", ClearMain = true, Game = true },
        new Plan { Open = new[] { "Claude", "ChatGPT", "Brave" }, Front = "Claude", Obs = "Everyday", Split = true },
        new Plan { Open = new[] { "ChatGPT", "Claude", "T3 Code", "OBS", "Discord", "Brave" }, Front = "ChatGPT", Obs = "Coding" } };   // Design: OBS shows the main monitor, same as Code
    static App Find(string name) { return Array.Find(Apps, a => a.Short == name); }
    // Anything run from these folders is a game, windowed or not, and never gets minimized
    static readonly string[] GameDirs = { "\\steamapps\\common\\", "\\epic games\\", "\\battlestate games\\", "\\call of duty", "\\riot games\\", "\\xboxgames\\", "\\delta force", "\\ea games\\", "\\gog games\\" };
    static readonly string[] OwnGames = { "\\county line", "\\county-line", "\\countyline", "\\bellwake" };      // these have a launcher in the same folder
    static readonly string[] Engines = { "UnityWndClass", "UnrealWindow", "SDL_app", "GLFW30", "Engine" };
    static readonly string[] SkipExe = { "sliver", "lively", "lively.ui.winui", "crosshairx", "lockapp", "textinputhost", "streamdeck", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "nvidia overlay" };
    static readonly string[] SkipCls = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow" };
    public static string Dir;

    [STAThread]
    static int Main(string[] args) {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (Exception) { try { SetProcessDPIAware(); } catch (Exception) { } }
        Dir = Path.GetDirectoryName(Application.ExecutablePath);
        string me = Path.GetFileNameWithoutExtension(Application.ExecutablePath);
        Application.EnableVisualStyles();
        if (args.Length == 1) me = args[0];
        if (me == "Save Layout") me = "Testing";                          // the old Save key now does this
        int n = Array.FindIndex(Names, x => x.Equals(me, StringComparison.OrdinalIgnoreCase));
        try {
            if (me.Equals("Cue Card", StringComparison.OrdinalIgnoreCase)) { PostMessage(new IntPtr(0xffff), RegisterWindowMessage("Sliver.CueCard"), IntPtr.Zero, IntPtr.Zero); return 0; }
            if (me.StartsWith("Show ", StringComparison.OrdinalIgnoreCase)) {
                App a = Array.Find(Apps, x => x.Short.Equals(me.Substring(5), StringComparison.OrdinalIgnoreCase));
                if (a != null) { ShowApp(a); return 0; }
            }
            if (n < 0) return 1;
            using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, "Layouts.Stop"))
            using (var one = new Mutex(false, "Layouts.One")) {
                Stop = stop; bool mine = false;                       // a newer press takes over from one still waiting on an app
                try { mine = one.WaitOne(0); if (!mine) { stop.Set(); mine = one.WaitOne(4000); } } catch (AbandonedMutexException) { mine = true; }
                if (!mine) return 0;
                stop.Reset();
                string msg = Standard(n);
                one.ReleaseMutex();
                if (msg != null && !GameInFront()) Application.Run(new Toast(Labels[n], msg, Colors[n], msg.StartsWith("Couldn") ? 4000 : 1300));
            }
        } catch (Exception e) {
            Log(e); return 1;
        }
        return 0;
    }

    static EventWaitHandle Stop;

    // ---- reading the windows on screen
    static string ExeOf(IntPtr h) { string p = PathOf(h); return p == null ? null : Path.GetFileNameWithoutExtension(p).ToLowerInvariant(); }
    static string PathOf(IntPtr h) {
        uint pid; GetWindowThreadProcessId(h, out pid);
        if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return null;
        IntPtr p = OpenProcess(0x1000, false, pid);
        if (p == IntPtr.Zero) return null;
        try {
            var sb = new StringBuilder(1024); int size = sb.Capacity;
            return QueryFullProcessImageName(p, 0, sb, ref size) ? sb.ToString() : null;
        } finally { CloseHandle(p); }
    }

    // A game fills a whole monitor and has no title bar. Never touch those.
    static bool IsGame(IntPtr h, Rectangle r) {
        if (IsZoomed(h) || IsIconic(h)) return false;
        if ((GetWindowLong(h, -16) & 0x00C00000) == 0x00C00000) return false;
        Rectangle m = Near(r).Bounds;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }
    static Rectangle RectOf(IntPtr h) { RECT r; GetWindowRect(h, out r); return Rectangle.FromLTRB(r.L, r.T, r.R, r.B); }
    static bool GameInFront() { IntPtr f = GetForegroundWindow(); return f != IntPtr.Zero && ExeOf(f) != null && ExeOf(f) != "explorer" && IsGame(f, RectOf(f)); }

    // front to back
    public static List<Win> Scan() {
        var list = new List<Win>(); IntPtr fg = GetForegroundWindow();
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            int cloaked = 0; try { DwmGetWindowAttribute(h, 14, out cloaked, 4); } catch (Exception) { }
            if (cloaked != 0) return true;
            int ex = GetWindowLong(h, -20);
            if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;                       // tool window
            if (GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true;         // belongs to another window
            var t = new StringBuilder(512); GetWindowText(h, t, 512); if (t.Length == 0) return true;
            var c = new StringBuilder(256); GetClassName(h, c, 256);
            if (Array.IndexOf(SkipCls, c.ToString()) >= 0) return true;
            string exe = ExeOf(h); if (exe == null || Array.IndexOf(SkipExe, exe) >= 0) return true;
            var w = new Win { H = h, Exe = exe, Cls = c.ToString(), Title = Clean(t.ToString()), Top = (ex & 8) != 0, Front = h == fg };
            Rectangle now = RectOf(h);
            w.Full = IsGame(h, now);
            string from = (PathOf(h) ?? "").ToLowerInvariant(); 
            bool store = Array.Exists(GameDirs, d => from.Contains(d)), own = Array.Exists(OwnGames, d => from.Contains(d)), starter = exe.Contains("launcher") || exe.Contains("riotclient");
            w.Game = (store && !starter) || (own && (w.Full || Array.IndexOf(Engines, w.Cls) >= 0)); w.Launcher = (store || own) && !w.Game;
            w.State = IsIconic(h) ? 'm' : IsZoomed(h) ? 'x' : 'n';
            w.R = now;
            if (w.State == 'm') { var p = new PLACE(); p.Len = Marshal.SizeOf(typeof(PLACE)); GetWindowPlacement(h, ref p); w.R = Rectangle.FromLTRB(p.Normal.L, p.Normal.T, p.Normal.R, p.Normal.B); }
            list.Add(w); return true;
        }, IntPtr.Zero);
        return list;
    }
    static string Clean(string s) { return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

    // ---- monitors
    class Mon { public Rectangle Bounds, Area; public string Id; public bool Main; }
    static Mon[] mons;
    static Mon[] Mons() {
        if (mons != null) return mons;
#if TEST
        return mons = Array.ConvertAll(Environment.GetEnvironmentVariable("MONS").Split(';'), t => { var p = Array.ConvertAll(t.Split(','), int.Parse); var q = new Rectangle(p[0], p[1], p[2], p[3]); return new Mon { Bounds = q, Area = q, Id = t, Main = p[4] == 1 }; });
#else
        return mons = Array.ConvertAll(Screen.AllScreens, s => new Mon { Bounds = s.Bounds, Area = s.WorkingArea, Id = s.DeviceName, Main = s.Primary });
#endif
    }
    static Mon Near(Rectangle r) {
        Mon best = null; long most = -1, dist = long.MaxValue;
        foreach (Mon m in Mons()) {
            var i = Rectangle.Intersect(m.Bounds, r); long a = (long)i.Width * i.Height;
            long dx = m.Bounds.X + m.Bounds.Width / 2 - (r.X + r.Width / 2), dy = m.Bounds.Y + m.Bounds.Height / 2 - (r.Y + r.Height / 2), d = dx * dx + dy * dy;
            if (a > most || (a == most && a == 0 && d < dist)) { best = m; most = a; dist = d; }
        }
        return best;
    }
    static Mon MainMon() { return Array.Find(Mons(), m => m.Main) ?? Mons()[0]; }
    // ---- the standard layouts
    static bool Projector(Win w) { return w.Exe == "obs64" && !w.Title.StartsWith("OBS "); }
    static bool Real(Win w) { return w.Title != "Discord Updater" && !Projector(w) && (w.State != 'n' || (w.R.Width >= 400 && w.R.Height >= 300)); }
    // The app's window: a full-screen one first, then the front one.
    static Win Pick(List<Win> have, App a) {
        var mine = have.FindAll(w => a.Is(w.Exe) && !w.Top && Real(w));
        return mine.Find(w => w.Full) ?? mine.Find(w => w.State != 'm') ?? (mine.Count > 0 ? mine[0] : null);
    }
    static bool Managed(Win w) { return Array.Exists(Apps, a => a.Is(w.Exe)); }

    // ---- Sliver
    static string SliverExe { get { return Path.GetFullPath(Path.Combine(Dir, "..", "Sliver.exe")); } }
    static List<System.Diagnostics.Process> Slivers() {
        var l = new List<System.Diagnostics.Process>();
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("Sliver")) l.Add(p);
        return l;
    }
    // A new version waits as Sliver.new.exe. Swap it in, and keep the old one in _archive.
    static void Update() {
        string next = Path.Combine(Path.GetDirectoryName(SliverExe), "Sliver.new.exe");
        if (!File.Exists(next)) return;
        foreach (var p in Slivers()) { p.Kill(); p.WaitForExit(4000); }
        if (File.Exists(SliverExe)) {
            string dir = Path.Combine(Path.GetDirectoryName(SliverExe), "_archive"); Directory.CreateDirectory(dir);
            string old = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd HHmmss") + " Sliver.exe");
            for (int i = 0; ; i++) try { File.Move(SliverExe, old); break; } catch (IOException) { if (i == 10) throw; Thread.Sleep(200); }
        }
        File.Move(next, SliverExe);
    }
    static void TellSliver(string name) {
        File.WriteAllText(Path.Combine(Dir, "current.txt"), name);
        if (Slivers().Count == 0) {
            if (!File.Exists(SliverExe)) throw new FileNotFoundException("Sliver.exe isn't in its folder", SliverExe);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SliverExe) { WorkingDirectory = Path.GetDirectoryName(SliverExe), UseShellExecute = false });
            Thread.Sleep(2000);
        }
        AllowSetForegroundWindow(-1);
        PostMessage(new IntPtr(0xffff), RegisterWindowMessage("Sliver.UseLayout"), IntPtr.Zero, IntPtr.Zero);
    }

    static string Standard(int n) {
        Plan p = Plans[n]; Mon main = MainMon(); bool game = GameInFront();
        Update();
        var need = new List<App>(); foreach (string a in p.Open) need.Add(Find(a));
        bool told = TellObsFirst(p.Obs);                         // OBS closes its transition over the stream first, so viewers don't see the windows move
        var have = Scan(); var opening = new List<string>(); var failed = new List<string>();
        if (!game) foreach (App a in need) if (Pick(have, a) == null) { if (a.Short == "OBS" && System.Diagnostics.Process.GetProcessesByName("obs64").Length > 0) continue; if (Open(a)) opening.Add(a.Short); else failed.Add(a.Short); }
        TellSliver(Names[n]);                                    // what's open moves right away, the rest as soon as it's there
        foreach (Win w in have) {                                 // the rest of the tidying comes further down, once Sliver is done
            if (!p.ClearMain || w.Full || w.Game || w.Launcher || w.Top || w.State == 'm' || Projector(w) || Managed(w)) continue;
            if (Near(w.R).Id == main.Id) ShowWindowAsync(w.H, 6);
        }
        if (opening.Count > 0) {
            Background(new Toast(Labels[n], "Opening " + string.Join(", ", opening.ToArray()), Colors[n], 2500));
            var until = DateTime.Now.AddSeconds(30);
            while (DateTime.Now < until && need.Exists(a => opening.Contains(a.Short) && Pick(have, a) == null)) {
                if (Stop.WaitOne(400)) return null;
                have = Scan();
            }
            if (Stop.WaitOne(1200)) return null;                  // let them finish drawing
            TellSliver(Names[n]);                                 // again, now that they're all here, so the right ones end up in front
        }
        if (Stop.WaitOne(700)) return null;
        have = Scan();
        var late = new List<string>();
        foreach (App a in need) if (!game && !failed.Contains(a.Short) && Pick(have, a) == null) late.Add(a.Short);
        foreach (Win w in have) {
            if (w.Full || w.Game || w.Launcher || w.Top || w.State == 'm' || Projector(w)) continue;
            bool onMain = Near(w.R).Id == main.Id;
            if (Managed(w) && !(onMain && p.ClearMain)) continue;
            if (onMain ? p.ClearMain : true) ShowWindowAsync(w.H, 6);
        }
        if (p.Split && !game) {                                  // two or more windows on the main monitor: the front one gets 2/3, the next gets 1/3
            var two = have.FindAll(w => !w.Full && !w.Game && !w.Top && w.State != 'm' && !Managed(w) && Near(w.R).Id == main.Id && Real(w)
                && (GetWindowLong(w.H, -16) & 0x40000) != 0 && !IsHungAppWindow(w.H));
            if (two.Count > 1) {
                Rectangle a = main.Area; int big = a.Width * 2 / 3;
                Fill(two[1].H, new Rectangle(a.X + big, a.Y, a.Width - big, a.Height)); Raise(two[1].H);
                Fill(two[0].H, new Rectangle(a.X, a.Y, big, a.Height)); Raise(two[0].H);
            }
        }
        if (!told) TellObs(p.Obs);
        Thread.Sleep(250);                                       // let the minimizing finish, or it takes the focus back
        if (!game) {
            Win play = p.Game ? have.Find(w => w.Game && w.State != 'm') ?? have.Find(w => w.Game) : null;
            Win front = play ?? (p.Front == null ? null : Pick(have, Find(p.Front)));
            if (front != null) { if (IsIconic(front.H)) ShowWindow(front.H, 9); Raise(front.H); Activate(front.H); }
        }
        if (failed.Count + late.Count > 0) { failed.AddRange(late); return "Couldn't open " + string.Join(", ", failed.ToArray()); }
        return "Ready";
    }
    // ---- OBS. The Layout Scenes script inside OBS reads layout.txt and writes obs-state.txt.
    static readonly string ObsDir = Environment.GetEnvironmentVariable("OBSDIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio\\basic\\stream-tools");
    // Waits until the transition covers the picture. The script answers with how many milliseconds that takes, 0 if the scene stays.
    static bool TellObsFirst(string name) {
        if (System.Diagnostics.Process.GetProcessesByName("obs64").Length == 0) return false;
        string note = name + " " + (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds + " " + Environment.TickCount;
        try { File.WriteAllText(Path.Combine(ObsDir, "layout.txt"), note); } catch (Exception e) { Log(e); return false; }
        for (int i = 0; i < 16; i++) {
            Thread.Sleep(25);
            try {
                string[] a = File.ReadAllText(Path.Combine(ObsDir, "layout-answer.txt")).Split('|'); int ms;
                if (a.Length == 2 && a[0] == note && int.TryParse(a[1], out ms)) { Thread.Sleep(Math.Max(0, Math.Min(ms, 1000))); return true; }
            } catch (IOException) { }
        }
        return true;
    }
    static void TellObs(string name) {
        try { File.WriteAllText(Path.Combine(ObsDir, "layout.txt"), name + " " + (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds); } catch (Exception e) { Log(e); }
    }
    static void Fill(IntPtr h, Rectangle a) {
        ShowWindow(h, 9); if (IsZoomed(h)) ShowWindow(h, 9);
        for (int i = 0; i < 2; i++) SetWindowPos(h, IntPtr.Zero, a.X, a.Y, a.Width, a.Height, 0x0014);
        RECT v; if (DwmGetWindowAttribute(h, 9, out v, 16) != 0) return;      // Windows adds a thin see-through edge; push it past the line so there's no gap
        Rectangle o = RectOf(h); if (v.R <= v.L || v.L - o.Left > 20 || o.Bottom - v.B > 20) return;
        SetWindowPos(h, IntPtr.Zero, a.X - (v.L - o.Left), a.Y - (v.T - o.Top), a.Width + (v.L - o.Left) + (o.Right - v.R), a.Height + (v.T - o.Top) + (o.Bottom - v.B), 0x0014);
    }
    static void Raise(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0013); SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0013); }
    static void Activate(IntPtr h) {
        var i = new INPUT[1]; SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));            // an empty mouse nudge, so Windows lets us change focus
        SetForegroundWindow(h);
    }
    static void Background(Form f) { var t = new Thread(() => Application.Run(f)) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }

    static void ShowApp(App a) {
        var have = Scan(); Win w = Pick(have, a);
        Win play = have.Find(x => x.Game && x.State != 'm');
        if (w != null && w.Front && play != null) {              // pressed again during a game: put the first tab back and return to the game
            AllowSetForegroundWindow(-1); PostMessage(new IntPtr(0xffff), RegisterWindowMessage("Sliver.Home"), IntPtr.Zero, IntPtr.Zero);
            Thread.Sleep(300); Raise(play.H); Activate(play.H); return;
        }
        string before = ExeOf(GetForegroundWindow()), how = "Sliver";
        if (w == null) {
            Note(a, "wasn't open, opening it");
            if (!Open(a)) { Note(a, "couldn't open it"); Application.Run(new Toast("Couldn't open " + a.Short, "It isn't in the Start menu under that name", Colors[0], 3500)); return; }
            for (int i = 0; i < 50 && w == null; i++) { Thread.Sleep(400); w = Pick(Scan(), a); }
            if (w == null) { Note(a, "opened, but no window came up"); return; }
            Thread.Sleep(800);
        }
        if (w.State == 'm') ShowWindow(w.H, 9);
        // Sliver holds these windows, so it brings them up. If it isn't there or it didn't work, do it from here.
        if (Slivers().Count > 0) {
            AllowSetForegroundWindow(-1); PostMessage(new IntPtr(0xffff), RegisterWindowMessage("Sliver.ShowApp"), new IntPtr(Array.IndexOf(Apps, a)), IntPtr.Zero);
            Thread.Sleep(350);
        }
        if (!a.Is(ExeOf(GetForegroundWindow()) ?? "")) { how = "direct"; Raise(w.H); Activate(w.H); Thread.Sleep(200); }
        Note(a, how + ", in front before: " + before + ", now: " + ExeOf(GetForegroundWindow()) + ", at " + RectOf(w.H));
    }
    // One line per press, so it's easy to see what a key did
    static void Note(App a, string s) {
        try {
            string f = Path.Combine(Dir, "Show.log"); if (File.Exists(f) && new FileInfo(f).Length > 50000) File.Delete(f);
            File.AppendAllText(f, DateTime.Now.ToString("s") + " " + a.Short + ": " + s + Environment.NewLine);
        } catch (Exception) { }
    }

    // Opens an app the way the Start menu does, so it works for Store apps too
    static bool Open(App a) {
#if TEST
        try { System.Diagnostics.Process.Start(Path.Combine(Environment.GetEnvironmentVariable("FAKES"), a.Exes[0].TrimEnd('*') + ".exe")); return true; } catch (Exception) { return false; }
#else
        const System.Reflection.BindingFlags Get = System.Reflection.BindingFlags.GetProperty, Call = System.Reflection.BindingFlags.InvokeMethod;
        try {
            Type t = Type.GetTypeFromProgID("Shell.Application"); object sh = Activator.CreateInstance(t);
            object dir = t.InvokeMember("NameSpace", Call, null, sh, new object[] { "shell:AppsFolder" });
            object items = dir.GetType().InvokeMember("Items", Call, null, dir, null);
            string exact = null, close = null;
            foreach (object it in (System.Collections.IEnumerable)items) {
                string name = (string)it.GetType().InvokeMember("Name", Get, null, it, null), id = (string)it.GetType().InvokeMember("Path", Get, null, it, null);
                if (name.Equals(a.Name, StringComparison.OrdinalIgnoreCase)) exact = id;
                else if (close == null && name.StartsWith(a.Name + " (", StringComparison.OrdinalIgnoreCase)) close = id;   // "T3 Code (Beta)"
            }
            string go = exact ?? close; if (go == null) return false;
            System.Diagnostics.Process.Start("explorer.exe", "\"shell:AppsFolder\\" + go + "\"");
            return true;
        } catch (Exception e) { Log(e); return false; }
#endif
    }
    static void Log(Exception e) { try { File.AppendAllText(Path.Combine(Dir, "Layouts.log"), DateTime.Now + " " + e + Environment.NewLine); } catch (Exception) { } }

    // ---- Windows calls
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct PLACE { public int Len, Flags, Show, MinX, MinY, MaxX, MaxY; public RECT Normal; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public IntPtr Type; public int X, Y, Data, Flags, Time; public IntPtr Extra; }
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref PLACE p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int c);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT v, int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
}

class Toast : Form {
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000088; return c; } }
    string a, b; Color c;
    public Toast(string head, string text, Color color, int ms) {
        a = head; b = text; c = color; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(30, 30, 46); DoubleBuffered = true; Opacity = .96;
        int w = 440; using (var g = CreateGraphics()) using (var f = new Font("Segoe UI", 10.5f)) w = Math.Max(300, Math.Min(700, (int)g.MeasureString(b, f).Width + 64));
        Size = new Size(w, 82);
        Rectangle s = Screen.PrimaryScreen.WorkingArea; Location = new Point(s.X + (s.Width - Width) / 2, s.Bottom - 150);
        var t = new System.Windows.Forms.Timer { Interval = ms }; t.Tick += (o, e) => Close(); t.Start();
    }
    protected override void OnPaint(PaintEventArgs e) {
        using (var k = new SolidBrush(c)) e.Graphics.FillRectangle(k, 0, 0, 6, Height);
        using (var f = new Font("Segoe UI Semibold", 14f)) TextRenderer.DrawText(e.Graphics, a, f, new Point(22, 12), Color.FromArgb(205, 214, 244));
        using (var f = new Font("Segoe UI", 10.5f)) TextRenderer.DrawText(e.Graphics, b, f, new Rectangle(22, 44, Width - 34, 26), Color.FromArgb(166, 173, 200), TextFormatFlags.EndEllipsis);
    }
}
