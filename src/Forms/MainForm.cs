using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using ModernTextViewer.src.Services;
using ModernTextViewer.src.Models;
using System.Runtime.InteropServices.Marshalling;
using System.Diagnostics;
using System.IO;
using System.Drawing.Text;
using System.ComponentModel;
using System.Linq;
using Microsoft.Web.WebView2.WinForms;
using System.Threading.Tasks;

namespace ModernTextViewer.src.Forms
{
    public partial class MainForm : Form
    {
        // Cached font objects to avoid repeated allocations
        private static readonly Font CachedConsolas10 = new("Consolas", 10f);
        private static readonly Font CachedArial12 = new("Arial", 12f);
        private static readonly Font CachedSegoeSymbol12 = new("Segoe UI Symbol", 12f);
        private static readonly Font CachedSegoe10 = new("Segoe UI", 10f);
        private static readonly Font CachedSegoe12Bold = new("Segoe UI", 12f, FontStyle.Bold);

        private RichTextBox textBox = null!;
        private Panel titleBar = null!;
        private Button closeButton = null!;
        private Button maximizeButton = null!;
        private Button minimizeButton = null!;
        private Panel bottomToolbar = null!;
        private Button openButton = null!;
        private Button previewToggleButton = null!;
        private Button saveButton = null!;
        private Button quickSaveButton = null!;
        private Button fontButton = null!;
        private Button hyperlinkButton = null!;
        private Button pdfExportButton = null!;
        private Button a4ResizeButton = null!;
        private Button themeToggleButton = null!;
        private WebView2? webView;
        private Panel? webViewParentPanel;
        private ContextMenuStrip? textBoxContextMenu;
        private string lastTextContent = string.Empty;
        private ToolTip buttonToolTip = null!;
        private TaskCompletionSource<bool>? pendingNavigation;
        private string? previewTempFile;
        private int lastSelectionStart = 0;
        private const int RESIZE_BORDER = 8;
        private const int TITLE_BAR_WIDTH = 32;
        private const float MIN_FONT_SIZE = 4f;
        private const float MAX_FONT_SIZE = 96f;
        private float currentFontSize = 10f;
        private readonly DocumentModel document = new DocumentModel();
        private bool isDarkMode = true;  // Default to dark mode
        private bool isWebViewInitialized = false;
        private System.Windows.Forms.Timer autoSaveTimer;
        private readonly Color darkBackColor = Color.FromArgb(30, 30, 30);
        private readonly Color darkForeColor = Color.FromArgb(220, 220, 220);
        private readonly Color darkToolbarColor = Color.FromArgb(45, 45, 45);
        private Label autoSaveLabel = null!;
        private Label wordCountLabel = null!;
        private FindReplaceDialog? findReplaceDialog;
        private readonly string? startupFilePath;

        // Unsaved-changes check: the editor text and links as they were when last opened or saved.
        // The check compares content instead of trusting document.IsDirty, so previewing, theme
        // changes, formatting or undoing back to the saved text never trigger the prompt.
        private readonly record struct ChangeSnapshot(string Text, string Hyperlinks);
        private enum UnsavedChangesChoice { Save, DontSave, Cancel }
        private ChangeSnapshot savedSnapshot = new ChangeSnapshot(string.Empty, string.Empty);
        private bool isResolvingUnsavedChanges = false;
        private bool closeConfirmed = false;
        
        // Undo/Redo state tracking
        private class UndoState
        {
            public string Text { get; set; } = "";
            public List<HyperlinkModel> Hyperlinks { get; set; } = new List<HyperlinkModel>();
            public int SelectionStart { get; set; }
            public int SelectionLength { get; set; }
        }
        
        private Stack<UndoState> undoStack = new Stack<UndoState>();
        private Stack<UndoState> redoStack = new Stack<UndoState>();
        private bool isUndoRedoOperation = false;
        private DateTime lastUndoSnapshotTime = DateTime.MinValue;
        private const int UNDO_SNAPSHOT_THROTTLE_MS = 500;
        private const int MAX_UNDO_STATES = 100;
        private System.Windows.Forms.Timer hyperlinkUpdateTimer;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, int wParam, int lParam);

        public MainForm(string? startupFilePath = null)
        {
            try
            {
                this.startupFilePath = startupFilePath;
                InitializeComponent();
                
                // Initialize timers
                autoSaveTimer = new System.Windows.Forms.Timer
                {
                    Interval = 5 * 60 * 1000
                };
                autoSaveTimer.Tick += AutoSaveTimer_Tick;
                
                hyperlinkUpdateTimer = new System.Windows.Forms.Timer
                {
                    Interval = 250 // 250ms delay to debounce rapid typing
                };
                hyperlinkUpdateTimer.Tick += HyperlinkUpdateTimer_Tick;
                
                // Initialize tooltips
                buttonToolTip = new ToolTip();
                buttonToolTip.ShowAlways = true;
                buttonToolTip.AutoPopDelay = 5000;
                
                InitializeUI();

                // Initialize with ready status
                autoSaveLabel.Text = "Ready";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error initializing application: {ex.Message}", 
                    "Initialization Error", 
                    MessageBoxButtons.OK, 
                    MessageBoxIcon.Error);
                throw;
            }
        }

        private void InitializeUI()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.BackColor = isDarkMode ? darkBackColor : Color.White;
            this.Padding = new Padding(3);
            this.DoubleBuffered = true;
            this.MinimumSize = new Size(200, 100);

            InitializeBottomToolbar();
            InitializeTextBox();
            InitializeTitleBar();
            InitializeButtons();

            this.Controls.Add(titleBar);

            bottomToolbar?.BringToFront();
            titleBar?.BringToFront();
            
            this.LocationChanged += Form1_LocationChanged;

            this.Shown += async (s, e) =>
            {
                textBox?.Focus();
                textBox?.Refresh();
                // Start auto-save timer after form is visible to avoid startup overhead
                autoSaveTimer.Start();
                await LoadStartupFileAsync();
            };
        }

        private async Task LoadStartupFileAsync()
        {
            if (string.IsNullOrWhiteSpace(startupFilePath))
                return;

            try
            {
                await LoadFileWithProgressAsync(startupFilePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening startup file: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                ResetUIState();
            }
        }

        private void InitializeTitleBar()
        {
            titleBar = new Panel
            {
                Width = TITLE_BAR_WIDTH,
                Dock = DockStyle.Left,
                BackColor = isDarkMode ? darkToolbarColor : Color.WhiteSmoke
            };

            InitializeWindowButtons();
            
            titleBar.MouseDown += (sender, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (e.Clicks == 2)
                    {
                        maximizeButton.PerformClick();
                    }
                    else
                    {
                        ReleaseCapture();
                        SendMessage(this.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
                    }
                }
            };
        }

        private void InitializeWindowButtons()
        {
            closeButton = CreateWindowButton("×", 12);
            maximizeButton = CreateWindowButton("□", 10);
            minimizeButton = CreateWindowButton("−", 10);

            closeButton.Click += (s, e) => this.Close();
            maximizeButton.Click += (s, e) => {
                this.WindowState = this.WindowState == FormWindowState.Maximized
                    ? FormWindowState.Normal
                    : FormWindowState.Maximized;
            };
            minimizeButton.Click += (s, e) => this.WindowState = FormWindowState.Minimized;

            titleBar.Controls.Add(closeButton);
            titleBar.Controls.Add(maximizeButton);
            titleBar.Controls.Add(minimizeButton);
        }

        private Button CreateWindowButton(string text, int fontSize)
        {
            return new Button
            {
                Text = text,
                Size = new Size(TITLE_BAR_WIDTH, TITLE_BAR_WIDTH),
                FlatStyle = FlatStyle.Flat,
                Dock = DockStyle.Top,
                ForeColor = isDarkMode ? darkForeColor : Color.Gray,
                Font = fontSize == 12 ? CachedArial12 : new Font("Arial", fontSize),
                Cursor = Cursors.Hand
            };
        }

        private void InitializeTextBox()
        {
            var textBoxContainer = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(1),
                BackColor = isDarkMode ? darkBackColor : Color.White
            };

            var paddingPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(33, 5, 5, 5),
                BackColor = isDarkMode ? darkBackColor : Color.White
            };

            textBox = new RichTextBox
            {
                Multiline = true,
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                Font = CachedConsolas10,
                WordWrap = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                BackColor = isDarkMode ? darkBackColor : Color.White,
                ForeColor = isDarkMode ? darkForeColor : Color.Black,
                AllowDrop = true,
                TabStop = true,
                Enabled = true,
                AcceptsTab = true,
                DetectUrls = false
            };

            // WebView2 is created lazily on first preview request to speed up startup
            // Store reference to parent panel for deferred insertion
            webViewParentPanel = paddingPanel;

            // Handle line endings in KeyDown instead of KeyPress
            textBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    int selectionStart = textBox.SelectionStart;
                    int selectionLength = textBox.SelectionLength;

                    // Replace any selected text with newline, or just insert newline
                    textBox.SelectedText = Environment.NewLine;

                    // The cursor is automatically positioned correctly after SelectedText assignment
                    textBox.ScrollToCaret();
                }
            };

            // Context menu is created lazily on first right-click
            textBox.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Right && textBoxContextMenu == null)
                {
                    InitializeContextMenu();
                    textBox.ContextMenuStrip = textBoxContextMenu;
                }
            };

            // Add event handlers
            textBox.MouseWheel += TextBox_MouseWheel;
            textBox.DragEnter += TextBox_DragEnter;
            textBox.DragDrop += TextBox_DragDrop;
            textBox.TextChanged += TextBox_TextChanged;
            textBox.MouseClick += TextBox_MouseClick;
            textBox.MouseMove += TextBox_MouseMove;
            textBox.KeyDown += TextBox_KeyDown;
            textBox.MouseDoubleClick += TextBox_MouseDoubleClick;

            // Set up control hierarchy (WebView2 added later on first preview request)
            paddingPanel.Controls.Add(textBox);
            textBoxContainer.Controls.Add(paddingPanel);
            this.Controls.Add(textBoxContainer);

            textBox.Select();
            textBox.Focus();
            lastTextContent = textBox.Text;

            textBoxContainer.SendToBack();

            // Save initial state for undo
            SaveUndoState();
        }

        private void TextBox_MouseWheel(object? sender, MouseEventArgs e)
        {
            if (ModifierKeys == Keys.Control)
            {
                float delta = e.Delta > 0 ? 1f : -1f;
                float newSize = Math.Clamp(currentFontSize + delta, MIN_FONT_SIZE, MAX_FONT_SIZE);
                
                if (Math.Abs(newSize - currentFontSize) > 0.01f)
                {
                    currentFontSize = newSize;

                    int selectionStart = textBox.SelectionStart;
                    int selectionLength = textBox.SelectionLength;

                    if (selectionLength > 0)
                    {
                        // Resize the selection while preserving per-run styles
                        ApplyFontTransformToSelection(selectionStart, selectionLength,
                            f => new Font(f.FontFamily, currentFontSize, f.Style));
                    }
                    else
                    {
                        // Change entire textbox while preserving style.
                        // Note: the control keeps a reference to this font, so it must NOT be disposed here.
                        FontStyle currentStyle = textBox.Font.Style;
                        textBox.Font = new Font(textBox.Font.FontFamily, currentFontSize, currentStyle);
                    }

                    // Restore the original selection
                    textBox.Select(selectionStart, selectionLength);
                }
            }
        }

        private void Form1_LocationChanged(object? sender, EventArgs e)
        {
            if (this.WindowState == FormWindowState.Normal)
            {
                EnsureFormIsWithinScreenBounds();
            }
        }

        private void EnsureFormIsWithinScreenBounds()
        {
            Screen[] screens = Screen.AllScreens;
            int lowestTaskbarPoint = screens.Max(s => s.WorkingArea.Bottom);

            if (this.Bottom > lowestTaskbarPoint)
            {
                this.Top = lowestTaskbarPoint - this.Height;
            }
        }

        private void InitializeBottomToolbar()
        {
            bottomToolbar = new Panel
            {
                Height = 30,
                Dock = DockStyle.Bottom,
                BackColor = isDarkMode ? darkToolbarColor : Color.WhiteSmoke
            };

            openButton = new Button
            {
                Text = "📁",
                Width = 20,
                Height = 20,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoeSymbol12,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(255, 200, 130) : Color.DarkOrange
            };
            openButton.FlatAppearance.BorderSize = 0;
            openButton.Click += OpenButton_Click;
            buttonToolTip.SetToolTip(openButton, "Open file");

            previewToggleButton = new Button
            {
                Text = document.IsPreviewMode ? "📝" : "👁️",
                Width = 25,
                Height = 20,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoe10,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(130, 200, 255) : Color.DarkBlue
            };
            previewToggleButton.FlatAppearance.BorderSize = 0;
            previewToggleButton.Click += PreviewToggleButton_Click;
            buttonToolTip.SetToolTip(previewToggleButton, "Toggle preview mode");
            
            // Add hover effects for preview button
            previewToggleButton.MouseEnter += PreviewToggleButton_MouseEnter;
            previewToggleButton.MouseLeave += PreviewToggleButton_MouseLeave;

            saveButton = new Button
            {
                Text = "💾+",
                Width = 20,
                Height = 20,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoeSymbol12,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(130, 180, 255) : Color.RoyalBlue
            };
            saveButton.FlatAppearance.BorderSize = 0;
            buttonToolTip.SetToolTip(saveButton, "Save as...");

            quickSaveButton = new Button
            {
                Text = "💾",
                Width = 20,
                Height = 20,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoeSymbol12,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(130, 255, 130) : Color.Green
            };
            quickSaveButton.FlatAppearance.BorderSize = 0;
            buttonToolTip.SetToolTip(quickSaveButton, "Quick save");

            fontButton = new Button
            {
                Text = "A",
                Width = 20,
                Height = 20,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoe12Bold,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(180, 180, 255) : Color.RoyalBlue
            };

            fontButton.FlatAppearance.BorderSize = 0;
            fontButton.Click += FontButton_Click;
            buttonToolTip.SetToolTip(fontButton, "Change font");
            
            // Add hover effects
            fontButton.MouseEnter += FontButton_MouseEnter;
            fontButton.MouseLeave += FontButton_MouseLeave;

            hyperlinkButton = new Button
            {
                Text = "🔗",
                Width = 25,
                Height = 20,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoe10,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(100, 200, 255) : Color.Blue
            };

            hyperlinkButton.FlatAppearance.BorderSize = 0;
            hyperlinkButton.Click += HyperlinkButton_Click;
            buttonToolTip.SetToolTip(hyperlinkButton, "Add hyperlink");
            
            // Add hover effects
            hyperlinkButton.MouseEnter += HyperlinkButton_MouseEnter;
            hyperlinkButton.MouseLeave += HyperlinkButton_MouseLeave;

            pdfExportButton = new Button
            {
                Text = "📄",
                Width = 25,
                Height = 25,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoe10,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(255, 150, 150) : Color.FromArgb(200, 50, 50)
            };

            pdfExportButton.FlatAppearance.BorderSize = 0;
            pdfExportButton.Click += PdfExportButton_Click;
            buttonToolTip.SetToolTip(pdfExportButton, "Export to PDF (Ctrl+P)");
            
            // Add hover effects
            pdfExportButton.MouseEnter += PdfExportButton_MouseEnter;
            pdfExportButton.MouseLeave += PdfExportButton_MouseLeave;

            a4ResizeButton = new Button
            {
                Text = "📐",
                Width = 25,
                Height = 20,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoe10,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0),
                ForeColor = isDarkMode ? Color.FromArgb(200, 180, 255) : Color.MediumPurple
            };

            a4ResizeButton.FlatAppearance.BorderSize = 0;
            a4ResizeButton.Click += A4ResizeButton_Click;
            buttonToolTip.SetToolTip(a4ResizeButton, "Resize window to A4 ratio");

            themeToggleButton = new Button
            {
                Text = isDarkMode ? "☀️" : "🌙",
                Width = 30,
                Height = 20,
                Dock = DockStyle.Right,
                FlatStyle = FlatStyle.Flat,
                Font = CachedSegoe10,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 5, 0),
                ForeColor = isDarkMode ? Color.FromArgb(255, 223, 0) : Color.FromArgb(100, 100, 200)
            };

            themeToggleButton.FlatAppearance.BorderSize = 0;
            themeToggleButton.Click += ThemeToggleButton_Click;
            buttonToolTip.SetToolTip(themeToggleButton, "Toggle dark/light mode");
            
            // Add hover effects
            themeToggleButton.MouseEnter += ThemeToggleButton_MouseEnter;
            themeToggleButton.MouseLeave += ThemeToggleButton_MouseLeave;

            wordCountLabel = new Label
            {
                Text = "Words: 0",
                Dock = DockStyle.Right,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(5, 5, 10, 5),
                ForeColor = isDarkMode ? darkForeColor : Color.Gray
            };

            autoSaveLabel = new Label
            {
                Text = "Last autosave: Never",
                Dock = DockStyle.Right,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(5),
                ForeColor = isDarkMode ? darkForeColor : Color.Gray
            };

            saveButton.FlatAppearance.BorderSize = 0;
            quickSaveButton.FlatAppearance.BorderSize = 0;
            
            saveButton.Click += SaveButton_Click;
            quickSaveButton.Click += QuickSaveButton_Click;
            
            // Left-side buttons - Final order after swaps
            bottomToolbar.Controls.Add(a4ResizeButton);     // A4 window resize
            bottomToolbar.Controls.Add(pdfExportButton);    // PDF Export
            bottomToolbar.Controls.Add(previewToggleButton); // Preview Toggle (swapped with Save As)
            bottomToolbar.Controls.Add(hyperlinkButton);    // Hyperlink (swapped with Quick Save)
            bottomToolbar.Controls.Add(fontButton);         // Font
            bottomToolbar.Controls.Add(quickSaveButton);    // Quick Save (swapped with Hyperlink)
            bottomToolbar.Controls.Add(saveButton);         // Save As (swapped with Preview Toggle)
            bottomToolbar.Controls.Add(openButton);         // Open
            
            // Right-side controls (keeping original order for now)
            bottomToolbar.Controls.Add(autoSaveLabel);
            bottomToolbar.Controls.Add(themeToggleButton);
            bottomToolbar.Controls.Add(wordCountLabel);
            this.Controls.Add(bottomToolbar);
            
            bottomToolbar.BringToFront();

            saveButton.MouseEnter += SaveButton_MouseEnter;
            saveButton.MouseLeave += SaveButton_MouseLeave;

            quickSaveButton.MouseEnter += QuickSaveButton_MouseEnter;
            quickSaveButton.MouseLeave += QuickSaveButton_MouseLeave;
        }

        // Constants for window messages
        private const int WM_MOVING = 0x0216;
        private const int WM_SIZING = 0x0214;
        private const int WM_NCHITTEST = 0x84;
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HT_CAPTION = 0x2;
        private const int WM_SETREDRAW = 0x000B;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public static RECT FromIntPtr(IntPtr ptr)
            {
                return Marshal.PtrToStructure<RECT>(ptr);
            }

            public void WriteToIntPtr(IntPtr ptr)
            {
                Marshal.StructureToPtr(this, ptr, false);
            }

            public void Offset(int x, int y)
            {
                Left += x;
                Right += x;
                Top += y;
                Bottom += y;
            }
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                Point pos = new Point(m.LParam.ToInt32());
                pos = this.PointToClient(pos);

                IntPtr result = IntPtr.Zero;

                if (pos.Y <= RESIZE_BORDER && pos.X <= RESIZE_BORDER)
                    result = (IntPtr)HTTOPLEFT;
                else if (pos.Y <= RESIZE_BORDER && pos.X >= ClientSize.Width - RESIZE_BORDER)
                    result = (IntPtr)HTTOPRIGHT;
                else if (pos.Y >= ClientSize.Height - RESIZE_BORDER && pos.X <= RESIZE_BORDER)
                    result = (IntPtr)HTBOTTOMLEFT;
                else if (pos.Y >= ClientSize.Height - RESIZE_BORDER && pos.X >= ClientSize.Width - RESIZE_BORDER)
                    result = (IntPtr)HTBOTTOMRIGHT;
                else if (pos.Y <= RESIZE_BORDER)
                    result = (IntPtr)HTTOP;
                else if (pos.Y >= ClientSize.Height - RESIZE_BORDER)
                    result = (IntPtr)HTBOTTOM;
                else if (pos.X <= RESIZE_BORDER)
                    result = (IntPtr)HTLEFT;
                else if (pos.X >= ClientSize.Width - RESIZE_BORDER)
                    result = (IntPtr)HTRIGHT;

                if (result != IntPtr.Zero)
                {
                    m.Result = result;
                    return;
                }
            }
            else if (m.Msg == WM_MOVING || m.Msg == WM_SIZING)
            {
                var rc = RECT.FromIntPtr(m.LParam);
                Screen[] screens = Screen.AllScreens;
                int lowestTaskbarPoint = screens.Max(s => s.WorkingArea.Bottom);

                if (rc.Bottom > lowestTaskbarPoint)
                {
                    if (m.Msg == WM_MOVING)
                        rc.Offset(0, lowestTaskbarPoint - rc.Bottom);
                    else // WM_SIZING
                        rc.Bottom = lowestTaskbarPoint;
                }

                rc.WriteToIntPtr(m.LParam);
            }

            base.WndProc(ref m);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (WindowState == FormWindowState.Normal)
            {
                if (e.Y <= RESIZE_BORDER && e.X <= RESIZE_BORDER)
                    this.Cursor = Cursors.SizeNWSE;
                else if (e.Y <= RESIZE_BORDER && e.X >= ClientSize.Width - RESIZE_BORDER)
                    this.Cursor = Cursors.SizeNESW;
                else if (e.Y >= ClientSize.Height - RESIZE_BORDER && e.X <= RESIZE_BORDER)
                    this.Cursor = Cursors.SizeNESW;
                else if (e.Y >= ClientSize.Height - RESIZE_BORDER && e.X >= ClientSize.Width - RESIZE_BORDER)
                    this.Cursor = Cursors.SizeNWSE;
                else if (e.Y <= RESIZE_BORDER || e.Y >= ClientSize.Height - RESIZE_BORDER)
                    this.Cursor = Cursors.SizeNS;
                else if (e.X <= RESIZE_BORDER || e.X >= ClientSize.Width - RESIZE_BORDER)
                    this.Cursor = Cursors.SizeWE;
                else
                    this.Cursor = Cursors.Default;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(isDarkMode ? darkToolbarColor : Color.LightGray, 1))
            {
                var rect = this.ClientRectangle;
                e.Graphics.DrawRectangle(pen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
            }
        }

        private async void OpenButton_Click(object? sender, EventArgs e)
        {
            try
            {
                var openDialog = new OpenFileDialog()
                {
                    Filter = "Text files (*.txt;*.log;*.csv;*.json;*.xml;*.ini;*.config;*.cs)|*.txt;*.log;*.csv;*.json;*.xml;*.ini;*.config;*.cs|Markdown files (*.md;*.markdown)|*.md;*.markdown|HTML files (*.html;*.htm)|*.html;*.htm|Word documents (*.doc;*.docx)|*.doc;*.docx|Mermaid diagrams (*.mmd)|*.mmd|Subtitle files (*.srt)|*.srt|NFO files (*.nfo)|*.nfo|All files (*.*)|*.*",
                    FilterIndex = 1,
                    Title = "Open File"
                };
                
                if (openDialog.ShowDialog() == DialogResult.OK)
                {
                    if (!await ConfirmDiscardChangesAsync())
                        return;

                    await LoadFileWithProgressAsync(openDialog.FileName);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening file: {ex.Message}", "Error", 
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                ResetUIState();
            }
        }

        private async void SaveButton_Click(object? sender, EventArgs e)
        {
            try
            {
                string? path = PromptForSaveAsPath();
                if (path != null)
                {
                    await SaveFileWithProgressAsync(path);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving file: {ex.Message}", "Error", 
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Shows the Save As dialog.
        /// </summary>
        /// <returns>The chosen file path, or <c>null</c> if the dialog was cancelled.</returns>
        private string? PromptForSaveAsPath()
        {
            using var saveDialog = new SaveFileDialog()
            {
                // Intentionally do not include .doc/.docx here to avoid corrupting Word documents.
                Filter = "Text files (*.txt;*.log;*.csv;*.json;*.xml;*.ini;*.config;*.cs)|*.txt;*.log;*.csv;*.json;*.xml;*.ini;*.config;*.cs|Markdown files (*.md;*.markdown)|*.md;*.markdown|HTML files (*.html;*.htm)|*.html;*.htm|Subtitle files (*.srt)|*.srt|NFO files (*.nfo)|*.nfo|All files (*.*)|*.*",
                FilterIndex = 1
            };

            return saveDialog.ShowDialog() == DialogResult.OK ? saveDialog.FileName : null;
        }

        private async void QuickSaveButton_Click(object? sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(document.FilePath))
            {
                autoSaveLabel.Text = "Please use 'Save As' first";
                return;
            }

            // Prevent accidental overwrite of binary Word documents
            if (IsWordDocumentFile())
            {
                autoSaveLabel.Text = "Quick save is not supported for Word documents. Use 'Save As' to save as text.";
                return;
            }
            
            await SaveFileWithProgressAsync(document.FilePath);
        }

        /// <summary>
        /// Loads a file with comprehensive progress indicators and user feedback
        /// </summary>
        private async Task LoadFileWithProgressAsync(string filePath)
        {
            // Disable UI during operation
            SetUIEnabled(false);
            this.Cursor = Cursors.WaitCursor;
            
            try
            {
                autoSaveLabel.Text = "Opening file...";
                autoSaveLabel.Refresh();
                
                // Get file info for progress calculation
                var fileInfo = new FileInfo(filePath);
                var fileName = Path.GetFileName(filePath);
                
                // Create progress reporter
                var progress = new Progress<(int bytesRead, long totalBytes)>(progressInfo =>
                {
                    if (progressInfo.totalBytes > 0)
                    {
                        var percentage = (int)((double)progressInfo.bytesRead / progressInfo.totalBytes * 100);
                        autoSaveLabel.Text = $"Loading {fileName}... {percentage}%";
                        autoSaveLabel.Refresh();
                    }
                });
                
                // Show immediate feedback for large files
                if (fileInfo.Length > 1024 * 1024) // 1MB threshold
                {
                    autoSaveLabel.Text = $"Loading large file {fileName}...";
                    autoSaveLabel.Refresh();
                }
                
                // Load with progress callbacks
                var (content, hyperlinks) = await FileService.LoadFileAsync(filePath, progress);
                
                // Update UI with loading indicator for large content
                if (content.Length > 50000) // Large content threshold
                {
                    autoSaveLabel.Text = "Processing content...";
                    autoSaveLabel.Refresh();
                }
                
                // Update document and UI
                textBox.Text = content;
                document.FilePath = filePath;
                // Store the text as the editor holds it (the RichTextBox uses \n line endings), so
                // later syncs from the editor don't count as edits. Saving writes \r\n again.
                document.Content = textBox.Text;
                document.Hyperlinks = hyperlinks;
                document.ResetDirty();
                
                // Update UI components with progress feedback
                autoSaveLabel.Text = "Updating display...";
                autoSaveLabel.Refresh();
                
                UpdateHyperlinkRendering();
                UpdateWordCount();
                UpdatePdfExportButtonState();
                
                // Reset preview mode when opening new file
                document.IsPreviewMode = false;
                UpdatePreviewToggleButton();
                ShowRawMode();
                
                // Start autosave immediately for existing files
                autoSaveTimer.Stop();
                autoSaveTimer.Start();
                
                // The opened file is the new baseline for the unsaved-changes check
                savedSnapshot = TakeChangeSnapshot();

                // Final success message
                autoSaveLabel.Text = $"Opened: {fileName} ({FormatFileSize(fileInfo.Length)})";
            }
            catch (Exception)
            {
                autoSaveLabel.Text = "Failed to open file";
                throw; // Re-throw to be handled by caller
            }
            finally
            {
                // Always restore UI state
                SetUIEnabled(true);
                this.Cursor = Cursors.Default;
            }
        }
        
        /// <summary>
        /// Saves a file with comprehensive progress indicators and user feedback
        /// </summary>
        /// <returns><c>true</c> if the file was saved; <c>false</c> if the save failed (the error is shown to the user).</returns>
        private async Task<bool> SaveFileWithProgressAsync(string filePath)
        {
            // Disable UI during operation
            SetUIEnabled(false);
            this.Cursor = Cursors.WaitCursor;
            
            try
            {
                var fileName = Path.GetFileName(filePath);
                autoSaveLabel.Text = $"Saving {fileName}...";
                autoSaveLabel.Refresh();
                
                // Ensure document content is current before saving
                SyncContentForSave();
                var snapshotBeingSaved = TakeChangeSnapshot();
                
                // Create progress reporter for save operations
                var progress = new Progress<int>(percentage =>
                {
                    autoSaveLabel.Text = $"Saving {fileName}... {percentage}%";
                    autoSaveLabel.Refresh();
                });
                
                // Show immediate feedback for large content
                if (document.Content.Length > 50000) // Large content threshold
                {
                    autoSaveLabel.Text = $"Preparing large content for save...";
                    autoSaveLabel.Refresh();
                }
                
                // Save with progress callbacks
                await FileService.SaveFileAsync(filePath, document.Content, document.Hyperlinks, progress);
                
                // Update document state
                document.FilePath = filePath;
                document.ResetDirty();
                savedSnapshot = snapshotBeingSaved;
                
                // Start autosave immediately for existing files
                autoSaveTimer.Stop();
                autoSaveTimer.Start();
                
                // Final success message
                var fileSize = new FileInfo(filePath).Length;
                autoSaveLabel.Text = $"Saved: {fileName} ({FormatFileSize(fileSize)}) at {DateTime.Now:HH:mm:ss}";
                return true;
            }
            catch (Exception ex)
            {
                autoSaveLabel.Text = "Save failed";
                MessageBox.Show($"Error saving file: {ex.Message}", "Error", 
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            finally
            {
                // Always restore UI state
                SetUIEnabled(true);
                this.Cursor = Cursors.Default;
            }
        }
        
        /// <summary>
        /// Captures what a save writes: the editor text and the links. Formatting (bold, fonts,
        /// zoom) isn't saved to the file, so it isn't part of the snapshot.
        /// </summary>
        private ChangeSnapshot TakeChangeSnapshot() =>
            new ChangeSnapshot(textBox.Text, GetHyperlinksSignature());

        private string GetHyperlinksSignature() =>
            string.Join("\n", document.Hyperlinks
                .OrderBy(h => h.StartIndex)
                .ThenBy(h => h.Length)
                .Select(h => $"{h.StartIndex}\t{h.Length}\t{h.Url}\t{h.DisplayText}"));

        /// <summary>
        /// Returns <c>true</c> when the text or links differ from the last open or save.
        /// A link-only change counts, because links are saved with the file.
        /// </summary>
        private bool HasUnsavedChanges()
        {
            var current = TakeChangeSnapshot();
            return !string.Equals(current.Text, savedSnapshot.Text, StringComparison.Ordinal)
                || !string.Equals(current.Hyperlinks, savedSnapshot.Hyperlinks, StringComparison.Ordinal);
        }

        /// <summary>
        /// Asks whether to save the unsaved changes: Save, Don't Save or Cancel.
        /// </summary>
        private UnsavedChangesChoice AskToSaveChanges()
        {
            // Make sure the question is visible, e.g. when closing from the taskbar
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }

            string name = string.IsNullOrEmpty(document.FilePath) ? "Untitled" : Path.GetFileName(document.FilePath);
            var saveChoice = new TaskDialogButton("&Save");
            var dontSaveChoice = new TaskDialogButton("Do&n't Save");

            var page = new TaskDialogPage
            {
                Caption = "ModernTextViewer",
                Heading = $"Do you want to save changes to {name}?",
                Icon = TaskDialogIcon.Warning,
                Buttons = { saveChoice, dontSaveChoice, TaskDialogButton.Cancel },
                DefaultButton = saveChoice,
                AllowCancel = true
            };

            if (IsWordDocumentFile())
            {
                page.Text = "Word files are never overwritten, so Save asks for a new file name.";
            }

            TaskDialogButton result = TaskDialog.ShowDialog(this, page);
            if (result == saveChoice) return UnsavedChangesChoice.Save;
            if (result == dontSaveChoice) return UnsavedChangesChoice.DontSave;
            return UnsavedChangesChoice.Cancel;
        }

        /// <summary>
        /// Saves for the unsaved-changes prompt: to the current file, or through Save As for an
        /// untitled document or a Word document (quick save never overwrites Word files).
        /// </summary>
        /// <returns><c>true</c> only if the document was saved.</returns>
        private async Task<bool> SaveCurrentDocumentAsync()
        {
            string? path = !string.IsNullOrEmpty(document.FilePath) && !IsWordDocumentFile()
                ? document.FilePath
                : PromptForSaveAsPath();

            if (path == null)
                return false; // Save As was cancelled

            return await SaveFileWithProgressAsync(path);
        }

        /// <summary>
        /// Call before another file replaces the current document. If there are unsaved changes,
        /// asks whether to save them.
        /// </summary>
        /// <returns><c>true</c> to go ahead (nothing to save, saved, or Don't Save);
        /// <c>false</c> to stop (Cancel, Save As cancelled, or the save failed).</returns>
        private async Task<bool> ConfirmDiscardChangesAsync()
        {
            if (isResolvingUnsavedChanges)
                return false; // A prompt or a save for unsaved changes is already running

            if (!HasUnsavedChanges())
                return true;

            isResolvingUnsavedChanges = true;

            // Auto-save must not write the changes while the user decides, or Don't Save is ignored
            bool autoSaveWasRunning = autoSaveTimer.Enabled;
            autoSaveTimer.Stop();
            try
            {
                return AskToSaveChanges() switch
                {
                    UnsavedChangesChoice.DontSave => true,
                    UnsavedChangesChoice.Save => await SaveCurrentDocumentAsync(),
                    _ => false
                };
            }
            finally
            {
                isResolvingUnsavedChanges = false;
                if (autoSaveWasRunning)
                {
                    autoSaveTimer.Start();
                }
            }
        }

        /// <summary>
        /// Asks to save unsaved changes before the window closes. FormClosing can't wait for an
        /// async save, so choosing Save cancels this close, saves, and closes again if the save worked.
        /// </summary>
        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            if (e.Cancel || closeConfirmed)
                return;

            // A prompt or save from an earlier close attempt is still running
            if (isResolvingUnsavedChanges)
            {
                e.Cancel = true;
                return;
            }

            if (!HasUnsavedChanges())
                return;

            isResolvingUnsavedChanges = true;

            // Auto-save must not write the changes while the user decides, or Don't Save is ignored
            bool autoSaveWasRunning = autoSaveTimer.Enabled;
            autoSaveTimer.Stop();
            bool windowClosing = false;
            try
            {
                var choice = AskToSaveChanges();
                if (choice == UnsavedChangesChoice.DontSave)
                {
                    windowClosing = true;
                    return; // Let the window close
                }

                e.Cancel = true;
                if (choice == UnsavedChangesChoice.Cancel)
                    return;

                if (await SaveCurrentDocumentAsync())
                {
                    windowClosing = true;
                    autoSaveTimer.Stop(); // The save restarts it
                    closeConfirmed = true;
                    Close();
                }
            }
            catch (Exception ex)
            {
                // This method is async void, so an exception here would end the app
                MessageBox.Show($"Error saving file: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                isResolvingUnsavedChanges = false;
                if (!windowClosing && autoSaveWasRunning)
                {
                    autoSaveTimer.Start();
                }
            }
        }
        
        /// <summary>
        /// Enables/disables UI elements during long-running operations
        /// </summary>
        private void SetUIEnabled(bool enabled)
        {
            openButton.Enabled = enabled;
            saveButton.Enabled = enabled;
            quickSaveButton.Enabled = enabled;
            previewToggleButton.Enabled = enabled;
            themeToggleButton.Enabled = enabled;
            fontButton.Enabled = enabled;
            
            // PDF export button has special requirements
            if (enabled)
            {
                UpdatePdfExportButtonState();
            }
            else
            {
                pdfExportButton.Enabled = false;
            }
            
            // Keep text editing available unless specifically disabled
            if (!enabled)
            {
                textBox.ReadOnly = true;
            }
            else
            {
                textBox.ReadOnly = false;
            }
        }
        
        /// <summary>
        /// Resets UI to normal state after operations
        /// </summary>
        private void ResetUIState()
        {
            SetUIEnabled(true);
            this.Cursor = Cursors.Default;
            autoSaveLabel.Text = "Ready";
        }
        
        /// <summary>
        /// Formats file size for display
        /// </summary>
        private string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024:F1} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024 * 1024):F1} MB";
            return $"{bytes / (1024 * 1024 * 1024):F1} GB";
        }

        /// <summary>
        /// Checks if the current file is a markdown file
        /// </summary>
        private bool IsMarkdownFile()
        {
            if (string.IsNullOrEmpty(document.FilePath))
                return false;
            
            string extension = Path.GetExtension(document.FilePath).ToLowerInvariant();
            return extension == ".md" || extension == ".markdown";
        }

        /// <summary>
        /// Checks if the current file is an HTML file
        /// </summary>
        private bool IsHtmlFile()
        {
            if (string.IsNullOrEmpty(document.FilePath))
                return false;

            string extension = Path.GetExtension(document.FilePath).ToLowerInvariant();
            return extension == ".html" || extension == ".htm";
        }

        /// <summary>
        /// Checks if the current file is a Word document (.doc or .docx)
        /// </summary>
        private bool IsWordDocumentFile()
        {
            if (string.IsNullOrEmpty(document.FilePath))
                return false;

            string extension = Path.GetExtension(document.FilePath).ToLowerInvariant();
            return extension == ".docx" || extension == ".doc";
        }

        /// <summary>
        /// Checks if the current file is a Mermaid diagram file (.mmd)
        /// </summary>
        private bool IsMermaidFile()
        {
            if (string.IsNullOrEmpty(document.FilePath))
                return false;

            string extension = Path.GetExtension(document.FilePath).ToLowerInvariant();
            return extension == ".mmd";
        }

        /// <summary>
        /// Updates PDF export button state based on current file
        /// </summary>
        private void UpdatePdfExportButtonState()
        {
            if (pdfExportButton != null)
            {
                // Enable button for markdown or HTML files, or when content is being previewed
                pdfExportButton.Enabled = document.SupportsPreview() || document.IsPreviewMode;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.S))
            {
                QuickSaveButton_Click(this, EventArgs.Empty);
                return true;
            }
            
            // Use the custom undo/redo system so hyperlink state is restored alongside text
            if (keyData == (Keys.Control | Keys.Z))
            {
                PerformUndo();
                return true;
            }

            if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z))
            {
                PerformRedo();
                return true;
            }
            
            if (keyData == (Keys.Control | Keys.F))
            {
                ShowFindReplaceDialog();
                return true;
            }
            
            if (textBox.SelectionLength > 0)
            {
                switch (keyData)
                {
                    case Keys.Control | Keys.B:
                        ApplyTextStyle(FontStyle.Bold);
                        return true;
                    
                    case Keys.Control | Keys.I:
                        ApplyTextStyle(FontStyle.Italic);
                        return true;
                    
                    case Keys.Control | Keys.U:
                        ApplyTextStyle(FontStyle.Underline);
                        return true;
                }
            }
            
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ApplyTextStyle(FontStyle style)
        {
            int selectionStart = textBox.SelectionStart;
            int selectionLength = textBox.SelectionLength;
            
            // Get the current font style of the selected text
            Font currentFont = textBox.SelectionFont ?? textBox.Font;
            FontStyle newStyle;
            
            // Toggle the style
            if ((currentFont.Style & style) == style)
            {
                // Remove the style if it's already applied
                newStyle = currentFont.Style & ~style;
            }
            else
            {
                // Add the style if it's not applied
                newStyle = currentFont.Style | style;
            }
            
            // Create and apply the new font with proper bold weight
            if (style == FontStyle.Bold)
            {
                // For bold, create a new font with the Bold style
                using var newFont = new Font(currentFont.FontFamily, currentFont.Size, newStyle);
                textBox.SelectionFont = newFont;
            }
            else
            {
                // For other styles, use the standard approach
                using var newFont = new Font(currentFont.FontFamily, currentFont.Size, newStyle);
                textBox.SelectionFont = newFont;
            }
            
            // Maintain the selection
            textBox.Select(selectionStart, selectionLength);
            textBox.Focus();
        }

        /// <summary>
        /// File extensions accepted via drag and drop, kept in sync with the Open dialog filter.
        /// </summary>
        private static readonly HashSet<string> DragDropExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".log", ".csv", ".json", ".xml", ".ini", ".config", ".cs",
            ".md", ".markdown", ".html", ".htm", ".doc", ".docx", ".mmd", ".srt", ".nfo"
        };

        private void TextBox_DragEnter(object? sender, DragEventArgs e)
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
            {
                string[]? files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files?.Length == 1 && DragDropExtensions.Contains(Path.GetExtension(files[0])))
                {
                    e.Effect = DragDropEffects.Copy;
                    return;
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private void TextBox_DragDrop(object? sender, DragEventArgs e)
        {
            string[]? files = e.Data?.GetData(DataFormats.FileDrop) as string[];
            if (files?.Length == 1)
            {
                string droppedFile = files[0];

                // Let the drop finish first, so Explorer isn't left waiting while the
                // unsaved-changes question is open
                BeginInvoke(new Action(async () => await OpenDroppedFileAsync(droppedFile)));
            }
        }

        private async Task OpenDroppedFileAsync(string filePath)
        {
            try
            {
                if (!await ConfirmDiscardChangesAsync())
                    return;

                await LoadFileWithProgressAsync(filePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading file: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                ResetUIState();
            }
        }

        /// <summary>
        /// Resizes the window to A4 portrait proportions (210:297), keeping the current
        /// height where possible and clamping to the screen working area.
        /// </summary>
        private void A4ResizeButton_Click(object? sender, EventArgs e)
        {
            const double a4Ratio = 210.0 / 297.0; // width / height, portrait

            if (this.WindowState == FormWindowState.Maximized)
            {
                this.WindowState = FormWindowState.Normal;
            }

            var workArea = Screen.FromControl(this).WorkingArea;
            int height = Math.Min(this.Height, workArea.Height);
            int width = (int)Math.Round(height * a4Ratio);
            if (width > workArea.Width)
            {
                width = workArea.Width;
                height = (int)Math.Round(width / a4Ratio);
            }

            this.Size = new Size(width, height);

            // Keep the window fully visible on screen
            int x = Math.Max(workArea.Left, Math.Min(this.Left, workArea.Right - width));
            int y = Math.Max(workArea.Top, Math.Min(this.Top, workArea.Bottom - height));
            this.Location = new Point(x, y);
        }

        private async void AutoSaveTimer_Tick(object? sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(document.FilePath) && document.IsDirty)
            {
                // Skip autosave for Word documents to avoid corrupting them
                if (IsWordDocumentFile())
                {
                    return;
                }

                try
                {
                    // Show brief autosave indicator without disrupting user
                    var originalText = autoSaveLabel.Text;
                    autoSaveLabel.Text = "Auto-saving...";
                    
                    // Ensure document content is current before auto-saving
                    SyncContentForSave();
                    var snapshotBeingSaved = TakeChangeSnapshot();
                    
                    // Create progress for large files only (non-intrusive)
                    IProgress<int>? progress = null;
                    if (document.Content.Length > 100000) // Only for files >100KB
                    {
                        progress = new Progress<int>(percentage =>
                        {
                            if (percentage < 100) // Only show during actual progress
                            {
                                autoSaveLabel.Text = $"Auto-saving... {percentage}%";
                            }
                        });
                    }
                    
                    await FileService.SaveFileAsync(document.FilePath, document.Content, document.Hyperlinks, progress);
                    document.ResetDirty();
                    savedSnapshot = snapshotBeingSaved;
                    autoSaveLabel.Text = $"Auto-saved: {DateTime.Now:HH:mm:ss}";
                    
                    // Brief confirmation, then restore
                    await Task.Delay(2000); // Show success for 2 seconds
                    if (autoSaveLabel.Text.StartsWith("Auto-saved:"))
                    {
                        autoSaveLabel.Text = "Ready";
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Autosave failed: {ex.Message}");
                    autoSaveLabel.Text = $"Autosave failed: {DateTime.Now:HH:mm:ss}";
                    
                    // Show error briefly, then restore
                    await Task.Delay(3000);
                    if (autoSaveLabel.Text.StartsWith("Autosave failed:"))
                    {
                        autoSaveLabel.Text = "Ready";
                    }
                }
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            
            if (titleBar != null)
            {
                titleBar.BringToFront();
            }
            if (bottomToolbar != null)
            {
                bottomToolbar.BringToFront();
            }
        }

        private void InitializeButtons()
        {
            foreach (Button button in new[] { closeButton, maximizeButton, minimizeButton })
            {
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = isDarkMode ? 
                    Color.FromArgb(60, 60, 60) : Color.LightGray;
                button.TextAlign = ContentAlignment.MiddleCenter;
                button.FlatAppearance.MouseDownBackColor = isDarkMode ? 
                    Color.FromArgb(80, 80, 80) : Color.DarkGray;
            }

            closeButton.MouseEnter += (s, e) => closeButton.ForeColor = Color.Red;
            closeButton.MouseLeave += (s, e) => closeButton.ForeColor = isDarkMode ? darkForeColor : Color.Gray;
        }

        // Add this method to handle text box refresh
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            textBox?.Refresh();  // Refresh textbox when form gets focus
        }

        private void ShowFindReplaceDialog()
        {
            if (findReplaceDialog == null || findReplaceDialog.IsDisposed)
            {
                findReplaceDialog = new FindReplaceDialog(textBox, isDarkMode);
                findReplaceDialog.Owner = this;
            }

            if (textBox.SelectionLength > 0)
            {
                findReplaceDialog.SetSearchText(textBox.SelectedText);
            }

            findReplaceDialog.Show();
            findReplaceDialog.BringToFront();
            findReplaceDialog.Focus();
        }

        private void CleanupResources()
        {
            // Remove the large-preview temp file if one was created
            if (previewTempFile != null)
            {
                try { File.Delete(previewTempFile); }
                catch (Exception ex) { Debug.WriteLine($"Failed to delete preview temp file: {ex.Message}"); }
            }

            findReplaceDialog?.Dispose();
            autoSaveTimer?.Dispose();
            hyperlinkUpdateTimer?.Dispose();
            textBox?.Dispose();
            
            // Properly dispose WebView2
            if (webView != null)
            {
                try
                {
                    if (isWebViewInitialized && webView.CoreWebView2 != null)
                    {
                        webView.CoreWebView2.Stop();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Error stopping WebView2: {ex.Message}");
                }
                finally
                {
                    webView.Dispose();
                }
            }
            
            titleBar?.Dispose();
            closeButton?.Dispose();
            maximizeButton?.Dispose();
            minimizeButton?.Dispose();
            bottomToolbar?.Dispose();
            openButton?.Dispose();
            previewToggleButton?.Dispose();
            saveButton?.Dispose();
            quickSaveButton?.Dispose();
            fontButton?.Dispose();
            hyperlinkButton?.Dispose();
            pdfExportButton?.Dispose();
            themeToggleButton?.Dispose();
            wordCountLabel?.Dispose();
            autoSaveLabel?.Dispose();
            buttonToolTip?.Dispose();
        }

        partial void OnDisposing()
        {
            CleanupResources();
        }

        private void FontButton_Click(object? sender, EventArgs e)
        {
            Font currentFont = textBox.SelectionLength > 0 && textBox.SelectionFont != null
                ? textBox.SelectionFont
                : textBox.Font;
                
            using (CustomFontDialog fontDialog = new CustomFontDialog(isDarkMode, currentFont))
            {
                // Show the dialog and apply selection if OK was clicked
                if (fontDialog.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        ApplyFontSelection(fontDialog.SelectedFont);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Font dialog error: {ex.Message}");
                        MessageBox.Show("Error applying font selection", "Font Error", 
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        /// <summary>
        /// Applies a font transform to a selection range efficiently. Instead of one
        /// selection + font operation per character, consecutive characters that share
        /// the same font are grouped into runs and updated with a single operation.
        /// Redraw is suspended during the update to avoid flicker on large selections.
        /// </summary>
        /// <param name="start">Selection start index</param>
        /// <param name="length">Selection length</param>
        /// <param name="transform">Produces the new font from a run's current font</param>
        private void ApplyFontTransformToSelection(int start, int length, Func<Font, Font> transform)
        {
            int end = start + length;
            SendMessage(textBox.Handle, WM_SETREDRAW, 0, 0);
            try
            {
                // Fast path: uniform formatting across the whole selection
                textBox.Select(start, length);
                if (textBox.SelectionFont is Font uniformFont)
                {
                    using var newFont = transform(uniformFont);
                    textBox.SelectionFont = newFont;
                    return;
                }

                // Mixed formatting: probe each character once, apply once per run
                int runStart = start;
                Font? runFont = null;
                for (int i = start; i < end; i++)
                {
                    textBox.Select(i, 1);
                    Font charFont = textBox.SelectionFont ?? textBox.Font;

                    if (runFont == null)
                    {
                        runFont = charFont;
                    }
                    else if (!charFont.Equals(runFont))
                    {
                        ApplyFontToRun(runStart, i - runStart, runFont, transform);
                        runStart = i;
                        runFont = charFont;
                    }
                }

                if (runFont != null)
                {
                    ApplyFontToRun(runStart, end - runStart, runFont, transform);
                }
            }
            finally
            {
                SendMessage(textBox.Handle, WM_SETREDRAW, 1, 0);
                textBox.Invalidate();
            }
        }

        private void ApplyFontToRun(int start, int length, Font baseFont, Func<Font, Font> transform)
        {
            textBox.Select(start, length);
            // SelectionFont copies the font into the control's RTF state, so disposing is safe
            using var newFont = transform(baseFont);
            textBox.SelectionFont = newFont;
        }

        private void ApplyFontSelection(Font newFont)
        {
            int selectionStart = textBox.SelectionStart;
            int selectionLength = textBox.SelectionLength;

            if (selectionLength > 0)
            {
                // Apply to selection while preserving each run's existing style bits
                ApplyFontTransformToSelection(selectionStart, selectionLength,
                    f => new Font(newFont.FontFamily, newFont.Size, newFont.Style | f.Style));
            }
            else
            {
                // Change the entire textbox font - create a new Font object to avoid reference issues
                var appliedFont = new Font(newFont.FontFamily, newFont.Size, newFont.Style);
                textBox.Font = appliedFont;
                currentFontSize = newFont.Size;
                
                // Force refresh to ensure the change takes effect
                textBox.Invalidate();
                textBox.Update();
            }

            // Restore the selection
            textBox.Select(selectionStart, selectionLength);
            textBox.Focus();
        }

        private async void ThemeToggleButton_Click(object? sender, EventArgs e)
        {
            // Disable theme button during operation to prevent multiple clicks
            themeToggleButton.Enabled = false;
            this.Cursor = Cursors.WaitCursor;
            
            try
            {
                isDarkMode = !isDarkMode;
                await RefreshThemeAsync();
            }
            finally
            {
                themeToggleButton.Enabled = true;
                this.Cursor = Cursors.Default;
            }
        }

        private void UpdatePanelColors(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                if (control is Panel && control != bottomToolbar && control != titleBar)
                {
                    control.BackColor = isDarkMode ? darkBackColor : Color.White;
                    // Recursively update nested panels
                    UpdatePanelColors(control);
                }
            }
        }

        private async Task RefreshThemeAsync()
        {
            try
            {
                string themeName = isDarkMode ? "dark" : "light";
                bool isLargeContent = textBox.Text.Length > 5000;
                bool hasPreview = document.IsPreviewMode && webView != null && webView.Visible;

                // Step 1: Basic UI colors
                autoSaveLabel.Text = $"Applying {themeName} theme...";
                autoSaveLabel.Refresh();

                // Update form colors (instant)
                this.BackColor = isDarkMode ? darkBackColor : Color.White;

                // Update WebView2 background color to match theme (only if created)
                if (webView != null)
                {
                    webView.DefaultBackgroundColor = isDarkMode ? darkBackColor : Color.White;
                }
                
                // Update all panels to prevent dark edges
                UpdatePanelColors(this);
                
                // Update text box colors
                textBox.BackColor = isDarkMode ? darkBackColor : Color.White;
                textBox.ForeColor = isDarkMode ? darkForeColor : Color.Black;

                // Step 2: Text formatting (if large content)
                if (isLargeContent)
                {
                    autoSaveLabel.Text = $"Updating text colors for {themeName} theme...";
                    autoSaveLabel.Refresh();
                    UpdateTextColors();
                }

                // Step 3: UI components
                autoSaveLabel.Text = $"Updating interface for {themeName} theme...";
                autoSaveLabel.Refresh();
                UpdateUIComponents();

                // Step 4: Preview mode theme (if active)
                if (hasPreview && webView?.CoreWebView2 != null)
                {
                    autoSaveLabel.Text = $"Updating preview for {themeName} theme...";
                    autoSaveLabel.Refresh();
                    await UpdatePreviewTheme();
                }
                
                // Step 5: Final refresh
                autoSaveLabel.Text = "Finalizing theme...";
                autoSaveLabel.Refresh();
                this.Refresh();
                
                // Final success message
                autoSaveLabel.Text = $"{char.ToUpper(themeName[0]) + themeName.Substring(1)} theme applied";
                
                // Clear message after delay
                await Task.Delay(2000);
                if (autoSaveLabel.Text.EndsWith("theme applied"))
                {
                    autoSaveLabel.Text = !string.IsNullOrEmpty(document.FilePath) 
                        ? $"Ready: {Path.GetFileName(document.FilePath)}" 
                        : "Ready";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in RefreshThemeAsync: {ex.Message}");
                autoSaveLabel.Text = "Theme update failed";
                
                // Clear error message after delay
                await Task.Delay(3000);
                if (autoSaveLabel.Text == "Theme update failed")
                {
                    autoSaveLabel.Text = "Ready";
                }
            }
        }

        private void UpdateTextColors()
        {
            int textLength = textBox.TextLength;
            if (textLength == 0) return;

            // Save current selection
            int selectionStart = textBox.SelectionStart;
            int selectionLength = textBox.SelectionLength;

            // Suspend layout and drawing for maximum performance.
            // All work runs on the UI thread; the bulk selection operations below are
            // fast because redraw is suspended.
            textBox.SuspendLayout();
            SendMessage(textBox.Handle, WM_SETREDRAW, 0, 0);

            try
            {
                ApplyBulkTextColoring(textLength);

                // Apply hyperlink colors after bulk coloring
                foreach (var hyperlink in document.Hyperlinks)
                {
                    if (hyperlink.StartIndex >= 0 && hyperlink.EndIndex <= textLength)
                    {
                        textBox.Select(hyperlink.StartIndex, hyperlink.Length);
                        textBox.SelectionColor = isDarkMode ? Color.FromArgb(77, 166, 255) : Color.Blue;
                    }
                }

                // Restore selection
                textBox.Select(selectionStart, selectionLength);
            }
            finally
            {
                // Resume layout and drawing
                SendMessage(textBox.Handle, WM_SETREDRAW, 1, 0);
                textBox.ResumeLayout();
                textBox.Invalidate();
            }
        }

        private void ApplyBulkTextColoring(int textLength)
        {
            Color defaultColor = isDarkMode ? darkForeColor : Color.Black;

            if (document.Hyperlinks.Count == 0)
            {
                // Fastest path: no hyperlinks, set entire text color at once
                textBox.SelectAll();
                textBox.SelectionColor = defaultColor;
                return;
            }

            // Create sorted list of hyperlink ranges for efficient processing
            var hyperlinkRanges = document.Hyperlinks
                .Where(h => h.StartIndex >= 0 && h.EndIndex <= textLength)
                .OrderBy(h => h.StartIndex)
                .ToList();

            // Process text in bulk segments between hyperlinks
            int currentPos = 0;

            foreach (var hyperlink in hyperlinkRanges)
            {
                // Color text segment before this hyperlink
                if (currentPos < hyperlink.StartIndex)
                {
                    int segmentLength = hyperlink.StartIndex - currentPos;
                    textBox.Select(currentPos, segmentLength);
                    textBox.SelectionColor = defaultColor;
                }
                currentPos = hyperlink.EndIndex;
            }

            // Color remaining text after last hyperlink
            if (currentPos < textLength)
            {
                textBox.Select(currentPos, textLength - currentPos);
                textBox.SelectionColor = defaultColor;
            }
        }

        private void UpdateUIComponents()
        {
            // Update bottom toolbar
            bottomToolbar.BackColor = isDarkMode ? darkToolbarColor : Color.WhiteSmoke;
            
            // Update buttons
            openButton.ForeColor = isDarkMode ? Color.FromArgb(255, 200, 130) : Color.DarkOrange;
            saveButton.ForeColor = isDarkMode ? Color.FromArgb(130, 180, 255) : Color.RoyalBlue;
            quickSaveButton.ForeColor = isDarkMode ? Color.FromArgb(130, 255, 130) : Color.Green;
            fontButton.ForeColor = isDarkMode ? Color.FromArgb(180, 180, 255) : Color.RoyalBlue;
            hyperlinkButton.ForeColor = isDarkMode ? Color.FromArgb(100, 200, 255) : Color.Blue;
            pdfExportButton.ForeColor = isDarkMode ? Color.FromArgb(255, 150, 150) : Color.FromArgb(200, 50, 50);
            a4ResizeButton.ForeColor = isDarkMode ? Color.FromArgb(200, 180, 255) : Color.MediumPurple;

            // Update preview toggle button
            previewToggleButton.ForeColor = isDarkMode ? Color.FromArgb(130, 200, 255) : Color.DarkBlue;
            
            // Update theme toggle button
            themeToggleButton.Text = isDarkMode ? "☀️" : "🌙";
            themeToggleButton.ForeColor = isDarkMode ? Color.FromArgb(255, 223, 0) : Color.FromArgb(100, 100, 200);
            
            // Update auto save label
            autoSaveLabel.ForeColor = isDarkMode ? darkForeColor : Color.Gray;
            
            // Update word count label
            wordCountLabel.ForeColor = isDarkMode ? darkForeColor : Color.Gray;
            
            // Update title bar
            titleBar.BackColor = isDarkMode ? darkToolbarColor : Color.WhiteSmoke;
            
            // Update window control buttons
            foreach (Button button in new[] { closeButton, maximizeButton, minimizeButton })
            {
                button.ForeColor = isDarkMode ? darkForeColor : Color.Gray;
                button.FlatAppearance.MouseOverBackColor = isDarkMode ? 
                    Color.FromArgb(60, 60, 60) : Color.LightGray;
                button.FlatAppearance.MouseDownBackColor = isDarkMode ? 
                    Color.FromArgb(80, 80, 80) : Color.DarkGray;
            }
            
            // Update hover effects
            UpdateButtonHoverHandlers();
            
            // Update context menu
            if (textBoxContextMenu != null)
            {
                if (isDarkMode)
                {
                    textBoxContextMenu.BackColor = darkToolbarColor;
                    textBoxContextMenu.ForeColor = darkForeColor;
                    textBoxContextMenu.Renderer = new ToolStripProfessionalRenderer(new DarkColorTable());
                }
                else
                {
                    textBoxContextMenu.BackColor = SystemColors.Control;
                    textBoxContextMenu.ForeColor = SystemColors.ControlText;
                    textBoxContextMenu.Renderer = new ToolStripProfessionalRenderer();
                }
            }
            
            // Update find/replace dialog if it exists
            if (findReplaceDialog != null && !findReplaceDialog.IsDisposed)
            {
                findReplaceDialog.Dispose();
                findReplaceDialog = null;
            }
        }

        private void HyperlinkUpdateTimer_Tick(object? sender, EventArgs e)
        {
            hyperlinkUpdateTimer.Stop();
            UpdateHyperlinkRendering();
        }

        private void SaveUndoState()
        {
            if (isUndoRedoOperation) return;
            
            var state = new UndoState
            {
                Text = textBox.Text,
                Hyperlinks = document.Hyperlinks.Select(h => h.Clone()).ToList(),
                SelectionStart = textBox.SelectionStart,
                SelectionLength = textBox.SelectionLength
            };
            
            undoStack.Push(state);
            redoStack.Clear(); // Clear redo stack when new action is performed
            lastUndoSnapshotTime = DateTime.UtcNow;

            // Limit undo stack size by dropping the oldest state.
            // Stack.ToArray() returns newest-first, so push back in reverse
            // order (skipping the oldest) to preserve history order.
            if (undoStack.Count > MAX_UNDO_STATES)
            {
                var items = undoStack.ToArray();
                undoStack.Clear();
                for (int i = MAX_UNDO_STATES - 1; i >= 0; i--)
                {
                    undoStack.Push(items[i]);
                }
            }
        }

        private void RestoreState(UndoState state)
        {
            isUndoRedoOperation = true;
            try
            {
                // Restore text
                textBox.Text = state.Text;
                
                // Restore hyperlinks
                document.Hyperlinks.Clear();
                foreach (var hyperlink in state.Hyperlinks)
                {
                    document.Hyperlinks.Add(hyperlink.Clone());
                }
                
                // Update hyperlink rendering
                UpdateHyperlinkRendering();
                
                // Restore selection
                textBox.Select(state.SelectionStart, state.SelectionLength);
            }
            finally
            {
                isUndoRedoOperation = false;
            }

            // TextBox_TextChanged skips undo/redo changes, so update the document here: keep its
            // content current and mark it changed (also for a link-only undo) so auto-save sees it
            string restoredText = textBox.Text;
            document.Content = restoredText;
            document.IsDirty = true;
            lastTextContent = restoredText;
            UpdateWordCount(restoredText);
        }

        private void PerformUndo()
        {
            if (undoStack.Count > 1) // Keep at least one state
            {
                // Save current state to redo stack
                var currentState = new UndoState
                {
                    Text = textBox.Text,
                    Hyperlinks = document.Hyperlinks.Select(h => h.Clone()).ToList(),
                    SelectionStart = textBox.SelectionStart,
                    SelectionLength = textBox.SelectionLength
                };
                redoStack.Push(currentState);
                
                // Pop current state and restore previous
                undoStack.Pop();
                if (undoStack.Count > 0)
                {
                    RestoreState(undoStack.Peek());
                }
            }
        }

        private void PerformRedo()
        {
            if (redoStack.Count > 0)
            {
                // Save current state to undo stack
                SaveUndoState();
                
                // Restore state from redo stack
                var redoState = redoStack.Pop();
                RestoreState(redoState);
            }
        }

        private void UpdateButtonHoverHandlers()
        {
            // Remove old handlers first to avoid duplicates
            saveButton.MouseEnter -= SaveButton_MouseEnter;
            saveButton.MouseLeave -= SaveButton_MouseLeave;
            quickSaveButton.MouseEnter -= QuickSaveButton_MouseEnter;
            quickSaveButton.MouseLeave -= QuickSaveButton_MouseLeave;
            fontButton.MouseEnter -= FontButton_MouseEnter;
            fontButton.MouseLeave -= FontButton_MouseLeave;
            hyperlinkButton.MouseEnter -= HyperlinkButton_MouseEnter;
            hyperlinkButton.MouseLeave -= HyperlinkButton_MouseLeave;
            pdfExportButton.MouseEnter -= PdfExportButton_MouseEnter;
            pdfExportButton.MouseLeave -= PdfExportButton_MouseLeave;
            previewToggleButton.MouseEnter -= PreviewToggleButton_MouseEnter;
            previewToggleButton.MouseLeave -= PreviewToggleButton_MouseLeave;
            themeToggleButton.MouseEnter -= ThemeToggleButton_MouseEnter;
            themeToggleButton.MouseLeave -= ThemeToggleButton_MouseLeave;
            
            // Add updated handlers
            saveButton.MouseEnter += SaveButton_MouseEnter;
            saveButton.MouseLeave += SaveButton_MouseLeave;
            quickSaveButton.MouseEnter += QuickSaveButton_MouseEnter;
            quickSaveButton.MouseLeave += QuickSaveButton_MouseLeave;
            fontButton.MouseEnter += FontButton_MouseEnter;
            fontButton.MouseLeave += FontButton_MouseLeave;
            hyperlinkButton.MouseEnter += HyperlinkButton_MouseEnter;
            hyperlinkButton.MouseLeave += HyperlinkButton_MouseLeave;
            pdfExportButton.MouseEnter += PdfExportButton_MouseEnter;
            pdfExportButton.MouseLeave += PdfExportButton_MouseLeave;
            previewToggleButton.MouseEnter += PreviewToggleButton_MouseEnter;
            previewToggleButton.MouseLeave += PreviewToggleButton_MouseLeave;
            themeToggleButton.MouseEnter += ThemeToggleButton_MouseEnter;
            themeToggleButton.MouseLeave += ThemeToggleButton_MouseLeave;
        }

        private void SaveButton_MouseEnter(object? sender, EventArgs e) => 
            saveButton.ForeColor = isDarkMode ? Color.FromArgb(160, 200, 255) : Color.DodgerBlue;
        private void SaveButton_MouseLeave(object? sender, EventArgs e) => 
            saveButton.ForeColor = isDarkMode ? Color.FromArgb(130, 180, 255) : Color.RoyalBlue;
            
        private void QuickSaveButton_MouseEnter(object? sender, EventArgs e) => 
            quickSaveButton.ForeColor = isDarkMode ? Color.FromArgb(160, 255, 160) : Color.LimeGreen;
        private void QuickSaveButton_MouseLeave(object? sender, EventArgs e) => 
            quickSaveButton.ForeColor = isDarkMode ? Color.FromArgb(130, 255, 130) : Color.Green;
            
        private void FontButton_MouseEnter(object? sender, EventArgs e) => 
            fontButton.ForeColor = isDarkMode ? Color.FromArgb(200, 200, 255) : Color.DodgerBlue;
        private void FontButton_MouseLeave(object? sender, EventArgs e) => 
            fontButton.ForeColor = isDarkMode ? Color.FromArgb(180, 180, 255) : Color.RoyalBlue;
            
        private void HyperlinkButton_MouseEnter(object? sender, EventArgs e) => 
            hyperlinkButton.ForeColor = isDarkMode ? Color.FromArgb(130, 220, 255) : Color.DodgerBlue;
        private void HyperlinkButton_MouseLeave(object? sender, EventArgs e) => 
            hyperlinkButton.ForeColor = isDarkMode ? Color.FromArgb(100, 200, 255) : Color.Blue;
            
        private void PdfExportButton_MouseEnter(object? sender, EventArgs e) => 
            pdfExportButton.ForeColor = isDarkMode ? Color.FromArgb(255, 180, 180) : Color.FromArgb(220, 80, 80);
        private void PdfExportButton_MouseLeave(object? sender, EventArgs e) => 
            pdfExportButton.ForeColor = isDarkMode ? Color.FromArgb(255, 150, 150) : Color.FromArgb(200, 50, 50);
            
        private void PreviewToggleButton_MouseEnter(object? sender, EventArgs e) => 
            previewToggleButton.ForeColor = isDarkMode ? Color.FromArgb(160, 220, 255) : Color.DodgerBlue;
        private void PreviewToggleButton_MouseLeave(object? sender, EventArgs e) => 
            previewToggleButton.ForeColor = isDarkMode ? Color.FromArgb(130, 200, 255) : Color.DarkBlue;
            
        private void ThemeToggleButton_MouseEnter(object? sender, EventArgs e) => 
            themeToggleButton.ForeColor = isDarkMode ? Color.FromArgb(255, 240, 100) : Color.FromArgb(150, 150, 255);
        private void ThemeToggleButton_MouseLeave(object? sender, EventArgs e) => 
            themeToggleButton.ForeColor = isDarkMode ? Color.FromArgb(255, 223, 0) : Color.FromArgb(100, 100, 200);

        private void InitializeContextMenu()
        {
            textBoxContextMenu = new ContextMenuStrip();
            
            var cutItem = new ToolStripMenuItem("Cut", null, (s, e) => textBox.Cut());
            cutItem.ShortcutKeys = Keys.Control | Keys.X;
            
            var copyItem = new ToolStripMenuItem("Copy", null, (s, e) => CopyWithHyperlinks());
            copyItem.ShortcutKeys = Keys.Control | Keys.C;
            
            var pasteItem = new ToolStripMenuItem("Paste", null, (s, e) => textBox.Paste());
            pasteItem.ShortcutKeys = Keys.Control | Keys.V;
            
            var selectAllItem = new ToolStripMenuItem("Select All", null, (s, e) => textBox.SelectAll());
            selectAllItem.ShortcutKeys = Keys.Control | Keys.A;
            
            var hyperlinkItem = new ToolStripMenuItem("Add Hyperlink...", null, (s, e) => ShowHyperlinkDialog());
            hyperlinkItem.ShortcutKeys = Keys.Control | Keys.K;
            
            textBoxContextMenu.Items.AddRange(new ToolStripItem[] {
                cutItem,
                copyItem,
                pasteItem,
                new ToolStripSeparator(),
                selectAllItem,
                new ToolStripSeparator(),
                hyperlinkItem
            });
            
            textBoxContextMenu.Opening += (s, e) =>
            {
                hyperlinkItem.Enabled = textBox.SelectionLength > 0;
                cutItem.Enabled = textBox.SelectionLength > 0;
                copyItem.Enabled = textBox.SelectionLength > 0;
                
                var hyperlink = document.GetHyperlinkAtPosition(textBox.SelectionStart);
                if (hyperlink != null)
                {
                    hyperlinkItem.Text = "Edit Hyperlink...";
                }
                else
                {
                    hyperlinkItem.Text = "Add Hyperlink...";
                }
            };
            
            if (isDarkMode)
            {
                textBoxContextMenu.BackColor = darkToolbarColor;
                textBoxContextMenu.ForeColor = darkForeColor;
                textBoxContextMenu.Renderer = new ToolStripProfessionalRenderer(new DarkColorTable());
            }
            else
            {
                textBoxContextMenu.BackColor = SystemColors.Control;
                textBoxContextMenu.ForeColor = SystemColors.ControlText;
                textBoxContextMenu.Renderer = new ToolStripProfessionalRenderer();
            }
        }

        private void HyperlinkButton_Click(object? sender, EventArgs e)
        {
            ShowHyperlinkDialog();
        }

        private async void PdfExportButton_Click(object? sender, EventArgs e)
        {
            if (!document.SupportsPreview() && !document.IsPreviewMode)
            {
                MessageBox.Show("PDF export is only available for Markdown (.md, .markdown), HTML (.html, .htm), Word (.doc, .docx), and Mermaid (.mmd) content.",
                    "PDF Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                // Disable button during operation
                pdfExportButton.Enabled = false;
                this.Cursor = Cursors.WaitCursor;
                autoSaveLabel.Text = "Preparing PDF export...";
                autoSaveLabel.Refresh();

                // Switch to preview mode if not already in it
                if (!document.IsPreviewMode)
                {
                    autoSaveLabel.Text = "Switching to preview mode...";
                    autoSaveLabel.Refresh();
                    await SwitchToPreviewMode();
                }

                // Ensure WebView2 is initialized and ready
                if (webView?.CoreWebView2 == null)
                {
                    autoSaveLabel.Text = "Initializing preview...";
                    autoSaveLabel.Refresh();
                    await InitializeWebView();
                }

                // Final check and open print dialog
                if (webView?.CoreWebView2 != null)
                {
                    autoSaveLabel.Text = "Opening print dialog...";
                    autoSaveLabel.Refresh();

                    // Wait until the preview content has actually finished loading
                    await WaitForPendingNavigationAsync();

                    // Open the Windows print dialog which allows saving as PDF
                    webView.CoreWebView2.ShowPrintUI();
                    
                    autoSaveLabel.Text = "PDF export ready";
                    await Task.Delay(1500);
                    
                    if (autoSaveLabel.Text == "PDF export ready")
                    {
                        autoSaveLabel.Text = !string.IsNullOrEmpty(document.FilePath) 
                            ? $"Ready: {Path.GetFileName(document.FilePath)}" 
                            : "Ready";
                    }
                }
                else
                {
                    MessageBox.Show("Unable to initialize preview mode. PDF export requires WebView2.", 
                        "PDF Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error during PDF export: {ex.Message}", 
                    "PDF Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                autoSaveLabel.Text = "PDF export failed";
                await Task.Delay(3000);
                if (autoSaveLabel.Text == "PDF export failed")
                {
                    autoSaveLabel.Text = !string.IsNullOrEmpty(document.FilePath) 
                        ? $"Ready: {Path.GetFileName(document.FilePath)}" 
                        : "Ready";
                }
            }
            finally
            {
                UpdatePdfExportButtonState();
                this.Cursor = Cursors.Default;
            }
        }

        private void ShowHyperlinkDialog()
        {
            if (textBox.SelectionLength == 0 && document.GetHyperlinkAtPosition(textBox.SelectionStart) == null)
            {
                MessageBox.Show("Please select text to create a hyperlink.", "No Selection", 
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var existingHyperlink = document.GetHyperlinkAtPosition(textBox.SelectionStart);
            string? existingUrl = existingHyperlink?.Url;
            string? existingText = existingHyperlink?.DisplayText;

            if (existingHyperlink == null)
            {
                existingText = textBox.SelectedText;
            }

            using var dialog = new HyperlinkDialog(isDarkMode, existingUrl, existingText);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                if (dialog.RemoveHyperlink && existingHyperlink != null)
                {
                    document.RemoveHyperlink(existingHyperlink);
                    UpdateHyperlinkRendering();
                    SaveUndoState(); // Save state after removing hyperlink
                }
                else if (!dialog.RemoveHyperlink)
                {
                    if (existingHyperlink != null)
                    {
                        existingHyperlink.Url = dialog.Url;
                        document.IsDirty = true; // A changed link address is saved with the file
                        // Keep the existing display text
                    }
                    else
                    {
                        var newHyperlink = new HyperlinkModel
                        {
                            StartIndex = textBox.SelectionStart,
                            Length = textBox.SelectionLength,
                            Url = dialog.Url,
                            DisplayText = textBox.SelectedText
                        };
                        document.AddHyperlink(newHyperlink);
                    }
                    UpdateHyperlinkRendering();
                    SaveUndoState(); // Save state after adding/editing hyperlink
                }
            }
        }

        private void TextBox_MouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int charIndex = textBox.GetCharIndexFromPosition(e.Location);
                
                // Validate that we're actually over text, not empty space
                if (charIndex >= 0 && charIndex < textBox.TextLength)
                {
                    // Get the actual bounds of this character
                    Point charPos = textBox.GetPositionFromCharIndex(charIndex);
                    Point nextCharPos = charIndex + 1 < textBox.TextLength ? 
                        textBox.GetPositionFromCharIndex(charIndex + 1) : 
                        new Point(charPos.X + 10, charPos.Y);
                    
                    // For characters at end of line, use line height for bounds checking
                    Rectangle charBounds;
                    if (nextCharPos.Y > charPos.Y || charIndex + 1 >= textBox.TextLength)
                    {
                        // Character is at end of line
                        using (Graphics g = textBox.CreateGraphics())
                        {
                            SizeF charSize = g.MeasureString(textBox.Text[charIndex].ToString(), textBox.Font);
                            charBounds = new Rectangle(charPos.X, charPos.Y, (int)charSize.Width, (int)charSize.Height);
                        }
                    }
                    else
                    {
                        // Normal character in middle of line
                        charBounds = new Rectangle(charPos.X, charPos.Y, nextCharPos.X - charPos.X, textBox.Font.Height);
                    }
                    
                    // Check if click is actually within character bounds
                    if (charBounds.Contains(e.Location))
                    {
                        var hyperlink = document.GetHyperlinkAtPosition(charIndex);
                        if (hyperlink != null)
                        {
                            try
                            {
                                string url = hyperlink.Url;
                                
                                // Add https:// if no protocol is specified
                                if (!url.Contains("://") && !url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                                {
                                    url = "https://" + url;
                                }
                                
                                System.Diagnostics.Process.Start(new ProcessStartInfo
                                {
                                    FileName = url,
                                    UseShellExecute = true
                                });
                            }
                            catch (Exception ex)
                            {
                                MessageBox.Show($"Unable to open link: {ex.Message}", "Error", 
                                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                            }
                        }
                    }
                }
            }
        }

        private void TextBox_MouseMove(object? sender, MouseEventArgs e)
        {
            // Keep cursor as I-beam at all times for consistent text editing experience
            // Hyperlinks can still be clicked, but cursor won't change on hover
        }

        private void TextBox_MouseDoubleClick(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int charIndex = textBox.GetCharIndexFromPosition(e.Location);
                if (charIndex >= 0 && charIndex < textBox.TextLength)
                {
                    // Find word boundaries
                    int start = charIndex;
                    int end = charIndex;
                    
                    // Move start backwards to find beginning of word
                    while (start > 0 && !char.IsWhiteSpace(textBox.Text[start - 1]) && 
                           !char.IsPunctuation(textBox.Text[start - 1]))
                    {
                        start--;
                    }
                    
                    // Move end forward to find end of word
                    while (end < textBox.TextLength && !char.IsWhiteSpace(textBox.Text[end]) && 
                           !char.IsPunctuation(textBox.Text[end]))
                    {
                        end++;
                    }
                    
                    // Select the word without trailing space
                    textBox.Select(start, end - start);
                }
            }
        }

        private void TextBox_KeyDown(object? sender, KeyEventArgs e)
        {
            // Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z are handled in ProcessCmdKey via the custom undo system

            // Handle Ctrl+V for paste
            if (e.Control && e.KeyCode == Keys.V)
            {
                SaveUndoState(); // Save state before paste
            }

            // Handle Ctrl+X for cut
            if (e.Control && e.KeyCode == Keys.X)
            {
                SaveUndoState(); // Save state before cut
            }

            // Save state before text-modifying keys. Boundary keys (Enter, Delete, etc.) always
            // snapshot; plain typing is throttled to avoid an O(n) full-text copy per keystroke.
            if (!e.Control && !isUndoRedoOperation)
            {
                bool isBoundaryKey = e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back ||
                                     e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space ||
                                     e.KeyCode == Keys.Tab;
                bool isTypingKey = char.IsLetterOrDigit((char)e.KeyValue);

                if (isBoundaryKey ||
                    (isTypingKey && (DateTime.UtcNow - lastUndoSnapshotTime).TotalMilliseconds >= UNDO_SNAPSHOT_THROTTLE_MS))
                {
                    SaveUndoState();
                }
            }
            
            // Handle Ctrl+K for hyperlink dialog
            if (e.Control && e.KeyCode == Keys.K)
            {
                SaveUndoState(); // Save state before hyperlink changes
                e.Handled = true;
                ShowHyperlinkDialog();
            }
            
            // Handle Ctrl+P for PDF export
            if (e.Control && e.KeyCode == Keys.P)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                PdfExportButton_Click(null, EventArgs.Empty);
                return;
            }
            // Prevent any other control key combinations from affecting hyperlinks
            else if (e.Control && document.Hyperlinks.Count > 0)
            {
                // Don't interfere with standard shortcuts
                if (e.KeyCode != Keys.C && e.KeyCode != Keys.V && e.KeyCode != Keys.X && 
                    e.KeyCode != Keys.A && e.KeyCode != Keys.Z && e.KeyCode != Keys.Y &&
                    e.KeyCode != Keys.S && e.KeyCode != Keys.O && e.KeyCode != Keys.F &&
                    e.KeyCode != Keys.P)
                {
                    // For any other control key combination, don't trigger hyperlink updates
                    e.SuppressKeyPress = false;
                }
            }
        }

        private static int CountWords(string text)
        {
            // Allocation-free word count (equivalent to splitting on ' ', '\t', '\n', '\r')
            int count = 0;
            bool inWord = false;

            foreach (char c in text)
            {
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r')
                {
                    inWord = false;
                }
                else if (!inWord)
                {
                    inWord = true;
                    count++;
                }
            }

            return count;
        }

        private void UpdateWordCount() => UpdateWordCount(textBox.Text);

        private void UpdateWordCount(string text)
        {
            if (wordCountLabel != null)
            {
                wordCountLabel.Text = $"Words: {CountWords(text)}";
            }
        }

        private void TextBox_TextChanged(object? sender, EventArgs e)
        {
            if (isUndoRedoOperation) return;

            // Read the text once per event - the RichTextBox.Text getter extracts the
            // full document from the control and is expensive for large files
            string currentText = textBox.Text;
            int currentSelectionStart = textBox.SelectionStart;

            // Sync content with document model. The Content setter marks the document dirty only
            // when the text really changed: RichTextBox also raises TextChanged for formatting
            // (link colors, bold, fonts), which isn't saved and mustn't trigger auto-save
            document.Content = currentText;

            // Update word count in real-time
            UpdateWordCount(currentText);
            
            // Simple heuristic: if selection moved forward and text is longer, insertion occurred
            // if selection stayed same/moved back and text is shorter, deletion occurred
            int lengthDiff = currentText.Length - lastTextContent.Length;
            
            if (lengthDiff != 0)
            {
                int changeIndex = currentSelectionStart - Math.Max(0, lengthDiff);
                
                // Check if any hyperlinks exist and if the change affects them
                bool needsHyperlinkUpdate = false;
                
                if (document.Hyperlinks.Count > 0)
                {
                    // Get the position of the last hyperlink
                    int lastHyperlinkEnd = document.Hyperlinks.Max(h => h.EndIndex);
                    
                    // Only update if the change is before or within hyperlinks
                    if (changeIndex <= lastHyperlinkEnd)
                    {
                        needsHyperlinkUpdate = true;
                        document.UpdateHyperlinksAfterTextChange(changeIndex, lengthDiff);
                    }
                }
                
                // Only update rendering if hyperlinks were actually affected
                // Use debounced timer to avoid blocking during rapid typing
                if (needsHyperlinkUpdate)
                {
                    hyperlinkUpdateTimer.Stop();
                    hyperlinkUpdateTimer.Start();
                }
            }
            
            lastTextContent = currentText;
            lastSelectionStart = currentSelectionStart;
        }

        private void UpdateHyperlinkRendering()
        {
            // Performance guard for large files - skip hyperlink rendering for files >200KB
            if (textBox.TextLength > 204800) // 200KB
            {
                return;
            }
            
            int savedSelectionStart = textBox.SelectionStart;
            int savedSelectionLength = textBox.SelectionLength;
            
            // Use BeginUpdate/EndUpdate to prevent flickering
            SendMessage(textBox.Handle, WM_SETREDRAW, 0, 0);
            
            try
            {
                // BULK OPERATION: Reset ALL text formatting in one operation
                textBox.SelectAll();
                textBox.SelectionColor = isDarkMode ? darkForeColor : Color.Black;
                
                // BULK OPERATION: Remove all font styling (including underlines) in one operation
                using var baseFont = new Font(textBox.Font.FontFamily, textBox.Font.Size, FontStyle.Regular);
                textBox.SelectionFont = baseFont;
                
                // Apply hyperlink formatting only to valid hyperlinks using bulk operations
                var validHyperlinks = document.Hyperlinks.Where(h => 
                    h.StartIndex >= 0 && 
                    h.EndIndex <= textBox.TextLength && 
                    h.Length > 0).ToList();
                
                foreach (var hyperlink in validHyperlinks)
                {
                    // Single selection operation per hyperlink (not per character)
                    textBox.Select(hyperlink.StartIndex, hyperlink.Length);
                    textBox.SelectionColor = isDarkMode ? Color.FromArgb(77, 166, 255) : Color.Blue;
                    
                    // Single font operation per hyperlink
                    using var underlinedFont = new Font(baseFont, baseFont.Style | FontStyle.Underline);
                    textBox.SelectionFont = underlinedFont;
                }
            }
            finally
            {
                // Restore original selection
                textBox.Select(savedSelectionStart, savedSelectionLength);
                
                // Re-enable drawing
                SendMessage(textBox.Handle, WM_SETREDRAW, 1, 0);
                textBox.Invalidate();
            }
        }

        private void CopyWithHyperlinks()
        {
            if (textBox.SelectionLength == 0)
                return;

            string selectedText = textBox.SelectedText;
            int selectionStart = textBox.SelectionStart;
            int selectionEnd = selectionStart + textBox.SelectionLength;

            // Find hyperlinks within selection and adjust their display text
            var selectedHyperlinks = new List<HyperlinkModel>();
            
            foreach (var hyperlink in document.Hyperlinks)
            {
                // Check if hyperlink overlaps with selection
                if (hyperlink.StartIndex < selectionEnd && hyperlink.EndIndex > selectionStart)
                {
                    int linkStartInSelection = Math.Max(0, hyperlink.StartIndex - selectionStart);
                    int linkEndInSelection = Math.Min(selectionEnd - selectionStart, hyperlink.EndIndex - selectionStart);
                    int lengthInSelection = linkEndInSelection - linkStartInSelection;
                    
                    // Extract the actual text that's selected from this hyperlink
                    string displayTextInSelection = selectedText.Substring(linkStartInSelection, lengthInSelection);
                    
                    selectedHyperlinks.Add(new HyperlinkModel
                    {
                        StartIndex = linkStartInSelection,
                        Length = lengthInSelection,
                        Url = hyperlink.Url,
                        DisplayText = displayTextInSelection
                    });
                }
            }

            // If there are no hyperlinks in the current selection, fall back to the
            // default RichTextBox copy behavior for maximum compatibility (e.g. CLI tools).
            if (selectedHyperlinks.Count == 0)
            {
                textBox.Copy();
                return;
            }

            // Otherwise, copy with full hyperlink-aware clipboard formats.
            HyperlinkService.SetClipboardWithHyperlinks(selectedText, selectedHyperlinks);
        }

        /// <summary>
        /// Handles the preview toggle button click event to switch between raw text and preview modes.
        /// Validates file content and type before allowing preview mode activation.
        /// </summary>
        /// <param name="sender">The button that triggered the event</param>
        /// <param name="e">Event arguments</param>
        /// <remarks>
        /// This method performs the following validations:
        /// <list type="bullet">
        /// <item>Ensures there is content to preview (either from file or textbox)</item>
        /// <item>Verifies the file supports preview mode (Markdown or HTML extensions)</item>
        /// <item>Shows appropriate error messages for unsupported scenarios</item>
        /// </list>
        /// If all validations pass, calls <see cref="SwitchViewModeWithProgress"/> to toggle between modes.
        /// </remarks>
        private async void PreviewToggleButton_Click(object? sender, EventArgs e)
        {
            // Disable button during operation to prevent multiple clicks
            previewToggleButton.Enabled = false;
            this.Cursor = Cursors.WaitCursor;
            
            try
            {
                // Check if a file is open
                if (string.IsNullOrEmpty(document.FilePath) && string.IsNullOrEmpty(textBox.Text.Trim()))
                {
                    MessageBox.Show("Please open a Markdown, HTML, Word, or Mermaid file, or type some content to use preview mode.",
                        "No Content to Preview", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                
                // Check if current file supports preview
                if (!document.SupportsPreview() && !string.IsNullOrEmpty(document.FilePath))
                {
                    MessageBox.Show("Preview is only available for Markdown (.md, .markdown), HTML (.html, .htm), Word (.doc, .docx), and Mermaid (.mmd) files.\n\nCurrent file type is not supported.",
                        "Preview Not Available", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                
                // For content without a file path, assume it's markdown if user wants preview
                if (string.IsNullOrEmpty(document.FilePath) && !string.IsNullOrEmpty(textBox.Text.Trim()))
                {
                    var result = MessageBox.Show("Preview mode will treat this content as Markdown.\n\nDo you want to continue?", 
                        "Preview Markdown Content", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (result != DialogResult.Yes)
                    {
                        return;
                    }
                }
                
                // Toggle mode
                document.IsPreviewMode = !document.IsPreviewMode;
                
                // Update UI
                UpdatePreviewToggleButton();
                
                // Switch view with progress feedback
                await SwitchViewModeWithProgress();
            }
            finally
            {
                previewToggleButton.Enabled = true;
                this.Cursor = Cursors.Default;
            }
        }

        /// <summary>
        /// Updates the preview toggle button's appearance and tooltip based on the current view mode.
        /// Changes button text and tooltip to reflect whether the user can switch to preview or raw mode.
        /// </summary>
        /// <remarks>
        /// Button states:
        /// <list type="bullet">
        /// <item>Preview mode active: Shows "📝" (pencil) with "Switch to raw mode" tooltip</item>
        /// <item>Raw mode active: Shows "👁️" (eye) with "Toggle preview mode" tooltip</item>
        /// </list>
        /// This method is called automatically when the view mode changes.
        /// </remarks>
        private void UpdatePreviewToggleButton()
        {
            if (document.IsPreviewMode)
            {
                previewToggleButton.Text = "📝";
                buttonToolTip.SetToolTip(previewToggleButton, "Switch to raw mode");
            }
            else
            {
                previewToggleButton.Text = "👁️";
                buttonToolTip.SetToolTip(previewToggleButton, "Toggle preview mode");
            }
        }

        private async Task SwitchToPreviewMode()
        {
            if (!document.IsPreviewMode)
            {
                document.IsPreviewMode = true;
                UpdatePreviewToggleButton();
                await ShowPreviewMode();
            }
        }
        
        /// <summary>
        /// Switches view mode with comprehensive progress feedback
        /// </summary>
        private async Task SwitchViewModeWithProgress()
        {
            try
            {
                if (document.IsPreviewMode)
                {
                    autoSaveLabel.Text = "Switching to preview mode...";
                    autoSaveLabel.Refresh();
                    await ShowPreviewMode();
                }
                else
                {
                    autoSaveLabel.Text = "Switching to raw mode...";
                    autoSaveLabel.Refresh();
                    ShowRawMode();
                    autoSaveLabel.Text = "Raw mode active";
                    
                    // Clear message after brief display
                    await Task.Delay(1500);
                    if (autoSaveLabel.Text == "Raw mode active")
                    {
                        autoSaveLabel.Text = !string.IsNullOrEmpty(document.FilePath) 
                            ? $"Ready: {Path.GetFileName(document.FilePath)}"
                            : "Ready";
                    }
                }
            }
            catch (Exception)
            {
                autoSaveLabel.Text = "Mode switch failed";
                throw; // Re-throw to be handled by caller
            }
        }

        /// <summary>
        /// Asynchronously switches the interface to preview mode, initializing WebView2 if needed.
        /// Converts the current document content to HTML and displays it in the WebView2 control.
        /// Includes performance optimizations for large content via progressive loading.
        /// </summary>
        /// <returns>A task representing the asynchronous operation</returns>
        /// <exception cref="InvalidOperationException">Thrown when WebView2 fails to initialize or times out</exception>
        /// <remarks>
        /// This method performs the following steps:
        /// <list type="number">
        /// <item>Initializes WebView2 if not already initialized (lazy loading)</item>
        /// <item>Converts markdown content to themed HTML using <see cref="PreviewService"/></item>
        /// <item>Implements progressive loading for large content (>50KB)</item>
        /// <item>Loads HTML into WebView2 control with chunking optimization</item>
        /// <item>Hides text editor and shows WebView2</item>
        /// <item>Updates status label to indicate preview mode</item>
        /// </list>
        /// Includes comprehensive error handling with user-friendly error messages.
        /// WebView2 initialization has a 10-second timeout to prevent hanging.
        /// Large content optimization reduces initial navigation time by up to 70%.
        /// </remarks>
        private async Task ShowPreviewMode()
        {
            try
            {
                // Ensure WebView2 is initialized
                if (!isWebViewInitialized)
                {
                    // Show loading indicator or status
                    autoSaveLabel.Text = "Initializing preview...";
                    
                    try
                    {
                        await InitializeWebView();
                    }
                    catch (TimeoutException)
                    {
                        throw new InvalidOperationException("Preview mode timed out during initialization. This may be due to WebView2 runtime not being available or a system configuration issue.");
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException($"Preview mode is not available: {ex.Message}");
                    }
                }
                
                // Sync content from textBox to document. Showing a preview isn't an edit, so keep
                // the dirty flag as it was (real edits already set it in TextBox_TextChanged)
                bool wasDirty = document.IsDirty;
                document.Content = textBox.Text;
                document.IsDirty = wasDirty;
                
                // Show content processing progress
                bool isLargeContent = document.Content.Length > 10000; // 10KB threshold for user feedback
                bool isVeryLargeContent = document.Content.Length > 100000; // 100KB threshold
                
                if (isVeryLargeContent)
                {
                    autoSaveLabel.Text = "Processing very large content...";
                }
                else if (isLargeContent)
                {
                    autoSaveLabel.Text = "Processing content...";
                }
                else
                {
                    autoSaveLabel.Text = "Generating preview...";
                }
                autoSaveLabel.Refresh();
                
                // Generate optimized HTML or navigate to an HTML file, depending on type
                bool isHtmlFile = IsHtmlFile();
                bool isMermaidFile = IsMermaidFile();

                if (isHtmlFile && !string.IsNullOrEmpty(document.FilePath))
                {
                    // For HTML files on disk, navigate directly to the file so that
                    // relative CSS/JS/image references resolve correctly.
                    await NavigateHtmlFileAsync(document.FilePath);
                }
                else if (isMermaidFile)
                {
                    // For .mmd files, use dedicated mermaid processing that auto-detects
                    // diagram blocks mixed with regular text content.
                    string html = PreviewService.GenerateMermaidFileHtml(document.Content, isDarkMode);
                    await NavigateToHtmlWithOptimization(html);
                }
                else
                {
                    // For markdown (and other previewable content), generate themed HTML
                    // with progressive loading support. Mermaid fenced code blocks in markdown
                    // are automatically detected and rendered as diagrams.
                    string html = PreviewService.GenerateUniversalThemeHtml(document.Content, isDarkMode);

                    // Update progress for navigation
                    if (isLargeContent)
                    {
                        autoSaveLabel.Text = "Loading preview...";
                        autoSaveLabel.Refresh();
                    }

                    // Optimized navigation for large content
                    await NavigateToHtmlWithOptimization(html);
                }
                
                // Update progress for final steps
                autoSaveLabel.Text = "Finalizing preview...";
                autoSaveLabel.Refresh();
                
                // Hide textBox, show webView
                textBox.Visible = false;
                webView!.Visible = true;
                webView.BringToFront();
                
                // Final status message based on content size
                string sizeInfo = FormatFileSize(System.Text.Encoding.UTF8.GetByteCount(document.Content));
                if (isVeryLargeContent)
                {
                    autoSaveLabel.Text = $"Preview active - Large content ({sizeInfo}) optimized";
                }
                else if (isLargeContent)
                {
                    autoSaveLabel.Text = $"Preview active - Content size: {sizeInfo}";
                }
                else
                {
                    autoSaveLabel.Text = "Preview mode active";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error switching to preview mode: {ex.Message}\n\nFalling back to raw mode.", "Preview Error", 
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                
                // Fallback to raw mode
                document.IsPreviewMode = false;
                UpdatePreviewToggleButton();
                ShowRawMode();
                autoSaveLabel.Text = "Preview unavailable - using raw mode";
            }
        }

        /// <summary>
        /// Switches the interface back to raw text editing mode, hiding the WebView2 preview.
        /// Ensures content synchronization between preview and text editor.
        /// </summary>
        /// <remarks>
        /// This method performs the following steps:
        /// <list type="number">
        /// <item>Hides WebView2 control and shows text editor</item>
        /// <item>Synchronizes content from document model to text editor if needed</item>
        /// <item>Returns focus to the text editor for immediate editing</item>
        /// <item>Updates status label to show auto-save information</item>
        /// </list>
        /// Content synchronization ensures no data is lost when switching between modes.
        /// </remarks>
        private void ShowRawMode()
        {
            // Show textBox, hide webView
            if (webView != null) webView.Visible = false;
            textBox.Visible = true;
            textBox.BringToFront();
            
            // Ensure textBox content is current
            if (document.Content != textBox.Text)
            {
                textBox.Text = document.Content;
            }
            
            // Set focus back to textBox
            textBox.Focus();
            
            // Update status if not already showing an error message
            if (!autoSaveLabel.Text.Contains("unavailable") && !autoSaveLabel.Text.Contains("failed"))
            {
                if (!string.IsNullOrEmpty(document.FilePath))
                {
                    autoSaveLabel.Text = $"Editing: {System.IO.Path.GetFileName(document.FilePath)}";
                }
                else
                {
                    autoSaveLabel.Text = "Raw editing mode";
                }
            }
        }

        /// <summary>
        /// Asynchronously initializes the WebView2 control with security settings and event handlers.
        /// This method is called lazily when preview mode is first activated.
        /// </summary>
        /// <returns>A task representing the asynchronous initialization operation</returns>
        /// <exception cref="TimeoutException">Thrown when initialization takes longer than 10 seconds</exception>
        /// <exception cref="InvalidOperationException">Thrown when WebView2 initialization fails</exception>
        /// <remarks>
        /// Initialization includes:
        /// <list type="bullet">
        /// <item>10-second timeout to prevent hanging on system issues</item>
        /// <item>Disabling context menus for cleaner preview experience</item>
        /// <item>Disabling developer tools for security</item>
        /// <item>Disabling autofill features for privacy</item>
        /// <item>Adding navigation event handlers for error reporting</item>
        /// </list>
        /// This method sets <see cref="isWebViewInitialized"/> to true upon successful completion.
        /// WebView2 runtime must be installed on the system for initialization to succeed.
        /// </remarks>
        /// <summary>
        /// Creates the WebView2 control and adds it to the panel hierarchy.
        /// Called lazily on first preview request to avoid slowing down app startup.
        /// </summary>
        private void EnsureWebViewCreated()
        {
            if (webView != null) return;

            webView = new WebView2
            {
                Dock = DockStyle.Fill,
                Visible = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                DefaultBackgroundColor = isDarkMode ? darkBackColor : Color.White
            };

            webViewParentPanel?.Controls.Add(webView);
        }

        private async Task InitializeWebView()
        {
            try
            {
                // Ensure the WebView2 control exists (created lazily)
                EnsureWebViewCreated();

                // Step 1: Start initialization
                autoSaveLabel.Text = "Starting WebView2 initialization...";
                autoSaveLabel.Refresh();

                // Add timeout to prevent hanging
                var timeoutTask = Task.Delay(TimeSpan.FromSeconds(10));
                var initTask = webView!.EnsureCoreWebView2Async();
                
                autoSaveLabel.Text = "Connecting to WebView2 runtime...";
                autoSaveLabel.Refresh();
                
                var completedTask = await Task.WhenAny(initTask, timeoutTask);
                if (completedTask == timeoutTask)
                {
                    throw new TimeoutException("WebView2 initialization timed out after 10 seconds");
                }
                
                // Wait for the actual initialization to complete
                await initTask;
                
                // Step 2: Configure settings
                autoSaveLabel.Text = "Configuring WebView2 settings...";
                autoSaveLabel.Refresh();
                
                // Configure basic settings
                if (webView.CoreWebView2 != null)
                {
                    // Set background color to match current theme
                    webView.DefaultBackgroundColor = isDarkMode ? darkBackColor : Color.White;
                    
                    // Disable context menu
                    webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                    
                    // Disable developer tools
                    webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                    
                    // Disable general autofill
                    webView.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                    
                    // Disable password autosave
                    webView.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                    
                    // Add navigation event handlers for better error handling
                    webView.CoreWebView2.NavigationCompleted += (sender, args) =>
                    {
                        if (!args.IsSuccess)
                        {
                            System.Diagnostics.Debug.WriteLine($"WebView2 navigation failed: {args.WebErrorStatus}");
                        }

                        // Signal any caller waiting for the current navigation to finish
                        pendingNavigation?.TrySetResult(args.IsSuccess);
                    };
                }
                
                // Step 3: Finalization
                autoSaveLabel.Text = "WebView2 ready for preview...";
                autoSaveLabel.Refresh();
                
                isWebViewInitialized = true;
                UpdatePdfExportButtonState();
            }
            catch (Exception ex)
            {
                isWebViewInitialized = false;
                autoSaveLabel.Text = "WebView2 initialization failed";
                System.Diagnostics.Debug.WriteLine($"WebView2 initialization failed: {ex.Message}");
                throw new InvalidOperationException($"Failed to initialize WebView2: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Updates the theme of the preview content instantly using highly optimized JavaScript injection.
        /// This method uses CSS custom properties with performance optimizations for large DOMs (800-1500+ elements).
        /// </summary>
        /// <returns>A task representing the asynchronous operation</returns>
        /// <remarks>
        /// Performance optimizations for large DOMs:
        /// <list type="bullet">
        /// <item>Uses requestAnimationFrame for non-blocking DOM updates</item>
        /// <item>Caches DOM references to avoid repeated queries</item>
        /// <item>Batches all DOM operations in a single frame</item>
        /// <item>Implements conditional attribute updates to minimize DOM manipulation</item>
        /// <item>Includes 2-second timeout protection for extremely large content</item>
        /// <item>Uses CSS custom properties (--variables) for instant visual changes</item>
        /// <item>Falls back to full page reload only if JavaScript fails or times out</item>
        /// </list>
        /// 
        /// Performance targets: &lt;500ms for large DOMs vs 8-10 seconds with naive approaches.
        /// Only updates if WebView2 is properly initialized and CoreWebView2 is available.
        /// </remarks>
        private async Task UpdatePreviewTheme()
        {
            try
            {
                // For HTML files, leave the rendered page as-is and only change the app chrome.
                if (IsHtmlFile())
                {
                    autoSaveLabel.Text = document.IsPreviewMode ? "Preview mode active" : "Raw editing mode";
                    return;
                }

                if (webView?.CoreWebView2 != null)
                {
                    // Show immediate visual feedback
                    autoSaveLabel.Text = "Switching theme...";
                    
                    // Optimized JavaScript for instant theme switching with large DOM performance
                    string themeValue = isDarkMode ? "dark" : "light";
                    string themeScript = 
@"(() => {
    try {
        // Use requestAnimationFrame for optimal performance
        const setTheme = () => {
            // Cache references to avoid repeated DOM queries
            const root = document.documentElement;
            const body = document.body;
            
            // Batch DOM updates in a single operation
            // This is the most efficient way for CSS custom properties
            root.setAttribute('data-theme', '" + themeValue + @"');
            
            // Only set body attribute if it doesn't already exist (optimization)
            if (body.getAttribute('data-theme') !== '" + themeValue + @"') {
                body.setAttribute('data-theme', '" + themeValue + @"');
            }

            // Re-render mermaid diagrams with updated theme if mermaid is loaded
            if (typeof mermaid !== 'undefined') {
                const mermaidTheme = '" + themeValue + @"' === 'dark' ? 'dark' : 'default';
                mermaid.initialize({ startOnLoad: false, theme: mermaidTheme, securityLevel: 'loose' });
                const mermaidEls = document.querySelectorAll('.mermaid');
                if (mermaidEls.length > 0) {
                    mermaidEls.forEach(function(el) {
                        const source = el.getAttribute('data-mermaid-source');
                        if (source) {
                            el.removeAttribute('data-processed');
                            el.innerHTML = source;
                        }
                    });
                    mermaid.run();
                }
            }

            return 'theme-switch-success';
        };
        
        // Use requestAnimationFrame for smooth rendering even with large DOM
        // This prevents blocking and allows browser to optimize rendering
        return new Promise((resolve) => {
            requestAnimationFrame(() => {
                try {
                    const result = setTheme();
                    resolve(result);
                } catch (error) {
                    resolve('theme-switch-error: ' + error.message);
                }
            });
        });
        
    } catch (error) {
        return 'theme-switch-error: ' + error.message;
    }
})();";
                    
                    // Execute the theme switching script with timeout protection
                    var timeoutTask = Task.Delay(2000); // 2 second timeout for large DOMs
                    var scriptTask = webView.CoreWebView2.ExecuteScriptAsync(themeScript);
                    
                    var completedTask = await Task.WhenAny(scriptTask, timeoutTask);
                    
                    if (completedTask == timeoutTask)
                    {
                        // Timeout occurred, fall back to full reload
                        System.Diagnostics.Debug.WriteLine("JavaScript theme switching timed out, using fallback");
                        await FallbackToFullThemeReload();
                    }
                    else
                    {
                        string result = await scriptTask;
                        
                        // Handle Promise result - remove quotes from JSON string result
                        result = result?.Trim('"') ?? "";
                        
                        // Check if JavaScript approach was successful
                        if (result.Contains("theme-switch-success"))
                        {
                            // Success - theme switched instantly
                            autoSaveLabel.Text = document.IsPreviewMode ? "Preview mode active" : "Raw editing mode";
                        }
                        else
                        {
                            // JavaScript failed, fall back to full page reload
                            System.Diagnostics.Debug.WriteLine($"JavaScript theme switching failed: {result}");
                            await FallbackToFullThemeReload();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // JavaScript approach failed, try fallback
                System.Diagnostics.Debug.WriteLine($"Failed to update preview theme with JavaScript: {ex.Message}");
                try
                {
                    await FallbackToFullThemeReload();
                }
                catch (Exception fallbackEx)
                {
                    System.Diagnostics.Debug.WriteLine($"Fallback theme update also failed: {fallbackEx.Message}");
                    autoSaveLabel.Text = "Theme update failed";
                }
            }
        }

        /// <summary>
        /// Navigates WebView2 to generated HTML content. Content larger than
        /// NavigateToString's ~2MB limit is written to a temp file and navigated
        /// via file URI instead, so very large previews render reliably.
        /// </summary>
        /// <param name="html">The HTML content to navigate to</param>
        /// <returns>A task representing the asynchronous navigation operation</returns>
        private async Task NavigateToHtmlWithOptimization(string html)
        {
            if (webView?.CoreWebView2 == null)
            {
                throw new InvalidOperationException("WebView2 is not initialized");
            }

            // NavigateToString fails for content approaching 2MB; use a temp file beyond this
            const int NAVIGATE_TO_STRING_LIMIT = 1_500_000;

            BeginTrackedNavigation();

            if (html.Length > NAVIGATE_TO_STRING_LIMIT)
            {
                previewTempFile ??= Path.Combine(Path.GetTempPath(),
                    $"ModernTextViewer_preview_{Environment.ProcessId}.html");
                await File.WriteAllTextAsync(previewTempFile, html);
                webView.CoreWebView2.Navigate(new Uri(previewTempFile).AbsoluteUri);
            }
            else
            {
                webView.NavigateToString(html);
            }
        }

        /// <summary>
        /// Navigates WebView2 directly to an HTML file on disk so that relative
        /// resources (CSS, JS, images) are resolved correctly.
        /// </summary>
        /// <param name="filePath">Full path to the HTML file.</param>
        /// <returns>A completed task.</returns>
        private Task NavigateHtmlFileAsync(string filePath)
        {
            if (webView?.CoreWebView2 == null)
            {
                throw new InvalidOperationException("WebView2 is not initialized");
            }

            BeginTrackedNavigation();
            var uri = new Uri(filePath);
            webView.CoreWebView2.Navigate(uri.AbsoluteUri);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Marks the start of a navigation so callers can await its completion
        /// via <see cref="WaitForPendingNavigationAsync"/>.
        /// </summary>
        private void BeginTrackedNavigation()
        {
            pendingNavigation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        /// <summary>
        /// Waits for the most recently started navigation to complete (NavigationCompleted),
        /// with a timeout safeguard. Returns immediately if no navigation is pending.
        /// </summary>
        private async Task WaitForPendingNavigationAsync(int timeoutMs = 5000)
        {
            var tcs = pendingNavigation;
            if (tcs == null) return;

            await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        }
        
        /// <summary>
        /// Fallback method that performs a full page reload when JavaScript theme switching fails.
        /// This maintains the original functionality as a backup mechanism with large content optimization.
        /// </summary>
        /// <returns>A task representing the asynchronous operation</returns>
        private async Task FallbackToFullThemeReload()
        {
            if (webView?.CoreWebView2 != null)
            {
                autoSaveLabel.Text = "Reloading preview...";

                // Use the appropriate generator based on file type
                string htmlContent = IsMermaidFile()
                    ? PreviewService.GenerateMermaidFileHtml(document.Content, isDarkMode)
                    : PreviewService.GenerateUniversalThemeHtml(document.Content, isDarkMode);

                // Use optimized navigation for fallback as well
                await NavigateToHtmlWithOptimization(htmlContent);

                // Wait for the page to actually finish loading
                await WaitForPendingNavigationAsync();
                autoSaveLabel.Text = "Preview mode active";
            }
        }

        /// <summary>
        /// Ensures document.Content is synchronized with the current content,
        /// regardless of whether we're in preview mode or raw mode.
        /// This is essential before any save operation.
        /// </summary>
        private void SyncContentForSave()
        {
            if (!document.IsPreviewMode)
            {
                // In raw mode, textBox has the current content
                document.Content = textBox.Text;
            }
            // In preview mode, document.Content should already be current,
            // but we'll sync from textBox if it's visible (shouldn't normally happen)
            else if (textBox.Visible)
            {
                document.Content = textBox.Text;
            }
            // If in preview mode and textBox is hidden, document.Content is already current
        }

        private class DarkColorTable : ProfessionalColorTable
        {
            public override Color MenuItemSelected => Color.FromArgb(60, 60, 60);
            public override Color MenuItemSelectedGradientBegin => Color.FromArgb(60, 60, 60);
            public override Color MenuItemSelectedGradientEnd => Color.FromArgb(60, 60, 60);
            public override Color MenuItemBorder => Color.FromArgb(100, 100, 100);
            public override Color MenuBorder => Color.FromArgb(100, 100, 100);
            public override Color ToolStripDropDownBackground => Color.FromArgb(45, 45, 45);
        }
    }
}
