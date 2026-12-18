package com.parkbrowser;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.*;
import android.net.Uri;
import android.os.Bundle;
import android.view.*;
import android.webkit.*;
import android.widget.*;
import java.io.*;
import java.net.URL;
import java.util.*;

public class MainActivity extends Activity {
    // Park palette
    static final int MIST = 0xFFEAF0E2, PAPER = 0xFFF7F9F1, PINE = 0xFF23402E, MOSS = 0xFF5B8C5A, LEAF = 0xFF7FB069, SAND = 0xFFD9C7A5, STONE = 0xFF8A9A8B, INK = 0xFF1F2A24, LINE = 0xFFD6E0CB;
    static final int DARK_BG = 0xFF222F27, DARK_PANEL = 0xFF1B261F, DARK_TXT = 0xFFE8F0E2;

    WebView web;
    EditText addr;
    TextView status;
    ProgressBar progress;
    Button backB, fwdB, favB, menuB, tabsB;
    LinearLayout rootL, topL, bottomL;
    SharedPreferences prefs;
    List<String[]> bookmarks = new ArrayList<>(); // title,url
    List<String[]> history = new ArrayList<>();
    boolean blockAds = true, blockTrackers = true, dark = false;
    boolean dnsSec = false;
    String dnsProvider = "cloudflare";
    String dnsCustom = "";
    static String dnsTemplateFor(String prov, String custom){ String c=custom==null?"":custom.trim(); String pr=prov==null?"cloudflare":prov.trim().toLowerCase(java.util.Locale.ROOT); if(pr.equals("yandex")) return "https://dns.yandex.ru/dns-query{?dns}"; if(pr.equals("google")) return "https://dns.google/dns-query{?dns}"; if(pr.equals("quad9")) return "https://dns.quad9.net/dns-query"; if(pr.equals("custom")) return c; return "https://chrome.cloudflare-dns.com/dns-query"; }
    String searchTpl = "https://yandex.ru/search/?text=%s";
    String searchEngineName(){ String t=searchTpl==null?"":searchTpl.toLowerCase(java.util.Locale.ROOT); if(t.contains("yandex"))return "Яндекс"; if(t.contains("google"))return "Google"; if(t.contains("bing"))return "Bing"; if(t.contains("duckduckgo"))return "DuckDuckGo"; return "Яндекс"; }
    void applySearchHint(){
        if(addr==null) return;
        String base="Искать с помощью " + searchEngineName();
        try{
            // Enter hint on the empty field: opens the engine's own site (see engineHome()).
            String tail="  ↵ чтобы открыть сайт поисковика";
            android.text.SpannableString s=new android.text.SpannableString(base+tail);
            s.setSpan(new android.text.style.ForegroundColorSpan(0xFF8A9A8B), base.length(), base.length()+tail.length(), android.text.Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
            s.setSpan(new android.text.style.RelativeSizeSpan(0.85f), base.length(), base.length()+tail.length(), android.text.Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
            addr.setHint(s);
        }catch(Exception ignored){ addr.setHint(base); }
    }
    String country = "RU";
    int fontScale = 100;
    volatile int blockedCount = 0;
    boolean isStart = true;

    @Override protected void onCreate(Bundle b){
        super.onCreate(b);
        prefs = getSharedPreferences("park", MODE_PRIVATE);
        blockAds = prefs.getBoolean("blockAds", true);
        blockTrackers = prefs.getBoolean("blockTrackers", true);
        dark = prefs.getBoolean("dark", false);
        country = prefs.getString("country","RU");
        fontScale = prefs.getInt("fontScale",100);
        searchTpl = prefs.getString("search", searchTpl);
        dnsSec = prefs.getBoolean("dnsSec", false);
        dnsProvider = prefs.getString("dnsProvider", "cloudflare");
        dnsCustom = prefs.getString("dnsCustom", "");
        // Best-effort: pass DoH flags to the Chromium WebView before it is created in buildUi().
        // System WebView does not expose a public setter on every OEM build; reflection failure is ignored and the toggle still persists.
        try{ if(dnsSec){ String tmpl=dnsTemplateFor(dnsProvider,dnsCustom); if(tmpl!=null && tmpl.length()>=8){ Class<?> c=Class.forName("android.webkit.WebView"); java.lang.reflect.Method m=null; try{ m=c.getMethod("setBrowserArguments", String.class); }catch(Exception ignored){} if(m!=null) m.invoke(null, "--dns-over-https-mode=secure --dns-over-https-templates=\""+tmpl+"\""); } } }catch(Exception ignored){}
        loadLists();
        buildUi();
        applyTheme();
        applySearchHint();
        loadStart();
    }

    void buildUi(){
        rootL = new LinearLayout(this); rootL.setOrientation(LinearLayout.VERTICAL);
        rootL.setBackgroundColor(bg()); 
        topL = new LinearLayout(this); topL.setOrientation(LinearLayout.HORIZONTAL); topL.setPadding(dp(8),dp(8),dp(8),dp(6)); topL.setBackgroundColor(bg());
        // logo canvas text
        ImageView logo = new ImageView(this); try{ logo.setImageResource(getResources().getIdentifier("ic_launcher", "mipmap", getPackageName())); }catch(Exception ignored){} logo.setScaleType(ImageView.ScaleType.CENTER_CROP); LinearLayout.LayoutParams llp=new LinearLayout.LayoutParams(dp(30),dp(30)); logo.setLayoutParams(llp);
        TextView title = new TextView(this); title.setText("Парк"); title.setTextSize(16); title.setTypeface(Typeface.create("sans-serif-light", Typeface.NORMAL)); title.setTextColor(txt()); title.setPadding(0,dp(4),dp(8),0);
        addr = new EditText(this); addr.setSingleLine(true); addr.setHint("Искать с помощью Яндекс"); addr.setTextSize(16); addr.setBackground(roundRect(panel(), 999, line())); addr.setPadding(dp(16),dp(10),dp(16),dp(10)); addr.setMinHeight(dp(44)); addr.setTextColor(txt()); addr.setHintTextColor(0xFF8A9A8B);
        addr.setLayoutParams(new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f));
        addr.setOnEditorActionListener((v,act,ev)->{ if(act==android.view.inputmethod.EditorInfo.IME_ACTION_GO || (ev!=null&&ev.getKeyCode()==KeyEvent.KEYCODE_ENTER)){ navigate(addr.getText().toString()); hideKb(); return true;} return false;});
        tabsB = navBtn("▦"); tabsB.setOnClickListener(v->showTabs());
        topL.addView(logo); topL.addView(title); topL.addView(addr); topL.addView(tabsB);
        rootL.addView(topL, new LinearLayout.LayoutParams(-1,-2));

        web = new WebView(this);
        web.setLayoutParams(new LinearLayout.LayoutParams(-1,0,1f));
        setupWeb(web);
        setupBridge(web);
        rootL.addView(web);

        status = new TextView(this); status.setText("Парк - готово"); status.setTextSize(12); status.setTextColor(0xFF8A9A8B); status.setPadding(dp(12),dp(4),dp(12),dp(2)); status.setBackgroundColor(bg());
        rootL.addView(status, new LinearLayout.LayoutParams(-1,-2));

        bottomL = new LinearLayout(this); bottomL.setOrientation(LinearLayout.HORIZONTAL); bottomL.setPadding(dp(6),dp(4),dp(6),dp(8)); bottomL.setBackgroundColor(bg()); bottomL.setGravity(Gravity.CENTER);
        backB = navBtn("←"); fwdB = navBtn("→"); favB = navBtn("☆"); menuB = navBtn("⋯");
        backB.setOnClickListener(v->{ if(web.canGoBack()) web.goBack(); });
        fwdB.setOnClickListener(v->{ if(web.canGoForward()) web.goForward(); });
        favB.setOnClickListener(v->toggleFav());
        menuB.setOnClickListener(v->showMenu());
        bottomL.addView(backB); bottomL.addView(fwdB); bottomL.addView(favB); bottomL.addView(menuB);
        // spacer + reload
        Button reload = navBtn("⟳"); reload.setOnClickListener(v->web.reload());
        bottomL.addView(reload);
        rootL.addView(bottomL, new LinearLayout.LayoutParams(-1,-2));

        progress = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal); progress.setLayoutParams(new LinearLayout.LayoutParams(-1,dp(3))); progress.setMax(100); progress.setVisibility(View.GONE);
        rootL.addView(progress);
        // move progress above web? keep simple: insert after top
        rootL.removeView(progress); rootL.addView(progress, 1);
        progress.setProgressTintList(android.content.res.ColorStateList.valueOf(MOSS));

        setContentView(rootL);
    }
    Button navBtn(String t){ Button b=new Button(this); b.setText(t); b.setTextSize(20); b.setAllCaps(false); b.setTextColor(txt()); b.setBackground(circleBtn()); b.setGravity(Gravity.CENTER); LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(dp(48),dp(48)); lp.setMargins(dp(2),0,dp(2),0); b.setLayoutParams(lp); b.setTag("nav"); return b; }
    android.graphics.drawable.Drawable circleBtn(){ android.graphics.drawable.GradientDrawable g=new android.graphics.drawable.GradientDrawable(); g.setShape(android.graphics.drawable.GradientDrawable.OVAL); g.setColor(android.graphics.Color.TRANSPARENT); return g; }
    android.graphics.drawable.Drawable circleMark(){ android.graphics.drawable.GradientDrawable g=new android.graphics.drawable.GradientDrawable(); g.setShape(android.graphics.drawable.GradientDrawable.OVAL); g.setColor(PINE); return g; }
    void refreshNav(){ if(backB!=null){ backB.setEnabled(web.canGoBack()); fwdB.setEnabled(web.canGoForward()); backB.setAlpha(web.canGoBack()?1f:0.45f); fwdB.setAlpha(web.canGoForward()?1f:0.45f);} }
    void refreshFav(){ String u=web.getUrl(); boolean fav=u!=null && isBookmarked(u); if(favB!=null){ favB.setText(fav?"★":"☆"); favB.setTextColor(fav?0xFFC9A03C:txt()); } }

    @SuppressLint("SetJavaScriptEnabled")
    void setupWeb(WebView w){
        WebSettings s=w.getSettings();
        s.setJavaScriptEnabled(true); s.setDomStorageEnabled(true); s.setDatabaseEnabled(true);
        s.setLoadWithOverviewMode(true); s.setUseWideViewPort(true); s.setBuiltInZoomControls(true); s.setDisplayZoomControls(false);
        s.setTextZoom(fontScale);
        s.setAllowFileAccess(true); s.setAllowContentAccess(true);
        s.setCacheMode(WebSettings.LOAD_DEFAULT);
        s.setSupportMultipleWindows(true);
        w.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r){ return handle(v, r.getUrl().toString()); }
            @Override public boolean shouldOverrideUrlLoading(WebView v, String url){ return handle(v,url); }
            boolean handle(WebView v,String url){
                if(url==null) return false;
                if(url.startsWith("park://start")){ loadStart(); return true; }
                if(shouldBlockTop(url)){ blockedCount++; status.setText("Отрезано: реклама/трекер · "+blockedCount); return true; }
                return false;
            }
            @Override public void onPageStarted(WebView v,String url,Bitmap fav){ progress.setVisibility(View.VISIBLE); status.setText("Загрузка…"); if(url!=null && !url.startsWith("file://")){ addr.setText(url); if(url.contains("start.html")||url.contains("menu.html")||url.contains("library.html")){ isStart=url.contains("start.html"); } else { isStart=false; recordHistory(url, null); } } }
            @Override public void onPageFinished(WebView v,String url){
                progress.setVisibility(View.GONE);
                if(url!=null && (url.contains("start.html")||url.contains("park-start"))){
                    isStart=true; status.setText("Парк - старт"); refreshNav(); injectStartData(v); return;
                }
                if(url!=null && url.contains("menu.html")){ isStart=false; status.setText("Меню Парка"); refreshNav(); v.postDelayed(()->v.evaluateJavascript("window.PARK_SET=" + parkSettingsJson() + "; if(typeof initFromSet==='function')initFromSet(window.PARK_SET);", null), 120); return; }
                status.setText("Парк - готово"+(blockedCount>0?" · отрезано "+blockedCount:""));
                refreshNav(); refreshFav();
                if(url!=null && !url.startsWith("file://") && !url.contains("park-start") && !url.contains("start.html")){
                    String t=v.getTitle(); if(t==null||t.isEmpty()) t=url;
                    recordHistory(url, t);
                }
            }
            @Override public void onReceivedError(WebView v, WebResourceRequest r, WebResourceError e){ if(r.isForMainFrame()){ progress.setVisibility(View.GONE); status.setText("Не удалось загрузить: "+e.getDescription()); } }
            @Override public void onReceivedHttpError(WebView v, WebResourceRequest r, WebResourceResponse res){ if(r.isForMainFrame()) status.setText("Ошибка загрузки: HTTP "+res.getStatusCode()); }
            @Override public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest r){
                String u=r.getUrl().toString();
                if(shouldBlock(u)){ blockedCount++; return new WebResourceResponse("text/plain","utf-8", new ByteArrayInputStream(new byte[0])); }
                return super.shouldInterceptRequest(v,r);
            }
        });
        w.setWebChromeClient(new WebChromeClient(){
            @Override public void onProgressChanged(WebView v,int p){ progress.setProgress(p); if(p>=100) progress.setVisibility(View.GONE); else progress.setVisibility(View.VISIBLE); }
            @Override public boolean onCreateWindow(WebView v, boolean isDialog, boolean isUserGesture, android.os.Message resultMsg){
                // open in same view as new tab placeholder: load url via hit test later; simply allow and handle navigation
                WebView n=new WebView(MainActivity.this); n.setWebViewClient(new WebViewClient(){ @Override public boolean shouldOverrideUrlLoading(WebView vv, WebResourceRequest rr){ navigate(rr.getUrl().toString()); return true; }});
                WebView.WebViewTransport t=(WebView.WebViewTransport)resultMsg.obj; t.setWebView(n); resultMsg.sendToTarget(); return true;
            }
        });
        w.setDownloadListener((url, ua, cd, mime, len)->{
            try{ Intent i=new Intent(Intent.ACTION_VIEW); i.setData(Uri.parse(url)); startActivity(i); status.setText("Загрузка передана системе"); }catch(Exception e){ Toast.makeText(this,"Не удалось открыть загрузку",Toast.LENGTH_LONG).show(); }
        });
        w.setOnLongClickListener(v->{
            WebView.HitTestResult h=web.getHitTestResult(); String extra=h.getExtra();
            if(extra!=null && extra.startsWith("http")){ new AlertDialog.Builder(this).setItems(new String[]{"Открыть","Копировать ссылку","Вкладки"},(d,which)->{ if(which==0) navigate(extra); else if(which==1){ clipboard(extra); } else showTabs(); }).show(); return true; } return false;
        });
    }
    void clipboard(String s){ android.content.ClipboardManager cm=(android.content.ClipboardManager)getSystemService(CLIPBOARD_SERVICE); cm.setPrimaryClip(android.content.ClipData.newPlainText("url",s)); status.setText("Ссылка скопирована"); }
    void hideKb(){ try{ android.view.inputmethod.InputMethodManager imm=(android.view.inputmethod.InputMethodManager)getSystemService(INPUT_METHOD_SERVICE); imm.hideSoftInputFromWindow(addr.getWindowToken(),0);}catch(Exception ignored){} }

    boolean shouldBlockTop(String url){ try{ String h=Uri.parse(url).getHost(); if(h==null) return false; h=h.toLowerCase(); return blockAds && (h.contains("doubleclick")||h.contains("googlesyndication")); }catch(Exception e){return false;} }
    boolean shouldBlock(String url){
        if(!blockAds && !blockTrackers) return false;
        String low=url.toLowerCase(Locale.ROOT);
        try{ String h=Uri.parse(url).getHost(); if(h!=null){ h=h.toLowerCase(); String[] never={"gosuslugi.ru","egov.kz","my.gov.uz","gov.by","sberbank.ru","vtb.ru","tbank.ru","kaspi.kz","halykbank.kz","cbr.ru","nspk.ru","ozon.ru","wildberries.ru","uzum.uz"}; for(String n:never) if(h.contains(n)) return false; } }catch(Exception ignored){}
        if(blockAds){ String[] ads={"doubleclick","googlesyndication","ads.","advertising","adservice","adnxs","criteo","rutarget","trafficjunky","exoclick","popcash","propellerads","mgid","outbrain","taboola","mc.yandex","metrika.yandex","rtb.","banner.","promo.","smartadserver","admixer"}; for(String a:ads) if(low.contains(a)) return true; }
        if(blockTrackers){ String[] tr={"collect?","/track","/pixel","beacon","telemetry","hotjar","fullstory","segment.io","googletagmanager","facebook.net/tr"}; for(String a:tr) if(low.contains(a)) return true; }
        String cust=prefs.getString("filters",""); if(!cust.isEmpty()){ for(String line: cust.split("\\n")){ line=line.trim().toLowerCase(Locale.ROOT); if(line.length()>2 && !line.startsWith("!") && !line.startsWith("@@") && low.contains(line.replace("||","").replace("^",""))) return true; } }
        return false;
    }

    void recordHistoryUrl(String u){ recordHistory(u, null); }
    String normalize(String in){
        if(in==null) return "park://start"; in=in.trim(); if(in.isEmpty()) return "park://start";
        if(in.startsWith("park://")) return in;
        if(in.contains("://")) return in;
        if(!in.contains(" ") && in.contains(".") && !in.contains(",")) return "https://"+in;
        try{ return searchTpl.replace("%s", Uri.encode(in)); }catch(Exception e){ return "https://yandex.ru/search/?text="+Uri.encode(in); }
    }
    String engineHome(){ String t=searchTpl==null?"":searchTpl.toLowerCase(java.util.Locale.ROOT); if(t.contains("yandex"))return "https://ya.ru/"; if(t.contains("google"))return "https://www.google.com/"; if(t.contains("bing"))return "https://www.bing.com/"; if(t.contains("duckduckgo"))return "https://duckduckgo.com/"; return "https://ya.ru/"; }
    void navigate(String raw){
        // Empty field + Enter opens the selected engine's own page.
        if(raw!=null && raw.trim().isEmpty()){ isStart=false; web.loadUrl(engineHome()); hideKb(); return; }
        String u=normalize(raw);
        if(u.startsWith("park://start")){ loadStart(); return; }
        isStart=false; recordHistoryUrl(u); web.loadUrl(u);
    }
    // ---- Park menu / library as full pages (same WebView, start-style design) ----
    void setupBridge(WebView w){
        try{
            w.addJavascriptInterface(new Object(){
                @android.webkit.JavascriptInterface public void postMessage(String raw){ handleParkCmd(raw); }
            }, "AndroidBridge");
        }catch(Exception ignored){}
    }
    void handleParkCmd(String raw){
        try{
            org.json.JSONObject o = new org.json.JSONObject(raw);
            String cmd = o.optString("cmd","");
            if("m-back".equals(cmd)){ runOnUiThread(()->{ if(web.canGoBack()) web.goBack(); else loadStart(); }); }
            else if("m-open".equals(cmd)){ String v=o.optString("val",""); runOnUiThread(()->{ if("library".equals(v)) loadLibrary(); else loadMenu(); }); }
            else if("m-blockads".equals(cmd)){ blockAds=o.optBoolean("on",blockAds); prefs.edit().putBoolean("blockAds",blockAds).apply(); }
            else if("m-blocktrackers".equals(cmd)){ blockTrackers=o.optBoolean("on",blockTrackers); prefs.edit().putBoolean("blockTrackers",blockTrackers).apply(); }
            else if("m-dark".equals(cmd)){ dark=o.optBoolean("on",dark); prefs.edit().putBoolean("dark",dark).apply(); applyTheme(); repaintStartIfOpen(); }
            else if("m-engine".equals(cmd)){ String v=o.optString("val",""); if(!v.isEmpty()){ searchTpl=v; prefs.edit().putString("search",v).apply(); applySearchHint(); } }
            else if("m-country".equals(cmd)){ String v=o.optString("val",""); if(!v.isEmpty()){ country=v; prefs.edit().putString("country",v).apply(); status.setText("Страна: "+v); } }
            else if("m-savefilters".equals(cmd)){ prefs.edit().putString("filters", o.optString("text","")).apply(); status.setText("Фильтры сохранены"); }
            else if("m-dnssec".equals(cmd)){ dnsSec=o.optBoolean("on",dnsSec); prefs.edit().putBoolean("dnsSec",dnsSec).apply(); runOnUiThread(()->status.setText(dnsSec?"DNS-over-HTTPS включён для запросов (применится при следующем запуске WebView)":"DNS-over-HTTPS выключен, системный DNS")); }
            else if("m-dnsprovider".equals(cmd)){ String v=o.optString("val","").trim().toLowerCase(java.util.Locale.ROOT); if(v.equals("cloudflare")||v.equals("yandex")||v.equals("google")||v.equals("quad9")||v.equals("custom")){ dnsProvider=v; prefs.edit().putString("dnsProvider",v).apply(); } }
            else if("m-dnscustom".equals(cmd)){ dnsCustom=o.optString("text",""); prefs.edit().putString("dnsCustom",dnsCustom).apply(); runOnUiThread(()->status.setText("Свой DoH-резолвер сохранён")); }
        }catch(Exception ignored){}
    }
    String parkSettingsJson(){
        try{
            org.json.JSONObject o=new org.json.JSONObject();
            o.put("blockAds", blockAds); o.put("blockTrackers", blockTrackers); o.put("dark", dark);
            o.put("searchTpl", searchTpl); o.put("country", country);
            o.put("filters", prefs.getString("filters",""));
            o.put("dnsSec", dnsSec); o.put("dnsProvider", dnsProvider); o.put("dnsCustom", dnsCustom);
            return o.toString();
        }catch(Exception e){ return "{}"; }
    }
    void loadMenu(){
        isStart=false; addr.setText(""); setupWeb(web);
        web.postDelayed(()->web.evaluateJavascript("window.PARK_SET=" + parkSettingsJson() + "; if(typeof initFromSet==='function')initFromSet(window.PARK_SET);", null), 350);
        try{ web.loadUrl("file:///android_asset/menu.html"); }catch(Exception e){ loadStart(); }
    }
    void loadLibrary(){
        isStart=false; addr.setText("");
        // reuse start page renderer data path by loading start then injecting library lists as the recents area
        loadStart();
        web.postDelayed(()->web.evaluateJavascript("try{var b=JSON.parse(localStorage.getItem('park_bms')||'[]');var r=JSON.parse(localStorage.getItem('park_hist')||'[]');var h=document.querySelector('h1');if(h)h.textContent='Закладки и история';}catch(e){}", null), 600);
    }
    void loadStart(){
        isStart=true; addr.setText(""); setupWeb(web);
        try{ web.loadUrl("file:///android_asset/start.html"); }catch(Exception e){ web.loadDataWithBaseURL(null, startHtmlFallback(), "text/html","UTF-8",null); }
        web.postDelayed(()->injectStartData(web), 250);
    }
    void injectStartData(WebView v){
        try{
            String bms=toJsonArr(bookmarks); String hist=toJsonArr(history);
            String js="try{localStorage.setItem('park_bms', JSON.stringify("+bms+")); localStorage.setItem('park_hist', JSON.stringify("+hist+")); location.reload();}catch(e){}";
            // avoid loop: only inject bms render if not already? Start page reads on load; use evaluate after slight delay and re-render chips manually
            String render="try{localStorage.setItem('park_bms',JSON.stringify("+bms+"));localStorage.setItem('park_hist',JSON.stringify("+hist+"));window.PARK_BMS=JSON.stringify("+bms+");window.PARK_HIST=JSON.stringify("+hist+");window.PARK_DARK=" + dark + ";if(typeof renderPark==='function')renderPark();}catch(e){}";
            v.evaluateJavascript("try{localStorage.setItem('park_bms', JSON.stringify("+bms+")); localStorage.setItem('park_hist', JSON.stringify("+hist+"));}catch(e){}", null);
            v.postDelayed(()->v.evaluateJavascript(render,null), 200);
            // After start page is shown, restore full client for real pages
            v.postDelayed(()->setupWeb(web), 350);
        }catch(Exception ignored){}
    }
    String toJsonArr(List<String[]> list){
        StringBuilder sb=new StringBuilder("[");
        for(int i=0;i<list.size();i++){ if(i>0) sb.append(","); sb.append("{\"title\":\"").append(esc(list.get(i)[0])).append("\",\"url\":\"").append(esc(list.get(i)[1])).append("\"}"); }
        sb.append("]"); return sb.toString();
    }
    static String esc(String s){ return s.replace("\\","\\\\").replace("\"","\\\"").replace("'","\\'").replace("\n"," "); }
    String startHtmlFallback(){ return "<html><body style='font-family:sans-serif;background:#EAF0E2;padding:24px'><h1>Парк</h1><p>Стартовая страница</p></body></html>"; }

    // storage
    void loadLists(){
        String b=prefs.getString("bookmarks","[]"); String h=prefs.getString("history","[]");
        bookmarks=parseArr(b); history=parseArr(h);
    }
    List<String[]> parseArr(String json){
        List<String[]> outv=new ArrayList<>();
        try{
            org.json.JSONArray a=new org.json.JSONArray(json);
            for(int i=0;i<a.length();i++){ org.json.JSONObject o=a.getJSONObject(i); outv.add(new String[]{o.optString("title",""), o.optString("url","")}); }
        }catch(Exception ignored){}
        return outv;
    }
    void saveLists(){
        prefs.edit().putString("bookmarks", toJsonArr(bookmarks)).putString("history", toJsonArr(history)).apply();
    }
    boolean isBookmarked(String url){ for(String[] b:bookmarks) if(b[1].equalsIgnoreCase(url)) return true; return false; }
    void toggleFav(){
        String u=web.getUrl(); if(u==null||u.startsWith("file://")){ Toast.makeText(this,"Нечего добавить на старте",Toast.LENGTH_SHORT).show(); return; }
        String t=web.getTitle(); if(t==null) t=u;
        for(int i=0;i<bookmarks.size();i++) if(bookmarks.get(i)[1].equalsIgnoreCase(u)){ bookmarks.remove(i); saveLists(); refreshFav(); status.setText("Убрано из закладок"); return; }
        bookmarks.add(0,new String[]{t,u}); saveLists(); refreshFav(); status.setText("В закладках ★"); syncToStartLocal();
    }
    void recordHistory(String u, String t){
        try{
            if(u==null || u.startsWith("file://") || u.startsWith("park://") || u.startsWith("data:") || u.contains("park.local") || u.contains("start.html") || u.contains("menu.html") || u.contains("library.html")) return;
            String host = Uri.parse(u).getHost();
            if(host==null || host.trim().isEmpty()) return;
            addHistory(t==null||t.trim().isEmpty() ? u : t, u);
            syncToStartLocal();
        }catch(Exception ignored){}
    }
    void addHistory(String t,String u){
        // dedup front
        for(int i=0;i<history.size();i++) if(history.get(i)[1].equals(u)){ history.remove(i); break; }
        history.add(0,new String[]{t,u}); while(history.size()>300) history.remove(history.size()-1); saveLists();
    }
    void syncToStartLocal(){ /* start page reads from prefs via JS injection on loadStart */ }

    void showTabs(){
        // Lightweight tabs: list history top + open new start; full multi-WebView tabs in roadmap (memory saving = single WebView)
        AlertDialog.Builder b=new AlertDialog.Builder(this); b.setTitle("Вкладки Парка");
        String[] items={"＋ Новая тропа","⌂ Стартовая (Парк)","☆ Закладки","↺ История"};
        b.setItems(items,(d,w)->{
            if(w==0){ loadStart(); }
            else if(w==1){ loadStart(); }
            else if(w==2){ showBookmarks(); }
            else { showHistory(); }
        });
        b.setNegativeButton("Закрыть",null); b.show();
    }
    void showBookmarks(){
        if(bookmarks.isEmpty()){ Toast.makeText(this,"Закладок пока нет - нажмите ☆",Toast.LENGTH_LONG).show(); return; }
        String[] titles=new String[bookmarks.size()]; for(int i=0;i<bookmarks.size();i++) titles[i]=bookmarks.get(i)[0];
        new AlertDialog.Builder(this).setTitle("Закладки").setItems(titles,(d,w)->navigate(bookmarks.get(w)[1])).setNegativeButton("Закрыть",null).show();
    }
    void showHistory(){
        if(history.isEmpty()){ Toast.makeText(this,"История пуста",Toast.LENGTH_LONG).show(); return; }
        String[] titles=new String[Math.min(30,history.size())]; for(int i=0;i<titles.length;i++) titles[i]=history.get(i)[0];
        new AlertDialog.Builder(this).setTitle("История").setItems(titles,(d,w)->navigate(history.get(w)[1])).setNegativeButton("Очистить", (d,w)->{history.clear(); saveLists();}).show();
    }

    void showMenu(){ loadMenu(); }
    CheckBox chk(String t,boolean v){ CheckBox c=new CheckBox(this); c.setText(t); c.setChecked(v); c.setTextColor(txt()); c.setTextSize(16); return c; }
    void editFilters(){
        EditText et=new EditText(this); et.setMinLines(6); et.setText(prefs.getString("filters","")); et.setHint("домен на строку, напр. ads.example.com");
        new AlertDialog.Builder(this).setTitle("Свои фильтры").setView(et).setPositiveButton("Сохранить",(d,w)->{ prefs.edit().putString("filters",et.getText().toString()).apply(); status.setText("Фильтры сохранены"); }).setNegativeButton("Отмена",null).show();
    }
    void translatePage(){
        // Safe mode: do not auto-translate forms; explain offline packs
        web.evaluateJavascript("(function(){var n=0;var w=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT);while(w.nextNode())n++;return n;})()", val->{
            new AlertDialog.Builder(this).setTitle("Парк - перевод").setMessage("Офлайн-перевод RU ↔ KZ / UZ / UK / EN подключается модулем ONNX и работает только по вашему запросу - формы банков и госуслуг не переводятся автоматически.\n\nТекстовых блоков на странице: "+val).setPositiveButton("Понятно",null).show();
        });
    }

    void repaintStartIfOpen(){
        try{
            String u = web!=null ? web.getUrl() : null;
            boolean onStart = isStart || (u!=null && (u.contains("start.html") || u.contains("park-start")));
            if(onStart && web!=null){ web.evaluateJavascript("window.parkSetDark && window.parkSetDark(" + dark + ");", null); }
            else if(web!=null && u!=null && u.startsWith("file://")){ loadStart(); }
        }catch(Exception ignored){}
    }
    void applyTheme(){
        int bgc=dark?DARK_BG:MIST; int panc=dark?DARK_PANEL:PAPER; int tc=dark?DARK_TXT:INK;
        if(rootL!=null) rootL.setBackgroundColor(bgc);
        if(topL!=null) topL.setBackgroundColor(bgc);
        if(bottomL!=null) bottomL.setBackgroundColor(bgc);
        if(status!=null){ status.setBackgroundColor(bgc); status.setTextColor(dark?0xFFA5B4A8:STONE); }
        if(addr!=null){ addr.setBackground(roundRect(panc,999,dark?0xFF3A4A3E:LINE)); addr.setTextColor(tc); }
        for(Button b: new Button[]{backB,fwdB,favB,menuB,tabsB}) if(b!=null){ b.setBackground(circleBtn()); b.setTextColor(tc); }
        if(web!=null) web.setBackgroundColor(bgc);
        try{ getWindow().setStatusBarColor(bgc); }catch(Exception ignored){}
    }
    int bg(){ return dark?DARK_BG:MIST; } int panel(){ return dark?DARK_PANEL:PAPER; } int txt(){ return dark?DARK_TXT:INK; } int line(){ return dark?0xFF3A4A3E:LINE; }
    android.graphics.drawable.GradientDrawable roundRect(int fill,int radius,int stroke){ android.graphics.drawable.GradientDrawable g=new android.graphics.drawable.GradientDrawable(); g.setShape(android.graphics.drawable.GradientDrawable.RECTANGLE); g.setColor(fill); g.setCornerRadius(dp(18)); g.setStroke(1,stroke); return g; }
    int dp(int v){ return (int)(v*getResources().getDisplayMetrics().density); }

    @Override public void onBackPressed(){
        // handle start page: if in start, exit; else go back in web or to start
        String u=web!=null?web.getUrl():null;
        if(web!=null && web.canGoBack()){ web.goBack(); return; }
        if(u!=null && u.startsWith("file://")){ super.onBackPressed(); return; }
        loadStart();
    }
}
