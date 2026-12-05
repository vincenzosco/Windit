using System;
using System.Collections.Generic;
using Windit.Json;

namespace Windit.Net
{
    /// <summary>
    /// Drives reddit's web login inside the in-app WebKit view.
    ///
    /// How it works (discovered from reddit's own login page):
    /// 1. a light page on www.reddit.com gives the engine a real reddit origin;
    /// 2. two shreddit calls seed the session and the csrf_token cookie;
    /// 3. the real reCAPTCHA Enterprise widget runs as JS and issues a token
    ///    bound to that page (bare HTTP token exchanges are refused by reddit
    ///    with "INVALID" - the widget must actually execute);
    /// 4. the login goes to /svc/shreddit/account/login as a form POST with the
    ///    widget token and the csrf token;
    /// 5. a successful reply sets the reddit_session cookie, which is swapped
    ///    for an API access token at /auth/v2/oauth/access-token/session using
    ///    the Android app's public client id (no app registration needed).
    ///
    /// The page reports back through window.__winditResult (a JSON string),
    /// polled by the caller with WebKitView.RunScript.
    /// </summary>
    public static class WebLoginEngine
    {
        /// <summary>Light HTML page on reddit.com: real origin, tiny payload.</summary>
        public const string EntryUrl = "https://www.reddit.com/windit-login-page";

        /// <summary>reddit's own web login site key (public by design).</summary>
        private const string SiteKey = "6LfirrMoAAAAAHZOipvza4kpp_VtTwLNuXVwURNQ";

        /// <summary>The action reddit's login page signs its tokens with.</summary>
        private const string LoginAction = "v1/web/login_with_password";

        /// <summary>Base64("ohXpoqrZYub1kg:") - the Android app's public client
        /// id, accepted by the token exchange as client authentication.</summary>
        private const string ClientBasic = "b2hYcG9xclpZdWIxa2c6";

        /// <summary>Scopes the app asks the API token for (same set the
        /// Android app uses).</summary>
        private const string Scopes =
            "identity read edit vote save subscribe report mysubwindits history submit";

        /// <summary>JS evaluated once after the entry page loads: builds the
        /// login form, seeds the session cookies, loads the real widget.</summary>
        public static string BuildBootstrapScript()
        {
            return
                "(function () {" +
                "  if (window.__winditBoot) { return 'ok'; }" +
                "  window.__winditBoot = true;" +
                "  window.__winditResult = '';" +
                "  window.__winditReady = false;" +
                "  try {" +
                "    document.body.innerHTML =" +
                "      '<div style=\"font-family:sans-serif;padding:24px;\">" +
                "       <h2 style=\"margin:0 0 4px;\">Windit</h2>" +
                "       <div id=\"windit_status\" style=\"margin:0 0 16px;color:#666;\">…</div>" +
                "       <input id=\"windit_user\" type=\"text\" placeholder=\"username\"" +
                "         style=\"display:block;width:92%;margin:8px 0;padding:8px;\"" +
                "         autocomplete=\"username\">" +
                "       <input id=\"windit_pass\" type=\"password\" placeholder=\"password\"" +
                "         style=\"display:block;width:92%;margin:8px 0;padding:8px;\"" +
                "         autocomplete=\"current-password\">" +
                "       <button id=\"windit_go\" type=\"button\" style=\"padding:10px 20px;\"" +
                "         onclick=\"window.__winditLogin()\">Log in</button>" +
                "       </div>';" +
                "  } catch (e) {}" +
                "  function status(t) {" +
                "    var el = document.getElementById('windit_status');" +
                "    if (el) { el.textContent = t; }" +
                "  }" +
                "  window.__winditStatus = status;" +
                "  function setVal(input, v) {" +
                "    input.value = v;" +
                "    input.dispatchEvent(new Event('input', { bubbles: true }));" +
                "    input.dispatchEvent(new Event('change', { bubbles: true }));" +
                "    input.dispatchEvent(new KeyboardEvent('keyup', { bubbles: true }));" +
                "  }" +
                "  window.__winditSet = function (u, p) {" +
                "    setVal(document.getElementById('windit_user'), u);" +
                "    setVal(document.getElementById('windit_pass'), p);" +
                "  };" +
                "  function cookie(name) {" +
                "    var parts = (document.cookie || '').split(';');" +
                "    for (var i = 0; i < parts.length; i++) {" +
                "      var kv = parts[i].replace(/^\\s+/, '').split('=');" +
                "      if (kv[0] === name) { return decodeURIComponent(kv[1] || ''); }" +
                "    }" +
                "    return '';" +
                "  }" +
                "  function xhr(method, url, body, contentType, headers, done) {" +
                "    var r = new XMLHttpRequest();" +
                "    r.open(method, url, true);" +
                "    if (contentType) { r.setRequestHeader('Content-Type', contentType); }" +
                "    if (headers) {" +
                "      for (var k in headers) {" +
                "        if (headers.hasOwnProperty(k)) { r.setRequestHeader(k, headers[k]); }" +
                "      }" +
                "    }" +
                "    r.onreadystatechange = function () {" +
                "      if (r.readyState === 4) { done(r.status, r.responseText || ''); }" +
                "    };" +
                "    r.send(body || null);" +
                "  }" +
                "  function finish(obj) {" +
                "    window.__winditResult = JSON.stringify(obj);" +
                "    var go = document.getElementById('windit_go');" +
                "    if (go) { go.disabled = false; }" +
                "  }" +
                "  window.__winditFinish = finish;" +
                "  window.__winditLogin = function () {" +
                "    var u = document.getElementById('windit_user').value;" +
                "    var p = document.getElementById('windit_pass').value;" +
                "    if (!u || !p) { finish({ ok: false, error: 'missing' }); return; }" +
                "    var go = document.getElementById('windit_go');" +
                "    if (go) { go.disabled = true; }" +
                "    status('…');" +
                "    var tries = 0;" +
                "    (function waitReady() {" +
                "    if (window.grecaptcha && window.grecaptcha.enterprise) {" +
                "    window.grecaptcha.enterprise.ready(function () {" +
                "      window.grecaptcha.enterprise.execute('" + SiteKey + "'," +
                "        { action: '" + LoginAction + "' }).then(function (tok) {" +
                "        var body =" +
                "          'username=' + encodeURIComponent(u) +" +
                "          '&password=' + encodeURIComponent(p) +" +
                "          '&recaptcha_token=' + encodeURIComponent(tok) +" +
                "          '&recaptcha_use_checkbox=false' +" +
                "          '&recaptcha_action=' + encodeURIComponent('" + LoginAction + "') +" +
                "          '&csrf_token=' + encodeURIComponent(cookie('csrf_token'));" +
                "        xhr('POST', '/svc/shreddit/account/login', body," +
                "          'application/x-www-form-urlencoded', null," +
                "          function (status1, text1) {" +
                "            if (/name=\"password\"/.test(text1)) {" +
                "              finish({ ok: false, error: 'credentials' }); return;" +
                "            }" +
                "            if (/faceplate-alert/.test(text1)) {" +
                "              var m = text1.match(/message=\"([^\"]*)\"/);" +
                "              finish({ ok: false, error: m ? m[1] : 'rejected' }); return;" +
                "            }" +
                "            if (status1 !== 200) {" +
                "              finish({ ok: false, error: 'http' + status1 }); return;" +
                "            }" +
                "            // The reply set the reddit_session cookie: swap it for" +
                "            // an API access token like the official app does." +
                "            xhr('POST', '/auth/v2/oauth/access-token/session'," +
                "              JSON.stringify({ scopes: '" + Scopes + "'.split(' ') })," +
                "              'application/json'," +
                "              { 'Authorization': 'Basic " + ClientBasic + "' }," +
                "              function (status2, text2) {" +
                "                var token = '';" +
                "                var expires = 3600;" +
                "                try {" +
                "                  var j = JSON.parse(text2);" +
                "                  token = j.access_token || j.token || '';" +
                "                  expires = parseInt(j.expires_in || j.expiresIn || '3600', 10);" +
                "                } catch (e) {}" +
                "                if (!token) {" +
                "                  finish({ ok: false, error: 'token' }); return;" +
                "                }" +
                "                xhr('GET', '/api/me.json', null, null, null," +
                "                  function (status3, text3) {" +
                "                    var user = u;" +
                "                    try {" +
                "                      var me = JSON.parse(text3);" +
                "                      user = (me.data && me.data.name) || u;" +
                "                    } catch (e) {}" +
                "                    finish({ ok: true, token: token," +
                "                      expires: expires, user: user });" +
                "                  });" +
                "              });" +
                "          });" +
                "    }, function () { finish({ ok: false, error: 'captcha' }); });" +
                "    return;" +
                "    }" +
                "    if (++tries > 80) { finish({ ok: false, error: 'captcha_load' }); return; }" +
                "    setTimeout(waitReady, 500);" +
                "    })();" +
                "  };" +
                "  // Seed the session: the two shreddit calls below are what the" +
                "  // login page runs first; one of them hands out the csrf_token" +
                "  // cookie the login form requires." +
                "  xhr('GET', '/svc/shreddit/data-protection-consent', null, null, null," +
                "    function () {" +
                "      var sid = Math.random().toString(36).slice(2);" +
                "      xhr('GET', '/svc/shreddit/update-recaptcha?k=' +" +
                "        encodeURIComponent(btoa('login|initial|' + sid)), null, null, null," +
                "        function () {" +
                "          var s = document.createElement('script');" +
                "          s.src = 'https://www.google.com/recaptcha/enterprise.js?render=" + SiteKey + "';" +
                "          s.onload = function () {" +
                "            window.__winditReady = true;" +
                "            status('ready');" +
                "          };" +
                "          s.onerror = function () {" +
                "            finish({ ok: false, error: 'captcha_load' });" +
                "          };" +
                "          document.head.appendChild(s);" +
                "        });" +
                "    });" +
                "  return 'ok';" +
                "})();";
        }

        /// <summary>JS that fills the page form with the credentials the user
        /// typed into the app and starts the login. The widget sees the very
        /// same input events a person typing in the page would produce.</summary>
        public static string BuildSubmitScript(string username, string password)
        {
            return
                "(function () {" +
                "  window.__winditSet(" + JsonString(username ?? "") + ", " +
                    JsonString(password ?? "") + ");" +
                "  window.__winditLogin();" +
                "  return 'ok';" +
                "})();";
        }

        /// <summary>Result of a web login attempt, parsed from the page.</summary>
        public sealed class Result
        {
            public bool Ok { get; set; }
            public string Error { get; set; }
            public string Token { get; set; }
            public int Expires { get; set; }
            public string Username { get; set; }
        }

        /// <summary>Parses the window.__winditResult JSON reported by the page.
        /// Returns null when the text is not a complete result yet.</summary>
        public static Result ParseResult(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }
            try
            {
                object parsed = MiniJson.Parse(json);
                var map = parsed as Dictionary<string, object>;
                if (map == null)
                {
                    return null;
                }
                object ok;
                map.TryGetValue("ok", out ok);
                if (!(ok is bool))
                {
                    return null;
                }
                var result = new Result();
                result.Ok = (bool)ok;
                object value;
                if (map.TryGetValue("error", out value))
                {
                    result.Error = value as string;
                }
                if (map.TryGetValue("token", out value))
                {
                    result.Token = value as string;
                }
                if (map.TryGetValue("user", out value))
                {
                    result.Username = value as string;
                }
                if (map.TryGetValue("expires", out value) && value != null)
                {
                    try
                    {
                        result.Expires = Convert.ToInt32(value);
                    }
                    catch (Exception)
                    {
                        result.Expires = 3600;
                    }
                }
                return result;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Escapes a string for embedding in a JS single-expression
        /// argument list (JSON string literal syntax is valid JS).</summary>
        private static string JsonString(string value)
        {
            var sb = new System.Text.StringBuilder("\"");
            foreach (char c in value ?? "")
            {
                if (c == '"' || c == '\\')
                {
                    sb.Append('\\').Append(c);
                }
                else if (c < 0x20)
                {
                    sb.Append("\\u").Append(((int)c).ToString("x4"));
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.Append('"').ToString();
        }
    }
}