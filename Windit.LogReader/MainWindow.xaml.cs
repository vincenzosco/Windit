using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Windit.LogReader
{
    /// <summary>
    /// Main window of the desktop log reader.
    ///
    /// Workflow: copy the phone app's isolated storage to the PC with
    ///   isetool.exe ts xd {ProductID} C:\logs\redditwp81
    /// (see docs/LOGGING.md), then open that folder here. All *.jsonl files are
    /// parsed into records which can be filtered by level, text and session.
    /// </summary>
    public partial class MainWindow : Window
    {
        private const string AllFiles = "(tutti i file)";

        private List<LogRecord> _all = new List<LogRecord>();
        private List<LogRecord> _filtered = new List<LogRecord>();
        private string _folder;
        private string _loadWarning;
        private bool _loading;

        public MainWindow()
        {
            InitializeComponent();
            string[] args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && Directory.Exists(args[1]))
            {
                Loaded += delegate { LoadFolder(args[1]); };
            }
        }

        // ------------------------------------------------------------ loading

        private void OpenButton_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Seleziona la cartella con i log esportati dall'app (isolated storage → logs)";
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    LoadFolder(dialog.SelectedPath);
                }
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_folder))
            {
                LoadFolder(_folder);
            }
        }

        private void LoadFolder(string folder)
        {
            _folder = folder;
            PathBox.Text = folder;
            StatusText.Text = "Caricamento in corso…";

            var warnings = new List<string>();
            List<string> files = LogParser.FindLogFiles(folder, warnings);
            _all = new List<LogRecord>();
            foreach (string file in files)
            {
                _all.AddRange(LogParser.ParseFile(file, folder, warnings));
            }
            // Records without a usable timestamp are grouped after the timed ones
            // instead of being ordered by a fabricated clock value.
            _all = _all.OrderBy(r => r.TimestampKnown ? 0 : 1).ThenBy(r => r.TimestampUtc).ToList();
            // Surface skipped entries so an empty result is distinguishable from
            // a failed scan.
            _loadWarning = warnings.Count == 0
                ? null
                : "ATTENZIONE: saltati elementi non leggibili: " + string.Join(", ", warnings.ToArray());

            _loading = true;
            FileList.Items.Clear();
            FileList.Items.Add(AllFiles);
            foreach (string name in _all.Select(r => r.FileName).Distinct().OrderBy(n => n))
            {
                FileList.Items.Add(name);
            }
            FileList.SelectedIndex = 0;
            _loading = false;

            ApplyFilter();
        }

        // ------------------------------------------------------------ filtering

        private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_loading)
            {
                ApplyFilter();
            }
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (!_loading)
            {
                ApplyFilter();
            }
        }

        private void ApplyFilter()
        {
            int minRank = 0;
            switch (LevelCombo.SelectedIndex)
            {
                case 1: minRank = 2; break;   // show info and above
                case 2: minRank = 3; break;   // show warnings and above
                case 3: minRank = 4; break;   // show errors only
                default: minRank = 0; break;
            }
            string search = (SearchBox.Text ?? "").Trim().ToLowerInvariant();
            string fileFilter = FileList.SelectedItem as string;

            _filtered = _all.Where(r =>
                r.LevelRank >= minRank &&
                (fileFilter == null || fileFilter == AllFiles || r.FileName == fileFilter) &&
                (search.Length == 0 ||
                 (r.Message ?? "").ToLowerInvariant().Contains(search) ||
                 (r.Event ?? "").ToLowerInvariant().Contains(search) ||
                 (r.Category ?? "").ToLowerInvariant().Contains(search) ||
                 (r.Level ?? "").ToLowerInvariant().Contains(search) ||
                 (r.DataText ?? "").ToLowerInvariant().Contains(search))
            ).ToList();

            RecordsGrid.ItemsSource = _filtered;
            StatusText.Text = _filtered.Count + " voci visualizzate su " + _all.Count +
                              " (" + _all.Select(r => r.FileName).Distinct().Count() + " file) — cartella: " + (_folder ?? "-") +
                              (string.IsNullOrEmpty(_loadWarning) ? "" : " — " + _loadWarning);
        }

        private void Record_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LogRecord record = RecordsGrid.SelectedItem as LogRecord;
            DetailBox.Text = record == null ? "" : record.DetailText;
        }

        // ------------------------------------------------------------ export

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_filtered.Count == 0)
            {
                MessageBox.Show("Nessuna voce da esportare.", "Esporta CSV", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog();
            dialog.Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*";
            dialog.FileName = "redditwp81-log-export.csv";
            if (dialog.ShowDialog() != true)
            {
                return;
            }
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("time_utc;level;category;event;message;session;seq;file;line;data");
                foreach (LogRecord record in _filtered)
                {
                    sb.AppendLine(string.Join(";", new string[]
                    {
                        // Unknown timestamps are exported as an empty cell
                        // instead of a fabricated time.
                        Csv(record.TimestampKnown ? record.TimestampUtc.ToString("o") : ""),
                        Csv(record.Level),
                        Csv(record.Category),
                        Csv(record.Event),
                        Csv(record.Message),
                        Csv(record.SessionId),
                        record.Sequence.ToString(),
                        Csv(record.FileName),
                        record.LineNumber.ToString(),
                        Csv(record.DataText)
                    }));
                }
                File.WriteAllText(dialog.FileName, sb.ToString(), Encoding.UTF8);
                StatusText.Text = "Esportate " + _filtered.Count + " voci in " + dialog.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Esportazione fallita: " + ex.Message, "Esporta CSV", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string Csv(string value)
        {
            if (value == null)
            {
                return "";
            }
            string s = value;
            // Neutralize spreadsheet formula injection: values starting with
            // '=', '+', '-', '@' or a tab would be evaluated as a formula when
            // the CSV is opened in Excel/LibreOffice, so prefix a single quote.
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t'))
            {
                s = "'" + s;
            }
            s = s.Replace("\"", "\"\"");
            if (s.Contains(";") || s.Contains("\"") || s.Contains("\n") || s.Contains("\r"))
            {
                return "\"" + s + "\"";
            }
            return s;
        }
    }
}