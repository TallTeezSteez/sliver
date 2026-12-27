// Sliver - keeps app windows in zones. A zone is a monitor, or part of one, with a stack of apps in it.
// The windows of a zone sit on top of each other beside a thin strip that has a tab for each app.
// A layout is a full set of zones (Layouts\\Coding.ini and so on). Layouts\\current.txt says which one is on. No layout: Sliver.ini.
// 1.3 was recovered from Sliver.exe on 2026-12-26 after its source went missing. 2.0 added zones, layouts, and putting moved windows back.
// 2.8: an app that had a monitor to itself (Brave in Day) is no longer mistaken for a full-screen video, so it moves with the next layout.
// 2.7: the Stream Deck app keys come through here, and the app they bring up gets a short colored outline.
// 2.6: Alt+1, 2, 3... follow the tabs you can see, counting up from the bottom of each strip. Any other shortcut stays as set.
// 2.5: wood panels wait behind an open game, so nobody sees the desktop when it closes.
// 2.4: the cue card, and the windows come back the moment a game closes.
// 2.3: County Line's own launcher isn't the game. The app you were typing in can't jump back in front right after a layout switch.
// 2.2: launchers and crash windows don't count as games, and the log says which window made the layout switch.
// 2.1: a layout can hand over to another one while a game is open on the main monitor, and take over again when it closes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyVersion("2.8.0.0")]

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		bool createdNew;
		using (new Mutex(true, "Sliver.SingleInstance", out createdNew))
		{
			if (!createdNew)
			{
				Native.AllowSetForegroundWindow(-1);
				Native.PostMessage(new IntPtr(65535), Native.OpenSettingsMessage, IntPtr.Zero, IntPtr.Zero);
			}
			else
			{
				try
				{
					if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4)))
					{
						Native.SetProcessDPIAware();
					}
				}
				catch (EntryPointNotFoundException)
				{
					Native.SetProcessDPIAware();
				}
				Application.EnableVisualStyles();
				Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
				Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
				{
					Settings.Log(e.Exception.ToString());
				};
				try
				{
					Application.Run(new Manager());
				}
				catch (Exception ex2)
				{
					Settings.Log(ex2.ToString());
					MessageBox.Show("Sliver hit a problem and closed.\n\n" + ex2.Message + "\n\nDetails are in Sliver.log next to Sliver.exe.", "Sliver");
				}
			}
		}
	}
}

internal class Mon
{
	public string DeviceName;

	public Rectangle Bounds;

	public Rectangle WorkingArea;

	public bool Primary;

	public static bool UseTaskbar;

	public static Mon[] All()
	{
#if TEST
		return Environment.GetEnvironmentVariable("MONS").Split(';').Select(delegate(string t, int i)
		{
			int[] p = t.Split(',').Select(int.Parse).ToArray();
			Rectangle q = new Rectangle(p[0], p[1], p[2], p[3]);
			return new Mon { DeviceName = "DISPLAY" + (i + 1), Bounds = q, WorkingArea = q, Primary = p[4] == 1 };
		}).ToArray();
#else
		return Screen.AllScreens.Select((Screen s) => new Mon
		{
			DeviceName = s.DeviceName,
			Bounds = s.Bounds,
			WorkingArea = Native.FreeArea(s.Bounds, UseTaskbar),
			Primary = s.Primary
		}).ToArray();
#endif
	}

	// left, main, top, right or bottom. Used in the settings files, so a layout keeps working if Windows renumbers the monitors.
	public string Role { get { return Settings.Describe(this).Split(' ')[0].ToLowerInvariant(); } }

	public static Mon Of(Rectangle r)
	{
		return All().OrderByDescending(delegate(Mon m)
		{
			Rectangle rectangle = Rectangle.Intersect(m.Bounds, r);
			return (long)rectangle.Width * (long)rectangle.Height;
		}).ThenBy((Mon m) => (!m.Primary) ? 1 : 0).First();
	}
}

internal class AppDef
{
	public string Name;

	public string[] Matches;

	public string Hotkey = string.Empty;

	public string Key = string.Empty;   // the one it has right now

	// Alt and a number means "number me with the rest". Which number is worked out from what's on screen.
	public static bool InOrder(string k) { return k != null && k.Length == 5 && k.StartsWith("Alt+") && k[4] >= '1' && k[4] <= '9'; }

	public Color Color;

	public bool On = true;

	public Space Space;

	public IntPtr Hwnd;

	public List<IntPtr> Windows = new List<IntPtr>();

	public Stack Stack
	{
		get
		{
			return Space.Stack;
		}
	}

	public bool IsOpen
	{
		get
		{
			return On && Hwnd != IntPtr.Zero && !Native.IsIconic(Hwnd);
		}
	}
}

internal class Settings
{
	public static readonly string Dir = Path.GetDirectoryName(Application.ExecutablePath);

	public static readonly string Base = Path.Combine(Dir, "Sliver.ini");

	public static readonly string LayoutDir = Path.Combine(Dir, "Layouts");

	public string WithGame = string.Empty;   // the layout to use while a game is open on the main monitor

	public string Layout = string.Empty;   // empty = plain Sliver.ini

	public string File_ { get { return FileOf(Layout); } }

	public static string FileOf(string layout) { return layout == string.Empty ? Base : Path.Combine(LayoutDir, layout + ".ini"); }

	// The short name, same as on the Stream Deck keys
	public static string Label(string n)
	{
		int i = Array.IndexOf(new[] { "Coding", "Testing", "Gaming", "Everyday" }, n);
		return i < 0 ? n : new[] { "Code", "Test", "Game", "Day" }[i];
	}

	// In the order of the Stream Deck keys, then anything else by name
	public static List<string> Layouts()
	{
		string[] order = { "Coding", "Testing", "Gaming", "Everyday" };
		if (!Directory.Exists(LayoutDir)) return new List<string>();
		return Directory.GetFiles(LayoutDir, "*.ini").Select(Path.GetFileNameWithoutExtension)
			.OrderBy(n => Array.IndexOf(order, n) < 0 ? 99 : Array.IndexOf(order, n)).ThenBy(n => n).ToList();
	}

	public static string Current()
	{
		try
		{
			string n = File.ReadAllText(Path.Combine(LayoutDir, "current.txt")).Trim();
			return n != string.Empty && File.Exists(FileOf(n)) ? n : string.Empty;
		}
		catch (Exception) { return string.Empty; }
	}

	public List<Stack> Stacks = new List<Stack>();

	public bool FirstRun;

	public int TabWidth = 14;

	public bool UseTaskbar;

	private const string Default = "[monitor]\nscreen = auto\nside = left\nnext app = Alt+Q\nnext workspace = Alt+A\n[workspace]\nname = AI\napp: T3 Code = T3 Code | Alt+1 | #CBA6F7\napp: ChatGPT = ChatGPT, Codex | Alt+2 | #A6E3A1\napp: Claude = Claude | Alt+3 | #FAB387\n";

	public IEnumerable<AppDef> Apps
	{
		get
		{
			return Stacks.SelectMany((Stack s) => s.Apps);
		}
	}

	public static Settings Load(string layout)
	{
		Settings settings = new Settings();
		settings.Layout = layout;
		settings.FirstRun = !File.Exists(settings.File_);
		Settings settings2 = settings;
		string a = string.Empty;
		Stack stack = null;
		Space space = null;
		string[] array = (!settings2.FirstRun) ? File.ReadAllLines(settings2.File_) : "[monitor]\nscreen = auto\nside = left\nnext app = Alt+Q\nnext workspace = Alt+A\n[workspace]\nname = AI\napp: T3 Code = T3 Code | Alt+1 | #CBA6F7\napp: ChatGPT = ChatGPT, Codex | Alt+2 | #A6E3A1\napp: Claude = Claude | Alt+3 | #FAB387\n".Split('\n');
		foreach (string text in array)
		{
			string text2 = text.Trim();
			if (text2.Length == 0 || text2[0] == ';')
			{
				continue;
			}
			if (text2[0] == '[')
			{
				a = text2.Trim('[', ']').ToLowerInvariant();
				bool flag = a == "stack" || a == "apps";
				if (a == "monitor" || flag || (a == "workspace" && stack == null))
				{
					settings2.Stacks.Add(stack = new Stack());
				}
				if (a == "workspace" || flag)
				{
					stack.Spaces.Add(space = new Space
					{
						Stack = stack
					});
				}
				continue;
			}
			int num = text2.IndexOf('=');
			if (num < 1)
			{
				continue;
			}
			string text3 = text2.Substring(0, num).Trim();
			string text4 = text2.Substring(num + 1).Trim();
			string text5 = text3.ToLowerInvariant();
			int result;
			if (a == "apps" || (text5.StartsWith("app:") && space != null))
			{
				string[] array2 = text4.Split('|');
				AppDef appDef = new AppDef();
				appDef.Name = ((!(a == "apps")) ? text3.Substring(4).Trim() : text3);
				appDef.Color = Color.Silver;
				appDef.Space = space;
				AppDef appDef2 = appDef;
				appDef2.Matches = (from m in array2[0].Split(',')
					select m.Trim().ToLowerInvariant() into m
					where m.Length > 0
					select m).ToArray();
				if (array2.Length > 1)
				{
					appDef2.Hotkey = array2[1].Trim();
				}
				if (array2.Length > 2)
				{
					try
					{
						appDef2.Color = ColorTranslator.FromHtml(array2[2].Trim());
					}
					catch (Exception)
					{
					}
				}
				if (array2.Length > 3)
				{
					appDef2.On = (array2[3].Trim().ToLowerInvariant() != "off");
				}
				if (appDef2.Matches.Length > 0)
				{
					space.Apps.Add(appDef2);
				}
			}
			else if (text5 == "name" && a == "workspace")
			{
				space.Name = text4;
			}
			else if ((text5 == "next app" || text5 == "next") && stack != null)
			{
				stack.Next = text4;
			}
			else if (text5 == "next workspace" && stack != null)
			{
				stack.NextSpace = text4;
			}
			else if ((text5 == "screen" || text5 == "monitor") && stack != null)
			{
				stack.Monitor = text4;
			}
			else if (text5 == "zone" && stack != null)
			{
				int[] p = text4.Split(' ').Where(x => x != string.Empty).Select(delegate(string x) { int v; return int.TryParse(x, out v) ? v : -1; }).ToArray();
				if (p.Length == 4 && p.All(x => x >= 0) && p[2] >= 10 && p[3] >= 10 && p[0] + p[2] <= 100 && p[1] + p[3] <= 100)
				{
					stack.Share = new Rectangle(p[0], p[1], p[2], p[3]);
				}
			}
			else if (text5 == "side" && stack != null)
			{
				stack.Right = (text4.ToLowerInvariant() == "right");
			}
			else if (text5 == "when a game opens")
			{
				settings2.WithGame = text4;
			}
			else if (text5 == "use taskbar space")
			{
				settings2.UseTaskbar = (text4.ToLowerInvariant() == "yes");
			}
			else if (text5 == "tab" && int.TryParse(text4, out result))
			{
				settings2.TabWidth = Math.Max(10, Math.Min(100, result));
			}
		}
		if (settings2.Stacks.Count == 0)
		{
			settings2.Stacks.Add(new Stack());
		}
		foreach (Stack stack2 in settings2.Stacks)
		{
			stack2.All = settings2;
			if (stack2.Spaces.Count == 0)
			{
				stack2.Spaces.Add(new Space
				{
					Stack = stack2
				});
			}
			if (stack2.NextSpace == null)
			{
				stack2.NextSpace = settings2.FreeKey("Alt+A", "Alt+S", "Alt+D");
			}
		}
		if (layout != string.Empty && File.Exists(Base))   // the strip width and taskbar choice are the same in every layout
		{
			Settings b = Load(string.Empty);
			settings2.TabWidth = b.TabWidth;
			settings2.UseTaskbar = b.UseTaskbar;
		}
		if (settings2.FirstRun)
		{
			settings2.Save();
		}
		return settings2;
	}

	public List<string> Keys()
	{
		return Apps.Select((AppDef a) => a.Hotkey).Concat(Stacks.Select((Stack x) => x.Next)).Concat(Stacks.Select((Stack x) => x.NextSpace ?? string.Empty))
			.ToList();
	}

	public string FreeKey(params string[] wanted)
	{
		List<string> used = Keys();
		return wanted.FirstOrDefault((string k) => !used.Contains(k)) ?? string.Empty;
	}

	public string ToText()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("; Sliver settings. Easiest to change from the Settings window: click the tray icon.");
		stringBuilder.AppendLine("; Each [monitor] is followed by its [workspace] groups. zone = left top width height, in percent of the monitor. Each app is:");
		stringBuilder.AppendLine("; app: Name = program name(s) | hotkey | tab color | off (only if it's switched off)");
		if (WithGame != string.Empty)
		{
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[layout]");
			stringBuilder.AppendLine("when a game opens = " + WithGame);
		}
		foreach (Stack stack in Stacks)
		{
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[monitor]");
			stringBuilder.AppendLine("screen = " + stack.Monitor);
			if (stack.Share != Stack.Whole) stringBuilder.AppendLine("zone = " + stack.Share.X + " " + stack.Share.Y + " " + stack.Share.Width + " " + stack.Share.Height);
			stringBuilder.AppendLine("side = " + ((!stack.Right) ? "left" : "right"));
			stringBuilder.AppendLine("next app = " + stack.Next);
			stringBuilder.AppendLine("next workspace = " + stack.NextSpace);
			foreach (Space space in stack.Spaces)
			{
				stringBuilder.AppendLine("[workspace]");
				stringBuilder.AppendLine("name = " + ((!(space.Name.Trim() == string.Empty)) ? space.Name.Trim() : "Workspace"));
				foreach (AppDef app in space.Apps)
				{
					stringBuilder.AppendLine("app: " + CleanName(app.Name) + " = " + string.Join(", ", app.Matches) + " | " + app.Hotkey + " | " + string.Format("#{0:X2}{1:X2}{2:X2}", app.Color.R, app.Color.G, app.Color.B) + ((!app.On) ? " | off" : string.Empty));
				}
			}
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("[options]");
		stringBuilder.AppendLine("tab = " + TabWidth);
		stringBuilder.AppendLine("use taskbar space = " + ((!UseTaskbar) ? "no" : "yes"));
		return stringBuilder.ToString();
	}

	public void Save()
	{
		File.WriteAllText(File_, ToText());
		if (Layout == string.Empty) return;
		// Keep names, hotkeys and colors the same in every layout, and the look in Sliver.ini
		foreach (string n in Layouts().Concat(new[] { string.Empty }))
		{
			if (n == Layout || !File.Exists(FileOf(n))) continue;
			Settings other = Load(n);
			string before = other.ToText();
			foreach (AppDef a in other.Apps)
			{
				AppDef mine = Apps.FirstOrDefault(x => x.Matches.SequenceEqual(a.Matches));
				if (mine == null) continue;
				a.Name = mine.Name; a.Hotkey = mine.Hotkey; a.Color = mine.Color;
			}
			other.TabWidth = TabWidth; other.UseTaskbar = UseTaskbar;
			if (other.ToText() != before) File.WriteAllText(other.File_, other.ToText());
		}
	}

	private static string CleanName(string n)
	{
		n = n.Replace('=', '-').Replace('|', '-').Trim()
			.TrimStart('[', ';', ' ');
		return (n.Length != 0) ? n : "App";
	}

	public static AppDef Owner(IEnumerable<AppDef> apps, string process)
	{
		return apps.FirstOrDefault((AppDef a) => a.Matches.Contains(process)) ?? apps.FirstOrDefault((AppDef a) => a.Matches.Any((string m) => process.StartsWith(m, StringComparison.Ordinal) && !char.IsLetterOrDigit(process[m.Length])));
	}

	// Zones that name a monitor go there, and can share it. The rest take what's free.
	public void AssignScreens()
	{
		List<Mon> all = (from m in Mon.All()
			orderby (m.Bounds.Width < m.Bounds.Height) ? 1 : 0, m.Bounds.Left
			select m).ToList();
		List<Mon> free = all.ToList();
		foreach (Stack s in Stacks)
		{
			s.Mon = all.FirstOrDefault(x => x.DeviceName.Equals(s.Monitor, StringComparison.OrdinalIgnoreCase) || x.Role == s.Monitor.ToLowerInvariant());
			if (s.Mon != null) free.Remove(s.Mon);
		}
		foreach (Stack s in Stacks.Where(x => x.Mon == null).ToList())
		{
			if (free.Count == 0) break;
			s.Mon = free[0];
			free.RemoveAt(0);
		}
	}

	public static string Describe(Mon s)
	{
		Rectangle bounds = Mon.All().First((Mon x) => x.Primary).Bounds;
		Rectangle bounds2 = s.Bounds;
		string str = "Main";
		if (!s.Primary)
		{
			int num = bounds2.X + bounds2.Width / 2 - (bounds.X + bounds.Width / 2);
			int num2 = bounds2.Y + bounds2.Height / 2 - (bounds.Y + bounds.Height / 2);
			str = ((bounds2.Bottom <= bounds.Top || (bounds2.Top < bounds.Bottom && Math.Abs(num2) > Math.Abs(num) && num2 < 0)) ? "Top" : ((bounds2.Top >= bounds.Bottom) ? "Bottom" : ((num >= 0) ? "Right" : "Left")));
		}
		return str + " monitor";
	}

	public static void Log(string text)
	{
		try
		{
			File.AppendAllText(Path.Combine(Dir, "Sliver.log"), DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
		}
		catch (Exception)
		{
		}
	}
}

internal class Space
{
	public string Name = "Main";

	public List<AppDef> Apps = new List<AppDef>();

	public Stack Stack;

	public AppDef Front;

	public List<AppDef> Open()
	{
		return Apps.Where((AppDef a) => a.IsOpen).ToList();
	}
}

internal class Stack
{
	public static readonly Rectangle Whole = new Rectangle(0, 0, 100, 100);

	public string Monitor = "auto";

	public Rectangle Share = Whole;   // the part of the monitor this zone gets, in percent

	public Settings All;

	// This zone in pixels. If it's the only zone on its monitor with an app open, it gets the whole monitor.
	public Rectangle Area
	{
		get
		{
			if (Mon == null) return Rectangle.Empty;
			Rectangle w = Mon.WorkingArea;
			if (Share == Whole || !All.Stacks.Any(x => x != this && x.Mon != null && x.Mon.DeviceName == Mon.DeviceName && x.Apps.Any(a => a.IsOpen))) return w;
			return Rectangle.FromLTRB(w.X + w.Width * Share.Left / 100, w.Y + w.Height * Share.Top / 100, w.X + w.Width * Share.Right / 100, w.Y + w.Height * Share.Bottom / 100);
		}
	}

	// Where each window came to rest after it was placed. If one moves, it's put back.
	private readonly Dictionary<IntPtr, Rectangle> rest = new Dictionary<IntPtr, Rectangle>();

	private int nudges;

	public void Calm() { nudges = 0; }

	public bool Strayed
	{
		get
		{
			if (nudges >= 3 || Now == null) return false;   // an app that keeps fighting back wins until the next click
			if (!Open().Any(a => rest.ContainsKey(a.Hwnd) && rest[a.Hwnd] != Native.RectOf(a.Hwnd) && !Native.CoversMonitor(a.Hwnd))) return false;
			nudges++;
			return true;
		}
	}

	public string Next = string.Empty;

	public string NextSpace;

	public bool Right;

	public List<Space> Spaces = new List<Space>();

	public Mon Mon;

	public Space Now;

	public int TabWidth;

	public Strip Strip;

	private string lastState = string.Empty;

	private int retries;

	private readonly Timer settle = new Timer
	{
		Interval = 120
	};

	public IEnumerable<AppDef> Apps
	{
		get
		{
			return Spaces.SelectMany((Space w) => w.Apps);
		}
	}

	public bool Changed
	{
		get
		{
			return State() != lastState;
		}
	}

	public Stack()
	{
		settle.Tick += delegate
		{
			settle.Stop();
			if (Now != null && Now.Front != null && !Native.MouseDown() && InTheWay().Count != 0 && retries++ < 5)
			{
				Place();
				return;
			}
			rest.Clear();
			foreach (AppDef a in Open()) rest[a.Hwnd] = Native.RectOf(a.Hwnd);
		};
	}

	public List<AppDef> Open()
	{
		return Apps.Where((AppDef a) => a.IsOpen).ToList();
	}

	public List<Space> OpenSpaces()
	{
		return Spaces.Where((Space w) => w.Apps.Any((AppDef a) => a.IsOpen)).ToList();
	}

	private string State()
	{
		return string.Join(",", (from a in Open()
			select a.Hwnd + a.Key).ToArray()) + "/" + Spaces.IndexOf(Now) + "/" + Area;
	}

	public void Forget()
	{
		lastState = string.Empty;
	}

	public bool OnStage(IntPtr h)
	{
		if (Mon == null || Native.IsIconic(h))
		{
			return false;
		}
		Rectangle rectangle = Native.RectOf(h);
		Rectangle workingArea = Area;
		return workingArea.Contains(rectangle.X + rectangle.Width / 2, rectangle.Y + rectangle.Height / 2) && (double)rectangle.Width >= (double)workingArea.Width * 0.55 && (double)rectangle.Height >= (double)workingArea.Height * 0.55;
	}

	public void Arrange()
	{
		retries = 0;
		Place();
	}

	public void Hide()
	{
		settle.Stop();
		if (Strip != null)
		{
			Strip.Hide();
		}
	}

	public void Dispose()
	{
		settle.Dispose();
		if (Strip != null)
		{
			Strip.Dispose();
		}
	}

	// A layout starts with the first open app of the zone in front. Nothing is clicked into.
	public void Begin()
	{
		foreach (Space w in Spaces)
		{
			w.Front = w.Apps.FirstOrDefault(a => a.On && a.Hwnd != IntPtr.Zero);
		}
		Now = Spaces.FirstOrDefault(w => w.Front != null);
		if (Now == null) return;
		if (Native.IsIconic(Now.Front.Hwnd)) Native.ShowWindow(Now.Front.Hwnd, 4);
	}

	public void Raise()
	{
		if (Now == null || Now.Front == null || !Now.Front.IsOpen) return;
		if (Curtain.Covering && Mon != null && Mon.Primary)
		{
			Native.Focus(Now.Front.Hwnd);   // the other way would show it in front of the panels for a frame
			Arrange();
			return;
		}
		Native.SetWindowPos(Now.Front.Hwnd, new IntPtr(-1), 0, 0, 0, 0, 19u);
		Native.SetWindowPos(Now.Front.Hwnd, new IntPtr(-2), 0, 0, 0, 0, 19u);
		Arrange();
	}

	private List<IntPtr> InTheWay()
	{
		List<IntPtr> mine = (from a in Open()
			select a.Hwnd).ToList();
		List<IntPtr> above = new List<IntPtr>();
		bool reached = false;
		Native.EnumWindows(delegate(IntPtr h, IntPtr l)
		{
			if (h == Now.Front.Hwnd)
			{
				reached = true;
			}
			else if (!reached && mine.Contains(h))
			{
				above.Add(h);
			}
			return !reached;
		}, IntPtr.Zero);
		return above;
	}

	private void Place()
	{
		lastState = State();
		if (Mon == null || Now == null || Now.Front == null || !Now.Front.IsOpen)
		{
			Strip.Hide();
			return;
		}
		Rectangle workingArea = Area;
		Rectangle r = workingArea;
		bool flag = Now.Open().Count > 1 || OpenSpaces().Count > 1;
		if (flag)
		{
			r.Width -= TabWidth;
			if (!Right)
			{
				r.X += TabWidth;
			}
		}
		else if (workingArea == Mon.Bounds)
		{
			r.Height--;
		}
		IntPtr hwnd = Now.Front.Hwnd;
		Native.Place(hwnd, r, IntPtr.Zero);
		List<IntPtr> list = InTheWay();
		foreach (AppDef item in Open())
		{
			if (item != Now.Front)
			{
				Native.Place(item.Hwnd, r, (!list.Contains(item.Hwnd)) ? IntPtr.Zero : hwnd);
			}
		}
		if (flag)
		{
			Strip.Put(hwnd, new Rectangle((!Right) ? workingArea.Left : r.Right, workingArea.Top, TabWidth, workingArea.Height));
		}
		else
		{
			Strip.Hide();
		}
		settle.Stop();
		settle.Start();
	}
}

internal class Manager : ApplicationContext
{
	private static readonly string[] NotGames = new string[6]
	{
		"brave",
		"chrome",
		"msedge",
		"firefox",
		"vlc",
		"explorer"
	};

	private Settings cfg;

	private List<AppDef> apps = new List<AppDef>();

	private IntPtr seen;

	private bool holdKeys;

	private SettingsWindow window;

	public readonly List<string> Taken = new List<string>();

	private bool paused;

	private bool gameUp;

	private bool hotkeysOn;

	private readonly HashSet<string> warned = new HashSet<string>();

	private readonly HashSet<Stack> waiting = new HashSet<Stack>();

	private readonly NotifyIcon tray = new NotifyIcon();

	private readonly HotkeyWindow keys;

	private readonly Timer poll = new Timer
	{
		Interval = 400
	};

	private readonly Timer mouseUp = new Timer
	{
		Interval = 15
	};

	private int ticks;

	private IntPtr gameChecked;

	private readonly Native.WinEventProc onForeground;

	private readonly IntPtr hook;

	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	public static bool StartsWithWindows
	{
		get
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
			{
				return registryKey != null && registryKey.GetValue("Sliver") != null;
			}
		}
		set
		{
			using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
			{
				if (value)
				{
					registryKey.SetValue("Sliver", "\"" + Application.ExecutablePath + "\"");
				}
				else
				{
					registryKey.DeleteValue("Sliver", false);
				}
			}
		}
	}

	public Manager()
	{
		keys = new HotkeyWindow(OpenSettings, Pressed, Home, delegate { card.Toggle(); }, ShowApp);
		card = new CueCard(delegate { return Showing(); });
		tray.Icon = MakeIcon();
		tray.Text = "Sliver";
		tray.ContextMenuStrip = new ContextMenuStrip();
		tray.ContextMenuStrip.Opening += delegate
		{
			BuildMenu();
		};
		BuildMenu();
		tray.MouseClick += delegate(object o, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left)
			{
				OpenSettings();
			}
		};
		tray.Visible = true;
		LoadSettings();
		onForeground = delegate
		{
			ForegroundChanged();
		};
		hook = Native.SetWinEventHook(3u, 3u, IntPtr.Zero, onForeground, 0u, 0u, 2u);
		poll.Tick += delegate
		{
			Tick();
		};
		poll.Start();
		mouseUp.Tick += delegate
		{
			if (!Native.MouseDown())
			{
				mouseUp.Stop();
				Stack[] array = waiting.ToArray();
				waiting.Clear();
				Stack[] array2 = array;
				foreach (Stack stack in array2)
				{
					stack.Arrange();
				}
			}
		};
		SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
		Settings.Log("Started. Monitors: " + string.Join("; ", (from s in Mon.All()
			select s.DeviceName + " " + s.Bounds).ToArray()) + ". Stacks: " + string.Join("; ", cfg.Stacks.Select((Stack s) => ((s.Mon != null) ? s.Mon.DeviceName : "no monitor") + " " + string.Join(", ", (from a in s.Open()
			select a.Name).ToArray())).ToArray()));
		if (cfg.FirstRun)
		{
			OpenSettings();
		}
	}

	private void OnDisplayChanged(object o, EventArgs e)
	{
		cfg.AssignScreens();
		foreach (Stack stack in cfg.Stacks)
		{
			stack.Forget();
		}
	}

	private void LoadSettings()
	{
		SetHotkeys(false);
		mouseUp.Stop();
		waiting.Clear();
		if (cfg != null)
		{
			foreach (Stack stack in cfg.Stacks)
			{
				stack.Dispose();
			}
		}
		cfg = Settings.Load(Showing());
		Mon.UseTaskbar = cfg.UseTaskbar;
		cfg.AssignScreens();
		apps = cfg.Apps.Where((AppDef a) => a.On).ToList();
		foreach (Stack stack2 in cfg.Stacks)
		{
			stack2.TabWidth = cfg.TabWidth;
			stack2.Strip = new Strip(stack2, Activate, Show);
		}
		Taken.Clear();
		warned.Clear();
		gameChecked = IntPtr.Zero;
		ticks = 0;
		Tick();
		if (!paused && !gameUp)
		{
			Scan();
			foreach (Stack stack3 in cfg.Stacks)
			{
				if (stack3.Changed)
				{
					stack3.Arrange();
				}
			}
		}
	}

	private CueCard card;

	private readonly Glow glow = new Glow();

	private readonly Curtain curtain = new Curtain();

	private string borrowed;   // the layout that's on because a game is open

	private int sure;

	private HashSet<IntPtr> known = new HashSet<IntPtr>();   // games that were already open when a layout key was pressed

	private string Showing() { return borrowed ?? Settings.Current(); }

	// The layout keys write current.txt, then send a message that ends up here.
	// A game that's already open doesn't change what you just asked for. The next one that opens does.
	private void Pressed()
	{
		borrowed = null;
		sure = 0;
		curtain.Away();
		known = new HashSet<IntPtr>(Games());
		UseLayout();
	}

	private List<IntPtr> Games()
	{
		var list = new List<IntPtr>();
		Native.EnumWindows(delegate(IntPtr h, IntPtr l)
		{
			if (Native.IsGame(h)) list.Add(h);
			return true;
		}, IntPtr.Zero);
		return list;
	}

	// Prompt, launch, test, close, prompt: the windows make room for the game and come back by themselves.
	private void WatchGame()
	{
		if (paused || (borrowed == null && cfg.WithGame == string.Empty)) return;
		List<IntPtr> games = Games();
		known.IntersectWith(games);
		bool open = games.Any(h => !known.Contains(h));
		if (open == (borrowed != null)) { sure = 0; return; }
		if (open && ++sure < 3) return;   // a second or so, so a splash screen doesn't set it off. Closing counts right away
		sure = 0;
		if (open)
		{
			if (!File.Exists(Settings.FileOf(cfg.WithGame))) return;
			borrowed = cfg.WithGame;
			Settings.Log("Game opened, " + borrowed + " layout: " + string.Join("; ", games.Where(h => !known.Contains(h)).Select(h => Native.PathOf(h) + " " + Native.RectOf(h)).ToArray()));
			curtain.Behind();
			UseLayout();
			return;
		}
		borrowed = null;
		Settings.Log("Game closed, back to the " + Settings.Current() + " layout");
		curtain.Cover();   // the windows get set up behind it
		UseLayout();
		Stack first = cfg.Stacks.FirstOrDefault(x => x.Now != null && x.Now.Front != null);
		if (first != null) Native.Focus(first.Now.Front.Hwnd);   // ready to type the next prompt
		curtain.Open();
	}

	// Done with an app you peeked at during a game: its zone goes back to the first tab.
	private void Home()
	{
		Scan();
		AppDef a = apps.FirstOrDefault(x => x.Hwnd != IntPtr.Zero && x.Hwnd == Native.GetForegroundWindow());
		if (a == null) return;
		a.Stack.Begin();
		a.Stack.Arrange();
		a.Stack.Raise();
	}

	private void UseLayout()
	{
		if (paused) TogglePause();
		LoadSettings();
		Scan();
		foreach (Stack s in cfg.Stacks) s.Begin();
		foreach (Stack s in cfg.Stacks) s.Arrange();   // also with a game in front: nothing here takes the focus
		foreach (Stack s in cfg.Stacks) s.Raise();
		// If the app you were in is now behind another tab, move the focus to that tab, or it would jump back up.
		IntPtr fg = Native.GetForegroundWindow();
		AppDef mine = apps.FirstOrDefault(a => a.Hwnd != IntPtr.Zero && a.Hwnd == fg);
		if (mine != null && mine.Stack.Now != null && mine.Stack.Now.Front != null && mine.Stack.Now.Front != mine) Native.Focus(mine.Stack.Now.Front.Hwnd);
		seen = Native.GetForegroundWindow();
		quiet = DateTime.UtcNow.AddMilliseconds(1800);
		if (window != null && window.Visible) window.LayoutChanged();
	}

	// Right after a layout switch, windows opening, closing and minimizing push the focus around. None of that is you picking a tab.
	private DateTime quiet = DateTime.MinValue;

	private bool Quiet()
	{
		if (quiet == DateTime.MinValue) return false;
		if (DateTime.UtcNow < quiet) return true;
		quiet = DateTime.MinValue;
		IntPtr fg = Native.GetForegroundWindow();
		AppDef a = apps.FirstOrDefault(x => x.Hwnd != IntPtr.Zero && x.Hwnd == fg);
		if (a != null && a.Stack.Now != null && a.Stack.Now.Front != null && a.Stack.Now.Front != a)
		{
			a.Stack.Raise();
			Native.Focus(a.Stack.Now.Front.Hwnd);
			seen = Native.GetForegroundWindow();
		}
		return false;
	}

	private void Tick()
	{
		if (cfg != null) WatchGame();
		UpdateGameState();
		if (!paused && !gameUp && !mouseUp.Enabled)
		{
			bool still = Quiet();
			IntPtr fg = Native.GetForegroundWindow();
			if (!still && (fg != seen || apps.Any((AppDef a) => (a.Stack.Now != a.Space || a.Space.Front != a) && a.Hwnd != IntPtr.Zero && a.Hwnd == fg)))
			{
				ForegroundChanged();
			}
			else if (ticks++ % 4 == 0)
			{
				cfg.AssignScreens();
				Scan();
				foreach (Stack stack in cfg.Stacks)
				{
					if (stack.Changed || (!Native.MouseDown() && stack.Strayed))
					{
						ArrangeSoon(stack);
					}
				}
			}
		}
	}

	private void ForegroundChanged()
	{
		if (borrowed != null) WatchGame();   // the focus moves the moment a game closes, so there's no need to wait for the next look
		UpdateGameState();
		if (paused || gameUp)
		{
			return;
		}
		Scan();
		IntPtr fg = Native.GetForegroundWindow();
		seen = fg;
		foreach (Stack s in cfg.Stacks) s.Calm();
		AppDef appDef = apps.FirstOrDefault((AppDef a) => a.Hwnd != IntPtr.Zero && a.Hwnd == fg);
		if (appDef == null)
		{
			appDef = apps.FirstOrDefault((AppDef a) => a.Windows.Contains(fg) && a.Stack.OnStage(fg));
			if (appDef != null)
			{
				appDef.Hwnd = fg;
			}
		}
		if (appDef != null && Quiet() && appDef.Stack.Now != null && appDef.Stack.Now.Front != null && appDef.Stack.Now.Front != appDef)
		{
			appDef.Stack.Raise();
			return;
		}
		if (appDef != null)
		{
			appDef.Space.Front = appDef;
			appDef.Stack.Now = appDef.Space;
		}
		foreach (Stack stack in cfg.Stacks)
		{
			if ((appDef != null && stack == appDef.Stack) || stack.Changed)
			{
				ArrangeSoon(stack);
			}
		}
	}

	private void ArrangeSoon(Stack s)
	{
		if (!Native.MouseDown())
		{
			s.Arrange();
			return;
		}
		waiting.Add(s);
		mouseUp.Start();
	}

	private void Flip(Stack s)
	{
		Scan();
		List<AppDef> list = (s.Now != null) ? s.Now.Open() : new List<AppDef>();
		if (list.Count == 0)
		{
			Tip("None of that monitor's apps are open.");
		}
		else
		{
			Activate(list[(list.IndexOf(s.Now.Front) + 1) % list.Count]);
		}
	}

	private void FlipSpace(Stack s)
	{
		Scan();
		List<Space> list = s.OpenSpaces();
		if (list.Count == 0 || (list.Count == 1 && list[0] == s.Now))
		{
			Tip("No other workspace on that monitor has an app open.");
		}
		else
		{
			Show(list[(list.IndexOf(s.Now) + 1) % list.Count]);
		}
	}

	private void Show(Space w)
	{
		if (w.Front == null || !w.Front.IsOpen)
		{
			Scan();
		}
		if (w.Front == null)
		{
			Tip("Nothing in " + w.Name + " is open.");
		}
		else
		{
			Activate(w.Front);
		}
	}

	// Same order as Apps in Layouts.cs
	private static readonly string[] Keys_ = { "t3 code", "chatgpt", "claude", "brave", "discord", "obs64" };

	// A Stream Deck app key. It always shows something: if the app is already in front, the outline says so.
	private void ShowApp(int n)
	{
		if (n < 0 || n >= Keys_.Length) return;
		Scan();
		AppDef a = Settings.Owner(apps, Keys_[n]);
		if (a == null || a.Hwnd == IntPtr.Zero) return;   // the key itself opens apps that are closed
		quiet = DateTime.MinValue;                         // this is you picking a tab, also right after a layout key
		Activate(a);
		if (Native.GetForegroundWindow() != a.Hwnd) Native.Focus(a.Hwnd);
		a.Stack.Raise();
		glow.Around(Native.RectOf(a.Hwnd), a.Color);
	}

	private void Activate(AppDef app)
	{
		if (app.Hwnd == IntPtr.Zero || !Native.IsWindow(app.Hwnd))
		{
			Scan();
		}
		if (app.Hwnd == IntPtr.Zero)
		{
			Tip(app.Name + " isn't open.");
			return;
		}
		if (Native.IsIconic(app.Hwnd))
		{
			Native.ShowWindow(app.Hwnd, 9);
		}
		app.Space.Front = app;
		app.Stack.Now = app.Space;
		Native.SetForegroundWindow(app.Hwnd);
		Native.SetWindowPos(app.Hwnd, IntPtr.Zero, 0, 0, 0, 0, 19u);
		if (!paused)
		{
			app.Stack.Arrange();
		}
	}

	private void UpdateGameState()
	{
		IntPtr fg = Native.GetForegroundWindow();
		bool flag = fg != IntPtr.Zero && Native.CoversMonitor(fg);
		if (!flag || fg != gameChecked)
		{
			gameChecked = ((!flag) ? IntPtr.Zero : fg);
			gameUp = false;
			string a = (!flag) ? "Progman" : Native.ClassOf(fg);
			if (a != "Progman" && a != "WorkerW" && a != "Shell_TrayWnd")
			{
				string text = (from p in ProcessNames()
					where p.Key == Native.PidOf(fg)
					select p.Value).FirstOrDefault() ?? string.Empty;
				gameUp = (!NotGames.Contains(text) && Settings.Owner(apps, text) == null);
			}
		}
		SetHotkeys(!gameUp && !paused && !holdKeys);
	}

	private void SetHotkeys(bool on)
	{
		if (on != hotkeysOn)
		{
			hotkeysOn = on;
			keys.Clear();
			if (on)
			{
				foreach (AppDef app2 in apps)
				{
					AppDef app = app2;
					AddKey(app2.Key, delegate
					{
						Scan();
						Activate(app);
					});
				}
				foreach (Stack stack2 in cfg.Stacks)
				{
					Stack stack = stack2;
					AddKey(stack2.Next, delegate
					{
						Flip(stack);
					});
					if (stack2.Spaces.Count > 1)
					{
						AddKey(stack2.NextSpace, delegate
						{
							FlipSpace(stack);
						});
					}
				}
			}
		}
	}

	private void AddKey(string combo, Action pressed)
	{
		if (!string.IsNullOrEmpty(combo) && !keys.Add(combo, pressed))
		{
			if (!Taken.Contains(combo))
			{
				Taken.Add(combo);
			}
			if (warned.Add(combo) && (window == null || !window.Visible))
			{
				Tip(combo + " is already used by another program. Pick a different one in Settings.");
			}
		}
	}

	public static Dictionary<int, string> ProcessNames()
	{
		Dictionary<int, string> dictionary = new Dictionary<int, string>();
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				dictionary[process.Id] = process.ProcessName.ToLowerInvariant();
			}
			catch (Exception)
			{
			}
			process.Dispose();
		}
		return dictionary;
	}

	private void Scan()
	{
		Dictionary<int, AppDef> owner = new Dictionary<int, AppDef>();
		foreach (KeyValuePair<int, string> item in ProcessNames())
		{
			AppDef appDef = Settings.Owner(apps, item.Value);
			if (appDef != null)
			{
				owner[item.Key] = appDef;
			}
		}
		foreach (AppDef app in apps)
		{
			app.Windows = new List<IntPtr>();
		}
		Dictionary<Stack, AppDef> topmost = new Dictionary<Stack, AppDef>();
		Dictionary<Space, AppDef> topIn = new Dictionary<Space, AppDef>();
		Native.EnumWindows(delegate(IntPtr h, IntPtr l)
		{
			AppDef value2;
			if (!owner.TryGetValue(Native.PidOf(h), out value2) || !Native.IsMainWindow(h))
			{
				return true;
			}
			value2.Windows.Add(h);
			if (Native.IsIconic(h))
			{
				return true;
			}
			if (!topmost.ContainsKey(value2.Stack))
			{
				topmost[value2.Stack] = value2;
			}
			if (!topIn.ContainsKey(value2.Space))
			{
				topIn[value2.Space] = value2;
			}
			return true;
		}, IntPtr.Zero);
		foreach (AppDef app2 in apps)
		{
			if (app2.Windows.Count == 0)
			{
				app2.Hwnd = IntPtr.Zero;
			}
			else
			{
				IntPtr intPtr = app2.Windows.FirstOrDefault(app2.Stack.OnStage);
				if (!app2.Windows.Contains(app2.Hwnd))
				{
					app2.Hwnd = ((!(intPtr != IntPtr.Zero)) ? app2.Windows.OrderBy((IntPtr h) => Native.IsIconic(h) ? 1 : 0).ThenByDescending(delegate(IntPtr h)
					{
						Rectangle rectangle = Native.RectOf(h);
						return rectangle.Width * rectangle.Height;
					}).First() : intPtr);
				}
				else if (Native.IsIconic(app2.Hwnd) && intPtr != IntPtr.Zero)
				{
					app2.Hwnd = intPtr;
				}
			}
		}
		foreach (Stack stack in cfg.Stacks)
		{
			AppDef value;
			foreach (Space space in stack.Spaces)
			{
				if (space.Front == null || !space.Front.IsOpen)
				{
					space.Front = ((!topIn.TryGetValue(space, out value)) ? null : value);
				}
			}
			if (stack.Now == null || stack.Now.Front == null)
			{
				stack.Now = ((!topmost.TryGetValue(stack, out value)) ? null : value.Space);
			}
		}
		Number();
	}

	// Zones with tabs come first, in the order of the layout, each counted from its bottom tab up. Then the apps that sit alone, then the closed ones.
	private void Number()
	{
		List<AppDef> order = cfg.Stacks.OrderBy((Stack x) => (x.Open().Count > 1) ? 0 : 1).SelectMany((Stack x) => Enumerable.Reverse(x.Open())).ToList();
		order.AddRange(apps.Where((AppDef a) => !a.IsOpen));
		HashSet<string> used = new HashSet<string>(cfg.Stacks.SelectMany((Stack x) => new string[2] { x.Next, x.NextSpace }).Where((string k) => k != null));
		bool changed = false;
		int n = 1;
		foreach (AppDef a in order)
		{
			string key = a.Hotkey;
			if (AppDef.InOrder(key))
			{
				while (n < 10 && used.Contains("Alt+" + n)) n++;
				key = (n < 10) ? "Alt+" + n++ : string.Empty;
			}
			if (a.Key != key)
			{
				a.Key = key;
				changed = true;
			}
		}
		if (changed && hotkeysOn)
		{
			SetHotkeys(false);
			SetHotkeys(true);
		}
	}

	private void BuildMenu()
	{
		ToolStripItemCollection items = tray.ContextMenuStrip.Items;
		items.Clear();
		string on = Settings.Current();
		foreach (string n in Settings.Layouts())
		{
			string name = n;
			Item(items, Settings.Label(name), name == on, delegate { StartLayout(name); });
		}
		if (items.Count > 0) items.Add(new ToolStripSeparator());
		Item(items, "Settings", false, delegate
		{
			OpenSettings();
		});
		Item(items, "Pause", paused, delegate
		{
			TogglePause();
		});
		items.Add(new ToolStripSeparator());
		Item(items, "Quit", false, delegate
		{
			Quit();
		});
	}

	private void StartLayout(string name)
	{
		try
		{
			string exe = Path.Combine(Settings.LayoutDir, name + ".exe");
			if (File.Exists(exe)) { Process.Start(exe); return; }   // that also opens the apps and tells OBS
			File.WriteAllText(Path.Combine(Settings.LayoutDir, "current.txt"), name);
			UseLayout();
		}
		catch (Exception e) { Settings.Log(e.ToString()); Tip("Couldn't switch to " + Settings.Label(name) + "."); }
	}

	private void OpenSettings()
	{
		if (window == null || window.IsDisposed)
		{
			window = new SettingsWindow(this);
		}
		if (window.WindowState == FormWindowState.Minimized)
		{
			window.WindowState = FormWindowState.Normal;
		}
		window.Show();
		window.Activate();
	}

	public void Apply(Settings s)
	{
		s.Save();
		LoadSettings();
	}

	public void HoldKeys(bool on)
	{
		if (holdKeys != on)
		{
			holdKeys = on;
			UpdateGameState();
		}
	}

	private static void Item(ToolStripItemCollection to, string text, bool on, EventHandler click)
	{
		to.Add(new ToolStripMenuItem(text, null, click)
		{
			Checked = on
		});
	}

	private void TogglePause()
	{
		paused = !paused;
		curtain.Away();
		gameChecked = IntPtr.Zero;
		foreach (Stack stack in cfg.Stacks)
		{
			stack.Hide();
			stack.Forget();
		}
		ticks = 0;
		Tick();
	}

	private void Tip(string text)
	{
		tray.ShowBalloonTip(3000, "Sliver", text, ToolTipIcon.Info);
	}

	private void Quit()
	{
		poll.Stop();
		mouseUp.Stop();
		SetHotkeys(false);
		Native.UnhookWinEvent(hook);
		card.Dispose();
		glow.Dispose();
		curtain.Dispose();
		SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
		foreach (Stack stack in cfg.Stacks)
		{
			stack.Hide();
		}
		tray.Visible = false;
		if (window != null)
		{
			window.Dispose();
		}
		ExitThread();
	}

	public static Icon MakeIcon()
	{
		using (Bitmap bitmap = new Bitmap(32, 32))
		{
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.Clear(Color.Transparent);
				Color[] array = new Color[3]
				{
					Color.FromArgb(203, 166, 247),
					Color.FromArgb(166, 227, 161),
					Color.FromArgb(250, 179, 135)
				};
				int[] array2 = new int[3]
				{
					2,
					9,
					16
				};
				int[] array3 = new int[3]
				{
					5,
					5,
					14
				};
				for (int i = 0; i < 3; i++)
				{
					using (SolidBrush brush = new SolidBrush(array[i]))
					{
						graphics.FillRectangle(brush, array2[i], 4, array3[i], 24);
					}
				}
			}
			return Icon.FromHandle(bitmap.GetHicon());
		}
	}
}

internal class Strip : Form
{
	private class Item
	{
		public AppDef App;

		public Space Space;

		public string Name;

		public string Key;

		public int Top;

		public int Length;
	}

	private readonly Stack stack;

	private readonly Action<AppDef> pickApp;

	private readonly Action<Space> pickSpace;

	private List<Item> items = new List<Item>();

	private Item hot;

	private static readonly Color Back = Color.FromArgb(24, 24, 37);

	private static readonly Color Ink = Color.FromArgb(17, 17, 27);

	protected override bool ShowWithoutActivation
	{
		get
		{
			return true;
		}
	}

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams createParams = base.CreateParams;
			createParams.ExStyle = ((createParams.ExStyle & -262145) | 0x8000000 | 0x80);
			return createParams;
		}
	}

	private float Letter
	{
		get
		{
			int width = base.ClientSize.Width;
			return Math.Min(18f, Math.Max(10f, Math.Min(14f, (float)width * 0.76f) + Math.Max(0f, (float)(width - 26) * 0.2f)));
		}
	}

	public Strip(Stack stack, Action<AppDef> pickApp, Action<Space> pickSpace)
	{
		this.stack = stack;
		this.pickApp = pickApp;
		this.pickSpace = pickSpace;
		Text = "Sliver strip";
		base.FormBorderStyle = FormBorderStyle.None;
		base.StartPosition = FormStartPosition.Manual;
		base.AutoScaleMode = AutoScaleMode.None;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 33)
		{
			m.Result = new IntPtr(3);
		}
		else
		{
			base.WndProc(ref m);
		}
	}

	public void Put(IntPtr below, Rectangle r)
	{
		if (!base.Visible)
		{
			base.Bounds = r;
			Show();
		}
		Native.SetWindowPos(base.Handle, below, r.X, r.Y, r.Width, r.Height, 528u);
		Arrange(r.Size);
		Invalidate();
	}

	private Item At(Point p)
	{
		return (p.X >= 0 && p.X < base.Width) ? items.FirstOrDefault((Item i) => p.Y >= i.Top && p.Y < i.Top + i.Length) : null;
	}

	private void Hover(Item i)
	{
		if (i != hot)
		{
			hot = i;
			Cursor = ((i != null) ? Cursors.Hand : Cursors.Default);
			Invalidate();
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		Hover(At(e.Location));
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		base.OnMouseLeave(e);
		Hover(null);
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		base.OnMouseUp(e);
		Item item = (e.Button != MouseButtons.Left) ? null : At(e.Location);
		if (item != null)
		{
			if (item.App != null)
			{
				pickApp(item.App);
			}
			else
			{
				pickSpace(item.Space);
			}
		}
	}

	private void Arrange(Size size)
	{
		List<Item> list = new List<Item>();
		int gap = 6;
		int num = 8;
		using (FontFamily font = Font_())
		{
			List<Space> list2 = stack.OpenSpaces();
			if (list2.Count > 1)
			{
				foreach (Space item3 in list2)
				{
					Item item = new Item();
					item.Space = item3;
					item.Name = item3.Name;
					item.Key = string.Empty;
					Item item2 = item;
					Fit(item2, font, size.Height / 3 / list2.Count);
					item2.Top = num;
					num += item2.Length + 2;
					list.Add(item2);
				}
			}
			if (list2.Count > 1)
			{
				num += 10;
			}
			List<Item> list3 = (from a in stack.Now.Open()
				select new Item
				{
					App = a,
					Name = a.Name,
					Key = ((!string.IsNullOrEmpty(a.Key)) ? a.Key.Split('+').Last().Trim() : string.Empty)
				}).ToList();
			int num2 = size.Height - num - 8;
			foreach (Item item4 in list3)
			{
				Fit(item4, font, int.MaxValue);
			}
			if (list3.Sum((Item i) => i.Length + gap) > num2)
			{
				foreach (Item item5 in list3)
				{
					Fit(item5, font, num2 / list3.Count - gap);
				}
			}
			int num3 = list3.Sum((Item i) => i.Length + gap) - gap;
			num = Math.Max(num, (size.Height - num3) / 2);
			foreach (Item item6 in list3)
			{
				item6.Top = num;
				num += item6.Length + gap;
				list.Add(item6);
			}
		}
		items = list;
		hot = null;
	}

	private void Fit(Item i, FontFamily font, int most)
	{
		string name = i.Name;
		i.Length = Measure(i, font);
		if (i.Length > most)
		{
			i.Key = string.Empty;
			int num = name.Length;
			while (num > 0 && (i.Length = Measure(i, font)) > most)
			{
				i.Name = name.Substring(0, --num).TrimEnd() + "…";
			}
		}
	}

	private int Measure(Item i, FontFamily font)
	{
		RectangleF box;
		using (Letters(i.Name, font, Letter, out box))
		{
			RectangleF box2;
			using (Letters(i.Key, font, Letter, out box2))
			{
				return (int)Math.Ceiling(box.Width + ((!(i.Key == string.Empty)) ? (box2.Width + Letter * 0.75f) : 0f) + Letter * 1.8f);
			}
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.Clear(Back);
		if (stack.Now == null)
		{
			return;   // between two layouts
		}
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
		using (FontFamily font = Font_())
		{
			foreach (Item item in items)
			{
				Color fill;
				Color text;
				if (item.App != null)
				{
					bool flag = item.App == stack.Now.Front;
					fill = ((!flag) ? Gfx.Mix(Back, item.App.Color, (item != hot) ? 0.2f : 0.45f) : item.App.Color);
					text = (flag ? Ink : ((item != hot) ? Gfx.Mix(item.App.Color, Color.White, 0.15f) : Color.White));
				}
				else
				{
					bool flag2 = item.Space == stack.Now;
					fill = (flag2 ? Gfx.Text : ((item != hot) ? Back : Gfx.Line));
					text = (flag2 ? Ink : ((item != hot) ? Gfx.Dim : Color.White));
				}
				Draw(graphics, item, font, fill, text);
			}
		}
	}

	private void Draw(Graphics g, Item i, FontFamily font, Color fill, Color text)
	{
		int width = base.ClientSize.Width;
		float letter = Letter;
		float num = width - 2 * Math.Max(1, (int)Math.Round((float)width * 0.08f));
		float num2 = letter * 0.9f;
		RectangleF box;
		using (GraphicsPath letters = Letters(i.Name, font, letter, out box))
		{
			RectangleF box2;
			using (GraphicsPath letters2 = Letters(i.Key, font, letter, out box2))
			{
				RectangleF box3;
				using (Letters("H", font, letter, out box3))
				{
					using (GraphicsPath path = Gfx.Round(new RectangleF((float)(-i.Length) / 2f, (0f - num) / 2f, i.Length, num), num / 2f))
					{
						float num3 = (float)Math.Round((float)width / 2f + box3.Height / 2f) - (float)width / 2f;
						GraphicsState gstate = g.Save();
						g.TranslateTransform((float)width / 2f, (float)i.Top + (float)i.Length / 2f);
						g.RotateTransform((!stack.Right) ? (-90) : 90);
						using (SolidBrush brush = new SolidBrush(fill))
						{
							g.FillPath(brush, path);
						}
						float num4 = (float)i.Length / 2f - num2;
						using (SolidBrush b = new SolidBrush(text))
						{
							Fill(g, letters, b, 0f - num4 - box.X, num3 - box3.Bottom);
						}
						using (SolidBrush b2 = new SolidBrush(Color.FromArgb(190, text)))
						{
							Fill(g, letters2, b2, num4 - box2.Width - box2.X, num3 - box3.Bottom);
						}
						g.Restore(gstate);
					}
				}
			}
		}
	}

	private static FontFamily Font_()
	{
		string[] array = new string[2]
		{
			"Segoe UI Semibold",
			"Segoe UI"
		};
		foreach (string name in array)
		{
			try
			{
				return new FontFamily(name);
			}
			catch (ArgumentException)
			{
			}
		}
		return new FontFamily(GenericFontFamilies.SansSerif);
	}

	private static GraphicsPath Letters(string text, FontFamily font, float size, out RectangleF box)
	{
		GraphicsPath graphicsPath = new GraphicsPath();
		if (text != string.Empty)
		{
			graphicsPath.AddString(text, font, 0, size, PointF.Empty, StringFormat.GenericTypographic);
		}
		box = ((!(text != string.Empty)) ? RectangleF.Empty : graphicsPath.GetBounds());
		return graphicsPath;
	}

	private static void Fill(Graphics g, GraphicsPath letters, Brush b, float x, float y)
	{
		GraphicsState gstate = g.Save();
		g.TranslateTransform(x, y);
		g.FillPath(b, letters);
		g.Restore(gstate);
	}
}

// The wood panels from the OBS transition, on the main monitor itself. They sit behind a game while it's open.
// When it closes they're what's left on screen: the windows go back behind them, then they slide apart.
internal class Curtain : Form
{
	private const int Hold = 450, Slide = 330;   // ms

	public static bool Covering;   // closed, in front of everything on the main monitor

	private Bitmap sign, plain;

	private bool opening;

	private int gap;   // how far each side has moved

	private DateTime from;

	private readonly Timer step = new Timer { Interval = 10 };

	protected override bool ShowWithoutActivation { get { return true; } }

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams p = base.CreateParams;
			p.ExStyle |= 0x8000000 | 0x80 | 0x20;   // never takes the focus, not in Alt+Tab, clicks go through
			return p;
		}
	}

	public Curtain()
	{
		Text = "Sliver panels";
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		AutoScaleMode = AutoScaleMode.None;
		ShowInTaskbar = false;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
		step.Tick += delegate { Step(); };
	}

	private static Bitmap Load(string name, Size to)
	{
		Bitmap b = new Bitmap(to.Width, to.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
		using (Image i = Image.FromFile(Path.Combine(Settings.Dir, name)))
		using (Graphics g = Graphics.FromImage(b))
		{
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			g.DrawImage(i, new Rectangle(Point.Empty, to));
		}
		return b;
	}

	private bool Ready()
	{
		Mon m = Mon.All().FirstOrDefault(x => x.Primary);
		if (m == null) return false;
		try
		{
			if (sign == null || sign.Size != m.Bounds.Size)
			{
				Drop();
				sign = Load("Panels sign.png", m.Bounds.Size);
				plain = Load("Panels.png", m.Bounds.Size);
			}
		}
		catch (Exception e) { Drop(); Settings.Log("No panels: " + e.Message); return false; }   // the layouts work without them
		step.Stop();
		opening = Covering = false;
		gap = 0;
		Region = null;
		Bounds = m.Bounds;
		return true;
	}

	private void Drop()
	{
		if (sign != null) sign.Dispose();
		if (plain != null) plain.Dispose();
		sign = plain = null;
	}

	private void Put(int where)
	{
		if (!Visible) Show();
		Native.SetWindowPos(Handle, new IntPtr(where), 0, 0, 0, 0, 19u);
		Refresh();
	}

	public void Behind() { if (Ready()) Put(1); }

	public void Cover() { if (Ready()) { Put(-1); Covering = true; } }

	public void Open()
	{
		if (!Visible) return;
		from = DateTime.UtcNow.AddMilliseconds(Hold);
		step.Start();
	}

	public void Away()
	{
		step.Stop();
		Covering = false;
		if (Visible) Hide();
	}

	private void Step()
	{
		double t = (DateTime.UtcNow - from).TotalMilliseconds / Slide;
		if (t < -0.3) return;
		if (!opening) { opening = true; Covering = false; Refresh(); }
		if (t < 0) return;
		if (t >= 1) { Away(); return; }
		int half = Width / 2;
		gap = (int)(half * t * t);
		using (GraphicsPath p = new GraphicsPath())
		{
			p.AddRectangle(new Rectangle(0, 0, half - gap, Height));
			p.AddRectangle(new Rectangle(half + gap, 0, half - gap, Height));
			Region = new Region(p);
		}
		Refresh();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Bitmap b = opening ? plain : sign;
		if (b == null) return;
		Graphics g = e.Graphics;
		g.CompositingMode = CompositingMode.SourceCopy;
		int half = Width / 2;
		if (gap == 0) { g.DrawImageUnscaled(b, 0, 0); return; }
		g.SetClip(new Rectangle(0, 0, half - gap, Height));
		g.DrawImageUnscaled(b, -gap, 0);
		g.SetClip(new Rectangle(half + gap, 0, half - gap, Height));
		g.DrawImageUnscaled(b, gap, 0);
	}

	protected override void Dispose(bool all)
	{
		step.Dispose();
		Drop();
		base.Dispose(all);
	}
}

// A short outline around a window. Clicks go through it, and streams and recordings don't see it.
internal class Glow : Form
{
	private const int Thick = 6, Time = 700;

	private readonly Timer fade = new Timer { Interval = 30 };

	private DateTime from;

	protected override bool ShowWithoutActivation { get { return true; } }

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams p = base.CreateParams;
			p.ExStyle |= 0x8000000 | 0x80 | 0x20 | 0x80000 | 8;
			return p;
		}
	}

	public Glow()
	{
		Text = "Sliver outline";
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		AutoScaleMode = AutoScaleMode.None;
		ShowInTaskbar = false;
		fade.Tick += delegate
		{
			double t = (DateTime.UtcNow - from).TotalMilliseconds / Time;
			if (t >= 1) { fade.Stop(); Hide(); return; }
			Opacity = t < 0.4 ? 1 : 1 - (t - 0.4) / 0.6;
		};
	}

	public void Around(Rectangle r, Color c)
	{
		fade.Stop();
		BackColor = c;
		Opacity = 1;
		Bounds = r;
		using (GraphicsPath p = new GraphicsPath())
		{
			p.AddRectangle(new Rectangle(0, 0, r.Width, r.Height));
			p.AddRectangle(new Rectangle(Thick, Thick, r.Width - 2 * Thick, r.Height - 2 * Thick));
			Region = new Region(p);
		}
		if (!Visible) Show();
		Bounds = r;
		Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 19u);
		Native.SetWindowDisplayAffinity(Handle, 0x11u);
		from = DateTime.UtcNow;
		fade.Start();
	}

	protected override void Dispose(bool all) { fade.Dispose(); base.Dispose(all); }
}

// Lines to say when your mind goes blank on stream. Shows by itself while you're live, and screen capture can't see it.
internal class CueCard : Form
{
	private static readonly string Lines = Path.Combine(Settings.Dir, "Cue Card.txt"), Spot = Path.Combine(Settings.Dir, "Cue Card spot.txt");

	private static readonly string LiveFile = Path.Combine(Environment.GetEnvironmentVariable("OBSDIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio\\basic\\stream-tools"), "obs-state.txt");

	private const int Show_ = 4;   // lines at a time

	private readonly Func<string> layout;

	private readonly Timer look = new Timer { Interval = 1000 }, turn = new Timer { Interval = 180000 };

	private bool live;

	private int page;

	private string shownFor;

	private List<string> now = new List<string>();

	private Point grab;

	private bool moved;

	protected override bool ShowWithoutActivation { get { return true; } }

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams p = base.CreateParams;
			p.ExStyle |= 0x8000000 | 0x80 | 8;   // never takes the focus, not in Alt+Tab, stays on top
			return p;
		}
	}

	public CueCard(Func<string> layout)
	{
		this.layout = layout;
		Text = "Sliver cue card";
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		AutoScaleMode = AutoScaleMode.None;
		ShowInTaskbar = false;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
		ContextMenuStrip = new ContextMenuStrip();
		ContextMenuStrip.Items.Add("Next lines", null, delegate { Turn(); });
		ContextMenuStrip.Items.Add("Edit the lines", null, delegate { try { Process.Start("notepad.exe", "\"" + Lines + "\""); } catch (Exception e) { Settings.Log(e.ToString()); } });
		ContextMenuStrip.Items.Add("Hide", null, delegate { Hide(); });
		look.Tick += delegate { Look(); };
		turn.Tick += delegate { Turn(); };
		live = Live();   // only going live from here on brings it up
		look.Start();
	}

	private static bool Live()
	{
		try { return File.ReadAllText(LiveFile).Trim() == "live"; } catch (Exception) { return false; }
	}

	private void Look()
	{
		bool l = Live();
		if (l != live)
		{
			live = l;
			if (l) Open(); else Hide();
		}
		if (Visible && Part() != shownFor) { page = 0; Read(); }
	}

	public void Toggle()
	{
		if (Visible) Hide(); else Open();
	}

	private void Open()
	{
		page = 0;
		Read();
		Location = Where();
		Show();
		Native.SetWindowDisplayAffinity(Handle, 0x11u);   // left out of recordings, streams and screenshots
		turn.Stop();
		turn.Start();
	}

	private string Part() { return layout() == "Gaming" ? "game" : "code"; }

	private void Turn() { page++; Read(); turn.Stop(); turn.Start(); }

	private void Read()
	{
		shownFor = Part();
		List<string> all = new List<string>();
		try
		{
			string part = string.Empty;
			foreach (string raw in File.ReadAllLines(Lines))
			{
				string s = raw.Trim();
				if (s == string.Empty || s[0] == ';') continue;
				if (s[0] == '[') part = s.Trim('[', ']').Trim().ToLowerInvariant();
				else if (part == shownFor || part == "any") all.Add(s);
			}
		}
		catch (Exception) { }
		if (all.Count == 0) all.Add("Add your lines: right-click, Edit the lines");
		int pages = (all.Count + Show_ - 1) / Show_;
		page %= pages;
		now = all.Skip(page * Show_).Take(Show_).ToList();
		using (Font f = Gfx.Font_(17, false))
		{
			int w = Gfx.S(400), h = Gfx.S(44);
			foreach (string s in now) h += Tall(s, f, w) + Gfx.S(10);
			Size = new Size(w, h + Gfx.S(6));
		}
		using (GraphicsPath p = Gfx.Round(new RectangleF(0, 0, Width, Height), Gfx.S(12))) Region = new Region(p);
		Invalidate();
	}

	private static int Tall(string s, Font f, int w) { return TextRenderer.MeasureText(s, f, new Size(w - Gfx.S(40), 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height; }

	// Where you left it. The first time: the left monitor, over the corner of the OBS preview.
	private Point Where()
	{
		try
		{
			string[] a = File.ReadAllText(Spot).Split(',');
			Point p = new Point(int.Parse(a[0]), int.Parse(a[1]));
			if (Mon.All().Any(m => m.WorkingArea.Contains(new Rectangle(p, Size)))) return p;
		}
		catch (Exception) { }
		List<Mon> all = Mon.All().ToList();
		Mon at = all.FirstOrDefault(x => x.Role == "left") ?? all.FirstOrDefault(x => !x.Primary) ?? all[0];
		Rectangle w = at.WorkingArea;
		return new Point(w.X + w.Width * 73 / 100 - Width, w.Y + w.Height * 9 / 100);
	}

	protected override void OnMouseDown(MouseEventArgs e) { grab = e.Location; moved = false; base.OnMouseDown(e); }

	protected override void OnMouseMove(MouseEventArgs e)
	{
		if (e.Button == MouseButtons.Left && (moved || Math.Abs(e.X - grab.X) + Math.Abs(e.Y - grab.Y) > 5))
		{
			moved = true;
			Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y);
		}
		base.OnMouseMove(e);
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		if (e.Button == MouseButtons.Left)
		{
			if (!moved) Turn();
			else try { File.WriteAllText(Spot, Left + "," + Top); } catch (Exception) { }
		}
		base.OnMouseUp(e);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.Clear(Gfx.Base);
		Gfx.Box(g, new Rectangle(0, 0, Width, Height), 12, Gfx.Base, Gfx.Palette[0]);
		TextFormatFlags flat = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
		using (Font f = Gfx.Font_(12, true))
		{
			TextRenderer.DrawText(g, "SAY SOMETHING", f, new Point(Gfx.S(18), Gfx.S(13)), Gfx.Palette[0], flat);
			TextRenderer.DrawText(g, "click for more", f, new Rectangle(0, Gfx.S(13), Width - Gfx.S(16), Gfx.S(20)), Gfx.Dim, flat | TextFormatFlags.Right);
		}
		int y = Gfx.S(40);
		using (Font f = Gfx.Font_(17, false))
		{
			for (int i = 0; i < now.Count; i++)
			{
				int t = Tall(now[i], f, Width);
				using (SolidBrush b = new SolidBrush(Gfx.Palette[1 + i % 4])) g.FillRectangle(b, Gfx.S(18), y + Gfx.S(3), Gfx.S(3), t - Gfx.S(5));
				TextRenderer.DrawText(g, now[i], f, new Rectangle(Gfx.S(28), y, Width - Gfx.S(40), t), Gfx.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
				y += t + Gfx.S(10);
			}
		}
	}

	protected override void Dispose(bool all)
	{
		look.Dispose();
		turn.Dispose();
		base.Dispose(all);
	}
}

internal class HotkeyWindow : NativeWindow
{
	private readonly List<Action> actions = new List<Action>();

	private readonly Action openSettings;

	private static readonly Dictionary<Keys, string> Names = new Dictionary<Keys, string>
	{
		{
			Keys.Oem3,
			"`"
		},
		{
			Keys.OemMinus,
			"-"
		},
		{
			Keys.Oemplus,
			"="
		},
		{
			Keys.Oemcomma,
			","
		},
		{
			Keys.OemPeriod,
			"."
		},
		{
			Keys.Oem2,
			"/"
		},
		{
			Keys.Oem1,
			";"
		},
		{
			Keys.Oem7,
			"'"
		},
		{
			Keys.Oem4,
			"["
		},
		{
			Keys.Oem6,
			"]"
		},
		{
			Keys.Oem5,
			"\\"
		},
		{
			Keys.PageUp,
			"PageUp"
		},
		{
			Keys.Next,
			"PageDown"
		},
		{
			Keys.Enter,
			"Enter"
		}
	};

	private readonly Action useLayout, home, cue;

	private readonly Action<int> show;

	public HotkeyWindow(Action openSettings, Action useLayout, Action home, Action cue, Action<int> show)
	{
		this.show = show;
		this.cue = cue;
		this.home = home;
		this.openSettings = openSettings;
		this.useLayout = useLayout;
		CreateHandle(new CreateParams());
	}

	public static string NameOf(Keys k)
	{
		string value;
		if (Names.TryGetValue(k, out value))
		{
			return value;
		}
		return (k < Keys.D0 || k > Keys.D9) ? k.ToString() : ((char)(48 + (k - 48))).ToString();
	}

	public bool Add(string combo, Action pressed)
	{
		uint num = 16384u;
		Keys result = Keys.None;
		string[] array = combo.Split('+');
		foreach (string text in array)
		{
			string p = text.Trim().ToLowerInvariant();
			if (p == "alt")
			{
				num |= 1;
			}
			else if (p == "ctrl" || p == "control")
			{
				num |= 2;
			}
			else if (p == "shift")
			{
				num |= 4;
			}
			else if (p == "win")
			{
				num |= 8;
			}
			else if (Names.Any((KeyValuePair<Keys, string> n) => n.Value.ToLowerInvariant() == p))
			{
				result = Names.First((KeyValuePair<Keys, string> n) => n.Value.ToLowerInvariant() == p).Key;
			}
			else if (p.Length == 1 && char.IsDigit(p[0]))
			{
				result = (Keys)(48 + (p[0] - 48));
			}
			else if (!Enum.TryParse(p, true, out result))
			{
				return false;
			}
		}
		if (result == Keys.None || !Native.RegisterHotKey(base.Handle, actions.Count + 1, num, (uint)result))
		{
			return false;
		}
		actions.Add(pressed);
		return true;
	}

	public void Clear()
	{
		for (int i = 1; i <= actions.Count; i++)
		{
			Native.UnregisterHotKey(base.Handle, i);
		}
		actions.Clear();
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 786)
		{
			int num = m.WParam.ToInt32() - 1;
			if (num >= 0 && num < actions.Count)
			{
				Native.MaskAlt();
				actions[num]();
			}
		}
		else if (m.Msg == Native.OpenSettingsMessage)
		{
			openSettings();
		}
		else if (m.Msg == Native.ShowMessage)
		{
			show(m.WParam.ToInt32());
		}
		else if (m.Msg == Native.CueMessage)
		{
			cue();
		}
		else if (m.Msg == Native.HomeMessage)
		{
			home();
		}
		else if (m.Msg == Native.LayoutMessage)
		{
			useLayout();
		}
		else
		{
			base.WndProc(ref m);
		}
	}
}

internal static class Gfx
{
	public static readonly Color Base = Hex("#1E1E2E");

	public static readonly Color Card = Hex("#292A3D");

	public static readonly Color Field = Hex("#1A1A28");

	public static readonly Color Line = Hex("#45475A");

	public static readonly Color Text = Hex("#CDD6F4");

	public static readonly Color Dim = Hex("#A6ADC8");

	public static readonly Color Accent = Hex("#89B4FA");

	public static readonly Color Good = Hex("#A6E3A1");

	public static readonly Color Bad = Hex("#F38BA8");

	public static readonly Color Dark = Hex("#11111B");

	public static readonly Color[] Palette = new Color[14]
	{
		Hex("#CBA6F7"),
		Hex("#A6E3A1"),
		Hex("#FAB387"),
		Hex("#89B4FA"),
		Hex("#F9E2AF"),
		Hex("#F38BA8"),
		Hex("#94E2D5"),
		Hex("#F5C2E7"),
		Hex("#74C7EC"),
		Hex("#B4BEFE"),
		Hex("#EBA0AC"),
		Hex("#89DCEB"),
		Hex("#F5E0DC"),
		Hex("#BAC2DE")
	};

	public static float Zoom = 1f;

	public static int S(int px)
	{
		return (int)Math.Round((float)px * Zoom);
	}

	public static Color Hex(string h)
	{
		return ColorTranslator.FromHtml(h);
	}

	public static Font Font_(int px, bool strong)
	{
		return new Font((!strong) ? "Segoe UI" : "Segoe UI Semibold", S(px), FontStyle.Regular, GraphicsUnit.Pixel);
	}

	public static Color Mix(Color a, Color b, float t)
	{
		return Color.FromArgb((int)((float)(int)a.R + (float)(b.R - a.R) * t), (int)((float)(int)a.G + (float)(b.G - a.G) * t), (int)((float)(int)a.B + (float)(b.B - a.B) * t));
	}

	public static GraphicsPath Round(RectangleF r, float radius)
	{
		float num = Math.Max(1f, radius * 2f);
		GraphicsPath graphicsPath = new GraphicsPath();
		graphicsPath.AddArc(r.X, r.Y, num, num, 180f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Y, num, num, 270f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
		graphicsPath.AddArc(r.X, r.Bottom - num, num, num, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}

	public static void Box(Graphics g, Rectangle r, int radius, Color fill, Color edge)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using (GraphicsPath path = Round(new RectangleF((float)r.X + 0.5f, (float)r.Y + 0.5f, r.Width - 1, r.Height - 1), S(radius)))
		{
			using (SolidBrush brush = new SolidBrush(fill))
			{
				g.FillPath(brush, path);
			}
			if (edge != Color.Empty)
			{
				using (Pen pen = new Pen(edge))
				{
					g.DrawPath(pen, path);
				}
			}
		}
	}
}

internal abstract class Ui : Control
{
	protected bool Hot;

	protected bool Down;

	protected Color Edge
	{
		get
		{
			return Focused ? Gfx.Accent : ((!Hot) ? Gfx.Line : Gfx.Dim);
		}
	}

	protected Ui()
	{
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.UserPaint, true);
		SetStyle(ControlStyles.StandardDoubleClick, false);
		base.TabStop = true;
		Cursor = Cursors.Hand;
	}

	protected abstract void Draw(Graphics g);

	protected override void OnPaint(PaintEventArgs e)
	{
		e.Graphics.Clear((base.Parent != null) ? base.Parent.BackColor : Gfx.Base);
		e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
		Draw(e.Graphics);
	}

	protected override void OnMouseEnter(EventArgs e)
	{
		base.OnMouseEnter(e);
		Hot = true;
		Invalidate();
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		base.OnMouseLeave(e);
		Hot = false;
		Invalidate();
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		Focus();
		Down = true;
		Invalidate();
		base.OnMouseDown(e);
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		Down = false;
		Invalidate();
		base.OnMouseUp(e);
	}

	protected override void OnGotFocus(EventArgs e)
	{
		base.OnGotFocus(e);
		Invalidate();
	}

	protected override void OnLostFocus(EventArgs e)
	{
		base.OnLostFocus(e);
		Invalidate();
	}

	protected override void OnEnabledChanged(EventArgs e)
	{
		base.OnEnabledChanged(e);
		Invalidate();
	}

	protected override void OnTextChanged(EventArgs e)
	{
		base.OnTextChanged(e);
		Invalidate();
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
		{
			OnClick(EventArgs.Empty);
			e.Handled = true;
		}
	}
}

internal class PushButton : Ui
{
	private readonly bool primary;

	public PushButton(string text, bool primary)
	{
		Text = text;
		this.primary = primary;
		base.AccessibleRole = AccessibleRole.PushButton;
		Font = Gfx.Font_(13, true);
	}

	protected override void Draw(Graphics g)
	{
		Color color = (!primary) ? Gfx.Card : Gfx.Accent;
		Color foreColor = (!primary) ? Gfx.Text : Gfx.Dark;
		if (!base.Enabled)
		{
			color = Gfx.Card;
			foreColor = Gfx.Mix(Gfx.Dim, Gfx.Card, 0.5f);
		}
		else if (Hot)
		{
			color = Gfx.Mix(color, Color.White, (!Down) ? 0.15f : 0.05f);
		}
		Gfx.Box(g, base.ClientRectangle, 8, color, (!Focused) ? Color.Empty : ((!primary) ? Gfx.Accent : Color.White));
		TextRenderer.DrawText(g, Text, Font, base.ClientRectangle, foreColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
	}
}

internal class GlyphButton : Ui
{
	private readonly char kind;

	public GlyphButton(char kind, string name)
	{
		this.kind = kind;
		base.AccessibleName = name;
		base.AccessibleRole = AccessibleRole.PushButton;
		base.Size = new Size(Gfx.S(28), Gfx.S(28));
	}

	protected override void Draw(Graphics g)
	{
		if (base.Enabled && (Hot || Focused))
		{
			Gfx.Box(g, base.ClientRectangle, 6, Gfx.Line, (!Focused) ? Color.Empty : Gfx.Accent);
		}
		Color color = (!base.Enabled) ? Gfx.Line : ((!Hot) ? Gfx.Dim : ((kind != 'x') ? Color.White : Gfx.Bad));
		float num = (float)base.Width / 2f;
		float num2 = (float)base.Height / 2f;
		float num3 = Gfx.S(4);
		Pen pen = new Pen(color, 1.6f * Gfx.Zoom);
		pen.StartCap = LineCap.Round;
		pen.EndCap = LineCap.Round;
		pen.LineJoin = LineJoin.Round;
		using (Pen pen2 = pen)
		{
			if (kind == 'x')
			{
				g.DrawLine(pen2, num - num3, num2 - num3, num + num3, num2 + num3);
				g.DrawLine(pen2, num - num3, num2 + num3, num + num3, num2 - num3);
			}
			else
			{
				float num4 = (kind == 'u') ? 1 : (-1);
				g.DrawLines(pen2, new PointF[3]
				{
					new PointF(num - num3, num2 + num4 * num3 / 2f),
					new PointF(num, num2 - num4 * num3 / 2f),
					new PointF(num + num3, num2 + num4 * num3 / 2f)
				});
			}
		}
	}
}

internal class Toggle : Ui
{
	private bool on;

	public bool On
	{
		get
		{
			return on;
		}
	}

	public event Action Changed;

	public Toggle(bool on, string name)
	{
		this.on = on;
		base.AccessibleName = name;
		base.AccessibleRole = AccessibleRole.CheckButton;
		base.Size = new Size(Gfx.S(38), Gfx.S(22));
	}

	protected override void OnClick(EventArgs e)
	{
		on = !on;
		Invalidate();
		if (this.Changed != null)
		{
			this.Changed();
		}
		base.OnClick(e);
	}

	protected override void Draw(Graphics g)
	{
		Gfx.Box(g, base.ClientRectangle, 11, (!on) ? Gfx.Field : Gfx.Accent, Focused ? Color.White : ((!on) ? base.Edge : Color.Empty));
		float num = base.Height - Gfx.S(8);
		float x = (!on) ? ((float)Gfx.S(4)) : ((float)base.Width - num - (float)Gfx.S(4));
		using (SolidBrush brush = new SolidBrush((!on) ? Gfx.Dim : Gfx.Dark))
		{
			g.FillEllipse(brush, x, Gfx.S(4), num, num);
		}
	}
}

internal class ColorDot : Ui
{
	private Color color;

	public event Action<Color> Picked;

	public ColorDot(Color c)
	{
		color = c;
		base.AccessibleName = "Color";
		base.AccessibleRole = AccessibleRole.PushButton;
		base.Size = new Size(Gfx.S(26), Gfx.S(26));
	}

	private void Set(Color c)
	{
		color = c;
		Invalidate();
		if (this.Picked != null)
		{
			this.Picked(c);
		}
	}

	protected override void Draw(Graphics g)
	{
		if (Hot || Focused)
		{
			using (Pen pen = new Pen((!Focused) ? Gfx.Dim : Color.White, 1.5f))
			{
				g.DrawEllipse(pen, 1, 1, base.Width - 3, base.Height - 3);
			}
		}
		int num = Gfx.S(4);
		using (SolidBrush brush = new SolidBrush(color))
		{
			g.FillEllipse(brush, num, num, base.Width - 2 * num - 1, base.Height - 2 * num - 1);
		}
	}

	protected override void OnClick(EventArgs e)
	{
		base.OnClick(e);
		DarkMenu menu = new DarkMenu
		{
			ShowImageMargin = false
		};
		Swatches swatches = new Swatches();
		swatches.Picked += delegate(Color c)
		{
			menu.Close();
			Set(c);
		};
		menu.Items.Add(new ToolStripControlHost(swatches)
		{
			AutoSize = false,
			Size = swatches.Size,
			Margin = new Padding(Gfx.S(6))
		});
		menu.Items.Add(new ToolStripMenuItem("More colors...", null, delegate
		{
			using (ColorDialog colorDialog = new ColorDialog
			{
				Color = color,
				FullOpen = true
			})
			{
				if (colorDialog.ShowDialog(FindForm()) == DialogResult.OK)
				{
					Set(colorDialog.Color);
				}
			}
		}));
		menu.Show(this, 0, base.Height + Gfx.S(4));
	}
}

internal class Swatches : Control
{
	private int hot = -1;

	private static int Cell
	{
		get
		{
			return Gfx.S(28);
		}
	}

	public event Action<Color> Picked;

	public Swatches()
	{
		base.Size = (MinimumSize = (MaximumSize = new Size(Cell * 7, Cell * 2)));
		DoubleBuffered = true;
		Cursor = Cursors.Hand;
		BackColor = Gfx.Card;
	}

	private int At(Point p)
	{
		int num = p.Y / Cell * 7 + p.X / Cell;
		return (p.X < 0 || p.X >= Cell * 7 || num < 0 || num >= Gfx.Palette.Length) ? (-1) : num;
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		int num = At(e.Location);
		if (num != hot)
		{
			hot = num;
			Invalidate();
		}
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		hot = -1;
		Invalidate();
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		int num = At(e.Location);
		if (num >= 0 && this.Picked != null)
		{
			this.Picked(Gfx.Palette[num]);
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.Clear(Gfx.Card);
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		for (int i = 0; i < Gfx.Palette.Length; i++)
		{
			int num = i % 7 * Cell;
			int num2 = i / 7 * Cell;
			int num3 = Gfx.S((i != hot) ? 5 : 3);
			using (SolidBrush brush = new SolidBrush(Gfx.Palette[i]))
			{
				graphics.FillEllipse(brush, num + num3, num2 + num3, Cell - 2 * num3, Cell - 2 * num3);
			}
		}
	}
}

internal class KeyBox : Ui
{
	private string combo;

	private string typing = string.Empty;

	public event Action<string> Picked;

	public static event Action<bool> Listening;

	public KeyBox(string combo, string name)
	{
		this.combo = (combo ?? string.Empty);
		base.AccessibleName = name;
		base.AccessibleRole = AccessibleRole.HotkeyField;
		Font = Gfx.Font_(13, false);
		base.Size = new Size(Gfx.S(128), Gfx.S(30));
	}

	protected override void OnGotFocus(EventArgs e)
	{
		KeyBox.Listening(true);
		base.OnGotFocus(e);
	}

	protected override void OnLostFocus(EventArgs e)
	{
		KeyBox.Listening(false);
		typing = string.Empty;
		base.OnLostFocus(e);
	}

	protected override void Draw(Graphics g)
	{
		Gfx.Box(g, base.ClientRectangle, 7, Gfx.Field, base.Edge);
		bool flag = combo == string.Empty && typing == string.Empty;
		string text = (typing != string.Empty) ? typing : (Focused ? "Press keys" : (AppDef.InOrder(combo) ? "In order" : (!(combo == string.Empty)) ? combo : "None"));
		TextRenderer.DrawText(g, text, Font, base.ClientRectangle, (!(typing != string.Empty) && (Focused || flag)) ? Gfx.Dim : Gfx.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
	}

	private void Set(string c)
	{
		combo = c;
		typing = string.Empty;
		if (this.Picked != null)
		{
			this.Picked(c);
		}
		FindForm().ActiveControl = null;
		Invalidate();
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys data)
	{
		Keys keys = data & Keys.KeyCode;
		bool flag = (data & Keys.Control) != 0;
		bool flag2 = (data & Keys.Alt) != 0;
		bool flag3 = (data & Keys.Shift) != 0;
		if (keys == Keys.Tab || (flag2 && (keys == Keys.F4 || keys == Keys.Space)))
		{
			return base.ProcessCmdKey(ref msg, data);
		}
		if (keys == Keys.Escape && !flag && !flag2)
		{
			FindForm().ActiveControl = null;
			return true;
		}
		if (!flag && !flag2 && (keys == Keys.Back || keys == Keys.Delete))
		{
			Set(string.Empty);
			return true;
		}
		string str = ((!flag) ? string.Empty : "Ctrl+") + ((!flag2) ? string.Empty : "Alt+") + ((!flag3) ? string.Empty : "Shift+");
		if (keys == Keys.ControlKey || keys == Keys.ShiftKey || keys == Keys.Menu || keys == Keys.LWin || keys == Keys.RWin)
		{
			typing = str + "...";
		}
		else
		{
			if (flag || flag2 || (keys >= Keys.F1 && keys <= Keys.F24))
			{
				Set(str + HotkeyWindow.NameOf(keys));
				return true;
			}
			typing = "Add Alt or Ctrl";
		}
		Invalidate();
		return true;
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 257 || m.Msg == 261)
		{
			if (typing.EndsWith("..."))
			{
				typing = string.Empty;
				Invalidate();
			}
			if (m.Msg == 261)
			{
				return;
			}
		}
		base.WndProc(ref m);
	}

	static KeyBox()
	{
		KeyBox.Listening = delegate
		{
		};
	}
}

internal class Slider : Ui
{
	private readonly int min;

	private readonly int max;

	private int value;

	private int Track
	{
		get
		{
			return base.Width - Gfx.S(62);
		}
	}

	public event Action<int> Changed;

	public Slider(int min, int max, int value, string name)
	{
		this.min = min;
		this.max = max;
		this.value = Math.Max(min, Math.Min(max, value));
		base.AccessibleName = name;
		base.AccessibleRole = AccessibleRole.Slider;
		Font = Gfx.Font_(13, false);
		base.Size = new Size(Gfx.S(270), Gfx.S(30));
	}

	private void Set(int v)
	{
		v = Math.Max(min, Math.Min(max, v));
		if (v != value)
		{
			value = v;
			Invalidate();
			if (this.Changed != null)
			{
				this.Changed(v);
			}
		}
	}

	private void Follow(int x)
	{
		int num = Gfx.S(8);
		Set(min + (int)Math.Round((double)(x - num) * (double)(max - min) / (double)(Track - 2 * num)));
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.X <= Track)
		{
			Follow(e.X);
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		if (Down)
		{
			Follow(e.X);
		}
	}

	protected override bool IsInputKey(Keys k)
	{
		return k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Left)
		{
			Set(value - 1);
		}
		else if (e.KeyCode == Keys.Right)
		{
			Set(value + 1);
		}
		else
		{
			base.OnKeyDown(e);
		}
	}

	protected override void Draw(Graphics g)
	{
		int num = Gfx.S(8);
		int num2 = base.Height / 2;
		int num3 = Gfx.S(4);
		float num4 = (float)num + (float)(value - min) * (float)(Track - 2 * num) / (float)(max - min);
		using (GraphicsPath path = Gfx.Round(new RectangleF(num, (float)num2 - (float)num3 / 2f, Track - 2 * num, num3), (float)num3 / 2f))
		{
			using (SolidBrush brush = new SolidBrush(Gfx.Line))
			{
				g.FillPath(brush, path);
			}
		}
		if (num4 > (float)(num + num3))
		{
			using (GraphicsPath path2 = Gfx.Round(new RectangleF(num, (float)num2 - (float)num3 / 2f, num4 - (float)num, num3), (float)num3 / 2f))
			{
				using (SolidBrush brush2 = new SolidBrush(Gfx.Accent))
				{
					g.FillPath(brush2, path2);
				}
			}
		}
		using (SolidBrush brush3 = new SolidBrush((!Hot && !Focused && !Down) ? Gfx.Text : Color.White))
		{
			g.FillEllipse(brush3, num4 - (float)num + 1f, num2 - num + 1, 2 * num - 2, 2 * num - 2);
		}
		TextRenderer.DrawText(g, value + " px", Font, new Rectangle(Track, 0, base.Width - Track, base.Height), Gfx.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
	}
}

internal class Picker : Ui
{
	private readonly string[] values;

	private readonly string[] labels;

	private int index;

	public event Action<string> Changed;

	public Picker(string[] values, string[] labels, string current, string name)
	{
		this.values = values;
		this.labels = labels;
		index = Math.Max(0, Array.IndexOf(values, current));
		base.AccessibleName = name;
		base.AccessibleRole = AccessibleRole.ComboBox;
		Font = Gfx.Font_(13, false);
		base.Size = new Size(Gfx.S(270), Gfx.S(30));
	}

	protected override void OnClick(EventArgs e)
	{
		base.OnClick(e);
		DarkMenu darkMenu = new DarkMenu();
		darkMenu.MinimumSize = new Size(base.Width, 0);
		DarkMenu darkMenu2 = darkMenu;
		for (int j = 0; j < values.Length; j++)
		{
			int i = j;
			darkMenu2.Items.Add(new ToolStripMenuItem(labels[j], null, delegate
			{
				index = i;
				Invalidate();
				if (this.Changed != null)
				{
					this.Changed(values[i]);
				}
			})
			{
				Checked = (j == index)
			});
		}
		darkMenu2.Show(this, 0, base.Height + Gfx.S(4));
	}

	protected override void Draw(Graphics g)
	{
		Gfx.Box(g, base.ClientRectangle, 7, Gfx.Field, base.Edge);
		TextRenderer.DrawText(g, labels[index], Font, new Rectangle(Gfx.S(8), 0, base.Width - Gfx.S(34), base.Height), Gfx.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
		float num = base.Width - Gfx.S(17);
		float num2 = (float)base.Height / 2f;
		float num3 = Gfx.S(4);
		using (Pen pen = new Pen(Gfx.Dim, 1.6f * Gfx.Zoom))
		{
			g.DrawLines(pen, new PointF[3]
			{
				new PointF(num - num3, num2 - num3 / 2f),
				new PointF(num, num2 + num3 / 2f),
				new PointF(num + num3, num2 - num3 / 2f)
			});
		}
	}
}

internal class DarkMenu : ContextMenuStrip
{
	private class Colors_ : ProfessionalColorTable
	{
		public override Color ToolStripDropDownBackground
		{
			get
			{
				return Gfx.Card;
			}
		}

		public override Color MenuBorder
		{
			get
			{
				return Gfx.Line;
			}
		}

		public override Color MenuItemBorder
		{
			get
			{
				return Gfx.Line;
			}
		}

		public override Color MenuItemSelected
		{
			get
			{
				return Gfx.Line;
			}
		}

		public override Color ImageMarginGradientBegin
		{
			get
			{
				return Gfx.Card;
			}
		}

		public override Color ImageMarginGradientMiddle
		{
			get
			{
				return Gfx.Card;
			}
		}

		public override Color ImageMarginGradientEnd
		{
			get
			{
				return Gfx.Card;
			}
		}

		public override Color CheckBackground
		{
			get
			{
				return Gfx.Accent;
			}
		}

		public override Color CheckSelectedBackground
		{
			get
			{
				return Gfx.Accent;
			}
		}

		public override Color ButtonSelectedBorder
		{
			get
			{
				return Gfx.Accent;
			}
		}

		public override Color SeparatorDark
		{
			get
			{
				return Gfx.Line;
			}
		}

		public override Color SeparatorLight
		{
			get
			{
				return Gfx.Card;
			}
		}
	}

	public DarkMenu()
	{
		base.Renderer = new ToolStripProfessionalRenderer(new Colors_())
		{
			RoundedEdges = false
		};
		base.BackColor = Gfx.Card;
		base.ForeColor = Gfx.Text;
		Font = Gfx.Font_(13, false);
		base.ImageScalingSize = new Size(Gfx.S(18), Gfx.S(18));
		base.Closed += delegate
		{
			if (base.IsHandleCreated)
			{
				BeginInvoke(new Action(base.Dispose));
			}
		};
	}

	protected override void OnItemAdded(ToolStripItemEventArgs e)
	{
		base.OnItemAdded(e);
		e.Item.ForeColor = ((!e.Item.Enabled) ? Gfx.Dim : Gfx.Text);
	}
}

internal class CardPanel : Panel
{
	public CardPanel()
	{
		DoubleBuffered = true;
		BackColor = Gfx.Card;
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		e.Graphics.Clear(Gfx.Base);
		Gfx.Box(e.Graphics, base.ClientRectangle, 10, Gfx.Card, Color.Empty);
	}
}

internal class SettingsWindow : Form
{
	private static readonly string[][] Known;

	private readonly Manager manager;

	private readonly Panel body;

	private readonly Panel page;

	private readonly Label status;

	private readonly PushButton save;

	private readonly PushButton close;

	private readonly Timer refresh;

	private readonly Dictionary<AppDef, Label> openLabels;

	private Settings draft;

	private string saved;

	private bool startUp;

	private int shown;

	public SettingsWindow(Manager manager)
	{
		body = new Panel
		{
			AutoScroll = true,
			BackColor = Gfx.Base
		};
		page = new Panel
		{
			BackColor = Gfx.Base
		};
		status = new Label
		{
			AutoSize = false,
			TextAlign = ContentAlignment.MiddleLeft,
			BackColor = Gfx.Base
		};
		refresh = new Timer
		{
			Interval = 1000
		};
		openLabels = new Dictionary<AppDef, Label>();
		this.manager = manager;
		Mon mon = Mon.Of(new Rectangle(Cursor.Position, new Size(1, 1)));
		Gfx.Zoom = Native.ScaleAt(new Point(mon.Bounds.X + 1, mon.Bounds.Y + 1));
		save = new PushButton("Save", true);
		close = new PushButton("Close", false);
		Text = "Sliver settings";
		base.Icon = Manager.MakeIcon();
		base.AutoScaleMode = AutoScaleMode.None;
		BackColor = Gfx.Base;
		ForeColor = Gfx.Text;
		Font = Gfx.Font_(13, false);
		base.FormBorderStyle = FormBorderStyle.FixedSingle;
		base.MaximizeBox = false;
		base.StartPosition = FormStartPosition.Manual;
		base.KeyPreview = true;
		body.Controls.Add(page);
		base.Controls.AddRange(new Control[4]
		{
			body,
			status,
			close,
			save
		});
		save.Click += delegate
		{
			SaveNow();
		};
		close.Click += delegate
		{
			Close();
		};
		refresh.Tick += delegate
		{
			ShowOpen();
		};
		KeyBox.Listening += manager.HoldKeys;
		LoadDraft();
		Rectangle workingArea = mon.WorkingArea;
		Fit(workingArea.Height - S(80));
		base.Location = new Point(workingArea.X + (workingArea.Width - base.Width) / 2, workingArea.Y + Math.Max(0, (workingArea.Height - base.Height) / 2));
	}

	private static int S(int px)
	{
		return Gfx.S(px);
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		Native.DarkTitleBar(base.Handle);
		Native.DarkScrollBar(body.Handle);
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		base.ActiveControl = null;
		refresh.Start();
	}

	protected override void Dispose(bool all)
	{
		if (all)
		{
			refresh.Dispose();
			KeyBox.Listening -= manager.HoldKeys;
			manager.HoldKeys(false);
		}
		base.Dispose(all);
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys data)
	{
		if (data == (Keys.A | Keys.Control | Keys.Menu))
		{
			SaveNow();
			return true;
		}
		return base.ProcessCmdKey(ref msg, data);
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		base.OnFormClosing(e);
		if (e.CloseReason != CloseReason.UserClosing || !Dirty)
		{
			return;
		}
		switch (MessageBox.Show(this, "Save your changes first?", "Sliver", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
		{
		default:
			return;
		case DialogResult.Yes:
			if (SaveNow())
			{
				return;
			}
			break;
		case DialogResult.Cancel:
			break;
		}
		e.Cancel = true;
	}

	private string editing;   // the layout this window is showing

	private void Edit(string layout)
	{
		if (layout == editing || (Dirty && !SaveNow())) return;
		editing = layout;
		shown = 0;
		LoadDraft();
		Later();
	}

	// A layout key was pressed. Follow along unless there's something unsaved.
	public void LayoutChanged()
	{
		if (!Dirty) Edit(Settings.Current());
	}

	private void LoadDraft()
	{
		draft = Settings.Load(editing ?? (editing = Settings.Current()));
		saved = draft.ToText();
		startUp = Manager.StartsWithWindows;
		BuildPage();
		Changed();
	}

	private void Changed()
	{
		bool dirty = Dirty;
		save.Enabled = dirty;
		Say((!dirty) ? string.Empty : "Not saved yet", Gfx.Dim);
	}

	private void Say(string text, Color c)
	{
		status.Text = text;
		status.ForeColor = c;
	}

	private void Fit(int most)
	{
		int num = S(64);
		int num2 = S(640);
		int num3 = Math.Min(page.Height + num, most);
		bool flag = num3 < page.Height + num;
		base.ClientSize = new Size(num2 + (flag ? SystemInformation.VerticalScrollBarWidth : 0), num3);
		body.Bounds = new Rectangle(0, 0, base.ClientSize.Width, num3 - num);
		int y = num3 - num + S(14);
		int num4 = base.ClientSize.Width - S(24);
		save.Bounds = new Rectangle(num4 - S(96), y, S(96), S(36));
		close.Bounds = new Rectangle(num4 - S(194), y, S(88), S(36));
		status.Bounds = new Rectangle(S(24), y, close.Left - S(32), S(36));
	}

	private void Rebuild()
	{
		Point autoScrollPosition = body.AutoScrollPosition;
		BuildPage();
		Rectangle workingArea = Mon.Of(base.Bounds).WorkingArea;
		Fit(workingArea.Height - S(80));
		if (base.Bottom > workingArea.Bottom)
		{
			base.Top = Math.Max(workingArea.Top, workingArea.Bottom - base.Height);
		}
		body.AutoScrollPosition = new Point(0, -autoScrollPosition.Y);
		Changed();
	}

	private void BuildPage()
	{
		page.SuspendLayout();
		Control[] array = page.Controls.Cast<Control>().ToArray();
		foreach (Control control in array)
		{
			control.Dispose();
		}
		page.Controls.Clear();
		openLabels.Clear();
		draft.AssignScreens();
		shown = Math.Max(0, Math.Min(shown, draft.Stacks.Count - 1));
		int num = S(24);
		int num2 = S(592);
		int num3 = S(20);
		int num4 = num;
		List<string> layouts = Settings.Layouts();
		if (layouts.Count > 0)
		{
			int wide = (num2 - S(8) * (layouts.Count - 1)) / layouts.Count;
			foreach (string layout in layouts)
			{
				string name = layout;
				PushButton b = new PushButton(Settings.Label(name), name == editing) { Bounds = new Rectangle(num4, num3, wide, S(34)) };
				b.Click += delegate { Edit(name); };
				page.Controls.Add(b);
				num4 += wide + S(8);
			}
			num3 += S(50);
			Put(page, "Zones in this layout", num, num3, num2, 13, false, Gfx.Dim);
			num3 += S(26);
			num4 = num;
		}
		for (int k = 0; k <= draft.Stacks.Count; k++)
		{
			int i = k;
			bool add = k == draft.Stacks.Count;
			if (add && k >= 8) break;
			if (k > 0 && k % 4 == 0) { num4 = num; num3 += S(42); }
			PushButton b = new PushButton(add ? "+  Zone" : TitleOf(draft.Stacks[k]), k == shown) { Bounds = new Rectangle(num4, num3, S(142), S(34)) };
			b.Click += delegate
			{
				if (add) { AddStack(); return; }
				shown = i;
				Later();
			};
			page.Controls.Add(b);
			num4 += S(150);
		}
		num3 = MonitorPage(draft.Stacks[shown], num, num3 + S(50), num2);
		Put(page, "Look and startup", num, num3, num2, 17, true, Gfx.Text);
		num3 += S(34);
		Slider slider = new Slider(10, 40, draft.TabWidth, "Strip width");
		slider.Changed += delegate(int v)
		{
			draft.TabWidth = v;
			Changed();
		};
		Toggle start = new Toggle(startUp, "Start with Windows");
		start.Changed += delegate
		{
			startUp = start.On;
			Changed();
		};
		Toggle bar = new Toggle(draft.UseTaskbar, "Always use the taskbar's space");
		bar.Changed += delegate
		{
			draft.UseTaskbar = bar.On;
			Changed();
		};
		CardPanel cardPanel = new CardPanel();
		cardPanel.Bounds = new Rectangle(num, num3, num2, S(144));
		CardPanel cardPanel2 = cardPanel;
		Option(cardPanel2, "Strip width", slider, 0, 0, num2);
		Option(cardPanel2, "Always use the taskbar's space", bar, 0, 1, num2);
		Option(cardPanel2, "Start with Windows", start, 0, 2, num2);
		page.Controls.Add(cardPanel2);
		page.Bounds = new Rectangle(0, page.Top, S(640), num3 + cardPanel2.Height + S(12));
		page.ResumeLayout();
		ShowOpen();
	}

	private static void Option(Control card, string name, Control c, int x, int row, int wide)
	{
		int num = S(6) + row * S(44);
		Put(card, name, x + S(16), num + S(12), wide - S(48) - c.Width, 13, false, Gfx.Text);
		c.Location = new Point(x + wide - S(16) - c.Width, num + (S(44) - c.Height) / 2);
		card.Controls.Add(c);
		c.BringToFront();
	}

	private static string TitleOf(Stack s)
	{
		if (s.Mon == null) return "No monitor";
		string where = Settings.Describe(s.Mon);
		return s.Share == Stack.Whole ? where : where.Split(' ')[0] + ", " + NameOf(s.Share).ToLowerInvariant();
	}

	private static readonly string[] ZoneNames = { "Whole monitor", "Left half", "Right half", "Left 60%", "Right 40%", "Left 40%", "Right 60%", "Left 2/3", "Right 1/3", "Left 1/3", "Right 2/3", "Top half", "Bottom half" };

	private static readonly string[] ZoneShares = { "0 0 100 100", "0 0 50 100", "50 0 50 100", "0 0 60 100", "60 0 40 100", "0 0 40 100", "40 0 60 100", "0 0 67 100", "67 0 33 100", "0 0 33 100", "33 0 67 100", "0 0 100 50", "0 50 100 50" };

	private static string TextOf(Rectangle r) { return r.X + " " + r.Y + " " + r.Width + " " + r.Height; }

	private static string NameOf(Rectangle share)
	{
		int i = Array.IndexOf(ZoneShares, TextOf(share));
		return i < 0 ? share.Width + "% x " + share.Height + "%" : ZoneNames[i];
	}

	private int MonitorPage(Stack s, int left, int y, int wide)
	{
		Mon[] source = (from x in Mon.All()
			orderby x.Bounds.Left
			select x).ToArray();
		string[] values = new string[1]
		{
			"auto"
		}.Concat(source.Select((Mon x) => (source.Count(z => z.Role == x.Role) == 1) ? x.Role : x.DeviceName)).ToArray();
		string[] labels = new string[1]
		{
			"Automatic"
		}.Concat(source.Select(Settings.Describe)).ToArray();
		Picker picker = new Picker(values, labels, (s.Mon == null || s.Monitor == "auto") ? s.Monitor : (values.Contains(s.Mon.Role) ? s.Mon.Role : s.Mon.DeviceName), "Which monitor");
		picker.Size = new Size(S(150), S(30));
		Picker picker2 = picker;
		picker2.Changed += delegate(string v)
		{
			s.Monitor = v;
			Later();
		};
		picker = new Picker(new string[2]
		{
			"left",
			"right"
		}, new string[2]
		{
			"Left edge",
			"Right edge"
		}, (!s.Right) ? "left" : "right", "Which side the strip is on");
		picker.Size = new Size(S(150), S(30));
		Picker picker3 = picker;
		picker3.Changed += delegate(string v)
		{
			s.Right = (v == "right");
			Changed();
		};
		KeyBox keyBox = new KeyBox(s.Next, "Hotkey for the next app");
		keyBox.Size = new Size(S(120), S(30));
		KeyBox keyBox2 = keyBox;
		keyBox2.Picked += delegate(string k)
		{
			s.Next = k;
			Changed();
		};
		keyBox = new KeyBox(s.NextSpace, "Hotkey for the next workspace");
		keyBox.Size = new Size(S(120), S(30));
		KeyBox keyBox3 = keyBox;
		keyBox3.Picked += delegate(string k)
		{
			s.NextSpace = k;
			Changed();
		};
		string[] shares = ZoneShares, names = ZoneNames;
		if (Array.IndexOf(shares, TextOf(s.Share)) < 0)
		{
			shares = shares.Concat(new[] { TextOf(s.Share) }).ToArray();
			names = names.Concat(new[] { NameOf(s.Share) }).ToArray();
		}
		Picker part = new Picker(shares, names, TextOf(s.Share), "Which part of the monitor") { Size = new Size(S(150), S(30)) };
		part.Changed += delegate(string v)
		{
			int[] p = v.Split(' ').Select(int.Parse).ToArray();
			s.Share = new Rectangle(p[0], p[1], p[2], p[3]);
			Later();
		};
		CardPanel cardPanel = new CardPanel();
		cardPanel.Bounds = new Rectangle(left, y, wide, S(144));
		CardPanel cardPanel2 = cardPanel;
		int num = wide / 2;
		Option(cardPanel2, "Monitor", picker2, 0, 0, num);
		Option(cardPanel2, "Part of it", part, 0, 1, num);
		Option(cardPanel2, "Strip side", picker3, 0, 2, num);
		Option(cardPanel2, "Next app", keyBox2, num, 0, num);
		Option(cardPanel2, "Next workspace", keyBox3, num, 1, num);
		page.Controls.Add(cardPanel2);
		y += cardPanel2.Height + S(20);
		foreach (Space space in s.Spaces)
		{
			y = SpaceSection(space, left, y, wide);
		}
		PushButton pushButton = new PushButton("+  Add a workspace", false);
		pushButton.Bounds = new Rectangle(left, y, S(170), S(34));
		PushButton pushButton2 = pushButton;
		pushButton2.Click += delegate
		{
			string name = new string[4]
			{
				"Work",
				"Games",
				"Web",
				"Music"
			}.FirstOrDefault((string n) => !s.Spaces.Any((Space w) => w.Name == n)) ?? ("Workspace " + (s.Spaces.Count + 1));
			s.Spaces.Add(new Space
			{
				Name = name,
				Stack = s
			});
			Later();
		};
		page.Controls.Add(pushButton2);
		if (draft.Stacks.Count > 1)
		{
			pushButton = new PushButton("Remove this zone", false);
			pushButton.Bounds = new Rectangle(left + wide - S(170), y, S(170), S(34));
			PushButton pushButton3 = pushButton;
			pushButton3.Click += delegate
			{
				if (Sure(s.Apps.Count(), "this zone"))
				{
					draft.Stacks.Remove(s);
					Later();
				}
			};
			page.Controls.Add(pushButton3);
		}
		return y + S(58);
	}

	private int SpaceSection(Space w, int left, int y, int wide)
	{
		TextBox name = new TextBox
		{
			Text = w.Name,
			BorderStyle = BorderStyle.None,
			BackColor = Gfx.Base,
			ForeColor = Gfx.Text,
			Font = Gfx.Font_(17, true),
			MaxLength = 20,
			AccessibleName = "Workspace name",
			Bounds = new Rectangle(left + S(2), y, S(260), S(24))
		};
		name.TextChanged += delegate
		{
			w.Name = name.Text;
			Changed();
		};
		name.Enter += delegate
		{
			name.BackColor = Gfx.Field;
		};
		name.Leave += delegate
		{
			name.BackColor = Gfx.Base;
		};
		page.Controls.Add(name);
		if (w.Stack.Spaces.Count > 1)
		{
			GlyphButton glyphButton = new GlyphButton('x', "Remove workspace " + w.Name);
			glyphButton.Location = new Point(left + wide - S(44), y - S(2));
			GlyphButton glyphButton2 = glyphButton;
			glyphButton2.Click += delegate
			{
				if (Sure(w.Apps.Count, "the " + w.Name + " workspace"))
				{
					w.Stack.Spaces.Remove(w);
					Later();
				}
			};
			page.Controls.Add(glyphButton2);
		}
		y += S(34);
		foreach (AppDef app in w.Apps)
		{
			page.Controls.Add(Row(app, new Rectangle(left, y, wide, S(52))));
			y += S(57);
		}
		if (w.Apps.Count == 0)
		{
			Put(page, "Empty for now. Open the apps you want here, then add them.", left, y - S(2), wide, 13, false, Gfx.Dim);
			y += S(28);
		}
		PushButton add = new PushButton("+  Add an app", false)
		{
			Bounds = new Rectangle(left, y, S(140), S(34))
		};
		add.Click += delegate
		{
			AddMenu(add, w);
		};
		page.Controls.Add(add);
		return y + S(54);
	}

	private bool Sure(int apps, string what)
	{
		return apps == 0 || MessageBox.Show(this, "Remove " + what + " and its " + apps + ((apps != 1) ? " apps" : " app") + " from Sliver?\n\nThe apps themselves aren't touched.", "Sliver", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
	}

	private void AddStack()
	{
		Mon mon = Mon.All().OrderBy(x => x.Primary ? 1 : 0).FirstOrDefault(x => !draft.Stacks.Any(y => y.Mon != null && y.Mon.DeviceName == x.DeviceName)) ?? draft.Stacks[shown].Mon;
		if (mon != null)
		{
			Stack stack = new Stack();
			stack.All = draft;
			stack.Monitor = Mon.All().Count(x => x.Role == mon.Role) == 1 ? mon.Role : mon.DeviceName;
			if (draft.Stacks.Any(y => y.Mon != null && y.Mon.DeviceName == mon.DeviceName)) stack.Share = new Rectangle(50, 0, 50, 100);
			stack.Next = draft.FreeKey("Alt+Q", "Alt+W", "Alt+E");
			stack.NextSpace = draft.FreeKey("Alt+A", "Alt+S", "Alt+D");
			Stack stack2 = stack;
			stack2.Spaces.Add(new Space
			{
				Stack = stack2
			});
			draft.Stacks.Add(stack2);
			shown = draft.Stacks.Count - 1;
			Later();
		}
	}

	private Control Row(AppDef a, Rectangle at)
	{
		List<Space> spaces = a.Stack.Spaces;
		bool flag = a.Space == spaces[0] && a.Space.Apps[0] == a;
		bool flag2 = a.Space == spaces[spaces.Count - 1] && a.Space.Apps[a.Space.Apps.Count - 1] == a;
		CardPanel cardPanel = new CardPanel();
		cardPanel.Bounds = at;
		CardPanel cardPanel2 = cardPanel;
		int num = at.Height / 2;
		Toggle on = new Toggle(a.On, a.Name + " on or off");
		ColorDot colorDot = new ColorDot(a.Color);
		TextBox field = new TextBox
		{
			Text = a.Name,
			BorderStyle = BorderStyle.None,
			BackColor = Gfx.Card,
			ForeColor = Gfx.Text,
			Font = Gfx.Font_(14, true),
			MaxLength = 30,
			AccessibleName = "Name"
		};
		KeyBox keyBox = new KeyBox(a.Hotkey, "Hotkey for " + a.Name);
		GlyphButton glyphButton = new GlyphButton('u', "Move " + a.Name + " up");
		glyphButton.Enabled = !flag;
		GlyphButton glyphButton2 = glyphButton;
		glyphButton = new GlyphButton('d', "Move " + a.Name + " down");
		glyphButton.Enabled = !flag2;
		GlyphButton glyphButton3 = glyphButton;
		GlyphButton glyphButton4 = new GlyphButton('x', "Remove " + a.Name);
		on.Location = new Point(S(16), num - on.Height / 2);
		colorDot.Location = new Point(S(68), num - colorDot.Height / 2);
		field.Bounds = new Rectangle(S(106), S(7), S(200), S(20));
		openLabels[a] = Put(cardPanel2, string.Empty, S(103), S(28), S(200), 12, false, Gfx.Dim);
		keyBox.Location = new Point(S(326), num - keyBox.Height / 2);
		glyphButton2.Location = new Point(S(474), num - glyphButton2.Height / 2);
		glyphButton3.Location = new Point(S(504), num - glyphButton3.Height / 2);
		glyphButton4.Location = new Point(S(548), num - glyphButton4.Height / 2);
		on.Changed += delegate
		{
			a.On = on.On;
			Changed();
			ShowOpen();
		};
		colorDot.Picked += delegate(Color c)
		{
			a.Color = c;
			Changed();
		};
		field.TextChanged += delegate
		{
			a.Name = field.Text;
			Changed();
		};
		field.Enter += delegate
		{
			field.BackColor = Gfx.Field;
		};
		field.Leave += delegate
		{
			field.BackColor = Gfx.Card;
		};
		keyBox.Picked += delegate(string k)
		{
			a.Hotkey = k;
			Changed();
		};
		glyphButton2.Click += delegate
		{
			Move_(a, -1);
		};
		glyphButton3.Click += delegate
		{
			Move_(a, 1);
		};
		glyphButton4.Click += delegate
		{
			a.Space.Apps.Remove(a);
			Later();
		};
		cardPanel2.Controls.AddRange(new Control[7]
		{
			on,
			colorDot,
			field,
			keyBox,
			glyphButton2,
			glyphButton3,
			glyphButton4
		});
		return cardPanel2;
	}

	private void Move_(AppDef a, int by)
	{
		Space space = a.Space;
		int num = space.Apps.IndexOf(a) + by;
		if (num < 0 || num >= space.Apps.Count)
		{
			int num2 = space.Stack.Spaces.IndexOf(space) + by;
			if (num2 < 0 || num2 >= space.Stack.Spaces.Count)
			{
				return;
			}
			space.Apps.Remove(a);
			a.Space = space.Stack.Spaces[num2];
			a.Space.Apps.Insert((by < 0) ? a.Space.Apps.Count : 0, a);
		}
		else
		{
			space.Apps.Remove(a);
			space.Apps.Insert(num, a);
		}
		Later();
	}

	private void Later()
	{
		BeginInvoke(new Action(Rebuild));
	}

	private void ShowOpen()
	{
		Dictionary<AppDef, bool> dictionary = OpenNow();
		foreach (KeyValuePair<AppDef, Label> openLabel in openLabels)
		{
			string text = (!openLabel.Key.On) ? "Off" : ((!dictionary[openLabel.Key]) ? "Not open" : "Open now");
			if (openLabel.Value.Text != text)
			{
				openLabel.Value.Text = text;
				openLabel.Value.ForeColor = ((!(text == "Open now")) ? Gfx.Dim : Gfx.Good);
			}
		}
	}

	private Dictionary<AppDef, bool> OpenNow()
	{
		HashSet<AppDef> hits = new HashSet<AppDef>();
		using (List<KeyValuePair<System.IntPtr, string>>.Enumerator enumerator = OpenWindows().GetEnumerator())
		{
			while (enumerator.MoveNext())
			{
				AppDef appDef = Settings.Owner(process: enumerator.Current.Value, apps: draft.Apps);
				if (appDef != null)
				{
					hits.Add(appDef);
				}
			}
		}
		return draft.Apps.ToDictionary((AppDef a) => a, (AppDef a) => hits.Contains(a));
	}

	private static List<KeyValuePair<IntPtr, string>> OpenWindows()
	{
		Dictionary<int, string> names = Manager.ProcessNames();
		List<KeyValuePair<IntPtr, string>> list = new List<KeyValuePair<IntPtr, string>>();
		Native.EnumWindows(delegate(IntPtr h, IntPtr l)
		{
			string i = default(string);
			if (Native.IsMainWindow(h) && !Native.CoversMonitor(h) && names.TryGetValue(Native.PidOf(h), out i) && !list.Any((KeyValuePair<IntPtr, string> w) => w.Value == i))
			{
				list.Add(new KeyValuePair<IntPtr, string>(h, i));
			}
			return true;
		}, IntPtr.Zero);
		return list;
	}

	private static AppDef Describe(string process)
	{
		string[] array = Known.FirstOrDefault((string[] x) => x.Skip(1).Any((string m) => Settings.Owner(new AppDef[1]
		{
			new AppDef
			{
				Matches = new string[1]
				{
					m
				}
			}
		}, process) != null));
		AppDef appDef;
		if (array != null)
		{
			appDef = new AppDef();
			appDef.Name = array[0];
			appDef.Matches = array.Skip(1).ToArray();
			return appDef;
		}
		appDef = new AppDef();
		appDef.Name = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(process.Replace('_', ' '));
		appDef.Matches = new string[1]
		{
			process
		};
		return appDef;
	}

	private void AddApp(AppDef a, Space to)
	{
		AppDef appDef = Settings.Owner(draft.Apps, a.Matches[0]);
		if (appDef != null)
		{
			Say(appDef.Name + " is already in " + appDef.Space.Name + ".", Gfx.Bad);
			return;
		}
		a.Color = Gfx.Palette.FirstOrDefault((Color c) => !draft.Apps.Any((AppDef x) => x.Color.ToArgb() == c.ToArgb()));
		if (a.Color == Color.Empty)
		{
			a.Color = Gfx.Palette[draft.Apps.Count() % Gfx.Palette.Length];
		}
		a.Hotkey = draft.FreeKey((from i in Enumerable.Range(1, 9)
			select "Alt+" + i).ToArray());
		a.Space = to;
		to.Apps.Add(a);
		Later();
	}

	private bool SaveNow()
	{
		if (!Dirty)
		{
			return true;
		}
		var list = (from a in draft.Apps
			where a.On
			select new
			{
				Name = a.Name,
				Key = AppDef.InOrder(a.Hotkey) ? string.Empty : a.Hotkey
			}).ToList();
		list.AddRange(draft.Stacks.Select((Stack x) => new
		{
			Name = TitleOf(x) + " Next app",
			Key = x.Next
		}));
		list.AddRange(from x in draft.Stacks
			where x.Spaces.Count > 1
			select new
			{
				Name = TitleOf(x) + " Next workspace",
				Key = x.NextSpace
			});
		var grouping = (from u in list
			where u.Key != string.Empty
			group u by u.Key).FirstOrDefault(g => g.Count() > 1);
		if (grouping != null)
		{
			Say(grouping.ElementAt(0).Name + " and " + grouping.ElementAt(1).Name + " both use " + grouping.Key + ".", Gfx.Bad);
			return false;
		}
		draft.AssignScreens();
		Stack over = draft.Stacks.FirstOrDefault(x => x.Mon != null && draft.Stacks.Any(z => z != x && z.Mon != null && z.Mon.DeviceName == x.Mon.DeviceName && z.Share.IntersectsWith(x.Share)));
		if (over != null)
		{
			Say("Two zones on the " + Settings.Describe(over.Mon).ToLowerInvariant() + " overlap.", Gfx.Bad);
			return false;
		}
		try
		{
			if (startUp != Manager.StartsWithWindows)
			{
				Manager.StartsWithWindows = startUp;
			}
			manager.HoldKeys(false);
			manager.Apply(draft);
		}
		catch (Exception ex)
		{
			Settings.Log(ex.ToString());
			Say("Couldn't save: " + ex.Message, Gfx.Bad);
			return false;
		}
		saved = draft.ToText();
		Changed();
		if (manager.Taken.Count > 0)
		{
			Say("Saved, but " + string.Join(" and ", manager.Taken.ToArray()) + ((manager.Taken.Count <= 1) ? " is" : " are") + " taken by another program.", Gfx.Palette[2]);
		}
		else
		{
			Say("Saved", Gfx.Good);
		}
		return true;
	}

	private static Label Put(Control on, string text, int x, int y, int w, int px, bool strong, Color c)
	{
		Label label = new Label();
		label.Text = text;
		label.AutoSize = false;
		label.Bounds = new Rectangle(x, y, w, S(px + 9));
		label.Font = Gfx.Font_(px, strong);
		label.ForeColor = c;
		label.BackColor = on.BackColor;
		label.UseMnemonic = false;
		Label label2 = label;
		on.Controls.Add(label2);
		return label2;
	}

	static SettingsWindow()
	{
		Known = new string[21][]
		{
			new string[3]
			{
				"Teams",
				"ms-teams",
				"teams"
			},
			new string[3]
			{
				"Outlook",
				"outlook",
				"olk"
			},
			new string[2]
			{
				"Excel",
				"excel"
			},
			new string[2]
			{
				"Word",
				"winword"
			},
			new string[2]
			{
				"PowerPoint",
				"powerpnt"
			},
			new string[2]
			{
				"OneNote",
				"onenote"
			},
			new string[2]
			{
				"Edge",
				"msedge"
			},
			new string[2]
			{
				"Chrome",
				"chrome"
			},
			new string[2]
			{
				"Brave",
				"brave"
			},
			new string[2]
			{
				"Firefox",
				"firefox"
			},
			new string[2]
			{
				"File Explorer",
				"explorer"
			},
			new string[2]
			{
				"VS Code",
				"code"
			},
			new string[2]
			{
				"Terminal",
				"windowsterminal"
			},
			new string[3]
			{
				"ChatGPT",
				"chatgpt",
				"codex"
			},
			new string[2]
			{
				"Claude",
				"claude"
			},
			new string[2]
			{
				"T3 Code",
				"t3 code"
			},
			new string[2]
			{
				"Slack",
				"slack"
			},
			new string[2]
			{
				"Discord",
				"discord"
			},
			new string[3]
			{
				"Steam",
				"steam",
				"steamwebhelper"
			},
			new string[2]
			{
				"Spotify",
				"spotify"
			},
			new string[2]
			{
				"Notepad",
				"notepad"
			}
		};
	}

	private bool Dirty
	{
		get
		{
			return draft.ToText() != saved || startUp != Manager.StartsWithWindows;
		}
	}

	private void AddMenu(Control under, Space to)
	{
		DarkMenu darkMenu = new DarkMenu();
		string[] skip = { "sliver", "applicationframehost", "textinputhost", "lockapp" };
		var list = OpenWindows().Where((KeyValuePair<IntPtr, string> w) => !skip.Contains(w.Value) && Settings.Owner(draft.Apps, w.Value) == null)
			.Select((KeyValuePair<IntPtr, string> w) => new { Hwnd = w.Key, Def = Describe(w.Value) })
			.GroupBy(x => x.Def.Name).Select(g => g.First()).OrderBy(x => x.Def.Name).ToList();
		darkMenu.Items.Add(new ToolStripMenuItem((list.Count <= 0) ? "No other apps are open right now." : "Open right now:") { Enabled = false });
		foreach (var item in list)
		{
			AppDef def = item.Def;
			darkMenu.Items.Add(new ToolStripMenuItem(def.Name, Native.IconOf(item.Hwnd, S(18)), delegate { AddApp(def, to); }));
		}
		darkMenu.Items.Add(new ToolStripSeparator());
		darkMenu.Items.Add(new ToolStripMenuItem("Find a program...", null, delegate
		{
			using (var pick = new OpenFileDialog { Title = "Pick the app's program file", Filter = "Programs (*.exe)|*.exe", CheckFileExists = true })
				if (pick.ShowDialog(this) == DialogResult.OK) AddApp(Describe(Path.GetFileNameWithoutExtension(pick.FileName).ToLowerInvariant()), to);
		}));
		darkMenu.Show(under, 0, under.Height + S(4));
	}
}

internal static class Native
{
	public struct RECT
	{
		public int L;

		public int T;

		public int R;

		public int B;

		public Rectangle Rect
		{
			get
			{
				return Rectangle.FromLTRB(L, T, R, B);
			}
		}
	}

	public delegate bool EnumProc(IntPtr h, IntPtr l);

	public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

	private struct MONITORINFO
	{
		public int Size;

		public RECT Monitor;

		public RECT Work;

		public int Flags;
	}

	public static readonly int OpenSettingsMessage = RegisterWindowMessage("Sliver.OpenSettings");

	public static readonly int LayoutMessage = RegisterWindowMessage("Sliver.UseLayout");

	public static readonly int ShowMessage = RegisterWindowMessage("Sliver.ShowApp");

	public static readonly int CueMessage = RegisterWindowMessage("Sliver.CueCard");

	[DllImport("user32")]
	public static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);

	public static readonly int HomeMessage = RegisterWindowMessage("Sliver.Home");

	[DllImport("kernel32")]
	private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

	[DllImport("kernel32")]
	private static extern bool CloseHandle(IntPtr h);

	[DllImport("kernel32", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int size);

	public static string PathOf(IntPtr h)
	{
		IntPtr p = OpenProcess(0x1000u, false, PidOf(h));
		if (p == IntPtr.Zero) return string.Empty;
		try
		{
			StringBuilder s = new StringBuilder(1024);
			int size = s.Capacity;
			return QueryFullProcessImageName(p, 0, s, ref size) ? s.ToString().ToLowerInvariant() : string.Empty;
		}
		finally { CloseHandle(p); }
	}

	// Same list as in Layouts.cs
	private static readonly string[] GameDirs = { "\\steamapps\\common\\", "\\epic games\\", "\\battlestate games\\", "\\call of duty", "\\riot games\\", "\\xboxgames\\", "\\delta force", "\\ea games\\", "\\gog games\\" };

	// The owner's own games come with a launcher window from the same folder, so for these the window itself has to look like a game
	private static readonly string[] OwnGames = { "\\county line", "\\county-line", "\\countyline", "\\bellwake" };

	// Test builds can run from any folder, so also go by the kind of window the game engines make
	private static readonly string[] Engines = { "UnityWndClass", "UnrealWindow", "SDL_app", "GLFW30", "Engine" };

	private static readonly string[] NotGames = { "crosshairx", "unrealeditor", "ue4editor", "unity", "blender", "epicgameslauncher", "steamwebhelper", "steam", "wallpaper32", "wallpaper64", "git", "node", "code", "cmd", "powershell", "windowsterminal", "conhost" };

	// Launchers sit in the same folders as the games
	private static readonly string[] NotGameWords = { "launcher", "crash", "setup", "install", "updat", "bootstrap", "riotclient", "eadesktop", "ealink", "overlay", "webhelper", "cefsubprocess" };

	public static bool IsGame(IntPtr h)
	{
		RECT r;
		if (!IsWindowVisible(h) || IsIconic(h) || GetWindow(h, 4u) != IntPtr.Zero || !GetWindowRect(h, out r) || r.Rect.Width < 640 || r.Rect.Height < 360) return false;
		int v;
		if ((GetWindowLong(h, -20) & 0x80) != 0 || (DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0) || !Mon.Of(r.Rect).Primary) return false;
		string path = PathOf(h), exe = Path.GetFileNameWithoutExtension(path);
		if (path == string.Empty || NotGames.Contains(exe) || NotGameWords.Any(exe.Contains)) return false;
		return GameDirs.Any(path.Contains) || Engines.Contains(ClassOf(h)) || (OwnGames.Any(path.Contains) && CoversMonitor(h));
	}

	// Windows only lets a program take the focus right after some input, so send an empty key press first.
	public static void Focus(IntPtr h)
	{
		keybd_event(232, 0, 0u, UIntPtr.Zero);
		keybd_event(232, 0, 2u, UIntPtr.Zero);
		SetForegroundWindow(h);
	}

	[DllImport("user32")]
	public static extern bool SetProcessDpiAwarenessContext(IntPtr c);

	[DllImport("user32")]
	public static extern bool SetProcessDPIAware();

	[DllImport("user32")]
	public static extern bool EnumWindows(EnumProc p, IntPtr l);

	[DllImport("user32")]
	public static extern bool IsWindow(IntPtr h);

	[DllImport("user32")]
	public static extern bool IsWindowVisible(IntPtr h);

	[DllImport("user32")]
	public static extern bool IsIconic(IntPtr h);

	[DllImport("user32")]
	public static extern bool IsZoomed(IntPtr h);

	[DllImport("user32")]
	public static extern bool IsHungAppWindow(IntPtr h);

	[DllImport("user32")]
	public static extern bool ShowWindow(IntPtr h, int cmd);

	[DllImport("user32")]
	public static extern bool SetForegroundWindow(IntPtr h);

	[DllImport("user32")]
	public static extern IntPtr GetForegroundWindow();

	[DllImport("user32")]
	public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);

	[DllImport("user32")]
	public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);

	[DllImport("user32")]
	public static extern bool UnregisterHotKey(IntPtr h, int id);

	[DllImport("user32")]
	public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc p, uint pid, uint tid, uint flags);

	[DllImport("user32")]
	public static extern bool UnhookWinEvent(IntPtr h);

	[DllImport("user32")]
	private static extern bool GetWindowRect(IntPtr h, out RECT r);

	[DllImport("user32")]
	private static extern IntPtr GetWindow(IntPtr h, uint cmd);

	[DllImport("user32")]
	private static extern int GetWindowLong(IntPtr h, int i);

	[DllImport("user32")]
	private static extern int GetWindowTextLength(IntPtr h);

	[DllImport("user32")]
	private static extern int GetClassName(IntPtr h, StringBuilder s, int max);

	[DllImport("user32")]
	private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);

	[DllImport("user32")]
	private static extern short GetAsyncKeyState(int vk);

	[DllImport("user32")]
	private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

	[DllImport("dwmapi")]
	private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

	[DllImport("dwmapi")]
	private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

	[DllImport("user32")]
	private static extern int RegisterWindowMessage(string s);

	[DllImport("user32")]
	public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

	[DllImport("user32")]
	public static extern bool AllowSetForegroundWindow(int pid);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(IntPtr h, StringBuilder s, int max);

	[DllImport("user32")]
	private static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int ms, out IntPtr result);

	[DllImport("user32", EntryPoint = "GetClassLongPtrW")]
	private static extern IntPtr GetClassLongPtr(IntPtr h, int i);

	[DllImport("shcore")]
	private static extern int GetDpiForMonitor(IntPtr mon, int type, out int x, out int y);

	[DllImport("user32")]
	private static extern IntPtr MonitorFromPoint(Point p, int flags);

	[DllImport("dwmapi")]
	private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

	[DllImport("uxtheme", CharSet = CharSet.Unicode)]
	private static extern int SetWindowTheme(IntPtr h, string app, string ids);

	public static Rectangle RectOf(IntPtr h)
	{
		RECT r;
		return (!GetWindowRect(h, out r)) ? Rectangle.Empty : r.Rect;
	}

	public static string TitleOf(IntPtr h)
	{
		StringBuilder stringBuilder = new StringBuilder(256);
		GetWindowText(h, stringBuilder, 256);
		return stringBuilder.ToString();
	}

	public static float ScaleAt(Point p)
	{
		try
		{
			int x;
			int y;
			if (GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out x, out y) == 0 && x > 0)
			{
				return (float)x / 96f;
			}
		}
		catch (Exception)
		{
		}
		return 1f;
	}

	public static void DarkTitleBar(IntPtr h)
	{
		int v = 1;
		try
		{
			DwmSetWindowAttribute(h, 20, ref v, 4);
		}
		catch (Exception)
		{
		}
	}

	public static void DarkScrollBar(IntPtr h)
	{
		try
		{
			SetWindowTheme(h, "DarkMode_Explorer", null);
		}
		catch (Exception)
		{
		}
	}

	[DllImport("user32")]
	private static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO i);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

	[DllImport("user32")]
	private static extern bool GetLayeredWindowAttributes(IntPtr h, out int key, out byte alpha, out int flags);

	public static Rectangle FreeArea(Rectangle mon, bool always)
	{
		MONITORINFO mONITORINFO = default(MONITORINFO);
		mONITORINFO.Size = Marshal.SizeOf(typeof(MONITORINFO));
		MONITORINFO i = mONITORINFO;
		if (!GetMonitorInfo(MonitorFromPoint(new Point(mon.X + mon.Width / 2, mon.Y + mon.Height / 2), 2), ref i))
		{
			return mon;
		}
		Rectangle rect = i.Work.Rect;
		if (rect == mon)
		{
			return mon;
		}
		string[] array = new string[2]
		{
			"Shell_TrayWnd",
			"Shell_SecondaryTrayWnd"
		};
		foreach (string cls in array)
		{
			IntPtr intPtr = IntPtr.Zero;
			while ((intPtr = FindWindowEx(IntPtr.Zero, intPtr, cls, null)) != IntPtr.Zero)
			{
				Rectangle rectangle = RectOf(intPtr);
				Rectangle rectangle2 = mon;
				rectangle2.Inflate(8, 8);
				if (rectangle2.IntersectsWith(rectangle))
				{
					return Reclaim(mon, rect, rectangle, always || Hidden(intPtr) || Peeking(mon, rectangle));
				}
			}
		}
		return (!always) ? rect : mon;
	}

	private static bool Hidden(IntPtr h)
	{
		int v;
		int key;
		byte alpha;
		int flags;
		return !IsWindowVisible(h) || (DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0) || (GetLayeredWindowAttributes(h, out key, out alpha, out flags) && (flags & 2) != 0 && alpha == 0);
	}

	private static bool Peeking(Rectangle mon, Rectangle bar)
	{
		Rectangle rectangle = Rectangle.Intersect(mon, bar);
		return Math.Min(rectangle.Width, rectangle.Height) <= 4;
	}

	public static Rectangle Reclaim(Rectangle mon, Rectangle work, Rectangle bar, bool gone)
	{
		if (!gone)
		{
			return work;
		}
		int left = work.Left;
		int top = work.Top;
		int right = work.Right;
		int bottom = work.Bottom;
		if (bar.Width >= bar.Height)
		{
			if (bar.Y + bar.Height / 2 > mon.Y + mon.Height / 2)
			{
				bottom = mon.Bottom;
			}
			else
			{
				top = mon.Top;
			}
		}
		else if (bar.X + bar.Width / 2 > mon.X + mon.Width / 2)
		{
			right = mon.Right;
		}
		else
		{
			left = mon.Left;
		}
		return Rectangle.FromLTRB(left, top, right, bottom);
	}

	public static Image IconOf(IntPtr h, int size)
	{
		IntPtr result = IntPtr.Zero;
		int[] array = new int[3]
		{
			1,
			2,
			0
		};
		foreach (int value in array)
		{
			if (result == IntPtr.Zero)
			{
				SendMessageTimeout(h, 127, new IntPtr(value), IntPtr.Zero, 2, 100, out result);
			}
		}
		try
		{
			if (result == IntPtr.Zero)
			{
				result = GetClassLongPtr(h, -14);
			}
			if (result == IntPtr.Zero)
			{
				return null;
			}
			Bitmap bitmap = new Bitmap(size, size);
			using (Icon icon = Icon.FromHandle(result))
			{
				using (Bitmap image = icon.ToBitmap())
				{
					using (Graphics graphics = Graphics.FromImage(bitmap))
					{
						graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
						graphics.DrawImage(image, 0, 0, size, size);
					}
				}
			}
			return bitmap;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static bool MouseDown()
	{
		return GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0;
	}

	public static int PidOf(IntPtr h)
	{
		int pid;
		GetWindowThreadProcessId(h, out pid);
		return pid;
	}

	public static string ClassOf(IntPtr h)
	{
		StringBuilder stringBuilder = new StringBuilder(256);
		GetClassName(h, stringBuilder, 256);
		return stringBuilder.ToString();
	}

	public static void MaskAlt()
	{
		if (GetAsyncKeyState(18) < 0)
		{
			keybd_event(232, 0, 0u, UIntPtr.Zero);
			keybd_event(232, 0, 2u, UIntPtr.Zero);
		}
	}

	public static bool IsMainWindow(IntPtr h)
	{
		if (!IsWindowVisible(h) || GetWindow(h, 4u) != IntPtr.Zero || GetWindowTextLength(h) == 0)
		{
			return false;
		}
		if ((GetWindowLong(h, -20) & 0x88) != 0)
		{
			return false;
		}
		int v;
		if (DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0)
		{
			return false;
		}
		RECT r;
		return IsIconic(h) || (GetWindowRect(h, out r) && r.Rect.Width >= 480 && r.Rect.Height >= 320);
	}

	public static bool CoversMonitor(IntPtr h)
	{
		RECT r;
		if (!IsWindowVisible(h) || !GetWindowRect(h, out r))
		{
			return false;
		}
		// A window with a title bar and a frame is never full screen. Its invisible border hangs over the edge of the screen,
		// so an app alone on a monitor looked like a full-screen video and got left where it was.
		int frame = GetWindowLong(h, -16) & 0xC40000;
		return frame != 0xC40000 && (!IsZoomed(h) || frame == 0) && r.Rect.Contains(Mon.Of(r.Rect).Bounds);
	}

	public static void Place(IntPtr h, Rectangle r, IntPtr after)
	{
		if (IsHungAppWindow(h))
		{
			return;
		}
		if (CoversMonitor(h))
		{
			if (after != IntPtr.Zero)
			{
				SetWindowPos(h, after, 0, 0, 0, 0, 19u);
			}
			return;
		}
		if (IsZoomed(h))
		{
			ShowWindow(h, 4);
		}
		for (int i = 0; i < 2; i++)
		{
			RECT r2;
			if (!GetWindowRect(h, out r2))
			{
				break;
			}
			int num = 0;
			int num2 = 0;
			int num3 = 0;
			int num4 = 0;
			RECT r3;
			if (DwmGetWindowAttribute(h, 9, out r3, 16) == 0)
			{
				num = r3.L - r2.L;
				num2 = r3.T - r2.T;
				num3 = r2.R - r3.R;
				num4 = r2.B - r3.B;
				if (new int[4]
				{
					num,
					num2,
					num3,
					num4
				}.Any((int n) => n < 0 || n > 20))
				{
					num = 7;
					num2 = 0;
					num3 = 7;
					num4 = 7;
				}
			}
			Rectangle right = Rectangle.FromLTRB(r.Left - num, r.Top - num2, r.Right + num3, r.Bottom + num4);
			if (r2.Rect == right && (after == IntPtr.Zero || i > 0))
			{
				break;
			}
			SetWindowPos(h, after, right.X, right.Y, right.Width, right.Height, (uint)(0x10 | ((after == IntPtr.Zero) ? 4 : 0)));
		}
	}
}

