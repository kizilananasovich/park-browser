// Park media watcher v3: persistent has-media state, video/music split,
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
      try{ btns=Array.prototype.slice.call((root||document).querySelectorAll('button,[role="button"]')); }catch(e){ return; }
      for(var i=0;i<btns.length;i++){
        var b=btns[i], s=btnText(b);
        if(!next && (s.indexOf('skipnext')>=0||s.indexOf('skip to next')>=0||s.indexOf('next track')>=0||s.indexOf('skip next')>=0||s.indexOf('nexttrack')>=0)) next=b;
        if(!prev && (s.indexOf('skipprev')>=0||s.indexOf('skip to previous')>=0||s.indexOf('previous track')>=0||s.indexOf('skip previous')>=0||s.indexOf('previoustrack')>=0)) prev=b;
        if(!play && (s.indexOf('play current')>=0||s.indexOf('aria-label="play"')>=0||s.indexOf('pause')>=0)) play=b;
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
      var btns=document.querySelectorAll('button,[role="button"]');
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
    // aria flips "Play current" <-> "Pause current". A .playing tile is a second vote.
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
})();
