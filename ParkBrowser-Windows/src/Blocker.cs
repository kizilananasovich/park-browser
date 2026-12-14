
using System.Text.Json;
namespace ParkBrowserWin;
// Network-level content blocker (WebView2 AddWebResourceRequestedFilter equivalent via CoreWebView2).
// allowlist never blocks payments / gov portals.
public static class Blocker
{
    static readonly string[] AdHosts = {"doubleclick.net","googlesyndication.com","ads.","advertising.","adservice","adnxs.","criteo.","rutarget","trafficjunky","exoclick","popcash","propellerads","mgid.","outbrain","taboola","yandex.ru/ads","mc.yandex.","metrika.yandex","analytics.google","googletagmanager","facebook.net/tr","connect.facebook","tiktok.com/track","smartadserver","admixer","getintent","rtb.","banner.","promo."};
    static readonly string[] TrackPaths = {"collect?","/track","/pixel","beacon","telemetry","metrics.","/stats.js","hotjar","fullstory","segment.io"};
    static readonly string[] NeverBlockHosts = {"gosuslugi.ru","egov.kz","my.gov.uz","gov.by","diia.gov.ua","nationalbank.kz","cbr.ru","nspk.ru","mironline.ru","kaspi.kz","halykbank.kz","berbank.","sberbank.ru","vtb.ru","tbank.ru","ozon.ru","wb.ru","wildberries.ru","uzum.uz","payme.uz","click.uz"};
    static List<string> Custom = new();
    public static int BlockedCount;
    public static void LoadCustom(){
        var txt=Store.ReadCustomFilters();
        Custom=txt.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim().ToLowerInvariant()).Where(s=>s.Length>2 && !s.StartsWith("!")).ToList();
    }
    public static bool ShouldBlock(string url, string sourceHost="")
    {
        if(string.IsNullOrEmpty(url)) return false;
        var low=url.ToLowerInvariant();
        try{ var h=new Uri(url).Host.ToLowerInvariant(); if(NeverBlockHosts.Any(n=>h.Contains(n))) return false; }catch{}
        if(!Store.Settings.BlockAds && !Store.Settings.BlockTrackers) return false;
        if(Store.Settings.BlockAds && AdHosts.Any(h=>low.Contains(h))) return true;
        if(Store.Settings.BlockTrackers && TrackPaths.Any(p=>low.Contains(p))) return true;
        if(Custom.Count>0 && Custom.Any(c=>check(low,c))) return true;
        return false;
    }
    static bool check(string url,string pat){
        // simple rules: @@ exception, ||domain, ## cosmetic ignored here
        if(pat.StartsWith("@@")) return false;
        pat=pat.TrimStart('|','^');
        return url.Contains(pat);
    }
    public static string StartPageHtml()
    {
        var hist = Store.History.Where(h=>!string.IsNullOrWhiteSpace(h.Url) && !h.Url.StartsWith("file://",StringComparison.OrdinalIgnoreCase) && !h.Url.StartsWith("park://",StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
        var recents = string.Join("", hist.Select(h=> $"<a class='card' href=\"{EscapeAttr(h.Url)}\"><div class='t'>{Escape(string.IsNullOrWhiteSpace(h.Title)?h.Url:h.Title)}</div><div class='u'>{Escape(h.Url)}</div></a>"));
        if(string.IsNullOrEmpty(recents)) recents="<p class='muted'>Пока пусто - откройте первую страницу, и она появится здесь, как тропинка в парке.</p>";
        // Frequent trails: most-visited hosts from history (not hardcoded sites).
        // Need at least 3 distinct hosts, otherwise show the empty-state phrase.
        string FreqBlock()
        {
            var counts = new Dictionary<string, (int n, string url, string title)>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in Store.History)
            {
                if (string.IsNullOrWhiteSpace(h.Url)) continue;
                if (h.Url.StartsWith("file://", StringComparison.OrdinalIgnoreCase) || h.Url.StartsWith("park://", StringComparison.OrdinalIgnoreCase) || h.Url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || h.Url.Contains("park.local")) continue;
                string host;
                try { host = new Uri(h.Url).Host.ToLowerInvariant(); } catch { continue; }
                if (string.IsNullOrWhiteSpace(host)) continue;
                if (counts.TryGetValue(host, out var cur)) counts[host] = (cur.n + 1, cur.url, cur.title);
                else counts[host] = (1, h.Url, string.IsNullOrWhiteSpace(h.Title) ? host : h.Title);
            }
            var top = counts.OrderByDescending(kv => kv.Value.n).ThenBy(kv => kv.Key).Take(6).ToList();
            if (top.Count < 3) return "<p class='muted'>Самое время прогуляться по интернету!</p>";
            return string.Join("", top.Select(kv => $"<a class='chip' href=\"{EscapeAttr(kv.Value.url)}\">{Escape(kv.Value.title)}</a>"));
        }
        var freq = FreqBlock();
        var bms = string.Join("", Store.Bookmarks.Where(b=>!string.IsNullOrWhiteSpace(b.Url) && !b.Url.StartsWith("file://",StringComparison.OrdinalIgnoreCase)).Take(12).Select(b=> $"<a class='chip' href=\"{EscapeAttr(b.Url)}\">{Escape(b.Title)}</a>"));
        var darkCss = ParkTheme.Dark ? "html.dark{--bg1:#1E2B23;--bg2:#26352A;--ink:#EAF3E4;--mut:#A5B4A8;--line:#3A4A3E;--card:#26352A;--chip:#26352A;--chipink:#CFE3C2;--pine:#7FB069}html.dark body{color:var(--ink)}html.dark h1,html.dark h2,html.dark .tip b{color:var(--ink)}html.dark p.sub,html.dark .tip span,html.dark .label,html.dark .muted{color:var(--mut)}html.dark .card,html.dark .chip{background:var(--card);border-color:var(--line);color:var(--ink)}html.dark .chip{color:var(--chipink)}html.dark .tip{border-top-color:var(--line)}html.dark .brand small{color:var(--mut)}html.dark .logo{background:#23402E}" : "";
        var html = """
<!doctype html><html lang='ru' __HTMLCLASS__><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Парк</title>
<style>
*{box-sizing:border-box}html,body{margin:0;padding:0}
:root{--bg1:#EAF0E2;--bg2:#F7F9F1;--ink:#1F2A24;--mut:#6B7D6E;--line:#D6E0CB;--card:#F7F9F1;--chip:#F7F9F1;--chipink:#23402E;--pine:#23402E}
body{font-family:'Segoe UI',system-ui,-apple-system,sans-serif;color:var(--ink);background:linear-gradient(180deg,var(--bg1) 0%,var(--bg2) 52%,var(--bg1) 100%);min-height:100vh}
.wrap{max-width:880px;margin:0 auto;padding:64px 24px 48px}
.brand{display:flex;align-items:center;gap:12px;margin-bottom:18px}
.logo svg{display:block;width:100%;height:100%}
.logo{width:44px;height:44px;border-radius:12px;background:#23402E;overflow:hidden;display:flex;align-items:flex-end;justify-content:center;flex:0 0 auto}
.brand small{display:block;color:var(--mut);font-size:12px;letter-spacing:.14em;text-transform:uppercase}
.wordmark{display:inline-block;width:.72em;height:.72em;border-radius:.2em;background:#23402E;overflow:hidden;vertical-align:-.08em;margin-right:.06em;flex:0 0 auto}
.wordmark svg{display:block;width:100%;height:100%}
h1{font-weight:300;font-size:60px;line-height:1;margin:6px 0 8px;letter-spacing:-.02em;color:var(--pine)}
.notifcount{display:none;align-items:center;gap:4px;margin-left:10px;padding:5px 10px;border-radius:999px;border:1px solid var(--line);background:var(--card);color:var(--pine);font-size:13px;font-weight:700;cursor:pointer;vertical-align:middle}
.notifcount.show{display:inline-flex}
.notifcount:hover{border-color:#5B8C5A}
.notifcount .nc-n{background:#7FB069;color:#16251A;border-radius:999px;padding:1px 7px;font-size:12px;line-height:1.4}
html.dark .notifcount{color:var(--ink)}
p.sub{color:var(--mut);font-size:17px;margin:0 0 4px;max-width:56ch;line-height:1.5}
.label{font-size:12px;letter-spacing:.14em;text-transform:uppercase;color:var(--mut);margin:32px 0 10px}
.grid{display:flex;flex-wrap:wrap;gap:8px}
.chip{padding:9px 15px;border-radius:999px;background:var(--chip);border:1px solid var(--line);color:var(--chipink);text-decoration:none;font-size:14px}
.chip:hover{border-color:#5B8C5A}
h2{font-size:17px;margin:34px 0 12px;font-weight:600;color:var(--pine)}
.card{display:block;background:var(--card);border:1px solid var(--line);border-left:4px solid #7FB069;border-radius:14px;padding:14px 16px;margin:8px 0;text-decoration:none;color:var(--ink)}
.card:hover{border-left-color:#23402E}
.card .t{font-weight:600}.card .u{color:#8A9A8B;font-size:13px;word-break:break-all;margin-top:2px}.muted{color:#8A9A8B}
.features{display:grid;grid-template-columns:1fr 1fr;gap:0 28px;margin-top:6px}
.tip{padding:14px 0;border-top:1px solid var(--line)}
.tip b{display:flex;align-items:center;gap:9px;margin-bottom:5px;color:var(--pine);font-size:15px}
.dot{width:9px;height:9px;border-radius:50%;background:#7FB069;flex:0 0 auto}
.tip span{color:var(--mut);font-size:14px;line-height:1.5}
.hills{display:block;width:100%;height:160px;margin-top:36px;pointer-events:none}
@media(max-width:640px){h1{font-size:44px}.wrap{padding:40px 18px 190px}.features{grid-template-columns:1fr}}
__DARK__
</style></head><body>
<div class='wrap'>
<h1><svg class='wordmark' viewBox='0 0 26 26' preserveAspectRatio='none' aria-hidden='true'><path d='M7.2 26.8V5.4h11.6V26.8' fill='none' stroke='#F7F9F1' stroke-width='2.0'/></svg>арк<button type='button' class='notifcount' id='notifCount' title='Уведомления Парка'><span aria-hidden='true'>🔔</span><span class='nc-n' id='notifCountN'>0</span></button></h1><p class='sub'>Прогулки по вебу без шума</p>
<div class='label'>Частые тропы</div>
<div class='grid'>__FREQ__
</div>
__BMS_BLOCK__
<h2>Недавние тропы</h2><div>__RECENTS__</div>
<h2>Спокойно и без шума</h2><div class='features'>
<div class='tip'><b><span class='dot'></span>Без рекламы</b><span>Трекеры и баннеры отрезаются на уровне запросов. Банки и госуслуги - в исключениях: оплата не ломается.</span></div>
<div class='tip'><b><span class='dot'></span>Перевод по запросу</b><span>RU ↔ KZ, UZ, UK, EN - только когда попросите. Формы банков и госуслуг автоматически не трогаем.</span></div>
<div class='tip'><b><span class='dot'></span>Слабые сети</b><span>Докачка загрузок, черновики форм и PDF результата: дело продолжается после обрыва связи.</span></div>
<div class='tip'><b><span class='dot'></span>Приватность</b><span>Passkeys, журнал только на вашем устройстве и предупреждения о фишинге на вашем языке.</span></div>
</div>
<svg class='hills' viewBox='0 0 1440 220' preserveAspectRatio='none' aria-hidden='true'>
<circle cx='1180' cy='52' r='26' fill='#D9C7A5' opacity='.85'/>
<path d='M0,120 C240,70 420,128 720,96 C1020,64 1220,110 1440,84 L1440,220 L0,220 Z' fill='#BFD3AE' opacity='.75'/>
<path d='M0,158 C260,112 520,168 860,132 C1120,104 1300,148 1440,124 L1440,220 L0,220 Z' fill='#7FB069' opacity='.55'/>
<path d='M0,192 C320,150 640,200 980,168 C1200,148 1340,176 1440,162 L1440,220 L0,220 Z' fill='#23402E'/>
<path d='M560,220 C640,190 700,196 790,182 C880,168 940,176 1040,164' fill='none' stroke='#D9C7A5' stroke-width='5' stroke-linecap='round' opacity='.9'/>
<g fill='#23402E' opacity='.9'><path d='M150,178 l14,-44 14,44 z'/><path d='M196,184 l11,-34 11,34 z'/><path d='M1220,166 l15,-48 15,48 z'/></g>
</svg>
</div>
<script>window.parkSetDark=function(d){try{document.documentElement.classList.toggle('dark',!!d);}catch(e){}};function parkNotifGo(){try{window.chrome.webview.postMessage(JSON.stringify({cmd:'park-notif-open'}));}catch(e){}}function parkBindNotifCount(){try{var _nc=document.getElementById('notifCount');if(_nc){_nc.onclick=parkNotifGo;_nc.addEventListener('click',parkNotifGo);}}catch(e){}}parkBindNotifCount();try{document.addEventListener('DOMContentLoaded',parkBindNotifCount);}catch(e){}function parkSetNotifCount(n){try{var b=document.getElementById('notifCount'),s=document.getElementById('notifCountN');if(!b||!s)return;var c=Math.max(0,parseInt(n,10)||0);s.textContent=String(c);b.classList.toggle('show',c>0);b.title=c>0?('Уведомления Парка: '+c):'Уведомления Парка';}catch(e){}}window.parkSetNotifCount=parkSetNotifCount;</script>
</body></html>
""";
        var bmsBlock = string.IsNullOrWhiteSpace(bms) ? "" : "<div class='label'>Закладки</div><div class='grid'>" + bms + "</div>";
        html = html.Replace("__HTMLCLASS__", ParkTheme.Dark ? "class='dark'" : "");
        return html.Replace("__DARK__", darkCss).Replace("__FREQ__", freq).Replace("__BMS_BLOCK__", bmsBlock).Replace("__RECENTS__", recents);
    }
    public static string MenuPageHtml() => BlockerMenuPages.MenuPageHtml();
    public static string LibraryPageHtml() => BlockerMenuPages.LibraryPageHtml();
    public static string DownloadsPageHtml() => BlockerMenuPages.DownloadsPageHtml();
    public static string HistoryPageHtml() => BlockerMenuPages.HistoryPageHtml();
    public static string TimeMachinePageHtml() => BlockerMenuPages.TimeMachinePageHtml();
    static string Escape(string s)=>System.Net.WebUtility.HtmlEncode(s??"");
    static string EscapeAttr(string s)=>System.Net.WebUtility.HtmlEncode(s??"").Replace("\"", "&quot;");
}
