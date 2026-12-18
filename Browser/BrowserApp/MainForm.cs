using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BrowserApp
{
    public class MainForm : Form
    {
        // -- Native Windows Dragging API Hooks --
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HT_CAPTION = 0x2;

        // -- UI Components --
        private TabControl tabControl = null!;
        private TextBox txtAddress = null!;
        private Panel titleBarPanel = null!;
        private TableLayoutPanel navPanel = null!;
        private FlowLayoutPanel bookmarksPanel = null!;
        private ContextMenuStrip settingsMenu = null!;
        private ContextMenuStrip bookmarkContextMenu = null!;

        // -- Buttons --
        private Button btnBack = null!;
        private Button btnForward = null!;
        private Button btnRefresh = null!;
        private Button btnGo = null!;
        private Button btnNewTab = null!;
        private Button btnSettings = null!;
        private Button btnWinMin = null!;
        private Button btnWinMax = null!;
        private Button btnWinClose = null!;

        // -- Browser Runtime Logic State Settings --
        private bool isAdBlockPaused = false;
        private List<Bookmark> bookmarks = new List<Bookmark>();
        private readonly string bookmarksFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FirefoxGreenBrowser", "bookmarks.json");

        // -- Custom Firefox-Inspired Dark Green Palettes --
        private readonly Color DarkGreenBg = Color.FromArgb(24, 38, 26);
        private readonly Color ForestGreenAccent = Color.FromArgb(34, 61, 38);
        private readonly Color ActiveTabGreen = Color.FromArgb(46, 89, 53);
        private readonly Color TextLight = Color.FromArgb(230, 240, 232);
        private readonly Color AlertRed = Color.FromArgb(80, 30, 30);

        private readonly string[] AdBlockRules = new string[]
        {
            "googlesyndication.com", "doubleclick.net", "googleadservices.com",
            "pagead2", "adservice.google", "ytimg.com/vi/", "ads.",
            "adsystem", "amazon-adsystem"
        };

        private const string YouTubeAutoSkipScript = @"
            setInterval(() => {
                const skipBtn = document.querySelector('.ytp-ad-skip-button, .ytp-ad-skip-button-modern');
                if (skipBtn) { skipBtn.click(); console.log('Ad Skipped'); }
                
                const ad = document.querySelector('.ad-showing');
                const video = document.querySelector('video');
                if (ad && video && !isNaN(video.duration)) {
                    video.currentTime = video.duration;
                    console.log('Ad Fast-Forwarded');
                }
            }, 500);
        ";

        public MainForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.Text = "Firefox Green Custom";
            this.Width = 1280;
            this.Height = 850;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = DarkGreenBg;
            this.DoubleBuffered = true;

            // 1. Assigns your physical icon directly from your exact path [Profile Citations Omitted]
            this.Icon = LoadProjectIcon();

            this.KeyPreview = true;
            this.KeyDown += MainForm_KeyDown;

            // Fixes missing buttons: Triggers dynamic repositioning calculation only after window frame sizes finalize
            this.Load += MainForm_Load;
            this.Resize += MainForm_Resize;

            TableLayoutPanel mainLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this.Controls.Add(mainLayout);

            InitializeTitleBar(mainLayout);
            InitializeNavBar(mainLayout);

            bookmarksPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = DarkGreenBg, Padding = new Padding(5, 4, 5, 0), Margin = new Padding(0) };
            mainLayout.Controls.Add(bookmarksPanel, 0, 2);

            LoadBookmarks();
            InitializeTabControl(mainLayout);
            InitializeSettingsMenu();

            AddNewTab("about:blank");
        }

        private Icon LoadProjectIcon()
        {
            // Direct targeted link to your specific local machine asset path location
            string targetPath = @"C:\Users\sg829\Desktop\jr-projects\Browser\BrowserApp\icon.ico";

            if (File.Exists(targetPath))
            {
                try { return new Icon(targetPath); } catch { }
            }

            // Fallback generation logic to prevent startup failures if path moves
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.FillEllipse(new SolidBrush(ActiveTabGreen), 0, 0, 32, 32);
                g.DrawString("F", new Font("Arial", 16, FontStyle.Bold), Brushes.White, 6, 4);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        private void InitializeTitleBar(TableLayoutPanel layout)
        {
            titleBarPanel = new Panel { Dock = DockStyle.Fill, BackColor = DarkGreenBg, Margin = new Padding(0) };
            titleBarPanel.MouseDown += TitleBar_MouseDown;

            PictureBox appIcon = new PictureBox { Image = this.Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.StretchImage, Width = 20, Height = 20, Left = 8, Top = 6 };
            Label appTitle = new Label { Text = "Firefox Green Edition", ForeColor = TextLight, AutoSize = true, Left = 34, Top = 8, Font = new Font("Segoe UI", 9) };
            appTitle.MouseDown += TitleBar_MouseDown;

            // Generate control buttons
            btnWinClose = CreateWindowControlButton("✕", Color.Red);
            btnWinClose.Click += (s, e) => Application.Exit();

            btnWinMax = CreateWindowControlButton("☐", DarkGreenBg);
            btnWinMax.Click += (s, e) => this.WindowState = this.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;

            btnWinMin = CreateWindowControlButton("─", DarkGreenBg);
            btnWinMin.Click += (s, e) => this.WindowState = FormWindowState.Minimized;

            // Add directly into the title panel view stack
            titleBarPanel.Controls.AddRange(new Control[] { appIcon, appTitle, btnWinMin, btnWinMax, btnWinClose });
            layout.Controls.Add(titleBarPanel, 0, 0);
        }

        private Button CreateWindowControlButton(string text, Color hoverColor)
        {
            Button btn = new Button
            {
                Text = text,
                Width = 45,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                ForeColor = TextLight,
                BackColor = DarkGreenBg,
                Margin = new Padding(0),
                Top = 0
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = hoverColor == Color.Red ? Color.Red : ForestGreenAccent;
            return btn;
        }

        // Dynamically compute positioning layout coordinates when window sizes finish drawing
        private void RepositionWindowButtons()
        {
            if (btnWinClose != null && btnWinMax != null && btnWinMin != null && titleBarPanel != null)
            {
                int currentWidth = titleBarPanel.Width;
                btnWinClose.Location = new Point(currentWidth - 45, 0);
                btnWinMax.Location = new Point(currentWidth - 90, 0);
                btnWinMin.Location = new Point(currentWidth - 135, 0);

                // Force layout paint redraw
                titleBarPanel.Invalidate();
            }
        }

        private void MainForm_Load(object? sender, EventArgs e) => RepositionWindowButtons();
        private void MainForm_Resize(object? sender, EventArgs e) => RepositionWindowButtons();

        private void TitleBar_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        private void InitializeNavBar(TableLayoutPanel layout)
        {
            navPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = ForestGreenAccent,
                RowCount = 1,
                ColumnCount = 7,
                Padding = new Padding(4),
                Margin = new Padding(0)
            };
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 45F));
            navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 45F));

            btnNewTab = CreateNavButton("+", (s, e) => AddNewTab("about:blank"));
            btnBack = CreateNavButton("◀", (s, e) => GetActiveWebView()?.GoBack());
            btnForward = CreateNavButton("▶", (s, e) => GetActiveWebView()?.GoForward());
            btnRefresh = CreateNavButton("↻", (s, e) => GetActiveWebView()?.Reload());

            txtAddress = new TextBox
            {
                Dock = DockStyle.Fill,
                Height = 28,
                BackColor = DarkGreenBg,
                ForeColor = TextLight,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10),
                Margin = new Padding(4, 6, 4, 0)
            }; txtAddress.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) NavigateCurrentTab(); }; btnGo = CreateNavButton("➜", (s, e) => NavigateCurrentTab()); btnSettings = new Button { Text = "☰", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, ForeColor = TextLight, BackColor = ActiveTabGreen, Margin = new Padding(2) }; btnSettings.FlatAppearance.BorderSize = 0; btnSettings.Click += (s, e) => settingsMenu.Show(btnSettings, new Point(0, btnSettings.Height)); navPanel.Controls.Add(btnNewTab, 0, 0); navPanel.Controls.Add(btnBack, 1, 0); navPanel.Controls.Add(btnForward, 2, 0); navPanel.Controls.Add(btnRefresh, 3, 0); navPanel.Controls.Add(txtAddress, 4, 0); navPanel.Controls.Add(btnGo, 5, 0); navPanel.Controls.Add(btnSettings, 6, 0); layout.Controls.Add(navPanel, 0, 1);
        }
        private Button CreateNavButton(string text, EventHandler onClick) {
            Button btn = new Button {
                Text = text, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, ForeColor = TextLight, BackColor = ActiveTabGreen, Margin = new Padding(2) 
            };
            btn.FlatAppearance.BorderSize = 0; btn.Click += onClick; return btn;
        }
        private void InitializeSettingsMenu() { settingsMenu = new ContextMenuStrip(); settingsMenu.Items.Add("Clear Site Data (Reset)", null, async (s, e) => await ClearCurrentSiteData()); var pauseAdItem = new ToolStripMenuItem("Pause Ad Blocker") { CheckOnClick = true }; pauseAdItem.CheckedChanged += (s, e) => { isAdBlockPaused = pauseAdItem.Checked; }; settingsMenu.Items.Add(pauseAdItem); settingsMenu.Items.Add(new ToolStripSeparator()); settingsMenu.Items.Add("Manage Bookmarks...", null, (s, e) => ShowBookmarkManager()); settingsMenu.Items.Add("Exit", null, (s, e) => Application.Exit()); bookmarkContextMenu = new ContextMenuStrip(); bookmarkContextMenu.Items.Add("Delete Bookmark", null, (s, e) => { if (bookmarkContextMenu.Tag is Bookmark b) { bookmarks.Remove(b); RenderBookmarks(); SaveBookmarks(); } }); }
        private void InitializeTabControl(TableLayoutPanel layout) {
            tabControl = new TabControl {
                Dock = DockStyle.Fill, Appearance = TabAppearance.Normal, DrawMode = TabDrawMode.OwnerDrawFixed, ItemSize = new Size(200, 28), SizeMode = TabSizeMode.Fixed, Margin = new Padding(0) 
            };
            tabControl.SelectedIndexChanged += (s, e) => {
                var webView = GetActiveWebView();
                if (webView != null) {
                    try {
                        txtAddress.Text = webView.Source.ToString();
                    }
                    catch {
                        txtAddress.Text = "about:blank"; } UpdateNavButtonStates(webView); } else { txtAddress.Text = "about:blank"; btnBack.Enabled = false; btnForward.Enabled = false; } };
        }
        // -- Bookmarks Subsystem --
        private class Bookmark { public string Name { get; set; } = string.Empty; public string Url { get; set; } = string.Empty; }

        private void RenderBookmarks() {
            bookmarksPanel.Controls.Clear();
            foreach (var b in bookmarks) {
                Button btn = new Button {
                    Text = b.Name, AutoSize = true, Height = 26, FlatStyle = FlatStyle.Flat,
                    ForeColor = TextLight, BackColor = ForestGreenAccent, Margin = new Padding(0, 0, 5, 0)
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.Click += (s, e) => {
                    try {
                        var webView = GetActiveWebView();
                        if (webView != null && webView.Created) {
                            bool isReady = false;
                            try { isReady = webView.CoreWebView2 != null; } catch { isReady = false; }
                            if (isReady && webView.CoreWebView2 != null) {
                                webView.CoreWebView2.Navigate(b.Url);
                                return;
                            }
                        }
                        AddNewTab(b.Url);
                    } catch { AddNewTab(b.Url); }
                };
                btn.MouseDown += (s, e) => {
                    if (e.Button == MouseButtons.Right) {
                        bookmarkContextMenu.Tag = b;
                        bookmarkContextMenu.Show(btn, e.Location);
                    }
                };
                bookmarksPanel.Controls.Add(btn);
            }
            Button btnAdd = new Button { 
                Text = "★", Width = 30, Height = 26, FlatStyle = FlatStyle.Flat, 
                ForeColor = Color.Yellow, BackColor = DarkGreenBg 
            };
            btnAdd.FlatAppearance.BorderSize = 0;
            btnAdd.Click += (s, e) => {
                var active = GetActiveWebView();
                if (active != null && tabControl.SelectedTab != null) {
                    bool isReady = false;
                    try { isReady = active.CoreWebView2 != null; } catch { isReady = false; }
                    if (isReady && active.CoreWebView2 != null) {
                        string title = tabControl.SelectedTab.Text;
                        bookmarks.Add(new Bookmark { 
                            Name = title.Length > 10 ? title.Substring(0, 10) + ".." : title, 
                            Url = active.Source.ToString() 
                        });
                        RenderBookmarks();
                        SaveBookmarks();
                    }
                }
            };
            bookmarksPanel.Controls.Add(btnAdd);
        }

        private void ShowBookmarkManager() {
            Form mgr = new Form { 
                Text = "Manage Bookmarks", Size = new Size(400, 500), 
                StartPosition = FormStartPosition.CenterParent, BackColor = DarkGreenBg, 
                ForeColor = TextLight, FormBorderStyle = FormBorderStyle.FixedToolWindow 
            };
            ListBox lst = new ListBox { 
                Dock = DockStyle.Top, Height = 400, BackColor = ForestGreenAccent, 
                ForeColor = TextLight, BorderStyle = BorderStyle.None 
            };
            bookmarks.ForEach(b => lst.Items.Add($"{b.Name} - {b.Url}"));
            Button btnDel = new Button { 
                Text = "Delete Selected", Dock = DockStyle.Bottom, Height = 40, 
                FlatStyle = FlatStyle.Flat, BackColor = AlertRed, ForeColor = TextLight 
            };
            btnDel.FlatAppearance.BorderSize = 0;
            btnDel.Click += (s, e) => {
                if (lst.SelectedIndex >= 0) {
                    bookmarks.RemoveAt(lst.SelectedIndex);
                    lst.Items.RemoveAt(lst.SelectedIndex);
                    RenderBookmarks();
                    SaveBookmarks();
                }
            };
            mgr.Controls.Add(lst);
            mgr.Controls.Add(btnDel);
            mgr.ShowDialog();
        }
         private void AddNewTab(string url){
             TabPage tabPage = new TabPage {
                 Text = "New Tab", BackColor = DarkGreenBg 
             };
             WebView2 webView = new WebView2 {
                 Dock = DockStyle.Fill 
             };
             tabPage.Controls.Add(webView);
             tabControl.TabPages.Add(tabPage);
             InitializeTabBrowser(webView, url, tabPage);
             tabControl.SelectedTab = tabPage;
         }
        private async void InitializeTabBrowser(WebView2 webView, string startingUrl, TabPage page){
            try{
                await webView.EnsureCoreWebView2Async(null);
                if (webView.CoreWebView2 == null) return;
                webView.CoreWebView2.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                webView.CoreWebView2.WebResourceRequested += OnWebResourceRequested;
                await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(YouTubeAutoSkipScript);
                await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("document.addEventListener('DOMContentLoaded', () => { if(location.href === 'about:blank') document.body.style.backgroundColor = '#18261a'; });");
                webView.CoreWebView2.SourceChanged += (s, args) => {
                    if (tabControl.SelectedTab != null && tabControl.SelectedTab.Controls.Contains(webView) == true) {
                        txtAddress.Text = webView.CoreWebView2.Source;UpdateNavButtonStates(webView);
                    }
                };
                webView.CoreWebView2.DocumentTitleChanged += (s, args) => {
                    page.Text = string.IsNullOrEmpty(webView.CoreWebView2.DocumentTitle) ? "New Tab" : webView.CoreWebView2.DocumentTitle;tabControl.Invalidate();
                };
                if (startingUrl != "about:blank") webView.CoreWebView2.Navigate(startingUrl);
            }catch { 
            }
        }private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e){
            if (isAdBlockPaused) return;string uri = e.Request.Uri.ToLower();
            foreach (string rule in AdBlockRules) {
                if (uri.Contains(rule)) {
                    e.Response = ((CoreWebView2)sender!).Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
                    return;
                }
            }
        }
        private async System.Threading.Tasks.Task ClearCurrentSiteData(){
            var webView = GetActiveWebView();
            if (webView != null && webView.CoreWebView2 != null) {
                await webView.CoreWebView2.Profile.ClearBrowsingDataAsync();
                MessageBox.Show("Site data, cookies, and cache cleared completely.", "Cleaned", MessageBoxButtons.OK, MessageBoxIcon.Information);webView.Reload();
            }
        }
        private void TabControl_DrawItem(object? sender, DrawItemEventArgs e){
            if (e.Index < 0 || e.Index >= tabControl.TabPages.Count) return;
            Graphics g = e.Graphics;
            Rectangle tabRect = tabControl.GetTabRect(e.Index);
            bool isSelected = tabControl.SelectedIndex == e.Index;
            using (Brush bgBrush = new SolidBrush(isSelected ? ActiveTabGreen : ForestGreenAccent))
            using (Brush textBrush = new SolidBrush(TextLight)) {
                g.FillRectangle(bgBrush, tabRect);
                Rectangle closeRect = new Rectangle(tabRect.Right - 20, tabRect.Top + 6, 15, 15);
                g.DrawString("×", new Font("Arial", 12, FontStyle.Bold), textBrush, closeRect.Location);
                Rectangle textRect = new Rectangle(tabRect.Left + 5, tabRect.Top + 6, Math.Max(10, tabRect.Width - 25), tabRect.Height - 10);
                string title = tabControl.TabPages[e.Index].Text;
                TextRenderer.DrawText(g, title, new Font("Segoe UI", 9), textRect, TextLight, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }
        }
        private void TabControl_MouseDown(object? sender, MouseEventArgs e){
            for (int i = 0; i < tabControl.TabPages.Count; i++) {
                Rectangle r = tabControl.GetTabRect(i);
                Rectangle closeRect = new Rectangle(r.Right - 20, r.Top, 20, r.Height);
                if (closeRect.Contains(e.Location)) {CloseTab(i);
                    return;
                }
                if (r.Contains(e.Location) && !closeRect.Contains(e.Location)) {
                    tabControl.SelectedIndex = i;
                }
            }
        }
        private void MainForm_KeyDown(object? sender, KeyEventArgs e){
            if (e.Control && !e.Alt && !e.Shift) {
                if (e.KeyCode == Keys.W) {
                    CloseTab(tabControl.SelectedIndex);
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.T) {
                    AddNewTab("about:blank");
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.R) {
                    GetActiveWebView()?.Reload();
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Tab) {
                    // Ctrl+Tab - Next Tab
                    int newIndex = (tabControl.SelectedIndex + 1) % tabControl.TabPages.Count;
                    tabControl.SelectedIndex = newIndex;
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.L) {
                    // Ctrl+L - Focus Address Bar
                    txtAddress.Focus();
                    txtAddress.SelectAll();
                    e.SuppressKeyPress = true;
                }
            }
            else if (e.Control && e.Shift && !e.Alt) {
                if (e.KeyCode == Keys.Tab) {
                    // Ctrl+Shift+Tab - Previous Tab
                    int newIndex = tabControl.SelectedIndex - 1;
                    if (newIndex < 0) newIndex = tabControl.TabPages.Count - 1;
                    tabControl.SelectedIndex = newIndex;
                    e.SuppressKeyPress = true;
                }
            }
        }
        private void CloseTab(int index){
            if (index < 0 || index >= tabControl.TabPages.Count) return;
            var tab = tabControl.TabPages[index];
            if (tab.Controls.Count > 0){var webView = tab.Controls[0] as WebView2;
                if (webView != null){webView.Dispose();}}tabControl.TabPages.RemoveAt(index);
            if (tabControl.TabPages.Count == 0) Application.Exit();
        }
        private WebView2? GetActiveWebView(){
            if (tabControl.SelectedTab != null && tabControl.SelectedTab.Controls.Count > 0){
                return tabControl.SelectedTab.Controls[0] as WebView2;
            }
            return null;
        }
        private void UpdateNavButtonStates(WebView2 v){
            if (v != null && v.CoreWebView2 != null) {
                btnBack.Enabled = v.CanGoBack;
                btnForward.Enabled = v.CanGoForward;
            }
            else {
                btnBack.Enabled = false;
                btnForward.Enabled = false;
            }
        }
        private void NavigateCurrentTab() {
            var v = GetActiveWebView();
            if (v != null && v.CoreWebView2 != null) {string url = txtAddress.Text;
                if (!url.StartsWith("http") && !url.StartsWith("about:")) url = "https://" + url;

                // Handle special about pages
                if (url.StartsWith("about:firefox-green")) {
                    v.NavigateToString(GenerateAboutPage());
                } else {
                    v.CoreWebView2.Navigate(url);
                }
            }
        }

        // -- Bookmark Persistence Methods --
        private void SaveBookmarks() {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(bookmarksFilePath)!);
                var json = JsonSerializer.Serialize(bookmarks, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(bookmarksFilePath, json);
            } catch (Exception ex) {
                MessageBox.Show($"Failed to save bookmarks: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LoadBookmarks() {
            try {
                if (File.Exists(bookmarksFilePath)) {
                    var json = File.ReadAllText(bookmarksFilePath);
                    bookmarks = JsonSerializer.Deserialize<List<Bookmark>>(json) ?? new List<Bookmark>();
                } else {
                    LoadDefaultBookmarks();
                    SaveBookmarks();
                }
            } catch (Exception ex) {
                MessageBox.Show($"Failed to load bookmarks: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                LoadDefaultBookmarks();
            }
        }

        private void LoadDefaultBookmarks() {
            if (bookmarks.Count == 0) {
                bookmarks.Add(new Bookmark { Name = "YouTube", Url = "youtube.com" });
                bookmarks.Add(new Bookmark { Name = "Google", Url = "google.com" });
            }
        }

        // -- About Page Generator --
        private string GenerateAboutPage() {
            return @"
<!DOCTYPE html>
<html>
<head>
    <style>
        body {
            background-color: #182622;
            color: #e6f0e8;
            font-family: 'Segoe UI', sans-serif;
            margin: 0;
            padding: 20px;
            line-height: 1.6;
        }
        .container {
            max-width: 800px;
            margin: 0 auto;
        }
        h1 {
            color: #2e5935;
            border-bottom: 2px solid #2e5935;
            padding-bottom: 10px;
        }
        h2 {
            color: #223d26;
            margin-top: 30px;
        }
        .feature-list {
            list-style: none;
            padding: 0;
        }
        .feature-list li {
            background-color: #223d26;
            margin: 8px 0;
            padding: 10px 15px;
            border-left: 3px solid #2e5935;
        }
        .credits {
            background-color: #223d26;
            padding: 15px;
            border-radius: 5px;
            margin-top: 20px;
        }
        .version {
            color: #2e5935;
            font-weight: bold;
        }
    </style>
</head>
<body>
    <div class='container'>
        <h1>🌿 Firefox Green Edition</h1>
        <p>A custom Firefox-inspired browser with a forest green theme and modern features.</p>

        <h2>Features</h2>
        <ul class='feature-list'>
            <li>✅ Dark Green Firefox-inspired theme</li>
            <li>✅ Tab management (open, close, navigate)</li>
            <li>✅ Integrated ad blocker</li>
            <li>✅ Bookmark management with persistence</li>
            <li>✅ YouTube auto-skip ads functionality</li>
            <li>✅ Custom navigation controls</li>
            <li>✅ Site data clearing</li>
        </ul>

        <h2>Keyboard Shortcuts</h2>
        <ul class='feature-list'>
            <li><strong>Ctrl+T</strong> - New Tab</li>
            <li><strong>Ctrl+W</strong> - Close Tab</li>
            <li><strong>Ctrl+Tab</strong> - Next Tab</li>
            <li><strong>Ctrl+Shift+Tab</strong> - Previous Tab</li>
            <li><strong>Ctrl+L</strong> - Focus Address Bar</li>
        </ul>

        <div class='credits'>
            <h2 style='margin-top: 0;'>Credits</h2>
            <p><strong>Browser Version:</strong> <span class='version'>1.0.0</span></p>
            <p><strong>Built with:</strong> .NET 8, WebView2, Windows Forms</p>
            <p><strong>Theme Inspiration:</strong> Mozilla Firefox</p>
            <p><strong>Color Palette:</strong> Forest Green (#162625 to #2e5935)</p>
            <p style='font-size: 0.9em; margin-top: 20px; opacity: 0.8;'>Developed as a custom browser implementation. This is a fan-made project inspired by Firefox's design philosophy.</p>
        </div>
    </div>
</body>
</html>";
        }
    }
}

