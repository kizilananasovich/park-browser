namespace ParkBrowserWin;

// HTML pages for the two native-chrome replacements: park://menu and park://library.
// Same Park design system as Blocker.StartPageHtml (CSS variables + html.dark).
public static partial class BlockerMenuPages
{
    private static string ThemeCss() => ParkTheme.Dark
        ? "html.dark{--bg1:#1E2B23;--bg2:#26352A;--ink:#EAF3E4;--mut:#A5B4A8;--line:#3A4A3E;--card:#26352A;--chip:#26352A;--chipink:#CFE3C2;--pine:#7FB069}html.dark body{color:var(--ink)}html.dark h1,html.dark h2,html.dark h3{color:var(--ink)}html.dark .sub,html.dark .hint,html.dark .sect{color:var(--mut)}html.dark .card,html.dark input,html.dark select,html.dark textarea{background:var(--card);border-color:var(--line);color:var(--ink)}html.dark .logo{background:#23402E}html.dark .brand small{color:var(--mut)}html.dark .row{border-top-color:var(--line)}"
        : "";

    private const string BaseCss = @"
*{box-sizing:border-box}html,body{margin:0;padding:0}
:root{--bg1:#EAF0E2;--bg2:#F7F9F1;--ink:#1F2A24;--mut:#6B7D6E;--line:#D6E0CB;--card:#F7F9F1;--chip:#F7F9F1;--chipink:#23402E;--pine:#23402E;--leaf:#7FB069;--moss:#5B8C5A}
body{font-family:'Segoe UI',system-ui,-apple-system,sans-serif;color:var(--ink);background:linear-gradient(180deg,var(--bg1) 0%,var(--bg2) 52%,var(--bg1) 100%);min-height:100vh}
.wrap{max-width:760px;margin:0 auto;padding:48px 24px 64px}
.brand{display:flex;align-items:center;gap:12px;margin-bottom:14px}
.logo svg{display:block;width:100%;height:100%}
.logo{width:40px;height:40px;border-radius:10px;background:#23402E;overflow:hidden;display:flex;align-items:flex-end;justify-content:center;flex:0 0 auto}
.brand small{display:block;color:var(--mut);font-size:11px;letter-spacing:.14em;text-transform:uppercase}
.wordmark{display:inline-block;width:.72em;height:.72em;border-radius:.2em;background:#23402E;overflow:hidden;vertical-align:-.08em;margin-right:.06em;flex:0 0 auto}.wordmark svg{display:block;width:100%;height:100%}
h1{font-weight:300;font-size:42px;line-height:1.05;margin:4px 0 8px;letter-spacing:-.02em;color:var(--pine)}
.sub{color:var(--mut);font-size:15.5px;margin:0 0 26px;line-height:1.5;max-width:56ch}
h2{font-size:12px;letter-spacing:.14em;text-transform:uppercase;color:var(--mut);margin:30px 0 10px;font-weight:600}
.card{background:var(--card);border:1px solid var(--line);border-radius:16px;padding:6px 0}
.row{display:flex;align-items:center;justify-content:space-between;gap:16px;padding:13px 18px;border-top:1px solid var(--line)}
.row:first-child{border-top:none}
.row .tx{min-width:0}
.row .tx b{display:block;font-size:14.5px;font-weight:600}
.row .tx span{display:block;color:var(--mut);font-size:12.5px;margin-top:2px;line-height:1.45}
.btn{display:inline-flex;align-items:center;gap:8px;padding:10px 18px;border-radius:999px;border:1px solid var(--line);background:var(--card);color:var(--pine);font-size:13.5px;font-weight:600;cursor:pointer;font-family:inherit;white-space:nowrap}
.btn:hover{border-color:var(--moss)}
.btn:active{transform:scale(.97)}
.btn.primary{background:var(--pine);color:var(--bg2);border-color:transparent}
.btn.primary:hover{filter:brightness(1.15)}
.switch{position:relative;width:46px;height:26px;flex:0 0 auto;cursor:pointer}
.switch input{opacity:0;width:0;height:0;position:absolute}
.switch .tr{position:absolute;inset:0;border-radius:999px;background:#C9D6BE;transition:background .18s ease}
.switch .th{position:absolute;top:3px;left:3px;width:20px;height:20px;border-radius:50%;background:#fff;box-shadow:0 1px 4px rgba(31,42,36,.25);transition:left .18s ease}
.switch input:checked ~ .tr{background:var(--leaf)}
.switch input:checked ~ .th{left:23px}
select,input[type=text],textarea{width:100%;padding:12px 16px;border-radius:12px;border:1px solid var(--line);background:var(--card);color:var(--ink);font-size:14px;font-family:inherit;outline:none}
select:focus,input:focus,textarea:focus{border-color:var(--moss)}
textarea{min-height:120px;resize:vertical;font-family:Consolas,monospace;font-size:13px}
.field{padding:12px 18px}
.field label{display:block;font-size:12.5px;color:var(--mut);margin-bottom:8px}
.lib{display:flex;flex-direction:column;gap:8px}
.item{display:flex;align-items:center;gap:14px;background:var(--card);border:1px solid var(--line);border-left:4px solid var(--leaf);border-radius:14px;padding:13px 16px;text-decoration:none;color:var(--ink);cursor:pointer}
.item:hover{border-left-color:var(--pine)}
.item .t{font-weight:600;font-size:14.5px;word-break:break-word}
.item .u{color:var(--mut);font-size:12.5px;margin-top:2px;word-break:break-all}
.item .time{margin-left:auto;color:var(--mut);font-size:12px;white-space:nowrap}
.empty{color:var(--mut);font-size:14px;line-height:1.55;padding:6px 2px}
.hint{color:var(--mut);font-size:12.5px;line-height:1.5;margin-top:10px}
.hills{display:block;width:100%;height:130px;margin-top:34px;pointer-events:none}
@media(max-width:640px){h1{font-size:34px}.wrap{padding:34px 18px 48px}}
";

    private const string HillsSvg = @"
<svg class='hills' viewBox='0 0 1440 220' preserveAspectRatio='none' aria-hidden='true'>
<circle cx='1180' cy='52' r='26' fill='#D9C7A5' opacity='.85'/>
<path d='M0,120 C240,70 420,128 720,96 C1020,64 1220,110 1440,84 L1440,220 L0,220 Z' fill='#BFD3AE' opacity='.75'/>
<path d='M0,158 C260,112 520,168 860,132 C1120,104 1300,148 1440,124 L1440,220 L0,220 Z' fill='#7FB069' opacity='.55'/>
<path d='M0,192 C320,150 640,200 980,168 C1200,148 1340,176 1440,162 L1440,220 L0,220 Z' fill='#23402E'/>
<path d='M560,220 C640,190 700,196 790,182 C880,168 940,176 1040,164' fill='none' stroke='#D9C7A5' stroke-width='5' stroke-linecap='round' opacity='.9'/>
<g fill='#23402E' opacity='.9'><path d='M150,178 l14,-44 14,44 z'/><path d='M196,184 l11,-34 11,34 z'/><path d='M1220,166 l15,-48 15,48 z'/></g>
</svg>";

    private const string BrandHtml = @"
<div class='brand'><div class='logo'><svg width='100%' height='100%' viewBox='0 0 26 26' preserveAspectRatio='none'><path d='M7.2 26.8V5.4h11.6V26.8' fill='none' stroke='#F7F9F1' stroke-width='2.0'/></svg></div><div><small>тихий браузер</small></div></div>";

    private const string BridgeJs = @"
<script>
function parkPost(o){try{window.chrome.webview.postMessage(JSON.stringify(o));}catch(e){}}
window.parkSetDark=function(d){try{document.documentElement.classList.toggle('dark',!!d);}catch(e){}};
</script>";

    public static string MenuPageHtml()
    {
        var s = Store.Settings;
        string filters = Store.ReadCustomFilters();
        string EngOpt(string url, string label) => $"<option value=\"{url}\" {(s.SearchEngine == url ? "selected" : "")}>{label}</option>";
        string CountryOpt(string code, string label) => $"<option value=\"{code}\" {(s.Country == code ? "selected" : "")}>{label}</option>";
        string CornerOpt(string code, string label) => $"<option value=\"{code}\" {(s.NotifCorner == code ? "selected" : "")}>{label}</option>";
        string DnsOpt(string code, string label) => $"<option value=\"{code}\" {(s.DnsProvider == code ? "selected" : "")}>{label}</option>";
        string ZoomOpt(int z) => $"<option value=\"{z}\" {(s.FontScale == z ? "selected" : "")}>{z}%</option>";
        string chk(bool on) => on ? "checked" : "";
        var html = $@"
<!doctype html><html lang='ru' {(ParkTheme.Dark ? "class='dark'" : "")}><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Меню Парка</title>
<style>{BaseCss}
{ThemeCss()}
</style></head><body>
<div class='wrap'>
<h1>Меню <svg class='wordmark' viewBox='0 0 26 26' preserveAspectRatio='none' aria-hidden='true'><path d='M7.2 26.8V5.4h11.6V26.8' fill='none' stroke='#F7F9F1' stroke-width='2.0'/></svg>арка</h1><p class='sub'>Настройки живут здесь, на своей вкладке, - в том же спокойном ритме, что и домашняя страница.</p>

<h2>Тропинки</h2>
<div class='card'>
<div class='row'><div class='tx'><b>Машина времени</b><span>Вернуть состояние браузера на выбранный день: история, закладки, загрузки и настройки. Что было удалено - можно восстановить.</span></div><button class='btn primary' onclick=""parkPost({{cmd:'m-timemachine'}})"">Открыть</button></div>
<div class='row'><div class='tx'><b>Перевод страницы</b><span>RU ↔ KZ / UZ / UK / EN - только по запросу; формы банков и госуслуг не трогаем.</span></div><button class='btn' onclick=""parkPost({{cmd:'m-translate'}})"">Перевести</button></div>
</div>

<h2>Уведомления</h2>
<div class='card'>
<div class='field'><label>Где показывать уведомления сайтов в Парке (не в Windows)</label><select id='notifCorner'>{CornerOpt("bottom-right", "Правый нижний угол")}{CornerOpt("bottom-left", "Левый нижний угол")}{CornerOpt("top-right", "Правый верхний угол")}{CornerOpt("top-left", "Левый верхний угол")}</select><div style='margin-top:10px;display:flex;gap:8px;justify-content:flex-end'><button class='btn' id='notifTest'>Показать тестовое</button><button class='btn' id='notifClear'>Очистить список</button></div><span style='display:block;margin-top:8px;color:var(--mut);font-size:13px;line-height:1.5'>Уведомления собираются в хост Парка. Счетчик непрочитанных виден справа от названия на стартовой странице, клик открывает список.</span></div>
</div>

<h2>Сеть и DNS</h2>
<div class='card'>
<div class='row'><div class='tx'><b>DNS-over-HTTPS (DoH)</b><span>Резолвить адреса сайтов по HTTPS, а не открытым DNS. Запросы браузера тогда не видно провайдеру в открытом виде. Применяется после перезапуска Парка.</span></div><label class='switch'><input type='checkbox' id='dnsSec' {chk(s.DnsSec)}><span class='tr'></span><span class='th'></span></label></div>
<div class='field'><label>DNS-резолвер (работает, когда DoH включён)</label><select id='dnsProvider'>{DnsOpt("cloudflare", "Cloudflare (1.1.1.1)")}{DnsOpt("yandex", "Яндекс DNS")}{DnsOpt("google", "Google Public DNS")}{DnsOpt("quad9", "Quad9 (9.9.9.9)")}{DnsOpt("custom", "Свой адрес")}</select></div>
<div class='field'><label>Свой DoH-адрес (RFC 8484, например https://dns.example.net/dns-query{{?dns}})</label><input type='text' id='dnsCustom' value=""{EscapeAttr(s.DnsCustom)}"" placeholder=""https://dns.example.net/dns-query"" autocomplete='off' spellcheck='false'><div style='margin-top:10px;text-align:right'><button class='btn' id='dnsSave'>Сохранить адрес</button></div><span style='display:block;margin-top:8px;color:var(--mut);font-size:13px;line-height:1.5'>Пока Парк закрыт, новые запросы уже пойдут через выбранный резолвер после следующего запуска. Без включённого DoH выше адрес не используется.</span></div>
</div>

<h2>Защита</h2>
<div class='card'>
<div class='row'><div class='tx'><b>Блокировать рекламу</b><span>Баннеры отрезаются на уровне запросов. Банки и госуслуги - в исключениях.</span></div><label class='switch'><input type='checkbox' id='blkAds' {chk(s.BlockAds)}><span class='tr'></span><span class='th'></span></label></div>
<div class='row'><div class='tx'><b>Блокировать трекеры</b><span>Аналитика и счётчики не ходят за вами по тропинкам.</span></div><label class='switch'><input type='checkbox' id='blkTrk' {chk(s.BlockTrackers)}><span class='tr'></span><span class='th'></span></label></div>
<div class='row'><div class='tx'><b>Проверка сайтов VirusTotal</b><span>Необязательно. Свой бесплатный ключ с virustotal.com/gui/join-us - Парк спросит 70+ антивирусов про адрес и покажет щит на вкладке: красный - опасно, жёлтый - есть предупреждения, зелёный - чисто. Бесплатный ключ: 4 запроса в минуту и 500 в день, только для некоммерческого использования. Без ключа проверка выключена, страницы не блокируются.</span></div><label class='switch'><input type='checkbox' id='vtOn' {chk(s.VtEnabled)}><span class='tr'></span><span class='th'></span></label></div>
<div class='field'><label>Ключ VirusTotal API (хранится только на этом устройстве)</label><input type='text' id='vtKey' value=""{EscapeAttr(s.VtApiKey)}"" placeholder=""Вставьте ключ VirusTotal"" autocomplete='off' spellcheck='false'><div style='margin-top:10px;text-align:right'><button class='btn' id='vtSave'>Сохранить ключ</button></div></div>
<div class='field'><label>Свои фильтры - по домену на строку, например ads.example.com или !@@||bank.ru</label><textarea id='filters'>{Escape(filters)}</textarea><div style='margin-top:10px;text-align:right'><button class='btn primary' id='saveFilters'>Сохранить фильтры</button></div></div>
</div>

<h2>Поиск и страна</h2>
<div class='card'>
<div class='field'><label>Поисковая система - подсказка в адресной строке обновится сразу</label><select id='engine'>{EngOpt("https://yandex.ru/search/?text={q}", "Яндекс (RU/СНГ)")}{EngOpt("https://www.google.com/search?q={q}", "Google")}{EngOpt("https://www.bing.com/search?q={q}", "Bing")}{EngOpt("https://duckduckgo.com/?q={q}", "DuckDuckGo")}</select></div>
<div class='field'><label>Страна - дефолты поиска и подсказок</label><select id='country'>{CountryOpt("RU", "RU - Россия")}{CountryOpt("KZ", "KZ - Казахстан")}{CountryOpt("UZ", "UZ - Узбекистан")}{CountryOpt("BY", "BY - Беларусь")}{CountryOpt("UA", "UA - Украина")}{CountryOpt("AZ", "AZ - Азербайджан")}{CountryOpt("AM", "AM - Армения")}{CountryOpt("GE", "GE - Грузия")}{CountryOpt("MD", "MD - Молдова")}{CountryOpt("KG", "KG - Кыргызстан")}{CountryOpt("TJ", "TJ - Таджикистан")}</select></div>
</div>

<h2>Читается</h2>
<div class='card'>
<div class='row'><div class='tx'><b>Тема оформляется системой</b><span>Светлая или тёмная хвоя подхватывается из настроек Windows автоматически.</span></div></div>
<div class='field'><label>Масштаб текста страниц</label><select id='zoom'>{ZoomOpt(80)}{ZoomOpt(90)}{ZoomOpt(100)}{ZoomOpt(110)}{ZoomOpt(125)}{ZoomOpt(150)}</select></div>
</div>

<h2>Данные</h2>
<div class='card'>
<div class='row'><div class='tx'><b>Очистить историю</b><span>Недавние тропы исчезнут с домашней страницы и из библиотеки.</span></div><button class='btn' id='clearHist'>Очистить</button></div>
<div class='row'><div class='tx'><b>Папка данных Парка</b><span>{Escape(Store.DataDir)}</span></div><button class='btn' id='openData'>Открыть</button></div>
</div>
<p class='hint'>Примечание: офлайн-пак ONNX для перевода подключается модулем; автоперевод форм отключён, чтобы не ломать оплату и подачу заявлений.</p>
{HillsSvg}
</div>
{BridgeJs}
<script>
function _bind(id,ev,fn){{var el=document.getElementById(id); if(el) el.addEventListener(ev,fn);}}
_bind('notifCorner','change',function(){{parkPost({{cmd:'m-notifcorner',val:this.value}});}});
_bind('notifTest','click',function(){{parkPost({{cmd:'m-notif-test'}});}});
_bind('notifClear','click',function(){{parkPost({{cmd:'m-notif-clear'}});}});
_bind('dnsSec','change',function(){{parkPost({{cmd:'m-dnssec',on:this.checked}});}});
_bind('dnsProvider','change',function(){{parkPost({{cmd:'m-dnsprovider',val:this.value}});}});
_bind('dnsSave','click',function(){{parkPost({{cmd:'m-dnscustom',text:(document.getElementById('dnsCustom')||{{}}).value||''}});}});
_bind('blkAds','change',function(){{parkPost({{cmd:'m-blockads',on:this.checked}});}});
_bind('blkTrk','change',function(){{parkPost({{cmd:'m-blocktrackers',on:this.checked}});}});
_bind('vtOn','change',function(){{parkPost({{cmd:'m-vt-enabled',on:this.checked}});}});
_bind('vtSave','click',function(){{parkPost({{cmd:'m-vt-key',text:(document.getElementById('vtKey')||{{}}).value||''}});}});
_bind('saveFilters','click',function(){{parkPost({{cmd:'m-savefilters',text:(document.getElementById('filters')||{{}}).value||''}});}});
_bind('engine','change',function(){{parkPost({{cmd:'m-engine',val:this.value}});}});
_bind('country','change',function(){{parkPost({{cmd:'m-country',val:this.value}});}});
_bind('zoom','change',function(){{parkPost({{cmd:'m-zoom',val:String(this.value)}});}});
_bind('clearHist','click',function(){{parkPost({{cmd:'m-clearhistory'}});}});
_bind('openData','click',function(){{parkPost({{cmd:'m-opendata'}});}});
try{{parkPost({{cmd:'park-ping'}});}}catch(e){{}}
</script>
</body></html>";
        return html;
    }

    public static string LibraryPageHtml()
    {
        string bms = Store.Bookmarks.Count == 0
            ? "<p class='empty'>Закладок пока нет - нажмите звёздочку ☆ в адресной строке на нужной странице, и место появится здесь.</p>"
            : string.Join("", Store.Bookmarks.Select(b => $"<a class='item' href=\"{EscapeAttr(b.Url)}\"><div><div class='t'>{Escape(string.IsNullOrWhiteSpace(b.Title) ? b.Url : b.Title)}</div><div class='u'>{Escape(b.Url)}</div></div></a>"));
        string hist = Store.History.Count == 0
            ? "<p class='empty'>История пуста - откройте любую страницу, и она появится здесь, как тропинка в парке.</p>"
            : string.Join("", Store.History.Take(200).Select(h => $"<a class='item' href=\"{EscapeAttr(h.Url)}\"><div><div class='t'>{Escape(string.IsNullOrWhiteSpace(h.Title) ? h.Url : h.Title)}</div><div class='u'>{Escape(h.Url)}</div></div><div class='time'>{h.Time.ToString("dd.MM HH:mm")}</div></a>"));
        var html = $@"
<!doctype html><html lang='ru' {(ParkTheme.Dark ? "class='dark'" : "")}><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Закладки и история</title>
<style>{BaseCss}
{ThemeCss()}
</style></head><body>
<div class='wrap'>
{BrandHtml}
<h1>Закладки и история</h1><p class='sub'>Сохранённые тропинки и те, по которым вы уже прогуливались. Нажмите на карточку, чтобы вернуться.</p>
<h2>Закладки</h2>
<div class='lib'>{bms}</div>
<h2>Недавние тропы</h2>
<div class='lib'>{hist}</div>
{HillsSvg}
</div>
{BridgeJs}
</body></html>";
        return html;
    }


    public static string DownloadsPageHtml()
    {
        string FmtSize(long b) => b <= 0 ? "" : b < 1024 ? b + " Б" : b < 1024 * 1024 ? Math.Round(b / 1024.0, 1) + " КБ" : Math.Round(b / (1024.0 * 1024), 1) + " МБ";
        string StatusText(string st) => st.ToLowerInvariant() switch
        {
            "complete" => "Завершено",
            "inprogress" => "Загружается…",
            "interrupted" => "Прервано",
            _ => "Готово"
        };
        string items = Store.Downloads.Count == 0
            ? "<p class='empty'>Загрузок пока нет. Файлы, которые вы будете скачивать в Парке, появятся здесь - как листья на тропинке.</p>"
            : string.Join("", Store.Downloads.Take(200).Select(d =>
            {
                string meta = string.Join(" · ", new[]{ FmtSize(d.Bytes), StatusText(d.Status), d.Time.ToString("dd.MM HH:mm") }.Where(x => !string.IsNullOrWhiteSpace(x)));
                string path = Escape(string.IsNullOrWhiteSpace(d.Path) ? d.Url : d.Path);
                return $"<div class='item'><div><div class='t'>{Escape(d.Name)}</div><div class='u'>{Escape(meta)}</div><div class='u'>{path}</div></div></div>";
            }));
        var html = $@"
<!doctype html><html lang='ru' {(ParkTheme.Dark ? "class='dark'" : "")}><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Загрузки Парка</title>
<style>{BaseCss}
{ThemeCss()}
</style></head><body>
<div class='wrap'>
{BrandHtml}
<h1>Загрузки</h1><p class='sub'>Скачанные файлы Парка. Полный путь к каждому файлу - под названием.</p>
<div class='lib'>{items}</div>
{HillsSvg}
</div>
{BridgeJs}
</body></html>";
        return html;
    }

    public static string HistoryPageHtml()
    {
        string hist = Store.History.Count == 0
            ? "<p class='empty'>История пуста - откройте любую страницу, и она появится здесь, как тропинка в парке.</p>"
            : string.Join("", Store.History.Take(300).Select(h => $"<a class='item' href=\"{EscapeAttr(h.Url)}\"><div><div class='t'>{Escape(string.IsNullOrWhiteSpace(h.Title) ? h.Url : h.Title)}</div><div class='u'>{Escape(h.Url)}</div></div><div class='time'>{h.Time.ToString("dd.MM HH:mm")}</div></a>"));
        var html = $@"
<!doctype html><html lang='ru' {(ParkTheme.Dark ? "class='dark'" : "")}><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>История Парка</title>
<style>{BaseCss}
{ThemeCss()}
</style></head><body>
<div class='wrap'>
{BrandHtml}
<h1>История</h1><p class='sub'>Недавние тропы. Нажмите на карточку, чтобы вернуться.</p>
<div class='lib'>{hist}</div>
{HillsSvg}
</div>
{BridgeJs}
</body></html>";
        return html;
    }


    private static string TmDayLabel(string day)
    {
        try {
            var dt = DateTime.ParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var today = DateTime.Today;
            if (dt.Date == today) return "сегодня";
            if (dt.Date == today.AddDays(-1)) return "вчера";
            return dt.ToString("d MMMM", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
        } catch { return day; }
    }

    public static string TimeMachinePageHtml()
    {

        // NOTE: do NOT TmCapture() here. Capture happens on real events (navigation, clear,
        // restore, manual snapshot button). Capturing while merely OPENING this page would
        // overwrite today's snapshot with the live state before the user even chooses a day.
        try { Store.TmEnsureDay(DateTime.Now); } catch { }
        var days = Store.TmDays.OrderByDescending(d => d.Day).ToList();
        int maxVisits = Math.Max(1, days.Count==0 ? 1 : days.Max(d => Math.Max(d.Visits, Store.TmVisitsOn(d.Day))));
        var sb = new System.Text.StringBuilder();
        foreach (var d in days)
        {
            string key = d.Day;
            int visits = Math.Max(d.Visits, Store.TmVisitsOn(key));
            int hCount = d.History.Count(h => h.Time <= d.End);
            int fresh = 0;
            try { var kd = DateTime.ParseExact(key, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); fresh = d.History.Count(h => h.Time.Date == kd); } catch { }
            int pct = (int)Math.Round(100.0 * visits / maxVisits);
            if (visits > 0 && pct < 4) pct = 4;
            string delMark = d.Deleted ? "<span class='tm-del' title='В этот день что-то удалялось'>удаление</span>" : "";
            sb.Append("<button class='tm-day" + (d.Deleted ? " is-deleted" : "") + "' data-day=\"" + key + "\" onclick=\"tmSelect('" + key + "')\">");
            sb.Append("<span class='tm-day-top'><b>" + TmDayLabel(key) + "</b><span class='tm-date'>" + key + "</span>" + delMark + "</span>");
            sb.Append("<span class='tm-bar'><i style='width:" + pct + "%'></i></span>");
            sb.Append("<span class='tm-meta'>активность: " + visits + " · история: " + hCount + " · за день: " + fresh + "</span>");
            sb.Append("</button>");
        }
        string daysHtml = days.Count == 0
            ? "<p class='empty'>Снимков пока нет - они появятся сами, стоит только попутешествовать по тропинкам.</p>"
            : sb.ToString();
        string journal = Store.TmJournal.Count == 0
            ? "<p class='empty'>Журнал пуст - удаления появятся здесь.</p>"
            : string.Join("", Store.TmJournal.Take(30).Select(j => "<div class='tm-jrow'><span class='tm-jtime'>" + j.Time.ToString("dd.MM HH:mm") + "</span><span class='tm-jlabel'>" + Escape(j.Label) + "</span></div>"));
        string darkClass = ParkTheme.Dark ? "class='dark'" : "";
        string tmCss = @"
.tm-head{display:flex;align-items:center;gap:12px;margin-bottom:6px}
.tm-clock{width:44px;height:44px;border-radius:50%;border:2px solid var(--leaf);display:flex;align-items:center;justify-content:center;flex:0 0 auto;color:var(--pine)}
.tm-days{display:flex;flex-direction:column;gap:8px}
.tm-day{text-align:left;width:100%;background:var(--card);border:1px solid var(--line);border-radius:14px;padding:12px 16px;cursor:pointer;font-family:inherit;color:var(--ink)}
.tm-day:hover{border-color:var(--moss)}
.tm-day.sel{border-color:var(--leaf);box-shadow:0 0 0 2px rgba(127,176,105,.35)}
.tm-day-top{display:flex;align-items:center;gap:10px}
.tm-day-top b{font-size:15px}
.tm-date{color:var(--mut);font-size:12px}
.tm-del{margin-left:auto;background:#C42B1C;color:#fff;font-size:11px;font-weight:700;border-radius:999px;padding:3px 9px}
.tm-bar{display:block;height:8px;border-radius:999px;background:rgba(127,176,105,.18);margin:9px 0 7px;overflow:hidden}
.tm-bar i{display:block;height:100%;border-radius:999px;background:linear-gradient(90deg,var(--leaf),var(--pine))}
.tm-day.is-deleted .tm-bar i{background:linear-gradient(90deg,#E0665A,#C42B1C)}
.tm-meta{color:var(--mut);font-size:12.5px}
.tm-detail{background:var(--card);border:1px solid var(--line);border-radius:16px;padding:16px 18px}
.tm-detail h3{margin:0 0 6px;font-size:17px;color:var(--pine)}
.tm-detail p{margin:0 0 10px;color:var(--mut);font-size:13.5px;line-height:1.55}
.tm-diff{font-size:13px;line-height:1.65;color:var(--ink)}
.tm-diff b{color:var(--pine)}
.tm-jrow{display:flex;gap:12px;padding:9px 4px;border-top:1px solid var(--line);font-size:13px}
.tm-jtime{color:var(--mut);white-space:nowrap}
.tm-note{width:100%;padding:11px 14px;border-radius:12px;border:1px solid var(--line);background:var(--card);color:var(--ink);font-size:13.5px;font-family:inherit;outline:none}
.tm-notebtns{display:flex;gap:8px;margin-top:10px;flex-wrap:wrap}
";
        string tmJs = @"
var TM_DAYS = __TM_DAYS_JSON__;
var TM_TODAY = __TM_TODAY_JSON__;
function tmDiffText(d){
  var a=[];
  function part(label,cur,snap,unit){
    var delta=snap-cur;
    if(delta>0) a.push('<b>'+label+':</b> вернётся '+delta+' '+unit+' (будет '+snap+')');
    else if(delta<0) a.push('<b>'+label+':</b> исчезнет '+(-delta)+' '+unit+' (останется '+snap+')');
    else a.push('<b>'+label+':</b> без изменений ('+snap+')');
  }
  part('История',d.curHist,d.hist,'записей');
  part('Закладки',d.curBm,d.bm,'записей');
  part('Загрузки',d.curDl,d.dl,'файлов');
  return a.join('<br>');
}
function tmSelect(day){
  var d=null; for(var i=0;i<TM_DAYS.length;i++) if(TM_DAYS[i].day===day) d=TM_DAYS[i];
  document.querySelectorAll('.tm-day').forEach(function(el){ el.classList.toggle('sel', el.dataset.day===day); });
  var box=document.getElementById('tmDetail'); if(!box||!d) return;
  var when = (day===TM_TODAY) ? 'это сегодняшний снимок' : ('конец дня '+day);
  var head = '<h3>'+d.label+' · '+day+'</h3>';
  var intro = '<p>Вернуть браузер в состояние: '+when+'.</p>';
  var extra='';
  if(d.deleted) extra += '<p style=""color:#C42B1C"">В этот день что-то удалялось из браузера. Если удаление было ошибкой - возврат восстановит.</p>';
  if(d.note) extra += '<p>Подпись дня: «'+d.note+'»</p>';
  box.innerHTML = head + intro + '<div class=""tm-diff"">'+tmDiffText(d)+'</div>' + extra +
    '<div class=""tm-notebtns""><button class=""btn primary"" id=""tmRestoreBtn"">Вернуть к этому дню</button></div>' +
    '<p class=""hint"" style=""margin-top:10px"">Перед возвратом текущий снимок сегодняшнего дня обновится - ничего не потеряется безвозвратно.</p>';
  _tmBindRestore(day);
}
function tmRestore(day){ parkPost({cmd:'m-tm-restore', val:day}); }
function _tmBindRestore(day){ var b=document.getElementById('tmRestoreBtn'); if(b){ b.onclick=function(){ tmRestore(day); }; } }
function _bind2(id,ev,fn){var el=document.getElementById(id); if(el) el.addEventListener(ev,fn);}
_bind2('tmSaveNote','click',function(){var v=(document.getElementById('tmNote')||{}).value||''; parkPost({cmd:'m-tm-note', text:v});});
_bind2('tmSnapNow','click',function(){parkPost({cmd:'m-tm-snapshot'});});
";
        string daysJson = System.Text.Json.JsonSerializer.Serialize(days.Select(d => new {
            day = d.Day,
            label = TmDayLabel(d.Day),
            hist = d.History.Count(h => h.Time <= d.End),
            bm = d.Bookmarks.Count,
            dl = d.Downloads.Count,
            curHist = Store.History.Count,
            curBm = Store.Bookmarks.Count,
            curDl = Store.Downloads.Count,
            deleted = d.Deleted,
            note = d.Note ?? ""
        }).ToList());
        string todayJson = System.Text.Json.JsonSerializer.Serialize(Store.TodayKey(DateTime.Now));
        string html = "<!doctype html><html lang='ru' " + darkClass + "><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Машина времени Парка</title>\n"
            + "<style>" + BaseCss + "\n" + ThemeCss() + tmCss + "</style></head><body>\n"
            + "<div class='wrap'>\n"
            + "<div class='tm-head'><div class='tm-clock'><svg width='22' height='22' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='2' stroke-linecap='round'><circle cx='12' cy='12' r='8.5'/><path d='M12 7.5V12l3 2'/></svg></div><div><h1 style='margin:0'>Машина времени</h1></div></div>\n"
            + "<p class='sub'>Парк фотографирует своё состояние каждый день: историю, закладки, загрузки и настройки. Выберите день ниже - и увидите, что вернётся, а что исчезнет. Красные дни - те, когда что-то удалялось; удаление можно отменить возвратом назад.</p>\n"
            + "<h2>Дни</h2>\n<div class='tm-days'>" + daysHtml + "</div>\n"
            + "<h2>Выбранный день</h2>\n<div class='tm-detail' id='tmDetail'><p>Нажмите на день выше - здесь появится подробный план возврата.</p></div>\n"
            + "<h2>Своя отметка</h2>\n<div class='card'><div class='field'><label>Подпись к сегодняшнему снимку, например: «перед поездкой» или «после уборки»</label><input class='tm-note' id='tmNote' type='text' placeholder='Подпись дня'><div class='tm-notebtns'><button class='btn' id='tmSaveNote'>Сохранить подпись</button><button class='btn primary' id='tmSnapNow'>Сфотографировать сейчас</button></div></div></div>\n"
            + "<h2>Журнал тропинок</h2>\n<div class='card' style='padding:6px 16px'>" + journal + "</div>\n"
            + "<p class='hint'>Снимки хранятся только на вашем устройстве. Возврат к дню меняет историю, закладки, загрузки, настройки и свои фильтры - но не файлы в папке «Загрузки» Windows и не пароли сайтов (их Парк не хранит).</p>\n"
            + HillsSvg + "\n</div>\n" + BridgeJs + "\n<script>\n" + tmJs + "\n</script>\n</body></html>";
        html = html.Replace("__TM_DAYS_JSON__", daysJson).Replace("__TM_TODAY_JSON__", todayJson);
        return html;
    }

    private static string Escape(string s) => System.Net.WebUtility.HtmlEncode(s ?? "");
    private static string EscapeAttr(string s) => System.Net.WebUtility.HtmlEncode(s ?? "").Replace("\"", "&quot;");
}
// rebuild-touch 1797201401.100089
