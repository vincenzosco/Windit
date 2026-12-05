using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Phone.Controls;
using Windit.Logging;
using Windit.Models;
using Windit.Net;
using Windit.Themes;
using System.Windows.Navigation;

namespace Windit.Views
{
    /// <summary>Community directory: subscribed communities and popular ones.</summary>
    public partial class CommunitiesPage : PhoneApplicationPage
    {
        private int _revision;
        // in-flight guard: concurrent Load() runs would interleave their
        // rows on ListHost (duplicated community entries)
        private bool _loading;

        public CommunitiesPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
            _revision = ThemeManager.Current.Revision;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("CommunitiesPage", NavigationService.CurrentSource.ToString());
            if (_revision != ThemeManager.Current.Revision)
            {
                _revision = ThemeManager.Current.Revision;
                ListHost.Children.Clear();
            }
            if (ListHost.Children.Count == 0 && !_loading)
            {
                Load();
            }
        }

        private async void Load()
        {
            if (_loading)
            {
                // a load is already in flight: ignore re-entrant calls
                // (e.g. double-tapped refresh)
                return;
            }
            _loading = true;
            ListHost.Children.Clear();

            if (AuthService.HasUser)
            {
                ListHost.Children.Add(MakeHeader("le tue community"));
                ListingPage<Subwindit> mine = await WinditApi.GetSubscribedAsync();
                foreach (Subwindit sub in mine.Items)
                {
                    ListHost.Children.Add(MakeRow(sub));
                }
            }

            ListHost.Children.Add(MakeHeader("community popolari"));
            ListingPage<Subwindit> popular = await WinditApi.GetPopularSubwinditsAsync();
            foreach (Subwindit sub in popular.Items)
            {
                ListHost.Children.Add(MakeRow(sub));
            }

            if (ListHost.Children.Count <= 2)
            {
                ListHost.Children.Add(MakeText("Nessuna community caricata. Controlla la connessione."));
            }
            _loading = false;
        }

        private UIElement MakeRow(Subwindit sub)
        {
            var row = new Button();
            row.Content = sub.Prefixed + "\n" + sub.Title;
            row.HorizontalContentAlignment = HorizontalAlignment.Left;
            row.BorderThickness = new Thickness(0);
            row.Background = ThemeManager.Brush("CardBrush", "#FFFFFFFF");
            row.Foreground = ThemeManager.Brush("ForegroundBrush", "#FF0A0A0A");
            row.FontSize = 16;
            row.Padding = new Thickness(14, 10, 14, 10);
            row.Margin = new Thickness(0, 4, 0, 4);
            row.Tag = sub.Name;
            row.Click += Row_Click;
            return row;
        }

        private void Row_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button != null && button.Tag is string)
            {
                NavigationService.Navigate(new Uri("/Views/SubwinditPage.xaml?sub=" + Uri.EscapeDataString((string)button.Tag), UriKind.Relative));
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

        private TextBlock MakeText(string text)
        {
            var block = new TextBlock();
            block.Text = text;
            block.TextWrapping = TextWrapping.Wrap;
            block.Foreground = ThemeManager.Brush("Tone2Brush", "#FF737577");
            block.Margin = new Thickness(0, 8, 0, 0);
            return block;
        }

        private void Refresh_Click(object sender, EventArgs e)
        {
            Load();
        }
    }
}