using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windit.Logging;

namespace Windit.Net
{
    /// <summary>
    /// Obtains reCAPTCHA Enterprise tokens exactly the way reddit's own login
    /// page does. The auth endpoint refuses a password attempt without a valid
    /// token, so this class runs the invisible widget protocol (anchor page +
    /// reload POST) directly over HTTP, with no browser involved.
    ///
    /// The site key is reddit's own web key, read from the official login page
    /// (www.reddit.com/login/ loads
    /// https://www.google.com/recaptcha/enterprise.js?render=&lt;key&gt;). It is a
    /// public client key by design: reCAPTCHA keys are meant to ship inside
    /// clients.
    /// </summary>
    public static class Recaptcha
    {
        private const string SiteKey = "6LfirrMoAAAAAHZOipvza4kpp_VtTwLNuXVwURNQ";

        /// <summary>The "origin" parameter is the base64 of the site origin
        /// with '=' padding swapped for '.', exactly as the widget builds it.</summary>
        private const string Origin = "https://www.reddit.com:443";

        /// <summary>Cached widget build id from the enterprise.js payload.</summary>
        private static string _version;

        /// <summary>Returns a fresh token for the given action ("login"), or
        /// null when the captcha service refuses to issue one. Never throws.</summary>
        public static async Task<string> GetTokenAsync(string action)
        {
            try
            {
                if (string.IsNullOrEmpty(_version))
                {
                    HttpResult script = await HttpService.GetAsync(
                        "https://www.google.com/recaptcha/enterprise.js?render=" + SiteKey, null);
                    Match v = Regex.Match(script.Body ?? "", "releases/([0-9A-Za-z_-]+)/");
                    if (!v.Success)
                    {
                        AppLog.W("auth", "recaptcha_version_missing", "widget build id not found");
                        return null;
                    }
                    _version = v.Groups[1].Value;
                }

                // UTF-8 is a superset of ASCII, so the bytes match what the
                // widget builds for the ASCII origin string.
                string co = Convert.ToBase64String(
                    System.Text.Encoding.UTF8.GetBytes(Origin)).Replace('=', '.');

                // step 1: the hidden anchor page hands out the challenge token
                string anchorUrl =
                    "https://www.google.com/recaptcha/enterprise/anchor?ar=1&k=" + SiteKey +
                    "&co=" + Uri.EscapeDataString(co) +
                    "&hl=en&v=" + _version +
                    "&size=invisible&cb=" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
                HttpResult anchor = await HttpService.GetAsync(anchorUrl, null);
                Match challenge = Regex.Match(anchor.Body ?? "", "recaptcha-token\" value=\"([^\"]+)\"");
                if (!challenge.Success)
                {
                    AppLog.W("auth", "recaptcha_anchor_failed", "no challenge token in anchor page");
                    return null;
                }

                // step 2: exchange the challenge for the token to submit
                string form =
                    "v=" + _version +
                    "&reason=q&c=" + Uri.EscapeDataString(challenge.Groups[1].Value) +
                    "&k=" + SiteKey +
                    "&co=" + Uri.EscapeDataString(co) +
                    "&hl=en&size=invisible&sa=" + Uri.EscapeDataString(
                        string.IsNullOrEmpty(action) ? "login" : action);
                HttpResult reload = await HttpService.PostFormAsync(
                    "https://www.google.com/recaptcha/enterprise/reload?k=" + SiteKey, form, null);
                Match token = Regex.Match(reload.Body ?? "", "\"rresp\",\"([^\"]+)\"");
                if (!token.Success)
                {
                    AppLog.W("auth", "recaptcha_reload_failed", "no token in reload response");
                    return null;
                }
                return token.Groups[1].Value;
            }
            catch (Exception ex)
            {
                AppLog.LogException("auth", "recaptcha_failed", ex);
                return null;
            }
        }
    }
}