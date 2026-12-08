// The theme of the viewers (test, promo, effect, game assets): Auto (the system's) / Light / Dark, kept in localStorage
// (shared by the pages opened from files). Load it in <head>, before the style sheet is drawn: it sets
// <html data-theme="light|dark"> at once (no flash), then adds the theme button after the viewers switch of the header.
// The style sheets put their dark colours under :root[data-theme="dark"].
(function () {
  var KEY = 'viewerTheme';
  var ORDER = ['auto', 'light', 'dark'];
  var LABEL = { auto: '◐ Auto', light: '☀ Light', dark: '☾ Dark' };
  var mq = window.matchMedia ? window.matchMedia('(prefers-color-scheme: dark)') : null;
  function pref() { try { return localStorage.getItem(KEY) || 'auto'; } catch (e) { return 'auto'; } }
  function apply() {
    var p = pref();
    var dark = p === 'dark' || (p === 'auto' && !!(mq && mq.matches));
    document.documentElement.setAttribute('data-theme', dark ? 'dark' : 'light');
    var b = document.getElementById('themeBtn');
    if (b) { b.textContent = LABEL[p] || LABEL.auto; b.title = 'Theme: ' + p + ' (click: auto / light / dark)'; }
  }
  apply();
  if (mq) { if (mq.addEventListener) mq.addEventListener('change', apply); else if (mq.addListener) mq.addListener(apply); }
  window.addEventListener('storage', function (e) { if (e.key === KEY) apply(); });
  function addButton() {
    if (document.getElementById('themeBtn')) return;
    var st = document.createElement('style');
    st.textContent = '.theme-btn{border:1px solid var(--line);background:var(--panel);color:var(--text);border-radius:999px;padding:4px 12px;font-size:12px;cursor:pointer;white-space:nowrap;margin-left:8px}.theme-btn:hover{border-color:var(--muted)}';
    document.head.appendChild(st);
    var b = document.createElement('button');
    b.id = 'themeBtn';
    b.type = 'button';
    b.className = 'theme-btn';
    b.onclick = function () {
      var p = ORDER[(ORDER.indexOf(pref()) + 1) % ORDER.length];
      try { localStorage.setItem(KEY, p); } catch (e) { }
      apply();
    };
    var nav = document.querySelector('nav.viewers');
    var head = document.querySelector('header');
    if (nav) nav.parentNode.insertBefore(b, nav.nextSibling); else if (head) head.appendChild(b); else document.body.insertBefore(b, document.body.firstChild);
    apply();
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', addButton); else addButton();
})();
