
using System.Text.Json;
namespace ParkBrowserWin;
public sealed class Bookmark { public string Title{get;set;}=""; public string Url{get;set;}=""; }
public sealed class HistoryItem { public string Title{get;set;}=""; public string Url{get;set;}=""; public DateTime Time{get;set;} }
public sealed class DownloadItem { public string Name{get;set;}=""; public string Url{get;set;}=""; public string Path{get;set;}=""; public string Status{get;set;}=""; public long Bytes{get;set;} public DateTime Time{get;set;} }
// Time-machine snapshot: the browser state as of the END of one calendar day.
// History is a PREFIX slice (items with Time <= that day's end), so restoring an
// earlier day drops later entries and restoring a later day brings them back --
// including entries the user deleted in between, because they still live here.
public sealed class TmDay {
    public string Day{get;set;}=""; public DateTime End{get;set;}
    public List<HistoryItem> History{get;set;}=new();
    public List<Bookmark> Bookmarks{get;set;}=new();
    public List<DownloadItem> Downloads{get;set;}=new();
    public ParkSettings Settings{get;set;}=new();
    public string Filters{get;set;}="";
    public int Visits{get;set;} public int Blocked{get;set;} public bool Deleted{get;set;}
    public string Note{get;set;}=""; public DateTime Updated{get;set;}
}
public sealed class TmJournalEntry { public DateTime Time{get;set;} public string Kind{get;set;}=""; public string Label{get;set;}=""; public int Count{get;set;} }
public sealed class ParkSettings {
    public string SearchEngine{get;set;}="https://yandex.ru/search/?text={q}";
    public string Country{get;set;}="RU";
    public bool BlockAds{get;set;}=true;
    public bool BlockTrackers{get;set;}=true;
    public bool Dark{get;set;}=false;
    public string Home{get;set;}="park://start";
    public int FontScale{get;set;}=100;
 public bool VtEnabled{get;set;}=false;
 public string VtApiKey{get;set;}="";
 // In-browser notification host: where site notifications appear inside the Park window.
 // Values: bottom-right (default), bottom-left, top-right, top-left.
 public string NotifCorner{get;set;}="bottom-right";
 // DNS resolver for browser requests (WebView2/Chromium).
 // DnsSec: false - system DNS, true - DNS-over-HTTPS only for resolution.
 // DnsProvider: cloudflare | yandex | google | quad9 | custom
 // DnsCustom: own DoH URI template (rfc8484), e.g. https://dns.example.net/dns-query{?dns}
 public bool DnsSec{get;set;}=false;
 public string DnsProvider{get;set;}="cloudflare";
 public string DnsCustom{get;set;}="";
 // In-browser DPI bypass (local CONNECT proxy + TLS ClientHello desync).
 // DpiBypassHosts: hosts excluded from packet analysis, one per line.
 // DpiStrategyByHost: host=strategy pairs remembered after a successful probe.
 public bool DpiEnabled{get;set;}=false;
 public string DpiBypassHosts{get;set;}="";
 public string DpiStrategyByHost{get;set;}="";
}
public static class Store
{
    // ONE canonical data dir: the REAL user profile (C:\Users\<user>\AppData\Local\ParkBrowser).
    // NOTE: do NOT use Environment.GetFolderPath(LocalApplicationData) alone -- when the process is
    // launched with a redirected HOME/USERPROFILE (e.g. Unsloth Studio / some shells set
    // LOCALAPPDATA to the project folder) it resolves inside the workspace, while Explorer/double-click
    // launches resolve to the real profile. Two dirs -> history "comes back" after reopening.
    // Hard-pin to the registry profile so every launch reads/writes the same place.
    static string Dir
    {
        get
        {
            try {
                var up = (string?)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders", "Local AppData", null);
                if (!string.IsNullOrWhiteSpace(up)) return Path.Combine(up, "ParkBrowser");
            } catch { }
            try {
                var up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrWhiteSpace(up)) return Path.Combine(up, "AppData", "Local", "ParkBrowser");
            } catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ParkBrowser");
        }
    }
    static string SettingsFile => Path.Combine(Dir,"settings.json");
    static string BookmarksFile => Path.Combine(Dir,"bookmarks.json");
    static string HistoryFile => Path.Combine(Dir,"history.json");
    static string CustomFilters => Path.Combine(Dir,"filters.txt");
    static string DownloadsFile => Path.Combine(Dir,"downloads.json");
    static string TmFile => Path.Combine(Dir,"timemachine.json");
    static string TmJournalFile => Path.Combine(Dir,"timemachine-journal.json");
    public static ParkSettings Settings = new();
    public static List<Bookmark> Bookmarks = new();
    public static List<HistoryItem> History = new();
    public static List<DownloadItem> Downloads = new();
    public static List<TmDay> TmDays = new();
    public static List<TmJournalEntry> TmJournal = new();
    static Store(){ Directory.CreateDirectory(Dir); Load(); }
    public static void Load(){
        try{ if(File.Exists(SettingsFile)) Settings=JsonSerializer.Deserialize<ParkSettings>(File.ReadAllText(SettingsFile))??new(); }catch{}
        try{ if(File.Exists(BookmarksFile)) Bookmarks=JsonSerializer.Deserialize<List<Bookmark>>(File.ReadAllText(BookmarksFile))??new(); }catch{}
        try{ if(File.Exists(HistoryFile)) History=JsonSerializer.Deserialize<List<HistoryItem>>(File.ReadAllText(HistoryFile))??new(); }catch{}
        try{ if(File.Exists(DownloadsFile)) Downloads=JsonSerializer.Deserialize<List<DownloadItem>>(File.ReadAllText(DownloadsFile))??new(); }catch{}
        try{ if(File.Exists(TmFile)) TmDays=JsonSerializer.Deserialize<List<TmDay>>(File.ReadAllText(TmFile))??new(); }catch{}
        try{ if(File.Exists(TmJournalFile)) TmJournal=JsonSerializer.Deserialize<List<TmJournalEntry>>(File.ReadAllText(TmJournalFile))??new(); }catch{}
        History.RemoveAll(h=>string.IsNullOrWhiteSpace(h.Url)||h.Url.StartsWith("file://",StringComparison.OrdinalIgnoreCase)||h.Url.StartsWith("park://",StringComparison.OrdinalIgnoreCase)||h.Url.StartsWith("data:",StringComparison.OrdinalIgnoreCase)||h.Url.Contains("park.local"));
        ParkTheme.Dark = Settings.Dark;
    }
    public static void SaveSettings(){ try{ File.WriteAllText(SettingsFile, JsonSerializer.Serialize(Settings,new JsonSerializerOptions{WriteIndented=true})); }catch{} }
    public static void SaveBookmarks(){ try{ File.WriteAllText(BookmarksFile, JsonSerializer.Serialize(Bookmarks,new JsonSerializerOptions{WriteIndented=true})); }catch{} }
    public static void SaveHistory(){
        try{
            Directory.CreateDirectory(Dir);
            var tmp = HistoryFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(History.Take(500),new JsonSerializerOptions{WriteIndented=true}));
            if(File.Exists(HistoryFile)) File.Copy(tmp, HistoryFile, true);
            else File.Move(tmp, HistoryFile);
            try{ File.Delete(tmp); }catch{}
        }catch{}
    }
    public static void SaveDownloads(){
        try{
            Directory.CreateDirectory(Dir);
            var tmp = DownloadsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Downloads.Take(200),new JsonSerializerOptions{WriteIndented=true}));
            if(File.Exists(DownloadsFile)) File.Copy(tmp, DownloadsFile, true); else File.Move(tmp, DownloadsFile);
            try{ File.Delete(tmp); }catch{}
        }catch{}
    }
    static readonly JsonSerializerOptions _opts = new(){WriteIndented=true};
    static void WriteAtomic(string file, string json){
        // Last-resort direct write if the tmp+copy dance fails for any reason -- a snapshot
        // that silently never lands is worse than a plain write. History persistence uses
        // the same fallback spirit (its tmp copy is already direct).
        try{ Directory.CreateDirectory(Dir); var tmp=file+".tmp"; File.WriteAllText(tmp,json); if(File.Exists(file)) File.Copy(tmp,file,true); else File.Move(tmp,file); try{File.Delete(tmp);}catch{} }
        catch{ try{ Directory.CreateDirectory(Dir); File.WriteAllText(file, json); }catch{} }
    }
    public static void SaveTmDays(){ WriteAtomic(TmFile, JsonSerializer.Serialize(TmDays,_opts)); }
    public static void SaveTmJournal(){ WriteAtomic(TmJournalFile, JsonSerializer.Serialize(TmJournal.Take(500).ToList(),_opts)); }

    // ---- Time machine ----
    public static string TodayKey(DateTime t) => t.ToString("yyyy-MM-dd");
    public static void TmEnsureDay(DateTime when)
    {
        string key = TodayKey(when);
        var day = TmDays.FirstOrDefault(d=>d.Day==key);
        if(day==null){ day=new TmDay{Day=key}; TmDays.Add(day); }
        TmDays.Sort((a,b)=>string.Compare(b.Day,a.Day,StringComparison.Ordinal));
    }
    public static TmDay? TmGetDay(string key) => TmDays.FirstOrDefault(d=>d.Day==key);
    // Capture CURRENT in-memory state into `when`'s snapshot. History is stored as the
    // full list as-of that moment (prefix by construction); bookmarks/downloads/settings/filters verbatim.
    public static void TmCapture(DateTime when, string? note=null)
    {
        // Each field is captured behind its own guard: a failure in one must not lose the rest,
        // and SaveTmDays runs unconditionally at the end (with its direct-write fallback).
        TmEnsureDay(when);
        var day = TmGetDay(TodayKey(when))!;
        day.End = when.Date.AddDays(1).AddTicks(-1);
        try{ day.History = History.Take(500).ToList(); }catch{}
        try{ day.Bookmarks = Bookmarks.Select(b=>new Bookmark{Title=b.Title,Url=b.Url}).ToList(); }catch{}
        try{ day.Downloads = Downloads.Select(d=>new DownloadItem{Name=d.Name,Url=d.Url,Path=d.Path,Status=d.Status,Bytes=d.Bytes,Time=d.Time}).ToList(); }catch{}
        try{ day.Settings = JsonSerializer.Deserialize<ParkSettings>(JsonSerializer.Serialize(Settings)) ?? new ParkSettings(); }catch{ try{ day.Settings = new ParkSettings(); }catch{} }
        try{ day.Filters = ReadCustomFilters(); }catch{ day.Filters=""; }
        if(!string.IsNullOrWhiteSpace(note)) day.Note = note;
        day.Updated = DateTime.Now;
        try{ SaveTmDays(); }catch{}
    }
    public static void TmLog(string kind, string label, int count=0)
    {
        TmJournal.Insert(0, new TmJournalEntry{Time=DateTime.Now, Kind=kind, Label=label, Count=count});
        TmEnsureDay(DateTime.Now);
        var day = TmGetDay(TodayKey(DateTime.Now));
        if(day!=null){ day.Deleted = true; day.Updated = DateTime.Now; }
        SaveTmJournal(); SaveTmDays();
    }
    // Visits today (history entries stamped today + blocked counter is cumulative, kept simple).
    public static int TmVisitsOn(string dayKey)
    {
        var day = TmGetDay(dayKey); if(day!=null) return day.Visits;
        return History.Count(h=>TodayKey(h.Time)==dayKey);
    }
    public static void TmNoteVisit()
    {
        var today = DateTime.Now; TmEnsureDay(today);
        var day = TmGetDay(TodayKey(today)); if(day!=null) day.Visits++;
    }
    // Restore the browser state as of the END of `dayKey` from its captures.
    // Returns a human summary of what changed. History comes back as a time PREFIX:
    // items after that day are dropped, items deleted later are brought back.
    public static string TmRestore(string dayKey, out int histDelta, out int bmDelta, out int dlDelta)
    {
        histDelta=bmDelta=dlDelta=0;
        var day = TmGetDay(dayKey); if(day==null) return "Нет снимка за этот день.";
        int oldH=History.Count, oldB=Bookmarks.Count, oldD=Downloads.Count;
        var restored = day.History.Where(h=>h.Time<=day.End).Take(500).ToList();
        History.Clear(); History.AddRange(restored);
        Bookmarks.Clear(); Bookmarks.AddRange(day.Bookmarks.Select(b=>new Bookmark{Title=b.Title,Url=b.Url}));
        Downloads.Clear(); Downloads.AddRange(day.Downloads.Select(d=>new DownloadItem{Name=d.Name,Url=d.Url,Path=d.Path,Status=d.Status,Bytes=d.Bytes,Time=d.Time}));
        if(day.Settings!=null) Settings = JsonSerializer.Deserialize<ParkSettings>(JsonSerializer.Serialize(day.Settings)) ?? Settings;
        try{ SaveCustomFilters(day.Filters ?? ""); }catch{}
        SaveHistory(); SaveBookmarks(); SaveDownloads(); SaveSettings();
        histDelta=History.Count-oldH; bmDelta=Bookmarks.Count-oldB; dlDelta=Downloads.Count-oldD;
        return $"История: {oldH} → {History.Count}; закладки: {oldB} → {Bookmarks.Count}; загрузки: {oldD} → {Downloads.Count}.";
    }
    public static bool IsBookmarked(string url)=>Bookmarks.Any(b=>b.Url.Equals(url,StringComparison.OrdinalIgnoreCase));
    public static void ToggleBookmark(string title,string url){
        var ex=Bookmarks.FirstOrDefault(b=>b.Url.Equals(url,StringComparison.OrdinalIgnoreCase));
        if(ex!=null) Bookmarks.Remove(ex); else Bookmarks.Insert(0,new Bookmark{Title=string.IsNullOrWhiteSpace(title)?url:title,Url=url});
        SaveBookmarks();
    }
    public static string Normalize(string input, string searchTemplate){
        input=input.Trim(); if(string.IsNullOrEmpty(input)) return "park://start";
        if(input == "park://menu") return "park://menu";
        if(input == "park://library") return "park://library";
        if(input == "park://downloads") return "park://downloads";
        if(input == "park://history") return "park://history";
        if(input == "park://timemachine") return "park://timemachine";
        if(input.StartsWith("park://")) return "park://start";
        if(input.Contains("://")) return input;
        if(input.StartsWith("www.")) return "https://"+input;
        if(!input.Contains(' ') && input.Contains('.') && !input.Contains(',')) return "https://"+input;
        return searchTemplate.Replace("{q}", Uri.EscapeDataString(input));
    }
    public static string Display(string url){
        try{ var u=new Uri(url); return u.Host+u.AbsolutePath; }catch{ return url; }
    }
    public static string ReadCustomFilters(){ try{ return File.Exists(CustomFilters)?File.ReadAllText(CustomFilters):""; }catch{return "";} }
    public static void SaveCustomFilters(string s){ try{ File.WriteAllText(CustomFilters,s); }catch{} }
    public static string DataDir=>Dir;
}
