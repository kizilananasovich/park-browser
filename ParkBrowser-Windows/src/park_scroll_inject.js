// Park overlay scrollbar: thin floating pill on the right edge of the PAGE viewport.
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
})();
