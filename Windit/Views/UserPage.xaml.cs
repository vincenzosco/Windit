using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Phone.Controls;
using Windit.Controls;
using Windit.Logging;
using Windit.Models;
using Windit.Net;
using Windit.Services;
using Windit.Themes;
using System.Windows.Navigation;

namespace Windit.Views
{
    /// <summary>User profile: karma, cake day, posts and saved items.</summary>
    public partial class UserPage : PhoneApplicationPage
    {
        private string _username;
        private int _revision;
        // in-flight guard: concurrent Load() runs would interleave their
        // children on ContentHost (duplicate headers and post cards)
        private bool _loading;

        public UserPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
            _revision = ThemeManager.Current.Revision;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("UserPage", NavigationService.CurrentSource.ToString());
            NavigationContext.QueryString.TryGetValue("user", out _username);
            if (string.IsNullOrEmpty(_username))
            {
                SetStatus(Windit.Util.L10n.T("str_user_missing"));
                return;
            }
            TitleText.Text = "u/" + _username;
            if (_revision != ThemeManager.Current.Revision)
            {
                _revision = ThemeManager.Current.Revision;
                ContentHost.Children.Clear();
            }
            if (ContentHost.Children.Count == 0 && !_loading)
            {
                Load();
            }
        }

        private async void Load()
        {
            if (_loading)
            {
                // a load is already in flight: ignore re-entrant calls
                return;
            }
            _loading = true;
            SetStatus(Windit.Util.L10n.T("str_profile_loading"), true);
            ContentHost.Children.Clear();

            UserProfile user = await WinditApi.GetUserAsync(_username);
            if (user != null)
            {
                MetaText.Text = Windit.Util.L10n.Format("str_karma_full", user.TotalKarmaText, Format.Score(user.LinkKarma), Format.Score(user.CommentKarma), user.CakeDay);
            }

            ContentHost.Children.Add(MakeHeader("post"));
            ListingPage<Post> posts = await WinditApi.GetUserPostsAsync(_username, null);
            foreach (Post post in posts.Items)
            {
                if (post.Over18 && SettingsService.NsfwMode == "hide")
                {
                    continue;
                }
                var card = new PostCard();
                card.Bind(post);
                card.ActionRequested += Card_Action;
                card.Margin = new Thickness(0, 8, 0, 8);
                ContentHost.Children.Add(card);
            }

            ContentHost.Children.Add(MakeHeader("salvati"));
            ListingPage<Post> saved = await WinditApi.GetUserSavedAsync(_username, null);
            foreach (Post post in saved.Items)
            {
                // same "hide NSFW" policy as the posts loop above and SubwinditPage
                if (post.Over18 && SettingsService.NsfwMode == "hide")
                {
                    continue;
                }
                var card = new PostCard();
                card.Bind(post);
                card.ActionRequested += Card_Action;
                card.Margin = new Thickness(0, 8, 0, 8);
                ContentHost.Children.Add(card);
            }

            SetStatus(ContentHost.Children.Count <= 2 ? Windit.Util.L10n.T("str_profile_no_content") : "");
            _loading = false;
        }

        private void Card_Action(object sender, PostActionEventArgs e)
        {
            if (e.Action == "open")
            {
                NavigationService.Navigate(new Uri("/Views/PostPage.xaml?id=" + Uri.EscapeDataString(e.Post.Id) +
                                                   "&sub=" + Uri.EscapeDataString(e.Post.Subwindit ?? ""), UriKind.Relative));
            }
            else if (e.Action == "subwindit")
            {
                NavigationService.Navigate(new Uri("/Views/SubwinditPage.xaml?sub=" + Uri.EscapeDataString(e.Post.Subwindit ?? ""), UriKind.Relative));
            }
            else if (e.Action == "login")
            {
                NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
            }
        }

        private TextBlock MakeHeader(string text)
        {
            var header = new TextBlock();
            header.Text = text.ToLowerInvariant();
            header.FontSize = 22;
            header.FontFamily = (FontFamily)Application.Current.Resources["WinditFontFamilyBold"];
            header.Foreground = ThemeManager.Brush("PrimaryBrush", "#FF0079D3");
            header.Margin = new Thickness(0, 16, 0, 6);
            return header;
        }

        private void Refresh_Click(object sender, EventArgs e)
        {
            if (_loading)
            {
                // ignore taps while a load is in flight instead of wiping
                // the content it has already produced
                return;
            }
            ContentHost.Children.Clear();
            Load();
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