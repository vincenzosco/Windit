using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Tasks;
using Windit.Logging;
using Windit.Themes;
using System.Windows.Navigation;

namespace Windit.Views
{
    /// <summary>
    /// In-app log reader: lists the JSONL session files written to isolated
    /// storage and shows their entries with level/text filtering. The desktop
    /// companion (Windit.LogReader) reads the same files after copying them
    /// out with ISETool - see docs/LOGGING.md.
    /// </summary>
    public partial class LogViewerPage : PhoneApplicationPage
    {
        private string _selectedFile;
        private LogLevel _minLevel = LogLevel.Verbose;
        private string _filter = "";
        private bool _loading;

        public LogViewerPage()
        {
            InitializeComponent();
            Util.NativeChrome.Apply(this);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            AppLog.LogNavigation("LogViewerPage", NavigationService.CurrentSource.ToString());
            LoadFiles();
        }

        private void LoadFiles()
        {
            _loading = true;
            FileList.Items.Clear();
            List<LogStore.LogFileInfo> files = LogStore.GetFiles();
            foreach (LogStore.LogFileInfo info in files)
            {
                FileList.Items.Add(info.Name);
            }
            if (files.Count == 0)
            {
                // reset state and drop the previous file's entries so the
                // empty-state message is not appended to stale content (or
                // duplicated on every refresh)
                _loading = false;
                _selectedFile = null;
                EntriesHost.Children.Clear();
                EntriesHost.Children.Add(MakeLine("nessun file di registro trovato", "TONE"));
                return;
            }
            _selectedFile = files[0].Name;
            FileList.SelectedIndex = 0;
            _loading = false;
            LoadEntries();
        }

        private void LoadEntries()
        {
            EntriesHost.Children.Clear();
            if (string.IsNullOrEmpty(_selectedFile))
            {
                return;
            }
            List<LogEntry> entries = LogStore.ReadEntries(_selectedFile, 2000);
            int shown = 0;
            foreach (LogEntry entry in entries)
            {
                if (entry.Level < _minLevel)
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(_filter))
                {
                    string haystack = (entry.Message + " " + entry.Event + " " + entry.Category + " " + entry.LevelName).ToLowerInvariant();
                    if (haystack.IndexOf(_filter.ToLowerInvariant()) < 0)
                    {
                        continue;
                    }
                }
                EntriesHost.Children.Add(MakeEntry(entry));
                shown++;
            }
            if (shown == 0)
            {
                EntriesHost.Children.Add(MakeLine("nessuna voce corrisponde al filtro", "TONE"));
            }
        }

        private UIElement MakeEntry(LogEntry entry)
        {
            var row = new StackPanel();
            row.Margin = new Thickness(0, 4, 0, 4);

            var head = new TextBlock();
            head.Text = entry.TimestampLocal + "  " + entry.LevelName + "  [" + entry.Category + "/" + entry.Event + "]";
            head.FontSize = 12;
            head.Foreground = BrushForLevel(entry.Level);
            head.TextWrapping = TextWrapping.Wrap;
            row.Children.Add(head);

            if (!string.IsNullOrEmpty(entry.Message))
            {
                var message = new TextBlock();
                message.Text = entry.Message;
                message.FontSize = 14;
                message.TextWrapping = TextWrapping.Wrap;
                message.Foreground = ThemeManager.Brush("ForegroundBrush", "#FF0A0A0A");
                row.Children.Add(message);
            }

            if (entry.Data != null && entry.Data.Count > 0)
            {
                var data = new TextBlock();
                data.Text = Windit.Json.MiniJson.Serialize(entry.Data);
                data.FontSize = 11;
                data.TextWrapping = TextWrapping.Wrap;
                data.Foreground = ThemeManager.Brush("Tone3Brush", "#FF636769");
                row.Children.Add(data);
            }
            return row;
        }

        private TextBlock MakeLine(string text, string kind)
        {
            var block = new TextBlock();
            block.Text = text;
            block.TextWrapping = TextWrapping.Wrap;
            block.Foreground = ThemeManager.Brush("Tone2Brush", "#FF737577");
            block.Margin = new Thickness(0, 6, 0, 6);
            return block;
        }

        private Brush BrushForLevel(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Verbose:
                case LogLevel.Debug:
                    return ThemeManager.Brush("Tone3Brush", "#FF636769");
                case LogLevel.Info:
                    return ThemeManager.Brush("PrimaryBrush", "#FF0079D3");
                case LogLevel.Warn:
                    return ThemeManager.Brush("CautionBrush", "#FFFFB000");
                default:
                    return ThemeManager.Brush("DangerBrush", "#FFEA0027");
            }
        }

        // ------------------------------------------------------------ events

        private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || FileList.SelectedIndex < 0)
            {
                return;
            }
            _selectedFile = FileList.SelectedItem as string;
            LoadEntries();
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _filter = FilterBox.Text ?? "";
        }

        private void Filter_Click(object sender, RoutedEventArgs e)
        {
            _filter = FilterBox.Text ?? "";
            LoadEntries();
        }

        private void Refresh_Click(object sender, EventArgs e)
        {
            LoadFiles();
        }

        private void Export_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_selectedFile))
            {
                MessageBox.Show(Windit.Util.L10n.T("str_select_log"), "Log", MessageBoxButton.OK);
                return;
            }
            try
            {
                string saved = LogStore.Export(_selectedFile);
                AppLog.I("logs", "exported", "log file exported to Pictures\\SavedPictures: " + saved);
                MessageBox.Show(Windit.Util.L10n.Format("str_log_exported", saved), "Log", MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                AppLog.LogException("logs", "export_failed", ex);
                MessageBox.Show(Windit.Util.L10n.Format("str_export_failed", ex.Message), "Log", MessageBoxButton.OK);
            }
        }

        private void Delete_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_selectedFile))
            {
                return;
            }
            LogStore.Delete(_selectedFile);
            AppLog.I("logs", "deleted", "log file deleted from viewer: " + _selectedFile);
            LoadFiles();
        }

        private void LevelAll_Click(object sender, EventArgs e) { SetLevel(LogLevel.Verbose); }
        private void LevelInfo_Click(object sender, EventArgs e) { SetLevel(LogLevel.Info); }
        private void LevelWarn_Click(object sender, EventArgs e) { SetLevel(LogLevel.Warn); }
        private void LevelError_Click(object sender, EventArgs e) { SetLevel(LogLevel.Error); }

        private void SetLevel(LogLevel level)
        {
            _minLevel = level;
            LoadEntries();
        }

        private void EmailSummary_Click(object sender, EventArgs e)
        {
            // Same empty-selection guard as Export_Click / Delete_Click: without
            // it ReadEntries(null) either fails silently or a zero-count summary
            // for a nonexistent file is emailed.
            if (string.IsNullOrEmpty(_selectedFile))
            {
                MessageBox.Show(Windit.Util.L10n.T("str_select_log"), "Log", MessageBoxButton.OK);
                return;
            }
            try
            {
                List<LogEntry> entries = LogStore.ReadEntries(_selectedFile, 200);
                int errors = 0;
                int warns = 0;
                foreach (LogEntry entry in entries)
                {
                    if (entry.Level >= LogLevel.Error) errors++;
                    else if (entry.Level == LogLevel.Warn) warns++;
                }
                var task = new EmailComposeTask();
                task.Subject = "Windit log " + (_selectedFile ?? "");
                task.Body = "Sessione: " + (_selectedFile ?? "") + "\n" +
                            "Voci analizzate: " + entries.Count + "\n" +
                            "Errori: " + errors + "\nWarning: " + warns + "\n\n" +
                            "(i registri completi sono in isolated storage: logs/)";
                task.Show();
            }
            catch (Exception ex)
            {
                AppLog.LogException("logs", "export", ex);
                // Give the same failure feedback as Export_Click instead of
                // leaving the button silently dead.
                MessageBox.Show(Windit.Util.L10n.Format("str_export_failed", ex.Message), "Log", MessageBoxButton.OK);
            }
        }
    }
}