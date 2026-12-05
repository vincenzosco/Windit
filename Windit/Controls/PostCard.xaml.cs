using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Phone.Tasks;
using Windit.Models;
using Windit.Themes;

namespace Windit.Controls
{
    public sealed class PostActionEventArgs : EventArgs
    {
        public Post Post { get; set; }
        public string Action { get; set; }
    }

    /// <summary>
    /// Post card used in every feed list. Renders the Windit card anatomy
    /// (meta line, title, flair, body/image preview, vote + comment + save +
    /// share actions) with the Silverlight/Metro look and the theme brushes
    /// extracted from the Windit Android app.
    ///
    /// Actions are handled by the card itself (vote/save/share call the API and
    /// update the model); navigation actions ("open", "subwindit") are raised as
    /// ActionRequested so the hosting page can navigate.
    /// </summary>
    public partial class PostCard : UserControl
    {
        public event EventHandler<PostActionEventArgs> ActionRequested;

        private Post _post;

        public PostCard()
        {
            InitializeComponent();
            Loaded += PostCard_Loaded;
        }

        public Post Post
        {
            get { return _post; }
        }

        /// <summary>Binds a post model and refreshes the vote/save visuals.</summary>
        public void Bind(Post post)
        {
            if (_post != null)
            {
                _post.PropertyChanged -= PostChanged;
            }
            _post = post;
            DataContext = post;
            if (post != null)
            {
                post.PropertyChanged += PostChanged;
            }
            UpdateVisuals();
        }

        private void PostCard_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateVisuals();
        }

        private void PostChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "Likes" || e.PropertyName == "Saved" || e.PropertyName == "Score")
            {
                Dispatcher.BeginInvoke(UpdateVisuals);
            }
        }

        private void UpdateVisuals()
        {
            if (_post == null)
            {
                return;
            }
            Brush neutral = ThemeManager.Brush("Tone2Brush", "#FF737577");
            UpvoteArrow.Fill = _post.IsUpvoted ? ThemeManager.Brush("UpvoteBrush", "#FFFF4500") : neutral;
            DownvoteArrow.Fill = _post.IsDownvoted ? ThemeManager.Brush("DownvoteBrush", "#FF7193FF") : neutral;
            ScoreText.Foreground = _post.IsUpvoted
                ? ThemeManager.Brush("UpvoteBrush", "#FFFF4500")
                : (_post.IsDownvoted ? ThemeManager.Brush("DownvoteBrush", "#FF7193FF") : neutral);
            // the save state is shown by the fill colour: the two icon
            // resources share the same geometry, and assigning geometry at
            // runtime is rejected by the Silverlight native path layer
            SaveIcon.Fill = _post.Saved ? ThemeManager.Brush("PrimaryBrush", "#FF0079D3") : neutral;
        }

        // ------------------------------------------------------------ navigation

        private void RaiseNavigation(string action)
        {
            EventHandler<PostActionEventArgs> handler = ActionRequested;
            if (handler != null && _post != null)
            {
                handler(this, new PostActionEventArgs { Post = _post, Action = action });
            }
        }

        private void Subwindit_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            // stop the gesture here so tapping the community name does not
            // also open the post through the card tap
            e.Handled = true;
            RaiseNavigation("subwindit");
        }

        private void Card_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            // any free space on the card opens the post
            RaiseNavigation("open");
        }

        private void Image_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            e.Handled = true;
            RaiseNavigation("open");
        }

        private void Comment_Click(object sender, RoutedEventArgs e)
        {
            RaiseNavigation("open");
        }

        // ------------------------------------------------------------ actions

        private void Upvote_Click(object sender, RoutedEventArgs e)
        {
            ToggleVote(1);
        }

        private void Downvote_Click(object sender, RoutedEventArgs e)
        {
            ToggleVote(-1);
        }

        private async void ToggleVote(int direction)
        {
            if (_post == null)
            {
                return;
            }
            if (!Windit.Net.AuthService.HasUser)
            {
                RaiseNavigation("login");
                return;
            }
            int target = _post.Likes == direction ? 0 : direction;
            string fullName = _post.FullName;
            bool ok = await Windit.Net.WinditApi.VoteAsync(fullName, target);
            if (ok)
            {
                Microsoft.Devices.VibrateController.Default.Start(TimeSpan.FromMilliseconds(25));
                _post.Likes = target; // optimistic UI update: setting Likes also adjusts Score
            }
            else
            {
                Windit.Logging.AppLog.W("ui", "vote_failed", fullName);
            }
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_post == null)
            {
                return;
            }
            if (!Windit.Net.AuthService.HasUser)
            {
                RaiseNavigation("login");
                return;
            }
            bool target = !_post.Saved;
            bool ok = await Windit.Net.WinditApi.SaveAsync(_post.FullName, target);
            if (ok)
            {
                _post.Saved = target;
            }
        }

        private void Share_Click(object sender, RoutedEventArgs e)
        {
            if (_post == null)
            {
                return;
            }
            try
            {
                var task = new ShareLinkTask();
                task.LinkUri = new Uri(Util.TextUtil.AbsoluteRedditUrl(_post.Permalink), UriKind.Absolute);
                task.Title = _post.Title ?? "Windit";
                task.Message = _post.Title;
                task.Show();
                Windit.Logging.AppLog.LogAction("share", Windit.Logging.AppLog.NewData("post", _post.FullName));
            }
            catch (Exception ex)
            {
                Windit.Logging.AppLog.LogException("ui", "share", ex);
            }
        }
    }
}