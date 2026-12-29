// Sliver - keeps app windows in zones. A zone is a monitor, or part of one, with a stack of apps in it.
// The windows of a zone sit on top of each other beside a thin strip that has a tab for each app.
// A layout is a full set of zones (Layouts\\Coding.ini and so on). Layouts\\current.txt says which one is on. No layout: Sliver.ini.
// 1.3 was recovered from Sliver.exe on 2026-12-26 after its source went missing. 2.0 added zones, layouts, and putting moved windows back.
// 3.5: looks on GitHub for a new version, by itself every hour or with the button in settings, and switches to it.
// 3.4: a dropped app that slides back to its old place gets put in the new one right away.
// 3.3: updates load by themselves. A new version waits as Sliver.new.exe; Sliver swaps it in when it starts, or within a few seconds while it's running.
//      The old one goes to _archive, and an arrangement you made by hand is still there after.
// 3.2: an app dropped in a corner stays a quarter, even when the space next to it is empty. An app alone on a screen can be dropped on a half or a quarter too.
//      The line comes up the moment the mouse is near it, even with a game open or right after a click.
// 3.1: a new logo, a light theme, the line between apps shows only when the mouse is on it, apps touch, the tabs sit in front of the apps' resize edges,
//      and the settings window is three pages (Layouts with a picture of the screens, Shortcuts, General). The Stream Deck has its own fixed shortcuts.
// 3.0: drag the line between two apps, drag an app to an edge, a corner or onto another zone, full screen and back with one key,
//      swap places, step through sizes, let go of every window. Sizes are remembered per layout, moves last until the next layout key.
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
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyVersion("3.5.0.0")]

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		bool createdNew;
		if (Updater.OpenedByHand) { Updater.Install(); return; }
		using (new Mutex(true, "Sliver.SingleInstance", out createdNew))
		{
			if (!createdNew)
			{
				Native.AllowSetForegroundWindow(-1);
				Native.PostMessage(new IntPtr(65535), Native.OpenSettingsMessage, IntPtr.Zero, IntPtr.Zero);
			}
			else if (!Updater.Ready || !Updater.Swap())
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
		if (Updater.Restart) Updater.Start();
	}
}

// A new version is put next to Sliver.exe as Sliver.new.exe. Windows lets a running program be renamed, so Sliver can swap itself.
internal static class Updater
{
	private static readonly string Exe = Path.Combine(Settings.Dir, "Sliver.exe"), Next = Path.Combine(Settings.Dir, "Sliver.new.exe"), Notes = Path.Combine(Settings.Dir, "Sliver.resume.txt");

	public static bool Restart;   // start the new one once this one has closed

	public static string Then = string.Empty;   // what the new one does first: "settings" opens the settings again, "tip" says it was updated

	public static string First { get { return Environment.GetCommandLineArgs().Skip(1).FirstOrDefault() ?? string.Empty; } }

	// The version of the file that's waiting, if there is one
	public static Version Waiting { get { return Ready ? AssemblyName.GetAssemblyName(Next).Version : null; } }

	public static void Bring(string file)
	{
		File.Delete(Next);
		File.Move(file, Next);
	}

	// Someone double-clicked Sliver.new.exe itself
	public static bool OpenedByHand { get { return string.Equals(Path.GetFileName(Application.ExecutablePath), "Sliver.new.exe", StringComparison.OrdinalIgnoreCase); } }

	// There, and all of it: half a copy doesn't have a readable name yet
	public static bool Ready
	{
		get
		{
			try
			{
				if (!File.Exists(Next)) return false;
				using (File.Open(Next, FileMode.Open, FileAccess.Read, FileShare.None)) { }   // nobody is still writing it
				return AssemblyName.GetAssemblyName(Next) != null;
			}
			catch (Exception) { return false; }
		}
	}

	public static bool Swap()
	{
		string old = null;
		try
		{
			if (File.Exists(Exe))
			{
				string dir = Path.Combine(Settings.Dir, "_archive");
				Directory.CreateDirectory(dir);
				string to = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd HHmmss") + " Sliver.exe");
				Move(Exe, to);
				old = to;
			}
			Move(Next, Exe);
			Settings.Log("Updated. The old version is " + old);
			Restart = true;
			return true;
		}
		catch (Exception e)
		{
			Settings.Log("The update didn't go in: " + e);
			try { if (old != null && !File.Exists(Exe)) File.Move(old, Exe); } catch (Exception e2) { Settings.Log(e2.ToString()); }
			return false;
		}
	}

	private static void Move(string from, string to)
	{
		for (int i = 0; ; i++)
		{
			try { File.Move(from, to); return; }
			catch (IOException) { if (i == 15) throw; Thread.Sleep(200); }
			catch (UnauthorizedAccessException) { if (i == 15) throw; Thread.Sleep(200); }
		}
	}

	public static void Install()
	{
		foreach (Process p in Process.GetProcessesByName("Sliver")) try { p.Kill(); p.WaitForExit(4000); } catch (Exception e) { Settings.Log(e.ToString()); }
		if (Swap()) Start();
	}

	public static void Start()
	{
		try { Process.Start(new ProcessStartInfo(Exe, Then) { WorkingDirectory = Settings.Dir, UseShellExecute = false }); }
		catch (Exception e) { Settings.Log(e.ToString()); }
	}

	// What was dragged by hand and not kept yet, so an update doesn't undo it
	public static void Leave(Dictionary<string, string> kept)
	{
		if (kept.Count == 0) return;
		try { File.WriteAllText(Notes, string.Concat(kept.Select(k => "\u0001" + k.Key + "\u0002" + k.Value).ToArray())); }
		catch (Exception e) { Settings.Log(e.ToString()); }
	}

	public static void PickUp(Dictionary<string, string> kept)
	{
		try
		{
			if (!File.Exists(Notes)) return;
			if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(Notes)).TotalSeconds < 60)
				foreach (string part in File.ReadAllText(Notes).Split(new[] { '\u0001' }, StringSplitOptions.RemoveEmptyEntries))
				{
					int cut = part.IndexOf('\u0002');
					if (cut >= 0) kept[part.Substring(0, cut)] = part.Substring(cut + 1);
				}
			File.Delete(Notes);
		}
		catch (Exception e) { Settings.Log(e.ToString()); }
	}
}

// Looks for a new version on GitHub. This is the only thing in Sliver that uses the internet, and it only asks: nothing about this computer is sent.
internal static class Online
{
#if TEST
	private static readonly string Site = Environment.GetEnvironmentVariable("SLIVER_SITE") ?? "http://127.0.0.1:1";
#else
	private const string Site = "https://github.com/TallTeezSteez/sliver/releases";
#endif

	public static readonly Version Mine = Assembly.GetExecutingAssembly().GetName().Version;

	public static string State = Updater.First == string.Empty ? "Not checked yet" : "Just updated";

	public static bool Busy;

	public static event Action Changed = delegate { };

	private static readonly string Part = Path.Combine(Settings.Dir, "Sliver.download");

	private static void Tell(string state) { State = state; Changed(); }

	// "then" gets true when a newer version is ready next to this one. Everything it says and does happens on the main thread.
	public static void Look(Action<bool> then)
	{
		if (Busy) return;
		Busy = true;
		Tell("Looking for a new version\u2026");
		SynchronizationContext main = SynchronizationContext.Current;
		ThreadPool.QueueUserWorkItem(delegate
		{
			bool found = false;
			string said;
			try
			{
				Version newest = Newest();
				if (newest == null || newest.CompareTo(Short(Mine)) <= 0) said = "You have the newest version. Checked at " + DateTime.Now.ToString("t");
				else
				{
					main.Post(delegate { Tell("Getting version " + newest + "\u2026"); }, null);
					Version have = Updater.Waiting;
					if (have == null || Short(have).CompareTo(newest) != 0) Get(newest);
					said = "Version " + newest + " is ready. It loads when you close this window";
					found = true;
				}
			}
			catch (Exception e)
			{
				Settings.Log("Looking for a new version: " + e.Message);
				try { File.Delete(Part); } catch (Exception) { }
				said = e is WebException ? "Couldn't reach GitHub. Try again in a bit" : "Couldn't get the new version. Details are in Sliver.log";
			}
			main.Post(delegate
			{
				Busy = false;
				Tell(said);
				then(found);
			}, null);
		});
	}

	private static Version Short(Version v) { return new Version(v.Major, v.Minor); }

	private static HttpWebRequest Ask(string address)
	{
		ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2, which GitHub needs
		var ask = (HttpWebRequest)WebRequest.Create(address);
		ask.UserAgent = "Sliver";
		ask.Timeout = 20000;
		ask.ReadWriteTimeout = 20000;
		if (ask.Proxy != null) ask.Proxy.Credentials = CredentialCache.DefaultCredentials;   // some offices need it
		return ask;
	}

	// GitHub sends "latest" on to the page of the newest release, and that address ends in its version
	private static Version Newest()
	{
		HttpWebRequest ask = Ask(Site + "/latest");
		ask.AllowAutoRedirect = false;
		using (WebResponse answer = ask.GetResponse())
		{
			Match m = Regex.Match(answer.Headers["Location"] ?? string.Empty, @"/tag/v(\d+\.\d+)$");
			return m.Success ? new Version(m.Groups[1].Value) : null;
		}
	}

	private static void Get(Version v)
	{
		using (WebResponse answer = Ask(Site + "/download/v" + v + "/Sliver.new.exe").GetResponse())
		using (Stream from = answer.GetResponseStream())
		using (Stream to = File.Create(Part))
		{
			from.CopyTo(to);
			if (answer.ContentLength >= 0 && to.Length != answer.ContentLength) throw new IOException("Only part of it arrived");
		}
		Version got = Short(AssemblyName.GetAssemblyName(Part).Version);
		if (got.CompareTo(v) != 0) throw new InvalidDataException("It says it's " + got + " and not " + v);   // or it would be fetched over and over
		Updater.Bring(Part);
		Settings.Log("Got version " + v + " from GitHub");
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

	public bool Free;   // dropped with Shift held: left alone until it's dragged back or a layout key is pressed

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
			return On && !Free && Hwnd != IntPtr.Zero && !Native.IsIconic(Hwnd);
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

	// Same in every layout, kept in Sliver.ini
	public static string FullKey = "Alt+F", SizeKey = "Alt+S", SwapKey = "Alt+X", FreeKey_ = "Alt+P";

	public static int Gap = 0;

	public static bool Auto = true;   // look for new versions by itself

	public static string Theme = "dark";   // dark, light or windows

	public static Settings Load(string layout, string from = null)
	{
		Settings settings = new Settings();
		settings.Layout = layout;
		settings.FirstRun = !File.Exists(settings.File_);
		Settings settings2 = settings;
		string a = string.Empty;
		Stack stack = null;
		Space space = null;
		string[] array = (!settings2.FirstRun) ? (from != null ? from.Split('\n') : File.ReadAllLines(settings2.File_)) : "[monitor]\nscreen = auto\nside = left\nnext app = Alt+Q\nnext workspace = Alt+A\n[workspace]\nname = AI\napp: T3 Code = T3 Code | Alt+1 | #CBA6F7\napp: ChatGPT = ChatGPT, Codex | Alt+2 | #A6E3A1\napp: Claude = Claude | Alt+3 | #FAB387\n".Split('\n');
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
				float[] p = text4.Split(' ').Where(x => x != string.Empty).Select(delegate(string x) { float v; return float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1f; }).ToArray();
				if (p.Length == 4 && p.All(x => x >= 0) && p[2] >= 5 && p[3] >= 5 && p[0] + p[2] <= 100.1f && p[1] + p[3] <= 100.1f)
				{
					stack.Fine = new RectangleF(p[0], p[1], p[2], p[3]);
				}
			}
			else if (text5 == "side" && stack != null)
			{
				stack.Right = (text4.ToLowerInvariant() == "right");
			}
			else if (text5 == "exact" && stack != null) stack.Exact = text4.ToLowerInvariant() == "yes";
			else if (text5 == "when a game opens")
			{
				settings2.WithGame = text4;
			}
			else if (text5 == "full screen key") FullKey = text4;
			else if (text5 == "next size key") SizeKey = text4;
			else if (text5 == "swap key") SwapKey = text4;
			else if (text5 == "free key") FreeKey_ = text4;
			else if (text5 == "gap" && int.TryParse(text4, out result)) Gap = Math.Max(0, Math.Min(40, result));
			else if (text5 == "update by itself") Auto = text4.ToLowerInvariant() != "no";
			else if (text5 == "theme") Theme = text4 == "light" || text4 == "windows" ? text4 : "dark";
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
			if (stack.Share != Stack.Whole) stringBuilder.AppendLine("zone = " + stack.ZoneText);
			if (stack.Exact && stack.Share != Stack.Whole) stringBuilder.AppendLine("exact = yes");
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
		if (Layout == string.Empty)
		{
			stringBuilder.AppendLine("; Extra shortcuts. Leave one empty to turn it off. gap = the space between two apps, in pixels");
			stringBuilder.AppendLine("full screen key = " + FullKey);
			stringBuilder.AppendLine("next size key = " + SizeKey);
			stringBuilder.AppendLine("swap key = " + SwapKey);
			stringBuilder.AppendLine("free key = " + FreeKey_);
			stringBuilder.AppendLine("gap = " + Gap);
			stringBuilder.AppendLine("theme = " + Theme);
			stringBuilder.AppendLine("update by itself = " + (Auto ? "yes" : "no"));
		}
		return stringBuilder.ToString();
	}

	public void Save()
	{
		File.WriteAllText(File_, ToText());
		if (Layout == string.Empty) return;
		// Keep names, hotkeys and colors the same in every layout, and the look in Sliver.ini
		string[] keys = { FullKey, SizeKey, SwapKey, FreeKey_ };
		int gap = Gap;
		string theme = Theme;
		bool auto = Auto;
		foreach (string n in Layouts().Concat(new[] { string.Empty }))
		{
			if (n == Layout || !File.Exists(FileOf(n))) continue;
			Settings other = Load(n);
			string before = other.ToText();
			FullKey = keys[0]; SizeKey = keys[1]; SwapKey = keys[2]; FreeKey_ = keys[3]; Gap = gap; Theme = theme; Auto = auto;
			foreach (AppDef a in other.Apps)
			{
				AppDef mine = Apps.FirstOrDefault(x => x.Matches.SequenceEqual(a.Matches));
				if (mine == null) continue;
				a.Name = mine.Name; a.Hotkey = mine.Hotkey; a.Color = mine.Color;
			}
			other.TabWidth = TabWidth; other.UseTaskbar = UseTaskbar;
			if (other.ToText() != (n == string.Empty ? File.ReadAllText(other.File_) : before)) File.WriteAllText(other.File_, other.ToText());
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

	public RectangleF Fine = new RectangleF(0, 0, 100, 100);   // the part of the monitor this zone gets, in percent

	public bool Exact;   // dropped in a corner by hand: it stays that size, even with empty space beside it

	// The same in whole percents, for the Settings window
	public Rectangle Share
	{
		get { return Rectangle.FromLTRB((int)Math.Round(Fine.Left), (int)Math.Round(Fine.Top), (int)Math.Round(Fine.Right), (int)Math.Round(Fine.Bottom)); }
		set { Fine = value; }
	}

	public string ZoneText { get { return string.Join(" ", new[] { Fine.X, Fine.Y, Fine.Width, Fine.Height }.Select(v => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture)).ToArray()); } }

	public Settings All;

	public bool Full;   // has its monitor to itself for now, the other zones wait behind it

	private bool Neighbor(Stack x) { return x != this && x.Mon != null && Mon != null && x.Mon.DeviceName == Mon.DeviceName; }

	public bool Covered { get { return !Full && All != null && All.Stacks.Any(x => Neighbor(x) && x.Full && x.Apps.Any(a => a.IsOpen)); } }

	// The zone in percent, with the room of closed neighbors added.
	public RectangleF Room
	{
		get
		{
			if (Full || All == null) return new RectangleF(0, 0, 100, 100);
			if (Exact) return Fine;
			List<Stack> there = All.Stacks.Where(x => x == this || Neighbor(x)).ToList();
			List<Stack> open = there.Where(x => x == this || x.Apps.Any(a => a.IsOpen)).ToList();
			if (open.Count == 1) return new RectangleF(0, 0, 100, 100);
			return open.Count == there.Count ? Fine : Tiles.Fill(open.Select(x => x.Fine).ToList(), open.Select(x => x.Exact).ToList())[open.IndexOf(this)];
		}
	}

	// This zone in pixels, with half a gap off each side that touches another zone.
	public Rectangle Area
	{
		get { return Mon == null ? Rectangle.Empty : Tiles.Pixels(Mon.WorkingArea, Room); }
	}

	// Where each window came to rest after it was placed. If one moves, it's put back.
	private readonly Dictionary<IntPtr, Rectangle> rest = new Dictionary<IntPtr, Rectangle>();

	private int nudges;

	public void Calm() { nudges = 0; }

	public bool Rested(IntPtr h) { return rest.ContainsKey(h); }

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

	private int retries, again;

	private Rectangle spot;   // where its windows were just put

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
			if (!Native.MouseDown() && Missed() && again++ < 3) { Place(); return; }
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
		return (Covered ? "behind/" : string.Empty) + string.Join(",", (from a in Open()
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
		again = 0;
		Place();
	}

	// A window that was just dropped can slide back to where it came from while it's being placed. One that's only bigger has a smallest size, that's fine.
	private bool Missed()
	{
		if (Covered || Now == null || Now.Front == null || !Now.Front.IsOpen || spot.IsEmpty) return false;
		return Open().Any(delegate(AppDef a)
		{
			if (Native.IsIconic(a.Hwnd) || Native.CoversMonitor(a.Hwnd)) return false;
			Rectangle at = Native.Seen(a.Hwnd);
			return Math.Abs(at.X - spot.X) > 12 || Math.Abs(at.Y - spot.Y) > 12 || at.Width < spot.Width - 12 || at.Height < spot.Height - 12;
		});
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
		if (Now == null || Now.Front == null || !Now.Front.IsOpen || Covered) return;
		if (Curtain.Covering && Mon != null && Mon.Primary)
		{
			Native.Focus(Now.Front.Hwnd);   // the other way would show it in front of the panels for a frame
			Arrange();
			return;
		}
		IntPtr front = Now.Front.Hwnd;
		Native.SetWindowPos(front, new IntPtr(-1), 0, 0, 0, 0, 19u);
		Native.SetWindowPos(front, new IntPtr(-2), 0, 0, 0, 0, 19u);
		Arrange();
	}

	private List<IntPtr> InTheWay()
	{
		List<IntPtr> mine = (from a in Open()
			select a.Hwnd).ToList();
		List<IntPtr> above = new List<IntPtr>();
		if (Now == null || Now.Front == null) return above;
		IntPtr front = Now.Front.Hwnd;
		bool reached = false;
		Native.EnumWindows(delegate(IntPtr h, IntPtr l)
		{
			if (h == front)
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

	public static Action Placed = delegate { };

	private void Place()
	{
		lastState = State();
		if (Covered)
		{
			Strip.Hide();
			settle.Stop();
			rest.Clear();
			return;
		}
		Placed();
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
		Space now = Now;
		AppDef first = Now.Front;
		IntPtr hwnd = first.Hwnd;
		spot = r;
		Native.Place(hwnd, r, IntPtr.Zero);
		if (Now != now || now.Front != first) return;   // it moved on while the window was being placed. The next look finishes it
		List<IntPtr> list = InTheWay();
		foreach (AppDef item in Open())
		{
			if (item != first)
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

internal partial class Manager : ApplicationContext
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
		Updater.PickUp(kept);
		LoadSettings();
		onForeground = delegate
		{
			ForegroundChanged();
		};
		hook = Native.SetWinEventHook(3u, 3u, IntPtr.Zero, onForeground, 0u, 0u, 2u);
		StartTiles();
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
		update.Tick += delegate { if (CanUpdate()) Update(); };
		update.Start();
		online.Tick += delegate
		{
			online.Interval = 3600000;
			if (Settings.Auto && !gameUp && borrowed == null) Online.Look(delegate { });   // the timer above does the rest when nothing is going on
		};
		online.Start();
		SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
		SystemEvents.UserPreferenceChanged += OnLookChanged;
		Settings.Log("Started " + Assembly.GetExecutingAssembly().GetName().Version.ToString(2) + ". Monitors: " + string.Join("; ", (from s in Mon.All()
			select s.DeviceName + " " + s.Bounds).ToArray()) + ". Stacks: " + string.Join("; ", cfg.Stacks.Select((Stack s) => ((s.Mon != null) ? s.Mon.DeviceName : "no monitor") + " " + string.Join(", ", (from a in s.Open()
			select a.Name).ToArray())).ToArray()));
		if (Updater.First == "settings")
		{
			OpenSettings();
			window.Updated();
		}
		else if (Updater.First == "tip") Tip("Updated to version " + Online.Mine.ToString(2) + ".");
		else if (cfg.FirstRun)
		{
			OpenSettings();
		}
	}

	// Windows went dark or light
	private void OnLookChanged(object o, UserPreferenceChangedEventArgs e)
	{
		if (e.Category != UserPreferenceCategory.General || Settings.Theme != "windows" || Gfx.Light == Gfx.WindowsIsLight) return;
		Gfx.Use(Settings.Theme);
		Restyle();
		if (window != null && !window.IsDisposed) window.ThemeChanged();
	}

	public void Restyle()
	{
		if (cfg != null) foreach (Stack s in cfg.Stacks.ToArray()) if (s.Strip != null) s.Strip.Invalidate();
		foreach (Grip g in grips) g.Invalidate();
	}

	private void OnDisplayChanged(object o, EventArgs e)
	{
		cfg.AssignScreens();
		foreach (Stack stack in cfg.Stacks.ToArray())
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
			foreach (Stack stack in cfg.Stacks.ToArray())
			{
				stack.Dispose();
			}
		}
		string moved;
		cfg = Settings.Load(Showing(), kept.TryGetValue(Showing(), out moved) ? moved : null);
		Mon.UseTaskbar = cfg.UseTaskbar;
		Gfx.Use(Settings.Theme);
		cfg.AssignScreens();
		apps = cfg.Apps.Where((AppDef a) => a.On).ToList();
		foreach (Stack stack2 in cfg.Stacks.ToArray())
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
			foreach (Stack stack3 in cfg.Stacks.ToArray())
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
		kept.Clear();   // a layout key puts every app back in its own place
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
		foreach (Stack s in cfg.Stacks.ToArray()) s.Begin();
		foreach (Stack s in cfg.Stacks.ToArray()) s.Arrange();   // also with a game in front: nothing here takes the focus
		foreach (Stack s in cfg.Stacks.ToArray()) s.Raise();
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
		if (!gameUp && !Native.MouseDown()) Lift();
		UpdateGameState();
		if (!paused && !gameUp && !mouseUp.Enabled)
		{
			bool still = Quiet();
			IntPtr fg = Native.GetForegroundWindow();
			if (!still && Maximized(fg)) return;
			if (!still && (fg != seen || apps.Any((AppDef a) => (a.Stack.Now != a.Space || a.Space.Front != a || a.Stack.Covered) && !a.Free && a.Hwnd != IntPtr.Zero && a.Hwnd == fg)))
			{
				ForegroundChanged();
			}
			else if (ticks++ % 4 == 0)
			{
				cfg.AssignScreens();
				Scan();
				foreach (Stack stack in cfg.Stacks.ToArray())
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
		lift.Stop();
		lift.Start();
		if (borrowed != null) WatchGame();   // the focus moves the moment a game closes, so there's no need to wait for the next look
		UpdateGameState();
		if (paused || gameUp)
		{
			return;
		}
		Scan();
		IntPtr fg = Native.GetForegroundWindow();
		seen = fg;
		foreach (Stack s in cfg.Stacks.ToArray()) s.Calm();
		AppDef appDef = apps.FirstOrDefault((AppDef a) => a.Hwnd != IntPtr.Zero && a.Hwnd == fg);
		if (appDef != null && appDef.Free) return;
		if (appDef == null)
		{
			appDef = apps.FirstOrDefault((AppDef a) => !a.Free && a.Windows.Contains(fg) && a.Stack.OnStage(fg));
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
			Uncover(appDef.Stack);
		}
		foreach (Stack stack in cfg.Stacks.ToArray())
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
		if (app.Free)
		{
			Native.SetForegroundWindow(app.Hwnd);
			return;
		}
		app.Space.Front = app;
		app.Stack.Now = app.Space;
		Uncover(app.Stack);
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
		WindowsSnap(paused || gameUp || !apps.Any(a => a.IsOpen && a.Hwnd == fg));
	}

	private void SetHotkeys(bool on)
	{
		FreeKeyOn(!holdKeys && (on || paused));
		if (on != hotkeysOn)
		{
			hotkeysOn = on;
			keys.Clear();
			if (on)
			{
				AddKey(Settings.FullKey, FullOrSplit);
				AddKey(Settings.SizeKey, NextSize);
				AddKey(Settings.SwapKey, Swap);
				// The Stream Deck's Windows page. Fixed, so changing the shortcuts above never breaks its keys
				AddKey("Ctrl+Alt+Shift+F", FullOrSplit);
				AddKey("Ctrl+Alt+Shift+S", NextSize);
				AddKey("Ctrl+Alt+Shift+X", Swap);
				AddKey("Ctrl+Alt+Shift+K", KeepKey);
				AddKey("Ctrl+Alt+Shift+R", ResetKey);
				foreach (AppDef app2 in apps)
				{
					AppDef app = app2;
					AddKey(app2.Key, delegate
					{
						Scan();
						Activate(app);
					});
				}
				foreach (Stack stack2 in cfg.Stacks.ToArray())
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
		foreach (Stack stack in cfg.Stacks.ToArray())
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
		TileMenu(items);
		items.Add(new ToolStripSeparator());
		Item(items, With("Free my windows", Settings.FreeKey_), paused, delegate
		{
			TogglePause();
		});
		items.Add(new ToolStripSeparator());
		Item(items, "Check for updates", false, delegate { LookNow(); });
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
		kept.Clear();
		FreeKeyOn(false);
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
		StopTiles();
		foreach (AppDef a in apps) a.Free = false;
		curtain.Away();
		gameChecked = IntPtr.Zero;
		foreach (Stack stack in cfg.Stacks.ToArray())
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

	private readonly Timer update = new Timer { Interval = 3000 };

	private readonly Timer online = new Timer { Interval = 20000 };   // the first look, then every hour

	private void LookNow()
	{
		Online.Look(delegate(bool found)
		{
			if (found) UpdateNow("tip");
			else Tip(Online.State + ".");
		});
	}

	// Asked for, so it doesn't wait for a quiet moment
	public void UpdateNow(string then)
	{
		Updater.Then = then;
		Update();
	}

	// Not in the middle of something: a game, a drag, an open settings window, or windows that were let go
	private bool CanUpdate()
	{
		return !paused && !gameUp && borrowed == null && !mouseUp.Enabled && !Native.MouseDown() && !apps.Any(a => a.Free)
			&& (window == null || window.IsDisposed || !window.Visible) && Updater.Ready;
	}

	private void Update()
	{
		if (!Updater.Swap()) { update.Stop(); return; }   // it tries again at the next start
		Updater.Leave(kept);
		Quit();
	}

	private void Quit()
	{
		online.Stop();
		update.Stop();
		poll.Stop();
		mouseUp.Stop();
		SetHotkeys(false);
		EndTiles();
		Native.UnhookWinEvent(hook);
		card.Dispose();
		glow.Dispose();
		curtain.Dispose();
		SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
		SystemEvents.UserPreferenceChanged -= OnLookChanged;
		foreach (Stack stack in cfg.Stacks.ToArray())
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
		using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.ico")) return new Icon(s, SystemInformation.SmallIconSize);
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

	private static Color Back { get { return Gfx.Deep; } }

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
			Native.SetWindowPos(base.Handle, below, r.X, r.Y, r.Width, r.Height, 528u);
		}
		else Native.SetWindowPos(base.Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 532u);   // Manager.Lift puts it in front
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
					Color tone = Gfx.Tone(item.App.Color, 0.66f);
					fill = ((!flag) ? Gfx.Mix(Back, tone, (item != hot) ? 0.2f : 0.45f) : tone);
					text = (flag ? Ink : ((item != hot) ? Gfx.Mix(tone, Gfx.Strong, Gfx.Light ? 0.55f : 0.15f) : Gfx.Strong));
				}
				else
				{
					bool flag2 = item.Space == stack.Now;
					fill = (flag2 ? Gfx.Text : ((item != hot) ? Back : Gfx.Line));
					text = (flag2 ? Back : ((item != hot) ? Gfx.Dim : Gfx.Strong));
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
	// Dark is Catppuccin Mocha, light is Latte
	public static Color Base, Card, Field, Line, Text, Dim, Accent, Good, Bad, Warn;

	public static Color Dark;     // behind everything

	public static Color Deep;     // the tab strips and the line

	public static Color Strong;   // text that has to stand out

	public static Color On;       // text on the accent color

	public static bool Light;

	static Gfx() { Use("dark"); }

	public static bool WindowsIsLight
	{
		get
		{
			try
			{
				using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
					return k != null && (k.GetValue("AppsUseLightTheme") ?? "0").ToString() == "1";
			}
			catch (Exception) { return false; }
		}
	}

	public static void Use(string theme)
	{
		Light = theme == "light" || theme == "windows" && WindowsIsLight;
		string[] c = Light
			? new[] { "#EFF1F5", "#FFFFFF", "#F3F4F8", "#BCC0CC", "#3C3F58", "#64677D", "#1E66F5", "#2E7D20", "#D20F39", "#B84A00", "#DCE0E8", "#DCE0E8", "#11111B", "#FFFFFF" }
			: new[] { "#1E1E2E", "#292A3D", "#1A1A28", "#45475A", "#CDD6F4", "#A6ADC8", "#89B4FA", "#A6E3A1", "#F38BA8", "#FAB387", "#11111B", "#181825", "#FFFFFF", "#11111B" };
		Base = Hex(c[0]); Card = Hex(c[1]); Field = Hex(c[2]); Line = Hex(c[3]); Text = Hex(c[4]); Dim = Hex(c[5]); Accent = Hex(c[6]);
		Good = Hex(c[7]); Bad = Hex(c[8]); Warn = Hex(c[9]); Dark = Hex(c[10]); Deep = Hex(c[11]); Strong = Hex(c[12]); On = Hex(c[13]);
	}

	// An app's color. The pastels are too pale on a light background, so there they get deeper.
	public static Color Tone(Color c, float most = 0.6f)
	{
		float h = c.GetHue() / 60f, s = c.GetSaturation(), l = c.GetBrightness();
		if (!Light || l <= most) return c;
		l = most;
		float q = (1 - Math.Abs(2 * l - 1)) * s, x = q * (1 - Math.Abs(h % 2 - 1)), m = l - q / 2;
		float[] v = h < 1 ? new[] { q, x, 0f } : h < 2 ? new[] { x, q, 0f } : h < 3 ? new[] { 0f, q, x } : h < 4 ? new[] { 0f, x, q } : h < 5 ? new[] { x, 0f, q } : new[] { q, 0f, x };
		return Color.FromArgb((int)((v[0] + m) * 255), (int)((v[1] + m) * 255), (int)((v[2] + m) * 255));
	}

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
		Color rest = Parent is CardPanel ? Gfx.Mix(Gfx.Card, Gfx.Strong, 0.08f) : Gfx.Light ? Gfx.Hex("#DFE2EA") : Gfx.Card;   // so it shows on a card too
		Color color = (!primary) ? rest : Gfx.Accent;
		Color foreColor = (!primary) ? Gfx.Text : Gfx.On;
		if (!base.Enabled)
		{
			color = rest;
			foreColor = Gfx.Mix(Gfx.Dim, Gfx.Card, 0.5f);
		}
		else if (Hot)
		{
			color = Gfx.Mix(color, Gfx.Strong, (!Down) ? 0.15f : 0.05f);
		}
		Gfx.Box(g, base.ClientRectangle, 8, color, (!Focused) ? Color.Empty : ((!primary) ? Gfx.Accent : Gfx.Strong));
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
		Color color = (!base.Enabled) ? Gfx.Line : ((!Hot) ? Gfx.Dim : ((kind != 'x') ? Gfx.Strong : Gfx.Bad));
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
		Gfx.Box(g, base.ClientRectangle, 11, (!on) ? Gfx.Field : Gfx.Accent, Focused ? Gfx.Strong : ((!on) ? base.Edge : Color.Empty));
		float num = base.Height - Gfx.S(8);
		float x = (!on) ? ((float)Gfx.S(4)) : ((float)base.Width - num - (float)Gfx.S(4));
		using (SolidBrush brush = new SolidBrush((!on) ? Gfx.Dim : Gfx.On))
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
			using (Pen pen = new Pen((!Focused) ? Gfx.Dim : Gfx.Strong, 1.5f))
			{
				g.DrawEllipse(pen, 1, 1, base.Width - 3, base.Height - 3);
			}
		}
		int num = Gfx.S(4);
		using (SolidBrush brush = new SolidBrush(Gfx.Tone(color)))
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
		string text = (typing != string.Empty) ? typing : (Focused ? "Press keys" : (AppDef.InOrder(combo) ? "Tab number" : (!(combo == string.Empty)) ? combo : "None"));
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
		using (SolidBrush brush3 = new SolidBrush((!Hot && !Focused && !Down) ? (Gfx.Light ? Gfx.Accent : Gfx.Text) : Gfx.Light ? Gfx.Mix(Gfx.Accent, Gfx.Strong, 0.3f) : Color.White))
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

// One of the pages at the top of the settings window
internal class NavTab : Ui
{
	private readonly bool on;

	public NavTab(string text, bool on)
	{
		Text = text;
		this.on = on;
		AccessibleRole = AccessibleRole.PageTab;
		Font = Gfx.Font_(16, true);
		Size = new Size(TextRenderer.MeasureText(text, Font).Width + Gfx.S(20), Gfx.S(40));
	}

	protected override void Draw(Graphics g)
	{
		TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height - Gfx.S(6)), on ? Gfx.Strong : Hot || Focused ? Gfx.Text : Gfx.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
		if (!on && !Hot) return;
		using (var b = new SolidBrush(on ? Gfx.Accent : Gfx.Line))
		using (GraphicsPath p = Gfx.Round(new RectangleF(Gfx.S(6), Height - Gfx.S(5), Width - Gfx.S(12), Gfx.S(3)), Gfx.S(1))) g.FillPath(b, p);
	}
}

// The screens the way they stand on the desk, with the apps in them
internal class MonitorMap : Control
{
	private readonly Settings cfg;

	private readonly Stack chosen;

	private Stack hot;

	private Mon hotEmpty;

	private Mon lineMon;

	private bool lineUp, dragging;

	private float lineAt;

	public event Action<Stack> Picked;

	public event Action<Mon> Empty;

	public event Action Resized;

	public event Action Dropped;

	public MonitorMap(Settings cfg, Stack chosen)
	{
		this.cfg = cfg;
		this.chosen = chosen;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
		Font = Gfx.Font_(13, true);
	}

	private Dictionary<Mon, RectangleF> Screens()
	{
		Mon[] all = Mon.All();
		Rectangle u = all.Select(m => m.Bounds).Aggregate(Rectangle.Union);
		float k = Math.Min((Width - Gfx.S(8)) / (float)u.Width, (Height - Gfx.S(8)) / (float)u.Height), dx = (Width - u.Width * k) / 2, dy = (Height - u.Height * k) / 2;
		return all.ToDictionary(m => m, m => RectangleF.Inflate(new RectangleF(dx + (m.Bounds.X - u.X) * k, dy + (m.Bounds.Y - u.Y) * k, m.Bounds.Width * k, m.Bounds.Height * k), -Gfx.S(3), -Gfx.S(3)));
	}

	private List<Stack> On(Mon m) { return cfg.Stacks.Where(s => s.Mon != null && s.Mon.DeviceName == m.DeviceName).ToList(); }

	private static RectangleF Spot(RectangleF screen, RectangleF f)
	{
		RectangleF i = RectangleF.Inflate(screen, -Gfx.S(4), -Gfx.S(4));
		return RectangleF.Inflate(new RectangleF(i.X + i.Width * f.X / 100, i.Y + i.Height * f.Y / 100, i.Width * f.Width / 100, i.Height * f.Height / 100), -Gfx.S(2), -Gfx.S(2));
	}

	private void Find(Point p)
	{
		hot = null;
		hotEmpty = null;
		lineMon = null;
		foreach (var s in Screens())
		{
			if (!s.Value.Contains(p)) continue;
			List<Stack> there = On(s.Key);
			if (there.Count == 0) { hotEmpty = s.Key; break; }
			RectangleF i = RectangleF.Inflate(s.Value, -Gfx.S(4), -Gfx.S(4));
			float x = (p.X - i.X) * 100 / i.Width, y = (p.Y - i.Y) * 100 / i.Height, nx = Gfx.S(6) * 100f / i.Width, ny = Gfx.S(6) * 100f / i.Height;
			foreach (Stack a in there)
			{
				if (a.Fine.Right < 99 && Math.Abs(a.Fine.Right - x) < nx && y >= a.Fine.Top && y <= a.Fine.Bottom && there.Any(b => Tiles.Same(b.Fine.Left, a.Fine.Right))) { lineMon = s.Key; lineUp = true; lineAt = a.Fine.Right; }
				else if (a.Fine.Bottom < 99 && Math.Abs(a.Fine.Bottom - y) < ny && x >= a.Fine.Left && x <= a.Fine.Right && there.Any(b => Tiles.Same(b.Fine.Top, a.Fine.Bottom))) { lineMon = s.Key; lineUp = false; lineAt = a.Fine.Bottom; }
			}
			if (lineMon == null) hot = there.FirstOrDefault(a => a.Fine.Contains(x, y));
			break;
		}
		Cursor = lineMon != null ? (lineUp ? Cursors.SizeWE : Cursors.SizeNS) : hot != null || hotEmpty != null ? Cursors.Hand : Cursors.Default;
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		if (!dragging) { Find(e.Location); Invalidate(); return; }
		RectangleF i = RectangleF.Inflate(Screens().First(s => s.Key.DeviceName == lineMon.DeviceName).Value, -Gfx.S(4), -Gfx.S(4));
		float to = lineUp ? (e.X - i.X) * 100 / i.Width : (e.Y - i.Y) * 100 / i.Height;
		float stop = Tiles.Stops.OrderBy(s => Math.Abs(s - to)).First();
		if (Math.Abs(stop - to) < 2.5f) to = stop; else to = (float)Math.Round(to);
		List<Stack> there = On(lineMon);
		var before = there.Where(s => Tiles.Same(lineUp ? s.Fine.Right : s.Fine.Bottom, lineAt)).ToList();
		var after = there.Where(s => Tiles.Same(lineUp ? s.Fine.Left : s.Fine.Top, lineAt)).ToList();
		if (before.Count == 0 || after.Count == 0) return;
		to = Math.Max(before.Max(s => lineUp ? s.Fine.Left : s.Fine.Top) + 15, Math.Min(after.Min(s => lineUp ? s.Fine.Right : s.Fine.Bottom) - 15, to));
		if (Math.Abs(to - lineAt) < 0.05f) return;
		foreach (Stack s in before) s.Fine = lineUp ? RectangleF.FromLTRB(s.Fine.Left, s.Fine.Top, to, s.Fine.Bottom) : RectangleF.FromLTRB(s.Fine.Left, s.Fine.Top, s.Fine.Right, to);
		foreach (Stack s in after) s.Fine = lineUp ? RectangleF.FromLTRB(to, s.Fine.Top, s.Fine.Right, s.Fine.Bottom) : RectangleF.FromLTRB(s.Fine.Left, to, s.Fine.Right, s.Fine.Bottom);
		lineAt = to;
		Invalidate();
		if (Resized != null) Resized();
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.Button != MouseButtons.Left) return;
		Find(e.Location);
		dragging = lineMon != null;
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		base.OnMouseUp(e);
		if (dragging)
		{
			dragging = false;
			Find(e.Location);
			Invalidate();
			if (Dropped != null) Dropped();
			return;
		}
		if (e.Button != MouseButtons.Left) return;
		Find(e.Location);
		if (hot != null && Picked != null) Picked(hot);
		else if (hotEmpty != null && Empty != null) Empty(hotEmpty);
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		base.OnMouseLeave(e);
		if (dragging) return;
		hot = null;
		hotEmpty = null;
		lineMon = null;
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.Clear(Gfx.Base);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using (Font small = Gfx.Font_(11, false))
		foreach (var s in Screens())
		{
			Gfx.Box(g, Rectangle.Round(s.Value), 7, Gfx.Dark, Gfx.Line);
			List<Stack> there = On(s.Key);
			if (there.Count == 0)
			{
				bool lit = hotEmpty != null && hotEmpty.DeviceName == s.Key.DeviceName;
				TextRenderer.DrawText(g, lit ? "Click to use this screen" : "Free", small, Rectangle.Round(s.Value), lit ? Gfx.Text : Gfx.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
				continue;
			}
			foreach (Stack z in there)
			{
				Rectangle r = Rectangle.Round(Spot(s.Value, z.Fine));
				AppDef[] apps = z.Apps.Where(a => a.On).ToArray();
				Color c = apps.Length > 0 ? Gfx.Tone(apps[0].Color) : Gfx.Dim;
				Gfx.Box(g, r, 5, Gfx.Mix(Gfx.Base, c, z == chosen ? 0.34f : z == hot ? 0.24f : 0.13f), z == chosen ? c : Gfx.Mix(Gfx.Base, c, 0.45f));
				if (z == chosen) using (GraphicsPath p = Gfx.Round(new RectangleF(r.X + 1.5f, r.Y + 1.5f, r.Width - 3, r.Height - 3), Gfx.S(5))) using (Pen pen = new Pen(c, Gfx.S(2))) g.DrawPath(pen, p);
				int row = Gfx.S(18), lines = Math.Min(Math.Max(1, apps.Length), Math.Max(1, (r.Height - Gfx.S(6)) / row)), y = r.Y + (r.Height - lines * row) / 2;
				if (apps.Length == 0) TextRenderer.DrawText(g, "Empty", small, r, Gfx.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
				for (int i = 0; i < Math.Min(lines, apps.Length); i++)
				{
					string t = i == lines - 1 && apps.Length > lines ? "+ " + (apps.Length - i) + " more" : apps[i].Name;
					TextRenderer.DrawText(g, t, i == 0 ? Font : small, new Rectangle(r.X + Gfx.S(3), y + i * row, r.Width - Gfx.S(6), row), i == 0 ? Gfx.Strong : Gfx.Mix(Gfx.Tone(apps[i].Color), Gfx.Text, 0.4f), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
				}
				if (dragging && lineMon != null && lineMon.DeviceName == s.Key.DeviceName && (Tiles.Same(lineUp ? z.Fine.Right : z.Fine.Bottom, lineAt) || Tiles.Same(lineUp ? z.Fine.Left : z.Fine.Top, lineAt)))
					TextRenderer.DrawText(g, Tiles.NameOf(lineUp ? z.Fine.Width : z.Fine.Height), small, new Rectangle(r.X, r.Bottom - Gfx.S(18), r.Width, Gfx.S(16)), Gfx.Warn, TextFormatFlags.HorizontalCenter);
			}
		}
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
		using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.ico")) base.Icon = new Icon(s);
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
		Online.Changed += ShowUpdate;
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
			Online.Changed -= ShowUpdate;
			manager.HoldKeys(false);
			if (Settings.Theme != xTheme) { Gfx.Use(Settings.Theme); manager.Restyle(); }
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
		ReadExtras();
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
		int num2 = S(Wide);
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

	// Shows a theme right away. It only stays if you save.
	private void Wear(string theme)
	{
		Gfx.Use(theme);
		manager.Restyle();
		BackColor = body.BackColor = page.BackColor = status.BackColor = Gfx.Base;
		ForeColor = Gfx.Text;
		if (IsHandleCreated)
		{
			Native.DarkTitleBar(Handle);
			Native.DarkScrollBar(body.Handle);
		}
		Later();
		Invalidate(true);
	}

	public void ThemeChanged() { Wear(xTheme); }

	private int tab;   // 0 layouts, 1 shortcuts, 2 general

	private string xFull, xSize, xSwap, xFree;

	private int xGap;

	private string xTheme;

	private bool xAuto;

	private Label updateHint;

	private PushButton updateButton;

	private void ShowUpdate()
	{
		if (IsDisposed || updateHint == null || updateHint.IsDisposed) return;
		updateHint.Text = Online.State;
		updateButton.Enabled = !Online.Busy;
		updateButton.Invalidate();
	}

	private void LookNow()
	{
		Online.Look(delegate(bool found)
		{
			if (!found || IsDisposed) return;   // closed in the meantime: it loads by itself
			if (Dirty) Say("Save your changes and close this window to update.", Gfx.Warn);
			else manager.UpdateNow("settings");
		});
	}

	// The new version just started because of the button
	public void Updated()
	{
		tab = 2;
		Rebuild();
		Say("Updated to version " + Online.Mine.ToString(2), Gfx.Good);
	}

	private const int Wide = 720;

	private void ReadExtras() { xFull = Settings.FullKey; xSize = Settings.SizeKey; xSwap = Settings.SwapKey; xFree = Settings.FreeKey_; xGap = Settings.Gap; xTheme = Settings.Theme; xAuto = Settings.Auto; }

	private bool ExtrasChanged { get { return xFull != Settings.FullKey || xSize != Settings.SizeKey || xSwap != Settings.SwapKey || xFree != Settings.FreeKey_ || xGap != Settings.Gap || xTheme != Settings.Theme || xAuto != Settings.Auto; } }

	private void BuildPage()
	{
		page.SuspendLayout();
		foreach (Control control in page.Controls.Cast<Control>().ToArray()) control.Dispose();
		page.Controls.Clear();
		openLabels.Clear();
		draft.AssignScreens();
		shown = Math.Max(0, Math.Min(shown, draft.Stacks.Count - 1));
		int left = S(24), wide = S(Wide - 48), y = S(14), x = left;
		string[] names = { "Layouts", "Shortcuts", "General" };
		for (int i = 0; i < names.Length; i++)
		{
			int n = i;
			NavTab t = new NavTab(names[i], i == tab) { Location = new Point(x, y) };
			t.Click += delegate
			{
				if (tab == n) return;
				tab = n;
				body.AutoScrollPosition = Point.Empty;
				Later();
			};
			page.Controls.Add(t);
			x += t.Width + S(8);
		}
		y += S(58);
		y = tab == 0 ? LayoutsTab(left, y, wide) : tab == 1 ? ShortcutsTab(left, y, wide) : GeneralTab(left, y, wide);
		page.Bounds = new Rectangle(0, page.Top, S(Wide), y + S(8));
		page.ResumeLayout();
		ShowOpen();
	}

	// ---- Layouts ----

	private int LayoutsTab(int left, int y, int wide)
	{
		List<string> layouts = Settings.Layouts();
		if (layouts.Count > 0)
		{
			int w = (wide - S(8) * (layouts.Count - 1)) / layouts.Count, x = left;
			foreach (string layout in layouts)
			{
				string name = layout;
				PushButton b = new PushButton(Settings.Label(name) + (name == Settings.Current() ? "  (on now)" : string.Empty), name == editing) { Bounds = new Rectangle(x, y, w, S(36)) };
				b.Click += delegate { Edit(name); };
				page.Controls.Add(b);
				x += w + S(8);
			}
			y += S(50);
		}
		Put(page, "Click a spot to see its apps. Drag a line to change the sizes.", left, y, wide, 13, false, Gfx.Dim);
		y += S(28);
		MonitorMap map = new MonitorMap(draft, draft.Stacks[shown]) { Bounds = new Rectangle(left, y, wide, S(250)) };
		map.Picked += delegate(Stack s) { shown = draft.Stacks.IndexOf(s); Later(); };
		map.Empty += AddStack;
		map.Resized += delegate { Changed(); };
		map.Dropped += Later;
		page.Controls.Add(map);
		y += S(262);
		List<Stack> lost = draft.Stacks.Where(s => s.Mon == null).ToList();
		foreach (Stack l in lost)
		{
			Stack s = l;
			PushButton b = new PushButton("Not on a screen right now: " + string.Join(", ", s.Apps.Select(a => a.Name).ToArray()), s == draft.Stacks[shown]) { Bounds = new Rectangle(left, y, wide, S(34)) };
			b.Click += delegate { shown = draft.Stacks.IndexOf(s); Later(); };
			page.Controls.Add(b);
			y += S(42);
		}
		y = Spot(draft.Stacks[shown], left, y, wide);
		if (editing != string.Empty)
		{
			Put(page, "This layout", left, y, wide, 17, true, Gfx.Text);
			y += S(34);
			List<string> others = layouts.Where(n => n != editing).ToList();
			Picker game = new Picker(new[] { string.Empty }.Concat(others).ToArray(), new[] { "Stay in " + Settings.Label(editing) }.Concat(others.Select(n => "Switch to " + Settings.Label(n))).ToArray(), draft.WithGame, "When a game opens") { Size = new Size(S(200), S(32)) };
			game.Changed += delegate(string v) { draft.WithGame = v; Changed(); };
			PushButton reset = new PushButton("Reset", false) { Size = new Size(S(200), S(32)) };
			reset.Click += delegate
			{
				if (MessageBox.Show(this, "Put " + Settings.Label(editing) + " back to how it was before you moved things around?", "Sliver", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
				manager.ResetLayout(editing);
				LoadDraft();
				Later();
			};
			y = Rows(left, y, wide, new[]
			{
				new Line_("When a game opens on the main monitor", "Goes back by itself when the game closes", game),
				new Line_("Start over with " + Settings.Label(editing), "Puts sizes and apps back to how they were", reset)
			});
		}
		return y;
	}

	private static string NameOfSpot(Stack s)
	{
		if (s.Mon == null) return "No screen";
		string where = Settings.Describe(s.Mon);
		return s.Share == Stack.Whole ? where : where + ", " + Place_(s.Fine);
	}

	private static string Place_(RectangleF r)
	{
		string size = Tiles.NameOf(r.Width < 99 ? r.Width : r.Height);
		string side = r.Width < 99 ? (r.Left < 1 ? "left" : r.Right > 99 ? "right" : "middle") : (r.Top < 1 ? "top" : "bottom");
		if (r.Width < 99 && r.Height < 99) return (r.Top < 1 ? "top " : "bottom ") + side;
		return side + " " + size;
	}

	// One place on a screen: the apps in it, and what you can do with it
	private int Spot(Stack s, int left, int y, int wide)
	{
		Put(page, NameOfSpot(s), left, y, wide - S(364), 17, true, Gfx.Text);
		int x = left + wide;
		if (draft.Stacks.Count > 1)
		{
			PushButton remove = new PushButton("Remove", false) { Bounds = new Rectangle(x -= S(82), y - S(3), S(82), S(30)) };
			remove.Click += delegate
			{
				if (!Sure(s.Apps.Count(), "this spot")) return;
				Give(s);
				draft.Stacks.Remove(s);
				Later();
			};
			page.Controls.Add(remove);
		}
		if (s.Mon != null)
		{
			foreach (bool down in new[] { true, false })
			{
				bool rows = down;
				if ((rows ? s.Fine.Height : s.Fine.Width) < 40) continue;
				PushButton split = new PushButton(rows ? "Split top / bottom" : "Split left / right", false) { Bounds = new Rectangle(x -= S(rows ? 134 : 124) + S(6), y - S(3), S(rows ? 134 : 124), S(30)) };
				split.Click += delegate { SplitSpot(s, rows); };
				page.Controls.Add(split);
			}
		}
		y += S(36);
		foreach (Space w in s.Spaces)
		{
			if (s.Spaces.Count > 1) { Put(page, w.Name, left, y, wide, 13, true, Gfx.Dim); y += S(26); }
			foreach (AppDef app in w.Apps)
			{
				page.Controls.Add(Row(app, new Rectangle(left, y, wide, S(52))));
				y += S(57);
			}
			if (w.Apps.Count == 0)
			{
				Put(page, "Nothing here yet. Open the app you want, then add it.", left, y - S(2), wide, 13, false, Gfx.Dim);
				y += S(28);
			}
			Space to = w;
			PushButton add = new PushButton("+  Add an app", false) { Bounds = new Rectangle(left, y, S(140), S(34)) };
			add.Click += delegate { AddMenu(add, to); };
			page.Controls.Add(add);
			if (s.Apps.Count() > 1)
			{
				Picker side = new Picker(new[] { "left", "right" }, new[] { "Tabs on the left", "Tabs on the right" }, s.Right ? "right" : "left", "Which side the tabs are on") { Bounds = new Rectangle(left + wide - S(170), y + S(1), S(170), S(32)) };
				side.Changed += delegate(string v) { s.Right = v == "right"; Changed(); };
				page.Controls.Add(side);
				Put(page, "The top one opens first. The rest are tabs.", left + S(156), y + S(8), S(300), 12, false, Gfx.Dim);
			}
			y += S(54);
		}
		return y;
	}

	private void SplitSpot(Stack s, bool rows)
	{
		RectangleF f = s.Fine;
		Stack n = new Stack { All = draft, Mon = s.Mon, Monitor = s.Monitor, NextSpace = string.Empty };
		if (s.Monitor == "auto" && s.Mon != null) n.Monitor = s.Monitor = s.Mon.Role;
		n.Spaces.Add(new Space { Stack = n });
		if (rows) { s.Fine = new RectangleF(f.X, f.Y, f.Width, f.Height / 2); n.Fine = new RectangleF(f.X, f.Y + f.Height / 2, f.Width, f.Height / 2); }
		else { s.Fine = new RectangleF(f.X, f.Y, f.Width / 2, f.Height); n.Fine = new RectangleF(f.X + f.Width / 2, f.Y, f.Width / 2, f.Height); n.Right = true; }
		AppDef last = s.Apps.Count() > 1 ? s.Apps.Last() : null;   // so it isn't empty
		if (last != null) { last.Space.Apps.Remove(last); last.Space = n.Spaces[0]; n.Spaces[0].Apps.Add(last); }
		draft.Stacks.Insert(draft.Stacks.IndexOf(s) + 1, n);
		shown = draft.Stacks.IndexOf(n);
		Later();
	}

	// The neighbors take over the room of a spot that goes away.
	private void Give(Stack s)
	{
		List<Stack> rest = draft.Stacks.Where(x => x != s && x.Mon != null && s.Mon != null && x.Mon.DeviceName == s.Mon.DeviceName).ToList();
		List<RectangleF> all = Tiles.Fill(rest.Select(x => x.Fine).ToList());
		for (int i = 0; i < rest.Count; i++) { rest[i].Fine = all[i]; rest[i].Exact = false; }
	}

	private void AddStack(Mon mon)
	{
		Stack n = new Stack { All = draft, Mon = mon, Monitor = Mon.All().Count(x => x.Role == mon.Role) == 1 ? mon.Role : mon.DeviceName, NextSpace = string.Empty };
		n.Spaces.Add(new Space { Stack = n });
		draft.Stacks.Add(n);
		shown = draft.Stacks.Count - 1;
		Later();
	}

	private Control Row(AppDef a, Rectangle at)
	{
		List<Space> spaces = a.Stack.Spaces;
		bool first = a.Space == spaces[0] && a.Space.Apps[0] == a;
		bool last = a.Space == spaces[spaces.Count - 1] && a.Space.Apps[a.Space.Apps.Count - 1] == a;
		CardPanel card = new CardPanel { Bounds = at };
		int mid = at.Height / 2;
		Toggle on = new Toggle(a.On, a.Name + " on or off");
		ColorDot dot = new ColorDot(a.Color);
		TextBox field = new TextBox { Text = a.Name, BorderStyle = BorderStyle.None, BackColor = Gfx.Card, ForeColor = Gfx.Text, Font = Gfx.Font_(14, true), MaxLength = 30, AccessibleName = "Name" };
		GlyphButton up = new GlyphButton('u', "Move " + a.Name + " up") { Enabled = !first };
		GlyphButton down = new GlyphButton('d', "Move " + a.Name + " down") { Enabled = !last };
		GlyphButton gone = new GlyphButton('x', "Remove " + a.Name);
		on.Location = new Point(S(16), mid - on.Height / 2);
		dot.Location = new Point(S(68), mid - dot.Height / 2);
		field.Bounds = new Rectangle(S(106), S(7), S(220), S(20));
		openLabels[a] = Put(card, string.Empty, S(103), S(28), S(200), 12, false, Gfx.Dim);
		int x = at.Width - S(16) - gone.Width;
		gone.Location = new Point(x, mid - gone.Height / 2);
		down.Location = new Point(x -= S(44), mid - down.Height / 2);
		up.Location = new Point(x -= S(30), mid - up.Height / 2);
		List<Stack> others = draft.Stacks.Where(s => s != a.Stack).ToList();
		PushButton move = new PushButton("Move to...", false) { Bounds = new Rectangle(x - S(116), mid - S(15), S(100), S(30)), Enabled = others.Count > 0 };
		move.Click += delegate
		{
			DarkMenu menu = new DarkMenu { ShowImageMargin = false };
			foreach (Stack o in others)
			{
				Stack to = o;
				menu.Items.Add(new ToolStripMenuItem(NameOfSpot(to), null, delegate
				{
					a.Space.Apps.Remove(a);
					a.Space = to.Spaces[0];
					to.Spaces[0].Apps.Add(a);
					Later();
				}));
			}
			menu.Show(move, 0, move.Height + S(4));
		};
		on.Changed += delegate { a.On = on.On; Changed(); ShowOpen(); };
		dot.Picked += delegate(Color c) { a.Color = c; Changed(); Later(); };
		field.TextChanged += delegate { a.Name = field.Text; Changed(); };
		field.Enter += delegate { field.BackColor = Gfx.Field; };
		field.Leave += delegate { field.BackColor = Gfx.Card; };
		up.Click += delegate { Move_(a, -1); };
		down.Click += delegate { Move_(a, 1); };
		gone.Click += delegate { a.Space.Apps.Remove(a); Later(); };
		card.Controls.AddRange(new Control[] { on, dot, field, move, up, down, gone });
		return card;
	}

	// ---- Shortcuts ----

	private KeyBox Key(string now, string name, Action<string> set)
	{
		KeyBox k = new KeyBox(now, name) { Size = new Size(S(150), S(32)) };
		k.Picked += delegate(string v) { set(v); Changed(); };
		return k;
	}

	private int ShortcutsTab(int left, int y, int wide)
	{
		Put(page, "Click a box, then press the keys you want. Backspace clears it.", left, y, wide, 13, false, Gfx.Dim);
		y += S(32);
		y = Title("Move windows around", left, y, wide);
		y = Rows(left, y, wide, new[]
		{
			new Line_("Full screen and back", "The app you're in fills the screen. Press again for the split", Key(xFull, "Full screen and back", v => xFull = v)),
			new Line_("Next size", "Steps through 1/4, 1/3, 1/2, 2/3 and 3/4", Key(xSize, "Next size", v => xSize = v)),
			new Line_("Swap places", "Trades places with the app next to it", Key(xSwap, "Swap places", v => xSwap = v)),
			new Line_("Free my windows", "Lets go of everything so you can drag it anywhere. Press again to hold", Key(xFree, "Free my windows", v => xFree = v))
		});
		y = Title("Jump to an app" + (editing == string.Empty ? string.Empty : " in " + Settings.Label(editing)), left, y, wide);
		Put(page, "Tab number means Alt and the number you see on its tab.", left, y - S(6), wide, 13, false, Gfx.Dim);
		y += S(22);
		y = Rows(left, y, wide, draft.Apps.Select(delegate(AppDef a)
		{
			return new Line_(a.Name, null, Key(a.Hotkey, "Shortcut for " + a.Name, v => { a.Hotkey = v; Later(); }));
		}).ToArray());
		var turns = new List<Line_>();
		foreach (Stack each in draft.Stacks)
		{
			Stack s = each;
			if (s.Apps.Count() > 1) turns.Add(new Line_("Next tab, " + Lower(NameOfSpot(s)), string.Join(", ", s.Apps.Select(a => a.Name).ToArray()), Key(s.Next, "Next tab", v => s.Next = v)));
			if (s.Spaces.Count > 1) turns.Add(new Line_("Next group, " + Lower(NameOfSpot(s)), null, Key(s.NextSpace, "Next group", v => s.NextSpace = v)));
		}
		if (turns.Count > 0)
		{
			y = Title("Flip through tabs", left, y, wide);
			y = Rows(left, y, wide, turns.ToArray());
		}
		y = Title("With the mouse", left, y, wide);
		y = Rows(left, y, wide, new[]
		{
			new Line_("Drag the line between two apps", "Hold Shift for any size, without snapping", null),
			new Line_("Double-click the line", "Even halves. Right-click it for a list of sizes", null),
			new Line_("Drag an app to a side of the screen", "Middle of the side for a half, top or bottom of it for a quarter", null),
			new Line_("Drag an app onto another one", "They become tabs", null),
			new Line_("Hold Shift while you drop an app", "It stays right where you let go, until the next layout key", null),
			new Line_("Click an app's maximize button", "Full screen, and back", null)
		});
		Put(page, "The Stream Deck has its own shortcuts, so nothing you change here breaks its keys.", left, y - S(8), wide, 12, false, Gfx.Dim);
		return y + S(22);
	}

	private static string Lower(string t) { return t.Length == 0 ? t : char.ToLowerInvariant(t[0]) + t.Substring(1); }

	// ---- General ----

	private int GeneralTab(int left, int y, int wide)
	{
		Toggle start = new Toggle(startUp, "Start with Windows");
		start.Changed += delegate { startUp = start.On; Changed(); };
		Slider strip = new Slider(10, 40, draft.TabWidth, "Tab width");
		strip.Changed += delegate(int v) { draft.TabWidth = v; Changed(); };
		Slider gap = new Slider(0, 30, xGap, "Space between apps");
		gap.Changed += delegate(int v) { xGap = v; Changed(); };
		Toggle bar = new Toggle(draft.UseTaskbar, "Use the taskbar's space");
		bar.Changed += delegate { draft.UseTaskbar = bar.On; Changed(); };
		Toggle auto = new Toggle(xAuto, "Update by itself");
		auto.Changed += delegate { xAuto = auto.On; Changed(); };
		updateButton = new PushButton("Check for updates", false) { Size = new Size(S(150), S(32)) };
		updateButton.Click += delegate { LookNow(); };
		PushButton folder = new PushButton("Open folder", false) { Size = new Size(S(150), S(32)) };
		folder.Click += delegate { try { Process.Start("explorer.exe", "\"" + Settings.Dir + "\""); } catch (Exception e) { Settings.Log(e.ToString()); } };
		Picker theme = new Picker(new[] { "dark", "light", "windows" }, new[] { "Dark", "Light", "Match Windows" }, xTheme, "Theme") { Size = new Size(S(150), S(32)) };
		theme.Changed += delegate(string v) { xTheme = v; Wear(v); Changed(); };
		y = Title("Updates", left, y, wide);
		Line_ version = new Line_("Version " + Online.Mine.ToString(2), Online.State, updateButton);
		y = Rows(left, y, wide, new[]
		{
			version,
			new Line_("Update by itself", "Looks for a new version every hour and switches to it when you're not in a game", auto)
		});
		y = Title("Look", left, y, wide);
		y = Rows(left, y, wide, new[]
		{
			new Line_("Theme", "Changes this window, the tabs and the menus", theme),
			new Line_("Tab width", "How wide the strip of tabs is", strip),
			new Line_("Space between apps", "0 makes them touch each other", gap),
			new Line_("Use the taskbar's space", "For a taskbar that hides itself", bar)
		});
		y = Title("Sliver", left, y, wide);
		y = Rows(left, y, wide, new[]
		{
			new Line_("Start with Windows", null, start),
			new Line_("Sliver's folder", "Layout files, the log and older versions", folder)
		});
		updateHint = version.Below;
		ShowUpdate();
		return y;
	}

	// ---- building blocks ----

	private class Line_
	{
		public readonly string Name, Hint;

		public readonly Control Control;

		public Label Below;   // the hint, once it's on the page

		public Line_(string name, string hint, Control control) { Name = name; Hint = hint; Control = control; }
	}

	private int Title(string text, int left, int y, int wide)
	{
		Put(page, text, left, y, wide, 17, true, Gfx.Text);
		return y + S(34);
	}

	private int Rows(int left, int y, int wide, Line_[] lines)
	{
		CardPanel card = new CardPanel();
		int h = S(6);
		foreach (Line_ l in lines)
		{
			int tall = S(l.Hint == null ? 44 : 56), room = wide - S(48) - (l.Control == null ? 0 : l.Control.Width);
			Put(card, l.Name, S(16), h + S(l.Hint == null ? 11 : 8), room, 14, false, Gfx.Text);
			if (l.Hint != null) l.Below = Put(card, l.Hint, S(16), h + S(29), room, 12, false, Gfx.Dim);
			if (l.Control != null)
			{
				l.Control.Location = new Point(wide - S(16) - l.Control.Width, h + (tall - l.Control.Height) / 2);
				card.Controls.Add(l.Control);
				l.Control.BringToFront();
			}
			h += tall;
		}
		card.Bounds = new Rectangle(left, y, wide, h + S(6));
		page.Controls.Add(card);
		return y + card.Height + S(22);
	}

	private bool Sure(int apps, string what)
	{
		return apps == 0 || MessageBox.Show(this, "Remove " + what + " and its " + apps + ((apps != 1) ? " apps" : " app") + " from this layout?\n\nThe apps themselves aren't touched.", "Sliver", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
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
			Say(appDef.Name + " is already in this layout: " + Lower(NameOfSpot(appDef.Stack)) + ".", Gfx.Bad);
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
			Name = "Next tab, " + Lower(NameOfSpot(x)),
			Key = x.Next
		}));
		list.AddRange(from x in draft.Stacks
			where x.Spaces.Count > 1
			select new
			{
				Name = "Next group, " + Lower(NameOfSpot(x)),
				Key = x.NextSpace
			});
		foreach (var x in new[] { new { Name = "Full screen and back", Key = xFull }, new { Name = "Next size", Key = xSize }, new { Name = "Swap places", Key = xSwap }, new { Name = "Free my windows", Key = xFree } }) list.Add(x);
		var grouping = (from u in list
			where u.Key != string.Empty
			group u by u.Key).FirstOrDefault(g => g.Count() > 1);
		if (grouping != null)
		{
			Say(grouping.ElementAt(0).Name + " and " + grouping.ElementAt(1).Name + " both use " + grouping.Key + ".", Gfx.Bad);
			return false;
		}
		draft.AssignScreens();
		Stack over = draft.Stacks.FirstOrDefault(x => x.Mon != null && draft.Stacks.Any(z => z != x && z.Mon != null && z.Mon.DeviceName == x.Mon.DeviceName && RectangleF.Intersect(z.Fine, x.Fine).Width > 1 && RectangleF.Intersect(z.Fine, x.Fine).Height > 1));
		if (over != null)
		{
			Say("Two spots on the " + Settings.Describe(over.Mon).ToLowerInvariant() + " overlap.", Gfx.Bad);
			return false;
		}
		try
		{
			if (startUp != Manager.StartsWithWindows)
			{
				Manager.StartsWithWindows = startUp;
			}
			manager.HoldKeys(false);
			Settings.FullKey = xFull; Settings.SizeKey = xSize; Settings.SwapKey = xSwap; Settings.FreeKey_ = xFree; Settings.Gap = xGap; Settings.Theme = xTheme; Settings.Auto = xAuto;
			manager.Apply(draft);
			ReadExtras();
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
			Say("Saved, but " + string.Join(" and ", manager.Taken.ToArray()) + ((manager.Taken.Count <= 1) ? " is" : " are") + " taken by another program.", Gfx.Warn);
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
			return draft.ToText() != saved || startUp != Manager.StartsWithWindows || ExtrasChanged;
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
		int v = Gfx.Light ? 0 : 1;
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
			SetWindowTheme(h, Gfx.Light ? "Explorer" : "DarkMode_Explorer", null);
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

	[StructLayout(LayoutKind.Sequential)]
	private struct MINMAX { public Point Reserved, MaxSize, MaxPos, MinTrack, MaxTrack; }

	[DllImport("user32", EntryPoint = "SendMessageTimeoutW")]
	private static extern IntPtr AskSize(IntPtr h, int msg, IntPtr w, ref MINMAX l, int flags, int ms, out IntPtr result);

	// The smallest an app lets itself be, so the line stops there instead of leaving two apps on top of each other.
	public static Size MinSize(IntPtr h)
	{
		MINMAX m = default(MINMAX);
		IntPtr result;
		if (IsHungAppWindow(h) || AskSize(h, 0x24, IntPtr.Zero, ref m, 2, 80, out result) == IntPtr.Zero) return Size.Empty;
		return m.MinTrack.X < 0 || m.MinTrack.Y < 0 || m.MinTrack.X > 3000 || m.MinTrack.Y > 3000 ? Size.Empty : new Size(m.MinTrack);
	}

	[DllImport("user32")]
	private static extern bool SystemParametersInfo(uint what, uint a, IntPtr b, uint how);

	[DllImport("user32", EntryPoint = "SystemParametersInfoW")]
	private static extern bool AskInfo(uint what, uint a, out int b, uint how);

	// Only until sign-out, nothing is saved in Windows
	public static bool SetSnap(bool on)
	{
		int now;
		SystemParametersInfo(0x83u, on ? 1u : 0u, new IntPtr(on ? 1 : 0), 0u);
		return AskInfo(0x82u, 0u, out now, 0u) && (now != 0) == on;
	}

	public static bool ShiftDown() { return GetAsyncKeyState(16) < 0; }

	public static IntPtr Above(IntPtr h) { return GetWindow(h, 3u); }

	[DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);

	[DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint kind);

	[StructLayout(LayoutKind.Sequential)] private struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public Point At; }

	[DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CURSORINFO i);

	[DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] private static extern int DwmGetInt(IntPtr h, int what, out int v, int size);

	public static IntPtr TopAt(Point p) { return GetAncestor(WindowFromPoint(p), 2); }

	// The mouse shows a resize arrow
	public static bool Arrows(bool upright)
	{
		var i = new CURSORINFO { Size = Marshal.SizeOf(typeof(CURSORINFO)) };
		return GetCursorInfo(ref i) && i.Cursor == (upright ? Cursors.SizeWE : Cursors.SizeNS).Handle;
	}

	// Suspended Store apps count as visible windows, but nobody can see them
	public static bool Cloaked(IntPtr h)
	{
		int v;
		try { return DwmGetInt(h, 14, out v, 4) == 0 && v != 0; } catch (Exception) { return false; }
	}

	public static bool OnTop(IntPtr h) { return (GetWindowLong(h, -20) & 8) != 0; }

	// What you see of a window, without the invisible border around it
	public static Rectangle Seen(IntPtr h)
	{
		RECT r;
		return DwmGetWindowAttribute(h, 9, out r, 16) == 0 && r.Rect.Width > 0 ? r.Rect : RectOf(h);
	}

	public static bool LeftDown() { return GetAsyncKeyState(GetSystemMetrics(23) != 0 ? 2 : 1) < 0; }

	[DllImport("user32")]
	private static extern int GetSystemMetrics(int i);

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
		return IsIconic(h) || (GetWindowRect(h, out r) && ((r.Rect.Width >= 440 && r.Rect.Height >= 320) || (Held.Contains(h) && r.Rect.Width >= 100 && r.Rect.Height >= 100)));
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

	// Windows Sliver has placed. A quarter of a small monitor makes them smaller than most main windows.
	public static readonly HashSet<IntPtr> Held = new HashSet<IntPtr>();

	public static void Place(IntPtr h, Rectangle r, IntPtr after)
	{
		Held.Add(h);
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

// ---- 3.0: moving things around by hand ----

// The line between zones. Everything on it moves together.
internal class Line
{
	public Mon Mon;

	public bool Upright;   // apps side by side

	public float At, From, To;   // percent of the monitor

	public readonly List<Stack> Before = new List<Stack>(), After = new List<Stack>();

	public IEnumerable<Stack> Both { get { return Before.Concat(After); } }

	private static bool Tabs(Stack s) { return s.Open().Count > 1 || s.OpenSpaces().Count > 1; }

	// Where the mouse can grab it. It keeps off the tabs when they're right beside it.
	public Rectangle Bar
	{
		get
		{
			Rectangle w = Mon.WorkingArea;
			int at = Upright ? w.X + (int)Math.Round(w.Width * At / 100f) : w.Y + (int)Math.Round(w.Height * At / 100f);
			int a = Upright ? w.Y + (int)Math.Round(w.Height * From / 100f) : w.X + (int)Math.Round(w.Width * From / 100f);
			int b = Upright ? w.Y + (int)Math.Round(w.Height * To / 100f) : w.X + (int)Math.Round(w.Width * To / 100f);
			int half = Tiles.Gap / 2, more = Math.Max(0, (int)(12 * Math.Max(1f, Native.ScaleAt(new Point(w.X + 10, w.Y + 10)))) - 2 * half);
			bool left = Upright && Before.Any(s => s.Right && Tabs(s)), right = Upright && After.Any(s => !s.Right && Tabs(s));
			int lo = left == right ? more / 2 : left ? 0 : more, from = at - half - lo, thick = 2 * half + more;
			return Upright ? new Rectangle(from, a, thick, b - a) : new Rectangle(a, from, b - a, thick);
		}
	}
}

internal static class Tiles
{
	private const float Near = 0.3f;

	public static readonly float[] Stops = { 25f, 100f / 3, 50f, 200f / 3, 75f };

	public static readonly string[] StopNames = { "1/4", "1/3", "1/2", "2/3", "3/4" };

	public static int Gap { get { return Settings.Gap / 2 * 2; } }

	public static string NameOf(float share)
	{
		int i = Array.FindIndex(Stops, s => Math.Abs(s - share) < 0.5f);
		return i < 0 ? Math.Round(share) + "%" : StopNames[i];
	}

	public static bool Same(float a, float b) { return Math.Abs(a - b) < Near; }

	private static bool Overlap(float a1, float a2, float b1, float b2) { return Math.Min(a2, b2) - Math.Max(a1, b1) > Near; }

	public static Rectangle Pixels(Rectangle w, RectangleF r)
	{
		int half = Gap / 2;
		int left = w.X + (int)Math.Round(w.Width * r.Left / 100f) + (r.Left > Near ? half : 0);
		int top = w.Y + (int)Math.Round(w.Height * r.Top / 100f) + (r.Top > Near ? half : 0);
		int right = w.X + (int)Math.Round(w.Width * r.Right / 100f) - (r.Right < 100 - Near ? half : 0);
		int bottom = w.Y + (int)Math.Round(w.Height * r.Bottom / 100f) - (r.Bottom < 100 - Near ? half : 0);
		return Rectangle.FromLTRB(left, top, right, bottom);
	}

	// Puts one of Sliver's own windows right above the apps in these zones, but under any other window that covers it there.
	public static void Over(Form f, List<Stack> zones, IEnumerable<IntPtr> fronts, bool always)
	{
		var mine = new HashSet<IntPtr>(zones.SelectMany(s => s.Apps).Where(a => a.IsOpen && !a.Free).SelectMany(a => a.Windows.Concat(new[] { a.Hwnd })));
		var must = new HashSet<IntPtr>(fronts);
		IntPtr last = IntPtr.Zero, after = IntPtr.Zero;
		bool found = false, met = false, right = false;
		Rectangle r = f.Bounds;
		Native.EnumWindows(delegate(IntPtr h, IntPtr x)
		{
			if (h == f.Handle) { met = true; return true; }
			if (mine.Contains(h) || must.Contains(h))
			{
				if (!found) { found = true; after = last; right = met; }
				must.Remove(h);
				if (must.Count == 0) return false;
			}
			else
			{
				if (!Native.IsWindowVisible(h)) return true;
				Control c = Control.FromHandle(h);
				if (c is Strip || c is Ghost) return true;
				if (found && !always && Native.RectOf(h).IntersectsWith(r) && !Native.Cloaked(h)) found = false;
			}
			last = h;
			met = false;
			return true;
		}, IntPtr.Zero);
		if (!found || right) return;
		if (after != IntPtr.Zero && Native.OnTop(after)) after = IntPtr.Zero;
		Native.SetWindowPos(f.Handle, after, 0, 0, 0, 0, 0x213u);
	}

	// Grows zones into empty room next to them, sideways first.
	public static List<RectangleF> Fill(List<RectangleF> all, List<bool> fixedSize = null)
	{
		List<RectangleF> list = all.ToList();
		for (int i = 0; i < list.Count; i++)
		{
			if (fixedSize != null && fixedSize[i]) continue;
			RectangleF me = list[i];
			List<RectangleF> others = list.Where((x, n) => n != i).ToList();
			var row = others.Where(o => Overlap(o.Top, o.Bottom, me.Top, me.Bottom)).ToList();
			float l = row.Where(o => o.Right <= me.Left + Near).Select(o => o.Right).DefaultIfEmpty(0f).Max();
			float r = row.Where(o => o.Left >= me.Right - Near).Select(o => o.Left).DefaultIfEmpty(100f).Min();
			me = RectangleF.FromLTRB(l, me.Top, r, me.Bottom);
			var col = others.Where(o => Overlap(o.Left, o.Right, me.Left, me.Right)).ToList();
			float t = col.Where(o => o.Bottom <= me.Top + Near).Select(o => o.Bottom).DefaultIfEmpty(0f).Max();
			float b = col.Where(o => o.Top >= me.Bottom - Near).Select(o => o.Top).DefaultIfEmpty(100f).Min();
			list[i] = RectangleF.FromLTRB(me.Left, t, me.Right, b);
		}
		return list;
	}

	public static List<Stack> OpenOn(Settings cfg, Mon m)
	{
		return cfg.Stacks.Where(s => s.Mon != null && s.Mon.DeviceName == m.DeviceName && s.Now != null && s.Now.Front != null && s.Now.Front.IsOpen).ToList();
	}

	public static List<Line> Lines(Settings cfg)
	{
		var lines = new List<Line>();
		foreach (Mon m in cfg.Stacks.Where(s => s.Mon != null).Select(s => s.Mon).GroupBy(x => x.DeviceName).Select(g => g.First()))
		{
			List<Stack> open = OpenOn(cfg, m);
			if (open.Count < 2 || open.Any(s => s.Full)) continue;
			var room = open.ToDictionary(s => s, s => s.Room);
			foreach (bool up in new[] { true, false })
			{
				Func<Stack, float> lo = s => up ? room[s].Left : room[s].Top, hi = s => up ? room[s].Right : room[s].Bottom;
				Func<Stack, float> from = s => up ? room[s].Top : room[s].Left, to = s => up ? room[s].Bottom : room[s].Right;
				var used = new HashSet<Stack>();
				foreach (Stack first in open.OrderBy(from))
				{
					if (used.Contains(first) || hi(first) > 100 - Near) continue;
					var line = new Line { Mon = m, Upright = up, At = hi(first) };
					line.Before.Add(first);
					for (bool more = true; more; )   // everything that touches it from either side comes along
					{
						more = false;
						foreach (Stack s in open)
						{
							if (!line.After.Contains(s) && Same(lo(s), line.At) && line.Before.Any(b => Overlap(from(b), to(b), from(s), to(s)))) { line.After.Add(s); more = true; }
							if (!line.Before.Contains(s) && Same(hi(s), line.At) && line.After.Any(b => Overlap(from(b), to(b), from(s), to(s)))) { line.Before.Add(s); more = true; }
						}
					}
					foreach (Stack s in line.Before) used.Add(s);
					if (line.After.Count == 0) continue;
					line.From = line.Both.Min(from);
					line.To = line.Both.Max(to);
					lines.Add(line);
				}
			}
		}
		return lines;
	}

	// Quarters, thirds and halves pull the line in when it's close.
	public static float Snap(Line line, float at)
	{
		Rectangle w = line.Mon.WorkingArea;
		float near = 26 * Math.Max(1f, Native.ScaleAt(new Point(w.X + 10, w.Y + 10))) * 100f / (line.Upright ? w.Width : w.Height);
		float stop = Stops.OrderBy(s => Math.Abs(s - at)).First();
		return Math.Abs(stop - at) < near ? stop : at;
	}

	// How far the line can go before an app on it gets smaller than it allows.
	public static void Limits(Line line, out float lo, out float hi)
	{
		Rectangle w = line.Mon.WorkingArea;
		float all = line.Upright ? w.Width : w.Height;
		Func<Stack, float> least = delegate(Stack s)
		{
			int most = 0;
			foreach (AppDef a in s.Open())
			{
				Size m = Native.MinSize(a.Hwnd);
				most = Math.Max(most, line.Upright ? m.Width : m.Height);
			}
			most = Math.Min(most, (int)(all * 0.6f)) + (line.Upright && s.Open().Count > 1 ? s.TabWidth : 0) + Gap;
			int floor = (int)((line.Upright ? 340 : 220) * Math.Max(1f, Native.ScaleAt(new Point(w.X + 10, w.Y + 10))));   // any thinner and nothing in it is readable
			return Math.Min(48f, Math.Max(floor, most) * 100f / all);
		};
		lo = line.Before.Max(s => (line.Upright ? s.Room.Left : s.Room.Top) + least(s));
		hi = line.After.Min(s => (line.Upright ? s.Room.Right : s.Room.Bottom) - least(s));
		if (lo > hi) lo = hi = line.At;
	}

	public static void Move(Settings cfg, Line line, float at)
	{
		foreach (Stack s in cfg.Stacks.Where(x => x.Mon != null && x.Mon.DeviceName == line.Mon.DeviceName))
		{
			RectangleF f = s.Fine;
			bool before = Same(line.Upright ? f.Right : f.Bottom, line.At), after = Same(line.Upright ? f.Left : f.Top, line.At);
			bool open = line.Both.Contains(s);
			if (!open && s.Apps.Any(a => a.IsOpen)) continue;   // an open zone that isn't on this line
			if (line.Before.Contains(s) || (!open && before)) f = line.Upright ? RectangleF.FromLTRB(f.Left, f.Top, at, f.Bottom) : RectangleF.FromLTRB(f.Left, f.Top, f.Right, at);
			else if (line.After.Contains(s) || (!open && after)) f = line.Upright ? RectangleF.FromLTRB(at, f.Top, f.Right, f.Bottom) : RectangleF.FromLTRB(f.Left, at, f.Right, f.Bottom);
			if (f.Width > 4 && f.Height > 4) s.Fine = f;
		}
	}
}

// Where a dragged app would land, and what that does to the zones around it.
internal class Landing
{
	public Mon Mon;

	public Stack Join;   // becomes a tab here

	public string Name;

	public RectangleF Spot;   // its own place, once the others have made room

	public readonly List<KeyValuePair<Stack, RectangleF>> Others = new List<KeyValuePair<Stack, RectangleF>>();

	public readonly List<Stack> Folded = new List<Stack>();   // no room left: their apps become tabs beside the dragged one

	public bool Exact;

	public Rectangle Pixels { get { return Join != null ? Join.Area : Tiles.Pixels(Mon.WorkingArea, Spot); } }

	private const float Small = 20f;

	public static Landing At(Settings cfg, AppDef app, Mon m, Point p)
	{
		Rectangle w = m.WorkingArea;
		float x = (p.X - w.X) * 100f / w.Width, y = (p.Y - w.Y) * 100f / w.Height;
		float edge = 6f;
		bool left = x < edge, right = x > 100 - edge, low = y > 100 - edge;
		List<Stack> open = Tiles.OpenOn(cfg, m);
		bool alone = open.All(s => s.Open().All(a => a == app));
		if (alone && !left && !right && !low) return open.Count > 0 && !app.Free && !app.Stack.Exact ? null : new Landing { Mon = m, Spot = new RectangleF(0, 0, 100, 100), Name = "Whole screen" };
		if (open.Any(s => s.Full)) left = right = low = false;
		if (left || right || low)
		{
			bool top = !low && y < 28, bottom = !low && y > 72;
			if (low) { left = x < 28; right = x > 72; bottom = left || right; }
			if (low && !bottom) return Split(cfg, app, m, new RectangleF(0, 50, 100, 50), "Bottom half");
			var r = new RectangleF(right ? 50 : 0, bottom ? 50 : 0, 50, top || bottom ? 50 : 100);
			string side = right ? "right" : "left";
			return Split(cfg, app, m, r, top ? "Top " + side + " quarter" : bottom ? "Bottom " + side + " quarter" : right ? "Right half" : "Left half");
		}
		Stack over = open.FirstOrDefault(s => !s.Covered && s.Room.Contains(x, y));
		if (over == null || (over == app.Stack && !app.Free)) return null;
		return new Landing { Mon = m, Join = over, Name = "Tab with " + over.Now.Front.Name };
	}

	private static bool Hit(RectangleF a, RectangleF b) { RectangleF i = RectangleF.Intersect(a, b); return i.Width >= 0.3f && i.Height >= 0.3f; }

	public static bool Same(RectangleF a, RectangleF b) { return Tiles.Same(a.Left, b.Left) && Tiles.Same(a.Top, b.Top) && Tiles.Same(a.Right, b.Right) && Tiles.Same(a.Bottom, b.Bottom); }

	public static Landing Split(Settings cfg, AppDef app, Mon m, RectangleF want, string name)
	{
		var land = new Landing { Mon = m, Name = name };
		var zones = Tiles.OpenOn(cfg, m).Where(s => s.Open().Any(a => a != app)).ToList();
		var old = Tiles.OpenOn(cfg, m).FirstOrDefault(s => s == app.Stack && !zones.Contains(s));
		var rooms = zones.ToDictionary(s => s, s => s.Full ? s.Fine : s.Room);
		var pushed = new List<Stack>();
		bool half = want.Width > 99 || want.Height > 99;
		land.Exact = !half || zones.Count == 0;
		if (half && rooms.Values.Any(x => Hit(x, want)))
		{
			// the rest keep their arrangement, squeezed into the other half
			float l = rooms.Values.Min(r => r.Left), t = rooms.Values.Min(r => r.Top), rr = rooms.Values.Max(r => r.Right), b = rooms.Values.Max(r => r.Bottom);
			var to = want.Width > 99 ? new RectangleF(0, 100 - want.Height - want.Y, 100, 100 - want.Height) : new RectangleF(100 - want.Width - want.X, 0, 100 - want.Width, 100);
			var next = zones.ToDictionary(s => s, s => RectangleF.FromLTRB(to.X + (rooms[s].Left - l) / (rr - l) * to.Width, to.Y + (rooms[s].Top - t) / (b - t) * to.Height, to.X + (rooms[s].Right - l) / (rr - l) * to.Width, to.Y + (rooms[s].Bottom - t) / (b - t) * to.Height));
			if (next.Values.Any(r => r.Width < Small || r.Height < Small))
			{
				bool rows = to.Height >= to.Width;
				int n = 0;
				foreach (Stack s in zones.OrderBy(s => rooms[s].Top).ThenBy(s => rooms[s].Left).ToList())
				{
					next[s] = rows ? new RectangleF(to.X, to.Y + to.Height * n / zones.Count, to.Width, to.Height / zones.Count) : new RectangleF(to.X + to.Width * n / zones.Count, to.Y, to.Width / zones.Count, to.Height);
					n++;
				}
			}
			rooms = next;
		}
		else foreach (Stack s in zones)
		{
			RectangleF r = rooms[s];
			if (!Hit(r, want)) continue;
			var cuts = new[]
			{
				RectangleF.FromLTRB(r.Left, r.Top, Math.Min(r.Right, want.Left), r.Bottom),
				RectangleF.FromLTRB(Math.Max(r.Left, want.Right), r.Top, r.Right, r.Bottom),
				RectangleF.FromLTRB(r.Left, r.Top, r.Right, Math.Min(r.Bottom, want.Top)),
				RectangleF.FromLTRB(r.Left, Math.Max(r.Top, want.Bottom), r.Right, r.Bottom)
			}.Where(c => c.Width >= Small && c.Height >= Small).OrderByDescending(c => (int)(c.Width * c.Height)).ToList();
			RectangleF left = old == null ? RectangleF.Empty : old.Full ? old.Fine : old.Room;   // what the dragged app leaves empty
			if (cuts.Count > 0 && left.Width * left.Height > cuts[0].Width * cuts[0].Height + 1 && !Hit(left, want) && zones.Count(z => Hit(rooms[z], want)) == 1) rooms[s] = left;
			else if (cuts.Count > 0) rooms[s] = cuts[0];
			else pushed.Add(s);
		}
		if (pushed.Count == 1 && old != null) rooms[pushed[0]] = old.Full ? old.Fine : old.Room;   // they trade places
		else land.Folded.AddRange(pushed);
		// The others take the empty room they can reach. The dragged one stays the size it was dropped at.
		var list = zones.Where(s => !land.Folded.Contains(s)).ToList();
		var all = Tiles.Fill(list.Select(s => rooms[s]).Concat(new[] { want }).ToList(), list.Select(s => s.Exact && Same(rooms[s], s.Fine)).Concat(new[] { true }).ToList());
		for (int i = 0; i < list.Count; i++) land.Others.Add(new KeyValuePair<Stack, RectangleF>(list[i], all[i]));
		land.Spot = all[list.Count];
		return land;
	}
}

internal partial class Manager
{
	// Arrangements made by hand, per layout. They survive a game opening and closing, and end with the next layout key.
	private readonly Dictionary<string, string> kept = new Dictionary<string, string>();

	private readonly List<Grip> grips = new List<Grip>();

	private readonly Timer soon = new Timer { Interval = 30 };

	private readonly Timer lift = new Timer { Interval = 20 };

	private readonly Timer near = new Timer { Interval = 20 };

	private readonly Timer watch = new Timer { Interval = 15 };

	private Native.WinEventProc onMove;

	private IntPtr moveHook;

	private Panes panes;

	private DropBox box;

	private HotkeyWindow freeKey;

	private bool freeKeyOn;

	private static readonly string DefaultDir = Path.Combine(Settings.LayoutDir, "Defaults");

	private void StartTiles()
	{
		panes = new Panes();
		box = new DropBox();
		freeKey = new HotkeyWindow(delegate { }, delegate { }, delegate { }, delegate { }, delegate { });
		Stack.Placed = delegate { soon.Stop(); soon.Start(); };
		soon.Tick += delegate { soon.Stop(); ShowGrips(); };
		lift.Tick += delegate { if (Native.MouseDown()) return; lift.Stop(); Lift(); };   // as soon as the click is over
		near.Tick += delegate { Near(); };
		near.Start();
		watch.Tick += delegate { WatchDrag(); };
		onMove = delegate(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
		{
			try { if (ev == 0xA) DragStarts(h); else DragEnds(); }
			catch (Exception e) { Settings.Log(e.ToString()); }
		};
		moveHook = Native.SetWinEventHook(0xAu, 0xBu, IntPtr.Zero, onMove, 0u, 0u, 2u);
		KeepDefaults();
	}

	private void StopTiles()
	{
		watch.Stop();
		soon.Stop();
		lift.Stop();
		dragged = null;
		box.Hide();
		foreach (Grip g in grips) g.Hide();
	}

	private void EndTiles()
	{
		StopTiles();
		near.Stop();
		WindowsSnap(true);
		Native.UnhookWinEvent(moveHook);
		FreeKeyOn(false);
		foreach (Grip g in grips) g.Dispose();
		panes.Dispose();
		box.Dispose();
	}

	// The layouts as they were before anything was dragged, for "Reset this layout"
	private static void KeepDefaults()
	{
		try
		{
			if (!Directory.Exists(Settings.LayoutDir)) return;
			Directory.CreateDirectory(DefaultDir);
			foreach (string n in Settings.Layouts())
			{
				string to = Path.Combine(DefaultDir, n + ".ini");
				if (!File.Exists(to)) File.Copy(Settings.FileOf(n), to);
			}
		}
		catch (Exception e) { Settings.Log(e.ToString()); }
	}

	private void FreeKeyOn(bool on)
	{
		if (on == freeKeyOn || freeKey == null) return;
		freeKeyOn = on;
		freeKey.Clear();
		if (!on) return;
		Action flip = delegate
		{
			TogglePause();
			Say(paused ? "Windows are free" : "Windows are held again");
		};
		freeKey.Add("Ctrl+Alt+Shift+P", flip);   // the Stream Deck's
		if (Settings.FreeKey_ != string.Empty) freeKey.Add(Settings.FreeKey_, flip);
	}

	private static string With(string text, string key) { return string.IsNullOrEmpty(key) ? text : text + "   (" + key + ")"; }

	private void TileMenu(ToolStripItemCollection items)
	{
		if (!paused)
		{
			Item(items, With("Full screen / split", Settings.FullKey), false, delegate { FullOrSplit(); });
			Item(items, With("Next size", Settings.SizeKey), false, delegate { NextSize(); });
			Item(items, With("Swap places", Settings.SwapKey), false, delegate { Swap(); });
		}
		if (kept.ContainsKey(Showing())) Item(items, "Keep this arrangement for " + Settings.Label(Showing()), false, delegate { KeepIt(); });
		if (Showing() != string.Empty) Item(items, "Reset " + Settings.Label(Showing()) + " to how it was", false, delegate { ResetIt(); });
	}

	private void KeepKey()
	{
		if (!kept.ContainsKey(Showing())) { Say("Nothing new to keep"); return; }
		KeepIt();
		Say("Kept for " + Settings.Label(Showing()));
	}

	private void ResetKey()
	{
		if (Showing() == string.Empty) return;
		ResetIt();
		Say(Settings.Label(Showing()) + " is back to how it was");
	}

	private void KeepIt()
	{
		File.WriteAllText(cfg.File_, cfg.ToText());
		kept.Remove(Showing());
	}

	public void ResetLayout(string name)
	{
		if (name == Showing()) { ResetIt(); return; }
		string from = Path.Combine(DefaultDir, name + ".ini");
		if (File.Exists(from)) File.Copy(from, Settings.FileOf(name), true);
		kept.Remove(name);
	}

	private void ResetIt()
	{
		string from = Path.Combine(DefaultDir, Showing() + ".ini");
		if (File.Exists(from)) File.Copy(from, cfg.File_, true);
		kept.Remove(Showing());
		UseLayout();
	}

	// ---- Windows' own snapping ----

	private bool snapOff;

	// Windows would snap the window to the same edge and put its app picker on top. It's off only while one of Sliver's apps is in front.
	private void WindowsSnap(bool on)
	{
		if (on != snapOff) return;
		snapOff = !on;
		bool wanted = true;
		using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop"))
		{
			if (k != null && (k.GetValue("WindowArrangementActive") ?? "1").ToString() == "0") wanted = false;   // The owner's own choice in Windows
		}
		if (!Native.SetSnap(on && wanted) && !snapTold) { snapTold = true; Settings.Log("Windows' own snapping can't be switched from here"); }
	}

	private bool snapTold;

	// The maximize button of an app in a split does what the full screen key does.
	private bool Maximized(IntPtr fg)
	{
		AppDef a = apps.FirstOrDefault(x => x.IsOpen && x.Hwnd == fg);
		if (a == null || dragged != null || Native.MouseDown() || !Native.IsZoomed(fg) || a.Stack.Now != a.Space || a.Space.Front != a || !a.Stack.Rested(fg) || a.Stack.Mon == null || Tiles.OpenOn(cfg, a.Stack.Mon).Count < 2) return false;
		Native.ShowWindow(fg, 4);
		FullOrSplit();
		return true;
	}

	// ---- the line you can drag ----

	// A window's resize edge reaches 7 pixels past what you see, so an app in front of its tabs would swallow half of them.
	// The tabs and the lines go right above the apps, and stay below any other window that covers them.
	private void Lift()
	{
		if (paused || cfg == null || Native.MouseDown()) return;   // not while something is being dragged. Tick comes by right after
		foreach (Stack s in cfg.Stacks.ToArray())
		{
			if (s.Strip == null || !s.Strip.Visible || s.Now == null || s.Now.Front == null || !s.Now.Front.IsOpen || s.Mon == null) continue;
			IntPtr front = s.Now.Front.Hwnd;
			if (Native.CoversMonitor(front)) { Native.SetWindowPos(s.Strip.Handle, front, 0, 0, 0, 0, 0x213u); continue; }   // a full-screen video
			Tiles.Over(s.Strip, Tiles.OpenOn(cfg, s.Mon), new[] { front }, false);
		}
		foreach (Grip g in grips) if (g.Visible) g.Lift(cfg);
		// The keyboard always belongs to an app, never to a line or the tabs
		Control c = Control.FromHandle(Native.GetForegroundWindow());
		if (!(c is Strip || c is Grip) || Native.MouseDown()) return;
		IntPtr top = IntPtr.Zero;
		Native.EnumWindows(delegate(IntPtr h, IntPtr l)
		{
			if (apps.Any(a => a.Hwnd == h && a.IsOpen && a.Space.Front == a)) top = h;
			return top == IntPtr.Zero;
		}, IntPtr.Zero);
		if (top != IntPtr.Zero) Native.Focus(top);
	}

	// The mouse is on a line or the tabs, but an app is in front of them: bring them up right now.
	private void Near()
	{
		if (paused || cfg == null || Native.MouseDown()) return;
		Point p = Cursor.Position;
		foreach (Grip g in grips)
		{
			if (!g.Visible || !g.Close(p)) continue;
			IntPtr top = Native.TopAt(p);
			if (top == g.Handle) { g.Feel(p); return; }
			if (!apps.Any(a => !a.Free && (a.Hwnd == top || a.Windows.Contains(top)))) return;   // some other window is really there
			if (g.Bounds.Contains(p)) g.Lift(cfg);
			else if (g.Reach(p)) g.Lift(cfg);
			else return;
			if (Native.TopAt(p) == g.Handle) g.Feel(p);
			return;
		}
		foreach (Stack s in cfg.Stacks)
		{
			if (s.Strip == null || !s.Strip.Visible || !s.Strip.Bounds.Contains(p)) continue;
			IntPtr top = Native.TopAt(p);
			if (top != s.Strip.Handle && apps.Any(a => !a.Free && (a.Hwnd == top || a.Windows.Contains(top))) && !Native.CoversMonitor(top)) Lift();
			return;
		}
	}

	private void ShowGrips()
	{
		List<Line> lines = paused || cfg == null ? new List<Line>() : Tiles.Lines(cfg);
		while (grips.Count < lines.Count) grips.Add(new Grip(this));
		for (int i = 0; i < grips.Count; i++)
		{
			if (i < lines.Count) grips[i].Put(lines[i]);
			else grips[i].Hide();
		}
		Lift();
	}

	public Panes Panes { get { return panes; } }

	public void Commit(Line line, float at)
	{
		Tiles.Move(cfg, line, at);
		SaveSizes();
		foreach (Stack s in line.Both) s.Arrange();
		ShowGrips();
	}

	// Only the zone lines change. Everything else in the file stays as it is.
	private void SaveSizes()
	{
		string name = Showing();
		if (kept.ContainsKey(name)) { kept[name] = cfg.ToText(); return; }
		try
		{
			var lines = File.ReadAllLines(cfg.File_).ToList();
			int n = -1, at = -1;
			var edits = new List<KeyValuePair<int, string>>();
			var had = new Dictionary<int, int>();
			var starts = new List<int>();
			for (int i = 0; i < lines.Count; i++)
			{
				string l = lines[i].Trim().ToLowerInvariant();
				if (l == "[monitor]") { n++; starts.Add(i); }
				else if (l.StartsWith("zone") && l.Substring(4).TrimStart().StartsWith("=") && n >= 0) had[n] = i;
			}
			if (starts.Count != cfg.Stacks.Count) return;
			for (n = starts.Count - 1; n >= 0; n--)
			{
				Stack s = cfg.Stacks[n];
				if (had.TryGetValue(n, out at)) lines[at] = "zone = " + s.ZoneText;
				else if (s.Share != Stack.Whole) lines.Insert(starts[n] + 1, "zone = " + s.ZoneText);
			}
			File.WriteAllLines(cfg.File_, lines.ToArray());
		}
		catch (Exception e) { Settings.Log(e.ToString()); }
	}

	// ---- keys ----

	private Stack Mine()
	{
		Scan();
		IntPtr fg = Native.GetForegroundWindow();
		AppDef a = apps.FirstOrDefault(x => x.IsOpen && x.Hwnd == fg);
		if (a != null) return a.Stack;
		Mon m = Mon.All().FirstOrDefault(x => x.Bounds.Contains(Cursor.Position)) ?? Mon.All().First(x => x.Primary);
		return Tiles.OpenOn(cfg, m).FirstOrDefault() ?? cfg.Stacks.FirstOrDefault(s => s.Open().Count > 0 && s.Now != null);
	}

	private void Uncover(Stack s)
	{
		if (!s.Covered) return;
		foreach (Stack x in cfg.Stacks.ToArray()) if (x.Mon != null && s.Mon != null && x.Mon.DeviceName == s.Mon.DeviceName) x.Full = false;
		s.Full = true;   // still full screen, now with the app you picked
	}

	private void FullOrSplit()
	{
		Stack s = Mine();
		if (s == null || s.Now == null) return;
		List<Stack> there = Tiles.OpenOn(cfg, s.Mon);
		if (there.Any(x => x.Full))
		{
			foreach (Stack x in there) x.Full = false;
			foreach (Stack x in there) x.Raise();
			Glow_(s);
			return;
		}
		if (there.Count > 1)
		{
			s.Full = true;
			foreach (Stack x in there) if (x != s) x.Arrange();
			s.Raise();
			return;
		}
		// one zone with tabs: put the last two you used side by side
		AppDef other = Behind(s);
		if (other == null) { Say("Nothing to split with"); return; }
		Land(other, Landing.Split(cfg, other, s.Mon, new RectangleF(50, 0, 50, 100), "Right half"), false);
	}

	private AppDef Behind(Stack s)
	{
		List<AppDef> open = s.Open();
		AppDef found = null;
		Native.EnumWindows(delegate(IntPtr h, IntPtr l)
		{
			AppDef a = open.FirstOrDefault(x => x.Hwnd == h);
			if (a != null && a != s.Now.Front) { found = a; return false; }
			return true;
		}, IntPtr.Zero);
		return found;
	}

	private Line LineOf(Stack s)
	{
		return Tiles.Lines(cfg).Where(l => l.Both.Contains(s)).OrderBy(l => l.Upright ? 0 : 1).FirstOrDefault();
	}

	private void NextSize()
	{
		Stack s = Mine();
		if (s == null) return;
		Line line = LineOf(s);
		if (line == null) { FullOrSplit(); return; }
		bool before = line.Before.Contains(s);
		RectangleF r = s.Room;
		float start = line.Upright ? (before ? r.Left : r.Right) : (before ? r.Top : r.Bottom), now = line.Upright ? r.Width : r.Height, lo, hi;
		Tiles.Limits(line, out lo, out hi);
		foreach (float want in Tiles.Stops.Where(x => x > now + 1).Concat(Tiles.Stops.Where(x => x < now - 1)))
		{
			float at = before ? start + want : start - want;
			if (at < lo - 0.1f || at > hi + 0.1f) continue;
			Commit(line, at);
			Glow_(s);
			return;
		}
	}

	private void Swap()
	{
		Stack s = Mine();
		Line line = s == null ? null : LineOf(s);
		if (line == null) { Say("Nothing to swap with"); return; }
		Exchange(s, (line.Before.Contains(s) ? line.After : line.Before)[0]);
		Glow_(s);
	}

	private void Exchange(Stack a, Stack b)
	{
		RectangleF f = a.Fine; a.Fine = b.Fine; b.Fine = f;
		bool r = a.Right; a.Right = b.Right; b.Right = r;
		r = a.Exact; a.Exact = b.Exact; b.Exact = r;
		kept[Showing()] = cfg.ToText();
		a.Arrange();
		b.Arrange();
		ShowGrips();
	}

	private void Glow_(Stack s) { if (s.Now != null && s.Now.Front != null && s.Now.Front.IsOpen) glow.Around(Tiles.Pixels(s.Mon.WorkingArea, s.Room), s.Now.Front.Color); }

	private void Say(string text)
	{
		Mon m = Mon.All().FirstOrDefault(x => x.Bounds.Contains(Cursor.Position)) ?? Mon.All().First(x => x.Primary);
		box.Say(text, m);
	}

	public void GripMenu(Line line, Point at)
	{
		var menu = new DarkMenu();
		for (int i = 0; i < Tiles.Stops.Length; i++)
		{
			float stop = Tiles.Stops[i];
			string first = line.Before[0].Now.Front.Name, second = line.After[0].Now.Front.Name;
			Item(menu.Items, first + " " + Tiles.StopNames[i] + ", " + second + " " + Tiles.StopNames[4 - i], Tiles.Same(line.At, stop), delegate
			{
				float lo, hi;
				Tiles.Limits(line, out lo, out hi);
				Commit(line, Math.Max(lo, Math.Min(hi, stop)));
			});
		}
		menu.Items.Add(new ToolStripSeparator());
		Item(menu.Items, With("Swap places", Settings.SwapKey), false, delegate { Scan(); Exchange(line.Before[0], line.After[0]); });
		foreach (Stack s in line.Both.ToList())
		{
			Stack z = s;
			Item(menu.Items, With(z.Now.Front.Name + " full screen", Settings.FullKey), false, delegate { Activate(z.Now.Front); FullOrSplit(); });
		}
		menu.Items.Add(new ToolStripSeparator());
		if (kept.ContainsKey(Showing())) Item(menu.Items, "Keep this arrangement for " + Settings.Label(Showing()), false, delegate { KeepIt(); });
		Item(menu.Items, "Reset " + Settings.Label(Showing()) + " to how it was", false, delegate { ResetIt(); });
		menu.Show(at);
	}

	// ---- dragging an app ----

	private AppDef dragged;

	private Rectangle from;

	private Point grabbed;

	private int kind;   // 0 not sure yet, 1 moving, 2 resizing

	private Landing landing;

	private bool loose;   // Shift was down a moment ago. Fingers rarely leave the key and the mouse at the same time

	public void DragStarts(IntPtr h)
	{
		if (paused || cfg == null) return;
		Scan();
		dragged = apps.FirstOrDefault(a => a.Hwnd == h && h != IntPtr.Zero);
		if (dragged == null) return;
		from = Native.RectOf(h);
		grabbed = Cursor.Position;
		kind = 0;
		landing = null;
		loose = false;
		watch.Start();
	}

	private bool Inside() { return Rectangle.Inflate(from, -18, -18).Contains(grabbed); }

	private void WatchDrag()
	{
		if (dragged == null) { watch.Stop(); return; }
		Rectangle r = Native.RectOf(dragged.Hwnd);
		if (kind == 0 && r != from) kind = r.Size == from.Size || Inside() ? 1 : 2;
		if (kind != 1) return;
		Point p = Cursor.Position;
		loose = Native.ShiftDown();
		if (loose)
		{
			landing = null;
			box.Say("Let go to leave it here", Mon.All().FirstOrDefault(x => x.Bounds.Contains(p)) ?? Mon.All()[0]);
			return;
		}
		if (landing == null && Math.Abs(p.X - grabbed.X) + Math.Abs(p.Y - grabbed.Y) < 24) return;
		landing = Find(p);
		if (landing == null) box.Hide(); else box.Over(landing.Pixels, landing.Name, dragged.Color);
	}

	private Landing Find(Point p)
	{
		Mon m = Mon.All().FirstOrDefault(x => x.Bounds.Contains(p));
		return m == null ? null : Landing.At(cfg, dragged, m, p);
	}

	public void DragEnds()
	{
		watch.Stop();
		AppDef a = dragged;
		dragged = null;
		box.Hide();
		if (a == null || paused || !Native.IsWindow(a.Hwnd)) return;
		if (kind == 0 && Native.RectOf(a.Hwnd) != from) kind = Native.RectOf(a.Hwnd).Size == from.Size || Inside() ? 1 : 2;
		if (kind == 1)
		{
			if (loose || Native.ShiftDown())
			{
				a.Free = true;
				if (a.Space.Front == a) a.Space.Front = null;
				Scan();
				foreach (Stack s in cfg.Stacks.ToArray()) if (s.Changed) { s.Arrange(); if (s.Mon != null && a.Stack == s) s.Raise(); }
				Native.SetForegroundWindow(a.Hwnd);
				ShowGrips();
				return;
			}
			if (landing != null) { dragged = a; landing = Find(Cursor.Position); dragged = null; }
			if (landing != null) { Land(a, landing, true); return; }
			if (a.Free) return;
		}
		else if (kind == 2 && !a.Free)
		{
			// Its own edge was dragged. If that edge is on a line, the line moves there.
			Rectangle now = Native.Seen(a.Hwnd), was = a.Stack.Area;
			foreach (Line l in Tiles.Lines(cfg).Where(x => x.Both.Contains(a.Stack)))
			{
				bool before = l.Before.Contains(a.Stack);
				int edge = l.Upright ? (before ? now.Right - was.Right : now.Left - was.Left) : (before ? now.Bottom - was.Bottom : now.Top - was.Top);
				if (Math.Abs(edge) < 6) continue;
				float lo, hi;
				Tiles.Limits(l, out lo, out hi);
				Commit(l, Math.Max(lo, Math.Min(hi, Tiles.Snap(l, l.At + edge * 100f / (l.Upright ? l.Mon.WorkingArea.Width : l.Mon.WorkingArea.Height)))));
				return;
			}
		}
		if (!a.Free) a.Stack.Arrange();
	}

	private void Land(AppDef a, Landing to, bool focus)
	{
		Stack old = a.Stack;
		a.Free = false;
		// Zones with nothing open would sit under the new arrangement, so their apps move in with a neighbor.
		Stack home = to.Join;
		if (home == null)
		{
			home = new Stack { All = cfg, Mon = to.Mon, Monitor = to.Mon.Role, TabWidth = cfg.TabWidth, NextSpace = string.Empty };
			home.Spaces.Add(new Space { Stack = home, Name = a.Name });
			home.Strip = new Strip(home, Activate, Show);
			cfg.Stacks.Add(home);
		}
		if (home != old)
		{
			a.Space.Apps.Remove(a);
			if (a.Space.Front == a) a.Space.Front = a.Space.Apps.FirstOrDefault(x => x.IsOpen);
			Space space = home.Now ?? home.Spaces[0];
			space.Apps.Add(a);
			a.Space = space;
		}
		a.Space.Front = a;
		home.Now = a.Space;
		if (old.Now != null && old.Now.Front == null) old.Now = old.Spaces.FirstOrDefault(x => x.Front != null) ?? old.Now;
		if (to.Join == null)
		{
			foreach (Stack s in cfg.Stacks.ToArray()) if (s.Mon != null && s.Mon.DeviceName == to.Mon.DeviceName) s.Full = false;
			home.Fine = to.Spot;
			home.Exact = to.Exact;
			home.Right = to.Spot.Left + to.Spot.Width / 2 > 50.5f;
			foreach (var o in to.Others) { if (!Landing.Same(o.Key.Fine, o.Value)) o.Key.Exact = false; o.Key.Fine = o.Value; if (o.Value.Width < 99) o.Key.Right = o.Value.Left + o.Value.Width / 2 > 50.5f; }
			foreach (Stack s in to.Folded) Fold(s, home);
			foreach (Stack s in cfg.Stacks.Where(x => x != home && x.Mon != null && x.Mon.DeviceName == to.Mon.DeviceName && x.Open().Count == 0).ToList()) Fold(s, to.Others.Count > 0 ? to.Others[0].Key : home);
		}
		if (old != home && cfg.Stacks.Contains(old) && !old.Apps.Any()) Drop(old);
		Scan();
		kept[Showing()] = cfg.ToText();
		SetHotkeys(false);
		UpdateGameState();
		foreach (Stack s in cfg.Stacks.ToArray()) if (s.Changed || s == home) s.Arrange();
		foreach (Stack s in Tiles.OpenOn(cfg, to.Mon)) if (s != home) s.Raise();
		if (old != home && cfg.Stacks.Contains(old)) old.Raise();
		home.Raise();
		if (focus) Native.SetForegroundWindow(a.Hwnd);
		seen = Native.GetForegroundWindow();
		ShowGrips();
	}

	private void Fold(Stack s, Stack into)
	{
		if (s == into) return;
		Space space = into.Now ?? into.Spaces[0];
		foreach (AppDef a in s.Apps.ToList()) { a.Space = space; space.Apps.Add(a); }
		foreach (Space w in s.Spaces) w.Apps.Clear();
		Drop(s);
	}

	private void Drop(Stack s)
	{
		s.Hide();
		s.Dispose();
		waiting.Remove(s);
		cfg.Stacks.Remove(s);
	}
}

// A window that never takes the focus and that screen capture can't see
internal abstract class Ghost : Form
{
	protected override bool ShowWithoutActivation { get { return true; } }

	protected virtual int Extra { get { return 0; } }

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams p = base.CreateParams;
			p.ExStyle = (p.ExStyle & -262145) | 0x8000000 | 0x80 | Extra;
			return p;
		}
	}

	protected Ghost()
	{
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		AutoScaleMode = AutoScaleMode.None;
		ShowInTaskbar = false;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 33) m.Result = new IntPtr(3); else base.WndProc(ref m);
	}

	protected void Rise(Rectangle r)
	{
		Bounds = r;
		if (!Visible) Show();
		Bounds = r;
		Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 19u);
		Native.SetWindowDisplayAffinity(Handle, 0x11u);
	}

	protected static float Zoom(Rectangle r) { return Math.Max(1f, Native.ScaleAt(new Point(r.X + r.Width / 2, r.Y + r.Height / 2))); }
}

// The line itself. Drag it, double-click it for halves, right-click it for sizes.
internal class Grip : Ghost
{
	private const double Gone = 0.01;   // can't be seen, but still feels the mouse

	private readonly Timer fade = new Timer { Interval = 15 };

	private DateTime since;

	private static readonly Color Lit = Gfx.Hex("#FAB387");

	private readonly Manager boss;

	private Line line;

	private bool hot, down;

	private Point start;

	public Grip(Manager boss)
	{
		this.boss = boss;
		Text = "Sliver line";
		Opacity = Gone;
		fade.Tick += delegate
		{
			bool on = hot || down;
			if (!on && (DateTime.UtcNow - since).TotalMilliseconds < 80) return;
			Opacity = on ? Math.Min(1, Opacity + 0.35) : Math.Max(Gone, Opacity - 0.2);
			if (on ? Opacity >= 1 : Opacity <= Gone) fade.Stop();
		};
	}

	public void Put(Line l)
	{
		if (down) return;
		line = l;
		Cursor = l.Upright ? Cursors.SizeWE : Cursors.SizeNS;
		Rectangle r = l.Bar;
		if (!Visible)
		{
			hot = false;
			Opacity = Gone;
			Bounds = r;
			Native.SetWindowPos(Handle, l.Before[0].Now.Front.Hwnd, r.X, r.Y, r.Width, r.Height, 0x210u);   // behind first, so it never flashes over the window in front
			Show();
		}
		Native.SetWindowPos(Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x214u);
		if (hot && !r.Contains(Cursor.Position)) Heat(false);
		Invalidate();
	}

	public void Lift(Settings cfg)
	{
		if (line == null || down) return;
		var fronts = line.Both.Where(s => s.Now != null && s.Now.Front != null && s.Now.Front.IsOpen).Select(s => s.Now.Front.Hwnd).ToList();
		if (fronts.Count > 0) Tiles.Over(this, Tiles.OpenOn(cfg, line.Mon), fronts, true);
	}

	private void Heat(bool on)
	{
		if (hot == on) return;
		hot = on;
		since = DateTime.UtcNow;
		if (on) Opacity = Math.Max(Opacity, 0.4);   // shows at once, the fade is only the rest
		fade.Start();
		Invalidate();
		if (!on && line != null && Bounds != line.Bar) Put(line);   // it had reached out to the mouse
	}

	public bool Close(Point p) { return !down && Rectangle.Inflate(Bounds, 9, 9).Contains(p); }

	public void Feel(Point p) { if (Bounds.Contains(p)) Heat(true); }

	// Some apps show their own resize arrow a little further in. The line stretches to the mouse there.
	public bool Reach(Point p)
	{
		if (line == null || !Native.Arrows(line.Upright)) return false;
		Rectangle b = line.Bar;
		if (line.Upright ? p.Y < b.Top || p.Y >= b.Bottom : p.X < b.Left || p.X >= b.Right) return false;
		Rectangle r = line.Upright ? Rectangle.FromLTRB(Math.Min(b.Left, p.X - 3), b.Top, Math.Max(b.Right, p.X + 4), b.Bottom) : Rectangle.FromLTRB(b.Left, Math.Min(b.Top, p.Y - 3), b.Right, Math.Max(b.Bottom, p.Y + 4));
		Native.SetWindowPos(Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x214u);
		return true;
	}

	protected override void Dispose(bool all)
	{
		if (all) fade.Dispose();
		base.Dispose(all);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.Clear(Gfx.Mix(Gfx.Deep, Gfx.Tone(Lit), 0.35f));
		if (line == null) return;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		float z = Zoom(Bounds), thick = Math.Max(3f, Math.Min(Width, Height) * 0.5f), len = Math.Min(Math.Max(Width, Height) * 0.5f, 90 * z);
		RectangleF bar = line.Upright ? new RectangleF((Width - thick) / 2f, (Height - len) / 2f, thick, len) : new RectangleF((Width - len) / 2f, (Height - thick) / 2f, len, thick);
		using (GraphicsPath p = Gfx.Round(bar, thick / 2f))
		using (var b = new SolidBrush(Gfx.Tone(Lit))) g.FillPath(b, p);
	}

	protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Heat(true); }

	protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Heat(false); }

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.Button != MouseButtons.Left || line == null) return;
		if (e.Clicks > 1)
		{
			down = false;
			boss.Panes.Cancel();
			float lo, hi;
			Tiles.Limits(line, out lo, out hi);
			float a = line.Before.Max(s => line.Upright ? s.Room.Left : s.Room.Top), b = line.After.Min(s => line.Upright ? s.Room.Right : s.Room.Bottom);
			boss.Commit(line, Math.Max(lo, Math.Min(hi, (a + b) / 2)));
			return;
		}
		down = true;
		start = Cursor.Position;
		Capture = true;
		Invalidate();
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		if (!down) return;
		Point p = Cursor.Position;
		if (!boss.Panes.Active)
		{
			if (Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) < 4) return;
			boss.Panes.Begin(line);
		}
		boss.Panes.To(p, start, Native.ShiftDown());
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		base.OnMouseUp(e);
		if (e.Button == MouseButtons.Right && line != null && !down) { boss.GripMenu(line, Cursor.Position); return; }
		if (!down) return;
		down = false;
		Capture = false;
		since = DateTime.UtcNow;
		hot = Bounds.Contains(Cursor.Position);
		fade.Start();
		Invalidate();
		if (!boss.Panes.Active) return;
		Line l = line;
		float at = boss.Panes.Target;
		boss.Panes.Settle();
		boss.Commit(l, at);
	}

	protected override void OnMouseCaptureChanged(EventArgs e)
	{
		base.OnMouseCaptureChanged(e);
		if (down && !Capture) { down = false; boss.Panes.Cancel(); Invalidate(); }
	}
}

// What you see while dragging the line: calm panels with the app's icon and size instead of apps redrawing themselves.
internal class Panes : Ghost
{
	private class Pane { public Stack Stack; public RectangleF Room; public bool Before; public Image Icon; public Color Color; public string Name; }

	private readonly Timer move = new Timer { Interval = 10 };

	private readonly Timer fade = new Timer { Interval = 15 };

	private readonly List<Pane> list = new List<Pane>();

	private Line line;

	private float now, lo, hi;

	private DateTime left;

	private readonly Stopwatch clock = Stopwatch.StartNew();

	public float Target;

	public bool Active { get { return line != null; } }

	protected override int Extra { get { return 0x20 | 0x80000 | 8; } }

	public Panes()
	{
		Text = "Sliver sizes";
		BackColor = Gfx.Dark;
		move.Tick += delegate { Step(); };
		fade.Tick += delegate
		{
			double t = (DateTime.UtcNow - left).TotalMilliseconds - 110;   // the apps get a moment to redraw behind it
			if (t > 130) { fade.Stop(); Hide(); Clear(); return; }
			if (t > 0) Opacity = 0.96 * (1 - t / 130);
		};
	}

	private void Clear() { foreach (Pane p in list) if (p.Icon != null) p.Icon.Dispose(); list.Clear(); }

	public void Begin(Line l)
	{
		fade.Stop();
		Clear();
		Tiles.Limits(l, out lo, out hi);
		Target = now = l.At;
		Rectangle w = l.Mon.WorkingArea;
		float z = Zoom(w);
		foreach (Stack s in l.Both)
		{
			AppDef a = s.Now.Front;
			list.Add(new Pane { Stack = s, Room = s.Room, Before = l.Before.Contains(s), Icon = Native.IconOf(a.Hwnd, (int)(56 * z)), Color = a.Color, Name = a.Name });
		}
		line = l;
		RectangleF all = list.Select(p => p.Room).Aggregate(RectangleF.Union);
		Opacity = 0.96;
		Rise(Tiles.Pixels(w, all));
	}

	public void To(Point p, Point start, bool exact)
	{
		if (line == null) return;
		Rectangle w = line.Mon.WorkingArea;
		float size = line.Upright ? w.Width : w.Height;
		float at = line.At + (line.Upright ? p.X - start.X : p.Y - start.Y) * 100f / size;
		if (!exact)
		{
			float stop = Tiles.Snap(line, at);
			if (stop >= lo && stop <= hi) at = stop;
		}
		Target = Math.Max(lo, Math.Min(hi, at));
		if (!move.Enabled) { clock.Restart(); move.Start(); }
		else if (clock.ElapsedMilliseconds >= 7) Step();   // a fast mouse sends so much that the timer would never get its turn
	}

	private void Step()
	{
		if (line == null) { move.Stop(); return; }
		float gap = Target - now;
		if (Math.Abs(gap) < 0.02f) { if (now != Target) { now = Target; Invalidate(); Update(); } move.Stop(); return; }
		now += gap * (1 - (float)Math.Exp(-Math.Max(4, clock.ElapsedMilliseconds) / 16.0));
		clock.Restart();
		Invalidate();
		Update();
	}

	public void Settle()
	{
		move.Stop();
		now = Target;
		Invalidate();
		Update();
		line = null;
		left = DateTime.UtcNow;
		fade.Start();
	}

	public void Cancel()
	{
		move.Stop();
		line = null;
		if (Visible) Hide();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.Clear(Gfx.Dark);
		if (list.Count == 0) return;
		Line l = line ?? last;
		if (l == null) return;
		last = l;
		Rectangle w = l.Mon.WorkingArea;
		float z = Zoom(w);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		using (var big = new Font("Segoe UI Semibold", 34 * z, FontStyle.Regular, GraphicsUnit.Pixel))
		using (var small = new Font("Segoe UI", 17 * z, FontStyle.Regular, GraphicsUnit.Pixel))
		using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
		foreach (Pane p in list)
		{
			RectangleF r = p.Room;
			r = l.Upright ? RectangleF.FromLTRB(p.Before ? r.Left : now, r.Top, p.Before ? now : r.Right, r.Bottom) : RectangleF.FromLTRB(r.Left, p.Before ? r.Top : now, r.Right, p.Before ? now : r.Bottom);
			Rectangle q = Tiles.Pixels(w, r);
			q.Offset(-Left, -Top);
			q.Inflate(-(int)(4 * z), -(int)(4 * z));
			if (q.Width < 20 || q.Height < 20) continue;
			Color tone = Gfx.Tone(p.Color), fill = Gfx.Mix(Gfx.Base, tone, 0.14f);
			float rad = 14 * z;
			g.SmoothingMode = SmoothingMode.None;   // big flat areas without smoothing keep this quick
			using (var b = new SolidBrush(fill))
			{
				g.FillRectangle(b, q.X + rad, q.Y, q.Width - 2 * rad, q.Height);
				g.FillRectangle(b, q.X, q.Y + rad, q.Width, q.Height - 2 * rad);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				foreach (PointF c in new[] { new PointF(q.X, q.Y), new PointF(q.Right - 2 * rad, q.Y), new PointF(q.X, q.Bottom - 2 * rad), new PointF(q.Right - 2 * rad, q.Bottom - 2 * rad) }) g.FillEllipse(b, c.X, c.Y, 2 * rad, 2 * rad);
			}
			using (GraphicsPath path = Gfx.Round(new RectangleF(q.X + 1, q.Y + 1, q.Width - 2, q.Height - 2), rad))
			using (var pen = new Pen(tone, 2 * z)) g.DrawPath(pen, path);
			float mx = q.X + q.Width / 2f, y = q.Y + q.Height / 2f - 78 * z, ic = 56 * z;
			if (p.Icon != null) g.DrawImage(p.Icon, mx - ic / 2, y, ic, ic);
			using (var b = new SolidBrush(Gfx.Light ? Gfx.Mix(tone, Gfx.Strong, 0.35f) : tone)) g.DrawString(Tiles.NameOf(l.Upright ? r.Width : r.Height), big, b, new RectangleF(q.X, y + ic + 10 * z, q.Width, 50 * z), mid);
			using (var b = new SolidBrush(Gfx.Text)) g.DrawString(p.Name, small, b, new RectangleF(q.X, y + ic + 58 * z, q.Width, 30 * z), mid);
		}
	}

	private Line last;

	protected override void Dispose(bool all) { move.Dispose(); fade.Dispose(); base.Dispose(all); }
}

// Shows where a dragged app will land. Also used for a short message.
internal class DropBox : Ghost
{
	private readonly Timer glide = new Timer { Interval = 10 };

	private readonly Timer away = new Timer { Interval = 1300 };

	private RectangleF now;

	private Rectangle want;

	private string label = string.Empty;

	private Color color = Gfx.Accent;

	private bool note;

	protected override int Extra { get { return 0x20 | 0x80000 | 8; } }

	public DropBox()
	{
		Text = "Sliver drop";
		BackColor = Gfx.Dark;
		glide.Tick += delegate
		{
			RectangleF t = want;
			now = new RectangleF(now.X + (t.X - now.X) * 0.38f, now.Y + (t.Y - now.Y) * 0.38f, now.Width + (t.Width - now.Width) * 0.38f, now.Height + (t.Height - now.Height) * 0.38f);
			if (Math.Abs(now.X - t.X) + Math.Abs(now.Y - t.Y) + Math.Abs(now.Width - t.Width) + Math.Abs(now.Height - t.Height) < 3) { now = t; glide.Stop(); }
			Bounds = Rectangle.Round(now);
			Update();
		};
		away.Tick += delegate { Hide(); };
	}

	public new void Hide()
	{
		glide.Stop();
		away.Stop();
		if (Visible) base.Hide();
	}

	public void Over(Rectangle r, string text, Color c)
	{
		if (Visible && !note && r == want && text == label) return;
		away.Stop();
		bool fresh = !Visible || note;
		note = false;
		want = r;
		label = text;
		color = c;
		if (fresh)
		{
			now = RectangleF.Inflate(r, -r.Width * 0.08f, -r.Height * 0.08f);
			Opacity = 0.72;
			Rise(Rectangle.Round(now));
		}
		Invalidate();
		glide.Start();
	}

	public void Say(string text, Mon m)
	{
		if (Visible && note && text == label) { away.Stop(); away.Start(); return; }
		glide.Stop();
		note = true;
		label = text;
		color = Gfx.Hex("#FAB387");
		Rectangle w = m.WorkingArea;
		float z = Zoom(w);
		int wide = (int)(360 * z), tall = (int)(64 * z);
		Opacity = 0.95;
		Rise(new Rectangle(w.X + (w.Width - wide) / 2, w.Bottom - tall - (int)(90 * z), wide, tall));
		Invalidate();
		away.Stop();
		away.Start();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		float z = Zoom(Bounds);
		Color tone = Gfx.Tone(color);
		g.Clear(Gfx.Mix(Gfx.Dark, tone, note ? 0.06f : 0.22f));
		using (var pen = new Pen(tone, (note ? 2 : 4) * z) { Alignment = PenAlignment.Inset }) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		using (var f = new Font("Segoe UI Semibold", (note ? 20 : 30) * z, FontStyle.Regular, GraphicsUnit.Pixel))
		using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
		using (var b = new SolidBrush(note ? Gfx.Text : Gfx.Strong)) g.DrawString(label, f, b, new RectangleF(0, 0, Width, Height), mid);
	}

	protected override void Dispose(bool all) { glide.Dispose(); away.Dispose(); base.Dispose(all); }
}
