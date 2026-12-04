/*
 * Waiting screen for a sleeping database.
 *
 * The Azure SQL serverless database pauses after an hour without use, and API calls fail while it resumes
 * (up to about a minute). This script wraps window.fetch for same-origin /api calls. When a call fails with a
 * server error or cannot connect, it checks whether the database answers (GET /api/projects). If it does not,
 * it shows a waiting card, keeps checking, and repeats the original call once the database is back, so the
 * page carries on by itself. A server error while the database answers is a real error and is passed on.
 *
 * A plain script loaded before the app bundle, so it works with any build of the app.
 */
(function () {
  'use strict'
  if (!window.fetch || window.__pmDbWait) return
  window.__pmDbWait = true

  var nativeFetch = window.fetch.bind(window)
  var PROBE = '/api/projects' // cheap read that needs the database
  var SHOW_AFTER_MS = 1500 // a real error is confirmed faster than this, so the card does not flash
  var RETRY_EVERY_MS = 3000
  var GIVE_UP_AFTER_MS = 4 * 60 * 1000
  var pending = null // one shared wait for all calls that fail at the same time

  function isApi(input) {
    try {
      var raw = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url
      var url = new URL(raw, location.href)
      return url.origin === location.origin && url.pathname.indexOf('/api/') === 0
    } catch (e) {
      return false
    }
  }

  function isServerError(res) {
    return !res || res.status === 500 || (res.status >= 502 && res.status <= 504)
  }

  function databaseAnswers() {
    return nativeFetch(PROBE, { cache: 'no-store', credentials: 'same-origin' }).then(
      function (res) { return !isServerError(res) },
      function () { return false },
    )
  }

  function sleep(ms) {
    return new Promise(function (resolve) { setTimeout(resolve, ms) })
  }

  /** Resolves 'up' when the database answered straight away, 'back' after it woke up, 'timeout' otherwise. */
  function waitForDatabase() {
    if (pending) return pending
    var started = Date.now()
    var showTimer = setTimeout(function () { card.show(started) }, SHOW_AFTER_MS)
    pending = (async function () {
      var result = 'timeout'
      for (var attempt = 0; Date.now() - started < GIVE_UP_AFTER_MS; attempt++) {
        if (await databaseAnswers()) {
          result = attempt === 0 ? 'up' : 'back'
          break
        }
        await sleep(RETRY_EVERY_MS)
      }
      clearTimeout(showTimer)
      if (result === 'timeout') card.fail()
      else card.hide()
      pending = null
      return result
    })()
    return pending
  }

  window.fetch = async function (input, init) {
    if (!isApi(input)) return nativeFetch(input, init)
    var method = String((init && init.method) || (input instanceof Request ? input.method : 'GET')).toUpperCase()
    var again = input instanceof Request ? input.clone() : input
    var res, error
    try {
      res = await nativeFetch(input, init)
    } catch (e) {
      if (e && e.name === 'AbortError') throw e
      error = e
    }
    if (!error && !isServerError(res)) return res

    var outcome = await waitForDatabase()
    // After the database woke up, repeat the call: it failed before reaching the data. When the database was
    // up all along, repeat only reads (harmless); a failed write is a real error and goes back to the app.
    if (outcome === 'back' || (outcome === 'up' && (method === 'GET' || method === 'HEAD'))) {
      return nativeFetch(again, init)
    }
    if (error) throw error
    return res
  }

  var CSS =
    '.pm-dbwait{position:fixed;inset:0;z-index:2147483000;display:flex;align-items:center;justify-content:center;' +
    'padding:16px;background:rgb(13 17 23/.38);-webkit-backdrop-filter:blur(2px);backdrop-filter:blur(2px);' +
    "font-family:'Instrument Sans',system-ui,-apple-system,'Segoe UI',sans-serif}" +
    '.pm-dbwait-card{box-sizing:border-box;width:100%;max-width:420px;padding:28px 28px 24px;text-align:center;' +
    'background:var(--surface,#fff);color:var(--fg,#111823);border:1px solid var(--line,#dfe4ec);border-radius:14px;' +
    'box-shadow:var(--shadow-lg,0 12px 32px -8px rgb(16 24 40/.18))}' +
    '.pm-dbwait-spin{width:30px;height:30px;margin:0 auto 16px;border-radius:50%;border:3px solid var(--track,#e3e8ef);' +
    'border-top-color:var(--amber,#b9760b);animation:pm-dbwait-spin .9s linear infinite}' +
    '.pm-dbwait h2{margin:0 0 8px;font-size:18px;font-weight:600;line-height:1.3}' +
    '.pm-dbwait-text{margin:0;font-size:14px;line-height:1.55;color:var(--muted,#586373)}' +
    ".pm-dbwait-time{margin:14px 0 0;font-family:'JetBrains Mono',ui-monospace,monospace;font-size:12.5px;" +
    'color:var(--faint,#8b95a3);font-variant-numeric:tabular-nums}' +
    '.pm-dbwait button{margin-top:18px;padding:8px 16px;font:inherit;font-size:14px;font-weight:600;cursor:pointer;' +
    'color:var(--ink-fg,#f5f7fa);background:var(--ink,#14202e);border:0;border-radius:8px}' +
    '.pm-dbwait[data-state=fail] .pm-dbwait-spin{display:none}' +
    '@keyframes pm-dbwait-spin{to{transform:rotate(360deg)}}' +
    '@media (prefers-reduced-motion:reduce){.pm-dbwait-spin{animation-duration:2.4s}}'

  var card = (function () {
    var root, ticker

    function el(selector) { return root.querySelector(selector) }

    function build() {
      if (root) return
      if (!document.getElementById('pm-dbwait-css')) {
        var style = document.createElement('style')
        style.id = 'pm-dbwait-css'
        style.textContent = CSS
        document.head.appendChild(style)
      }
      root = document.createElement('div')
      root.className = 'pm-dbwait'
      root.setAttribute('role', 'status')
      root.setAttribute('aria-live', 'polite')
      root.innerHTML =
        '<div class="pm-dbwait-card"><div class="pm-dbwait-spin" aria-hidden="true"></div><h2></h2>' +
        '<p class="pm-dbwait-text"></p><p class="pm-dbwait-time"></p>' +
        '<button type="button" hidden>Reload page</button></div>'
      el('button').addEventListener('click', function () { location.reload() })
      document.body.appendChild(root)
    }

    function show(started) {
      build()
      root.removeAttribute('data-state')
      el('h2').textContent = 'Waking up the database'
      el('.pm-dbwait-text').textContent =
        'To save costs, the database goes to sleep after an hour without use. Starting it again takes up to a ' +
        "minute. You don't need to do anything: the page carries on by itself."
      el('button').hidden = true
      var tick = function () {
        var s = Math.floor((Date.now() - started) / 1000)
        el('.pm-dbwait-time').textContent = 'Waiting ' + Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0')
      }
      tick()
      clearInterval(ticker)
      ticker = setInterval(tick, 1000)
    }

    function hide() {
      clearInterval(ticker)
      if (root) root.remove()
      root = null
    }

    function fail() {
      clearInterval(ticker)
      build()
      root.setAttribute('data-state', 'fail')
      el('h2').textContent = 'This is taking longer than usual'
      el('.pm-dbwait-text').textContent =
        'The database has not answered for 4 minutes. Please reload the page in a minute or two.'
      el('.pm-dbwait-time').textContent = ''
      el('button').hidden = false
    }

    return { show: show, hide: hide, fail: fail }
  })()
})()
