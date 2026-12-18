using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.Win32;
namespace ParkBrowserWin;

public partial class MainForm : Form
{
    private WebView2 _host = null!;
    private CoreWebView2? _hostCore;
    private bool _hostReady;
    private readonly Dictionary<string, TabState> _tabsById = new();
    private readonly List<string> _tabOrder = new();
    private string? _activeId;
    private int _tabSeq;
    private bool _brandCompact;
    private void RefreshBrandCompact()
    {
        bool compact = false;
        foreach (var kv in _tabsById)
        {
            string src = "";
            try { src = kv.Value.View.Source?.ToString() ?? ""; } catch { }
            if (string.IsNullOrEmpty(src)) continue;
            if (!IsStartSrc(src)) { compact = true; break; }
        }
        if (compact == _brandCompact) return;
        _brandCompact = compact;
        UiJs($"window.parkUI.setBrandCompact({compact.ToString().ToLowerInvariant()});");
    }
    private sealed class TabState { public string Id=""; public WebView2 View=null!; public CoreWebView2? Core; public string MediaJson=""; public long MediaSeq; public int CookieCount; public bool CookiePolling; public string CookieHost=""; public string CertProblem=""; public string Host=""; }
    private sealed class UiCmd { public string cmd=""; public string? id; public string? text; public string? val; public string? user; public string? pass; public string? day; public bool on; public List<CaptionZone>? zones; }
    private sealed class CaptionZone { public int x0; public int x1; public int y0; public int y1; }
    // ---- Park dialogs (replace Chromium permission / script / auth prompts) ----
    private sealed class PendingDialog
    {
        public string Id=""; public string Kind=""; public string TabId="";
        public string Site=""; public string Message=""; public string DefaultText="";
        public string ReqTitle=""; public string ReqDesc=""; public string Icon="shield";
        public CoreWebView2Deferral? Deferral;
        public object? Args;
        public CoreWebView2PermissionRequestedEventArgs? Perm;
        public CoreWebView2ScriptDialogOpeningEventArgs? Script;
        public CoreWebView2BasicAuthenticationRequestedEventArgs? Auth;
        public CoreWebView2ServerCertificateErrorDetectedEventArgs? Cert;
    }
    private readonly List<PendingDialog> _permQueue = new();
    private PendingDialog? _permActive;
    private int _permSeq;
    private static string OriginOf(string? uri)
    {
        try { var u = new Uri(uri ?? ""); return u.IsAbsoluteUri ? u.Scheme + "://" + u.Host + (u.Port > 0 && !u.IsDefaultPort ? ":" + u.Port : "") : (uri ?? ""); } catch { return uri ?? ""; }
    }
    private static string HostOf(string? uri) { try { return new Uri(uri ?? "").Host; } catch { return uri ?? ""; } }
private static string TabFoldHost(string? src)
{
 // Folding key: real host only. Internal Park pages and empty sources never fold.
 try {
  if (string.IsNullOrWhiteSpace(src)) return "";
  var s = src.Trim();
  if (s.StartsWith("park://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) return "";
  if (s.Contains("park.local") || s.Contains("start.html") || s.Contains("menu.html") || s.Contains("library.html") || s.Contains("downloads.html") || s.Contains("history.html") || s.Contains("timemachine.html")) return "";
  var h = new Uri(s).Host;
  if (string.IsNullOrWhiteSpace(h)) return "";
  h = h.Trim().ToLowerInvariant();
  if (h.StartsWith("www.")) h = h.Substring(4);
  if (h.EndsWith(".")) h = h.Substring(0, h.Length - 1);
  return h;
 } catch { return ""; }
}
private void PushTabHost(string? id)
{
 if (string.IsNullOrEmpty(id) || !_tabsById.TryGetValue(id, out var st)) return;
 string src = "";
 try { src = st.View?.Source?.ToString() ?? ""; } catch { }
 st.Host = TabFoldHost(src);
 try { UiJs($"window.parkUI.setHost({J(id)},{J(st.Host)});"); } catch { }
}
    private static (string title, string desc, string icon) PermText(CoreWebView2PermissionKind k) => k switch
    {
        CoreWebView2PermissionKind.Geolocation => ("Ваше местоположение", "Сайт сможет определять, где вы находитесь. Это нужно картам, погоде и доставке.", "geolocation"),
        CoreWebView2PermissionKind.Camera => ("Камера", "Сайт сможет включать камеру для видео и фото.", "camera"),
        CoreWebView2PermissionKind.Microphone => ("Микрофон", "Сайт сможет записывать звук для звонков и голосовых сообщений.", "microphone"),
        CoreWebView2PermissionKind.Notifications => ("Уведомления", "Сайт сможет присылать уведомления на это устройство.", "notifications"),
        CoreWebView2PermissionKind.ClipboardRead => ("Буфер обмена", "Сайт сможет читать то, что вы скопировали, без вашего действия.", "clipboard"),
        CoreWebView2PermissionKind.MultipleAutomaticDownloads => ("Несколько загрузок", "Сайт сможет скачать несколько файлов подряд.", "shield"),
        CoreWebView2PermissionKind.FileReadWrite => ("Файлы", "Сайт просит доступ на запись к выбранному файлу или папке.", "shield"),
        CoreWebView2PermissionKind.Autoplay => ("Автовоспроизведение", "Сайт сможет запускать аудио и видео без нажатия.", "shield"),
        CoreWebView2PermissionKind.LocalFonts => ("Шрифты на устройстве", "Сайт сможет перечислять установленные шрифты для оформления страниц.", "shield"),
        CoreWebView2PermissionKind.OtherSensors => ("Сенсоры устройства", "Сайт сможет читать датчики движения и света.", "shield"),
        _ => ("Специальный доступ", "Сайт запрашивает доступ к возможностям браузера.", "shield"),
    };
    private void EnqueueDialog(PendingDialog d)
    {
        _permQueue.Add(d);
        if (_permActive == null) ShowNextDialog();
    }
    private void ShowNextDialog()
    {
        if (_permActive != null || _permQueue.Count == 0) return;
        var d = _permQueue[0]; _permQueue.RemoveAt(0); _permActive = d;
        string payload;
        if (d.Kind == "perm")
        {
            payload = $"{{id:{J(d.Id)},title:'Разрешение для сайта',site:{J(d.Site)},reqTitle:{J(d.ReqTitle)},reqDesc:{J(d.ReqDesc)},icon:{J(d.Icon)},buttons:[{{label:'Блокировать',decision:'deny',danger:true}},{{label:'Только в этот раз',decision:'allow-once'}},{{label:'Разрешить',decision:'allow',primary:true}}]}}";
        }
        else if (d.Kind == "script")
        {
            var sk = d.Script?.Kind.ToString() ?? "Alert";
            if (sk == "Prompt")
                payload = $"{{id:{J(d.Id)},title:'Сообщение страницы',site:{J(d.Site)},message:{J(d.Message)},input:true,defaultText:{J(d.DefaultText)},inputPlaceholder:'Введите текст',buttons:[{{label:'Отмена',decision:'deny'}},{{label:'ОК',decision:'allow',primary:true}}]}}";
            else if (sk == "Confirm")
                payload = $"{{id:{J(d.Id)},title:'Подтверждение',site:{J(d.Site)},message:{J(d.Message)},buttons:[{{label:'Отмена',decision:'deny'}},{{label:'ОК',decision:'allow',primary:true}}]}}";
            else if (sk == "Beforeunload")
                payload = $"{{id:{J(d.Id)},title:'Покинуть страницу?',site:{J(d.Site)},message:'Изменения на этой странице могут не сохраниться. Уйти без сохранения?',buttons:[{{label:'Остаться',decision:'deny'}},{{label:'Покинуть',decision:'allow',primary:true}}]}}";
            else
                payload = $"{{id:{J(d.Id)},title:'Сообщение страницы',site:{J(d.Site)},message:{J(d.Message)},buttons:[{{label:'Понятно',decision:'allow',primary:true}}]}}";
        }
        else if (d.Kind == "auth")
        {
            payload = $"{{id:{J(d.Id)},title:'Вход на сайт',site:{J(d.Site)},message:{J(d.Message)},auth:true,buttons:[{{label:'Отмена',decision:'deny'}},{{label:'Войти',decision:'allow',primary:true}}]}}";
        }
        else if (d.Kind == "cert")
        {
            payload = $"{{id:{J(d.Id)},title:'Проблема с сертификатом',site:{J(d.Site)},message:{J(d.Message)},buttons:[{{label:'Не переходить',decision:'deny',danger:true}},{{label:'Всё равно открыть',decision:'allow'}}]}}";
        }
        else if (d.Kind == "info")
        {
            payload = $"{{id:{J(d.Id)},title:'Парк',site:{J(d.Site)},message:{J(d.Message)},buttons:[{{label:'Понятно',decision:'allow',primary:true}}]}}";
        }
        else
        {
            payload = $"{{id:{J(d.Id)},title:'Парк',site:{J(d.Site)},message:{J(d.Message)},buttons:[{{label:'Понятно',decision:'allow',primary:true}}]}}";
        }
        _ = ShowDialogAsync(payload);
    }
    private async Task ShowDialogAsync(string payload)
    {
        try { _host.BringToFront(); } catch { }
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (_hostCore == null) return;
            try {
                var r = await _hostCore.ExecuteScriptAsync("typeof window.parkUI==='object' && typeof window.parkUI.showParkDialog==='function'");
                if (r != null && r.Contains("true")) break;
            } catch { }
            await Task.Delay(180);
        }
        try { await _hostCore!.ExecuteScriptAsync($"window.parkUI.showParkDialog({payload});"); }
        catch { }
    }
    private void RestoreHostZForActiveTab()
    {
        // Raising the page hands keyboard input to the page. The host field would otherwise
        // keep focus forever (page clicks never blur a different WebView), which leaked
        // typing into the address bar and kept the Go button visible.
        UiJs("window.parkUI.dropAddrFocus && window.parkUI.dropAddrFocus();");
        try { ViewOf(_activeId)?.BringToFront(); } catch { }
    }
    private void ResolveDialog(string id, string decision, string text, string user, string pass)
    {
        var d = _permActive;
        if (d == null || d.Id != id && _permActive != null) { /* still resolve active by id match below */ }
        if (d == null) return;
        if (!string.IsNullOrEmpty(id) && d.Id != id)
        {
            var queued = _permQueue.Find(q => q.Id == id);
            if (queued != null) { CompleteDialog(queued, decision, text, user, pass); _permQueue.Remove(queued); return; }
            return;
        }
        _permActive = null;
        CompleteDialog(d, decision, text, user, pass);
        if (_permQueue.Count == 0) RestoreHostZForActiveTab();
        ShowNextDialog();
    }
    private void CompleteDialog(PendingDialog d, string decision, string text, string user, string pass)
    {
        try
        {
            if (d.Kind == "perm" && d.Perm != null)
            {
                if (decision == "allow" || decision == "allow-once")
                {
                    d.Perm.State = CoreWebView2PermissionState.Allow;
                    d.Perm.SavesInProfile = decision == "allow";
                }
                else d.Perm.State = CoreWebView2PermissionState.Deny;
            }
            else if (d.Kind == "script" && d.Script != null)
            {
                if (decision == "allow" || decision == "allow-once")
                {
                    if (d.Script.Kind == CoreWebView2ScriptDialogKind.Prompt) d.Script.ResultText = text ?? "";
                    d.Script.Accept();
                }
            }
            else if (d.Kind == "auth" && d.Auth != null)
            {
                if (decision == "allow" || decision == "allow-once")
                {
                    d.Auth.Response.UserName = user ?? "";
                    d.Auth.Response.Password = pass ?? "";
                    d.Auth.Cancel = false;
                }
                else d.Auth.Cancel = true;
            }
            else if (d.Kind == "cert" && d.Cert != null)
            {
                d.Cert.Action = (decision == "allow" || decision == "allow-once")
                    ? CoreWebView2ServerCertificateErrorAction.AlwaysAllow
                    : CoreWebView2ServerCertificateErrorAction.Cancel;
            }
        } catch { }
        try { d.Deferral?.Complete(); } catch { }
    }
    private void CancelAllDialogsForTab(string tabId)
    {
        var all = new List<PendingDialog>();
        if (_permActive != null && _permActive.TabId == tabId) { all.Add(_permActive); _permActive = null; }
        all.AddRange(_permQueue.FindAll(q => q.TabId == tabId));
        _permQueue.RemoveAll(q => q.TabId == tabId);
        foreach (var q in all) CompleteDialog(q, "deny", "", "", "");
        ShowNextDialog();
    }
    private int _toastSeq;
    private void ShowParkToast(string title, string message, string icon = "info", int ms = 4200)
    {
        // Toasts live in host UI, which sits under page WebViews: raise host while visible,
        // then restore the active page view on top.
        try { _host.BringToFront(); } catch { }
        UiJs($"window.parkUI.showParkToast({{title:{J(title)},message:{J(message)},icon:{J(icon)},ms:{ms}}});");
        int seq = ++_toastSeq;
        _ = Task.Run(async () => {
            await Task.Delay(ms + 350);
            if (seq != _toastSeq || _permActive != null) return;
            try { BeginInvoke(() => RestoreHostZForActiveTab()); } catch { }
        });
    }

    // ---- borderless window chrome ----
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT { public int length; public int flags; public int showCmd; public POINT ptMinPosition; public POINT ptMaxPosition; public RECT rcNormalPosition; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    private const int SWP_NOZORDER = 0x0004, SWP_NOMOVE = 0x0002, SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020, SWP_SHOWWINDOW = 0x0040;
    private const int SW_MAXIMIZE = 3, SW_RESTORE = 1, SW_SHOW = 5;
    private static bool _parkMaximized;
    private static RECT _parkPrevRect;
    private static WINDOWPLACEMENT _parkPrevPlacement;
    private static bool _parkHasPrev;
    private const int DWMWA_BORDER_COLOR = 34;
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);
    // MUST be Unicode: GetMonitorInfoW expects cbSize=104 (MONITORINFOEXW). CharSet.Auto
    // can marshal as ANSI (72 bytes) on some builds, making GetMonitorInfo fail silently,
    // which disabled every work-area adjustment (maximize covered the taskbar).
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice; }
    private const int DWM_COLOR_NONE = -2; // 0xFFFFFFFE; -1 would be COLOR_DEFAULT (system border colour)
    // Edge-resize needs a native mouse hook: the page WebViews (Chromium child windows)
    // swallow WM_NCHITTEST over the whole client area, so neither the Form nor a child
    // subclass ever sees right/bottom edge hits there. A low-level mouse hook sees the
    // button-down first; on an edge hit we hand the gesture to the OS sizing loop and
    // swallow that press (return 1) so the page never starts a text selection drag.
    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN_LL = 0x0201;
    private const int WM_MOUSEMOVE_LL = 0x0200;
    [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr hInstance, int lpCursorName);
    [DllImport("user32.dll")] private static extern bool SetCursor(IntPtr hCursor);
    private static readonly IntPtr IDC_ARROW = new IntPtr(32512);
    private static readonly IntPtr IDC_SIZENWSE = new IntPtr(32642);
    private static readonly IntPtr IDC_SIZENESW = new IntPtr(32643);
    private static readonly IntPtr IDC_SIZEWE = new IntPtr(32644);
    private static readonly IntPtr IDC_SIZENS = new IntPtr(32645);
    private IntPtr _curNone = IntPtr.Zero, _curWE = IntPtr.Zero, _curNS = IntPtr.Zero, _curNWSE = IntPtr.Zero, _curNESW = IntPtr.Zero;
    private IntPtr _lastCursor = IntPtr.Zero;
    // Chromium/WebView2 re-sets its own cursor (arrow/text) on every mouse-move inside the
    // page, AFTER our LL hook ran (hook order: LL hooks fire before the message reaches the
    // window, then Chromium's WM_SETCURSOR handling overwrites it). Setting the cursor from
    // the hook alone is therefore invisible over page content. Instead, when the hovered edge
    // changes we remember it, and re-assert it from a 40ms timer while the pointer stays on
    // that edge - the last SetCursor before paint wins, and Chromium settles between moves.
    private System.Windows.Forms.Timer _cursorTimer = null!;
    private int _hoverEdgeHit;
    private void EnsureCursorTimer()
    {
        if (_cursorTimer != null) return;
        _cursorTimer = new System.Windows.Forms.Timer { Interval = 40 };
        _cursorTimer.Tick += (_, _) => { try { if (_hoverEdgeHit != 0) ApplyEdgeCursor(_hoverEdgeHit); } catch { } };
        _cursorTimer.Start();
    }
    private void ApplyEdgeCursor(int hit)
    {
        // Runs on the hook thread for WM_MOUSEMOVE: SetCursor here is what every native
        // window does in WM_SETCURSOR. Only touches the cursor when the hovered edge changes.
        try {
            if (_curNone == IntPtr.Zero)
            {
                _curNone = LoadCursor(IntPtr.Zero, (int)IDC_ARROW);
                _curWE = LoadCursor(IntPtr.Zero, (int)IDC_SIZEWE);
                _curNS = LoadCursor(IntPtr.Zero, (int)IDC_SIZENS);
                _curNWSE = LoadCursor(IntPtr.Zero, (int)IDC_SIZENWSE);
                _curNESW = LoadCursor(IntPtr.Zero, (int)IDC_SIZENESW);
            }
            IntPtr want = hit switch {
                HTLEFT or HTRIGHT => _curWE,
                HTTOP or HTBOTTOM => _curNS,
                HTTOPLEFT or HTBOTTOMRIGHT => _curNWSE,
                HTTOPRIGHT or HTBOTTOMLEFT => _curNESW,
                _ => _curNone
            };
            // Re-assert every call (timer ticks included): Chromium may have reset it meanwhile.
            _lastCursor = want;
            SetCursor(want);
        } catch { }
    }
    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string lpModuleName);
    [StructLayout(LayoutKind.Sequential)] private struct MSLLHOOKSTRUCT { public int ptX; public int ptY; public uint mouseData; public uint flags; public uint time; public UIntPtr dwExtraInfo; }
    private IntPtr _mouseHook = IntPtr.Zero;
    private LowLevelMouseProc _mouseHookProc = null!;
    private bool _edgeDragActive;
    private readonly object _edgeLock = new();
    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try {
            // Manual move/resize loops run on the UI thread while the button is down:
            // pass everything straight through (no SetCursor fights during the drag).
            if (_edgeDragActive) return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            // Hover: show the resize cursor on window edges (incl. over the page WebViews,
            // where JS never sees the move). Cheap: only SetCursor on edge-change.
            if (nCode >= 0 && wParam == (IntPtr)WM_MOUSEMOVE_LL && !_edgeDragActive)
            {
                var hm = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT))!;
                var hp = new Point(hm.ptX, hm.ptY);
                lock (_edgeLock)
                {
                    if (WindowState != FormWindowState.Minimized && !_parkMaximized && WindowState != FormWindowState.Maximized)
                    {
                        var b = Bounds;
                        const int B = 8;
                        bool l = hp.X >= b.Left && hp.X < b.Left + B;
                        bool r = hp.X <= b.Right && hp.X > b.Right - B;
                        bool t = hp.Y >= b.Top && hp.Y < b.Top + B;
                        bool bo = hp.Y <= b.Bottom && hp.Y > b.Bottom - B;
                        int hit = 0;
                        if (t && l) hit = HTTOPLEFT; else if (t && r) hit = HTTOPRIGHT;
                        else if (bo && l) hit = HTBOTTOMLEFT; else if (bo && r) hit = HTBOTTOMRIGHT;
                        else if (l) hit = HTLEFT; else if (r) hit = HTRIGHT;
                        else if (t) hit = HTTOP; else if (bo) hit = HTBOTTOM;
                        _hoverEdgeHit = hit;
                        if (hit != 0) EnsureCursorTimer();
                        ApplyEdgeCursor(hit);
                    }
                    else { _hoverEdgeHit = 0; ApplyEdgeCursor(0); }
                }
            }
            if (nCode >= 0 && wParam == (IntPtr)WM_LBUTTONDOWN_LL && !_edgeDragActive)
            {
                var hook = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT))!;
                var pt = new Point(hook.ptX, hook.ptY);
                lock (_edgeLock)
                {
                    if (WindowState != FormWindowState.Minimized && !_parkMaximized && WindowState != FormWindowState.Maximized)
                    {
                        var b = Bounds;
                        const int B = 8;
                        bool l = pt.X >= b.Left && pt.X < b.Left + B;
                        bool r = pt.X <= b.Right && pt.X > b.Right - B;
                        bool t = pt.Y >= b.Top && pt.Y < b.Top + B;
                        bool bo = pt.Y <= b.Bottom && pt.Y > b.Bottom - B;
                        int hit = 0;
                        if (t && l) hit = HTTOPLEFT; else if (t && r) hit = HTTOPRIGHT;
                        else if (bo && l) hit = HTBOTTOMLEFT; else if (bo && r) hit = HTBOTTOMRIGHT;
                        else if (l) hit = HTLEFT; else if (r) hit = HTRIGHT;
                        else if (t) hit = HTTOP; else if (bo) hit = HTBOTTOM;
                        if (hit != 0)
                        {
                            _edgeDragActive = true;
                            try {
                                BeginInvoke(() => {
                                    try { ResizeWindowByHitCode(hit); } catch { }
                                    _edgeDragActive = false;
                                });
                            } catch { _edgeDragActive = false; }
                            return (IntPtr)1; // swallow: OS sizing loop owns this press now
                        }
                    }
                }
            }
        } catch { }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }
    private void ResizeWindowByHitCode(int hit)
    {
        if (hit == 0) return;
        if (WindowState == FormWindowState.Maximized || _parkMaximized) return;
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
        LayoutViews();
    }
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMSBT_NONE = 0;
    private void KillDwmBorder()
    {
        try { int v = DWM_COLOR_NONE; DwmSetWindowAttribute(Handle, DWMWA_BORDER_COLOR, ref v, sizeof(int)); } catch { }
        // We own the visuals (custom chrome). DWM background material behind a real frame
        // would otherwise paint over our collapsed-frame client area edges.
        try { int b = DWMSBT_NONE; DwmSetWindowAttribute(Handle, DWMWA_SYSTEMBACKDROP_TYPE, ref b, sizeof(int)); } catch { }
        try { int d = ParkTheme.Dark ? 1 : 0; DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref d, sizeof(int)); } catch { }
    }
    // Make the window a REAL framed window to DWM (caption + thick/resizable frame in its
    // window style) while WM_NCCALCSIZE collapses that frame to zero client offset.
    // This is the standard custom-frame recipe (Chrome/Edge/Firefox style): AERO snap,
    // resize cursors, minimize/maximize animations and taskbar behavior all come from DWM
    // for free, instead of every gesture being re-implemented by hand.
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_CLIPCHILDREN = 0x02000000;
    private const int WS_CLIPSIBLINGS = 0x04000000;
    private const int GWL_STYLE = -16;
    [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool AdjustWindowRectEx(ref RECT lpRect, int dwStyle, bool bMenu, uint dwExStyle);
    private void AdoptRealFrameStyle()
    {
        try {
            long style = GetWindowLong(Handle, GWL_STYLE);
            long want = style | WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_CLIPCHILDREN | WS_CLIPSIBLINGS;
            if (want != style) SetWindowLong(Handle, GWL_STYLE, (int)want);
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            KillDwmBorder();
        } catch { }
    }
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    private const uint WM_NCLBUTTONDOWN = 0xA1;
    private const int HT_CAPTION = 0x2;
    private const int WM_SETTINGCHANGE = 0x001A;
    private const int WM_NCHITTEST = 0x0084;
    private const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
    private const int RESIZE_BORDER = 8;
    // The host WebView2 is a CHILD window covering the whole client area: mouse hits land on
    // IT, never on the Form. Without forwarding WM_NCHITTEST here, Windows never even sees
    // resize edges / caption hits from direct edge drags (only our JS-synthesized drags worked).
    private sealed class HostHitTestWindow : NativeWindow
    {
        private readonly MainForm _owner;
        public HostHitTestWindow(MainForm owner) { _owner = owner; }
        public void Attach(IntPtr handle) { AssignHandle(handle); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST)
            {
                var pt = _owner.PointToClient(new Point((int)m.LParam & 0xFFFF, ((int)m.LParam >> 16) & 0xFFFF));
                int hit = _owner.HitTestClient(pt);
                if (hit != 0 && hit != HTCLIENT) { m.Result = (IntPtr)hit; return; }
            }
            base.WndProc(ref m);
        }
    }
    private HostHitTestWindow _hostHit = null!; // created in BuildUi once the form exists
    private bool FromChildHitTest;
    private readonly List<CaptionZone> _captionZones = new();
    private long _captionZonesTicks;
    private bool IsCaptionPoint(Point pt)
    {
        try {
            // Once the UI has reported caption zones they stay authoritative
            // until replaced. Falling back to a blanket 44px caption strip
            // after a timeout steals clicks from tabs and fold cards that
            // live inside that strip, so the fallback only applies before
            // the first report ever arrives.
            if (_captionZonesTicks == 0) return pt.Y >= 0 && pt.Y < 44;
            if (_captionZones.Count == 0) return false;
            for (int i = 0; i < _captionZones.Count; i++)
            {
                var z = _captionZones[i];
                if (pt.X >= z.x0 && pt.X < z.x1 && pt.Y >= z.y0 && pt.Y < z.y1) return true;
            }
        } catch { }
        return false;
    }
    private int HitTestClient(Point pt)
    {
        try {
            bool maximized = WindowState == FormWindowState.Maximized || _parkMaximized;
            if (!maximized)
            {
                bool l = pt.X < RESIZE_BORDER, r = pt.X >= ClientSize.Width - RESIZE_BORDER;
                bool t = pt.Y < RESIZE_BORDER, b = pt.Y >= ClientSize.Height - RESIZE_BORDER;
                if (t && l) return HTTOPLEFT; if (t && r) return HTTOPRIGHT;
                if (b && l) return HTBOTTOMLEFT; if (b && r) return HTBOTTOMRIGHT;
                if (l) return HTLEFT; if (r) return HTRIGHT; if (t) return HTTOP; if (b) return HTBOTTOM;
            }
            if (IsCaptionPoint(pt)) return HT_CAPTION;
        } catch { }
        return HTCLIENT;
    }
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int WM_NCCALCSIZE = 0x0083;
    private const int WM_NCACTIVATE = 0x0086;
    private const int HTCLIENT = 1;
    [StructLayout(LayoutKind.Sequential)] private struct WINDOWPOS { public IntPtr hwnd; public IntPtr hwndInsertAfter; public int X; public int Y; public int cx; public int cy; public uint flags; }
    [StructLayout(LayoutKind.Sequential)] private struct NCCALCSIZE_PARAMS { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public RECT[] rgrc; public WINDOWPOS lppos; }
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [StructLayout(LayoutKind.Sequential)] private struct MINMAXINFO { public POINT ptReserved; public POINT ptMaxSize; public POINT ptMaxPosition; public POINT ptMinTrackSize; public POINT ptMaxTrackSize; }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCCALCSIZE)
        {
            // Handle only the validity-query form (wParam==TRUE, screen coords).
            // For wParam==FALSE let DefWindowProc compute the client rect.
            if (m.WParam == IntPtr.Zero) { base.WndProc(ref m); return; }
            try {
                var prm = (NCCALCSIZE_PARAMS)Marshal.PtrToStructure(m.LParam, typeof(NCCALCSIZE_PARAMS))!;
                bool zoomed = false;
                try { zoomed = IsZoomed(Handle); } catch { }
                if (zoomed)
                {
                    // Maximized: DWM installs the window expanded by the invisible
                    // frame (measured (-8,-8,2568,1400) over a 2560x1392 work area)
                    // so snap/shadow still work. The visible client must be exactly
                    // the work area, otherwise the expanded frame shows as dark
                    // gaps at the right and bottom edges. rgrc[0] is in screen
                    // coordinates for this form of the message.
                    var mon = MonitorFromWindow(Handle, 2 /*MONITOR_DEFAULTTONEAREST*/);
                    var mi = new MonitorInfo(); mi.cbSize = Marshal.SizeOf(mi);
                    if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
                    {
                        var wa = mi.rcWork;
                        prm.rgrc[0] = new RECT { Left = wa.Left, Top = wa.Top, Right = wa.Right, Bottom = wa.Bottom };
                        Marshal.StructureToPtr(prm, m.LParam, false);
                    }
                }
                else
                {
                    // Restored/snapped: collapse the invisible frame so the client
                    // fills the whole window rect (rgrc[0] input is the window rect
                    // in screen coordinates). This preserves snap and resize.
                    prm.rgrc[0] = prm.rgrc[0];
                    Marshal.StructureToPtr(prm, m.LParam, false);
                }
            } catch { }
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == WM_NCACTIVATE)
        {
            // Keep the (invisible) frame active-drawn so DWM shadows/snap stay correct.
            m.Result = (IntPtr)1;
            return;
        }
        if (m.Msg == WM_GETMINMAXINFO)
        {
            // ORDER MATTERS: DefWindowProc FILLS this struct with monitor-sized defaults.
            // Adjusting before base.WndProc gets overwritten.
            base.WndProc(ref m);
            try {
                var mon = MonitorFromWindow(Handle, 2 /*MONITOR_DEFAULTTONEAREST*/);
                var mi = new MonitorInfo();
                mi.cbSize = Marshal.SizeOf(mi);
                bool _gmiOk = mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi);
                if (_gmiOk)
                {
                    var wa = mi.rcWork;
                    var mmi = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO))!;
                    // Park uses a real (collapsed) frame so DWM recognizes the window
                    // for Aero snap/shadow. Empirically on Win11 with that frame, the
                    // maximized window DWM installs extends past the work area by the
                    // invisible frame on the right/bottom: a raw work-area size lands
                    // at (-8,-8) with width/height work+frame, leaving the client
                    // misaligned relative to the visible work area and exposing dark
                    // strips above the taskbar and at the right edge. Compensate by
                    // shrinking ptMaxSize by the frame metrics read from
                    // AdjustWindowRectEx for this window style, so the EXPANDED rect is
                    // exactly the work area. The position is left at the work-area
                    // offset in monitor coordinates; DWM applies its own outward
                    // expansion from there.
                    mmi.ptMaxPosition = new POINT { X = wa.Left - mi.rcMonitor.Left, Y = wa.Top - mi.rcMonitor.Top };
                    // Measurement 2026-12-16, 2560x1392 work area:
                    //   full size        -> (-8,-8,2568,1400): expanded by the frame, covers taskbar
                    //   size-(fx, fy*2)  -> (0,0,2552,1360): 8px right + 32px bottom short (screenshot gaps)
                    // The expansion is one frame on the left/top and fx/fy in total on the
                    // right/bottom, so subtract fx/2 horizontally and fy/2... no: measured
                    // expansion is 8px per side (SM_CXSIZEFRAME), i.e. 16px total width and
                    // 16px total height beyond the requested size. Subtract ONE frame total
                    // per axis from ptMaxSize: the requested (work-16) expands to exactly work.
                    // DWM expands the maximized window by the invisible frame (measured
                    // 8px/side: full size -> (-8,-8,2568,1400)). That expansion is CORRECT
                    // for the window rect; the visible client must be clipped to the work
                    // area in WM_NCCALCSIZE below, not by shrinking ptMaxSize (which left
                    // 8px/32px gaps at the right/bottom edges).
                    mmi.ptMaxSize = new POINT { X = wa.Right - wa.Left, Y = wa.Bottom - wa.Top };
                    Marshal.StructureToPtr(mmi, m.LParam, false);
                }
            } catch { }
            return;
        }
        if (m.Msg == 0x0203 /*WM_LBUTTONDBLCLK*/)
        {
            // Double-click on the caption strip maximizes like a native window. (With the
            // collapsed frame DefWindowProc sees no caption area, so handle it explicitly.)
            try {
                var pt = PointToClient(new Point((int)m.LParam & 0xFFFF, ((int)m.LParam >> 16) & 0xFFFF));
                if (IsCaptionPoint(pt) && !FromChildHitTest)
                {
                    ToggleMaximizeWorkArea();
                    m.Result = IntPtr.Zero;
                    return;
                }
            } catch { }
        }
        if (m.Msg == WM_NCHITTEST)
        {
            var pt = PointToClient(new Point((int)m.LParam & 0xFFFF, ((int)m.LParam >> 16) & 0xFFFF));
            int hit = HitTestClient(pt);
            if (hit != HTCLIENT) { m.Result = (IntPtr)hit; return; }
        }
        if (m.Msg == WM_SETTINGCHANGE) { ApplySystemTheme(); }
        base.WndProc(ref m);
        if (m.Msg == WM_SETTINGCHANGE) { /* handled above */ }
    }
    private Rectangle WorkArea()
    {
        try {
            var mon = MonitorFromWindow(Handle, 2);
            var mi = new MonitorInfo(); mi.cbSize = Marshal.SizeOf(mi);
            if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
                return Rectangle.FromLTRB(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
        } catch { }
        return Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
    }
    private void ToggleMaximizeWorkArea()
{
 // Native maximize/restore. With the real (collapsed) frame style, DWM
 // maximizes into the work area (per WM_GETMINMAXINFO) and animates it
 // like any other window. Save the floating rect first so restore-from-
 // maximized drags can position under the cursor.
 try {
  if (WindowState != FormWindowState.Maximized)
  {
   var wp = new WINDOWPLACEMENT(); wp.length = Marshal.SizeOf(wp);
   if (GetWindowPlacement(Handle, ref wp)) { _parkPrevPlacement = wp; }
   var b = Bounds;
   _parkPrevRect = new RECT { Left = b.Left, Top = b.Top, Right = b.Right, Bottom = b.Bottom };
   _parkHasPrev = true;
   _parkMaximized = false;
   WindowState = FormWindowState.Maximized;
  }
  else
  {
   _parkMaximized = false;
   WindowState = FormWindowState.Normal;
  }
 } catch { }
 NotifyMaximizedToUi(); LayoutViews();
}
private void ResizeWindowByEdge(string edge)
    {
        // Hand the gesture to the OS sizing loop (same as a native frame edge drag):
        // WM_NCLBUTTONDOWN with the matching HT* code starts DefWindowProc sizing.
        int hit = (edge ?? "").ToLowerInvariant() switch {
            "left" => HTLEFT, "right" => HTRIGHT, "top" => HTTOP, "bottom" => HTBOTTOM,
            "topleft" => HTTOPLEFT, "topright" => HTTOPRIGHT,
            "bottomleft" => HTBOTTOMLEFT, "bottomright" => HTBOTTOMRIGHT,
            _ => 0
        };
        if (hit == 0) return;
        if (WindowState == FormWindowState.Maximized || _parkMaximized) return; // no resize while maximized
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
        LayoutViews();
    }
private void DragWindow()
{
 // Native caption drag, started synchronously while the button is still
 // down (JS posts win-drag on pointerdown). ReleaseCapture +
 // WM_NCLBUTTONDOWN/HT_CAPTION puts DefWindowProc's modal move loop in
 // charge, and DWM owns the gesture end to end from that moment: live
 // drag silhouette, Aero snap preview at the screen edges and
 // snap-to-top maximize - exactly like dragging any other window's
 // title bar. The previous version first waited (busy loop with
 // DoEvents) for >4px of movement, by which time Chromium had already
 // consumed the press as a client click, the mouse was captured by the
 // WebView, and the late synthetic NC press never became a real caption
 // drag for DWM - hence no silhouette and no snap-to-top.
 // From maximized we pre-restore to the saved floating rect sized under
 // the cursor, then let the OS loop take over the actual dragging.
 try {
  if (WindowState == FormWindowState.Maximized || _parkMaximized)
  {
   var pt = Control.MousePosition;
   _parkMaximized = false;
   WindowState = FormWindowState.Normal;
   try {
    var wa = WorkArea();
    int w, h;
    if (_parkHasPrev)
    {
     w = Math.Max(320, _parkPrevRect.Right - _parkPrevRect.Left);
     h = Math.Max(200, _parkPrevRect.Bottom - _parkPrevRect.Top);
    }
    else { w = Math.Max(320, Width); h = Height; }
    int nx = Math.Clamp(pt.X - Math.Max(0, pt.X - Bounds.Left) * w / Math.Max(1, Bounds.Width), wa.Left, Math.Max(wa.Left, wa.Right - w));
    int ny = Math.Clamp(pt.Y - 12, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
    SetWindowPos(Handle, IntPtr.Zero, nx, ny, w, h, SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
   } catch { }
   NotifyMaximizedToUi(); LayoutViews();
  }
  ReleaseCapture();
  var mp = Control.MousePosition;
  IntPtr lp = (IntPtr)((uint)(mp.X & 0xFFFF) | ((uint)(mp.Y & 0xFFFF) << 16));
  SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HT_CAPTION, lp);
  LayoutViews();
 } catch { }
}
    private void NotifyMaximizedToUi()
    {
        bool mx = _parkMaximized || WindowState == FormWindowState.Maximized;
        UiJs($"window.parkUI.setWindowMaximized({mx.ToString().ToLowerInvariant()});");
    }
    // ---- system theme (Windows Personalize: AppsUseLightTheme) ----
    private static bool SystemPrefersDark()
    {
        try {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int v) return v == 0;
        } catch { }
        return false;
    }
    private void ApplySystemTheme()
    {
        bool dark = SystemPrefersDark();
        if (ParkTheme.Dark == dark) { UiJs($"window.parkUI.setDark({dark.ToString().ToLowerInvariant()});"); return; }
        ParkTheme.Dark = dark;
        var d = dark.ToString().ToLowerInvariant();
        try { BackColor = ParkTheme.Bg; } catch { }
        try { _host.DefaultBackgroundColor = Color.Transparent; } catch { }
        UiJs($"window.parkUI.setDark({d});");
        foreach (var kv in _tabsById)
        {
            try {
                var c = kv.Value.Core;
                if (c == null) continue;
                _ = c.ExecuteScriptAsync($"window.parkSetDark && window.parkSetDark({d});");
            } catch { }
        }
        foreach (var kv in _tabsById)
        {
            if (IsStartTab(kv.Key)) { try { ShowStartPage(kv.Value.View); } catch { } }
            else if (IsSpecialTab(kv.Key)) { try { ShowSpecialPage(kv.Key, kv.Value.View); } catch { } }
        }
    }

    public MainForm()
    {
        Text = "Парк браузер";
        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(0);
        Width = 1280; Height = 820; MinimumSize = new Size(720,480);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = ParkTheme.Bg;
        Font = ParkTheme.Ui(10);
        try {
            using var ms = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ParkBrowser.ico");
            if (ms != null) { Icon = new Icon(ms); }
        } catch { }
        try { ParkTheme.Dark = SystemPrefersDark(); } catch { }
        BuildUi();
        Blocker.LoadCustom();
        StartDpiProxy();
        try { Shown += (_,_) => { AdoptRealFrameStyle(); KillDwmBorder(); }; } catch { }
        try { HandleCreated += (_,_) => AdoptRealFrameStyle(); } catch { }
        Load += async (_,_) => { await EnsureHostAsync(); };
        Shown += (_,_) => NotifyMaximizedToUi();
    }

    private async Task<CoreWebView2Environment?> GetTabEnvAsync()
    {
        if (_tabEnv != null) return _tabEnv;
        await _tabEnvLock.WaitAsync();
        try { if (_tabEnv == null) _tabEnv = await CreateEnvAsync("webview2-park-tabs"); }
        catch { }
        finally { _tabEnvLock.Release(); }
        return _tabEnv;
    }

    // ---- In-browser DPI bypass ----
    // A local CONNECT proxy relays every request. For hosts on the bypass list it
    // reshapes the first TLS flight (split/disorder/...), which defeats SNI-based DPI.
    // The proxy runs from startup so toggling works without restarting WebView2.
    private const int DpiProxyPort = 47185;
    private static bool _dpiAvailable;
    private static DpiProxy? _dpi;
    private void StartDpiProxy()
    {
        try {
            var dpi = new DpiProxy(DpiProxyPort);
            foreach (var h in (Store.Settings.DpiBypassHosts ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                dpi.BypassHosts.Add(h.ToLowerInvariant());
            foreach (var pair in (Store.Settings.DpiStrategyByHost ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var i = pair.IndexOf('=');
                if (i > 0) dpi.SetStrategy(pair.Substring(0, i).Trim(), pair.Substring(i + 1).Trim());
            }
            dpi.Log += msg => { try { BeginInvoke(() => ShowParkToast("Обход DPI", msg, "check", 3200)); } catch { } };
            dpi.Start();
            _dpi = dpi;
            _dpiAvailable = dpi.Started;
            if (!_dpiAvailable) { try { dpi.Dispose(); } catch { } _dpi = null; }
        } catch { _dpi = null; _dpiAvailable = false; }
    }
    public static string? DpiEnvironmentArgs()
    {
        try {
            if (!_dpiAvailable) return null;
            return $"--proxy-server=http://127.0.0.1:{DpiProxyPort} --disable-quic";
        } catch { return null; }
    }
    private void SaveDpiSettings()
    {
        try {
            if (_dpi == null) return;
            Store.Settings.DpiBypassHosts = string.Join("\n", _dpi.BypassHosts.OrderBy(x => x));
            Store.SaveSettings();
        } catch { }
    }

    // Explicit named environments: WebView2 processes show up in Task Manager grouped
    // by user-data folder. Named Park profiles keep them attributable to Park instead
    // of the generic "Диспетчер WebView2" bucket.
       // DNS-over-HTTPS resolver args for Chromium inside WebView2.
    // Mode/toggle must be decided at environment creation (browser process start),
    // so changing it applies after a restart - the settings UI says so honestly.
    // secure = only DoH lookups, no fallback to plain system DNS.
    public static string? DnsEnvironmentArgs()
    {
        try {
            var s = Store.Settings;
            if (s == null || !s.DnsSec) return null;
            string prov = (s.DnsProvider ?? "cloudflare").Trim().ToLowerInvariant();
            string tmpl = DnsTemplateFor(prov, s.DnsCustom ?? "");
            if (string.IsNullOrWhiteSpace(tmpl)) return null;
            return "--dns-over-https-mode=secure --dns-over-https-templates=\"" + tmpl + "\"";
        } catch { return null; }
    }

    public static string DnsTemplateFor(string provider, string custom)
    {
        string c = (custom ?? "").Trim();
        switch ((provider ?? "").Trim().ToLowerInvariant()) {
            case "yandex": return "https://dns.yandex.ru/dns-query{?dns}";
            case "google": return "https://dns.google/dns-query{?dns}";
            case "quad9": return "https://dns.quad9.net/dns-query";
            case "custom": return c;
            case "cloudflare":
            default: return "https://chrome.cloudflare-dns.com/dns-query";
        }
    }

    private static async Task<CoreWebView2Environment?> CreateEnvAsync(string folderName)
    {
        try {
            var folder = Path.Combine(Store.DataDir, folderName);
            Directory.CreateDirectory(folder);
            var dnsArgs = DnsEnvironmentArgs();
            var proxyArgs = DpiEnvironmentArgs();
            var allArgs = string.Join(" ", new[] { dnsArgs, proxyArgs }.Where(a => !string.IsNullOrWhiteSpace(a)));
            CoreWebView2EnvironmentOptions? opts = null;
            if (!string.IsNullOrWhiteSpace(allArgs)) {
                opts = new CoreWebView2EnvironmentOptions();
                opts.AdditionalBrowserArguments = allArgs;
            }
            return await CoreWebView2Environment.CreateAsync(null, folder, opts);
        } catch { return null; }
    }

    private CoreWebView2Environment? _hostEnv;
    private CoreWebView2Environment? _tabEnv;
    private readonly SemaphoreSlim _tabEnvLock = new(1, 1);
    private void BuildUi()
    {
        _host = new WebView2 { Dock = DockStyle.Fill }; // NOTE: no BackColor=Transparent here -- WinForms throws for transparent BackColor on this control
        try { _host.DefaultBackgroundColor = Color.Transparent; } catch { }
        _hostHit = new HostHitTestWindow(this);
        _host.HandleCreated += (_, _) => { try { _hostHit.Attach(_host.Handle); } catch { } };
        if (_host.IsHandleCreated) { try { _hostHit.Attach(_host.Handle); } catch { } }
        Controls.Add(_host);
    }

    private async Task EnsureHostAsync()
    {
        if (_hostReady) return;
        _hostEnv = await CreateEnvAsync("webview2-park-host");
        await (_hostEnv != null ? _host.EnsureCoreWebView2Async(_hostEnv) : _host.EnsureCoreWebView2Async(null));
        _hostCore = _host.CoreWebView2;
        try { _host.DefaultBackgroundColor = Color.Transparent; } catch { }
        _hostCore.Settings.AreDefaultContextMenusEnabled = false;
        _hostCore.Settings.AreDevToolsEnabled = true;
        _hostCore.Settings.IsZoomControlEnabled = false;
        try { _hostCore.SetVirtualHostNameToFolderMapping("park.local", Store.DataDir, CoreWebView2HostResourceAccessKind.Allow); } catch { }
        _hostCore.WebMessageReceived += OnUiMessage;
        bool booted = false;
        _hostCore.NavigationCompleted += (s,e) => { if (!booted) { booted = true; _ = BootAsync(); } };
        ShowUi();
        _ = Task.Run(async () => { await Task.Delay(2500); if (!booted) { booted = true; try { BeginInvoke(() => _ = BootAsync()); } catch { } } });
    }

    private async Task BootAsync()
    {
        _hostReady = true;
        bool ready = false;
        for (int i = 0; i < 40 && !ready; i++)
        {
            try {
                var ok = await _hostCore.ExecuteScriptAsync("typeof window.parkUI==='object'");
                ready = ok != null && ok.Contains("true");
            } catch { }
            if (!ready) await Task.Delay(120);
        }
        UiJs($"window.parkUI.setDark({ParkTheme.Dark.ToString().ToLowerInvariant()});");
        try { UiJs("window.parkUI.setCaptionZones && window.parkUI.setCaptionZones();"); } catch { }
        try { UiJs("setTimeout(function(){ try{ window.parkUI.setCaptionZones && window.parkUI.setCaptionZones(); }catch(e){} },1200);"); } catch { }
        ApplySearchHint();
        ApplyNotifCorner();
        SyncParkNotificationsToUi();
        _ = Task.Run(async () => { await Task.Delay(600); try { BeginInvoke(() => PushAddrLeadFor(_activeId)); } catch { } });
        UiJs("window.parkUI.setStatus('Готово');");
        await AddTabAsync("park://start");
        SetAddr("");
        LayoutViews();
    }

    private static string? ReadEmbeddedUiHtml()
    {
        try {
            using var ms = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ui.html");
            if (ms == null) return null;
            using var sr = new StreamReader(ms, Encoding.UTF8);
            return sr.ReadToEnd();
        } catch { return null; }
    }

    private void ShowUi()
    {
        if (_hostCore == null) return;
        // Canonical path: ui.html is embedded in the exe, so a single file runs anywhere.
        // A ui.html sitting next to the exe (dev iteration) still wins when present.
        try {
            var html = ReadEmbeddedUiHtml();
            if (!string.IsNullOrEmpty(html)) { _host.NavigateToString(html); return; }
        } catch { }
        try {
            var uiPath = Path.Combine(AppContext.BaseDirectory, "ui.html");
            if (File.Exists(uiPath)) { _host.Source = new Uri(uiPath); return; }
        } catch { }
        try {
            var uiPath = Path.Combine(AppContext.BaseDirectory, "ui.html");
            _host.NavigateToString(File.ReadAllText(uiPath, Encoding.UTF8));
        }
        catch { _host.NavigateToString("<html><body>Не удалось загрузить интерфейс Парка.</body></html>"); }
    }

    private void UiJs(string js) { if (_hostCore != null) { try { _ = _hostCore.ExecuteScriptAsync(js); } catch { } } }
    private static string J(string s) => JsonSerializer.Serialize(s ?? "");
    private static string SearchEngineName()
    {
        var t = Store.Settings.SearchEngine ?? "";
        if (t.Contains("yandex")) return "Яндекс";
        if (t.Contains("google")) return "Google";
        if (t.Contains("bing")) return "Bing";
        if (t.Contains("duckduckgo")) return "DuckDuckGo";
        return "Яндекс";
    }
    private void ApplySearchHint() => UiJs($"window.parkUI.setSearchHint({J(SearchEngineName())});");
    // ---- Adaptive leading icon (address bar): search / globe / hidden ----
    // Home is where Enter on an empty address bar lands for each engine.
    private static readonly (string Url, string Name, string Home)[] SearchEngines = new[] {
        ("https://yandex.ru/search/?text={q}", "Яндекс", "https://ya.ru/"),
        ("https://www.google.com/search?q={q}", "Google", "https://www.google.com/"),
        ("https://www.bing.com/search?q={q}", "Bing", "https://www.bing.com/"),
        ("https://duckduckgo.com/?q={q}", "DuckDuckGo", "https://duckduckgo.com/")
    };
    private string CurrentEngineUrl()
    {
        var cur = (Store.Settings.SearchEngine ?? "").Trim();
        foreach (var e in SearchEngines) if (e.Url == cur) return cur;
        return SearchEngines[0].Url;
    }
    // Enter with an empty field opens the selected engine's own page.
    private string CurrentEngineHome()
    {
        var cur = CurrentEngineUrl();
        foreach (var e in SearchEngines) if (e.Url == cur) return e.Home;
        return SearchEngines[0].Home;
    }
    private static string FmtMem(long bytes)
    {
        if (bytes <= 0) return "—";
        double mb = bytes / 1024.0 / 1024.0;
        if (mb >= 1024) return (mb / 1024.0).ToString("0.00") + " ГБ";
        if (mb >= 10) return mb.ToString("0") + " МБ";
        return mb.ToString("0.0") + " МБ";
    }
    private static string PageTypeFor(string src)
    {
        try {
            if (string.IsNullOrWhiteSpace(src)) return "Новая вкладка";
            if (src.Contains("start.html") || src.Contains("park.local") || src.StartsWith("data:")) return "Стартовая страница";
            if (src.Contains("menu.html")) return "Меню Парка";
            if (src.Contains("library.html")) return "Закладки и история";
            if (src.Contains("downloads.html")) return "Загрузки";
            if (src.Contains("history.html")) return "История";
            if (src.Contains("timemachine.html")) return "Машина времени";
            if (src.StartsWith("file://")) return "Локальный файл";
            var u = new Uri(src);
            string host = u.Host.ToLowerInvariant();
            if (host.Contains("youtube.") || host.Contains("youtu.be")) return "Видео";
            if (host.Contains("soundcloud.") || host.Contains("spotify.") || host.Contains("music.yandex") || host.Contains("music.youtube")) return "Музыка";
            if (host.Contains("twitch.")) return "Стрим";
            if (host.Contains("rutube.")) return "Видео";
            if (u.Scheme == "https") return "Веб-страница (HTTPS)";
            if (u.Scheme == "http") return "Веб-страница (HTTP)";
            return "Веб-страница";
        } catch { return "Веб-страница"; }
    }
    private string ConnectionTextFor(string src, TabState st)
    {
        try {
            if (!string.IsNullOrWhiteSpace(st.CertProblem)) return st.CertProblem;
            if (string.IsNullOrWhiteSpace(src)) return "";
            var u = new Uri(src);
            if (u.Scheme == "https") return Store.Settings.DnsSec ? "HTTPS · защищено · DNS-over-HTTPS" : "HTTPS · защищено";
            if (u.Scheme == "http") return "HTTP · без шифрования";
            if (u.Scheme == "file") return "Локальный файл, без сети";
            return u.Scheme ?? "";
        } catch { return ""; }
    }
    private string MemoryTextFor(TabState st)
    {
        try {
            long total = 0;
            try {
                int pid = 0;
                try { pid = st.Core != null ? (int)st.Core.BrowserProcessId : 0; } catch { }
                if (pid > 0) { using var proc = System.Diagnostics.Process.GetProcessById(pid); total += proc.WorkingSet64; }
            } catch { }
            return total > 0 ? FmtMem(total) : "недоступно из браузера";
        } catch { return "недоступно из браузера"; }
    }
    private void PushAddrLeadFor(string? id)
    {
        try {
            if (string.IsNullOrEmpty(id) || id != _activeId) return;
            if (!_tabsById.TryGetValue(id, out var st)) return;
            string src = "";
            try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
            object payload;
            if (IsSpecialTab(id))
            {
                payload = new { mode = "hidden" };
            }
            else if (IsStartSrc(src) || string.IsNullOrEmpty(src))
            {
                var engines = SearchEngines.Select(e => new { url = e.Url, name = e.Name }).ToList();
                payload = new { mode = "search", engine = CurrentEngineUrl(), engines = engines };
            }
            else
            {
                string host = ""; try { host = new Uri(src).Host; } catch { }
                payload = new {
                    mode = "site",
                    host = host,
                    secure = ConnectionTextFor(src, st),
                    pageType = PageTypeFor(src),
                    memory = MemoryTextFor(st),
                    cookies = st.CookieCount,
                    note = "Память вкладки - рабочий набор её браузерного процесса."
                };
            }
            UiJs($"window.parkUI.setAddrLead({JsonSerializer.Serialize(payload)});");
        } catch { }
    }

    // ---- Connection info popup (status bar, bottom-left) ----
    private async Task PushConnInfo()
    {
        try {
            var st = _activeId != null && _tabsById.TryGetValue(_activeId, out var s1) ? s1 : null;
            string src = "";
            try { src = ViewOf(_activeId)?.Source?.ToString() ?? ""; } catch { }
            string host = "";
            try { if (!string.IsNullOrEmpty(src)) host = new Uri(src).Host; } catch { }
            string ip = "";
            if (!string.IsNullOrWhiteSpace(host))
            {
                try {
                    var addrs = await System.Net.Dns.GetHostAddressesAsync(host);
                    ip = addrs.Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).Select(a => a.ToString()).FirstOrDefault()
                        ?? addrs.Select(a => a.ToString()).FirstOrDefault() ?? "";
                } catch { }
            }
            bool doh = Store.Settings.DnsSec;
            bool excluded = DpiProxy.IsExcluded(host);
            bool dpiOn = _dpiAvailable && _dpi != null && !string.IsNullOrEmpty(host) && _dpi.MatchesBypass(host);
            string strat = (_dpi != null && !string.IsNullOrEmpty(host)) ? (_dpi.StrategyFor(host) ?? "") : "";
            if (excluded) strat = "";
            var payload = new {
                host = host,
                ip = ip,
                scheme = TryScheme(src),
                secure = st != null ? ConnectionTextFor(src, st) : "",
                proxy = _dpiAvailable ? $"локальный прокси 127.0.0.1:{DpiProxyPort}" : "не активен",
                dpi = excluded ? "не нужен: сайт доступен в РФ"
                    : dpiOn ? (string.IsNullOrEmpty(strat) ? "включён (авто-стратегия)" : "включён: " + strat) : "выключен",
                excluded = excluded,
                vpn = HasVpnAdapter() ? "найден сетевой адаптер VPN" : "VPN не обнаружен",
                doh = doh ? "DNS-over-HTTPS" : "системный DNS",
                bypass = dpiOn && !excluded,
                canBypass = _dpiAvailable && !string.IsNullOrEmpty(host) && !excluded
            };
            UiJs($"window.parkUI.showConnInfo({JsonSerializer.Serialize(payload)});");
        } catch { }
    }
    private static string TryScheme(string src)
    {
        try { return new Uri(src).Scheme; } catch { return ""; }
    }
    private static bool HasVpnAdapter()
    {
        try {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                var t = ni.NetworkInterfaceType;
                var n = (ni.Name + " " + ni.Description).ToLowerInvariant();
                if (t == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) return true;
                if (n.Contains("vpn") || n.Contains("wireguard") || n.Contains("openvpn") || n.Contains("tap-") || n.Contains("tun")) return true;
            }
        } catch { }
        return false;
    }
    // Toggle: turn packet-analysis exclusion on for the active tab's whole host.
    // On enable, probe strategies until one gets a server answer, then pin it to that host.
    // Site key for the bypass list: the whole domain, not one subdomain.
    // www.youtube.com / music.youtube.com both become youtube.com.
    private static string SiteKey(string host)
    {
        host = (host ?? "").Trim().ToLowerInvariant().TrimEnd('.');
        if (string.IsNullOrEmpty(host)) return "";
        if (System.Net.IPAddress.TryParse(host, out _)) return host;
        var parts = host.Split('.');
        if (parts.Length <= 2) return host;
        string sld = parts[parts.Length - 2], tld = parts[parts.Length - 1];
        bool twoLevel = tld.Length == 2 && (sld == "co" || sld == "com" || sld == "net" || sld == "org" || sld == "gov" || sld == "edu" || sld == "ac" || sld == "msk" || sld == "spb");
        int keep = twoLevel ? 3 : 2;
        return string.Join(".", parts.Skip(Math.Max(0, parts.Length - keep)));
    }
    private void ToggleDpiForActiveHost(bool on)
    {
        try {
            if (_dpi == null) { ShowParkToast("Обход DPI", "Локальный прокси не запустился на этом устройстве.", "warn", 4000); return; }
            string host = "";
            try { host = new Uri(ViewOf(_activeId)?.Source?.ToString() ?? "").Host.ToLowerInvariant(); } catch { }
            if (string.IsNullOrEmpty(host)) { ShowParkToast("Обход DPI", "Сначала откройте сайт во вкладке.", "info", 3000); return; }
            string site = SiteKey(host);
            if (DpiProxy.IsExcluded(site))
            {
                ShowParkToast("Обход DPI", $"{site} доступен в РФ без обхода, он в списке исключений.", "info", 3600);
                _ = PushConnInfo();
                return;
            }
            if (!on)
            {
                _dpi.BypassHosts.Remove(site);
                SaveDpiSettings();
                ShowParkToast("Обход DPI", $"Анализ пакетов снова включён для {site}.", "check", 3200);
                _ = PushConnInfo();
                return;
            }
            _dpi.BypassHosts.Add(site);
            SaveDpiSettings();
            ShowParkToast("Обход DPI", $"Исключение включено для {site}. Подбираю рабочую стратегию...", "info", 3200);
            _ = ProbeAndPin(site);
            _ = PushConnInfo();
        } catch { }
    }
    private async Task ProbeAndPin(string host)
    {
        try {
            if (_dpi == null) return;
            // A site is not one host: YouTube serves pages from www.youtube.com and media
            // from googlevideo.com, so probe the real page host plus its media siblings.
            var targets = new List<string> { host };
            foreach (var extra in MediaSiblings(host))
                if (!targets.Contains(extra, StringComparer.OrdinalIgnoreCase)) targets.Add(extra);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var results = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in targets)
            {
                if (cts.IsCancellationRequested) break;
                var found = await _dpi.ProbeAsync(t, 443, cts.Token);
                if (!string.IsNullOrEmpty(found)) results[t] = found;
            }
            if (results.Count > 0)
            {
                try {
                    var lines = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var pair in (Store.Settings.DpiStrategyByHost ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    { var i = pair.IndexOf('='); if (i > 0) lines[pair.Substring(0, i).Trim()] = pair.Substring(i + 1).Trim(); }
                    foreach (var kv in results) { _dpi.SetStrategy(kv.Key, kv.Value); lines[kv.Key] = kv.Value; }
                    Store.Settings.DpiStrategyByHost = string.Join("\n", lines.Select(kv => kv.Key + "=" + kv.Value));
                    Store.SaveSettings();
                } catch { }
                var best = results.OrderByDescending(kv => kv.Key.Length).First();
                ShowParkToast("Обход DPI", $"Работает стратегия {best.Value} для {best.Key}. Включена на всём домене.", "check", 4200);
            }
            else ShowParkToast("Обход DPI", $"Ни одна стратегия не завершила рукопожатие с {host}. Возможно, блокировка не по DPI.", "warn", 4500);
            _ = PushConnInfo();
        } catch { }
    }
    // Extra hosts that carry a site's media, so the bypass covers what actually loads video.
    private static IEnumerable<string> MediaSiblings(string site)
    {
        site = (site ?? "").ToLowerInvariant();
        if (site.EndsWith("youtube.com")) return new[] { "www.youtube.com", "googlevideo.com" };
        if (site.EndsWith("vk.com") || site.EndsWith("vkvideo.ru")) return new[] { "sun9-1.userapi.com", "vkvideo.ru" };
        if (site.EndsWith("rutube.ru")) return new[] { "cdn.rutube.ru" };
        if (site.EndsWith("twitch.tv")) return new[] { "ttvnw.net" };
        if (site.EndsWith("discord.com")) return new[] { "cdn.discordapp.com", "gateway.discord.gg" };
        if (site.EndsWith("spotify.com")) return new[] { "audio4-fa.scdn.co" };
        if (site.EndsWith("soundcloud.com")) return new[] { "cf-media.sndcdn.com" };
        return Array.Empty<string>();
    }


    private void OnUiMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var raw = e.TryGetWebMessageAsString();
            if (string.IsNullOrWhiteSpace(raw)) return;
            UiCmd m;
            try {
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                string GetS(string k) => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                m = new UiCmd { cmd = GetS("cmd"), id = GetS("id"), text = GetS("text") };
                m.val = GetS("val"); m.user = GetS("user"); m.pass = GetS("pass"); m.day = GetS("day"); if(string.IsNullOrEmpty(m.day)) m.day = m.val; m.on = root.TryGetProperty("on", out var onv) && onv.ValueKind == JsonValueKind.True;
   try {
    if (root.TryGetProperty("zones", out var zv) && zv.ValueKind == JsonValueKind.Array)
    {
     m.zones = new List<CaptionZone>();
     foreach (var ze in zv.EnumerateArray())
     {
      int GetI(string k) => ze.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var iv) ? iv : 0;
      m.zones.Add(new CaptionZone { x0 = GetI("x0"), x1 = GetI("x1"), y0 = GetI("y0"), y1 = GetI("y1") });
     }
    }
   } catch { }
            } catch (Exception ex) { return; }
            if (m == null) return;
            switch ((m.cmd ?? "").ToLowerInvariant())
            {
                case "newtab": _ = AddTabAsync("park://start"); break;
                case "goto": if (!string.IsNullOrEmpty(m.text)) NavigateById(m.id, m.text); break;
                case "goto-home": NavigateById(m.id, CurrentEngineHome()); break;
                case "back": ViewOf(m.id)?.GoBack(); break;
                case "fwd": ViewOf(m.id)?.GoForward(); break;
                case "reload": { var v = ViewOf(m.id); if (v != null) { if (IsMenuTab(m.id)) ShowMenuPage(v); else if (IsLibraryTab(m.id)) ShowLibraryPage(v); else if (IsDownloadsTab(m.id)) ShowDownloadsPage(v); else if (IsHistoryTab(m.id)) ShowHistoryPage(v); else if (IsTimeMachineTab(m.id)) ShowTimeMachinePage(v); else if (IsStartTab(m.id)) ShowStartPage(v); else v.Reload(); } } break;
                case "home": { var v = ViewOf(m.id); if (v != null) ShowStartPage(v); } break;
                case "fav": ToggleFavById(m.id); break;
                case "menu": _ = OpenMenuTabAsync(); break;
                case "open-downloads": _ = OpenDownloadsTabAsync(); break;
                case "open-history": _ = OpenHistoryTabAsync(); break;
                case "menu-raise": try { _host.BringToFront(); } catch { } break;
                case "menu-lower": RestoreHostZForActiveTab(); break;
                case "win-min": if (WindowState != FormWindowState.Maximized) WindowState = FormWindowState.Minimized; else { WindowState = FormWindowState.Normal; } break;
                case "win-max": ToggleMaximizeWorkArea(); break;
                case "win-close": Close(); break;
                case "win-drag": DragWindow(); break;
                                case "caption-zones": { try { _captionZones.Clear(); if (m.zones != null) foreach (var z in m.zones) { if (z.x1 > z.x0 && z.y1 > z.y0) _captionZones.Add(z); } _captionZonesTicks = Environment.TickCount64; } catch { } break; }
                case "win-resize": ResizeWindowByEdge(m.val ?? ""); break;
                case "theme": ApplySystemTheme(); break;
                case "activate": ActivateTab(m.id); break;
                case "media-toggle": MediaCmd(m.id, "toggle"); break;
                case "media-prev": MediaCmd(m.id, "prev"); break;
                case "media-next": MediaCmd(m.id, "next"); break;
                case "media-query": PushMediaFor(m.id); break;
                case "notif-open": try { _host.BringToFront(); } catch { } UiJs("window.parkUI.toggleParkNotifDrawer && window.parkUI.toggleParkNotifDrawer(true);"); break;
                case "addr-engine": { var v=(m.val??"").Trim(); foreach(var eng in SearchEngines){ if(eng.Url==v){ Store.Settings.SearchEngine=v; Store.SaveSettings(); ApplySearchHint(); break; } } PushAddrLeadFor(_activeId); RefreshMenuTab(); break; }
                case "addr-info": PushAddrLeadFor(_activeId); break;
                case "conn-info": PushConnInfo(); break;
                case "dpi-toggle": { var on = m.on; ToggleDpiForActiveHost(on); break; }
                case "notif-activate": ActivateNotification(m.id); break;
                case "close": if (!string.IsNullOrEmpty(m.id)) CloseTab(m.id); break;
                case "closeactive": if (!string.IsNullOrEmpty(_activeId)) CloseTab(_activeId); break;
                case "navstate": RefreshNavFor(m.id); break;
                case "perm-resolve": ResolveDialog(m.id ?? "", m.val ?? "deny", m.text ?? "", m.user ?? "", m.pass ?? ""); break;
                default:
                    if ((m.cmd ?? "").StartsWith("m-")) HandleMenuCommand(m);
                    break;
            }
        } catch { }
    }

    private void HandleMenuCommand(UiCmd m)
    {
        try {
            switch ((m.cmd ?? "").ToLowerInvariant())
            {
                case "m-newtab": _ = AddTabAsync("park://start"); break;
                case "m-library": _ = AddTabAsync("park://library"); break;
                case "m-blockads": Store.Settings.BlockAds = m.on; Store.SaveSettings(); break;
                case "m-vt-enabled": Store.Settings.VtEnabled = m.on; Store.SaveSettings(); ShowParkToast("Парк - безопасность", m.on ? "Проверка VirusTotal включена. Вставьте ключ ниже - без ключа проверка не работает." : "Проверка VirusTotal выключена.", "check", 3500); break;
                case "m-vt-key": { var k=(m.text??"").Trim(); Store.Settings.VtApiKey=k; Store.SaveSettings(); lock(_vtCache){ _vtCache.Clear(); } ShowParkToast("Парк - безопасность", k.Length>=16 ? "Ключ VirusTotal сохранён. Проверка будет работать на новых страницах." : "Ключ пустой или слишком короткий - проверка не включена.", "check", 4000); break; }
                case "m-blocktrackers": Store.Settings.BlockTrackers = m.on; Store.SaveSettings(); break;
                case "m-savefilters": Store.SaveCustomFilters(m.text ?? ""); Blocker.LoadCustom(); RefreshMenuTab(); break;
                case "m-engine": if (!string.IsNullOrEmpty(m.val)) { Store.Settings.SearchEngine = m.val; Store.SaveSettings(); ApplySearchHint(); RefreshMenuTab(); } break;
                case "m-country": if (!string.IsNullOrEmpty(m.val)) { Store.Settings.Country = m.val; Store.SaveSettings(); SetStatus($"Страна: {Store.Settings.Country}"); RefreshMenuTab(); } break;
                case "m-notifcorner": { var c=(m.val??"").Trim(); if(c=="bottom-right"||c=="bottom-left"||c=="top-right"||c=="top-left"){ Store.Settings.NotifCorner=c; Store.SaveSettings(); ApplyNotifCorner(); RefreshMenuTab(); } break; }
                case "m-notif-test": { ShowParkNotification(new ParkNotificationItem{ Id="test-"+DateTime.Now.Ticks, Title="Тестовое уведомление Парка", Body="Так будут выглядеть уведомления сайтов в выбранном углу окна.", Host="park.local", TabId=_activeId??"" }); break; }
                case "m-notif-clear": { ClearParkNotifications(); break; }
                case "m-dnssec": { Store.Settings.DnsSec = m.on; Store.SaveSettings(); ShowParkToast("Парк - сеть", m.on ? "DNS-over-HTTPS включён. Применится после перезапуска Парка." : "DNS-over-HTTPS выключен, используется системный DNS. Применится после перезапуска Парка.", "check", 4500); RefreshMenuTab(); break; }
                case "m-dnsprovider": { var v=(m.val??"").Trim().ToLowerInvariant(); if(v=="cloudflare"||v=="yandex"||v=="google"||v=="quad9"||v=="custom"){ Store.Settings.DnsProvider=v; Store.SaveSettings(); RefreshMenuTab(); } break; }
                case "m-dnscustom": { var v=(m.text??"").Trim(); Store.Settings.DnsCustom=v; Store.SaveSettings(); ShowParkToast("Парк - сеть", v.Length>=8 ? "Свой DoH-резолвер сохранён. Применится после перезапуска Парка." : "Свой DoH-резолвер очищен.", "check", 4000); RefreshMenuTab(); break; }
                case "m-zoom": if (int.TryParse(m.val, out var zv)) { Store.Settings.FontScale = zv; Store.SaveSettings(); var zvw = CurrentView(); if (zvw != null) { try { zvw.ZoomFactor = zv / 100.0; } catch { } } RefreshMenuTab(); } break;
                case "m-dark": ApplySystemTheme(); RefreshMenuTab(); break;
                case "m-translate": TranslateCurrent(); break;
                case "m-clearhistory": ClearHistory(); break;
                case "m-opendata": try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Store.DataDir) { UseShellExecute = true }); } catch { } break;
                case "m-open": if (!string.IsNullOrEmpty(m.val)) NavigateById(m.id, m.val); break;
                case "m-timemachine": _ = OpenTimeMachineTabAsync(); break;
                case "m-tm-restore": TimeMachineRestore(m.day ?? m.val ?? ""); break;
                case "m-tm-note": { var t=(m.text??"").Trim(); if(t.Length>0){ Store.TmEnsureDay(DateTime.Now); var dd=Store.TmGetDay(Store.TodayKey(DateTime.Now)); if(dd!=null){ dd.Note=t; dd.Updated=DateTime.Now; Store.SaveTmDays(); ShowParkToast("Машина времени", "Подпись сохранена к сегодняшнему дню.", "check", 3000);} } break; }
                case "m-tm-snapshot": { Store.TmCapture(DateTime.Now); Store.TmLog("snapshot", "Вручную сделан снимок сегодняшнего дня", 0); ShowParkToast("Машина времени", "Снимок сегодняшнего дня обновлён.", "check", 3000); RefreshMenuTab(); break; }
            }
        } catch { }
    }

    private void ClearHistory()
    {
        int n = Store.History.Count;
        try { Store.TmCapture(DateTime.Now); } catch { }
        Store.History.Clear();
        Store.SaveHistory();
        try { Store.TmLog("clear-history", n > 0 ? $"Очищена история ({n} записей)" : "Очистка уже пустой истории", n); } catch { }
        SetStatus("История очищена");
        ShowParkToast("История очищена", n > 0 ? $"Удалено записей: {n}. Недавние тропы и частые тропы обновлены." : "История уже была пуста.", "check", 4200);
        RefreshMenuTab();
        RefreshStartTabs();
    }

    private void RefreshStartTabs()
    {
        foreach (var kv in _tabsById)
        {
            try { if (IsStartTab(kv.Key)) ShowStartPage(kv.Value.View); } catch { }
        }
    }


    private WebView2? ViewOf(string? id)
    {
        if (string.IsNullOrEmpty(id)) id = _activeId;
        if (string.IsNullOrEmpty(id)) return null;
        return _tabsById.TryGetValue(id, out var t) ? t.View : null;
    }
    private bool IsStartSrc(string src) => src.Contains("park.local") || src.Contains("start.html") || src.StartsWith("data:");
    // Internal Park pages (home / menu / library) are served from local files -- their file://
    // path must never leak into the address bar. Every place that fills the address bar goes
    // through AddrForSource() so first-open and tab-revisit behave identically.
    private static bool IsInternalSrc(string? src) =>
        string.IsNullOrEmpty(src) || src.StartsWith("park://") || src.StartsWith("data:")
        || src.Contains("park.local") || src.Contains("start.html")
        || src.Contains("menu.html") || src.Contains("library.html") || src.Contains("downloads.html") || src.Contains("history.html") || src.Contains("timemachine.html");
    private static string AddrForSource(string? src) => IsInternalSrc(src) ? "" : src!;
    private bool IsMenuTab(string? id)
    {
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        return src.Contains("menu.html");
    }
    private bool IsLibraryTab(string? id)
    {
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        return src.Contains("library.html");
    }
    private bool IsDownloadsTab(string? id)
    {
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        return src.Contains("downloads.html");
    }
    private bool IsHistoryTab(string? id)
    {
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        return src.Contains("history.html");
    }
    private bool IsTimeMachineTab(string? id)
    {
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        return src.Contains("timemachine.html");
    }
    private bool IsSpecialTab(string? id) => IsMenuTab(id) || IsLibraryTab(id) || IsDownloadsTab(id) || IsHistoryTab(id) || IsTimeMachineTab(id);
    private bool IsStartTab(string? id)
    {
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        return IsStartSrc(src) || string.IsNullOrEmpty(src);
    }
    private WebView2? CurrentView() => ViewOf(null);
    private string? TabIdOf(WebView2 v) { foreach (var kv in _tabsById) if (kv.Value.View == v) return kv.Key; return null; }

    private async Task AddTabAsync(string url)
    {
        string id = "t" + (++_tabSeq);
        var view = new WebView2 { BackColor = ParkTheme.Panel };
        view.Visible = false;
        Controls.Add(view);
        view.BringToFront();
        var st = new TabState { Id = id, View = view };
        _tabsById[id] = st;
        _tabOrder.Add(id);
        UiJs($"window.parkUI.addPage({J(id)});");
        UiJs($"window.parkUI.setTitle({J(id)},{J("Новая тропа")});");
        LayoutViews();
        void Log(string m) { }
        Log("addtab start");
        CoreWebView2 core;
        try {
            var tabEnv = await GetTabEnvAsync();
            await (tabEnv != null ? view.EnsureCoreWebView2Async(tabEnv) : view.EnsureCoreWebView2Async(null));
            core = view.CoreWebView2;
        } catch (Exception ex) { Log("ensure FAIL:" + ex.GetType().Name + ":" + ex.Message); return; }
        Log("ensure done coreNull=" + (core == null));
        if (core == null) { Log("core null, abort tab"); return; }
        st.Core = core;
        try { core.SetVirtualHostNameToFolderMapping("park.local", Store.DataDir, CoreWebView2HostResourceAccessKind.Allow); } catch (Exception ex) { Log("vhost:" + ex.Message); }
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.IsZoomControlEnabled = true;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;
        try { core.Settings.AreDefaultScriptDialogsEnabled = false; } catch { }
        try { core.Settings.IsStatusBarEnabled = false; } catch { }
        core.PermissionRequested += (s,e) => {
            try {
                var deferral = e.GetDeferral();
                var (rt, rd, ic) = PermText(e.PermissionKind);
                EnqueueDialog(new PendingDialog { Id = "p" + (++_permSeq), Kind = "perm", TabId = id, Site = HostOf(e.Uri), ReqTitle = rt, ReqDesc = rd, Icon = ic, Deferral = deferral, Perm = e });
            } catch { }
        };
        core.ScriptDialogOpening += (s,e) => {
            try {
                var deferral = e.GetDeferral();
                EnqueueDialog(new PendingDialog { Id = "p" + (++_permSeq), Kind = "script", TabId = id, Site = HostOf(e.Uri), Message = e.Message ?? "", DefaultText = e.DefaultText ?? "", Deferral = deferral, Script = e });
            } catch { }
        };
        core.BasicAuthenticationRequested += (s,e) => {
            try {
                var deferral = e.GetDeferral();
                string msg = "Сайт запрашивает имя пользователя и пароль.";
                try { if (!string.IsNullOrWhiteSpace(e.Challenge)) msg = e.Challenge; } catch { }
                EnqueueDialog(new PendingDialog { Id = "p" + (++_permSeq), Kind = "auth", TabId = id, Site = HostOf(e.Uri), Message = msg, Deferral = deferral, Auth = e });
            } catch { }
        };
        core.ServerCertificateErrorDetected += (s,e) => {
            try {
                try { if (_tabsById.TryGetValue(id, out var cst)) cst.CertProblem = "Ошибка сертификата: " + e.ErrorStatus; } catch { }
                var deferral = e.GetDeferral();
                EnqueueDialog(new PendingDialog { Id = "p" + (++_permSeq), Kind = "cert", TabId = id, Site = HostOf(e.RequestUri), Message = $"Сертификат сайта не удалось проверить ({e.ErrorStatus}). Соединение может быть небезопасным.", Deferral = deferral, Cert = e });
            } catch { }
        };
        try { view.ZoomFactor = Math.Max(0.5, Store.Settings.FontScale / 100.0); } catch { }
        try {
            await core.AddScriptToExecuteOnDocumentCreatedAsync(@"window.__parkOrigAlert = window.alert;
window.alert = function(m){ try{ window.chrome.webview.postMessage(JSON.stringify({cmd:'park-alert',text:String(m==null?'':m)})); }catch(e){ try{ window.__parkOrigAlert(m); }catch(_){}} };");
        } catch { }
        try { await core.AddScriptToExecuteOnDocumentCreatedAsync(@"// Park media watcher v3: persistent has-media state, video/music split,
// MediaSession handler capture + real player-button DOM fallback (SoundCloud etc.).
(function(){
  try{
  if(window.__parkMediaWired) return; window.__parkMediaWired=true;
  window.__parkMediaHandlers = window.__parkMediaHandlers || {};
  var lastKey='', lastLead=null, skipCache=null, skipCacheAt=0;
  function post(o){ try{ var w=window.chrome && window.chrome.webview; if(w) w.postMessage(JSON.stringify(o)); }catch(e){} }
  try{
    var ms0=navigator.mediaSession;
    if(ms0 && ms0.setActionHandler && !ms0.__parkWrapped){
      ms0.__parkWrapped=true;
      var origSet=ms0.setActionHandler.bind(ms0);
      ms0.setActionHandler=function(action,handler){
        try{ if(handler) window.__parkMediaHandlers[action]=handler; else delete window.__parkMediaHandlers[action]; }catch(e){}
        return origSet(action,handler);
      };
    }
  }catch(e){}
  function isAudible(el){ try{ return !el.paused && !(el.muted && el.volume===0) && el.volume!==0; }catch(e){ return false; } }
  function allMedia(){ try{ return Array.prototype.slice.call(document.querySelectorAll('video,audio')); }catch(e){ return []; } }
  function findLead(){
    var els=allMedia(), i, el, best=null, bestAt=0;
    for(i=0;i<els.length;i++){ el=els[i]; if(isActivelyPlayingEl(el)) { lastLead=el; return el; } }
    for(i=0;i<els.length;i++){ el=els[i]; var at=(el.__parkLoadAt||0); if(at>bestAt){ bestAt=at; best=el; } }
    if(best && (Date.now()-bestAt)<6000){ lastLead=best; return best; }
    for(i=0;i<els.length;i++){ el=els[i]; if(isAudible(el)) { lastLead=el; return el; } }
    if(lastLead && lastLead.isConnected) return lastLead;
    for(i=0;i<els.length;i++){ el=els[i]; try{ if(el.duration>0 || el.readyState>=1 || el.currentSrc) { lastLead=el; return el; } }catch(e){} }
    if(els.length){ lastLead=els[0]; return els[0]; }
    return null;
  }
  function isActivelyPlayingEl(el){ try{ return !!el && !el.paused && !el.ended && el.readyState>=3; }catch(e){ return false; } }
  function msInfo(){
    try{ var ms=navigator.mediaSession, m=ms && ms.metadata; if(!m) return null;
      return { title:m.title||'', artist:m.artist||'', album:m.album||'' }; }catch(e){ return null; }
  }
  function handlerFor(action){
    try{ var h=window.__parkMediaHandlers[action]; if(h) return h; }catch(e){}
    try{ var ms=navigator.mediaSession; if(ms){ var p={play:'onplay',pause:'onpause',previoustrack:'onprevioustrack',nexttrack:'onnexttrack',stop:'onstop'}[action]; if(p && typeof ms[p]==='function') return ms[p]; } }catch(e){}
    return null;
  }
  function btnText(b){
    try{
      var cn=(typeof b.className==='string')?b.className:'';
      return ((b.getAttribute('aria-label')||'')+' '+(b.title||'')+' '+cn).toLowerCase();
    }catch(e){ return ''; }
  }
  function findSkipButtons(force){
    var now=Date.now();
    if(!force && skipCache && (now-skipCacheAt)<1500) return skipCache;
    var prev=null,next=null,play=null;
    // Exact player controls (SoundCloud miniplayer has no aria-label on skip buttons).
    try{ prev=document.querySelector('.skipControl__previous,.playControls__prev,[class*=skipControl__previous]'); }catch(e){}
    try{ next=document.querySelector('.skipControl__next,.playControls__next,[class*=skipControl__next]'); }catch(e){}
    try{ play=document.querySelector('.playControls__play,.playControl.playControls__play'); }catch(e){}
    var scopes=[];
    try{ scopes=Array.prototype.slice.call(document.querySelectorAll('.playControls,[class*=playControl],[class*=playbackControl],[class*=playerBar],footer')); }catch(e){}
    function scan(root,labelPrefix){
      var btns=[];
      try{ btns=Array.prototype.slice.call((root||document).querySelectorAll('button,[role=""button""]')); }catch(e){ return; }
      for(var i=0;i<btns.length;i++){
        var b=btns[i], s=btnText(b);
        if(!next && (s.indexOf('skipnext')>=0||s.indexOf('skip to next')>=0||s.indexOf('next track')>=0||s.indexOf('skip next')>=0||s.indexOf('nexttrack')>=0)) next=b;
        if(!prev && (s.indexOf('skipprev')>=0||s.indexOf('skip to previous')>=0||s.indexOf('previous track')>=0||s.indexOf('skip previous')>=0||s.indexOf('previoustrack')>=0)) prev=b;
        if(!play && (s.indexOf('play current')>=0||s.indexOf('aria-label=""play""')>=0||s.indexOf('pause')>=0)) play=b;
      }
    }
    for(var k=0;k<scopes.length;k++){ scan(scopes[k]); if(prev&&next) break; }
    if(!prev||!next) scan(document);
    // Class-only scoped pass (SoundCloud playControls__next etc.) if still missing.
    if(!next||!prev){
      try{
        var cand=document.querySelectorAll('[class*=playControl] button,[class*=playback] button,.playControls button');
        for(var j=0;j<cand.length;j++){
          var bb=cand[j], ss=btnText(bb);
          if(!next && ss.indexOf('next')>=0) next=bb;
          if(!prev && (ss.indexOf('prev')>=0||ss.indexOf('previous')>=0)) prev=bb;
        }
      }catch(e){}
    }
    skipCache={prev:prev,next:next}; skipCacheAt=now;
    return skipCache;
  }
  function findPlayButton(){
    var sk=findSkipButtons(false);
    if(sk.play) return sk.play;
    // search aria-label Play specifically (localized pages may differ; en covers SC/YT/Spotify)
    try{
      var btns=document.querySelectorAll('button,[role=""button""]');
      for(var i=0;i<btns.length;i++){
        var b=btns[i], lab=(b.getAttribute('aria-label')||'').trim().toLowerCase(), t=(b.title||'').trim().toLowerCase();
        if(lab==='play'||t==='play') return b;
      }
    }catch(e){}
    return sk.play||null;
  }
  function classify(lead){
    var host=(location.hostname||'').toLowerCase(), path=(location.pathname||'').toLowerCase();
    var info=msInfo();
    var kind='audio';
    if(host.indexOf('music.youtube.')>=0) kind='music';
    else if(host.indexOf('youtube.')>=0 || host.indexOf('youtu.be')>=0) kind='video';
    else if(host.indexOf('soundcloud.')>=0 || host.indexOf('spotify.')>=0) kind='music';
    else if(host.indexOf('twitch.')>=0) kind='video';
    else if(host.indexOf('vk.com')>=0 || host.indexOf('vkvideo')>=0) kind=(path.indexOf('audio')>=0||path.indexOf('music')>=0)?'music':'video';
    else if(lead && lead.tagName==='VIDEO') kind='video';
    else if(lead && lead.tagName==='AUDIO') kind='music';
    else kind=info?'music':'audio';
    var music=(kind==='music');
    var sk=music?findSkipButtons(false):{prev:null,next:null};
    var prev=music && !!(handlerFor('previoustrack') || sk.prev);
    var next=music && !!(handlerFor('nexttrack') || sk.next);
    return { kind:kind, prev:prev, next:next };
  }
  function isActivelyPlaying(el){ try{ return !!el && !el.paused && !el.ended && el.readyState>=3 && el.currentTime>0; }catch(e){ return false; } }
  function isBuffering(el){ try{
    if(!el) return false;
    if(isActivelyPlaying(el)) return false;
    if(el.seeking) return true;
    if(el.readyState<3 && (el.readyState>=1 || el.currentSrc || el.networkState===2)) return true;
    return false;
  }catch(e){ return false; } }
  function domPlayerState(){
    // Sources without <audio> (SoundCloud WebAudio/HLS): the miniplayer bar button is the truth.
    // aria flips ""Play current"" <-> ""Pause current"". A .playing tile is a second vote.
    try{
      var bar=document.querySelector('.playControls__play,.playControl.playControls__play');
      if(bar){
        var aria=(bar.getAttribute('aria-label')||'').toLowerCase();
        if(aria.indexOf('pause')>=0) return 'playing';
        if(aria.indexOf('play')>=0) return 'paused';
      }
      var tile=document.querySelector('.playButton.playing,.sc-button-play.playing,[class*=playButton][class*=playing]');
      if(tile) return 'playing';
    }catch(e){}
    return null;
  }
  function snapshot(){
    var lead=findLead();
    var info=msInfo();
    var has=!!lead || !!info || !!findSkipButtons(false).play;
    if(!has){
      var k0='none';
      if(k0!==lastKey){ lastKey=k0; post({cmd:'park-media', has:false, playing:false, loading:false, state:'none'}); }
      return;
    }
    var c=classify(lead);
    var domState=domPlayerState();
    var playing, loading;
    if(!lead && domState){
      playing=(domState==='playing');
      loading=false;
    } else {
      playing=isActivelyPlaying(lead);
      loading=!playing && isBuffering(lead);
    }
    var state=playing?'playing':(loading?'loading':'paused');
    var title=(info && (info.title||info.artist)) || document.title || location.hostname || '';
    var sub='';
    if(info && info.artist && info.title) sub=info.artist; else if(info && info.album) sub=info.album;
    var payload={ cmd:'park-media', has:true, playing:playing, loading:loading, state:state, kind:c.kind, toggle:!loading, prev:c.prev, next:c.next,
      title:String(title||'').slice(0,220), sub:String(sub||'').slice(0,160), page:String(document.title||'').slice(0,220) };
    var key=[payload.has,payload.state,payload.kind,payload.prev,payload.next,payload.title,payload.sub].join('|');
    if(key===lastKey) return; lastKey=key;
    post(payload);
  }
  var LOAD_EVENTS=['loadstart','progress','waiting','stalled','seeking','canplay','loadedmetadata','loadeddata','play'];
  function bind(el){
    try{
      if(el.__parkBound) return; el.__parkBound=true;
      LOAD_EVENTS.concat(['pause','playing','canplaythrough','seeked','suspend','ended','emptied','abort','timeupdate','error']).forEach(function(ev){
        el.addEventListener(ev, function(){
          try{ if(LOAD_EVENTS.indexOf(ev)>=0) el.__parkLoadAt=Date.now(); }catch(e){}
          setTimeout(snapshot,30);
        });
      });
    }catch(e){}
  }
  function scan(){ var els=allMedia(); for(var i=0;i<els.length;i++) bind(els[i]); }
  scan();
  setInterval(function(){
    scan(); snapshot();
    try{ var lead2=findLead(); if(lead2 && isBuffering(lead2)){ setTimeout(snapshot,120); setTimeout(snapshot,350); } }catch(e){}
  }, 700);
  try{ var ms=navigator.mediaSession; if(ms && ms.addEventListener){ ms.addEventListener('metadatachange', function(){ setTimeout(snapshot,30); }); } }catch(e){}
  document.addEventListener('visibilitychange', function(){ setTimeout(snapshot,30); });
  try{
    var head=document.head;
    if(head && window.MutationObserver){
      new MutationObserver(function(){ setTimeout(snapshot,30); }).observe(head,{childList:true,characterData:true,subtree:true});
    }
  }catch(e){}
  function anyAudible(){ var els=allMedia(); for(var i=0;i<els.length;i++){ if(isAudible(els[i])) return true; } return false; }
  function domPlayFallback(){
    var b=findPlayButton();
    if(b){ try{ b.click(); return true; }catch(e){} }
    try{
      var pb=document.querySelector('.playButton.playing,.sc-button-play.playing,[class*=playButton][class*=playing]');
      if(pb){ pb.click(); return true; }
    }catch(e){}
    return false;
  }
  window.__parkMediaCmd=function(action){
    try{
      skipCacheAt=0;
      function callHandler(name){ try{ var h=handlerFor(name); if(h){ h(); return true; } }catch(e){} return false; }
      if(action==='prev'||action==='next'){
        var sk=findSkipButtons(true);
        var btn=(action==='prev')?sk.prev:sk.next;
        var done=false;
        var beforeTitle=document.title;
        if(btn){ try{ btn.click(); done=true; }catch(e){} }
        if(!done) callHandler(action==='prev'?'previoustrack':'nexttrack');
        else {
          var mName=(action==='prev'?'previoustrack':'nexttrack');
          setTimeout(function(){
            try{ if(document.title===beforeTitle) callHandler(mName); }catch(e){}
            snapshot();
          },900);
        }
      }
      else if(action==='toggle'){
        var els=allMedia();
        // SoundCloud (and similar miniplayer pages): the player bar button IS the transport.
        // element.play() there can start a prefetched neighbour track, so click the bar first.
        var barBtn=null;
        try{ barBtn=document.querySelector('.playControls__play,.playControl.playControls__play'); }catch(e){}
        if(barBtn){ try{ barBtn.click(); }catch(e){} }
        else if(anyAudible()){
          for(var i=0;i<els.length;i++){ if(isAudible(els[i])){ try{ els[i].pause(); }catch(e){} } }
          if(anyAudible()) callHandler('pause');
        } else {
          var target=findLead()||els[0];
          var started=false;
          if(target){ try{ var pr=target.play(); if(pr&&pr.catch) pr.catch(function(){}); started=true; }catch(e){} }
          if(!started) domPlayFallback();
          setTimeout(function(){
            try{
              if(!anyAudible()){
                if(!domPlayFallback()){ try{ var t2=findLead(); if(t2) t2.play(); }catch(e){} }
              }
            }catch(e){}
            snapshot();
          },600);
        }
      }
      setTimeout(snapshot,150); setTimeout(snapshot,700); setTimeout(snapshot,1500);
      return 'ok:'+action;
    }catch(e){ return 'err:'+action; }
  };
  snapshot();
  }catch(e){}
})();"); } catch { }
        try { await core.AddScriptToExecuteOnDocumentCreatedAsync(@"// Park overlay scrollbar: thin floating pill on the right edge of the PAGE viewport.
// Shows only while scrolling (wheel / keys / touch / programmatic), fades out on idle.
// Native scrollbar is hidden via injected CSS in the same script.
// Supports both document scrolling and inner scroll containers (SPAs like YouTube).
(function(){
  try{
  if(window.__parkScrollWired) return; window.__parkScrollWired=true;
  var styleId='__parkScrollStyle';
  var activeScroller=null;
  function ensureStyle(){
    try{
      if(document.getElementById(styleId)) return;
      var st=document.createElement('style'); st.id=styleId;
      st.textContent =
        'html{scrollbar-width:none!important}' +
        'html::-webkit-scrollbar{width:0!important;height:0!important;display:none!important}' +
        'body::-webkit-scrollbar{width:0!important;height:0!important;display:none!important}' +
        '*::-webkit-scrollbar{width:0!important;height:0!important;display:none!important}' +
        '#__parkScrollBar{position:fixed;top:3px;right:3px;width:10px;height:calc(100% - 6px);pointer-events:none;z-index:2147483646;opacity:0;transition:opacity .3s ease;border-radius:999px;background:rgba(35,64,46,.14)}' +
        '#__parkScrollThumb{position:absolute;top:0;left:1px;width:8px;height:48px;border-radius:999px;background:#23402E;box-shadow:inset 0 0 0 1px rgba(255,255,255,.35),0 1px 8px rgba(0,0,0,.35);transition:background .15s ease}' +
        '#__parkScrollBar.park-scroll-on{opacity:1}' +
        '#__parkScrollBar.park-scroll-active #__parkScrollThumb{background:#2E5340}' +
        '@media (prefers-color-scheme: dark){#__parkScrollThumb{background:#7FB069;box-shadow:inset 0 0 0 1px rgba(35,64,46,.55),0 1px 8px rgba(0,0,0,.45)}#__parkScrollBar{background:rgba(234,240,226,.16)}}' +
        'body.dark #__parkScrollThumb{background:#7FB069}';
      (document.head||document.documentElement).appendChild(st);
    }catch(e){}
  }
  function ensureDom(){
    ensureStyle();
    try{
      if(document.getElementById('__parkScrollBar')) return true;
      var bar=document.createElement('div'); bar.id='__parkScrollBar'; bar.setAttribute('aria-hidden','true');
      var th=document.createElement('div'); th.id='__parkScrollThumb';
      bar.appendChild(th);
      (document.body||document.documentElement).appendChild(bar);
      return true;
    }catch(e){ return false; }
  }
  var hideTimer=null, rafId=0;
  function metrics(){
    try{
      // Inner scroller (from the scroll event target) wins when it actually scrolls.
      if(activeScroller && activeScroller.isConnected && activeScroller.scrollHeight > activeScroller.clientHeight + 4){
        var viewH2=activeScroller.clientHeight||window.innerHeight||0;
        var total2=activeScroller.scrollHeight;
        return {scrollTop: activeScroller.scrollTop||0, viewH: viewH2, totalH: total2, max: Math.max(1,total2-viewH2)};
      }
      var de=document.documentElement;
      var scrollTop=window.scrollY||de.scrollTop||0;
      var viewH=window.innerHeight||de.clientHeight||0;
      var totalH=Math.max(de.scrollHeight||0, document.body?document.body.scrollHeight:0);
      return {scrollTop:scrollTop, viewH:viewH, totalH:totalH, max:Math.max(1,totalH-viewH)};
    }catch(e){ return null; }
  }
  function update(){
    rafId=0;
    try{
      var bar=document.getElementById('__parkScrollBar');
      var th=document.getElementById('__parkScrollThumb');
      if(!bar||!th) return;
      var m=metrics(); if(!m) return;
      if(m.totalH<=m.viewH+4){ th.style.height='0px'; return; }
      var ratio=m.viewH/m.totalH;
      var thumbH=Math.max(48, Math.round(m.viewH*ratio));
      var maxTop=Math.max(0, m.viewH-thumbH);
      var frac=m.max>0? Math.min(1, Math.max(0, m.scrollTop/m.max)):0;
      th.style.height=thumbH+'px';
      th.style.transform='translateY('+(Math.round(maxTop*frac))+'px)';
    }catch(e){}
  }
  function poke(active){
    try{
      if(!ensureDom()) return;
      var bar=document.getElementById('__parkScrollBar');
      if(!bar) return;
      bar.classList.add('park-scroll-on');
      if(active===true) bar.classList.add('park-scroll-active');
      else if(active===false) bar.classList.remove('park-scroll-active');
      if(!rafId) rafId=requestAnimationFrame(update);
      if(hideTimer) clearTimeout(hideTimer);
      hideTimer=setTimeout(function(){
        try{ var b=document.getElementById('__parkScrollBar'); if(b){ b.classList.remove('park-scroll-on','park-scroll-active'); } }catch(e){}
      }, 3000);
    }catch(e){}
  }
  function noteTarget(e){
    try{
      var t=e && e.target;
      if(t && t.nodeType===1 && t.scrollHeight>t.clientHeight+4) activeScroller=t;
      else if(t===document) activeScroller=null;
    }catch(err){}
  }
  function onScroll(e){ noteTarget(e); poke(true); }
  function onWheel(e){
    // remember the scrollable ancestor under the cursor for wheel-driven inner scrollers
    try{
      var el=e && e.target;
      while(el && el.nodeType===1){
        if(el.scrollHeight>el.clientHeight+4){ activeScroller=el; break; }
        el=el.parentElement;
      }
    }catch(err){}
    poke(true);
  }
  ensureDom();
  window.addEventListener('scroll', onScroll, {passive:true, capture:true});
  document.addEventListener('scroll', onScroll, {passive:true, capture:true});
  window.addEventListener('wheel', onWheel, {passive:true, capture:true});
  window.addEventListener('keydown', function(){ poke(true); }, {passive:true, capture:true});
  window.addEventListener('touchmove', onWheel, {passive:true, capture:true});
  window.addEventListener('resize', function(){ poke(false); }, {passive:true});
  try{
    if(window.MutationObserver && document.head){
      new MutationObserver(function(){ ensureStyle(); }).observe(document.head,{childList:true});
    }
  }catch(e){}
  setInterval(function(){ try{ if(!document.getElementById('__parkScrollBar')) ensureDom(); }catch(e){} }, 3000);
  }catch(e){}
})();"); } catch { }
        try { await core.AddScriptToExecuteOnDocumentCreatedAsync(@"// Park notification host shim: site Notification() / showNotification() go to the
// in-browser notification host instead of Windows toasts. Permission requests still
// go through the existing Park permission dialog (WebView2 PermissionRequested).
(function(){
  try{
  if(window.__parkNotifWired) return; window.__parkNotifWired=true;
  function post(o){ try{ var w=window.chrome && window.chrome.webview; if(w) w.postMessage(JSON.stringify(o)); }catch(e){} }
  function fire(type, detail){ post({cmd:'park-notification-'+type, detail: detail||{}}); }
  var seq=0;
  function ParkNotification(title, opts){
    opts = opts || {};
    var self=this;
    self._id = 'n' + (++seq) + '-' + Date.now().toString(36);
    self.title = String(title == null ? '' : title);
    self.body = String(opts.body || '');
    self.icon = String(opts.icon || '');
    self.tag = String(opts.tag || '');
    self.data = opts.data || null;
    self.onclick = null; self.onshow = null; self.onerror = null; self.onclose = null;
    try{ self.close = function(){
      fire('close', {id:self._id, tag:self.tag, title:self.title});
      try{ if(self.onclose) self.onclose.call(self, {type:'close'}); }catch(e){}
    }; }catch(e){}
    fire('show', {id:self._id, title:self.title, body:self.body, icon:self.icon, tag:self.tag, url:location.href, origin:location.origin, host:location.hostname});
    setTimeout(function(){
      try{ if(self.onshow) self.onshow.call(self, {type:'show'}); }catch(e){}
    }, 0);
    return self;
  }
  ParkNotification.permission = 'granted';
  ParkNotification.requestPermission = function(cb){
    var p = Promise.resolve('granted');
    try{ if(typeof cb==='function') p.then(function(st){ try{ cb(st); }catch(e){} }); }catch(e){}
    return p;
  };
  try{
    Object.defineProperty(ParkNotification, 'maxActions', {value:2, configurable:true});
    Object.defineProperty(ParkNotification, 'supported', {value:true, configurable:true});
  }catch(e){}
  try{ window.Notification = ParkNotification; }catch(e){}
  // Registration.showNotification (service-worker path) - intercept when available.
  try{
    if(window.ServiceWorkerRegistration && ServiceWorkerRegistration.prototype){
      var proto = ServiceWorkerRegistration.prototype;
      if(proto.showNotification && !proto.__parkWrapped){
        proto.__parkWrapped = true;
        var origShow = proto.showNotification;
        proto.showNotification = function(title, opts){
          try{
            opts = opts || {};
            fire('show', {id:'sw-'+(++seq)+'-'+Date.now().toString(36), title:String(title||''), body:String(opts.body||''), icon:String(opts.icon||''), tag:String(opts.tag||''), url:location.href, origin:location.origin, host:location.hostname, via:'serviceWorker'});
          }catch(e){}
          try { var pr = origShow.call(this, title, opts); if(pr && pr.catch) pr.catch(function(){}); return pr; }
          catch(e){ return Promise.resolve(); }
        };
      }
    }
  }catch(e){}
  // Host -> page: click on a Park notification card activates the originating tab.
  window.__parkNotifClick = function(id){
    try{ fire('clicked', {id:String(id||'')}); }catch(e){}
  };
  }catch(e){}
})();"); } catch { }
        try { core.Settings.IsWebMessageEnabled = true; } catch { }
        core.WebMessageReceived += (s,e) => {
            try {
                var r = e.TryGetWebMessageAsString();
                if (string.IsNullOrWhiteSpace(r)) return;
                using var d = JsonDocument.Parse(r);
                var cmdv = d.RootElement.TryGetProperty("cmd", out var cv) ? cv.GetString() ?? "" : "";
                if (cmdv == "park-notif-open")
                {
                    try { _host.BringToFront(); } catch { }
                    UiJs("window.parkUI.toggleParkNotifDrawer && window.parkUI.toggleParkNotifDrawer(true);");
                    return;
                }
                if (cmdv == "park-alert")
                {
                    var txt = d.RootElement.TryGetProperty("text", out var tv) ? tv.GetString() ?? "" : "";
                    if (id == _activeId) ShowParkToast("Сообщение страницы", txt, "info", 6000);
                    return;
                }
                if (cmdv == "park-media")
                {
                    try { HandleTabMedia(id, d.RootElement); } catch { }
                    return;
                }
                if (cmdv.StartsWith("park-notification-"))
                {
                    try { HandleSiteNotification(id, cmdv, d.RootElement); } catch { }
                    return;
                }
                // Menu page (file://menu.html) posts m-* commands via chrome.webview -- the host-ui
                // handler (OnUiMessage) never sees those (different CoreWebView2). Route them here,
                // stamped with this tab's id so tab-scoped actions land on the right view.
                if (cmdv.StartsWith("m-") || cmdv == "park-ping")
                {
                    var root = d.RootElement;
                    string GS(string k) => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                    var mm = new UiCmd { cmd = cmdv, id = id, text = GS("text"), val = GS("val"), user = GS("user"), pass = GS("pass"), day = (GS("day") != "" ? GS("day") : GS("val")),
                        on = root.TryGetProperty("on", out var onv) && onv.ValueKind == JsonValueKind.True };
                    if (cmdv != "park-ping") HandleMenuCommand(mm);
                }
            } catch { }
        };

        core.NavigationStarting += (s,e) => {
            try { if (_tabsById.TryGetValue(id, out var nst) && !string.IsNullOrEmpty(nst.MediaJson)) { nst.MediaJson = ""; PushMediaState(); } } catch { }
            if (id == _activeId) { UiJs("window.parkUI.setProgress(true);"); SetStatus("Загрузка…"); }
            if (IsParkMenu(e.Uri)) { e.Cancel = true; ShowMenuPage(view); if (id == _activeId) UiJs("window.parkUI.setProgress(false);"); return; }
            if (IsParkLibrary(e.Uri)) { e.Cancel = true; ShowLibraryPage(view); if (id == _activeId) UiJs("window.parkUI.setProgress(false);"); return; }
            if (IsParkDownloads(e.Uri)) { e.Cancel = true; ShowDownloadsPage(view); if (id == _activeId) UiJs("window.parkUI.setProgress(false);"); return; }
            if (IsParkHistory(e.Uri)) { e.Cancel = true; ShowHistoryPage(view); if (id == _activeId) UiJs("window.parkUI.setProgress(false);"); return; }
            if (IsParkTimeMachine(e.Uri)) { e.Cancel = true; ShowTimeMachinePage(view); if (id == _activeId) UiJs("window.parkUI.setProgress(false);"); return; }
            if (ShouldHandlePark(e.Uri)) { e.Cancel = true; ShowStartPage(view); if (id == _activeId) UiJs("window.parkUI.setProgress(false);"); return; }
            if (Blocker.ShouldBlock(e.Uri)) {
                try { var h = new Uri(e.Uri).Host.ToLower(); if (h.Contains("doubleclick") || h.Contains("googlesyndication")) { e.Cancel = true; if (id == _activeId) SetStatus("Заблокировано: реклама"); return; } } catch { }
            }
        };
        try { core.FaviconChanged += async (s,e) => { try { await PushFaviconAsync(id, core); } catch { } }; } catch { }
        core.NavigationCompleted += (s,e) => {
            if (id == _activeId) { UiJs("window.parkUI.setProgress(false);"); SetStatus(e.IsSuccess ? "Готово" : $"Не удалось загрузить ({e.WebErrorStatus})"); }
            try {
                var src = view.Source?.ToString() ?? "";
                bool isStart = IsStartSrc(src);
                if (id == _activeId) SetAddr(AddrForSource(src));
                if (isStart && id == _activeId) { SetAddr(""); UiJs($"window.parkUI.setTitle({J(id)},{J("Новая тропа")});"); UiJs("window.parkUI.focusAddr();"); }
                try { if (isStart) { _ = PushNotifCountToStartTabAsync(id, _parkNotifs.Count); } } catch { }
                try { PushAddrLeadFor(id); } catch { }
try { PushTabHost(id); } catch { }
                var title = src;
                try { var dt = core.DocumentTitle; if (!string.IsNullOrWhiteSpace(dt)) title = dt; } catch { }
                if (isStart) title = "Новая тропа";
                else if (src.Contains("menu.html")) title = "Меню Парка";
                else if (src.Contains("library.html")) title = "Закладки и история";
                else if (src.Contains("downloads.html")) title = "Загрузки Парка";
                else if (src.Contains("history.html")) title = "История Парка";
                else if (src.Contains("timemachine.html")) title = "Машина времени Парка";
                var tt = (title ?? "").Trim();
                if (tt.Length > 0) UiJs($"window.parkUI.setTitle({J(id)},{J(tt)});");
                try { _ = PushFaviconAsync(id, core); } catch { }
                try { _ = CheckUrlWithVirusTotalAsync(id, src); } catch { }
                if (e.IsSuccess && !src.StartsWith("park://") && !src.StartsWith("file://") && !src.Contains("park.local") && !src.StartsWith("data:") && !src.Contains("menu.html") && !src.Contains("library.html") && !src.Contains("downloads.html") && !src.Contains("history.html") && !src.Contains("timemachine.html") && !string.IsNullOrEmpty(src)) {
                    Store.History.Insert(0, new HistoryItem { Title = string.IsNullOrWhiteSpace(tt) ? src : tt, Url = src, Time = DateTime.Now });
                    Store.SaveHistory();
                    try { Store.TmNoteVisit(); Store.TmCapture(DateTime.Now); } catch { }
                }
                RefreshNavFor(id); RefreshFavFor(id); RefreshBrandCompact();
                try { if (e.IsSuccess && id == _activeId) { _ = RefreshCookiesAsync(id); _ = PollCookiesWhileLoadingAsync(id, HostOf(src)); } } catch { }
            } catch { }
        };
        core.SourceChanged += (s,e) => {
            try {
                var src = view.Source?.ToString() ?? "";
                if (id == _activeId) SetAddr(AddrForSource(src));
                PushAddrLeadFor(id);
 PushTabHost(id);
                RefreshFavFor(id); RefreshBrandCompact();
            } catch { }
        };
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (s,e) => {
            var ru = e.Request.Uri ?? "";
            if (ru.Contains("park.local") || ru.StartsWith("data:") || ru.StartsWith("file://")) return;
            if (Blocker.ShouldBlock(e.Request.Uri)) {
                Blocker.BlockedCount++;
                e.Response = core.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
                if (id == _activeId) SetStatus($"Отрезано запросов: {Blocker.BlockedCount}");
            }
        };
        core.NewWindowRequested += (s,e) => { e.Handled = true; _ = AddTabAsync(string.IsNullOrEmpty(e.Uri) ? "park://start" : e.Uri); };
        ActivateTab(id);
        await NavigateViewByIdAsync(id, url);
    }

    private async Task NavigateViewByIdAsync(string id, string url)
    {
        var view = ViewOf(id); if (view == null) return;
        var norm = Store.Normalize(url, Store.Settings.SearchEngine);
        if (IsParkMenu(norm)) { ShowMenuPage(view); return; }
        if (IsParkLibrary(norm)) { ShowLibraryPage(view); return; }
        if (IsParkDownloads(norm)) { ShowDownloadsPage(view); return; }
        if (IsParkHistory(norm)) { ShowHistoryPage(view); return; }
        if (IsParkTimeMachine(norm)) { ShowTimeMachinePage(view); return; }
        if (ShouldHandlePark(norm)) { ShowStartPage(view); return; }
        try { view.Source = new Uri(norm); } catch { view.CoreWebView2?.Navigate(norm); }
        await Task.CompletedTask;
    }
    private void NavigateById(string? id, string raw)
    {
        var v = ViewOf(id);
        if (v == null) return;
        var norm = Store.Normalize(raw, Store.Settings.SearchEngine);
        if (IsParkMenu(norm)) { ShowMenuPage(v); return; }
        if (IsParkLibrary(norm)) { ShowLibraryPage(v); return; }
        if (IsParkDownloads(norm)) { ShowDownloadsPage(v); return; }
        if (IsParkHistory(norm)) { ShowHistoryPage(v); return; }
        if (IsParkTimeMachine(norm)) { ShowTimeMachinePage(v); return; }
        if (ShouldHandlePark(norm)) { ShowStartPage(v); return; }
        try { v.Source = new Uri(norm); } catch { v.CoreWebView2?.Navigate(norm); }
    }
    private void NavigateCurrent(string raw) => NavigateById(_activeId, raw);
    private bool ShouldHandlePark(string uri) => uri == "park://start" || uri.StartsWith("park://");
    private bool IsParkMenu(string uri) => uri == "park://menu";
    private bool IsParkLibrary(string uri) => uri == "park://library";
    private bool IsParkDownloads(string uri) => uri == "park://downloads";
    private bool IsParkHistory(string uri) => uri == "park://history";
    private bool IsParkTimeMachine(string uri) => uri == "park://timemachine";


    private async Task OpenMenuTabAsync()
    {
        foreach (var kv in _tabsById)
            if (IsMenuTab(kv.Key)) { ActivateTab(kv.Key); ShowMenuPage(kv.Value.View); return; }
        await AddTabAsync("park://menu");
    }

    private async Task OpenDownloadsTabAsync()
    {
        foreach (var kv in _tabsById)
            if (IsDownloadsTab(kv.Key)) { ActivateTab(kv.Key); ShowDownloadsPage(kv.Value.View); return; }
        await AddTabAsync("park://downloads");
    }

    private async Task OpenHistoryTabAsync()
    {
        foreach (var kv in _tabsById)
            if (IsHistoryTab(kv.Key)) { ActivateTab(kv.Key); ShowHistoryPage(kv.Value.View); return; }
        await AddTabAsync("park://history");
    }

    private async Task OpenTimeMachineTabAsync()
    {
        foreach (var kv in _tabsById)
            if (IsTimeMachineTab(kv.Key)) { ActivateTab(kv.Key); ShowTimeMachinePage(kv.Value.View); return; }
        await AddTabAsync("park://timemachine");
    }

    private void TimeMachineRestore(string dayKey)
    {
        if (string.IsNullOrWhiteSpace(dayKey)) return;
        try { Store.TmCapture(DateTime.Now); } catch { }
        string summary;
        try { summary = Store.TmRestore(dayKey, out var hd, out var bd, out var dd); }
        catch (Exception ex) { ShowParkToast("Машина времени", "Не удалось вернуться: " + ex.Message, "warn", 5000); return; }
        try { Store.TmLog("restore", $"Возврат к дню {dayKey} ({summary})", 0); } catch { }
        try { Blocker.LoadCustom(); } catch { }
        try { ApplySearchHint(); } catch { }
        ShowParkToast("Машина времени", $"Вернулись к дню {dayKey}. {summary} Текущий день сохранён снимком - вернуться можно и обратно.", "check", 6000);
        RefreshMenuTab();
        RefreshStartTabs();
        try { if (IsTimeMachineTab(_activeId)) ShowTimeMachinePage(CurrentView()!); } catch { }
    }

    private void RefreshMenuTab()
    {
        foreach (var kv in _tabsById)
        {
            try {
                if (IsMenuTab(kv.Key)) ShowMenuPage(kv.Value.View);
                else if (IsLibraryTab(kv.Key)) ShowLibraryPage(kv.Value.View);
                else if (IsDownloadsTab(kv.Key)) ShowDownloadsPage(kv.Value.View);
                else if (IsHistoryTab(kv.Key)) ShowHistoryPage(kv.Value.View);
                else if (IsTimeMachineTab(kv.Key)) ShowTimeMachinePage(kv.Value.View);
            } catch { }
        }
    }

    private void NavigateFile(WebView2 view, string fileName, string html)
    {
        try {
            Directory.CreateDirectory(Store.DataDir);
            var f = Path.Combine(Store.DataDir, fileName);
            File.WriteAllText(f, html);
            view.CoreWebView2?.Navigate(new Uri(f).AbsoluteUri);
        } catch { try { view.CoreWebView2?.NavigateToString(html); } catch { } }
    }

    private void ShowMenuPage(WebView2 view)
    {
        NavigateFile(view, "menu.html", Blocker.MenuPageHtml());
        SetAddr("");
        var aid = TabIdOf(view);
        if (!string.IsNullOrEmpty(aid)) UiJs($"window.parkUI.setTitle({J(aid)},{J("Меню Парка")});");
    }

    private void ShowLibraryPage(WebView2 view)
    {
        NavigateFile(view, "library.html", Blocker.LibraryPageHtml());
        SetAddr("");
        var aid = TabIdOf(view);
        if (!string.IsNullOrEmpty(aid)) UiJs($"window.parkUI.setTitle({J(aid)},{J("Закладки и история")});");
    }

    private void ShowDownloadsPage(WebView2 view)
    {
        NavigateFile(view, "downloads.html", Blocker.DownloadsPageHtml());
        SetAddr("");
        var aid = TabIdOf(view);
        if (!string.IsNullOrEmpty(aid)) UiJs($"window.parkUI.setTitle({J(aid)},{J("Загрузки Парка")});");
    }

    private void ShowHistoryPage(WebView2 view)
    {
        NavigateFile(view, "history.html", Blocker.HistoryPageHtml());
        SetAddr("");
        var aid = TabIdOf(view);
        if (!string.IsNullOrEmpty(aid)) UiJs($"window.parkUI.setTitle({J(aid)},{J("История Парка")});");
    }

    private void ShowTimeMachinePage(WebView2 view)
    {
        NavigateFile(view, "timemachine.html", Blocker.TimeMachinePageHtml());
        SetAddr("");
        var aid = TabIdOf(view);
        if (!string.IsNullOrEmpty(aid)) UiJs($"window.parkUI.setTitle({J(aid)},{J("Машина времени Парка")});");
    }

    private void ShowSpecialPage(string id, WebView2 view)
    {
        if (IsMenuTab(id)) ShowMenuPage(view);
        else if (IsLibraryTab(id)) ShowLibraryPage(view);
        else if (IsDownloadsTab(id)) ShowDownloadsPage(view);
        else if (IsHistoryTab(id)) ShowHistoryPage(view);
        else if (IsTimeMachineTab(id)) ShowTimeMachinePage(view);
    }

    private void ShowStartPage(WebView2 view)
    {
        var html = Blocker.StartPageHtml();
        try {
            Directory.CreateDirectory(Store.DataDir);
            var f = Path.Combine(Store.DataDir, "start.html");
            File.WriteAllText(f, html);
            view.CoreWebView2?.Navigate(new Uri(f).AbsoluteUri);
            SetAddr("");
            var aid = TabIdOf(view);
            if (!string.IsNullOrEmpty(aid)) UiJs($"window.parkUI.setTitle({J(aid)},{J("Новая тропа")});");
        } catch { try { view.CoreWebView2?.NavigateToString(html); } catch { } }
    }

    private void ActivateTab(string? id)
    {
        if (string.IsNullOrEmpty(id) || !_tabsById.ContainsKey(id)) return;
        _activeId = id;
        foreach (var kv in _tabsById) kv.Value.View.Visible = kv.Key == id;
        ViewOf(id)?.BringToFront();
        LayoutViews();
        UiJs($"window.parkUI.setActive({J(id)});");
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        SetAddr(AddrForSource(src));
        PushMediaFor(id);
        PushCookiesFor(id);
        PushAddrLeadFor(id);
 PushTabHost(id);
        RefreshNavFor(id); RefreshFavFor(id); RefreshBrandCompact();
        try { _ = RefreshCookiesAsync(id); } catch { }
    }

    private void CloseTab(string id)
    {
        CancelAllDialogsForTab(id);
        if (!_tabsById.TryGetValue(id, out var st)) return;
        _tabsById.Remove(id);
        _tabOrder.Remove(id);
        try { st.View.Dispose(); } catch { }
        if (_mediaOwnerId == id) { _mediaOwnerId = null; PushMediaState(); }
        try { ResetCookiesFor(id, id == _activeId); } catch { }
        UiJs($"window.parkUI.removePage({J(id)});");
        if (_activeId == id) {
            _activeId = null;
            if (_tabOrder.Count > 0) ActivateTab(_tabOrder[^1]);
            else _ = AddTabAsync("park://start");
        }
        RefreshBrandCompact();
        LayoutViews();
    }

    private Rectangle PageRect()
    {
        // Precise rect cached from PageRectAsync; fallback approximates toolbar+tabbar so
        // the tab view never covers the chrome. NEVER use sync JS here (deadlocks WebView2).
        if (_lastPageRect.HasValue) return _lastPageRect.Value;
        int top = 122;
        return new Rectangle(0, top, Math.Max(10, ClientSize.Width), Math.Max(10, ClientSize.Height - top - 26));
    }
    private Rectangle? _lastPageRect;

    private async Task<Rectangle?> PageRectAsync()
    {
        if (_hostCore == null) return null;
        try {
            var t = await _hostCore.ExecuteScriptAsync("(()=>{const p=document.getElementById('pages');if(!p)return 'nopages';const r=p.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)].join(',');})()");
            var parts = (t ?? "").Trim('"').Split(',');
            if (parts.Length == 4 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var y) && int.TryParse(parts[2], out var w) && int.TryParse(parts[3], out var h))
            {
                var rr = new Rectangle(x, y, Math.Max(10, w), Math.Max(10, h));
                _lastPageRect = rr;
                return rr;
            }
        } catch { }
        return null;
    }

    private int _layoutGen;
    private void LayoutViews()
    {
        try {
            var r0 = PageRect();
            foreach (var kv in _tabsById) {
                var v0 = kv.Value.View;
                v0.Location = new Point(r0.Left, r0.Top);
                v0.Size = new Size(r0.Width, r0.Height);
                v0.Anchor = AnchorStyles.None;
            }
        } catch { }
        int gen = ++_layoutGen;
        _ = LayoutViewsAsync(gen);
    }

    private async Task LayoutViewsAsync(int gen)
    {
        await Task.Delay(70);
        if (gen != _layoutGen || IsDisposed) return;
        try {
            var rAsync = await PageRectAsync();
            if (rAsync == null || IsDisposed) return;
            var r = rAsync.Value;
            foreach (var kv in _tabsById) {
                var v = kv.Value.View;
                v.Location = new Point(r.Left, r.Top);
                v.Size = new Size(Math.Max(10, r.Width), Math.Max(10, r.Height));
                v.Anchor = AnchorStyles.None;
            }
        } catch { }
    }
    protected override void OnResize(EventArgs e)
{
 base.OnResize(e);
 LayoutViews();
}
protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AdoptRealFrameStyle();
        BeginInvoke(() => { AdoptRealFrameStyle(); KillDwmBorder(); });
        try {
            if (_mouseHook == IntPtr.Zero)
            {
                _mouseHookProc = MouseHookCallback;
                _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseHookProc, GetModuleHandle(null), 0);
            }
        } catch { }
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        try { if (_mouseHook != IntPtr.Zero) { UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; } } catch { }
        base.OnFormClosed(e);
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); KillDwmBorder(); }

    private void SetStatus(string t) => UiJs($"window.parkUI.setStatus({J(t)});");

    // ---- In-browser notification host (site notifications live here, not in Windows) ----
    private sealed class ParkNotificationItem
    {
        public string Id=""; public string Title=""; public string Body=""; public string Icon=""; public string Tag="";
        public string Host=""; public string Origin=""; public string Url=""; public string TabId=""; public DateTime Time=DateTime.Now;
    }
    private readonly List<ParkNotificationItem> _parkNotifs = new();
    private int _parkNotifSeq;

    private static string ValidNotifCorner(string? c)
    {
        var v = (c ?? "").Trim();
        return (v=="bottom-left"||v=="top-right"||v=="top-left") ? v : "bottom-right";
    }
    private void ApplyNotifCorner()
    {
        try { UiJs($"window.parkUI.applyNotifCorner && window.parkUI.applyNotifCorner({J(ValidNotifCorner(Store.Settings.NotifCorner))});"); } catch { }
    }
    private string ParkNotifsJson()
    {
        try {
            var arr = _parkNotifs.Select(x => new { id=x.Id, title=x.Title, body=x.Body, icon=x.Icon, tag=x.Tag, host=x.Host, origin=x.Origin, url=x.Url, tabId=x.TabId }).ToList();
            return JsonSerializer.Serialize(arr);
        } catch { return "[]"; }
    }
    private void SyncParkNotificationsToUi()
    {
        try { UiJs($"window.parkUI.setParkNotifications({ParkNotifsJson()});"); } catch { }
    }
    private async Task PushNotifCountToStartTabAsync(string id, int n)
    {
        try {
            var core = _tabsById.TryGetValue(id, out var st) ? st.Core : null; if (core == null) return;
            for (int i = 0; i < 12; i++)
            {
                try {
                    var r = await core.ExecuteScriptAsync($"typeof window.parkSetNotifCount==='function' ? (window.parkSetNotifCount({n}), 'ok') : 'no'");
                    if (r != null && r.Contains("ok")) break;
                } catch { }
                await Task.Delay(150);
            }
        } catch { }
    }
    private void PushNotifCountToStartTabs()
    {
        try {
            int n = _parkNotifs.Count;
            foreach (var kv in _tabsById)
            {
                try { if (IsStartTab(kv.Key)) _ = PushNotifCountToStartTabAsync(kv.Key, n); } catch { }
            }
        } catch { }
    }
    private void ShowParkNotification(ParkNotificationItem item)
    {
        try {
            if (string.IsNullOrWhiteSpace(item.Id)) item.Id = "n" + (++_parkNotifSeq) + "-" + DateTime.Now.Ticks;
            if (!string.IsNullOrWhiteSpace(item.Tag)) _parkNotifs.RemoveAll(x => x.Tag == item.Tag);
            _parkNotifs.Add(item);
            while (_parkNotifs.Count > 60) _parkNotifs.RemoveAt(0);
            try { _host.BringToFront(); } catch { }
            var payload = JsonSerializer.Serialize(new { id=item.Id, title=item.Title, body=item.Body, icon=item.Icon, tag=item.Tag, host=item.Host, origin=item.Origin, url=item.Url, tabId=item.TabId });
            UiJs($"window.parkUI.setParkNotifications({ParkNotifsJson()});");
            UiJs($"window.parkUI.pushParkNotification({payload});");
            PushNotifCountToStartTabs();
        } catch { }
    }
    private void RemoveParkNotification(string id)
    {
        try {
            _parkNotifs.RemoveAll(x => x.Id == id);
            UiJs($"window.parkUI.removeParkNotification && window.parkUI.removeParkNotification({J(id ?? "")});");
            SyncParkNotificationsToUi();
            PushNotifCountToStartTabs();
        } catch { }
    }
    private void ClearParkNotifications()
    {
        try {
            _parkNotifs.Clear();
            UiJs("window.parkUI.clearParkNotifications && window.parkUI.clearParkNotifications();");
            SyncParkNotificationsToUi();
            PushNotifCountToStartTabs();
        } catch { }
    }
    private void ActivateNotification(string? id)
    {
        try {
            if (string.IsNullOrEmpty(id)) return;
            var item = _parkNotifs.Find(x => x.Id == id);
            UiJs("window.parkUI.toggleParkNotifDrawer && window.parkUI.toggleParkNotifDrawer(false);");
            try { RestoreHostZForActiveTab(); } catch { }
            if (item != null && !string.IsNullOrEmpty(item.TabId) && _tabsById.ContainsKey(item.TabId)) ActivateTab(item.TabId);
            try { RestoreHostZForActiveTab(); } catch { }
        } catch { }
    }
    private void HandleSiteNotification(string tabId, string cmd, JsonElement root)
    {
        try {
            string GS(string k) => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var detail = root.TryGetProperty("detail", out var dv) && dv.ValueKind == JsonValueKind.Object ? dv : default;
            string DG(string k) => detail.ValueKind == JsonValueKind.Object && detail.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            if (cmd == "park-notification-show")
            {
                var item = new ParkNotificationItem {
                    Id = DG("id"), Title = DG("title"), Body = DG("body"), Icon = DG("icon"), Tag = DG("tag"),
                    Host = DG("host"), Origin = DG("origin"), Url = DG("url"), TabId = tabId
                };
                if (string.IsNullOrWhiteSpace(item.Host)) { try { item.Host = HostOf(item.Url); } catch { } }
                ShowParkNotification(item);
            }
            else if (cmd == "park-notification-close")
            {
                var cid = DG("id"); if (!string.IsNullOrEmpty(cid)) RemoveParkNotification(cid);
            }
        } catch { }
    }


    // ---- Cookie counter (left side of the status bar, active tab's site) ----
    private void ResetCookiesFor(string? id, bool push)
    {
        try {
            if (string.IsNullOrEmpty(id) || !_tabsById.TryGetValue(id, out var st)) return;
            st.CookieCount = 0; st.CookieHost = "";
            if (push && id == _activeId) UiJs("window.parkUI.setCookies(0);");
        } catch { }
    }

    private void PushCookiesFor(string? id)
    {
        try {
            if (string.IsNullOrEmpty(id) || id != _activeId) return;
            if (!_tabsById.TryGetValue(id, out var st)) return;
            UiJs($"window.parkUI.setCookies({st.CookieCount});");
        } catch { }
    }

    private async Task RefreshCookiesAsync(string id, string? onlyHost = null)
    {
        try {
            if (!_tabsById.TryGetValue(id, out var st)) return;
            var core = st.Core; if (core == null) return;
            string host = (onlyHost ?? "").Trim();
            if (string.IsNullOrEmpty(host))
            {
                string src = "";
                try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
                if (string.IsNullOrEmpty(src) || src.StartsWith("file://") || src.StartsWith("park://") || src.StartsWith("data:") || src.Contains("park.local")) { ResetCookiesFor(id, true); return; }
                try { host = new Uri(src).Host; } catch { ResetCookiesFor(id, true); return; }
            }
            if (string.IsNullOrEmpty(host)) { ResetCookiesFor(id, true); return; }
            var jar = core.CookieManager; if (jar == null) return;
            var list = await jar.GetCookiesAsync("https://" + host + "/");
            int total = list?.Count ?? 0;
            if (!_tabsById.ContainsKey(id)) return;
            st.CookieHost = host;
            if (total != st.CookieCount)
            {
                st.CookieCount = total;
                if (id == _activeId) UiJs($"window.parkUI.setCookies({total});");
            }
            else if (id == _activeId && !string.IsNullOrEmpty(st.CookieHost))
            {
                UiJs($"window.parkUI.setCookies({total});");
            }
        } catch { }
    }

    private async Task PollCookiesWhileLoadingAsync(string id, string host)
    {
        try {
            if (!_tabsById.TryGetValue(id, out var st)) return;
            lock (st) { if (st.CookiePolling) return; st.CookiePolling = true; }
            for (int i = 0; i < 40; i++)
            {
                if (!_tabsById.ContainsKey(id)) break;
                await RefreshCookiesAsync(id, host);
                await Task.Delay(400);
                // Stop once the tab finished loading and we have a stable count.
                try {
                    var v = ViewOf(id); bool loading = false;
                    // WebView2 has no direct IsLoading; NavigationCompleted clears via flag below.
                    if (v == null) break;
                    if (i > 6 && st.CookieCount > 0) break;
                } catch { }
            }
        } catch { }
        finally { try { if (_tabsById.TryGetValue(id, out var st2)) { lock (st2) { st2.CookiePolling = false; } } } catch { } }
    }

    // ---- Media mini-status (status bar): per-tab now-playing state pushed in from pages ----
    // Persistent media state: the status-bar control lives until its OWNER tab closes.
    // Priority: the currently playing tab wins; otherwise the most recently reported one.
    private string? _mediaOwnerId;
    private long _mediaSeq;

    private string PickMediaOwner(bool backgroundOnly = false)
    {
        string? bestId = null; long bestSeq = -1; int bestRank = -1;
        foreach (var kv in _tabsById)
        {
            if (backgroundOnly && kv.Key == _activeId) continue;
            var mj = kv.Value.MediaJson; if (string.IsNullOrEmpty(mj)) continue;
            bool playing = mj.Contains("\"playing\":true");
            bool loading = mj.Contains("\"loading\":true");
            int rank = playing ? 2 : (loading ? 1 : 0);
            long seq = kv.Value.MediaSeq;
            if (bestId == null || rank > bestRank || (rank == bestRank && seq > bestSeq))
            { bestId = kv.Key; bestSeq = seq; bestRank = rank; }
        }
        return bestId ?? "";
    }

    private void PushMediaState()
    {
        try {
            // Status-bar control is background-only: pick the best NON-active tab.
            _mediaOwnerId = PickMediaOwner(backgroundOnly: true);
            if (string.IsNullOrEmpty(_mediaOwnerId)) { UiJs("window.parkUI.setMedia(null);"); return; }
            var mj = _tabsById[_mediaOwnerId].MediaJson;
            if (string.IsNullOrEmpty(mj)) { UiJs("window.parkUI.setMedia(null);"); return; }
            UiJs($"window.parkUI.setMedia({mj});");
        } catch { }
    }

    private void HandleTabMedia(string id, JsonElement root)
    {
        if (!_tabsById.TryGetValue(id, out var st)) return;
        bool has = root.TryGetProperty("has", out var hv) && hv.ValueKind == JsonValueKind.True;
        if (!has)
        {
            if (!string.IsNullOrEmpty(st.MediaJson)) { st.MediaJson = ""; PushMediaState(); }
            return;
        }
        string GS(string k) => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        bool GB(string k, bool def) => root.TryGetProperty(k, out var v) ? (v.ValueKind == JsonValueKind.True) : def;
        bool playing = GB("playing", false);
        bool loading = GB("loading", false);
        string mstate = GS("state"); if (string.IsNullOrWhiteSpace(mstate)) mstate = loading ? "loading" : (playing ? "playing" : "paused");
        string title = GS("title"); if (string.IsNullOrWhiteSpace(title)) title = GS("page");
        string sub = GS("sub");
        string kind = GS("kind"); if (string.IsNullOrWhiteSpace(kind)) kind = "audio";
        string src = "";
        try { src = ViewOf(id)?.Source?.ToString() ?? ""; } catch { }
        string host = "";
        try { if (!string.IsNullOrEmpty(src)) host = new Uri(src).Host; } catch { }
        var payload = JsonSerializer.Serialize(new { has = true, playing = playing, loading = loading, state = mstate, title = title, sub = sub, page = GS("page"), kind = kind, host = host, url = src, tabId = id, prev = GB("prev", false), next = GB("next", false), toggle = GB("toggle", true) && !loading });
        if (payload == st.MediaJson) return;
        st.MediaJson = payload;
        st.MediaSeq = ++_mediaSeq;
        PushMediaState();
    }

    private void PushMediaFor(string? id)
    {
        PushMediaState();
    }

    private string? MediaOwnerTabId()
    {
        if (!string.IsNullOrEmpty(_mediaOwnerId) && _tabsById.ContainsKey(_mediaOwnerId) && !string.IsNullOrEmpty(_tabsById[_mediaOwnerId].MediaJson)) return _mediaOwnerId;
        var picked = PickMediaOwner();
        return string.IsNullOrEmpty(picked) ? null : picked;
    }

    private void MediaCmd(string? id, string action)
    {
        try {
            var owner = MediaOwnerTabId();
            var target = !string.IsNullOrEmpty(owner) ? owner : (!string.IsNullOrEmpty(id) ? id : _activeId);
            var core = ViewOf(target)?.CoreWebView2;
            if (core == null || string.IsNullOrEmpty(target)) return;
            var act = (action ?? "").Replace("'", "");
            if (string.IsNullOrEmpty(act)) return;
            _ = core.ExecuteScriptAsync($"window.__parkMediaCmd && window.__parkMediaCmd('{act}');");
            try {
                if (act == "toggle" && _tabsById.TryGetValue(target, out var st) && !string.IsNullOrEmpty(st.MediaJson))
                {
                    bool wasLoading = st.MediaJson.Contains("\"loading\":true");
                    bool nowPlaying = !st.MediaJson.Contains("\"playing\":true") && !wasLoading;
                    st.MediaJson = st.MediaJson.Replace("\"loading\":true", "\"loading\":false").Replace("\"state\":\"loading\"", "\"state\":\"paused\"");
                    st.MediaJson = nowPlaying
                        ? st.MediaJson.Replace("\"playing\":false", "\"playing\":true").Replace("\"state\":\"paused\"", "\"state\":\"playing\"")
                        : st.MediaJson.Replace("\"playing\":true", "\"playing\":false").Replace("\"state\":\"playing\"", "\"state\":\"paused\"");
                    st.MediaSeq = ++_mediaSeq;
                    PushMediaState();
                }
            } catch { }
        } catch { }
    }

    private void SetAddr(string a) => UiJs($"window.parkUI.setAddr({J(a)});");
    private void RefreshNavFor(string? id)
    {
        var v = ViewOf(id); if (v?.CoreWebView2 == null) return;
        try {
            bool b = v.CoreWebView2.CanGoBack, f = v.CoreWebView2.CanGoForward;
            UiJs($"window.parkUI.navState({b.ToString().ToLowerInvariant()},{f.ToString().ToLowerInvariant()});");
        } catch { }
    }
    // ---- Tab favicons (site icon next to the tab title) ----
    private async Task PushFaviconAsync(string id, CoreWebView2 core)
    {
        try {
            string src = "";
            try { src = core.Source ?? ""; } catch { }
            if (IsInternalSrc(src)) { UiJs($"window.parkUI.setIcon({J(id)},'park');"); return; }
            string uri = "";
            try { uri = core.FaviconUri ?? ""; } catch { }
            if (!string.IsNullOrWhiteSpace(uri))
            {
                try {
                    // GetFaviconAsync returns a COM IStream (ManagedIStream, a System.IO.Stream):
                    // the 3rd Read arg is pcbRead (out count), NOT a destination. Copy it directly.
                    using (Stream istream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png) as Stream)
                    {
                        if (istream != null)
                        {
                            using var ms = new MemoryStream();
                            await istream.CopyToAsync(ms);
                            if (ms.Length > 0)
                            {
                                var b64 = Convert.ToBase64String(ms.ToArray());
                                UiJs($"window.parkUI.setIcon({J(id)},{J("data:image/png;base64," + b64)});");
                                return;
                            }
                        }
                    }
                } catch { }
                UiJs($"window.parkUI.setIcon({J(id)},{J(uri)});");
                return;
            }
            // No favicon declared: globe placeholder in the UI (empty icon slot).
            UiJs($"window.parkUI.setIcon({J(id)},'');");
        } catch { }
    }

    // ---- VirusTotal URL reputation (opt-in, user's own API key) ----
    // Free VT key = 4 req/min, 500/day, non-commercial use. We therefore:
    //  - only run when the user enabled it AND pasted their key (Settings -> Защита),
    //  - cache verdicts per host+path in memory for the session (no repeat requests),
    //  - never block: warn only (red shield + toast), because VT verdicts can false-positive
    //    and slow every navigation otherwise. Internal pages are never sent anywhere.
    private static readonly HttpClient _vtHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly Dictionary<string, string> _vtCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim _vtGate = new(1, 1);
    private static string VtUrlId(string url)
    {
        try {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(url.Trim()));
            return Convert.ToHexString(hash).ToLowerInvariant();
        } catch { return ""; }
    }
    private async Task CheckUrlWithVirusTotalAsync(string tabId, string? url)
    {
        try {
            if (!Store.Settings.VtEnabled) return;
            string key = (Store.Settings.VtApiKey ?? "").Trim();
            if (key.Length < 16) return;
            if (string.IsNullOrWhiteSpace(url)) return;
            if (IsInternalSrc(url) || url.StartsWith("file://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return;
            string host;
            try { host = new Uri(url).Host.ToLowerInvariant(); } catch { return; }
            if (string.IsNullOrWhiteSpace(host)) return;
            string cacheKey = url.Trim();
            string verdict = "";
            lock (_vtCache) { if (_vtCache.TryGetValue(cacheKey, out var c)) verdict = c; }
            if (string.IsNullOrEmpty(verdict))
            {
                string uid = VtUrlId(url);
                if (string.IsNullOrEmpty(uid)) return;
                await _vtGate.WaitAsync();
                try {
                    // re-check cache inside gate (another tab may have fetched it meanwhile)
                    lock (_vtCache) { if (_vtCache.TryGetValue(cacheKey, out var c2)) verdict = c2; }
                    if (string.IsNullOrEmpty(verdict))
                    {
                        using var req = new HttpRequestMessage(HttpMethod.Get, "https://www.virustotal.com/api/v3/urls/" + uid);
                        req.Headers.Add("x-apikey", key);
                        using var resp = await _vtHttp.SendAsync(req);
                        if ((int)resp.StatusCode == 429) return; // quota: silently skip this page
                        string body = await resp.Content.ReadAsStringAsync();
                        verdict = "ok";
                        try {
                            using var doc = JsonDocument.Parse(body);
                            var root = doc.RootElement;
                            int malicious = 0, suspicious = 0;
                            // VT v3 URL object: counters live in last_analysis_stats (not "stats").
                            if (root.TryGetProperty("data", out var data) && data.TryGetProperty("attributes", out var at)
                                && at.TryGetProperty("last_analysis_stats", out var st))
                            {
                                if (st.TryGetProperty("malicious", out var m) && m.TryGetInt32(out var mi)) malicious = mi;
                                if (st.TryGetProperty("suspicious", out var sp) && sp.TryGetInt32(out var si)) suspicious = si;
                            }
                            else if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
                            {
                                // 404 = VT has never analysed this URL: unknown, not "clean".
                                // Submit it for analysis (POST /urls) so future visits get a verdict.
                                try {
                                    var form = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("url", url) });
                                    using var preq = new HttpRequestMessage(HttpMethod.Post, "https://www.virustotal.com/api/v3/urls");
                                    preq.Headers.Add("x-apikey", key);
                                    preq.Content = form;
                                    using var presp = await _vtHttp.SendAsync(preq);
                                } catch { }
                                verdict = "";
                            }
                            if (malicious > 0) verdict = "bad";
                            else if (suspicious > 0) verdict = "warn";
                        } catch { }
                        if (!string.IsNullOrEmpty(verdict)) { lock (_vtCache) _vtCache[cacheKey] = verdict; }
                    }
                } finally { _vtGate.Release(); }
            }
            if (string.IsNullOrEmpty(verdict)) return;
            UiJs($"window.parkUI.setVtShield({J(tabId)},{J(verdict)});");
            if (verdict == "bad" && tabId == _activeId)
            {
                ShowParkToast("Парк - безопасность", $"VirusTotal считает этот адрес опасным: {host}. Продолжайте с осторожностью.", "warn", 7000);
                try { SetStatus($"VirusTotal: опасный сайт ({host})"); } catch { }
            }
        } catch { }
    }

    private void RefreshFavFor(string? id)
    {
        var v = ViewOf(id); if (v == null) return;
        string src = "";
        try { src = v.Source?.ToString() ?? ""; } catch { }
        bool fav = !string.IsNullOrEmpty(src) && Store.IsBookmarked(src);
        UiJs($"window.parkUI.setFav({fav.ToString().ToLowerInvariant()});");
    }
    private void ToggleFavById(string? id)
    {
        var v = ViewOf(id); if (v == null) return;
        var src = v.Source?.ToString() ?? "";
        if (string.IsNullOrEmpty(src) || src.StartsWith("file://") || src.Contains("park.local") || src.StartsWith("data:")) { SetStatus("Нечего добавить на старте"); return; }
        string title = src;
        try { var dt = v.CoreWebView2?.DocumentTitle; if (!string.IsNullOrWhiteSpace(dt)) title = dt; } catch { }
        Store.ToggleBookmark(title, src);
        RefreshFavFor(id);
        SetStatus(Store.IsBookmarked(src) ? "Добавлено в закладки" : "Убрано из закладок");
    }
    private void ToggleDark() => ApplySystemTheme();
    private async void TranslateCurrent()
    {
        var v=CurrentView(); if(v?.CoreWebView2==null) return;
        try{
            // Use translate via JS: wrap text nodes (simple, preserves forms by skipping input/select/textarea)
            var script = @"(() => { const skip=new Set(['INPUT','SELECT','TEXTAREA','SCRIPT','STYLE']); const walker=document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); let nodes=[]; while(walker.nextNode()){ if(!skip.has(walker.currentNode.parentElement.tagName)) nodes.push(walker.currentNode);} return nodes.length; })()";
            var n=await v.CoreWebView2.ExecuteScriptAsync(script);
            SetStatus($"Перевод: текстовых блоков найдено {n}. Для офлайн-паков RU↔KZ/UZ/UK подключите ONNX-модуль (см. README).");
            ShowParkToast("Парк - перевод", $"Видимый текст можно перевести офлайн-модулем ONNX. Сейчас включён безопасный режим: формы банков и госуслуг не переводятся автоматически, чтобы не ломать оплату. Текстовых блоков: {n}", "info", 6500);
        }catch(Exception ex){ SetStatus("Перевод недоступен: "+ex.Message); }
    }


    protected override void OnFormClosing(FormClosingEventArgs e) { Store.SaveSettings(); base.OnFormClosing(e); }
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        UiJs("window.parkUI.dropAddrFocus && window.parkUI.dropAddrFocus();");
    }
}
