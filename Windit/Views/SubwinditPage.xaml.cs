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
    /// <summary>One community: header (about + subscribe) and its feed.</summary>
    public partial class SubwinditPage : PhoneApplicationPage
    {
        private string _subwindit;
        private Subwindit _info;
        private FeedSort _sort = FeedSort.Hot;
        private TopPeriod _period = TopPeriod.Week;
        private string _after;
        private int _revision;
        // request token for LoadFeed: a newer load supersedes any older one
        // still in flight, so stale continuations cannot clobber _after/FeedHost
        private int _feedRequest;

        public SubwinditPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
            _revision = ThemeManager.Current.Revision;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("SubwinditPage", NavigationService.CurrentSource.ToString());
            NavigationContext.QueryString.TryGetValue("sub", out _subwindit);
            if (string.IsNullOrEmpty(_subwindit))
            {
                SetStatus(Windit.Util.L10n.T("str_community_missing"));
                return;
            }
            TitleText.Text = "r/" + _subwindit;
            if (_revision != ThemeManager.Current.Revision)
            {
                _revision = ThemeManager.Current.Revision;
                FeedHost.Children.Clear();
                _info = null;
            }
            if (_info == null)
            {
                LoadAbout();
            }
            if (FeedHost.Children.Count == 0)
            {
                LoadFeed(false);
            }
        }

        private async void LoadAbout()
        {
            _info = await WinditApi.GetSubwinditAsync(_subwindit);
            if (_info == null)
            {
                return;
            }
            MetaText.Text = _info.MetaLine + (_info.Over18 ? "  ·  NSFW" : "");
            DescriptionText.Text = string.IsNullOrEmpty(_info.PublicDescription) ? _info.Description : _info.PublicDescription;
            SubscribeButton.Content = _info.UserIsSubscriber ? "segui già" : "segui";
            SubscribeButton.Tag = _info.UserIsSubscriber;
        }

        private async void LoadFeed(bool append)
        {
            int token = ++_feedRequest;
            SetStatus(Windit.Util.L10n.Format("str_community_loading", _subwindit), true);
            ListingPage<Post> page = new ListingPage<Post>();
            string cursor = append ? _after : null;
            if (Net.AuthService.HasUser)
            {
                try
                {
                    page = await WinditApi.GetFeedAsync(_subwindit, _sort, _period, cursor);
                }
                catch (Exception ex)
                {
                    Logging.AppLog.LogException("net", "feed_subwindit", ex);
                    page = new ListingPage<Post>();
                }
            }
            if (page.Items.Count == 0)
            {
                // guest browsing / blocked API: reddit's web feeds
                Net.WebFeed.TaskResult web = await Net.WebFeed.GetCommunityAsync(_subwindit, cursor);
                if (web.Result != null)
                {
                    page.Items.AddRange(web.Result.Posts);
                    page.After = web.Result.After;
                }
            }
            if (token != _feedRequest)
            {
                // stale run: a newer load owns the feed now, drop this result
                return;
            }
            _after = page.After;
            if (!append)
            {
                FeedHost.Children.Clear();
            }
            else
            {
                int last = FeedHost.Children.Count - 1;
                if (last >= 0 && FeedHost.Children[last] is Button)
                {
                    FeedHost.Children.RemoveAt(last);
                }
            }
            foreach (Post post in page.Items)
            {
                if (post.Over18 && SettingsService.NsfwMode == "hide")
                {
                    continue;
                }
                var card = new PostCard();
                card.Bind(post);
                card.ActionRequested += Card_Action;
                card.Margin = new Thickness(0, 8, 0, 8);
                FeedHost.Children.Add(card);
            }
            if (page.Items.Count > 0 && !string.IsNullOrEmpty(_after))
            {
                var more = new Button();
                more.Content = "carica altri post";
                more.BorderThickness = new Thickness(0);
                more.Background = ThemeManager.Brush("CardBrush", "#FFFFFFFF");
                more.Foreground = ThemeManager.Brush("PrimaryBrush", "#FF0079D3");
                more.Padding = new Thickness(14, 8, 14, 8);
                more.Margin = new Thickness(0, 8, 0, 8);
                more.Click += LoadMore_Click;
                FeedHost.Children.Add(more);
            }
            SetStatus(FeedHost.Children.Count == 0 ? Windit.Util.L10n.T("str_community_no_posts") : "");
        }

        private void LoadMore_Click(object sender, RoutedEventArgs e)
        {
            // remove the button synchronously so a second tap cannot fire a
            // duplicate load with the same _after cursor while a request runs
            var button = sender as Button;
            if (button != null)
            {
                FeedHost.Children.Remove(button);
            }
            LoadFeed(true);
        }

        private void Card_Action(object sender, PostActionEventArgs e)
        {
            if (e.Action == "open")
            {
                Views.PostPage.PendingWebPost = e.Post.IsWebSource ? e.Post : null;
                NavigationService.Navigate(new Uri("/Views/PostPage.xaml?id=" + Uri.EscapeDataString(e.Post.Id) +
                                                   "&sub=" + Uri.EscapeDataString(_subwindit) +
                                                   (e.Post.IsWebSource ? "&web=1" : ""), UriKind.Relative));
            }
            else if (e.Action == "login")
            {
                NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
            }
        }

        private async void Subscribe_Click(object sender, RoutedEventArgs e)
        {
            if (!AuthService.HasUser)
            {
                NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
                return;
            }
            bool currently = SubscribeButton.Tag is bool && (bool)SubscribeButton.Tag;
            bool target = !currently;
            bool ok = await WinditApi.SubscribeAsync(_subwindit, target);
            if (ok)
            {
                SubscribeButton.Tag = target;
                SubscribeButton.Content = target ? "segui già" : "segui";
                if (_info != null)
                {
                    _info.UserIsSubscriber = target;
                }
            }
        }

        // ------------------------------------------------------------ app bar

        private void Refresh_Click(object sender, EventArgs e)
        {
            LoadAbout();
            FeedHost.Children.Clear();
            _after = null;
            LoadFeed(false);
        }

        private void Compose_Click(object sender, EventArgs e)
        {
            NavigationService.Navigate(new Uri("/Views/ComposePage.xaml?sub=" + Uri.EscapeDataString(_subwindit), UriKind.Relative));
        }

        private void SortHot_Click(object sender, EventArgs e) { SetSort(FeedSort.Hot); }
        private void SortNew_Click(object sender, EventArgs e) { SetSort(FeedSort.New); }
        private void SortRising_Click(object sender, EventArgs e) { SetSort(FeedSort.Rising); }
        private void SortTopDay_Click(object sender, EventArgs e) { SetSort(FeedSort.Top, TopPeriod.Day); }
        private void SortTopWeek_Click(object sender, EventArgs e) { SetSort(FeedSort.Top, TopPeriod.Week); }
        private void SortTopAll_Click(object sender, EventArgs e) { SetSort(FeedSort.Top, TopPeriod.All); }

        private void SetSort(FeedSort sort)
        {
            SetSort(sort, _period);
        }

        private void SetSort(FeedSort sort, TopPeriod period)
        {
            _sort = sort;
            _period = period;
            _after = null;
            FeedHost.Children.Clear();
            LoadFeed(false);
            AppLog.LogAction("sort", AppLog.NewData("subwindit", _subwindit));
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