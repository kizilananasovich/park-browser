// Park notification host shim: site Notification() / showNotification() go to the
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
})();
