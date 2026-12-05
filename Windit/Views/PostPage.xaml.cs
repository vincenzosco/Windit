using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Tasks;
using Windit.Controls;
using Windit.Logging;
using Windit.Models;
using Windit.Net;
using Windit.Themes;
using System.Windows.Navigation;

namespace Windit.Views
{
    /// <summary>
    /// Post detail: post card (vote/save/share) plus the full comment tree.
    /// Comments are flattened rows with indentation per depth - the Silverlight
    /// version of the Windit app's threaded comment view.
    /// </summary>
    public partial class PostPage : PhoneApplicationPage
    {
        private string _postId;
        private string _subwindit;
        private Post _post;
        private int _revision;
        private bool _web;

        /// <summary>Post handed over from a web feed (guest browsing); its
        /// details and comments are not available through the JSON API.</summary>
        public static Post PendingWebPost;

        public PostPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
            _revision = ThemeManager.Current.Revision;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("PostPage", NavigationService.CurrentSource.ToString());
            if (NavigationContext.QueryString.TryGetValue("id", out _postId))
            {
                NavigationContext.QueryString.TryGetValue("sub", out _subwindit);
            }
            string web;
            if (NavigationContext.QueryString.TryGetValue("web", out web))
            {
                _web = true;
            }
            if (_revision != ThemeManager.Current.Revision)
            {
                _revision = ThemeManager.Current.Revision;
                ContentHost.Children.Clear();
            }
            if (ContentHost.Children.Count == 0)
            {
                Load();
            }
        }

        private async void RenderWebPost()
        {
            _post = PendingWebPost;
            ContentHost.Children.Clear();

            var card = new PostCard();
            card.Bind(_post);
            card.ActionRequested += Card_Action;
            card.Margin = new Thickness(0, 0, 0, 8);
            ContentHost.Children.Add(card);

            if (!_post.IsSelf && !string.IsNullOrEmpty(_post.Url))
            {
                Button link = MakeButton("apri " + Util.TextUtil.ShortUrl(_post.Url), OpenLink_Click);
                link.Margin = new Thickness(0, 0, 0, 12);
                ContentHost.Children.Add(link);
            }

            TextBlock header = MakeHeader("commenti (" + Format.Score(_post.NumComments) + ")");
            ContentHost.Children.Add(header);

            // full post body + comment tree come from the web source
            SetStatus(Windit.Util.L10n.T("str_post_loading"), true);
            WebFeed.WebPostDetail detail = await WebFeed.GetPostDetailAsync(_post.Permalink);
            SetStatus("");

            if (detail == null || (detail.Post == null && detail.Comments.Count == 0))
            {
                var note = new TextBlock();
                note.Text = Windit.Util.L10n.T("str_post_web_note");
                note.TextWrapping = TextWrapping.Wrap;
                note.Foreground = ThemeManager.Brush("ForegroundBrush", "#FF000000");
                note.Margin = new Thickness(0, 6, 0, 12);
                ContentHost.Children.Add(note);

                var login = MakeButton(Windit.Util.L10n.T("str_sign_in"), Login_Click);
                ContentHost.Children.Add(login);
                return;
            }

            if (detail.Post != null && !string.IsNullOrEmpty(detail.Post.SelfText))
            {
                // the card body binding re-reads when the context is reset
                _post.SelfText = detail.Post.SelfText;
                card.DataContext = null;
                card.DataContext = _post;
            }

            int shown = detail.Comments.Count;
            header.Text = ("commenti (" + Format.Score(Math.Max(shown, _post.NumComments)) + ")")
                .ToLowerInvariant();

            foreach (Comment comment in detail.Comments)
            {
                AddCommentRow(comment);
            }
        }

        private void Login_Click(object sender, RoutedEventArgs e)
        {
            NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
        }

        private async void Load()
        {
            if (_web && PendingWebPost != null)
            {
                RenderWebPost();
                return;
            }
            SetStatus(Windit.Util.L10n.T("str_post_loading"), true);
            AppLog.D("ui", "post_load", _postId ?? "?");
            KeyValuePair<Post, List<Comment>> result = await WinditApi.GetPostAsync(_postId, _subwindit);
            _post = result.Key;
            ContentHost.Children.Clear();
            if (_post == null)
            {
                SetStatus(Windit.Util.L10n.T("str_post_load_failed"));
                return;
            }
            SetStatus("");

            var card = new PostCard();
            card.Bind(_post);
            card.ActionRequested += Card_Action;
            card.Margin = new Thickness(0, 0, 0, 8);
            ContentHost.Children.Add(card);

            // link post: show the target link
            if (!_post.IsSelf && !string.IsNullOrEmpty(_post.Url))
            {
                Button link = MakeButton("apri " + Util.TextUtil.ShortUrl(_post.Url), OpenLink_Click);
                link.Margin = new Thickness(0, 0, 0, 12);
                ContentHost.Children.Add(link);
            }

            TextBlock header = MakeHeader("commenti (" + Format.Score(_post.NumComments) + ")");
            ContentHost.Children.Add(header);

            foreach (Comment comment in result.Value)
            {
                AddCommentRow(comment);
            }
        }

        private void AddCommentRow(Comment comment)
        {
            if (comment.IsMore)
            {
                Button more = MakeButton(comment.Body, delegate(object s, RoutedEventArgs args)
                {
                    OpenThreadInBrowser();
                });
                more.Margin = new Thickness(comment.Indent + 8, 4, 0, 4);
                ContentHost.Children.Add(more);
                return;
            }

            var row = new StackPanel();
            row.Margin = new Thickness(comment.Indent, 6, 0, 6);

            var meta = new TextBlock();
            meta.Text = comment.MetaLine + (comment.IsSubmitter ? "  [OP]" : "");
            meta.FontSize = 12;
            meta.Foreground = comment.Distinguished == "moderator"
                ? ThemeManager.Brush("ModeratorBrush", "#FF46D160")
                : ThemeManager.Brush("Tone2Brush", "#FF737577");
            row.Children.Add(meta);

            if (comment.HasBody)
            {
                var body = new TextBlock();
                body.Text = comment.Body;
                body.TextWrapping = TextWrapping.Wrap;
                body.FontSize = 15 * ThemeManager.Current.FontScale;
                body.Foreground = ThemeManager.Brush("Tone1Brush", "#FF0A0A0A");
                body.Margin = new Thickness(0, 2, 0, 0);
                row.Children.Add(body);
            }

            Button reply = MakeButton("rispondi", delegate(object s, RoutedEventArgs args)
            {
                NavigationService.Navigate(new Uri("/Views/ComposePage.xaml?mode=reply&parent=" +
                                                   Uri.EscapeDataString(comment.FullName), UriKind.Relative));
            });
            reply.Padding = new Thickness(10, 2, 10, 2);
            reply.FontSize = 13;
            reply.HorizontalAlignment = HorizontalAlignment.Left;
            row.Children.Add(reply);

            ContentHost.Children.Add(row);

            foreach (Comment child in comment.Replies)
            {
                AddCommentRow(child);
            }
        }

        private void Card_Action(object sender, PostActionEventArgs e)
        {
            if (e.Action == "subwindit" && _post != null)
            {
                NavigationService.Navigate(new Uri("/Views/SubwinditPage.xaml?sub=" + Uri.EscapeDataString(_post.Subwindit ?? ""), UriKind.Relative));
            }
            else if (e.Action == "login")
            {
                NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
            }
        }

        private void OpenLink_Click(object sender, RoutedEventArgs e)
        {
            if (_post != null && !string.IsNullOrEmpty(_post.Url))
            {
                OpenUrl(_post.Url);
            }
        }

        private void OpenThreadInBrowser()
        {
            if (_post != null)
            {
                OpenUrl(Util.TextUtil.AbsoluteRedditUrl(_post.Permalink));
            }
        }

        private void OpenUrl(string url)
        {
            try
            {
                if (Services.SettingsService.OpenLinksInApp)
                {
                    NavigationService.Navigate(new Uri("/Views/WebPage.xaml?url=" + Uri.EscapeDataString(url), UriKind.Relative));
                }
                else
                {
                    var task = new WebBrowserTask();
                    task.Uri = new Uri(url, UriKind.Absolute);
                    task.Show();
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("ui", "open_link", ex);
            }
        }

        // ------------------------------------------------------------ app bar

        private void Refresh_Click(object sender, EventArgs e)
        {
            ContentHost.Children.Clear();
            Load();
        }

        private void Share_Click(object sender, EventArgs e)
        {
            if (_post == null)
            {
                return;
            }
            try
            {
                var task = new ShareLinkTask();
                task.LinkUri = new Uri(Util.TextUtil.AbsoluteRedditUrl(_post.Permalink), UriKind.Absolute);
                task.Title = _post.Title;
                task.Message = _post.Title;
                task.Show();
            }
            catch (Exception ex)
            {
                AppLog.LogException("ui", "share", ex);
            }
        }

        private void ShareText_Click(object sender, EventArgs e)
        {
            if (_post == null)
            {
                return;
            }
            try
            {
                var task = new ShareStatusTask();
                task.Status = _post.Title ?? "Windit";
                task.Show();
                AppLog.LogAction("share", AppLog.NewData("mode", "status"));
            }
            catch (Exception ex)
            {
                AppLog.LogException("ui", "share_status", ex);
            }
        }

        private void ShareSms_Click(object sender, EventArgs e)
        {
            if (_post == null)
            {
                return;
            }
            try
            {
                var task = new SmsComposeTask();
                task.Body = (_post.Title ?? "Windit") + " https://www.reddit.com" + (_post.Permalink ?? "");
                task.Show();
                AppLog.LogAction("share", AppLog.NewData("mode", "sms"));
            }
            catch (Exception ex)
            {
                AppLog.LogException("ui", "share_sms", ex);
            }
        }

        private void Browser_Click(object sender, EventArgs e)
        {
            OpenThreadInBrowser();
        }

        // ------------------------------------------------------------ helpers

        private TextBlock MakeHeader(string text)
        {
            var header = new TextBlock();
            header.Text = text.ToLowerInvariant();
            header.FontSize = 22;
            header.FontFamily = (FontFamily)Application.Current.Resources["WinditFontFamilyBold"];
            header.Foreground = ThemeManager.Brush("PrimaryBrush", "#FF0079D3");
            header.Margin = new Thickness(0, 14, 0, 4);
            return header;
        }

        private Button MakeButton(string caption, RoutedEventHandler handler)
        {
            var button = new Button();
            button.Content = caption;
            button.BorderThickness = new Thickness(0);
            button.Background = ThemeManager.Brush("CardBrush", "#FFFFFFFF");
            button.Foreground = ThemeManager.Brush("PrimaryBrush", "#FF0079D3");
            button.FontSize = 15;
            button.Padding = new Thickness(14, 6, 14, 6);
            button.Click += handler;
            return button;
        }

        private void SetStatus(string text, bool busy = false)
        {
            // the native progress indicator spins ONLY while loading (busy)
            Util.NativeChrome.Progress(this, busy ? text : null);
            if (string.IsNullOrEmpty(text))
            {
                StatusText.Visibility = Visibility.Collapsed;
            }
            else
            {
                StatusText.Text = text;
                StatusText.Visibility = Visibility.Visible;
            }
        }
    }
}