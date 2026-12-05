using System;
using System.Windows;
using Microsoft.Phone.Controls;
using Windit.Logging;
using Windit.Net;
using System.Windows.Navigation;

namespace Windit.Views
{
    /// <summary>
    /// Composer for new posts (text or link) and for comment replies.
    /// Query parameters:
    ///   mode=reply&amp;parent=t1_xxx   -> reply to a comment/post
    ///   sub=askwindit                -> pre-filled community for a new post
    /// </summary>
    public partial class ComposePage : PhoneApplicationPage
    {
        private bool _isReply;
        private string _parent;
        private string _subwindit;

        public ComposePage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("ComposePage", NavigationService.CurrentSource.ToString());

            string mode;
            NavigationContext.QueryString.TryGetValue("mode", out mode);
            NavigationContext.QueryString.TryGetValue("parent", out _parent);
            NavigationContext.QueryString.TryGetValue("sub", out _subwindit);
            _isReply = mode == "reply" && !string.IsNullOrEmpty(_parent);

            if (_isReply)
            {
                TitleText.Text = Windit.Util.L10n.T("str_reply");
                SubwinditLabel.Visibility = Visibility.Collapsed;
                SubwinditBox.Visibility = Visibility.Collapsed;
                TitleLabel.Visibility = Visibility.Collapsed;
                TitleBox.Visibility = Visibility.Collapsed;
                KindHint.Visibility = Visibility.Collapsed;
                KindText.Visibility = Visibility.Collapsed;
                KindLink.Visibility = Visibility.Collapsed;
                BodyLabel.Text = Windit.Util.L10n.T("str_your_comment");
                SendButton.Content = "invia commento";
            }
            else
            {
                if (!string.IsNullOrEmpty(_subwindit))
                {
                    SubwinditBox.Text = _subwindit;
                }
                if (!AuthService.HasUser)
                {
                    StatusText.Text = Windit.Util.L10n.T("str_login_required_post");
                    SendButton.IsEnabled = false;
                }
            }
        }

        private async void Send_Click(object sender, RoutedEventArgs e)
        {
            if (!AuthService.HasUser)
            {
                NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
                return;
            }

            SendButton.IsEnabled = false;
            StatusText.Text = Windit.Util.L10n.T("str_sending");
            AppLog.LogAction(_isReply ? "reply" : "submit", null);

            bool ok;
            if (_isReply)
            {
                ok = await WinditApi.ReplyAsync(_parent, BodyBox.Text ?? "");
            }
            else
            {
                string sub = (SubwinditBox.Text ?? "").Trim();
                if (sub.StartsWith("r/", StringComparison.OrdinalIgnoreCase))
                {
                    sub = sub.Substring(2);
                }
                string title = (TitleBox.Text ?? "").Trim();
                if (sub.Length == 0 || title.Length == 0)
                {
                    StatusText.Text = Windit.Util.L10n.T("str_need_community_title");
                    SendButton.IsEnabled = true;
                    return;
                }
                if (KindLink.IsChecked == true)
                {
                    string url = (BodyBox.Text ?? "").Trim();
                    if (!url.StartsWith("http"))
                    {
                        StatusText.Text = Windit.Util.L10n.T("str_url_invalid_hint");
                        SendButton.IsEnabled = true;
                        return;
                    }
                    ok = await WinditApi.SubmitLinkAsync(sub, title, url);
                }
                else
                {
                    ok = await WinditApi.SubmitTextAsync(sub, title, BodyBox.Text ?? "");
                }
            }

            if (ok)
            {
                StatusText.Text = Windit.Util.L10n.T("str_sent");
                if (NavigationService.CanGoBack)
                {
                    NavigationService.GoBack();
                }
            }
            else
            {
                StatusText.Text = Windit.Util.L10n.T("str_submit_failed");
                SendButton.IsEnabled = true;
            }
        }
    }
}