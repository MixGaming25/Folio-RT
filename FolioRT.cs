using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Folio RT")]
[assembly: AssemblyProduct("Folio RT")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace FolioRT
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            SetBrowserEmulation();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args));
        }

        static void SetBrowserEmulation()
        {
            try
            {
                string exeName = Path.GetFileName(Assembly.GetExecutingAssembly().Location);
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(
                    @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION"))
                {
                    if (key != null) key.SetValue(exeName, 11001, RegistryValueKind.DWord);
                }
            }
            catch { }
        }
    }

    public class DocEntry
    {
        public string FilePath;
        public string Title;
        public string Content;
        public bool IsWelcome;
    }

    public class MainForm : Form
    {
        private List<DocEntry> _docs = new List<DocEntry>();
        private DocEntry _activeDoc;
        private bool _darkTheme = false;
        private bool _sourceMode = false;
        private int _fontSize = 16;
        private string _fontFamily = "Segoe UI, sans-serif";
        private FileSystemWatcher _watcher;

        private TabControl _sideTabs;
        private ListView _libraryList;
        private ListBox _outlineList;
        private TextBox _filterBox;
        private WebBrowser _browser;
        private TextBox _sourceBox;
        private Panel _findPanel;
        private TextBox _findBox;
        private ToolStripStatusLabel _statusFile;
        private ToolStripStatusLabel _statusStats;
        private Button _btnTheme;
        private Button _btnSource;
        private Label _lblFontSize;
        private List<string> _headingAnchors = new List<string>();

        private string LibraryStorePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "folio-rt-library.txt"); }
        }

        public MainForm(string[] startupFiles)
        {
            Text = "Folio RT";
            Width = 1024;
            Height = 680;
            MinimumSize = new Size(720, 480);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);

            try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }

            BuildUI();
            LoadSavedLibrary();

            if (startupFiles != null)
            {
                foreach (string f in startupFiles)
                {
                    if (File.Exists(f)) OpenDocumentFromPath(Path.GetFullPath(f), false);
                }
            }

            if (_docs.Count == 0)
            {
                DocEntry welcome = CreateWelcomeDoc();
                _docs.Add(welcome);
                SelectDocument(welcome);
            }
            else
            {
                SelectDocument(_docs[_docs.Count - 1]);
            }
        }

        private void BuildUI()
        {
            // Top Toolbar
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 6) };
            Button btnOpen = new Button { Text = "Open .md...", Width = 92, Height = 27, Left = 8, Top = 6 };
            btnOpen.Click += delegate { PromptOpenFiles(); };

            Button btnReload = new Button { Text = "Reload", Width = 66, Height = 27, Left = 106, Top = 6 };
            btnReload.Click += delegate { ReloadActiveDocument(); };

            _btnTheme = new Button { Text = "Dark Theme", Width = 88, Height = 27, Left = 178, Top = 6 };
            _btnTheme.Click += delegate
            {
                _darkTheme = !_darkTheme;
                _btnTheme.Text = _darkTheme ? "Warm Paper" : "Dark Theme";
                RenderActiveDocument(true);
            };

            Button btnSmaller = new Button { Text = "A-", Width = 34, Height = 27, Left = 274, Top = 6 };
            btnSmaller.Click += delegate { _fontSize = Math.Max(12, _fontSize - 1); _lblFontSize.Text = _fontSize + "px"; RenderActiveDocument(true); };

            _lblFontSize = new Label { Text = _fontSize + "px", Width = 38, Height = 27, Left = 310, Top = 6, TextAlign = ContentAlignment.MiddleCenter };

            Button btnLarger = new Button { Text = "A+", Width = 34, Height = 27, Left = 350, Top = 6 };
            btnLarger.Click += delegate { _fontSize = Math.Min(24, _fontSize + 1); _lblFontSize.Text = _fontSize + "px"; RenderActiveDocument(true); };

            ComboBox cmbFont = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105, Left = 392, Top = 7 };
            cmbFont.Items.AddRange(new object[] { "Sans Serif", "Serif (Georgia)", "Monospace" });
            cmbFont.SelectedIndex = 0;
            cmbFont.SelectedIndexChanged += delegate
            {
                if (cmbFont.SelectedIndex == 1) _fontFamily = "Georgia, 'Times New Roman', serif";
                else if (cmbFont.SelectedIndex == 2) _fontFamily = "Consolas, 'Courier New', monospace";
                else _fontFamily = "'Segoe UI', sans-serif";
                RenderActiveDocument(true);
            };

            _btnSource = new Button { Text = "Source", Width = 68, Height = 27, Left = 505, Top = 6 };
            _btnSource.Click += delegate
            {
                _sourceMode = !_sourceMode;
                _btnSource.Text = _sourceMode ? "Reader" : "Source";
                RenderActiveDocument(false);
            };

            Button btnFind = new Button { Text = "Find", Width = 58, Height = 27, Left = 579, Top = 6 };
            btnFind.Click += delegate { ToggleFindBar(true); };

            topBar.Controls.AddRange(new Control[] { btnOpen, btnReload, _btnTheme, btnSmaller, _lblFontSize, btnLarger, cmbFont, _btnSource, btnFind });

            // Find Bar
            _findPanel = new Panel { Dock = DockStyle.Top, Height = 34, Visible = false, Padding = new Padding(8, 4, 8, 4) };
            Label lblFind = new Label { Text = "Find:", Width = 38, Top = 8, Left = 8 };
            _findBox = new TextBox { Width = 220, Top = 5, Left = 48 };
            _findBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; FindInPage(_findBox.Text); }
                else if (e.KeyCode == Keys.Escape) { ToggleFindBar(false); }
            };
            Button btnFindNext = new Button { Text = "Next", Width = 58, Height = 24, Top = 4, Left = 274 };
            btnFindNext.Click += delegate { FindInPage(_findBox.Text); };
            Button btnFindClose = new Button { Text = "Close", Width = 58, Height = 24, Top = 4, Left = 338 };
            btnFindClose.Click += delegate { ToggleFindBar(false); };
            _findPanel.Controls.AddRange(new Control[] { lblFind, _findBox, btnFindNext, btnFindClose });

            // Status Bar
            StatusStrip status = new StatusStrip();
            _statusFile = new ToolStripStatusLabel("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            _statusStats = new ToolStripStatusLabel("0 words · 1 min read");
            status.Items.AddRange(new ToolStripItem[] { _statusFile, _statusStats });

            // Main Split Container
            SplitContainer split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 270,
                FixedPanel = FixedPanel.Panel1
            };

            // Left Sidebar Tabs (Library + Outline)
            _sideTabs = new TabControl { Dock = DockStyle.Fill };
            TabPage tabLib = new TabPage("Library") { Padding = new Padding(6) };
            TabPage tabOutline = new TabPage("Outline") { Padding = new Padding(6) };

            Panel filterPanel = new Panel { Dock = DockStyle.Top, Height = 28 };
            _filterBox = new TextBox { Dock = DockStyle.Fill };
            _filterBox.TextChanged += delegate { RefreshLibraryList(); };
            Label lblFilter = new Label { Text = "Filter:", Dock = DockStyle.Left, Width = 40, TextAlign = ContentAlignment.MiddleLeft };
            filterPanel.Controls.Add(_filterBox);
            filterPanel.Controls.Add(lblFilter);

            _libraryList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = false
            };
            _libraryList.Columns.Add("Document", 145);
            _libraryList.Columns.Add("Size", 55);
            _libraryList.Columns.Add("Modified", 75);
            _libraryList.SelectedIndexChanged += delegate
            {
                if (_libraryList.SelectedItems.Count > 0)
                {
                    DocEntry doc = _libraryList.SelectedItems[0].Tag as DocEntry;
                    if (doc != null && doc != _activeDoc) SelectDocument(doc);
                }
            };

            Panel libBottom = new Panel { Dock = DockStyle.Bottom, Height = 32, Padding = new Padding(0, 4, 0, 0) };
            Button btnRemove = new Button { Text = "Remove Selected", Dock = DockStyle.Left, Width = 115 };
            btnRemove.Click += delegate { RemoveSelectedDocument(); };
            Button btnClear = new Button { Text = "Clear All", Dock = DockStyle.Right, Width = 75 };
            btnClear.Click += delegate
            {
                _docs.Clear();
                DocEntry w = CreateWelcomeDoc();
                _docs.Add(w);
                SaveLibrary();
                SelectDocument(w);
            };
            libBottom.Controls.AddRange(new Control[] { btnRemove, btnClear });

            tabLib.Controls.Add(_libraryList);
            tabLib.Controls.Add(filterPanel);
            tabLib.Controls.Add(libBottom);

            _outlineList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            _outlineList.SelectedIndexChanged += delegate
            {
                int idx = _outlineList.SelectedIndex;
                if (idx >= 0 && idx < _headingAnchors.Count && _browser.Document != null)
                {
                    HtmlElement el = _browser.Document.GetElementById(_headingAnchors[idx]);
                    if (el != null) el.ScrollIntoView(true);
                }
            };
            tabOutline.Controls.Add(_outlineList);

            _sideTabs.TabPages.Add(tabLib);
            _sideTabs.TabPages.Add(tabOutline);
            split.Panel1.Controls.Add(_sideTabs);

            // Right Reader Pane
            _browser = new WebBrowser
            {
                Dock = DockStyle.Fill,
                AllowWebBrowserDrop = true,
                IsWebBrowserContextMenuEnabled = true,
                ScriptErrorsSuppressed = true
            };
            _browser.Navigating += (s, e) =>
            {
                string url = e.Url.ToString();
                if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    try { System.Diagnostics.Process.Start(url); } catch { }
                }
            };

            _sourceBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = true,
                Font = new Font("Consolas", 10F),
                Visible = false
            };

            split.Panel2.Controls.Add(_browser);
            split.Panel2.Controls.Add(_sourceBox);

            Controls.Add(split);
            Controls.Add(_findPanel);
            Controls.Add(topBar);
            Controls.Add(status);

            AllowDrop = true;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) =>
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null)
                {
                    foreach (string f in files) OpenDocumentFromPath(f, true);
                }
            };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.O)) { PromptOpenFiles(); return true; }
            if (keyData == (Keys.Control | Keys.F)) { ToggleFindBar(true); return true; }
            if (keyData == Keys.F5) { ReloadActiveDocument(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void PromptOpenFiles()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Open Markdown in Folio RT";
                dlg.Filter = "Markdown & Text (*.md;*.markdown;*.mdown;*.mkd;*.txt)|*.md;*.markdown;*.mdown;*.mkd;*.txt|All files (*.*)|*.*";
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (string f in dlg.FileNames) OpenDocumentFromPath(f, true);
                }
            }
        }

        private void OpenDocumentFromPath(string path, bool selectAfter)
        {
            try
            {
                if (!File.Exists(path)) return;
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".md" && ext != ".markdown" && ext != ".mdown" && ext != ".mkd" && ext != ".txt") return;

                string content = File.ReadAllText(path, Encoding.UTF8);
                DocEntry existing = _docs.Find(d => string.Equals(d.FilePath, path, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    existing.Content = content;
                    if (selectAfter) SelectDocument(existing);
                }
                else
                {
                    DocEntry entry = new DocEntry
                    {
                        FilePath = path,
                        Title = Path.GetFileName(path),
                        Content = content,
                        IsWelcome = false
                    };
                    _docs.Add(entry);
                    SaveLibrary();
                    if (selectAfter) SelectDocument(entry);
                    else RefreshLibraryList();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open file:\n" + ex.Message, "Folio RT", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SelectDocument(DocEntry doc)
        {
            _activeDoc = doc;
            Text = doc.Title + " — Folio RT";
            _statusFile.Text = string.IsNullOrEmpty(doc.FilePath) ? "Built-in guide" : doc.FilePath;
            RefreshLibraryList();
            SetupFileWatcher(doc.FilePath);
            RenderActiveDocument(false);
        }

        private void ReloadActiveDocument()
        {
            if (_activeDoc == null || string.IsNullOrEmpty(_activeDoc.FilePath) || !File.Exists(_activeDoc.FilePath)) return;
            _activeDoc.Content = File.ReadAllText(_activeDoc.FilePath, Encoding.UTF8);
            RefreshLibraryList();
            RenderActiveDocument(true);
        }

        private void RemoveSelectedDocument()
        {
            if (_libraryList.SelectedItems.Count == 0) return;
            DocEntry doc = _libraryList.SelectedItems[0].Tag as DocEntry;
            if (doc == null) return;
            _docs.Remove(doc);
            if (_docs.Count == 0) _docs.Add(CreateWelcomeDoc());
            SaveLibrary();
            if (_activeDoc == doc) SelectDocument(_docs[0]);
            else RefreshLibraryList();
        }

        private void RefreshLibraryList()
        {
            string filter = (_filterBox.Text ?? "").Trim().ToLowerInvariant();
            _libraryList.BeginUpdate();
            _libraryList.Items.Clear();
            foreach (DocEntry doc in _docs)
            {
                if (filter.Length > 0 && !doc.Title.ToLowerInvariant().Contains(filter)) continue;
                string sizeStr = "-";
                string dateStr = "-";
                if (!string.IsNullOrEmpty(doc.FilePath) && File.Exists(doc.FilePath))
                {
                    FileInfo fi = new FileInfo(doc.FilePath);
                    sizeStr = fi.Length < 1024 ? fi.Length + " B" : (fi.Length / 1024.0).ToString("0.0") + " KB";
                    dateStr = fi.LastWriteTime.ToString("dd/MM/yy");
                }
                ListViewItem item = new ListViewItem(new string[] { doc.Title, sizeStr, dateStr });
                item.Tag = doc;
                if (doc == _activeDoc)
                {
                    item.BackColor = Color.FromArgb(230, 235, 223);
                    item.ForeColor = Color.FromArgb(69, 100, 77);
                }
                _libraryList.Items.Add(item);
            }
            _libraryList.EndUpdate();
        }

        private void SetupFileWatcher(string filePath)
        {
            if (_watcher != null) { _watcher.Dispose(); _watcher = null; }
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            try
            {
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(filePath), Path.GetFileName(filePath));
                _watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size;
                _watcher.Changed += (s, e) =>
                {
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            System.Threading.Thread.Sleep(80);
                            ReloadActiveDocument();
                        });
                    }
                    catch { }
                };
                _watcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        private void RenderActiveDocument(bool keepScroll)
        {
            if (_activeDoc == null) return;

            int wordCount = Regex.Matches(_activeDoc.Content, @"\S+").Count;
            int readMins = Math.Max(1, (int)Math.Ceiling(wordCount / 220.0));
            _statusStats.Text = wordCount + " words · " + readMins + " min read";

            if (_sourceMode)
            {
                _browser.Visible = false;
                _sourceBox.Visible = true;
                _sourceBox.BackColor = _darkTheme ? Color.FromArgb(28, 33, 30) : Color.FromArgb(252, 251, 248);
                _sourceBox.ForeColor = _darkTheme ? Color.FromArgb(226, 229, 219) : Color.FromArgb(48, 58, 51);
                _sourceBox.Text = _activeDoc.Content.Replace("\r\n", "\n").Replace("\n", "\r\n");
                return;
            }

            _sourceBox.Visible = false;
            _browser.Visible = true;

            int scrollY = 0;
            if (keepScroll && _browser.Document != null && _browser.Document.Body != null)
            {
                scrollY = _browser.Document.Body.ScrollTop;
                if (scrollY == 0 && _browser.Document.DomDocument != null)
                {
                    try { scrollY = _browser.Document.GetElementsByTagName("html")[0].ScrollTop; } catch { }
                }
            }

            List<string> outlineLabels = new List<string>();
            _headingAnchors.Clear();
            string bodyHtml = SimpleMarkdown.ToHtml(_activeDoc.Content, outlineLabels, _headingAnchors);

            _outlineList.Items.Clear();
            foreach (string label in outlineLabels) _outlineList.Items.Add(label);

            string baseTag = "";
            if (!string.IsNullOrEmpty(_activeDoc.FilePath))
            {
                string dirUri = new Uri(Path.GetDirectoryName(_activeDoc.FilePath) + Path.DirectorySeparatorChar).AbsoluteUri;
                baseTag = "<base href=\"" + WebUtility.HtmlEncode(dirUri) + "\">";
            }

            string html = BuildFullHtml(bodyHtml, baseTag);
            _browser.DocumentText = html;

            if (keepScroll && scrollY > 0)
            {
                WebBrowserDocumentCompletedEventHandler handler = null;
                handler = (s, e) =>
                {
                    _browser.DocumentCompleted -= handler;
                    if (_browser.Document != null && _browser.Document.Window != null)
                        _browser.Document.Window.ScrollTo(0, scrollY);
                };
                _browser.DocumentCompleted += handler;
            }
        }

        private string BuildFullHtml(string bodyHtml, string baseTag)
        {
            // Exact Folio palette from style.css compiled statically for IE11 on Windows RT
            string bg = _darkTheme ? "#1c211e" : "#fcfbf8";
            string text = _darkTheme ? "#e2e5db" : "#303a33";
            string secondary = _darkTheme ? "#a7b0a2" : "#74796f";
            string muted = _darkTheme ? "#8e998d" : "#8b8d83";
            string line = _darkTheme ? "#303a31" : "#e6e7df";
            string green = _darkTheme ? "#b2c7a5" : "#45644d";
            string greenSoft = _darkTheme ? "#303d30" : "#e6ebdf";
            string codeBg = _darkTheme ? "#242c26" : "#f1f2ec";
            string eyebrowText = _activeDoc.IsWelcome ? "A GOOD PLACE TO BEGIN" : "YOUR WORDS, A LITTLE MORE BEAUTIFUL";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">");
            sb.AppendLine(baseTag);
            sb.AppendLine("<style>");
            sb.AppendFormat("body {{ margin:0; padding:44px 48px 60px; background:{0}; color:{1}; font-family:{2}; font-size:{3}px; line-height:1.8; }}\n", bg, text, _fontFamily, _fontSize);
            sb.AppendLine(".wrap { max-width:730px; margin:0 auto; }");
            sb.AppendFormat(".eyebrow {{ font-size:10px; letter-spacing:1.6px; color:{0}; font-weight:bold; margin-bottom:20px; }}\n", green);
            sb.AppendFormat("h1 {{ font-family:Georgia,'Times New Roman',serif; font-weight:normal; font-size:2.4em; line-height:1.15; margin:0 0 22px; color:{0}; }}\n", text);
            sb.AppendFormat("h2 {{ font-size:1.3em; font-weight:600; margin:38px 0 14px; color:{0}; }}\n", text);
            sb.AppendFormat("h3 {{ font-size:1.08em; font-weight:600; margin:28px 0 10px; color:{0}; }}\n", text);
            sb.AppendFormat("h4,h5,h6 {{ font-size:1em; font-weight:600; margin:22px 0 8px; color:{0}; }}\n", text);
            sb.AppendFormat("p {{ margin:0 0 18px; color:{0}; font-size:0.92em; }}\n", secondary);
            sb.AppendFormat("strong {{ color:{0}; font-weight:600; }}\n", text);
            sb.AppendFormat("a {{ color:{0}; }}\n", green);
            sb.AppendFormat("hr {{ border:0; border-top:1px solid {0}; margin:32px 0; }}\n", line);
            sb.AppendFormat("blockquote {{ margin:24px 0; padding:14px 20px; border-left:3px solid {0}; background:{1}; color:{0}; }}\n", green, greenSoft);
            sb.AppendFormat("blockquote p {{ color:{0}; margin:0; }}\n", green);
            sb.AppendFormat("ul,ol {{ padding-left:24px; margin:14px 0 22px; color:{0}; font-size:0.92em; }}\n", secondary);
            sb.AppendLine("li { margin:7px 0; }");
            sb.AppendFormat("code {{ font-family:Consolas,'Courier New',monospace; background:{0}; border:1px solid {1}; padding:2px 5px; font-size:0.84em; color:{2}; }}\n", codeBg, line, green);
            sb.AppendFormat("pre {{ background:{0}; border:1px solid {1}; padding:16px 18px; margin:22px 0; overflow-x:auto; line-height:1.6; }}\n", codeBg, line);
            sb.AppendFormat("pre code {{ border:0; background:transparent; padding:0; color:{0}; font-size:0.84em; }}\n", text);
            sb.AppendFormat("table {{ width:100%; border-collapse:collapse; margin:22px 0; font-size:0.86em; border:1px solid {0}; }}\n", line);
            sb.AppendFormat("th {{ background:{0}; color:{1}; font-weight:600; text-align:left; padding:10px 14px; border-bottom:1px solid {2}; }}\n", codeBg, text, line);
            sb.AppendFormat("td {{ color:{0}; padding:10px 14px; border-bottom:1px solid {1}; }}\n", secondary, line);
            sb.AppendLine("img { max-width:100%; height:auto; }");
            sb.AppendFormat(".end {{ text-align:center; margin-top:48px; color:{0}; font-size:12px; letter-spacing:2px; }}\n", muted);
            sb.AppendLine("</style></head><body><div class=\"wrap\">");
            sb.AppendFormat("<div class=\"eyebrow\">— &nbsp;{0}</div>\n", eyebrowText);
            sb.AppendLine(bodyHtml);
            sb.AppendLine("<div class=\"end\">· · ·</div></div></body></html>");
            return sb.ToString();
        }

        private void ToggleFindBar(bool show)
        {
            _findPanel.Visible = show;
            if (show) { _findBox.Focus(); _findBox.SelectAll(); }
        }

        private void FindInPage(string query)
        {
            if (string.IsNullOrEmpty(query)) return;
            if (_sourceMode)
            {
                int start = _sourceBox.SelectionStart + _sourceBox.SelectionLength;
                int idx = _sourceBox.Text.IndexOf(query, start, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) idx = _sourceBox.Text.IndexOf(query, 0, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) { _sourceBox.Select(idx, query.Length); _sourceBox.ScrollToCaret(); }
                return;
            }
            if (_browser.Document != null && _browser.Document.DomDocument != null)
            {
                try
                {
                    dynamic doc = _browser.Document.DomDocument;
                    dynamic range = doc.body.createTextRange();
                    if (range.findText(query, 1000000, 0))
                    {
                        range.select();
                        range.scrollIntoView(true);
                    }
                }
                catch { }
            }
        }

        private void LoadSavedLibrary()
        {
            try
            {
                if (!File.Exists(LibraryStorePath)) return;
                foreach (string line in File.ReadAllLines(LibraryStorePath, Encoding.UTF8))
                {
                    string p = line.Trim();
                    if (p.Length > 0 && File.Exists(p)) OpenDocumentFromPath(p, false);
                }
            }
            catch { }
        }

        private void SaveLibrary()
        {
            try
            {
                List<string> paths = new List<string>();
                foreach (DocEntry d in _docs)
                {
                    if (!string.IsNullOrEmpty(d.FilePath)) paths.Add(d.FilePath);
                }
                File.WriteAllLines(LibraryStorePath, paths.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        private DocEntry CreateWelcomeDoc()
        {
            return new DocEntry
            {
                Title = "Welcome to Folio RT.md",
                IsWelcome = true,
                Content =
                    "# Welcome to Folio RT\n\n" +
                    "A quiet, offline Markdown reading room built natively for **Windows RT**.\n\n" +
                    "> Good words deserve a little breathing room.\n\n" +
                    "## Quick Start\n\n" +
                    "- Click **Open .md...** (or press `Ctrl+O`) to open Markdown or text files.\n" +
                    "- Drag and drop `.md` files straight onto this window.\n" +
                    "- Switch between **Warm Paper** and **Dark Theme** in the toolbar.\n" +
                    "- Use the **Outline** tab on the left to jump between document headings.\n" +
                    "- Edit an open file in another app and Folio RT refreshes it automatically.\n\n" +
                    "## Supported Markdown\n\n" +
                    "| Feature | Syntax |\n" +
                    "| :--- | :--- |\n" +
                    "| Headings | `# H1`, `## H2`, `### H3` |\n" +
                    "| Emphasis | `**bold**`, `*italic*`, `~~strike~~` |\n" +
                    "| Code | `` `inline` `` and fenced ` ``` ` blocks |\n" +
                    "| Task Lists | `- [x] Done` and `- [ ] Todo` |\n"
            };
        }
    }

    // Zero-dependency Markdown-to-HTML converter tailored for Folio RT
    public static class SimpleMarkdown
    {
        public static string ToHtml(string md, List<string> outlineLabels, List<string> headingAnchors)
        {
            string[] lines = md.Replace("\r\n", "\n").Split('\n');
            StringBuilder html = new StringBuilder();
            bool inCode = false;
            bool inUl = false;
            bool inOl = false;
            bool inTable = false;
            int headingCounter = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                // Fenced code blocks
                if (trimmed.StartsWith("```"))
                {
                    CloseLists(html, ref inUl, ref inOl);
                    CloseTable(html, ref inTable);
                    if (!inCode) { html.AppendLine("<pre><code>"); inCode = true; }
                    else { html.AppendLine("</code></pre>"); inCode = false; }
                    continue;
                }
                if (inCode)
                {
                    html.AppendLine(WebUtility.HtmlEncode(line));
                    continue;
                }

                // Blank line
                if (trimmed.Length == 0)
                {
                    CloseLists(html, ref inUl, ref inOl);
                    CloseTable(html, ref inTable);
                    continue;
                }

                // Horizontal rule
                if (Regex.IsMatch(trimmed, @"^(-{3,}|\*{3,}|_{3,})$"))
                {
                    CloseLists(html, ref inUl, ref inOl);
                    CloseTable(html, ref inTable);
                    html.AppendLine("<hr>");
                    continue;
                }

                // Headings
                Match hm = Regex.Match(trimmed, @"^(#{1,6})\s+(.*)$");
                if (hm.Success)
                {
                    CloseLists(html, ref inUl, ref inOl);
                    CloseTable(html, ref inTable);
                    int level = hm.Groups[1].Value.Length;
                    string rawTitle = hm.Groups[2].Value.Trim();
                    string anchor = "sec-" + (++headingCounter);
                    if (level >= 2 && level <= 3)
                    {
                        outlineLabels.Add((level == 3 ? "   " : "") + rawTitle);
                        headingAnchors.Add(anchor);
                    }
                    html.AppendFormat("<h{0} id=\"{1}\">{2}</h{0}>\n", level, anchor, FormatInline(rawTitle));
                    continue;
                }

                // Blockquotes
                if (trimmed.StartsWith(">"))
                {
                    CloseLists(html, ref inUl, ref inOl);
                    CloseTable(html, ref inTable);
                    string qText = trimmed.Substring(1).Trim();
                    html.AppendFormat("<blockquote><p>{0}</p></blockquote>\n", FormatInline(qText));
                    continue;
                }

                // Tables
                if (trimmed.StartsWith("|") && trimmed.EndsWith("|"))
                {
                    CloseLists(html, ref inUl, ref inOl);
                    string inner = trimmed.Substring(1, trimmed.Length - 2);
                    string[] cells = inner.Split('|');
                    bool isSeparator = true;
                    foreach (string c in cells)
                    {
                        if (!Regex.IsMatch(c.Trim(), @"^:?-{2,}:?$")) { isSeparator = false; break; }
                    }
                    if (isSeparator) continue;

                    if (!inTable)
                    {
                        html.AppendLine("<table><thead><tr>");
                        foreach (string c in cells) html.AppendFormat("<th>{0}</th>", FormatInline(c.Trim()));
                        html.AppendLine("</tr></thead><tbody>");
                        inTable = true;
                    }
                    else
                    {
                        html.AppendLine("<tr>");
                        foreach (string c in cells) html.AppendFormat("<td>{0}</td>", FormatInline(c.Trim()));
                        html.AppendLine("</tr>");
                    }
                    continue;
                }
                CloseTable(html, ref inTable);

                // Unordered & Task Lists
                Match ulm = Regex.Match(trimmed, @"^[-*+]\s+(.*)$");
                if (ulm.Success)
                {
                    if (inOl) { html.AppendLine("</ol>"); inOl = false; }
                    if (!inUl) { html.AppendLine("<ul>"); inUl = true; }
                    string item = ulm.Groups[1].Value;
                    if (item.StartsWith("[ ] "))
                        html.AppendFormat("<li style=\"list-style:none\"><input type=\"checkbox\" disabled> {0}</li>\n", FormatInline(item.Substring(4)));
                    else if (item.StartsWith("[x] ") || item.StartsWith("[X] "))
                        html.AppendFormat("<li style=\"list-style:none\"><input type=\"checkbox\" checked disabled> {0}</li>\n", FormatInline(item.Substring(4)));
                    else
                        html.AppendFormat("<li>{0}</li>\n", FormatInline(item));
                    continue;
                }

                // Ordered Lists
                Match olm = Regex.Match(trimmed, @"^\d+\.\s+(.*)$");
                if (olm.Success)
                {
                    if (inUl) { html.AppendLine("</ul>"); inUl = false; }
                    if (!inOl) { html.AppendLine("<ol>"); inOl = true; }
                    html.AppendFormat("<li>{0}</li>\n", FormatInline(olm.Groups[1].Value));
                    continue;
                }

                CloseLists(html, ref inUl, ref inOl);
                html.AppendFormat("<p>{0}</p>\n", FormatInline(trimmed));
            }

            if (inCode) html.AppendLine("</code></pre>");
            CloseLists(html, ref inUl, ref inOl);
            CloseTable(html, ref inTable);
            return html.ToString();
        }

        private static void CloseLists(StringBuilder html, ref bool inUl, ref bool inOl)
        {
            if (inUl) { html.AppendLine("</ul>"); inUl = false; }
            if (inOl) { html.AppendLine("</ol>"); inOl = false; }
        }

        private static void CloseTable(StringBuilder html, ref bool inTable)
        {
            if (inTable) { html.AppendLine("</tbody></table>"); inTable = false; }
        }

        private static string FormatInline(string text)
        {
            string s = WebUtility.HtmlEncode(text);
            // Inline code
            s = Regex.Replace(s, @"`([^`]+)`", "<code>$1</code>");
            // Images ![alt](src)
            s = Regex.Replace(s, @"!\[([^\]]*)\]\(([^)]+)\)", "<img src=\"$2\" alt=\"$1\">");
            // Links [label](url)
            s = Regex.Replace(s, @"\[([^\]]+)\]\(([^)]+)\)", "<a href=\"$2\">$1</a>");
            // Bold, Italic, Strikethrough
            s = Regex.Replace(s, @"\*\*([^*]+)\*\*", "<strong>$1</strong>");
            s = Regex.Replace(s, @"\*([^*]+)\*", "<em>$1</em>");
            s = Regex.Replace(s, @"~~([^~]+)~~", "<del>$1</del>");
            return s;
        }
    }
}
