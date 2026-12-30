// VRChat Auto Walk: keeps you walking forward or backward until you signal the opposite way.
// Pick how to start, and with which hand, from the tray icon's right-click menu: double-flick the stick;
// press, slide on or double-tap the Index pad; or press the Steam Frame D-pad.
// Reads the controllers through SteamVR and drives VRChat through its OSC input. Does not touch the game itself.
// Without SteamVR it's in desktop mode: use the mouse's side buttons or double-tap W or S.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// in menu order; the names are what gets saved in method.txt
enum Method { StickFlick, IndexPad, IndexSlide, IndexDoubleTap, FrameDPad }
enum Hand { Left, Right }

/// <summary>Turns controller input into walking forward, backward or not at all.</summary>
class WalkGesture
{
    const float Pushed = 0.8f, Released = 0.3f, Opposite = 0.6f;
    const double FlickMax = 0.30;   // the first push must be this short, so normal walking never counts
    const double GapMax = 0.30;     // and the second push, the same way, must follow this soon
    const float PadSplit = -0.17f;  // presses above this are the top, below it the bottom (the edges are 1 and -1);
                                    // under the middle, because a thumb reaching for the top lands around 0 to 0.3
    const float PadEdge = 0.2f;     // taps nearer the middle of the pad than this don't count
    const float SlideLength = 0.7f; // how far a slide must go (the whole pad is 2)
    const double SlideMax = 0.40;   // and how quickly, so a resting thumb never counts
    const double TapMax = 0.30;     // a tap must be this short
    const double TapGapMax = 0.35;  // and the second tap, on the same end, must follow this soon
    const double LostMax = 1.0;     // stop when the controller is off or asleep: you couldn't stop it by hand

    public int Walking;             // 1 forward, -1 backward, 0 not walking
    int pushed, flicked;            // direction being pushed now, and of the last short flick
    double pushedAt, flickedAt, lastActive;

    public Method Method;
    bool padWasPressed;
    readonly List<KeyValuePair<double, float>> slide = new List<KeyValuePair<double, float>>();
    bool slid;                      // this touch already counted: lift the thumb before the next
    bool touching;
    int tapEnd, lastTap;            // end of the pad being touched now (1 top, -1 bottom), and of the last short tap
    double touchedAt, tappedAt;
    int lastDPad;

    /// <summary>padY only counts while the pad is touched or pressed; dpad is 1 for up, -1 for down.
    /// y is the chosen hand's stick; walkStickY is the left one, if that is a different stick.
    /// blocked means the controller is on but SteamVR keeps its input to itself (its overlay is open): keep walking.</summary>
    public void Update(double now, bool active, float y, bool padPressed = false, float padY = 0f, int dpad = 0, bool padTouched = false, float walkStickY = float.NaN, bool blocked = false)
    {
        // the end of the pad is decided at the moment it's pressed
        int pad = padPressed && !padWasPressed ? (padY > PadSplit ? 1 : -1) : 0;
        padWasPressed = padPressed;
        int slideDir = Slide(now, padTouched, padY);
        int tapDir = DoubleTap(now, padTouched, padY);
        int press = dpad != lastDPad ? dpad : 0;
        lastDPad = dpad;
        // pushing the walk stick the opposite way stops every method; a right stick (turning) only stops its own
        float stop = float.IsNaN(walkStickY) ? y : walkStickY;
        if (stop * Walking < -Opposite) Walking = 0;
        if (blocked) lastActive = now;
        Stick(now, active, y);
        if (!active) return;
        if (Method == Method.IndexPad) Signal(pad);
        if (Method == Method.IndexSlide) Signal(slideDir);
        if (Method == Method.IndexDoubleTap) Signal(tapDir);
        if (Method == Method.FrameDPad) Signal(press);
    }

    // one signal starts walking that way; while walking, the opposite one stops
    void Signal(int dir)
    {
        if (dir == 0) return;
        if (Walking == 0) Walking = dir;
        else if (Walking != dir) Walking = 0;
    }

    int Slide(double now, bool touched, float y)
    {
        if (!touched) { slide.Clear(); slid = false; return 0; }
        if (slid) return 0;
        slide.RemoveAll(p => now - p.Key > SlideMax);
        slide.Add(new KeyValuePair<double, float>(now, y));
        foreach (KeyValuePair<double, float> p in slide)
            if (Math.Abs(y - p.Value) >= SlideLength) { slid = true; return y > p.Value ? 1 : -1; }
        return 0;
    }

    // 1 or -1 at the moment a second quick tap lands on the same end of the pad
    int DoubleTap(double now, bool touched, float y)
    {
        if (!touched)
        {
            if (touching && tapEnd != 0) { lastTap = now - touchedAt <= TapMax ? tapEnd : 0; tappedAt = now; }
            touching = false;
            tapEnd = 0;
            return 0;
        }
        if (!touching) { touching = true; touchedAt = now; }
        if (tapEnd != 0 || Math.Abs(y) < PadEdge) return 0;     // the end is decided once per touch
        int end = y > 0 ? 1 : -1;
        bool second = end == lastTap && touchedAt - tappedAt <= TapGapMax && now - touchedAt <= TapMax;
        lastTap = 0;
        tapEnd = end;
        if (second) touchedAt = -10;    // this touch is used up: it can't also be the first tap of another pair
        return second ? end : 0;
    }

    void Stick(double now, bool active, float y)
    {
        if (!active)
        {
            if (now - lastActive > LostMax) Walking = 0;
            pushed = flicked = 0;
            return;
        }
        lastActive = now;
        if (Method == Method.StickFlick && y * Walking < -Opposite) Walking = 0;

        if (pushed != 0 && y * pushed < Released)
        {
            flicked = now - pushedAt <= FlickMax ? pushed : 0;
            flickedAt = now;
            pushed = 0;
        }
        if (pushed == 0 && Math.Abs(y) > Pushed)
        {
            pushed = y > 0 ? 1 : -1;
            pushedAt = now;
            if (Method == Method.StickFlick && flicked == pushed && now - flickedAt <= GapMax) Walking = pushed;
            flicked = 0;
        }
    }
}

enum DesktopKeys { Off, SideButtons, DoubleTap, Both }     // Both is the other two added up

/// <summary>What the keyboard and mouse are doing. Typing: a key was down that isn't W or S.</summary>
struct KeyState { public bool Focused, W, S, Forward, Back, Typing; }

/// <summary>Turns W, S and the mouse's side buttons into walking, for playing without SteamVR.</summary>
class KeyGesture
{
    // stricter than the stick: a key is always pushed all the way, so nudging yourself forward looks a lot like a flick
    const double TapMax = 0.20, GapMax = 0.20;
    const double TypingGap = 0.50;  // a double tap this soon after another key is a word like "guess", not a signal

    public DesktopKeys Keys = DesktopKeys.SideButtons;
    // armed: let go since the last stop or change of window
    bool keysArmed, mouseArmed;
    int held, lastTap, mouseHeld;
    double pressedAt, tappedAt, typedAt = -10;

    void ResetKeys() { keysArmed = false; held = lastTap = 0; }
    void ResetMouse() { mouseArmed = false; mouseHeld = 0; }

    /// <summary>Takes the current direction and returns the new one. W and S always stop the opposite direction,
    /// whatever else is held. Each side button switches its own direction on and off.</summary>
    public int Update(double now, KeyState k, int walking)
    {
        bool stop = walking > 0 && k.S || walking < 0 && k.W;
        if (Keys == DesktopKeys.Off || !k.Focused || stop) { ResetKeys(); ResetMouse(); return k.Focused && stop ? 0 : walking; }
        if (k.Typing) typedAt = now;

        int click = (Keys & DesktopKeys.SideButtons) != 0 ? Click(k.Forward, k.Back) : 0;
        int taps = (Keys & DesktopKeys.DoubleTap) != 0 ? DoubleTap(now, k.W, k.S) : 0;
        if (click != 0)
        {
            ResetKeys();
            if (click == walking) return 0;
            return (click > 0 ? k.S : k.W) ? 0 : click;     // the opposite key is held, which means stop
        }
        return walking == 0 ? taps : walking;
    }

    // 1 or -1 at the moment a side button goes down
    int Click(bool forward, bool back)
    {
        if (forward && back) ResetMouse();
        if (!mouseArmed) { mouseArmed = !forward && !back; return 0; }
        int dir = forward ? 1 : back ? -1 : 0;
        bool pressed = dir != mouseHeld;
        mouseHeld = dir;
        return pressed ? dir : 0;
    }

    int DoubleTap(double now, bool w, bool s)
    {
        if (w && s) ResetKeys();
        if (!keysArmed) { keysArmed = !w && !s; return 0; }
        int dir = w ? 1 : s ? -1 : 0;
        if (dir == held) return 0;
        if (held != 0) { lastTap = now - pressedAt <= TapMax ? held : 0; tappedAt = now; }
        held = dir;
        if (dir == 0) return 0;
        pressedAt = now;
        bool second = dir == lastTap && now - tappedAt <= GapMax && now - typedAt > TypingGap;
        lastTap = 0;
        return second ? dir : 0;
    }
}

/// <summary>Reads the keyboard and mouse, only while VRChat is the window in front.</summary>
static class Desktop
{
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);

    static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

    public static KeyState Read(int[] vrchat)
    {
        KeyState k = new KeyState();
        int front;
        GetWindowThreadProcessId(GetForegroundWindow(), out front);
        if (front == 0 || Array.IndexOf(vrchat, front) < 0) return k;
        k.Focused = true;
        k.W = Down('W');
        k.S = Down('S');
        k.Back = Down(0x05);        // the mouse's side buttons
        k.Forward = Down(0x06);
        k.Typing = Down(0x11) || Down(0x12);    // Ctrl, Alt
        for (int key = 'A'; key <= 'Z' && !k.Typing; key++) k.Typing = key != 'W' && key != 'S' && Down(key);
        return k;
    }
}

class Osc
{
    readonly UdpClient udp = new UdpClient();
    readonly int port;
    public bool Runs;               // on desktop: run while walking, like holding Shift
    public Osc(int port) { this.port = port; }

    public static byte[] Packet(string address, float value, bool whole = false)
    {
        int len = (address.Length / 4 + 1) * 4;
        byte[] p = new byte[len + 8];
        Encoding.ASCII.GetBytes(address, 0, address.Length, p, 0);
        p[len] = (byte)','; p[len + 1] = (byte)(whole ? 'i' : 'f');
        byte[] v = whole ? BitConverter.GetBytes((int)value) : BitConverter.GetBytes(value);
        Array.Reverse(v);
        v.CopyTo(p, len + 4);
        return p;
    }

    public void Forward(float value)
    {
        if (Runs) Send(Packet("/input/Run", value != 0 ? 1 : 0, true));
        Send(Packet("/input/Vertical", value));
    }

    void Send(byte[] p)
    {
        try { udp.Send(p, p.Length, "127.0.0.1", port); } catch (SocketException) { }
    }
}

/// <summary>The few SteamVR calls this needs, using the openvr_api.dll that comes with SteamVR.</summary>
class SteamVR
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)] static extern uint VR_InitInternal2(out int err, int appType, string info);
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)] static extern void VR_ShutdownInternal();
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr VR_GetGenericInterface(string name, out int err);

    [StructLayout(LayoutKind.Sequential)] struct ActiveSet { public ulong set, device, secondary; public uint pad; public int priority; }
    [StructLayout(LayoutKind.Sequential)] struct Analog { public byte active; public ulong origin; public float x, y, z, dx, dy, dz, time; }

    [StructLayout(LayoutKind.Sequential)] struct Digital { public byte active; public ulong origin; public byte state, changed; public float time; }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetManifest(string path);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetHandle(string name, out ulong handle);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int UpdateState(ref ActiveSet sets, uint size, uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetAnalog(ulong action, out Analog data, uint size, ulong device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDigital(ulong action, out Digital data, uint size, ulong device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Haptic(ulong action, float start, float duration, float freq, float amp, ulong device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate byte PollEvent(IntPtr evt, uint size);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint IndexForRole(int role);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate byte IsConnected(uint device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ActivityLevel(uint device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int AddManifest([MarshalAs(UnmanagedType.LPStr)] string path, byte temporary);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate byte AskApp([MarshalAs(UnmanagedType.LPStr)] string key);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint AppText([MarshalAs(UnmanagedType.LPStr)] string key, int property, StringBuilder value, uint size, out int err);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetAutoLaunch([MarshalAs(UnmanagedType.LPStr)] string key, byte on);

    const int EventQuit = 700, EventSize = 64;
    ulong set, move, pad, padClick, padTouch, dpadUp, dpadDown, haptic;
    readonly ulong[] hands = new ulong[2];
    UpdateState updateState; GetAnalog getAnalog; GetDigital getDigital; Haptic buzz; PollEvent poll; IndexForRole indexForRole; IsConnected isConnected; ActivityLevel activityLevel;
    readonly IntPtr evt = Marshal.AllocHGlobal(256);

    static T Fn<T>(IntPtr table, int index) where T : class
    {
        return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, index * IntPtr.Size), typeof(T));
    }

    static IntPtr Interface(string name)
    {
        int err;
        IntPtr p = VR_GetGenericInterface("FnTable:" + name, out err);
        if (p == IntPtr.Zero || err != 0) throw new Exception("This SteamVR version has no " + name + " (error " + err + ").");
        return p;
    }

    static void Check(int err, string what) { if (err != 0) throw new Exception(what + " failed (SteamVR input error " + err + ")."); }

    static string DllPath()
    {
        string cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"openvr\openvrpaths.vrpath");
        if (!File.Exists(cfg)) throw new Exception("SteamVR isn't installed.");
        Match m = Regex.Match(File.ReadAllText(cfg), "\"runtime\"\\s*:\\s*\\[\\s*\"([^\"]+)\"");
        if (!m.Success) throw new Exception("Couldn't find the SteamVR folder.");
        return Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"bin\win64\openvr_api.dll");
    }

    public class NotRunning : Exception { public NotRunning(string message) : base(message) { } }

    const string AppKey = "tokkiovr.vrchat_auto_walk", ManifestFile = "autowalk.vrmanifest";    // the key must match the one in the file
    const int BinaryPath = 13;

    // the exe SteamVR has on its list as Auto Walk, or "" if there is none
    static string RegisteredExe(IntPtr apps)
    {
        if (Fn<AskApp>(apps, 2)(AppKey) == 0) return "";
        StringBuilder path = new StringBuilder(1024);
        int err;
        Fn<AppText>(apps, 14)(AppKey, BinaryPath, path, (uint)path.Capacity, out err);
        return err == 0 ? path.ToString().Replace('/', '\\') : "";
    }

    /// <summary>Whether SteamVR opens this copy of Auto Walk when it starts. Only read it once: SteamVR keeps
    /// repeating its first answer to an app, even after a change. Setting it throws if SteamVR refuses.</summary>
    public bool StartsWithSteamVR
    {
        get
        {
            if (offline) return false;
            IntPtr apps = Interface("IVRApplications_007");
            return string.Equals(RegisteredExe(apps), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) && Fn<AskApp>(apps, 18)(AppKey) != 0;
        }
        set
        {
            if (offline) return;
            IntPtr apps = Interface("IVRApplications_007");
            if (value)
            {
                // a copy in another folder may be on the list already; this one takes its place
                string old = RegisteredExe(apps);
                if (old != "" && !string.Equals(old, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    Fn<SetManifest>(apps, 1)(Path.Combine(Path.GetDirectoryName(old), ManifestFile));
                string manifest = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ManifestFile);
                if (!File.Exists(manifest)) throw new Exception(ManifestFile + " is missing from the Auto Walk folder.");
                CheckApp(Fn<AddManifest>(apps, 0)(manifest, 0));
            }
            else if (Fn<AskApp>(apps, 2)(AppKey) == 0) return;
            CheckApp(Fn<SetAutoLaunch>(apps, 17)(AppKey, (byte)(value ? 1 : 0)));
        }
    }

    static void CheckApp(int err) { if (err != 0) throw new Exception("SteamVR refused (error " + err + ")."); }

    readonly bool offline;          // for tests: no SteamVR, nothing pressed

    SteamVR() { }

    /// <summary>For --autostart: SteamVR's settings only, no controllers.</summary>
    public static SteamVR SettingsOnly()
    {
        if (LoadLibrary(DllPath()) == IntPtr.Zero) throw new Exception("Couldn't load SteamVR's openvr_api.dll.");
        int err;
        VR_InitInternal2(out err, 4, null);     // 4 = utility app
        if (err != 0) throw new NotRunning("Couldn't reach SteamVR (error " + err + ").");
        return new SteamVR();
    }

    public SteamVR(bool offline)
    {
        this.offline = offline;
        if (offline) return;
        if (LoadLibrary(DllPath()) == IntPtr.Zero) throw new Exception("Couldn't load SteamVR's openvr_api.dll.");
        int err;
        VR_InitInternal2(out err, 3, null);     // 3 = background app: never starts SteamVR by itself
        if (err != 0) throw new NotRunning("SteamVR isn't running (error " + err + ").");
        try
        {
            IntPtr input = Interface("IVRInput_010");
            string manifest = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"input\actions.json");
            Check(Fn<SetManifest>(input, 0)(manifest), "Loading the controls");
            Check(Fn<GetHandle>(input, 1)("/actions/main", out set), "Loading the action set");
            Check(Fn<GetHandle>(input, 2)("/actions/main/in/move", out move), "Loading the stick action");
            Check(Fn<GetHandle>(input, 2)("/actions/main/in/pad", out pad), "Loading the pad action");
            Check(Fn<GetHandle>(input, 2)("/actions/main/in/pad_click", out padClick), "Loading the pad press action");
            Check(Fn<GetHandle>(input, 2)("/actions/main/in/pad_touch", out padTouch), "Loading the pad touch action");
            Check(Fn<GetHandle>(input, 2)("/actions/main/in/dpad_up", out dpadUp), "Loading the D-pad up action");
            Check(Fn<GetHandle>(input, 2)("/actions/main/in/dpad_down", out dpadDown), "Loading the D-pad down action");
            Check(Fn<GetHandle>(input, 2)("/actions/main/out/haptic", out haptic), "Loading the haptic feedback action");
            Check(Fn<GetHandle>(input, 3)("/user/hand/left", out hands[0]), "Finding the left hand");
            Check(Fn<GetHandle>(input, 3)("/user/hand/right", out hands[1]), "Finding the right hand");
            updateState = Fn<UpdateState>(input, 4);
            getDigital = Fn<GetDigital>(input, 5);
            getAnalog = Fn<GetAnalog>(input, 6);
            buzz = Fn<Haptic>(input, 21);
            IntPtr system = Interface("IVRSystem_022");
            activityLevel = Fn<ActivityLevel>(system, 15);
            indexForRole = Fn<IndexForRole>(system, 17);
            isConnected = Fn<IsConnected>(system, 20);
            poll = Fn<PollEvent>(system, 29);
        }
        catch { VR_ShutdownInternal(); throw; }
    }

    public bool Quitting()
    {
        if (offline) return false;
        bool quit = false;
        while ((poll(evt, EventSize) & 1) != 0) if (Marshal.ReadInt32(evt) == EventQuit) quit = true;
        return quit;
    }

    // what the chosen hand is doing right now; the Has... flags say which inputs its controller has
    public bool HasStick, HasPad, HasDPad, PadPressed, PadTouched;
    public float StickY, PadY, LeftStickY;
    public int DPad;
    public string LastErrors = "";

    public void Read(Hand hand)
    {
        if (offline) return;
        ulong h = hands[(int)hand];
        ActiveSet s = new ActiveSet { set = set };
        LastErrors = "" + updateState(ref s, (uint)Marshal.SizeOf(typeof(ActiveSet)), 1);
        bool up, down;
        HasStick = ReadAnalog(move, h, out StickY);
        HasPad = ReadAnalog(pad, h, out PadY) & ReadDigital(padClick, h, out PadPressed) & ReadDigital(padTouch, h, out PadTouched);
        HasDPad = ReadDigital(dpadUp, h, out up) & ReadDigital(dpadDown, h, out down);
        ReadAnalog(move, hands[0], out LeftStickY);
        DPad = up == down ? 0 : up ? 1 : -1;
    }

    /// <summary>The controller is switched on and in use, even if its input isn't reaching this app.</summary>
    public bool InUse(Hand hand)
    {
        if (offline) return false;
        uint device = indexForRole(hand == Hand.Left ? 1 : 2);
        if (device >= 64 || isConnected(device) == 0) return false;
        int level = activityLevel(device);
        return level == 1 || level == 2;    // being used, or was a moment ago; not idle or in standby
    }

    public string Device(Hand hand)
    {
        uint d = indexForRole(hand == Hand.Left ? 1 : 2);
        return d >= 64 ? "none" : d + "/connected " + isConnected(d) + "/activity " + activityLevel(d);
    }

    bool ReadAnalog(ulong action, ulong hand, out float y)
    {
        Analog a;
        int e = getAnalog(action, out a, (uint)Marshal.SizeOf(typeof(Analog)), hand);
        LastErrors += "/" + e;
        y = a.y;
        return e == 0 && a.active != 0;
    }

    bool ReadDigital(ulong action, ulong hand, out bool state)
    {
        Digital d;
        int e = getDigital(action, out d, (uint)Marshal.SizeOf(typeof(Digital)), hand);
        LastErrors += "/" + e;
        state = e == 0 && d.active != 0 && d.state != 0;
        return e == 0 && d.active != 0;
    }

    public int Buzz(bool strong, Hand hand) { return offline ? 0 : buzz(haptic, 0f, strong ? 0.15f : 0.05f, 120f, strong ? 0.8f : 0.4f, hands[(int)hand]); }
    public int BuzzBadHandle() { return buzz(12345, 0f, 0.01f, 100f, 0f, 0); }
    public void Close() { if (!offline) VR_ShutdownInternal(); }
}

static class Program
{
    const double Resend = 0.1;
    static readonly string[] MethodNames = {
        "Double-flick the stick (any controller)", "Press the pad's top / bottom (Index)",
        "Slide forward / back on the pad (Index)", "Double-tap the pad's top / bottom (Index)", "D-pad up / down (Steam Frame, left hand only)" };
    static readonly string[] HandNames = { "Left hand", "Right hand" };

    static readonly string[] KeyNames = { "Mouse 5 / Mouse 4 (forward / back)", "Double-tap W / S" };     // in the order of DesktopKeys

    static T Load<T>(string file, T missing = default(T)) where T : struct
    {
        T v;
        try { return Enum.TryParse(File.ReadAllText(file).Trim(), out v) && Enum.IsDefined(typeof(T), v) ? v : missing; }
        catch (IOException) { return missing; }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest") return SelfTest();
        if (args.Length > 0 && args[0] == "--probe") return Probe();

        if (args.Length > 0 && args[0] == "--autostart") return AutoStart(args);
        bool bySteamVR = args.Length > 0 && args[0] == "--steamvr";     // opened by SteamVR: never show a message

        // --dryrun PORT [VRCHAT STEAMVR]: the full app for 5 seconds with scripted walking, sent to PORT instead
        // of VRChat; the names are stand-in programs to watch instead of the real two,
        // and with them it runs without SteamVR (in desktop mode, if STEAMVR isn't running)
        int dryPort = args.Length > 1 && args[0] == "--dryrun" ? int.Parse(args[1]) : 0;
        string steamVRName = args.Length > 3 ? args[3] : "vrserver";
        // opened by hand without SteamVR: use the keyboard and mouse until SteamVR starts
        bool desktop = !bySteamVR && (dryPort == 0 || args.Length > 3) && Running(steamVRName).Length == 0;

        bool first;
        using (new Mutex(true, "VRChatAutoWalk" + (dryPort > 0 ? "Test" : ""), out first))
        {
            if (!first && bySteamVR) return 1;
            if (!first) { MessageBox.Show("Auto Walk is already running (look in the tray).", "VRChat Auto Walk"); return 1; }
            SteamVR vr = null;
            try
            {
                for (int tries = bySteamVR ? 30 : 1; vr == null; tries--)
                {
                    try { vr = new SteamVR(desktop || dryPort > 0 && args.Length > 3); }
                    catch (SteamVR.NotRunning) { if (tries <= 1) return 1; Thread.Sleep(1000); }    // it may still be starting up; otherwise just close
                }
            }
            catch (Exception e) { if (bySteamVR) return 1; MessageBox.Show(e.Message, "VRChat Auto Walk"); return 1; }
            Run(vr, desktop, dryPort, args.Length > 3 ? args[2] : "VRChat", steamVRName);
        }
        return 0;
    }

    static int[] Running(string name)
    {
        System.Diagnostics.Process[] found = System.Diagnostics.Process.GetProcessesByName(name);
        int[] ids = Array.ConvertAll(found, p => p.Id);
        foreach (System.Diagnostics.Process p in found) p.Dispose();
        return ids;
    }

    // a group of menu items where one is ticked at a time
    static MenuItem[] AddChoices(ContextMenu menu, string[] names, int current, Action<int> chosen)
    {
        MenuItem[] items = new MenuItem[names.Length];
        for (int i = 0; i < items.Length; i++)
        {
            int n = i;
            items[i] = new MenuItem(names[i], delegate
            {
                foreach (MenuItem c in items) c.Checked = c == items[n];
                chosen(n);
            }) { RadioCheck = true, Checked = i == current };
            menu.MenuItems.Add(items[i]);
        }
        return items;
    }

    static void Run(SteamVR vr, bool desktop, int dryPort, string vrchatName, string steamVRName)
    {
        Osc osc = new Osc(dryPort > 0 ? dryPort : 9000) { Runs = desktop };
        string folder = AppDomain.CurrentDomain.BaseDirectory, suffix = dryPort > 0 ? "-test.txt" : ".txt";
        string settings = Path.Combine(folder, "method" + suffix), handFile = Path.Combine(folder, "hand" + suffix);
        WalkGesture gesture = new WalkGesture { Method = Load<Method>(settings) };
        Hand hand = Load<Hand>(handFile);
        Func<Hand> active = () => gesture.Method == Method.FrameDPad ? Hand.Left : hand;    // the Frame's right side has no D-pad
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        int was = 0;
        double nextSend = 0;
        string keysFile = Path.Combine(folder, "desktop" + suffix);
        KeyGesture keyboard = new KeyGesture { Keys = Load(keysFile, DesktopKeys.SideButtons) };
        bool clicked = false;
        int[] vrchat = new int[0];
        int tries = 0;      // left to connect to SteamVR
        double nextLook = 0;
        osc.Forward(0f);

        NotifyIcon tray = new NotifyIcon { Icon = new Icon(typeof(Program).Assembly.GetManifestResourceStream("AutoWalk.ico"), SystemInformation.SmallIconSize), Text = "Auto Walk: ready", Visible = true };
        ContextMenu menu = new ContextMenu();
        menu.MenuItems.Add(new MenuItem("Start walking with:") { Enabled = false });
        Action checkInputs = delegate
        {
            vr.Read(active());
            Method m = gesture.Method;
            bool missing = m == Method.StickFlick ? !vr.HasStick : m == Method.FrameDPad ? !vr.HasDPad : !vr.HasPad;
            if (missing) tray.ShowBalloonTip(4000, "Auto Walk", "Your " + active().ToString().ToLower() + " controller doesn't have this right now, or it's asleep.", ToolTipIcon.Info);
        };
        Action<string, string> save = delegate(string file, string value)
        {
            try { File.WriteAllText(file, value); }
            catch (Exception e) { tray.ShowBalloonTip(4000, "Auto Walk", "Couldn't save your choice: " + e.Message, ToolTipIcon.Warning); }
        };
        MenuItem[] keyChoices = new MenuItem[KeyNames.Length];
        for (int i = 0; i < keyChoices.Length; i++)
        {
            DesktopKeys flag = (DesktopKeys)(1 << i);
            MenuItem item = keyChoices[i] = new MenuItem(KeyNames[i]) { Checked = (keyboard.Keys & flag) != 0 };
            item.Click += delegate
            {
                keyboard.Keys ^= flag;
                item.Checked = !item.Checked;
                gesture.Walking = 0;
                save(keysFile, keyboard.Keys.ToString());
            };
            menu.MenuItems.Add(item);
        }
        MenuItem[] choices = AddChoices(menu, MethodNames, (int)gesture.Method, delegate(int i)
        {
            gesture.Method = (Method)i;
            gesture.Walking = 0;
            save(settings, gesture.Method.ToString());
            checkInputs();
        });
        menu.MenuItems.Add("-");
        menu.MenuItems.Add(new MenuItem("Using:") { Enabled = false });
        MenuItem[] handChoices = AddChoices(menu, HandNames, (int)hand, delegate(int i)
        {
            hand = (Hand)i;
            gesture.Walking = 0;
            save(handFile, hand.ToString());
            checkInputs();
        });
        menu.MenuItems.Add("-");
        MenuItem autoStart = new MenuItem("Start with SteamVR");
        autoStart.Click += delegate
        {
            try { vr.StartsWithSteamVR = !autoStart.Checked; autoStart.Checked = !autoStart.Checked; }
            catch (Exception e) { tray.ShowBalloonTip(4000, "Auto Walk", "Couldn't change that: " + e.Message, ToolTipIcon.Warning); }
        };
        menu.MenuItems.Add(autoStart);
        Action showMode = delegate
        {
            // the desktop choices come right after the heading; the rest, up to autoStart, is for VR
            for (int i = 1; i <= autoStart.Index; i++) menu.MenuItems[i].Visible = desktop == (i <= keyChoices.Length);
            if (desktop) return;
            try { autoStart.Checked = vr.StartsWithSteamVR; }
            catch (Exception) { autoStart.Enabled = false; }     // a SteamVR without this setting: walking still works
        };
        showMode();
        menu.MenuItems.Add("-");
        menu.MenuItems.Add(new MenuItem("Stop walking", delegate { gesture.Walking = 0; }));
        menu.MenuItems.Add(new MenuItem("Exit", delegate { Application.Exit(); }));
        tray.ContextMenu = menu;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += delegate
        {
            if (vr.Quitting()) { Application.Exit(); return; }
            vr.Read(active());
            double now = clock.Elapsed.TotalSeconds;
            if (dryPort == 0 && desktop) gesture.Walking = keyboard.Update(now, Desktop.Read(vrchat), gesture.Walking);
            else if (dryPort == 0) gesture.Update(now, vr.HasStick, vr.StickY, vr.PadPressed, vr.PadY, vr.DPad, vr.PadTouched, vr.LeftStickY, !vr.HasStick && vr.InUse(active()));
            else
            {
                gesture.Walking = now > 1 && now < 2.5 ? 1 : now > 3.5 ? -1 : 0;
                if (now > 0.5 && !clicked)
                {
                    clicked = true;
                    foreach (MenuItem c in choices)
                    {
                        c.PerformClick();
                        Console.WriteLine(c.Text + " -> saved " + Load<Method>(settings) + ", checked: " + Array.FindAll(choices, x => x.Checked).Length + " " + c.Checked);
                    }
                    for (int k = 1; k >= 0; k--)
                    {
                        handChoices[k].PerformClick();
                        Console.WriteLine(handChoices[k].Text + " -> saved " + Load<Hand>(handFile) + ", checked: " + Array.FindAll(handChoices, x => x.Checked).Length + " " + handChoices[k].Checked);
                    }
                    for (int k = 0; k < 4; k++)     // through every combination
                    {
                        MenuItem c = keyChoices[k % 2];
                        c.PerformClick();
                        Console.WriteLine(c.Text + " -> saved " + Load<DesktopKeys>(keysFile) + ", checked: " + Array.FindAll(keyChoices, x => x.Checked).Length + " " + c.Checked);
                    }
                    Console.WriteLine("In the menu:");
                    foreach (MenuItem c in menu.MenuItems) if (c.Visible) Console.WriteLine("  " + c.Text);
                }
                if (now > 5) { Application.Exit(); return; }
            }
            if (now >= nextLook)
            {
                nextLook = now + 1;
                vrchat = Running(vrchatName);
                bool steamVROpen = Running(steamVRName).Length > 0;
                if (!desktop && !steamVROpen) { Application.Exit(); return; }    // in case SteamVR crashed without saying goodbye
                if (!steamVROpen) tries = 30;       // it can take a while to start up
                else if (desktop && dryPort == 0 && tries > 0 && was == 0 && gesture.Walking == 0)
                {
                    // from here on, everything works as if SteamVR had been there from the start
                    try { vr = new SteamVR(false); desktop = osc.Runs = false; showMode(); }
                    catch (Exception e) { if (--tries == 0) tray.ShowBalloonTip(4000, "Auto Walk", "Couldn't use SteamVR: " + e.Message, ToolTipIcon.Warning); }
                }
            }
            if (vrchat.Length == 0) gesture.Walking = 0;   // so you never start VRChat already walking
            if (gesture.Walking != was)
            {
                was = gesture.Walking;
                vr.Buzz(was != 0, active());
                tray.Text = was > 0 ? "Auto Walk: forward" : was < 0 ? "Auto Walk: backward" : "Auto Walk: ready";
                if (was == 0) for (int i = 0; i < 3; i++) osc.Forward(0f);
                nextSend = 0;
            }
            if (was != 0 && now >= nextSend) { osc.Forward(was); nextSend = now + Resend; }
        };
        timer.Start();
        try { Application.Run(); }
        finally
        {
            timer.Stop();
            for (int i = 0; i < 3; i++) osc.Forward(0f);    // never leave you walking
            tray.Visible = false;
            vr.Close();
        }
    }

    // --autostart [on|off ...]: says what the tray menu's setting is, then makes the changes in order
    static int AutoStart(string[] args)
    {
        try
        {
            SteamVR vr = SteamVR.SettingsOnly();
            try
            {
                Console.WriteLine("Start with SteamVR: " + (vr.StartsWithSteamVR ? "on" : "off"));
                for (int i = 1; i < args.Length; i++)
                {
                    vr.StartsWithSteamVR = args[i] == "on";
                    Console.WriteLine("Changed to " + (args[i] == "on" ? "on" : "off"));
                }
            }
            finally { vr.Close(); }
            return 0;
        }
        catch (Exception e) { Console.WriteLine("FAILED: " + e.Message); return 1; }
    }

    // Connects to SteamVR and prints what it reads for 2 seconds. Sends nothing to VRChat.
    static int Probe()
    {
        try
        {
            SteamVR vr = new SteamVR(false);
            for (int i = 0; i < 10; i++)
            {
                Hand h = (Hand)(i % 2);
                vr.Read(h);
                Console.WriteLine(h + ": stick=" + vr.HasStick + " " + vr.StickY.ToString("0.00") + " pad=" + vr.HasPad + " pressed=" + vr.PadPressed + " touch=" + vr.PadTouched
                    + " " + vr.PadY.ToString("0.00") + " dpad=" + vr.HasDPad + " " + vr.DPad + " errors=" + vr.LastErrors + " quit=" + vr.Quitting());
                Thread.Sleep(200);
            }
            Console.WriteLine("buzz bad handle=" + vr.BuzzBadHandle() + ", real=" + vr.Buzz(false, Hand.Left) + "/" + vr.Buzz(false, Hand.Right));
            vr.Close();
            return 0;
        }
        catch (Exception e) { Console.WriteLine("FAILED: " + e.Message); return 1; }
    }

    static int failed;
    static void Expect(string name, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + name); if (!ok) failed++; }

    // steps are pairs of (seconds, stick y); y = NaN means controller inactive
    static int Play(WalkGesture g, ref double t, params float[] steps)
    {
        for (int i = 0; i < steps.Length; i += 2)
            for (double end = t + steps[i]; t < end; t += 0.015) g.Update(t, !float.IsNaN(steps[i + 1]), steps[i + 1]);
        return g.Walking;
    }

    // right hand chosen: holds the right stick and the left (walk) stick for a moment
    static int RightStick(WalkGesture g, ref double t, float right, float left)
    {
        for (double end = t + 0.3; t < end; t += 0.015) g.Update(t, true, right, false, 0f, 0, false, left);
        return g.Walking;
    }

    // touches the pad at one height; times alternate between touching and lifted
    static int Tap(WalkGesture g, ref double t, float y, params float[] times)
    {
        for (int i = 0; i < times.Length; i++)
            for (double end = t + times[i]; t < end; t += 0.015) g.Update(t, true, 0f, false, i % 2 == 0 ? y : 0f, 0, i % 2 == 0);
        return g.Walking;
    }

    // slides the thumb from one height to another, then lifts it
    static int SlidePad(WalkGesture g, ref double t, float seconds, float from, float to)
    {
        for (double start = t; t < start + seconds; t += 0.015) g.Update(t, true, 0f, false, from + (to - from) * (float)((t - start) / seconds), 0, true);
        for (double end = t + 0.3; t < end; t += 0.015) g.Update(t, true, 0f);
        return g.Walking;
    }

    // presses the pad at one height for a moment, then lets go
    static int Press(WalkGesture g, ref double t, float y)
    {
        for (double end = t + 0.5; t < end; t += 0.015) g.Update(t, true, 0f, true, y, 0, true);
        for (double end = t + 0.3; t < end; t += 0.015) g.Update(t, true, 0f);
        return g.Walking;
    }

    // holds a D-pad direction for a moment, then lets go
    static int DPad(WalkGesture g, ref double t, int dir)
    {
        for (double end = t + 0.5; t < end; t += 0.015) g.Update(t, true, 0f, false, 0f, dir);
        for (double end = t + 0.3; t < end; t += 0.015) g.Update(t, true, 0f);
        return g.Walking;
    }

    static int keyWalk;     // the direction in the desktop tests

    // holds keys for a moment: w, s, f and b (side buttons), t (another key), x (VRChat not in front), nothing for none
    static int Hold(KeyGesture g, ref double t, double seconds, string keys)
    {
        KeyState k = new KeyState { Focused = !keys.Contains("x"), W = keys.Contains("w"), S = keys.Contains("s"), Forward = keys.Contains("f"), Back = keys.Contains("b"), Typing = keys.Contains("t") };
        for (double end = t + seconds; t < end; t += 0.015) keyWalk = g.Update(t, k, keyWalk);
        return keyWalk;
    }

    static int TapKeys(KeyGesture g, ref double t, string keys, int times)
    {
        for (int i = 0; i < times; i++) { Hold(g, ref t, 0.1, keys); Hold(g, ref t, 0.1, ""); }
        return Hold(g, ref t, 0.5, "");
    }

    static KeyGesture NewKeys(DesktopKeys keys, ref double t)
    {
        KeyGesture g = new KeyGesture { Keys = keys };
        keyWalk = 0;
        Hold(g, ref t, 0.6, "");
        return g;
    }

    static void DesktopTests()
    {
        double t = 0;
        for (int d = 1; d >= -1; d -= 2)
        {
            string n = d > 0 ? "keys forward: " : "keys backward: ", key = d > 0 ? "w" : "s", other = d > 0 ? "s" : "w";
            string button = d > 0 ? "f" : "b", otherButton = d > 0 ? "b" : "f";

            KeyGesture g = NewKeys(DesktopKeys.DoubleTap, ref t);
            Expect(n + "holding does not start", Hold(g, ref t, 2, key) == 0 && Hold(g, ref t, 1, "") == 0);
            Expect(n + "one tap does not start", TapKeys(g, ref t, key, 1) == 0);
            Hold(g, ref t, 0.1, key); Hold(g, ref t, 0.3, "");
            Expect(n + "a nudge and then walking does not start", Hold(g, ref t, 1, key) == 0 && Hold(g, ref t, 0.5, "") == 0);
            Hold(g, ref t, 0.1, "t"); Hold(g, ref t, 0.05, "");
            Expect(n + "a double letter in a word does not start", TapKeys(g, ref t, key, 2) == 0);
            Expect(n + "side buttons do nothing when double tap is chosen", TapKeys(g, ref t, button, 2) == 0);
            Expect(n + "double tap starts", TapKeys(g, ref t, key, 2) == d);
            Expect(n + "keeps going with the same key", Hold(g, ref t, 1, key) == d && Hold(g, ref t, 1, "") == d);
            Expect(n + "keeps going with VRChat in the background", Hold(g, ref t, 5, "x" + other) == d);
            Expect(n + "opposite key stops", Hold(g, ref t, 0.05, other) == 0);
            Hold(g, ref t, 0.5, ""); TapKeys(g, ref t, key, 2);
            Expect(n + "tapping the opposite key twice only stops", TapKeys(g, ref t, other, 2) == 0);
            TapKeys(g, ref t, key, 2); Hold(g, ref t, 0.3, key);
            Expect(n + "opposite key stops with the first still held", Hold(g, ref t, 0.05, "ws") == 0);
            Expect(n + "stays stopped when the opposite key is let go first", Hold(g, ref t, 0.1, key) == 0 && Hold(g, ref t, 0.5, "") == 0);
            TapKeys(g, ref t, key, 2); Hold(g, ref t, 0.1, "ws");
            Expect(n + "stays stopped when the first key is let go first", Hold(g, ref t, 0.1, other) == 0 && Hold(g, ref t, 0.5, "") == 0);
            Hold(g, ref t, 0.1, key); Hold(g, ref t, 0.05, "x");
            Expect(n + "taps on both sides of a window change do not start", Hold(g, ref t, 0.1, key) == 0 && Hold(g, ref t, 0.5, "") == 0);

            n = d > 0 ? "side button forward: " : "side button back: ";
            g = NewKeys(DesktopKeys.SideButtons, ref t);
            Expect(n + "double tap does not start", TapKeys(g, ref t, key, 2) == 0);
            Expect(n + "press starts", TapKeys(g, ref t, button, 1) == d);
            Expect(n + "same press again stops", TapKeys(g, ref t, button, 1) == 0);
            Expect(n + "and again starts", TapKeys(g, ref t, button, 1) == d);
            Expect(n + "other button turns around", TapKeys(g, ref t, otherButton, 1) == -d);
            Expect(n + "and its next press stops", TapKeys(g, ref t, otherButton, 1) == 0);
            Expect(n + "holding the button only counts once", Hold(g, ref t, 3, button) == d && Hold(g, ref t, 0.5, "") == d);
            Expect(n + "opposite key stops", Hold(g, ref t, 0.05, other) == 0);
            Hold(g, ref t, 0.5, "");
            Expect(n + "does not start against a held key", Hold(g, ref t, 0.5, other + button) == 0 && Hold(g, ref t, 0.5, "") == 0);
            Expect(n + "works while the key is held", Hold(g, ref t, 0.1, key) == 0 && Hold(g, ref t, 0.1, key + button) == d && Hold(g, ref t, 0.1, button) == d);
            keyWalk = 0;
            Expect(n + "stop works while the button is held", Hold(g, ref t, 0.5, button) == 0);
            Hold(g, ref t, 0.5, "x" + button);
            Expect(n + "held while switching to VRChat does not start", Hold(g, ref t, 0.5, button) == 0);
            Expect(n + "both together do not start", Hold(g, ref t, 0.1, "") == 0 && Hold(g, ref t, 0.5, "fb") == 0 && Hold(g, ref t, 0.5, button) == 0);

            n = d > 0 ? "mouse and keys forward: " : "mouse and keys backward: ";
            g = NewKeys(DesktopKeys.Both, ref t);
            Expect(n + "button starts, opposite key stops", TapKeys(g, ref t, button, 1) == d && TapKeys(g, ref t, other, 1) == 0);
            Expect(n + "double tap starts, button stops", TapKeys(g, ref t, key, 2) == d && TapKeys(g, ref t, button, 1) == 0);
            Expect(n + "double tap starts, other button turns around", TapKeys(g, ref t, key, 2) == d && TapKeys(g, ref t, otherButton, 1) == -d);
            Expect(n + "key only stops that, even tapped twice", TapKeys(g, ref t, key, 2) == 0);
            Expect(n + "same key does not stop the button's walk", TapKeys(g, ref t, button, 1) == d && TapKeys(g, ref t, key, 2) == d);

            g = NewKeys(DesktopKeys.Off, ref t);
            Expect(n + "off ignores every key", TapKeys(g, ref t, key, 2) == 0 && TapKeys(g, ref t, button, 2) == 0);
        }
    }

    static int SelfTest()
    {
        DesktopTests();

        for (int d = 1; d >= -1; d -= 2)
        {
            double t = 0; WalkGesture g = new WalkGesture();
            string n = d > 0 ? "forward: " : "backward: ";
            Expect(n + "holding does not latch", Play(g, ref t, 1f, 0f, 3f, d, 1f, 0f) == 0);
            Expect(n + "one flick does not latch", Play(g, ref t, 0.1f, d, 1f, 0f) == 0);
            Expect(n + "walk, brief pause, walk does not latch", Play(g, ref t, 2f, d, 0.15f, 0f, 2f, d, 1f, 0f) == 0);
            Expect(n + "two slow flicks do not latch", Play(g, ref t, 0.1f, d, 0.6f, 0f, 0.1f, d, 1f, 0f) == 0);
            Expect(n + "flicks in opposite directions do not latch", Play(g, ref t, 0.1f, d, 0.1f, 0f, 0.1f, -d, 1f, 0f) == 0);
            Expect(n + "double flick starts", Play(g, ref t, 0.1f, d, 0.1f, 0f, 0.1f, d) == d);
            Expect(n + "keeps going with the stick released", Play(g, ref t, 30f, 0f) == d);
            Expect(n + "keeps going when pushed the same way", Play(g, ref t, 1f, d, 1f, 0f) == d);
            Expect(n + "opposite push stops", Play(g, ref t, 0.1f, -d, 1f, 0f) == 0);
            Expect(n + "holding the opposite way stops", Play(g, ref t, 0.1f, d, 0.1f, 0f, 0.1f, d, 1f, 0f, 2f, -d, 1f, 0f) == 0);
            Expect(n + "double flick the other way reverses", Play(g, ref t, 0.1f, d, 0.1f, 0f, 0.1f, d, 1f, 0f, 0.1f, -d, 0.1f, 0f, 0.1f, -d, 1f, 0f) == -d);
            Expect(n + "short dropout keeps walking", Play(g, ref t, 0.5f, float.NaN, 0.5f, 0f) == -d);
            Expect(n + "lost controller stops", Play(g, ref t, 1.5f, float.NaN) == 0);
        }

        for (int d = 1; d >= -1; d -= 2)
        {
            string n = d > 0 ? "pad forward: " : "pad backward: ";
            double t = 0; WalkGesture g = new WalkGesture { Method = Method.IndexPad };
            for (double end = t + 1; t < end; t += 0.015) g.Update(t, true, 0f, false, 0.9f * d);
            Expect(n + "touching without pressing does not start", g.Walking == 0);
            Expect(n + "stick double flick does not start", Play(g, ref t, 0.1f, d, 0.1f, 0f, 0.1f, d, 1f, 0f) == 0);
            Expect(n + "press starts", Press(g, ref t, 0.6f * d) == d);
            Expect(n + "same press keeps going", Press(g, ref t, 0.6f * d) == d);
            Expect(n + "opposite press stops", Press(g, ref t, -0.6f * d) == 0);
            Expect(n + "opposite again reverses", Press(g, ref t, -0.6f * d) == -d);
            // where a real thumb landed when aiming for the top and for the bottom
            float[] same = d > 0 ? new[] { -0.05f, 0f, 0.03f, 0.11f, 0.19f, 0.34f } : new[] { -0.29f, -0.45f, -0.51f, -0.8f };
            float[] other = d > 0 ? new[] { -0.29f, -0.45f, -0.51f, -0.8f } : new[] { -0.05f, 0f, 0.03f, 0.11f, 0.19f, 0.34f };
            foreach (float y in same)
            {
                WalkGesture real = new WalkGesture { Method = Method.IndexPad };
                Expect(n + "real press at " + y + " starts", Press(real, ref t, y) == d);
            }
            foreach (float y in other)
            {
                WalkGesture real = new WalkGesture { Method = Method.IndexPad, Walking = d };
                Expect(n + "real press at " + y + " stops", Press(real, ref t, y) == 0);
            }
            Expect(n + "stick the opposite way stops", Play(g, ref t, 0.1f, d, 0.5f, 0f) == 0);

            Press(g, ref t, d);
            for (double end = t + 1; t < end; t += 0.015) g.Update(t, true, 0f, true, t < end - 0.5 ? d : -d);
            Expect(n + "sliding while pressed keeps going", g.Walking == d);

            n = d > 0 ? "right hand forward: " : "right hand backward: ";
            t = 0; g = new WalkGesture { Method = Method.IndexPad, Walking = d };
            Expect(n + "turning stick does not stop the pad", RightStick(g, ref t, -d, 0f) == d);
            Expect(n + "walk stick stops the pad", RightStick(g, ref t, 0f, -d) == 0);
            t = 0; g = new WalkGesture { Walking = d };
            Expect(n + "right stick stops its own flick", RightStick(g, ref t, -d, 0f) == 0);
            t = 5; g = new WalkGesture { Walking = d };
            Expect(n + "walk stick stops the right flick", RightStick(g, ref t, 0f, -d) == 0);

            n = d > 0 ? "slide forward: " : "slide backward: ";
            t = 0; g = new WalkGesture { Method = Method.IndexSlide };
            Expect(n + "resting thumb does not start", SlidePad(g, ref t, 3f, 0.5f * d, 0.5f * d) == 0);
            Expect(n + "slow drift does not start", SlidePad(g, ref t, 3f, -0.9f * d, 0.9f * d) == 0);
            Expect(n + "short slide does not start", SlidePad(g, ref t, 0.2f, 0f, 0.5f * d) == 0);
            Expect(n + "press and double tap do not start", Press(g, ref t, d) == 0 && Tap(g, ref t, d, 0.1f, 0.1f, 0.1f, 1f) == 0);
            Expect(n + "slide starts", SlidePad(g, ref t, 0.2f, -0.6f * d, 0.6f * d) == d);
            Expect(n + "same slide keeps going", SlidePad(g, ref t, 0.2f, -0.6f * d, 0.6f * d) == d);
            Expect(n + "opposite slide stops", SlidePad(g, ref t, 0.2f, 0.6f * d, -0.6f * d) == 0);
            Expect(n + "opposite again reverses", SlidePad(g, ref t, 0.2f, 0.6f * d, -0.6f * d) == -d);
            Expect(n + "stick the opposite way stops", Play(g, ref t, 0.1f, d, 0.5f, 0f) == 0);

            n = d > 0 ? "tap top: " : "tap bottom: ";
            t = 0; g = new WalkGesture { Method = Method.IndexDoubleTap };
            Expect(n + "one tap does not start", Tap(g, ref t, 0.9f * d, 0.1f, 1f) == 0);
            Expect(n + "two slow taps do not start", Tap(g, ref t, 0.9f * d, 0.1f, 0.6f, 0.1f, 1f) == 0);
            Expect(n + "middle of the pad does not start", Tap(g, ref t, 0.1f * d, 0.1f, 0.1f, 0.1f, 1f) == 0);
            Tap(g, ref t, 0.9f * d, 0.1f, 0.1f);
            Expect(n + "one tap on each end does not start", Tap(g, ref t, -0.9f * d, 0.1f, 1f) == 0);
            Expect(n + "press and slide do not start", Press(g, ref t, d) == 0 && SlidePad(g, ref t, 0.2f, -0.6f * d, 0.6f * d) == 0);
            t += 1;
            Expect(n + "double tap starts", Tap(g, ref t, 0.6f * d, 0.1f, 0.1f, 0.1f, 1f) == d);
            Expect(n + "same double tap keeps going", Tap(g, ref t, 0.6f * d, 0.1f, 0.1f, 0.1f, 1f) == d);
            Expect(n + "three opposite taps only stop", Tap(g, ref t, -0.6f * d, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 1f) == 0);
            Expect(n + "opposite again reverses", Tap(g, ref t, -0.6f * d, 0.1f, 0.1f, 0.1f, 1f) == -d);
            Expect(n + "stick the opposite way stops", Play(g, ref t, 0.1f, d, 0.5f, 0f) == 0);

            t = 0; g = new WalkGesture { Method = Method.IndexPad };
            Expect(n + "tap and slide ignored when press is chosen", Tap(g, ref t, d, 0.1f, 0.1f, 0.1f, 1f) == 0 && SlidePad(g, ref t, 0.2f, -0.6f * d, 0.6f * d) == 0);

            n = d > 0 ? "d-pad up: " : "d-pad down: ";
            t = 0; g = new WalkGesture { Method = Method.FrameDPad };
            Expect(n + "press starts", DPad(g, ref t, d) == d);
            Expect(n + "same press keeps going", DPad(g, ref t, d) == d);
            Expect(n + "opposite press stops", DPad(g, ref t, -d) == 0);
            Expect(n + "opposite again reverses", DPad(g, ref t, -d) == -d);
            Expect(n + "stick the opposite way stops", Play(g, ref t, 0.1f, d, 0.5f, 0f) == 0);
            t = 0; g = new WalkGesture();
            foreach (Method m in Enum.GetValues(typeof(Method)))
            {
                t = 5; g = new WalkGesture { Method = m, Walking = d };
                Play(g, ref t, 0.1f, 0f);
                for (double end = t + 30; t < end; t += 0.015) g.Update(t, false, 0f, false, 0f, 0, false, 0f, true);
                Expect(n + m + " keeps walking while the overlay is open", g.Walking == d);
                Expect(n + m + " keeps walking after it closes", Play(g, ref t, 1f, 0f) == d);
                Expect(n + m + " still stops with the stick after that", Play(g, ref t, 0.1f, -d, 0.5f, 0f) == 0);
                g.Walking = d;
                for (double end = t + 2; t < end; t += 0.015) g.Update(t, false, 0f, false, 0f, 0, false, 0f, true);
                Expect(n + m + " stops if the controller dies with the overlay open", Play(g, ref t, 1.5f, float.NaN) == 0);
            }
            t = 0; g = new WalkGesture();
            Expect(n + "ignored when the stick is chosen", DPad(g, ref t, d) == 0 && Press(g, ref t, d) == 0);
        }

        using (UdpClient rx = new UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
        {
            rx.Client.ReceiveTimeout = 2000;
            new Osc(((System.Net.IPEndPoint)rx.Client.LocalEndPoint).Port).Forward(1f);
            System.Net.IPEndPoint from = null;
            string got = BitConverter.ToString(rx.Receive(ref from));
            string want = BitConverter.ToString(Encoding.ASCII.GetBytes("/input/Vertical\0,f\0\0")) + "-3F-80-00-00";
            Expect("OSC message is byte-exact", got == want);
            Expect("OSC sends nothing else in VR", rx.Available == 0);
            Osc osc = new Osc(((System.Net.IPEndPoint)rx.Client.LocalEndPoint).Port) { Runs = true };
            string run = BitConverter.ToString(Encoding.ASCII.GetBytes("/input/Run\0\0,i\0\0"));
            for (int dir = 1; dir >= -1; dir--)
            {
                osc.Forward(dir);
                Expect("OSC run message on desktop is byte-exact for " + dir, BitConverter.ToString(rx.Receive(ref from)) == run + (dir != 0 ? "-00-00-00-01" : "-00-00-00-00"));
                Expect("OSC move message follows for " + dir, BitConverter.ToString(rx.Receive(ref from)) == BitConverter.ToString(Osc.Packet("/input/Vertical", dir)));
            }
        }
        return failed;
    }
}
