using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windit.Logging;

namespace Windit.Net
{
    /// <summary>Result of one HTTP round-trip.</summary>
    public sealed class HttpResult
    {
        public int Status { get; set; }        // -1 transport error, 0 aborted
        public string Body { get; set; }
        public long Bytes { get; set; }
        public long Milliseconds { get; set; }
        public Dictionary<string, string> Headers = new Dictionary<string, string>();
        public string Error { get; set; }

        public bool IsSuccess
        {
            get { return Status >= 200 && Status < 300; }
        }
    }

    /// <summary>
    /// Thin async wrapper over HttpWebRequest (the only HTTP stack guaranteed to
    /// exist on every Windows Phone 8.1 Silverlight build - no NuGet needed).
    /// Every request is logged to isolated storage through AppLog.
    /// </summary>
    public static class HttpService
    {
        public const string UserAgent = "windowsphone8.1:winditwp81:v1.0.0 (study project; contact: local)";

        public static Task<HttpResult> GetAsync(string url, IDictionary<string, string> headers)
        {
            return SendAsync("GET", url, null, headers);
        }

        public static Task<HttpResult> PostFormAsync(string url, string formBody, IDictionary<string, string> headers)
        {
            return SendAsync("POST", url, formBody, headers);
        }

        public static async Task<HttpResult> SendAsync(string method, string url, string body, IDictionary<string, string> headers)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
            {
                Windit.Logging.AppLog.W("net", "net_offline", url);
            }
            HttpWebRequest request = null;
            try
            {
                request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = method;
                request.AllowAutoRedirect = true;
                // WP8.1 Silverlight: Accept/User-Agent/Cookie are restricted
                // headers. Use the typed properties and the session cookie jar.
                request.Accept = "application/json";
                request.UserAgent = UserAgent;
                bool useWebSessionCookies = false;
                string bearerAuthorization = null;
                if (headers != null)
                {
                    foreach (KeyValuePair<string, string> pair in headers)
                    {
                        if (string.Equals(pair.Key, "Accept", StringComparison.OrdinalIgnoreCase))
                        {
                            request.Accept = pair.Value;
                        }
                        else if (string.Equals(pair.Key, "User-Agent", StringComparison.OrdinalIgnoreCase))
                        {
                            request.UserAgent = pair.Value;
                        }
                        else if (string.Equals(pair.Key, "Cookie", StringComparison.OrdinalIgnoreCase))
                        {
                            useWebSessionCookies = true;
                        }
                        else if (string.Equals(pair.Key, "Authorization", StringComparison.OrdinalIgnoreCase) &&
                                 pair.Value != null && pair.Value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                        {
                            // Reddit's WAF rejects these bearer calls from this
                            // client; prefer the logged-in browser session when
                            // one is available, retaining the token as fallback.
                            bearerAuthorization = pair.Value;
                        }
                        else
                        {
                            SetHeader(request, pair.Key, pair.Value);
                        }
                    }
                }
                bool isOAuthHost = false;
                Uri requestUri;
                if (Uri.TryCreate(url, UriKind.Absolute, out requestUri))
                {
                    isOAuthHost = string.Equals(requestUri.Host, "oauth.reddit.com",
                        StringComparison.OrdinalIgnoreCase);
                }
                if (isOAuthHost && bearerAuthorization != null)
                {
                    // An imported token must be verified against its own
                    // identity, not silently replaced by another signed-in
                    // browser session on www.reddit.com.
                    SetHeader(request, "Authorization", bearerAuthorization);
                }
                else if (useWebSessionCookies || bearerAuthorization != null)
                {
                    await WebSession.EnsureAsync();
                    if (!useWebSessionCookies && !string.IsNullOrEmpty(WebSession.GetCookie("reddit_session")))
                    {
                        useWebSessionCookies = true;
                    }
                    if (useWebSessionCookies)
                    {
                        WebSession.AttachCookies(request);
                    }
                    else if (bearerAuthorization != null)
                    {
                        SetHeader(request, "Authorization", bearerAuthorization);
                    }
                }

                byte[] payload = null;
                if (body != null)
                {
                    payload = Encoding.UTF8.GetBytes(body);
                    request.ContentType = "application/x-www-form-urlencoded; charset=utf-8";
                    request.ContentLength = payload.Length;
                }

                HttpWebResponse response = null;
                if (payload == null)
                {
                    response = (HttpWebResponse)await Task.Factory.FromAsync(
                        new Func<AsyncCallback, object, IAsyncResult>(request.BeginGetResponse),
                        new Func<IAsyncResult, WebResponse>(request.EndGetResponse),
                        null);
                }
                else
                {
                    // write the body first, then read the response
                    Stream requestStream = await Task.Factory.FromAsync(
                        new Func<AsyncCallback, object, IAsyncResult>(request.BeginGetRequestStream),
                        new Func<IAsyncResult, Stream>(request.EndGetRequestStream),
                        null);
                    using (requestStream)
                    {
                        await Task.Factory.StartNew(delegate
                        {
                            requestStream.Write(payload, 0, payload.Length);
                            requestStream.Flush();
                        });
                    }
                    response = (HttpWebResponse)await Task.Factory.FromAsync(
                        new Func<AsyncCallback, object, IAsyncResult>(request.BeginGetResponse),
                        new Func<IAsyncResult, WebResponse>(request.EndGetResponse),
                        null);
                }

                HttpResult result = new HttpResult();
                using (response)
                {
                    result.Status = (int)response.StatusCode;
                    foreach (string key in response.Headers.AllKeys)
                    {
                        result.Headers[key] = response.Headers[key];
                    }
                    result.Body = await Task.Factory.StartNew(delegate
                    {
                        using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        {
                            return reader.ReadToEnd();
                        }
                    });
                }
                result.Bytes = result.Body == null ? 0 : result.Body.Length;
                result.Milliseconds = watch.ElapsedMilliseconds;
                AppLog.LogNetwork(method, url, result.Status, result.Bytes, result.Milliseconds);
                return result;
            }
            catch (Exception ex)
            {
                HttpResult failed = new HttpResult();
                failed.Status = -1;
                failed.Error = ex.GetType().Name + ": " + ex.Message;
                WebException webEx = ex as WebException;
                if (webEx != null && webEx.Response is HttpWebResponse)
                {
                    HttpWebResponse errorResponse = (HttpWebResponse)webEx.Response;
                    failed.Status = (int)errorResponse.StatusCode;
                    try
                    {
                        using (var reader = new StreamReader(errorResponse.GetResponseStream(), Encoding.UTF8))
                        {
                            failed.Body = reader.ReadToEnd();
                        }
                    }
                    catch (Exception)
                    {
                    }
                }
                failed.Milliseconds = watch.ElapsedMilliseconds;
                AppLog.LogNetwork(method, url, failed.Status, 0, failed.Milliseconds);
                AppLog.LogException("net", "http_error", ex);
                return failed;
            }
        }

        private static void SetHeader(HttpWebRequest request, string name, string value)
        {
            try
            {
                request.Headers[name] = value;
            }
            catch (Exception)
            {
                // some header names are restricted on certain profiles; the
                // request continues without them (logged below)
                AppLog.W("net", "header_rejected", name);
            }
        }
    }
}