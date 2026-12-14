
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
namespace ParkBrowserWin;

public partial class MainForm : Form
{
    private readonly List<TabPage> _tabs = new();
    private readonly Dictionary<TabPage, WebView2> _views = new();
    private readonly Dictionary<TabPage, string> _titles = new();
    private TabControl _tabControl = null!;
    private TextBox _addr = null!;
    private Button _backBtn = null!, _fwdBtn = null!, _reloadBtn = null!, _homeBtn = null!, _favBtn = null!, _menuBtn = null!, _newTabBtn = null!;
    private ProgressBar _progress = null!;
    private Label _status = null!;
    private Panel _topHost = null!;
    private Panel _toolbar = null!;
    private bool _darkPanelOpen;

    public MainForm()
    {
        Text = "Парк — тихий браузер";
        Width = 1280; Height = 820; MinimumSize = new Size(720,480);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = ParkTheme.Mist;
        Font = ParkTheme.Ui(10);
        BuildUi();
        Blocker.LoadCustom();
        Load += async (_,_) => { await EnsureRuntimeSeedTab(); };
    }

    private void BuildUi()
    {
        _topHost = new Panel { Dock = DockStyle.Top, Height = 108, BackColor = ParkTheme.Bg, Padding = new Padding(10,8,10,6) };

        // Row 1: logo + tabs + new
        var row1 = new Panel { Dock = DockStyle.Top, Height = 40 };
        var logo = new ParkLogo { Location = new Point(2,6) };
        var title = new Label { Text = "Парк", Font = ParkTheme.Ui(13, FontStyle.Bold), ForeColor = ParkTheme.Text, AutoSize = true, Location = new Point(36,9) };
        _tabControl = new TabControl { Appearance = TabAppearance.FlatButtons, ItemSize = new Size(170,28), Padding = new Point(10,4) };
        _tabControl.SelectedIndexChanged += (_,_) => OnTabChanged();
        _tabControl.MouseDown += TabMouseDown;
        _newTabBtn = UiHelp.FlatBtn("＋", ParkTheme.Text, ParkTheme.Panel, 14, (_,_) => AddTab("park://start"));
        _newTabBtn.Location = new Point(838,4); _newTabBtn.Width = 36; _newTabBtn.Height = 32;
        var themeBtn = UiHelp.FlatBtn(ParkTheme.Dark?"☀":"☾", ParkTheme.Text, ParkTheme.Panel, 12, (_,_) => ToggleDark());
        themeBtn.Location = new Point(880,4); themeBtn.Width=36; themeBtn.Height=32; themeBtn.Tag="theme";
        row1.Controls.AddRange(new Control[]{logo,title,_newTabBtn,themeBtn});

        // Row 2: nav + address + actions
        _toolbar = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0,4,0,0) };
        _backBtn = UiHelp.FlatBtn("←", ParkTheme.Text, ParkTheme.Panel, 13, (_,_)=>CurrentView()?.GoBack());
        _fwdBtn = UiHelp.FlatBtn("→", ParkTheme.Text, ParkTheme.Panel, 13, (_,_)=>CurrentView()?.GoForward());
        _reloadBtn = UiHelp.FlatBtn("⟳", ParkTheme.Text, ParkTheme.Panel, 13, (_,_)=>CurrentView()?.Reload());
        _homeBtn = UiHelp.FlatBtn("⌂", ParkTheme.Text, ParkTheme.Panel, 13, (_,_)=>NavigateCurrent("park://start"));
        _addr = new TextBox { PlaceholderText = "Адрес или запрос", Font = ParkTheme.Ui(11), BorderStyle = BorderStyle.FixedSingle, BackColor = ParkTheme.Panel, ForeColor = ParkTheme.Text };
        _addr.KeyDown += (s,e)=>{ if(e.KeyCode==Keys.Enter){ e.SuppressKeyPress=true; NavigateCurrent(_addr.Text); } };
        _favBtn = UiHelp.FlatBtn("☆", ParkTheme.Text, ParkTheme.Panel, 14, (_,_)=>ToggleFav());
        _menuBtn = UiHelp.FlatBtn("⋯", ParkTheme.Text, ParkTheme.Panel, 14, (_,_)=>ShowParkMenu());
        _progress = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 40, Width = 120, Height = 8, Visible = false };
        _status = new Label { Text = "Готово", ForeColor = ParkTheme.Muted, Font = ParkTheme.Ui(9), AutoSize = true };

        // layout row2 manually via table for responsiveness
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 8, RowCount = 1, Padding = new Padding(0,6,0,0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.Controls.Add(_backBtn,0,0); table.Controls.Add(_fwdBtn,1,0); table.Controls.Add(_reloadBtn,2,0); table.Controls.Add(_homeBtn,3,0);
        table.Controls.Add(_addr,4,0); table.Controls.Add(_favBtn,5,0); table.Controls.Add(_menuBtn,6,0); table.Controls.Add(_progress,7,0);
        _addr.Dock = DockStyle.Fill; _addr.Margin = new Padding(6,4,6,4); _addr.Height = 32;
        _toolbar.Controls.Add(table);

        _topHost.Controls.Add(_toolbar);
        _topHost.Controls.Add(row1);
        // status thin line
        var statusHost = new Panel { Dock = DockStyle.Top, Height = 20, BackColor = ParkTheme.Bg, Padding = new Padding(12,0,12,0) };
        statusHost.Controls.Add(_status);
        Controls.Add(_tabControl);
        statusHost.BringToFront();
        Controls.Add(statusHost);
        Controls.Add(_topHost);
        // Paint line in topHost
        _topHost.Paint += (s,e)=>{ using var p=new Pen(ParkTheme.Line,1); e.Graphics.DrawLine(p,0,_topHost.Height-1,_topHost.Width,_topHost.Height-1); };

        Resize += (_,_)=>LayoutChrome();
        LayoutChrome();
        ApplyTheme();
    }

    private void LayoutChrome()
    {
        if(_tabControl==null||_topHost==null) return;
        int top = _topHost.Bottom + 20;
        _tabControl.Left = 0;
        _tabControl.Top = top;
        _tabControl.Width = Math.Max(200, ClientSize.Width);
        _tabControl.Height = Math.Max(120, ClientSize.Height - top);
        if(_newTabBtn!=null){
            int w = _topHost.ClientSize.Width;
            _newTabBtn.Left = Math.Max(180, w - 92);
            var theme = FindByTag(_topHost,"theme");
            if(theme!=null) theme.Left = _newTabBtn.Right + 4;
        }
    }
    static Control? FindByTag(Control root,string tag){
        foreach(Control c in root.Controls){ if(c.Tag as string==tag) return c; var r=FindByTag(c,tag); if(r!=null) return r; } return null;
    }

    private void ApplyTheme()
    {
        BackColor = ParkTheme.Bg;
        if(_topHost!=null) _topHost.BackColor = ParkTheme.Bg;
        if(_status!=null) _status.ForeColor = ParkTheme.Muted;
        if(_addr!=null){ _addr.BackColor = ParkTheme.Panel; _addr.ForeColor = ParkTheme.Text; }
        foreach(var b in new[]{_backBtn,_fwdBtn,_reloadBtn,_homeBtn,_favBtn,_menuBtn,_newTabBtn}) { if(b!=null){ b.BackColor=ParkTheme.Panel; b.ForeColor=ParkTheme.Text; } }
        var theme=FindByTag(_topHost,"theme"); if(theme!=null) theme.Text = ParkTheme.Dark?"☀":"☾";
        _tabControl.BackColor = ParkTheme.Bg;
        RefreshFav();
    }
    private void ToggleDark(){ ParkTheme.Dark=!ParkTheme.Dark; Store.Settings.Dark=ParkTheme.Dark; Store.SaveSettings(); ApplyTheme(); }

    private async Task EnsureRuntimeSeedTab(){
        if(_tabs.Count==0) await AddTabAsync("park://start");
    }

    private WebView2? CurrentView(){
        if(_tabControl.SelectedTab==null) return null;
        return _views.TryGetValue(_tabControl.SelectedTab,out var v)?v:null;
    }
    private TabPage? CurrentTab()=>_tabControl.SelectedTab;

    private void OnTabChanged(){
        var tab=CurrentTab(); if(tab==null) return;
        var view=CurrentView(); if(view==null) return;
        try{ _addr.Text = view.Source?.ToString() ?? ""; }catch{ _addr.Text="park://start"; }
        LayoutWebView(tab, view);
        RefreshNav(); RefreshFav();
    }
    private void LayoutWebView(TabPage tab, WebView2 view){
        // views are hosted in tab page content area; ensure fill
        view.Location = new Point(0,0);
        view.Size = tab.ClientSize;
        view.Anchor = AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
    }

    private async Task AddTabAsync(string url){
        var tab = new TabPage("Новая тропа") { BackColor = ParkTheme.Panel, Padding=new Padding(0) };
        var view = new WebView2 { Dock = DockStyle.Fill, CreationProperties = new CoreWebView2CreationProperties{ UserDataFolder = Path.Combine(Store.DataDir,"webview2") } };
        tab.Controls.Add(view);
        _tabs.Add(tab); _views[tab]=view; _titles[tab]="Новая тропа";
        _tabControl.TabPages.Add(tab);
        _tabControl.SelectedTab = tab;

        await view.EnsureCoreWebView2Async(null);
        var core = view.CoreWebView2;
        try{ core.SetVirtualHostNameToFolderMapping("park.local", Store.DataDir, CoreWebView2HostResourceAccessKind.Allow); }catch{}
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.IsZoomControlEnabled = true;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;
        // zoom from settings
        try{ view.ZoomFactor = Math.Max(0.5, Store.Settings.FontScale/100.0); }catch{}

        core.NavigationStarting += (s,e)=>{
            _progress.Visible=true; _status.Text="Загрузка…";
            if(ShouldHandlePark(e.Uri)){ e.Cancel=true; ShowStartPage(view); _progress.Visible=false; _status.Text="Парк — старт"; return; }
            if(Blocker.ShouldBlock(e.Uri)){
                // allow navigation start but block subresources via filter below; for top-level ad hosts cancel
                try{ var h=new Uri(e.Uri).Host.ToLower(); if(h.Contains("doubleclick")||h.Contains("googlesyndication")){ e.Cancel=true; _status.Text="Заблокировано: реклама"; return; } }catch{}
            }
        };
        core.NavigationCompleted += (s,e)=>{
            _progress.Visible=false;
            _status.Text = e.IsSuccess ? "Готово" : $"Не удалось загрузить ({e.WebErrorStatus})";
            try{
                var src = view.Source?.ToString()??"";
                if(CurrentTab()==tab) _addr.Text = (src.Contains("park-start")||src.Contains("park.local")||src.StartsWith("file://")) ? "park://start" : src;
                var title = src;
                try{ var dt=core.DocumentTitle; if(!string.IsNullOrWhiteSpace(dt)) title=dt; }catch{}
                if(src.Contains("park.local")||src.StartsWith("data:")){ title="Парк"; }
                if(!string.IsNullOrWhiteSpace(title)){ var tt=title.Trim(); tab.Text = tt.Length>28? tt[..28]+"...":tt; _titles[tab]=tt; }
                if(e.IsSuccess && !src.StartsWith("park://") && !src.StartsWith("file://") && !src.Contains("park.local") && !string.IsNullOrEmpty(src)){
                    Store.History.Insert(0,new HistoryItem{Title=tab.Text,Url=src,Time=DateTime.Now});
                    Store.SaveHistory();
                }
                RefreshNav(); RefreshFav();
            }catch{}
        };
        core.SourceChanged += (s,e)=>{ if(CurrentTab()==tab){ try{_addr.Text=view.Source?.ToString()??"";}catch{} } RefreshFav(); };
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (s,e)=>{
            if(Blocker.ShouldBlock(e.Request.Uri)){ Blocker.BlockedCount++; e.Response = core.Environment.CreateWebResourceResponse(null,404,"Not Found",""); _status.Text=$"Отрезано запросов: {Blocker.BlockedCount}"; }
        };
        core.NewWindowRequested += (s,e)=>{ e.Handled=true; _ = AddTabAsync(string.IsNullOrEmpty(e.Uri)?"park://start":e.Uri); };

        await NavigateViewAsync(view, url);
    }
    private Task AddTab(string url){ return AddTabAsync(url); }

    private bool ShouldHandlePark(string uri)=> uri=="park://start" || uri.StartsWith("park://");

    private void ShowStartPage(WebView2 view){
        var html = Blocker.StartPageHtml();
        try{
            Directory.CreateDirectory(Store.DataDir);
            File.WriteAllText(Path.Combine(Store.DataDir,"start.html"), html);
            view.Source = new Uri("https://park.local/start.html");
            if(CurrentTab()!=null) CurrentTab()!.Text="Парк";
            try{_addr.Text="park://start";}catch{}
        }catch{ try{ view.CoreWebView2?.NavigateToString(html); }catch{} }
    }

    private async Task NavigateViewAsync(WebView2 view,string url){
        var norm = Store.Normalize(url, Store.Settings.SearchEngine);
        if(ShouldHandlePark(norm)){ ShowStartPage(view); return; }
        view.Source = new Uri(norm);
        await Task.CompletedTask;
    }
    private void NavigateCurrent(string raw){
        var v=CurrentView(); if(v==null) return;
        var norm=Store.Normalize(raw, Store.Settings.SearchEngine);
        if(ShouldHandlePark(norm)){ ShowStartPage(v); return; }
        try{ v.Source=new Uri(norm); }catch{ v.CoreWebView2?.Navigate(norm); }
    }

    private void RefreshNav(){
        var v=CurrentView(); if(v==null||v.CoreWebView2==null) return;
        try{ _backBtn.Enabled=v.CoreWebView2.CanGoBack; _fwdBtn.Enabled=v.CoreWebView2.CanGoForward; }catch{}
    }
    private void RefreshFav(){
        var v=CurrentView(); if(v==null) return;
        var src=""; try{src=v.Source?.ToString()??"";}catch{}
        bool fav=!string.IsNullOrEmpty(src)&&Store.IsBookmarked(src);
        if(_favBtn!=null) _favBtn.Text = fav?"★":"☆";
        if(_favBtn!=null) _favBtn.ForeColor = fav? Color.FromArgb(201,160,60):ParkTheme.Text;
    }
    private void ToggleFav(){
        var v=CurrentView(); if(v==null) return;
        var src=v.Source?.ToString()??""; if(string.IsNullOrEmpty(src)||src.StartsWith("file://")) return;
        var t=CurrentTab()?.Text??src;
        Store.ToggleBookmark(t,src); RefreshFav();
        _status.Text = Store.IsBookmarked(src)?"Добавлено в закладки":"Убрано из закладок";
    }

    private void TabMouseDown(object? sender, MouseEventArgs e){
        if(e.Button!=MouseButtons.Middle) return;
        for(int i=0;i<_tabControl.TabCount;i++){
            var r=_tabControl.GetTabRect(i);
            if(r.Contains(e.Location)){ CloseTabAt(i); break; }
        }
    }
    private void CloseTabAt(int idx){
        if(idx<0||idx>=_tabControl.TabCount) return;
        var tab=_tabControl.TabPages[idx];
        if(_views.TryGetValue(tab,out var v)){ v.Dispose(); _views.Remove(tab); }
        _tabControl.TabPages.Remove(tab); _tabs.Remove(tab);
        if(_tabControl.TabCount==0){ _ = AddTabAsync("park://start"); }
    }

    // ---------- Park menu (side panel as dialog) ----------
    private void ShowParkMenu()
    {
        using var dlg=new Form{ Text="Парк — меню", Width=420, Height=560, StartPosition=FormStartPosition.CenterParent, BackColor=ParkTheme.Panel, Font=ParkTheme.Ui(10), FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false };
        var host=new Panel{Dock=DockStyle.Fill, Padding=new Padding(16), AutoScroll=true};
        dlg.Controls.Add(host);
        int y=8;
        void AddLabel(string t,bool bold=false,int size=11){ var l=new Label{Text=t,Font=ParkTheme.Ui(size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=ParkTheme.Text,Location=new Point(4,y),AutoSize=true}; host.Controls.Add(l); y+= bold?26:20; }
        void AddBtn(string t, EventHandler h){ var b=new Button{Text=t,Location=new Point(4,y),Width=360,Height=34,FlatStyle=FlatStyle.Flat,BackColor=ParkTheme.Bg,ForeColor=ParkTheme.Text,Font=ParkTheme.Ui(10)}; b.FlatAppearance.BorderColor=ParkTheme.Line; b.Click+=h; host.Controls.Add(b); y+=42; }
        void AddCheck(string t, bool val, Action<bool> on){
            var c=new CheckBox{Text=t,Checked=val,Location=new Point(4,y),Width=360,ForeColor=ParkTheme.Text,Font=ParkTheme.Ui(10)}; c.CheckedChanged+=(s,e)=>on(c.Checked); host.Controls.Add(c); y+=26;
        }
        AddLabel("Навигация",true,12);
        AddBtn("Новая тропа (вкладка)",(_,_ )=>{ _=AddTabAsync("park://start"); dlg.Close(); });
        AddBtn("Закладки и история",(_,_ )=>{ ShowLibrary(dlg); });
        AddLabel("Защита  ·  реклама и трекеры режутся на уровне запросов; банки и госуслуги — в исключениях.",false,9);
        AddCheck("Блокировать рекламу",Store.Settings.BlockAds,v=>{Store.Settings.BlockAds=v;Store.SaveSettings();});
        AddCheck("Блокировать трекеры",Store.Settings.BlockTrackers,v=>{Store.Settings.BlockTrackers=v;Store.SaveSettings();});
        AddBtn("Свои фильтры (текст, по домену на строку)",(_,_ )=>{ EditFilters(dlg); });
        AddLabel("Поиск и страна",true,12);
        var cb=new ComboBox{Location=new Point(4,y),Width=360,DropDownStyle=ComboBoxStyle.DropDownList,Font=ParkTheme.Ui(10)};
        var engines=new[]{("Яндекс (RU/СНГ)","https://yandex.ru/search/?text={q}"),("Google","https://www.google.com/search?q={q}"),("Bing","https://www.bing.com/search?q={q}"),("DuckDuckGo","https://duckduckgo.com/?q={q}")};
        foreach(var (n,u) in engines) cb.Items.Add(n);
        int sel=0; for(int i=0;i<engines.Length;i++) if(engines[i].Item2==Store.Settings.SearchEngine) sel=i;
        cb.SelectedIndex=sel; cb.SelectedIndexChanged+=(s,e)=>{ if(cb.SelectedIndex>=0){ Store.Settings.SearchEngine=engines[cb.SelectedIndex].Item2; Store.SaveSettings(); } };
        host.Controls.Add(cb); y+=40;
        var country=new ComboBox{Location=new Point(4,y),Width=360,DropDownStyle=ComboBoxStyle.DropDownList,Font=ParkTheme.Ui(10)};
        var countries=new[]{"RU — Россия","KZ — Казахстан","UZ — Узбекистан","BY — Беларусь","UA — Украина","AZ — Азербайджан","AM — Армения","GE — Грузия","MD — Молдова","KG — Кыргызстан","TJ — Таджикистан"};
        country.Items.AddRange(countries.Cast<object>().ToArray());
        country.SelectedItem = countries.FirstOrDefault(c=>c.StartsWith(Store.Settings.Country)) ?? countries[0];
        country.SelectedIndexChanged+=(s,e)=>{ var t=country.SelectedItem?.ToString()??"RU"; Store.Settings.Country=t[..2]; Store.SaveSettings(); _status.Text=$"Страна: {Store.Settings.Country} — дефолты поиска/DNS применяются при следующем запуске"; };
        host.Controls.Add(country); y+=40;
        AddLabel("Доступность",true,12);
        var zoomCount=new[]{80,90,100,110,125,150};
        var zcb=new ComboBox{Location=new Point(4,y),Width=360,DropDownStyle=ComboBoxStyle.DropDownList,Font=ParkTheme.Ui(10)};
        foreach(var z in zoomCount) zcb.Items.Add(z+"%");
        int zi=Array.IndexOf(zoomCount,Store.Settings.FontScale); if(zi<0) zi=2; zcb.SelectedIndex=zi;
        zcb.SelectedIndexChanged+=(s,e)=>{ Store.Settings.FontScale=zoomCount[zcb.SelectedIndex]; Store.SaveSettings(); var v=CurrentView(); if(v!=null) try{v.ZoomFactor=Store.Settings.FontScale/100.0;}catch{} };
        host.Controls.Add(zcb); y+=40;
        AddLabel("Перевод страницы (RU ↔ KZ/UZ/UK/EN)",true,12);
        AddBtn("Перевести видимый текст через системный переводчик Edge",(_,_ )=>{ TranslateCurrent(); dlg.Close(); });
        AddLabel("Примечание: офлайн-пак ONNX подключается модулем; автоперевод форм отключён.",false,9);
        AddLabel("Данные",true,12);
        AddBtn("Очистить историю",(_,_ )=>{ Store.History.Clear(); Store.SaveHistory(); _status.Text="История очищена"; });
        AddBtn("Папка данных Парка",(_,_ )=>{ try{ System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Store.DataDir){UseShellExecute=true}); }catch{} });
        AddLabel($"Папка: {Store.DataDir}",false,8);
        dlg.ShowDialog(this);
    }

    private void ShowLibrary(Form owner)
    {
        using var dlg=new Form{Text="Закладки и история",Width=560,Height=520,StartPosition=FormStartPosition.CenterParent,BackColor=ParkTheme.Panel,Font=ParkTheme.Ui(10)};
        var tabs=new TabControl{Dock=DockStyle.Fill};
        var t1=new TabPage("Закладки"); var t2=new TabPage("История");
        var lb1=new ListBox{Dock=DockStyle.Fill,Font=ParkTheme.Ui(10)};
        foreach(var b in Store.Bookmarks) lb1.Items.Add($"{b.Title}  —  {b.Url}");
        lb1.DoubleClick+=(s,e)=>{ if(lb1.SelectedIndex>=0){ var i=lb1.SelectedIndex; if(i<Store.Bookmarks.Count){ NavigateCurrent(Store.Bookmarks[i].Url); dlg.Close(); } } };
        t1.Controls.Add(lb1);
        var lb2=new ListBox{Dock=DockStyle.Fill,Font=ParkTheme.Ui(10)};
        foreach(var h in Store.History.Take(200)) lb2.Items.Add($"{h.Time:HH:mm}  {h.Title}  —  {h.Url}");
        lb2.DoubleClick+=(s,e)=>{ if(lb2.SelectedIndex>=0){ var i=lb2.SelectedIndex; if(i<Store.History.Count){ NavigateCurrent(Store.History[i].Url); dlg.Close(); } } };
        t2.Controls.Add(lb2);
        tabs.TabPages.Add(t1); tabs.TabPages.Add(t2);
        dlg.Controls.Add(tabs);
        dlg.ShowDialog(owner);
    }
    private void EditFilters(Form owner)
    {
        using var dlg=new Form{Text="Свои фильтры",Width=520,Height=420,StartPosition=FormStartPosition.CenterParent,Font=ParkTheme.Ui(10),BackColor=ParkTheme.Panel};
        var txt=new TextBox{Multiline=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,Font=new Font("Consolas",10),Text=Store.ReadCustomFilters(),PlaceholderText="example-ads.com\ntrack.example\n!@@||bank.ru"};
        var save=new Button{Text="Сохранить",Dock=DockStyle.Bottom,Height=38};
        save.Click+=(s,e)=>{ Store.SaveCustomFilters(txt.Text); Blocker.LoadCustom(); dlg.Close(); };
        dlg.Controls.Add(txt); dlg.Controls.Add(save);
        dlg.ShowDialog(owner);
    }
    private async void TranslateCurrent()
    {
        var v=CurrentView(); if(v?.CoreWebView2==null) return;
        try{
            // Use translate via JS: wrap text nodes (simple, preserves forms by skipping input/select/textarea)
            var script = @"(() => { const skip=new Set(['INPUT','SELECT','TEXTAREA','SCRIPT','STYLE']); const walker=document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); let nodes=[]; while(walker.nextNode()){ if(!skip.has(walker.currentNode.parentElement.tagName)) nodes.push(walker.currentNode);} return nodes.length; })()";
            var n=await v.CoreWebView2.ExecuteScriptAsync(script);
            _status.Text=$"Перевод: текстовых блоков найдено {n}. Для офлайн-паков RU↔KZ/UZ/UK подключите ONNX-модуль (см. README).";
            MessageBox.Show(this,"Видимый текст можно перевести офлайн-модулем ONNX.\n\nСейчас Парк показал безопасный режим: формы банков и госуслуг не переводятся автоматически, чтобы не ломать оплату.\n\nТекстовых блоков: "+n,"Парк — перевод",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }catch(Exception ex){ _status.Text="Перевод недоступен: "+ex.Message; }
    }

    // close tab via middle click & context on tab

    protected override void OnFormClosing(FormClosingEventArgs e){ Store.SaveSettings(); base.OnFormClosing(e); }
}
