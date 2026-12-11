using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Phone.Controls;
using Windit.Controls;
using Windit.Logging;
using Windit.Models;
using Windit.Net;
using Windit.Services;
using Windit.Themes;
using System.Windows.Navigation;

namespace Windit
{
    /// <summary>
    /// Hub page (Metro pivot): home feed, popular feed, search and profile.
    /// Feeds are built with PostCard controls extracted-styling; every action is
    /// logged. The page reacts to theme changes by rebuilding its content.
    /// </summary>
    public partial class MainPage : PhoneApplicationPage
    {
        private FeedSort _sort = FeedSort.Best;
        private TopPeriod _period = TopPeriod.Day;

        private string _afterHome;
        private string _afterPopular;
        private string _afterSearch;
        private string _lastQuery = "";

        private bool _homeStarted;
        private bool _popularStarted;
        private bool _profileStarted;
        private int _revision;
        // true while LoadProfile is running: concurrent runs are dropped
        private bool _profileLoading;
        // account the profile section was rendered for: a sign in or sign out
        // on another page makes the rendered section stale
        private string _profileFor;
        // true while the matching feed's cursor comes from the guest web feed
        // (web cursors must never be passed to WinditApi.GetFeedAsync)
        private bool _homeWebCursor;
        private bool _popularWebCursor;

        public MainPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
            _revision = ThemeManager.Current.Revision;
            try
            {
                _sort = (FeedSort)Enum.Parse(typeof(FeedSort), SettingsService.DefaultSort, true);
            }
            catch (Exception)
            {
                _sort = FeedSort.Best;
            }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("MainPage", NavigationService.CurrentSource.ToString());
            if (_revision != ThemeManager.Current.Revision)
            {
                // theme or font scale changed in Settings: rebuild everything
                _revision = ThemeManager.Current.Revision;
                _homeStarted = _popularStarted = _profileStarted = false;
                HomeHost.Children.Clear();
                PopularHost.Children.Clear();
                ProfileHost.Children.Clear();
                SearchHost.Children.Clear();
            }
            UpdateAccountText();
            // sign in / sign out happens on other pages: if the account
            // changed since the profile was rendered, rebuild it on selection
            string account = AuthService.HasUser ? (AuthService.Username ?? "") : "";
            if (!string.Equals(account, _profileFor, StringComparison.Ordinal))
            {
                _profileFor = account;
                ProfileHost.Children.Clear();
                _profileStarted = false;
            }
            RestoreTombstoneState();
            Microsoft.Phone.Shell.PhoneApplicationService.Current.Deactivated += OnPageDeactivated;
            LoadCurrentSection();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            Microsoft.Phone.Shell.PhoneApplicationService.Current.Deactivated -= OnPageDeactivated;
            base.OnNavigatedFrom(e);
        }

        /// <summary>Saves transient UI state into the PhoneApplicationService
        /// state bag before tombstoning (native WP lifecycle pattern).</summary>
        private void OnPageDeactivated(object sender, Microsoft.Phone.Shell.DeactivatedEventArgs e)
        {
            var state = Microsoft.Phone.Shell.PhoneApplicationService.Current.State;
            state["windit.main.pivot"] = MainPivot.SelectedIndex;
            state["windit.main.search"] = SearchBox.Text ?? "";
            AppLog.I("app", "tombstone_save", "main page state saved");
        }

        private void RestoreTombstoneState()
        {
            var state = Microsoft.Phone.Shell.PhoneApplicationService.Current.State;
            object pivot;
            object search;
            if (state.TryGetValue("windit.main.pivot", out pivot) && pivot is int)
            {
                MainPivot.SelectedIndex = (int)pivot;
            }
            if (state.TryGetValue("windit.main.search", out search) && search is string && ((string)search).Length > 0)
            {
                SearchBox.Text = (string)search;
            }
        }

        private void UpdateAccountText()
        {
            AccountText.Text = AuthService.HasUser ? "u/" + AuthService.Username : Windit.Util.L10n.T("str_login_button");
        }

        /// <summary>Native ShellToast when the feed moved on since the last
        /// visit — the WP notification pattern for background changes.</summary>
        private void NotifyIfNewPosts(string topPost)
        {
            try
            {
                string last = SettingsService.LastTopPost;
                if (!string.IsNullOrEmpty(topPost) && !string.IsNullOrEmpty(last) && last != topPost)
                {
                    Microsoft.Phone.Shell.ShellToast toast = new Microsoft.Phone.Shell.ShellToast();
                    toast.Title = "Windit";
                    toast.Content = "Ci sono nuovi post nel feed";
                    toast.Show();
                    AppLog.LogAction("tile", AppLog.NewData("toast", topPost));
                }
                if (!string.IsNullOrEmpty(topPost))
                {
                    SettingsService.LastTopPost = topPost;
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("tile", "toast", ex);
            }
        }

        private void LoadCurrentSection()
        {
            switch (MainPivot.SelectedIndex)
            {
                case 0:
                    if (!_homeStarted)
                    {
                        _homeStarted = true;
                        LoadHome(false);
                    }
                    break;
                case 1:
                    if (!_popularStarted)
                    {
                        _popularStarted = true;
                        LoadPopular(false);
                    }
                    break;
                case 3:
                    if (!_profileStarted)
                    {
                        _profileStarted = true;
                        LoadProfile();
                    }
                    break;
            }
        }

        private void Pivot_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadCurrentSection();
        }

        // ------------------------------------------------------------ feeds

        private async void LoadHome(bool append)
        {
            SetStatus(HomeStatus, Windit.Util.L10n.T("str_feed_loading"), true);
            ListingPage<Post> page = await GetFeedPageAsync(null, append ? _afterHome : null);
            _afterHome = page.After;
            RenderPosts(HomeHost, page.Items, append, LoadHomeMore);
            if (!append)
            {
                Util.LiveTile.UpdateFrontPage(page.Items.Count);
                NotifyIfNewPosts(page.Items.Count > 0 ? page.Items[0].FullName : null);
            }
            SetStatus(HomeStatus, !page.IsAvailable
                ? Windit.Util.L10n.T("str_feed_unavailable")
                : HomeHost.Children.Count == 0 ? Windit.Util.L10n.T("str_no_posts") : "");
        }

        private void LoadHomeMore(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_afterHome))
            {
                LoadHome(true);
            }
        }

        private async void LoadPopular(bool append)
        {
            SetStatus(PopularStatus, Windit.Util.L10n.T("str_popular_loading"), true);
            ListingPage<Post> page = await GetFeedPageAsync("popular", append ? _afterPopular : null);
            _afterPopular = page.After;
            RenderPosts(PopularHost, page.Items, append, LoadPopularMore);
            SetStatus(PopularStatus, !page.IsAvailable
                ? Windit.Util.L10n.T("str_feed_unavailable")
                : PopularHost.Children.Count == 0 ? Windit.Util.L10n.T("str_no_posts") : "");
        }

        private void LoadPopularMore(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_afterPopular))
            {
                LoadPopular(true);
            }
        }

        /// <summary>Feed source: the JSON API for signed-in users, reddit's web
        /// feeds for guest browsing (the classic API is WAF-blocked for
        /// anonymous clients).</summary>
        private async System.Threading.Tasks.Task<ListingPage<Post>> GetFeedPageAsync(string subwindit, string after)
        {
            var page = new ListingPage<Post>();
            // cursor provenance: a cursor taken from the web feed must go back
            // to WebFeed and is meaningless to the JSON API, so a feed that fell
            // back to the web source keeps paging that source; a fresh page
            // (no cursor) always retries the JSON API
            bool webCursor = !string.IsNullOrEmpty(after) &&
                             (subwindit == null ? _homeWebCursor : _popularWebCursor);
            if (Net.AuthService.HasUser && !webCursor)
            {
                bool failed = false;
                try
                {
                    page = await WinditApi.GetFeedAsync(subwindit, _sort, _period, after);
                    if (page == null)
                    {
                        page = ListingPage<Post>.Unavailable();
                    }
                    failed = !page.IsAvailable;
                }
                catch (Exception ex)
                {
                    Logging.AppLog.LogException("net", "feed_api", ex);
                    page = ListingPage<Post>.Unavailable();
                    failed = true;
                }
                if (!failed)
                {
                    // a successful empty page is a legitimate end of pagination
                    // (or an empty home): it must NOT fall back to the guest web
                    // feed, whose foreign posts and cursor would leak into the
                    // signed-in user's feed
                    SetCursorSource(subwindit, false);
                    return page;
                }
            }
            // guest browsing, or JSON API failure: the web feed has its own
            // cursor format, so only a web cursor may be forwarded to it
            Net.WebFeed.TaskResult web = await Net.WebFeed.GetPopularAsync(webCursor ? after : null);
            bool fromWeb = false;
            if (web.Result != null)
            {
                page.Items.AddRange(web.Result.Posts);
                page.After = web.Result.After;
                page.IsAvailable = true;
                fromWeb = true;
            }
            else
            {
                page.IsAvailable = false;
            }
            SetCursorSource(subwindit, fromWeb);
            return page;
        }

        /// <summary>Records which source produced the latest cursor for a feed
        /// (home = null subwindit, popular otherwise) so a web cursor is never
        /// passed back to WinditApi.GetFeedAsync.</summary>
        private void SetCursorSource(string subwindit, bool fromWebFeed)
        {
            if (subwindit == null)
            {
                _homeWebCursor = fromWebFeed;
            }
            else
            {
                _popularWebCursor = fromWebFeed;
            }
        }

        // ------------------------------------------------------------ search

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                RunSearch();
            }
        }

        private void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            RunSearch();
        }

        private async void RunSearch()
        {
            string query = (SearchBox.Text ?? "").Trim();
            if (query.Length < 2)
            {
                return;
            }
            _lastQuery = query;
            _afterSearch = null;
            SearchHost.Children.Clear();
            SearchHost.Children.Add(MakeHeader("post per \"" + query + "\""));
            AppLog.LogAction("search", AppLog.NewData("query", query));
            ListingPage<Post> posts = await WinditApi.SearchPostsAsync(query, null);
            if (!posts.IsAvailable)
            {
                ShowSearchUnavailable();
                return;
            }
            _afterSearch = posts.After;
            RenderPosts(SearchHost, posts.Items, true,
                string.IsNullOrEmpty(_afterSearch) ? null : (RoutedEventHandler)LoadSearchMore);

            ListingPage<Subwindit> subs = await WinditApi.SearchSubwinditsAsync(query);
            if (!subs.IsAvailable)
            {
                ShowSearchUnavailable();
                return;
            }
            SearchHost.Children.Add(MakeHeader("community"));
            foreach (Subwindit sub in subs.Items)
            {
                SearchHost.Children.Add(MakeSubwinditRow(sub));
            }

            ListingPage<UserProfile> users = await WinditApi.SearchUsersAsync(query);
            if (!users.IsAvailable)
            {
                ShowSearchUnavailable();
                return;
            }
            SearchHost.Children.Add(MakeHeader("persone"));
            foreach (UserProfile user in users.Items)
            {
                SearchHost.Children.Add(MakeUserRow(user));
            }
        }

        private void ShowSearchUnavailable()
        {
            RemoveSearchUnavailable();
            TextBlock status = MakeText(Windit.Util.L10n.T("str_search_unavailable"));
            status.Tag = "search-unavailable";
            status.Margin = new Thickness(0, 8, 0, 12);
            SearchHost.Children.Add(status);
        }

        private void RemoveSearchUnavailable()
        {
            for (int i = SearchHost.Children.Count - 1; i >= 0; i--)
            {
                TextBlock status = SearchHost.Children[i] as TextBlock;
                if (status != null && "search-unavailable".Equals(status.Tag))
                {
                    SearchHost.Children.RemoveAt(i);
                }
            }
        }

        private void LoadSearchMore(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_afterSearch) && !string.IsNullOrEmpty(_lastQuery))
            {
                LoadMoreSearch();
            }
        }

        private async void LoadMoreSearch()
        {
            ListingPage<Post> posts = await WinditApi.SearchPostsAsync(_lastQuery, _afterSearch);
            if (!posts.IsAvailable)
            {
                // Keep the existing cursor/button so the user can retry this
                // page instead of mistaking a transient failure for the end.
                ShowSearchUnavailable();
                return;
            }
            RemoveSearchUnavailable();
            _afterSearch = posts.After;
            RenderPosts(SearchHost, posts.Items, true,
                string.IsNullOrEmpty(_afterSearch) ? null : (RoutedEventHandler)LoadSearchMore);
        }

        // ------------------------------------------------------------ profile

        private async void LoadProfile()
        {
            // re-entrancy guard: AccountMenu_Click's pivot change triggers a
            // first run through Pivot_SelectionChanged; a second interleaved
            // run would render every profile section twice
            if (_profileLoading)
            {
                return;
            }
            _profileLoading = true;
            try
            {
                ProfileHost.Children.Clear();
                if (!AuthService.HasUser)
                {
                    TextBlock hint = MakeText(Windit.Util.L10n.T("str_profile_hint"));
                    hint.TextWrapping = TextWrapping.Wrap;
                    hint.Margin = new Thickness(0, 8, 0, 16);
                    ProfileHost.Children.Add(hint);
                    Button login = MakeButton(Windit.Util.L10n.T("str_login_button"), Login_Click);
                    ProfileHost.Children.Add(login);
                    return;
                }

                string name = AuthService.Username;
                ProfileHost.Children.Add(MakeHeader("u/" + name));
                UserProfile user = await WinditApi.GetUserAsync(name);
                if (user != null)
                {
                    TextBlock stats = MakeText(Windit.Util.L10n.Format("str_karma_account", user.TotalKarmaText, user.CakeDay) + (user.IsGold ? "  ·  gold" : ""));
                    stats.Margin = new Thickness(0, 0, 0, 12);
                    ProfileHost.Children.Add(stats);
                }

                ProfileHost.Children.Add(MakeHeader(Windit.Util.L10n.T("str_profile_your_posts")));
                ListingPage<Post> mine = await WinditApi.GetUserPostsAsync(name, null);
                RenderPosts(ProfileHost, mine.Items, true, null);

                ProfileHost.Children.Add(MakeHeader(Windit.Util.L10n.T("str_profile_saved")));
                ListingPage<Post> saved = await WinditApi.GetUserSavedAsync(name, null);
                RenderPosts(ProfileHost, saved.Items, true, null);

                Button logout = MakeButton(Windit.Util.L10n.T("str_sign_out"), SignOut_Click);
                logout.Margin = new Thickness(0, 18, 0, 0);
                ProfileHost.Children.Add(logout);
            }
            finally
            {
                _profileLoading = false;
            }
        }

        private void Login_Click(object sender, RoutedEventArgs e)
        {
            NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
        }

        private void SignOut_Click(object sender, RoutedEventArgs e)
        {
            AuthService.SignOut();
            UpdateAccountText();
            LoadProfile();
        }

        private void Account_Tap(object sender, GestureEventArgs e)
        {
            if (AuthService.HasUser)
            {
                NavigationService.Navigate(new Uri("/Views/UserPage.xaml?user=" + Uri.EscapeDataString(AuthService.Username), UriKind.Relative));
            }
            else
            {
                NavigationService.Navigate(new Uri("/Views/LoginPage.xaml", UriKind.Relative));
            }
        }

        // ------------------------------------------------------------ rendering

        private void RenderPosts(StackPanel host, List<Post> posts, bool append, RoutedEventHandler loadMore)
        {
            // where the new post cards go: at the end, or at the position of the
            // previous "load more" button so the search panel rows stay below
            int insertAt = host.Children.Count;
            if (!append)
            {
                host.Children.Clear();
                insertAt = 0;
            }
            else
            {
                // drop the previous "load more" button before appending; it is
                // located by its "load-more" Tag because in the search panel the
                // community/user row Buttons also match "is Button" and can
                // follow it, so the last child is not always the right element
                for (int i = 0; i < host.Children.Count; i++)
                {
                    Button prev = host.Children[i] as Button;
                    if (prev != null && "load-more".Equals(prev.Tag))
                    {
                        insertAt = i;
                        host.Children.RemoveAt(i);
                        break;
                    }
                }
            }
            foreach (Post post in posts)
            {
                if (post.Over18 && SettingsService.NsfwMode == "hide")
                {
                    continue;
                }
                var card = new PostCard();
                card.Bind(post);
                card.ActionRequested += Card_Action;
                card.Margin = new Thickness(0, 8, 0, 8);
                host.Children.Insert(insertAt, card);
                insertAt++;
            }
            if (loadMore != null && posts.Count > 0)
            {
                Button more = MakeButton("carica altri post", loadMore);
                more.Margin = new Thickness(0, 8, 0, 8);
                more.Tag = "load-more";
                host.Children.Insert(insertAt, more);
            }
        }

        private void Card_Action(object sender, PostActionEventArgs e)
        {
            if (e.Post == null)
            {
                return;
            }
            if (e.Action == "open")
            {
                Views.PostPage.PendingWebPost = e.Post.IsWebSource ? e.Post : null;
                NavigationService.Navigate(new Uri("/Views/PostPage.xaml?id=" + Uri.EscapeDataString(e.Post.Id) +
                                                   "&sub=" + Uri.EscapeDataString(e.Post.Subwindit ?? "") +
                                                   (e.Post.IsWebSource ? "&web=1" : ""), UriKind.Relative));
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

        private UIElement MakeSubwinditRow(Subwindit sub)
        {
            Button button = MakeButton(sub.Prefixed + "   " + sub.MetaLine, delegate(object s, RoutedEventArgs args)
            {
                NavigationService.Navigate(new Uri("/Views/SubwinditPage.xaml?sub=" + Uri.EscapeDataString(sub.Name), UriKind.Relative));
            });
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            return button;
        }

        private UIElement MakeUserRow(UserProfile user)
        {
            Button button = MakeButton("u/" + user.Name + "   karma " + user.TotalKarmaText, delegate(object s, RoutedEventArgs args)
            {
                NavigationService.Navigate(new Uri("/Views/UserPage.xaml?user=" + Uri.EscapeDataString(user.Name), UriKind.Relative));
            });
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            return button;
        }

        private TextBlock MakeHeader(string text)
        {
            var header = new TextBlock();
            header.Text = text.ToLowerInvariant();
            header.FontSize = 22;
            header.FontFamily = (System.Windows.Media.FontFamily)Application.Current.Resources["WinditFontFamilyBold"];
            header.Foreground = ThemeManager.Brush("PrimaryBrush", "#FF0079D3");
            header.Margin = new Thickness(0, 18, 0, 6);
            return header;
        }

        private TextBlock MakeText(string text)
        {
            var block = new TextBlock();
            block.Text = text;
            block.TextWrapping = TextWrapping.Wrap;
            block.Foreground = ThemeManager.Brush("Tone2Brush", "#FF737577");
            block.FontSize = 15;
            return block;
        }

        private Button MakeButton(string caption, RoutedEventHandler handler)
        {
            var button = new Button();
            button.Content = caption;
            button.BorderThickness = new Thickness(0);
            button.Background = ThemeManager.Brush("CardBrush", "#FFFFFFFF");
            button.Foreground = ThemeManager.Brush("PrimaryBrush", "#FF0079D3");
            button.FontSize = 16;
            button.Padding = new Thickness(14, 8, 14, 8);
            button.Click += handler;
            return button;
        }

        private void SetStatus(TextBlock status, string text, bool busy = false)
        {
            // the native progress indicator spins ONLY while loading (busy):
            // final messages (empty/error states) must stop the dots
            Util.NativeChrome.Progress(this, busy ? text : null);
            if (string.IsNullOrEmpty(text))
            {
                status.Visibility = Visibility.Collapsed;
            }
            else
            {
                status.Text = text;
                status.Visibility = Visibility.Visible;
            }
        }

        // ------------------------------------------------------------ app bar

        private void Refresh_Click(object sender, EventArgs e)
        {
            switch (MainPivot.SelectedIndex)
            {
                case 0: HomeHost.Children.Clear(); LoadHome(false); break;
                case 1: PopularHost.Children.Clear(); LoadPopular(false); break;
                case 2: RunSearch(); break;
                case 3: LoadProfile(); break;
            }
            AppLog.LogAction("refresh", AppLog.NewData("section", MainPivot.SelectedIndex.ToString()));
        }

        private void Compose_Click(object sender, EventArgs e)
        {
            NavigationService.Navigate(new Uri("/Views/ComposePage.xaml", UriKind.Relative));
        }

        private void Settings_Click(object sender, EventArgs e)
        {
            AppLog.I("nav", "settings_click", "settings button pressed");
            NavigationService.Navigate(new Uri("/Views/SettingsPage.xaml", UriKind.Relative));
        }

        private void SortBest_Click(object sender, EventArgs e) { SetSort(FeedSort.Best); }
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
            _afterHome = _afterPopular = null;
            HomeHost.Children.Clear();
            PopularHost.Children.Clear();
            // both feed panels were cleared above: reset the started flags so
            // LoadCurrentSection reloads whichever pivot the user opens next
            // (LoadCurrentSectionForce below marks the pivot it reloads)
            _homeStarted = false;
            _popularStarted = false;
            LoadCurrentSectionForce();
            AppLog.LogAction("sort", AppLog.NewData("sort", sort.ToString()));
        }

        private void LoadCurrentSectionForce()
        {
            switch (MainPivot.SelectedIndex)
            {
                case 0: _homeStarted = true; LoadHome(false); break;
                case 1: _popularStarted = true; LoadPopular(false); break;
            }
        }

        private void Communities_Click(object sender, EventArgs e)
        {
            NavigationService.Navigate(new Uri("/Views/CommunitiesPage.xaml", UriKind.Relative));
        }

        private void Logs_Click(object sender, EventArgs e)
        {
            NavigationService.Navigate(new Uri("/Views/LogViewerPage.xaml", UriKind.Relative));
        }

        private void AccountMenu_Click(object sender, EventArgs e)
        {
            MainPivot.SelectedIndex = 3;
            LoadProfile();
        }
    }
}