using System.Collections;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace NfsMwBndlUnpacker;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        }
        catch
        {
        }

        try
        {
            string[] initialFiles = args.Where(File.Exists).Select(Path.GetFullPath).ToArray();
            Application.Run(new MainForm(initialFiles));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.ToString(), "Startup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

public sealed class MainForm : Form
{
    private readonly Button _btnAddBndl = new();
    private readonly Button _btnRemoveBndl = new();
    private readonly Button _btnClearBndls = new();
    private readonly ListBox _listBundles = new();

    private readonly Label _lblActiveBundle = new();
    private readonly TextBox _txtSearch = new();
    private readonly ComboBox _cmbTypeFilter = new();
    private readonly Button _btnClearSearch = new();
    private readonly Button _btnOpenFolder = new();
    private readonly ListView _listFiles = new();
    private readonly FileListSorter _fileSorter = new();

    private readonly ComboBox _cmbSlot1Base = new();
    private readonly ComboBox _cmbSlot2Target = new();
    private readonly ComboBox _cmbSlot3Donor = new();
    private readonly Button _btnBrowseSlot1 = new();
    private readonly Button _btnBrowseSlot2 = new();
    private readonly Button _btnBrowseSlot3 = new();
    private readonly Button _btnSwapModSlots = new();

    private readonly TextBox _txtCompareSearch = new();
    private readonly CheckBox _chkOnlyDonorChanges = new();
    private readonly Button _btnCheckClean = new();
    private readonly Button _btnCheckAllInclConflicts = new();
    private readonly Button _btnUncheckAll = new();
    private readonly Button _btnMergeSave = new();
    private readonly Label _lblCompareSummary = new();
    private readonly ListView _listCompare = new();

    private readonly Label _lblStatus = new();

    private readonly List<LoadedBundleSession> _sessions = new();
    private readonly List<ThreeWayCompareEntry> _compareEntries = new();
    private bool _suppressCompareEvents;

    public MainForm(string[] initialFilePaths)
    {
        Text = "MOST WANTED // BNDL WORKSHOP";
        Width = 1440;
        Height = 860;
        MinimumSize = new Size(1080, 640);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = NfsColors.Background;
        ForeColor = NfsColors.Text;
        AllowDrop = true;

        DragEnter += MainForm_DragEnter;
        DragDrop += MainForm_DragDrop;

        var splitContainer = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6
        };

        var leftPanel = splitContainer.Panel1;
        leftPanel.BackColor = NfsColors.Sidebar;
        leftPanel.Padding = new Padding(10);

        var leftHeader = new Label
        {
            Text = "Loaded .BNDL Files",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = NfsColors.Text
        };

        var leftHint = new Label
        {
            Text = "Load Base Game, Target Mod, and Donor Mod. Assign them in 3-Way Merge:",
            Dock = DockStyle.Top,
            Height = 36,
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = NfsColors.Muted
        };

        _btnAddBndl.Text = "+ Add .BNDL File(s)...";
        _btnAddBndl.Dock = DockStyle.Top;
        _btnAddBndl.Height = 34;
        _btnAddBndl.BackColor = NfsColors.Accent;
        _btnAddBndl.ForeColor = Color.White;
        _btnAddBndl.FlatStyle = FlatStyle.Flat;
        _btnAddBndl.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _btnAddBndl.Cursor = Cursors.Hand;
        _btnAddBndl.FlatAppearance.BorderSize = 0;
        _btnAddBndl.Click += async (_, _) => await BrowseAndLoadBundlesAsync();

        var topSpacer = new Panel { Dock = DockStyle.Top, Height = 8 };

        var leftBottomBar = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        leftBottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        leftBottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

        _btnRemoveBndl.Text = "Remove";
        _btnRemoveBndl.Dock = DockStyle.Fill;
        _btnRemoveBndl.Margin = new Padding(0, 2, 4, 0);
        _btnRemoveBndl.Enabled = false;
        _btnRemoveBndl.Cursor = Cursors.Hand;
        _btnRemoveBndl.Click += (_, _) => RemoveSelectedBundle();

        _btnClearBndls.Text = "Clear All";
        _btnClearBndls.Dock = DockStyle.Fill;
        _btnClearBndls.Margin = new Padding(4, 2, 0, 0);
        _btnClearBndls.Enabled = false;
        _btnClearBndls.Cursor = Cursors.Hand;
        _btnClearBndls.Click += (_, _) => ClearAllBundles();

        leftBottomBar.Controls.Add(_btnRemoveBndl, 0, 0);
        leftBottomBar.Controls.Add(_btnClearBndls, 1, 0);

        _listBundles.Dock = DockStyle.Fill;
        _listBundles.DrawMode = DrawMode.OwnerDrawFixed;
        _listBundles.ItemHeight = 52;
        _listBundles.BorderStyle = BorderStyle.None;
        _listBundles.BackColor = NfsColors.Surface;
        _listBundles.IntegralHeight = false;
        _listBundles.DrawItem += ListBundles_DrawItem;
        _listBundles.SelectedIndexChanged += (_, _) => OnSelectedBundleChanged();

        leftPanel.Controls.Add(_listBundles);
        leftPanel.Controls.Add(topSpacer);
        leftPanel.Controls.Add(_btnAddBndl);
        leftPanel.Controls.Add(leftHint);
        leftPanel.Controls.Add(leftHeader);
        leftPanel.Controls.Add(leftBottomBar);

        var rightTabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(18, 7),
            DrawMode = TabDrawMode.OwnerDrawFixed,
            ItemSize = new Size(156, 34),
            SizeMode = TabSizeMode.Fixed
        };
        rightTabs.DrawItem += DrawNfsTab;

        var tabCompare = new TabPage("  3-Way Compare && Merge  ") { BackColor = NfsColors.Surface };
        var tabFiles = new TabPage("  Unpacked Files  ") { BackColor = NfsColors.Surface };

        BuildThreeWayCompareTab(tabCompare);
        BuildUnpackedFilesTab(tabFiles);

        rightTabs.TabPages.Add(tabCompare);
        rightTabs.TabPages.Add(tabFiles);
        splitContainer.Panel2.Controls.Add(rightTabs);

        var bottomPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            Padding = new Padding(12, 6, 12, 6),
            BackColor = NfsColors.StatusBar
        };

        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.Text = $"Ready — {BndlNameDictionary.TotalKnownEntries} hardcoded IDs loaded. Load Base Game, Target Mod, and Donor Mod .BNDL files.";
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.ForeColor = NfsColors.Muted;
        _lblStatus.Font = new Font("Segoe UI", 8.5f);
        bottomPanel.Controls.Add(_lblStatus);

        Controls.Add(splitContainer);
        Controls.Add(bottomPanel);
        ApplyNfsTheme(splitContainer, rightTabs, bottomPanel);

        Shown += async (_, _) =>
        {
            try
            {
                if (splitContainer.Width > 700)
                {
                    splitContainer.Panel1MinSize = 220;
                    splitContainer.Panel2MinSize = 420;
                    splitContainer.SplitterDistance = Math.Min(285, splitContainer.Width - 450);
                }
            }
            catch
            {
            }

            if (initialFilePaths.Length > 0)
            {
                await LoadBundlesAsync(initialFilePaths);
            }
        };
    }

    private void BuildUnpackedFilesTab(TabPage tabFiles)
    {
        var activeHeaderPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 42,
            Padding = new Padding(12, 8, 12, 6),
            BackColor = NfsColors.Surface
        };

        _lblActiveBundle.Dock = DockStyle.Fill;
        _lblActiveBundle.Text = "No .BNDL selected — Click '+ Add .BNDL File(s)...' on the left or drag & drop files here.";
        _lblActiveBundle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _lblActiveBundle.ForeColor = Color.FromArgb(40, 45, 55);
        _lblActiveBundle.AutoEllipsis = true;
        _lblActiveBundle.TextAlign = ContentAlignment.MiddleLeft;
        activeHeaderPanel.Controls.Add(_lblActiveBundle);

        var filterContainer = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 8),
            BackColor = NfsColors.Surface
        };

        var filterLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 5,
            RowCount = 1
        };
        filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblFilter = new Label
        {
            Text = "Search files:",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 8, 0)
        };

        _txtSearch.Dock = DockStyle.Fill;
        _txtSearch.Margin = new Padding(0, 2, 8, 0);
        _txtSearch.TextChanged += (_, _) => RefreshFileList();

        _cmbTypeFilter.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbTypeFilter.Width = 185;
        _cmbTypeFilter.Margin = new Padding(0, 2, 8, 0);
        _cmbTypeFilter.Items.Add("All Asset Types");
        _cmbTypeFilter.SelectedIndex = 0;
        _cmbTypeFilter.SelectedIndexChanged += (_, _) => RefreshFileList();

        _btnClearSearch.Text = "Clear";
        _btnClearSearch.AutoSize = true;
        _btnClearSearch.MinimumSize = new Size(65, 28);
        _btnClearSearch.Margin = new Padding(0, 0, 8, 0);
        _btnClearSearch.Cursor = Cursors.Hand;
        _btnClearSearch.Click += (_, _) =>
        {
            _txtSearch.Clear();
            if (_cmbTypeFilter.Items.Count > 0)
                _cmbTypeFilter.SelectedIndex = 0;
            _txtSearch.Focus();
        };

        _btnOpenFolder.Text = "Open Output Folder";
        _btnOpenFolder.AutoSize = true;
        _btnOpenFolder.MinimumSize = new Size(145, 28);
        _btnOpenFolder.Padding = new Padding(8, 2, 8, 2);
        _btnOpenFolder.Margin = new Padding(0);
        _btnOpenFolder.Enabled = false;
        _btnOpenFolder.Cursor = Cursors.Hand;
        _btnOpenFolder.Click += (_, _) =>
        {
            var session = GetActiveSession();
            if (session != null && Directory.Exists(session.OutputDir))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{session.OutputDir}\"") { UseShellExecute = true });
        };

        filterLayout.Controls.Add(lblFilter, 0, 0);
        filterLayout.Controls.Add(_txtSearch, 1, 0);
        filterLayout.Controls.Add(_cmbTypeFilter, 2, 0);
        filterLayout.Controls.Add(_btnClearSearch, 3, 0);
        filterLayout.Controls.Add(_btnOpenFolder, 4, 0);
        filterContainer.Controls.Add(filterLayout);

        _listFiles.Dock = DockStyle.Fill;
        _listFiles.View = View.Details;
        _listFiles.FullRowSelect = true;
        _listFiles.GridLines = false;
        _listFiles.MultiSelect = false;
        _listFiles.ListViewItemSorter = _fileSorter;

        _listFiles.Columns.Add("File Name", 270);
        _listFiles.Columns.Add("Resolved Name / Schema", 220);
        _listFiles.Columns.Add("Decoded Values / Imports", 300);
        _listFiles.Columns.Add("Asset Type", 120);
        _listFiles.Columns.Add("Resource ID", 145);
        _listFiles.Columns.Add("Pool / Chunk", 85);
        _listFiles.Columns.Add("Size", 80);
        _listFiles.Columns.Add("Location", 160);

        _listFiles.ColumnClick += (_, e) =>
        {
            _fileSorter.SortByColumn(e.Column);
            _listFiles.Sort();
        };
        _listFiles.DoubleClick += (_, _) => OpenSelectedFile();

        var contextMenu = new ContextMenuStrip();
        contextMenu.Items.Add("Open File", null, (_, _) => OpenSelectedFile());
        contextMenu.Items.Add("Save Copy As...", null, (_, _) => SaveCopyOfSelectedFile());
        contextMenu.Items.Add("Copy Decoded Summary", null, (_, _) =>
        {
            if (_listFiles.SelectedItems.Count > 0 && _listFiles.SelectedItems[0].Tag is UnpackedFileEntry entry &&
                !string.IsNullOrEmpty(entry.DecodedSummary))
            {
                Clipboard.SetText(entry.DecodedSummary);
            }
        });
        contextMenu.Items.Add("Copy File Name", null, (_, _) =>
        {
            if (_listFiles.SelectedItems.Count > 0 && _listFiles.SelectedItems[0].Tag is UnpackedFileEntry entry)
                Clipboard.SetText(entry.FileName);
        });
        contextMenu.Items.Add("Copy Full File Path", null, (_, _) =>
        {
            if (_listFiles.SelectedItems.Count > 0 && _listFiles.SelectedItems[0].Tag is UnpackedFileEntry entry)
                Clipboard.SetText(entry.FullPath);
        });
        _listFiles.ContextMenuStrip = contextMenu;

        tabFiles.Controls.Add(_listFiles);
        tabFiles.Controls.Add(filterContainer);
        tabFiles.Controls.Add(activeHeaderPanel);
    }

    private void BuildThreeWayCompareTab(TabPage tabCompare)
    {
        var slotsPanel = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(12, 10, 12, 10),
            BackColor = NfsColors.SurfaceRaised
        };

        var slotsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 3
        };
        slotsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        slotsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        slotsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        slotsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        slotsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        slotsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        slotsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblSlot1 = new Label
        {
            Text = "Slot 1 — Base Game (Reference):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(70, 80, 95),
            Margin = new Padding(0, 6, 10, 6)
        };

        _cmbSlot1Base.Dock = DockStyle.Fill;
        _cmbSlot1Base.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbSlot1Base.Margin = new Padding(0, 3, 8, 6);
        _cmbSlot1Base.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressCompareEvents) RunThreeWayComparison();
        };

        _btnBrowseSlot1.Text = "Browse...";
        _btnBrowseSlot1.AutoSize = true;
        _btnBrowseSlot1.MinimumSize = new Size(92, 28);
        _btnBrowseSlot1.Margin = new Padding(0, 1, 8, 6);
        _btnBrowseSlot1.Cursor = Cursors.Hand;
        _btnBrowseSlot1.Click += async (_, _) => await BrowseIntoSlotAsync(slotNumber: 1);

        var lblSlot1Role = new Label
        {
            Text = "Vanilla baseline",
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            ForeColor = Color.FromArgb(100, 110, 120),
            Margin = new Padding(2, 7, 0, 6)
        };

        var lblSlot2 = new Label
        {
            Text = "Slot 2 — Target Mod (Write Onto):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(16, 115, 60),
            Margin = new Padding(0, 6, 10, 6)
        };

        _cmbSlot2Target.Dock = DockStyle.Fill;
        _cmbSlot2Target.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbSlot2Target.Margin = new Padding(0, 3, 8, 6);
        _cmbSlot2Target.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressCompareEvents) RunThreeWayComparison();
        };

        _btnBrowseSlot2.Text = "Browse...";
        _btnBrowseSlot2.AutoSize = true;
        _btnBrowseSlot2.MinimumSize = new Size(92, 28);
        _btnBrowseSlot2.Margin = new Padding(0, 1, 8, 6);
        _btnBrowseSlot2.Cursor = Cursors.Hand;
        _btnBrowseSlot2.Click += async (_, _) => await BrowseIntoSlotAsync(slotNumber: 2);

        _btnSwapModSlots.Text = "Swap Mod Slots (2 ↔ 3)";
        _btnSwapModSlots.AutoSize = true;
        _btnSwapModSlots.MinimumSize = new Size(155, 28);
        _btnSwapModSlots.Margin = new Padding(0, 1, 0, 6);
        _btnSwapModSlots.Cursor = Cursors.Hand;
        _btnSwapModSlots.Click += (_, _) => SwapModSlots();

        var lblSlot3 = new Label
        {
            Text = "Slot 3 — Donor Mod (Import From):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0, 95, 175),
            Margin = new Padding(0, 6, 10, 2)
        };

        _cmbSlot3Donor.Dock = DockStyle.Fill;
        _cmbSlot3Donor.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbSlot3Donor.Margin = new Padding(0, 3, 8, 2);
        _cmbSlot3Donor.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressCompareEvents) RunThreeWayComparison();
        };

        _btnBrowseSlot3.Text = "Browse...";
        _btnBrowseSlot3.AutoSize = true;
        _btnBrowseSlot3.MinimumSize = new Size(92, 28);
        _btnBrowseSlot3.Margin = new Padding(0, 1, 8, 2);
        _btnBrowseSlot3.Cursor = Cursors.Hand;
        _btnBrowseSlot3.Click += async (_, _) => await BrowseIntoSlotAsync(slotNumber: 3);

        var lblSlot3Role = new Label
        {
            Text = "Diffed vs Slot 1 → written to Slot 2",
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            ForeColor = Color.FromArgb(90, 100, 110),
            Margin = new Padding(2, 7, 0, 2)
        };

        slotsLayout.Controls.Add(lblSlot1, 0, 0);
        slotsLayout.Controls.Add(_cmbSlot1Base, 1, 0);
        slotsLayout.Controls.Add(_btnBrowseSlot1, 2, 0);
        slotsLayout.Controls.Add(lblSlot1Role, 3, 0);

        slotsLayout.Controls.Add(lblSlot2, 0, 1);
        slotsLayout.Controls.Add(_cmbSlot2Target, 1, 1);
        slotsLayout.Controls.Add(_btnBrowseSlot2, 2, 1);
        slotsLayout.Controls.Add(_btnSwapModSlots, 3, 1);

        slotsLayout.Controls.Add(lblSlot3, 0, 2);
        slotsLayout.Controls.Add(_cmbSlot3Donor, 1, 2);
        slotsLayout.Controls.Add(_btnBrowseSlot3, 2, 2);
        slotsLayout.Controls.Add(lblSlot3Role, 3, 2);

        slotsPanel.Controls.Add(slotsLayout);

        var actionPanel = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 6),
            BackColor = NfsColors.Surface
        };

        var actionLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 7,
            RowCount = 1
        };
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblCompareSearch = new Label
        {
            Text = "Filter:",
            AutoSize = true,
            Margin = new Padding(0, 6, 6, 0)
        };

        _txtCompareSearch.Dock = DockStyle.Fill;
        _txtCompareSearch.Margin = new Padding(0, 2, 10, 0);
        _txtCompareSearch.TextChanged += (_, _) => RefreshCompareList();

        _chkOnlyDonorChanges.Text = "Only Donor changes";
        _chkOnlyDonorChanges.AutoSize = true;
        _chkOnlyDonorChanges.Checked = true;
        _chkOnlyDonorChanges.Margin = new Padding(0, 5, 10, 0);
        _chkOnlyDonorChanges.Cursor = Cursors.Hand;
        _chkOnlyDonorChanges.CheckedChanged += (_, _) => RefreshCompareList();

        _btnCheckClean.Text = "Check Clean Changes";
        _btnCheckClean.AutoSize = true;
        _btnCheckClean.MinimumSize = new Size(135, 30);
        _btnCheckClean.Margin = new Padding(0, 0, 6, 0);
        _btnCheckClean.Cursor = Cursors.Hand;
        _btnCheckClean.Click += (_, _) =>
        {
            foreach (var entry in _compareEntries)
            {
                entry.SelectedForMerge = entry.Status is ThreeWayStatus.DonorCleanChange
                                                       or ThreeWayStatus.DonorNewResource;
            }
            RefreshCompareList();
        };

        _btnCheckAllInclConflicts.Text = "Check + Conflicts";
        _btnCheckAllInclConflicts.AutoSize = true;
        _btnCheckAllInclConflicts.MinimumSize = new Size(115, 30);
        _btnCheckAllInclConflicts.Margin = new Padding(0, 0, 6, 0);
        _btnCheckAllInclConflicts.Cursor = Cursors.Hand;
        _btnCheckAllInclConflicts.Click += (_, _) =>
        {
            foreach (var entry in _compareEntries)
            {
                entry.SelectedForMerge = entry.IsDonorChange;
            }
            RefreshCompareList();
        };

        _btnUncheckAll.Text = "Uncheck All";
        _btnUncheckAll.AutoSize = true;
        _btnUncheckAll.MinimumSize = new Size(88, 30);
        _btnUncheckAll.Margin = new Padding(0, 0, 10, 0);
        _btnUncheckAll.Cursor = Cursors.Hand;
        _btnUncheckAll.Click += (_, _) =>
        {
            foreach (var entry in _compareEntries)
                entry.SelectedForMerge = false;
            RefreshCompareList();
        };

        _btnMergeSave.Text = "Merge into Target && Save .BNDL...";
        _btnMergeSave.AutoSize = true;
        _btnMergeSave.MinimumSize = new Size(230, 32);
        _btnMergeSave.Padding = new Padding(12, 3, 12, 3);
        _btnMergeSave.BackColor = NfsColors.Accent;
        _btnMergeSave.ForeColor = Color.White;
        _btnMergeSave.FlatStyle = FlatStyle.Flat;
        _btnMergeSave.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _btnMergeSave.Enabled = false;
        _btnMergeSave.Cursor = Cursors.Hand;
        _btnMergeSave.FlatAppearance.BorderSize = 0;
        _btnMergeSave.Click += async (_, _) => await MergeAndSaveBundleAsync();

        actionLayout.Controls.Add(lblCompareSearch, 0, 0);
        actionLayout.Controls.Add(_txtCompareSearch, 1, 0);
        actionLayout.Controls.Add(_chkOnlyDonorChanges, 2, 0);
        actionLayout.Controls.Add(_btnCheckClean, 3, 0);
        actionLayout.Controls.Add(_btnCheckAllInclConflicts, 4, 0);
        actionLayout.Controls.Add(_btnUncheckAll, 5, 0);
        actionLayout.Controls.Add(_btnMergeSave, 6, 0);

        _lblCompareSummary.Dock = DockStyle.Bottom;
        _lblCompareSummary.Height = 24;
        _lblCompareSummary.Text = "Assign Slot 1 (Base Game), Slot 2 (Target Mod), and Slot 3 (Donor Mod) to run 3-way isolation.";
        _lblCompareSummary.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        _lblCompareSummary.ForeColor = NfsColors.Text;
        _lblCompareSummary.Padding = new Padding(0, 4, 0, 0);

        actionPanel.Controls.Add(actionLayout);
        actionPanel.Controls.Add(_lblCompareSummary);

        _listCompare.Dock = DockStyle.Fill;
        _listCompare.View = View.Details;
        _listCompare.CheckBoxes = true;
        _listCompare.FullRowSelect = true;
        _listCompare.GridLines = false;
        _listCompare.MultiSelect = false;

        _listCompare.Columns.Add("Import?", 64);
        _listCompare.Columns.Add("Resolved Name / Schema", 215);
        _listCompare.Columns.Add("Changed Values (Base → Donor)", 285);
        _listCompare.Columns.Add("Asset Type", 115);
        _listCompare.Columns.Add("Resource ID", 145);
        _listCompare.Columns.Add("3-Way Analysis Status", 185);
        _listCompare.Columns.Add("Base (S1)", 75);
        _listCompare.Columns.Add("Target (S2)", 80);
        _listCompare.Columns.Add("Donor (S3)", 80);
        _listCompare.Columns.Add("Result in Target", 170);

        _listCompare.ItemChecked += (_, e) =>
        {
            if (_suppressCompareEvents) return;
            if (e.Item.Tag is ThreeWayCompareEntry entry)
            {
                if (entry.DonorResource == null)
                {
                    _suppressCompareEvents = true;
                    e.Item.Checked = false;
                    _suppressCompareEvents = false;
                    return;
                }

                entry.SelectedForMerge = e.Item.Checked;
                e.Item.SubItems[9].Text = FormatMergeActionText(entry);
                UpdateCompareSummary();
            }
        };

        _listCompare.DoubleClick += (_, _) => InspectSelectedComparisonEntry();

        var compareMenu = new ContextMenuStrip();
        compareMenu.Items.Add("Inspect 3-Way Imports & Word Decoder (Base vs Target vs Donor)...", null, (_, _) => InspectSelectedComparisonEntry());
        compareMenu.Items.Add("Copy Changed Values Summary", null, (_, _) =>
        {
            if (_listCompare.SelectedItems.Count > 0 && _listCompare.SelectedItems[0].Tag is ThreeWayCompareEntry entry &&
                !string.IsNullOrEmpty(entry.DecodedDiffSummary))
            {
                Clipboard.SetText(entry.DecodedDiffSummary);
            }
        });
        compareMenu.Items.Add("Copy Resource ID", null, (_, _) =>
        {
            if (_listCompare.SelectedItems.Count > 0 && _listCompare.SelectedItems[0].Tag is ThreeWayCompareEntry entry)
                Clipboard.SetText(entry.ResourceIdHex);
        });
        compareMenu.Items.Add("Copy Resolved Name", null, (_, _) =>
        {
            if (_listCompare.SelectedItems.Count > 0 && _listCompare.SelectedItems[0].Tag is ThreeWayCompareEntry entry &&
                !string.IsNullOrEmpty(entry.ResolvedName))
            {
                Clipboard.SetText(entry.ResolvedName);
            }
        });
        _listCompare.ContextMenuStrip = compareMenu;

        tabCompare.Controls.Add(_listCompare);
        tabCompare.Controls.Add(actionPanel);
        tabCompare.Controls.Add(slotsPanel);
    }

    private static void ApplyNfsTheme(Control root, TabControl tabs, Panel statusPanel)
    {
        root.BackColor = NfsColors.Background;
        root.ForeColor = NfsColors.Text;
        statusPanel.BackColor = NfsColors.StatusBar;

        foreach (Control control in GetControlsRecursive(root))
        {
            switch (control)
            {
                case TabPage page:
                    page.BackColor = NfsColors.Background;
                    page.ForeColor = NfsColors.Text;
                    break;
                case ListView list:
                    list.BackColor = NfsColors.Surface;
                    list.ForeColor = NfsColors.Text;
                    list.BorderStyle = BorderStyle.None;
                    list.GridLines = false;
                    list.HideSelection = false;
                    break;
                case ListBox listBox:
                    listBox.BackColor = NfsColors.Sidebar;
                    listBox.ForeColor = NfsColors.Text;
                    listBox.BorderStyle = BorderStyle.None;
                    break;
                case TextBox textBox:
                    textBox.BackColor = NfsColors.SurfaceAlt;
                    textBox.ForeColor = NfsColors.Text;
                    textBox.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case ComboBox combo:
                    combo.BackColor = NfsColors.SurfaceAlt;
                    combo.ForeColor = NfsColors.Text;
                    combo.FlatStyle = FlatStyle.Flat;
                    break;
                case CheckBox checkBox:
                    checkBox.ForeColor = NfsColors.Text;
                    checkBox.BackColor = Color.Transparent;
                    break;
                case Button button:
                    StyleNfsButton(button);
                    break;
                case Label label:
                    label.ForeColor = label.Font.Bold ? NfsColors.Text : NfsColors.Muted;
                    label.BackColor = Color.Transparent;
                    break;
                case Panel panel:
                    if (panel.BackColor == NfsColors.Surface || panel.BackColor == NfsColors.SurfaceRaised)
                        panel.BackColor = NfsColors.Surface;
                    break;
            }
        }

        tabs.BackColor = NfsColors.Background;
        tabs.ForeColor = NfsColors.Text;
    }

    private static IEnumerable<Control> GetControlsRecursive(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in GetControlsRecursive(child))
                yield return nested;
        }
    }

    private static void StyleNfsButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = NfsColors.Divider;
        button.FlatAppearance.BorderSize = 1;
        button.BackColor = NfsColors.Button;
        button.ForeColor = NfsColors.Text;
        button.Font = new Font("Segoe UI Semibold", 8.75f, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
        button.FlatAppearance.MouseOverBackColor = NfsColors.ButtonHover;
        button.FlatAppearance.MouseDownBackColor = NfsColors.Selection;

        if (button.Text.StartsWith("+ Add", StringComparison.OrdinalIgnoreCase) ||
            button.Text.Contains("Merge into Target", StringComparison.OrdinalIgnoreCase))
        {
            button.BackColor = NfsColors.Accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = NfsColors.AccentHover;
        }
    }

    private void DrawNfsTab(object? sender, DrawItemEventArgs e)
    {
        if (sender is not TabControl tabs || e.Index < 0 || e.Index >= tabs.TabPages.Count)
            return;

        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Rectangle bounds = e.Bounds;
        using var background = new SolidBrush(selected ? NfsColors.SurfaceRaised : NfsColors.Background);
        using var accent = new SolidBrush(NfsColors.Accent);
        using var textBrush = new SolidBrush(selected ? NfsColors.Text : NfsColors.Muted);
        e.Graphics.FillRectangle(background, bounds);
        if (selected)
            e.Graphics.FillRectangle(accent, bounds.Left + 10, bounds.Bottom - 3, bounds.Width - 20, 3);

        using var tabFont = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
        TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text.Trim(),
            tabFont, bounds, textBrush.Color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static class NfsColors
    {
        public static readonly Color Background = Color.FromArgb(17, 19, 22);
        public static readonly Color Sidebar = Color.FromArgb(22, 25, 29);
        public static readonly Color Surface = Color.FromArgb(28, 32, 37);
        public static readonly Color SurfaceAlt = Color.FromArgb(35, 40, 46);
        public static readonly Color SurfaceRaised = Color.FromArgb(40, 45, 51);
        public static readonly Color StatusBar = Color.FromArgb(14, 16, 19);
        public static readonly Color Button = Color.FromArgb(43, 48, 55);
        public static readonly Color ButtonHover = Color.FromArgb(58, 64, 72);
        public static readonly Color Selection = Color.FromArgb(76, 48, 28);
        public static readonly Color Accent = Color.FromArgb(255, 112, 24);
        public static readonly Color AccentHover = Color.FromArgb(255, 137, 54);
        public static readonly Color Text = Color.FromArgb(238, 240, 242);
        public static readonly Color Muted = Color.FromArgb(151, 159, 168);
        public static readonly Color Divider = Color.FromArgb(54, 60, 68);
    }

    private static string FormatMergeActionText(ThreeWayCompareEntry entry)
    {
        if (entry.SelectedForMerge)
        {
            return entry.TargetResource != null
                ? "Overwrite Target with Donor"
                : "Add Donor Resource to Target";
        }

        return entry.Status == ThreeWayStatus.TargetOnlyChange
            ? "Keep Target Mod Change"
            : "Keep Target As-Is";
    }

    private LoadedBundleSession? GetActiveSession()
    {
        int idx = _listBundles.SelectedIndex;
        return idx >= 0 && idx < _sessions.Count ? _sessions[idx] : null;
    }

    private void MainForm_DragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
            e.Effect = DragDropEffects.Copy;
    }

    private async void MainForm_DragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] droppedPaths && droppedPaths.Length > 0)
        {
            var files = droppedPaths.Where(File.Exists).ToArray();
            if (files.Length > 0)
                await LoadBundlesAsync(files);
        }
    }

    private async Task BrowseAndLoadBundlesAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Select One or More .BNDL Files",
            Filter = "BNDL Archive Files (*.bndl)|*.bndl|All Files (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.FileNames.Length > 0)
            await LoadBundlesAsync(dialog.FileNames);
    }

    private async Task BrowseIntoSlotAsync(int slotNumber)
    {
        string title = slotNumber switch
        {
            1 => "Select Slot 1 — Base Game (Vanilla Reference .BNDL)",
            2 => "Select Slot 2 — Target Mod (Destination .BNDL)",
            3 => "Select Slot 3 — Donor Mod (Feature Source .BNDL)",
            _ => "Select .BNDL File"
        };

        using var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "BNDL Archive Files (*.bndl)|*.bndl|All Files (*.*)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        await LoadBundlesAsync(new[] { dialog.FileName });

        int loadedIdx = _sessions.FindIndex(s => s.SourcePath.Equals(Path.GetFullPath(dialog.FileName), StringComparison.OrdinalIgnoreCase));
        if (loadedIdx >= 0)
        {
            _suppressCompareEvents = true;
            if (slotNumber == 1 && loadedIdx < _cmbSlot1Base.Items.Count)
                _cmbSlot1Base.SelectedIndex = loadedIdx;
            else if (slotNumber == 2 && loadedIdx < _cmbSlot2Target.Items.Count)
                _cmbSlot2Target.SelectedIndex = loadedIdx;
            else if (slotNumber == 3 && loadedIdx < _cmbSlot3Donor.Items.Count)
                _cmbSlot3Donor.SelectedIndex = loadedIdx;
            _suppressCompareEvents = false;
            RunThreeWayComparison();
        }
    }

    private async Task LoadBundlesAsync(IEnumerable<string> bndlPaths)
    {
        _btnAddBndl.Enabled = false;
        UseWaitCursor = true;
        int lastLoadedIndex = -1;

        try
        {
            foreach (string rawPath in bndlPaths)
            {
                string fullPath = Path.GetFullPath(rawPath);
                if (!File.Exists(fullPath))
                    continue;

                int existingIdx = _sessions.FindIndex(s => s.SourcePath.Equals(fullPath, StringComparison.OrdinalIgnoreCase));
                _lblStatus.Text = $"Unpacking {Path.GetFileName(fullPath)}...";

                string outDir = Path.Combine(
                    Path.GetDirectoryName(fullPath)!,
                    Path.GetFileNameWithoutExtension(fullPath) + "_unpacked");

                var session = await Task.Run(() => UnpackSingleBundleIsolated(fullPath, outDir));

                if (existingIdx >= 0)
                {
                    _sessions[existingIdx] = session;
                    lastLoadedIndex = existingIdx;
                }
                else
                {
                    _sessions.Add(session);
                    lastLoadedIndex = _sessions.Count - 1;
                }
            }

            RebuildSidebarAndSlots(lastLoadedIndex);
        }
        catch (Exception ex)
        {
            _lblStatus.Text = "Unpack failed.";
            MessageBox.Show(this, $"Could not unpack .BNDL file:\n\n{ex.Message}", "Unpack Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
            _btnAddBndl.Enabled = true;
        }
    }

    private void RebuildSidebarAndSlots(int selectIndex)
    {
        string? prevSlot1Path = (_cmbSlot1Base.SelectedItem as SlotChoice)?.Session.SourcePath;
        string? prevSlot2Path = (_cmbSlot2Target.SelectedItem as SlotChoice)?.Session.SourcePath;
        string? prevSlot3Path = (_cmbSlot3Donor.SelectedItem as SlotChoice)?.Session.SourcePath;

        _listBundles.BeginUpdate();
        _listBundles.Items.Clear();
        foreach (var session in _sessions)
            _listBundles.Items.Add(session);
        _listBundles.EndUpdate();

        _suppressCompareEvents = true;
        _cmbSlot1Base.BeginUpdate();
        _cmbSlot2Target.BeginUpdate();
        _cmbSlot3Donor.BeginUpdate();
        _cmbSlot1Base.Items.Clear();
        _cmbSlot2Target.Items.Clear();
        _cmbSlot3Donor.Items.Clear();

        foreach (var session in _sessions)
        {
            var choice = new SlotChoice(session);
            _cmbSlot1Base.Items.Add(choice);
            _cmbSlot2Target.Items.Add(choice);
            _cmbSlot3Donor.Items.Add(choice);
        }

        if (_sessions.Count > 0)
        {
            int s1 = prevSlot1Path != null
                ? _sessions.FindIndex(s => s.SourcePath.Equals(prevSlot1Path, StringComparison.OrdinalIgnoreCase))
                : 0;
            _cmbSlot1Base.SelectedIndex = s1 >= 0 ? s1 : 0;

            int s2 = prevSlot2Path != null
                ? _sessions.FindIndex(s => s.SourcePath.Equals(prevSlot2Path, StringComparison.OrdinalIgnoreCase))
                : (_sessions.Count > 1 ? 1 : 0);
            _cmbSlot2Target.SelectedIndex = s2 >= 0 ? s2 : (_sessions.Count > 1 ? 1 : 0);

            int s3 = prevSlot3Path != null
                ? _sessions.FindIndex(s => s.SourcePath.Equals(prevSlot3Path, StringComparison.OrdinalIgnoreCase))
                : (_sessions.Count > 2 ? 2 : (_sessions.Count > 1 ? 1 : 0));
            _cmbSlot3Donor.SelectedIndex = s3 >= 0 ? s3 : (_sessions.Count > 2 ? 2 : 0);
        }

        _cmbSlot1Base.EndUpdate();
        _cmbSlot2Target.EndUpdate();
        _cmbSlot3Donor.EndUpdate();
        _suppressCompareEvents = false;

        _btnClearBndls.Enabled = _sessions.Count > 0;
        _btnRemoveBndl.Enabled = _sessions.Count > 0;

        if (_sessions.Count == 0)
        {
            OnSelectedBundleChanged();
            RunThreeWayComparison();
            return;
        }

        if (selectIndex >= 0 && selectIndex < _listBundles.Items.Count)
            _listBundles.SelectedIndex = selectIndex;
        else if (_listBundles.SelectedIndex < 0)
            _listBundles.SelectedIndex = 0;

        RunThreeWayComparison();
    }

    private void RemoveSelectedBundle()
    {
        int idx = _listBundles.SelectedIndex;
        if (idx < 0 || idx >= _sessions.Count)
            return;

        _sessions.RemoveAt(idx);
        RebuildSidebarAndSlots(Math.Min(idx, _sessions.Count - 1));
    }

    private void ClearAllBundles()
    {
        _sessions.Clear();
        RebuildSidebarAndSlots(-1);
    }

    private void SwapModSlots()
    {
        if (_cmbSlot2Target.Items.Count < 2)
            return;

        int idx2 = _cmbSlot2Target.SelectedIndex;
        int idx3 = _cmbSlot3Donor.SelectedIndex;

        _suppressCompareEvents = true;
        _cmbSlot2Target.SelectedIndex = idx3;
        _cmbSlot3Donor.SelectedIndex = idx2;
        _suppressCompareEvents = false;

        RunThreeWayComparison();
    }

    private void RunThreeWayComparison()
    {
        _compareEntries.Clear();

        var baseSession = (_cmbSlot1Base.SelectedItem as SlotChoice)?.Session;
        var targetSession = (_cmbSlot2Target.SelectedItem as SlotChoice)?.Session;
        var donorSession = (_cmbSlot3Donor.SelectedItem as SlotChoice)?.Session;

        if (baseSession == null || targetSession == null || donorSession == null)
        {
            _listCompare.Items.Clear();
            _lblCompareSummary.Text = "Load three .BNDL files: Slot 1 (Base Game), Slot 2 (Target Mod), and Slot 3 (Donor Mod).";
            _btnMergeSave.Enabled = false;
            return;
        }

        if (baseSession.SourcePath.Equals(donorSession.SourcePath, StringComparison.OrdinalIgnoreCase))
        {
            _listCompare.Items.Clear();
            _lblCompareSummary.Text = "Slot 1 (Base Game) and Slot 3 (Donor Mod) point to the same file — select a modded .BNDL in Slot 3.";
            _btnMergeSave.Enabled = false;
            return;
        }

        if (targetSession.SourcePath.Equals(donorSession.SourcePath, StringComparison.OrdinalIgnoreCase))
        {
            _listCompare.Items.Clear();
            _lblCompareSummary.Text = "Slot 2 (Target Mod) and Slot 3 (Donor Mod) point to the same file — select two distinct mods.";
            _btnMergeSave.Enabled = false;
            return;
        }

        var baseMap = BndlRepacker.BuildKeyedMap(baseSession.Archive.Resources);
        var targetMap = BndlRepacker.BuildKeyedMap(targetSession.Archive.Resources);
        var donorMap = BndlRepacker.BuildKeyedMap(donorSession.Archive.Resources);

        var allKeys = new HashSet<ResourceMatchKey>(baseMap.Keys);
        allKeys.UnionWith(targetMap.Keys);
        allKeys.UnionWith(donorMap.Keys);

        foreach (var key in allKeys)
        {
            baseMap.TryGetValue(key, out var resBase);
            targetMap.TryGetValue(key, out var resTarget);
            donorMap.TryGetValue(key, out var resDonor);

            var primaryRes = (resDonor ?? resTarget ?? resBase)!;
            string typeName = primaryRes.TypeName;
            string hexId = $"{key.ResourceId:X16}";
            string resolvedName = !string.IsNullOrEmpty(primaryRes.InternalName)
                ? primaryRes.InternalName
                : (!string.IsNullOrEmpty(resBase?.InternalName) ? resBase.InternalName : (resTarget?.InternalName ?? string.Empty));

            string decodedDiff = GenesysPayloadDecoder.SummarizeThreeWayDiff(
                resBase,
                resTarget,
                resDonor,
                donorSession.Archive.Header.IsLittleEndian);

            ThreeWayStatus status;
            bool selectByDefault = false;

            if (resDonor == null)
            {
                status = ThreeWayStatus.MissingInDonor;
            }
            else if (resBase == null)
            {
                if (resTarget == null)
                {
                    status = ThreeWayStatus.DonorNewResource;
                    selectByDefault = true;
                }
                else if (BndlRepacker.AreResourcesIdentical(resTarget, resDonor))
                {
                    status = ThreeWayStatus.AlreadyInTarget;
                }
                else
                {
                    status = ThreeWayStatus.ThreeWayConflict;
                }
            }
            else
            {
                bool donorModifiedFromBase = !BndlRepacker.AreResourcesIdentical(resBase, resDonor);

                if (!donorModifiedFromBase)
                {
                    bool targetModifiedFromBase = resTarget != null && !BndlRepacker.AreResourcesIdentical(resBase, resTarget);
                    status = targetModifiedFromBase
                        ? ThreeWayStatus.TargetOnlyChange
                        : ThreeWayStatus.UnchangedVanilla;
                }
                else
                {
                    if (resTarget == null)
                    {
                        status = ThreeWayStatus.DonorNewResource;
                        selectByDefault = true;
                    }
                    else if (BndlRepacker.AreResourcesIdentical(resTarget, resDonor))
                    {
                        status = ThreeWayStatus.AlreadyInTarget;
                    }
                    else if (BndlRepacker.AreResourcesIdentical(resBase, resTarget))
                    {
                        status = ThreeWayStatus.DonorCleanChange;
                        selectByDefault = true;
                    }
                    else
                    {
                        status = ThreeWayStatus.ThreeWayConflict;
                        selectByDefault = false;
                    }
                }
            }

            _compareEntries.Add(new ThreeWayCompareEntry(
                key,
                typeName,
                hexId,
                resolvedName,
                decodedDiff,
                status,
                resBase,
                resTarget,
                resDonor,
                selectByDefault));
        }

        _compareEntries.Sort((a, b) =>
        {
            int rankA = GetStatusSortRank(a.Status);
            int rankB = GetStatusSortRank(b.Status);
            if (rankA != rankB) return rankA.CompareTo(rankB);
            int typeCmp = string.Compare(a.AssetType, b.AssetType, StringComparison.OrdinalIgnoreCase);
            return typeCmp != 0 ? typeCmp : string.Compare(a.ResourceIdHex, b.ResourceIdHex, StringComparison.Ordinal);
        });

        RefreshCompareList();
    }

    private static int GetStatusSortRank(ThreeWayStatus status) => status switch
    {
        ThreeWayStatus.DonorCleanChange => 0,
        ThreeWayStatus.DonorNewResource => 1,
        ThreeWayStatus.ThreeWayConflict => 2,
        ThreeWayStatus.TargetOnlyChange => 3,
        ThreeWayStatus.AlreadyInTarget => 4,
        ThreeWayStatus.MissingInDonor => 5,
        ThreeWayStatus.UnchangedVanilla => 6,
        _ => 7
    };

    private void RefreshCompareList()
    {
        string query = _txtCompareSearch.Text.Trim();
        bool onlyDonorChanges = _chkOnlyDonorChanges.Checked;

        _suppressCompareEvents = true;
        _listCompare.BeginUpdate();
        _listCompare.Items.Clear();

        foreach (var entry in _compareEntries)
        {
            if (onlyDonorChanges && !entry.IsDonorChange)
                continue;

            if (!string.IsNullOrEmpty(query) &&
                !entry.ResolvedName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !entry.DecodedDiffSummary.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !entry.AssetType.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !entry.ResourceIdHex.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !entry.StatusText.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            long sizeBase = entry.BaseResource?.Chunks.Sum(c => (long)c.Data.Length) ?? -1;
            long sizeTarget = entry.TargetResource?.Chunks.Sum(c => (long)c.Data.Length) ?? -1;
            long sizeDonor = entry.DonorResource?.Chunks.Sum(c => (long)c.Data.Length) ?? -1;

            var item = new ListViewItem(string.Empty)
            {
                Tag = entry,
                Checked = entry.SelectedForMerge
            };

            item.SubItems.Add(string.IsNullOrEmpty(entry.ResolvedName) ? "(Unnamed)" : entry.ResolvedName);
            item.SubItems.Add(entry.DecodedDiffSummary);
            item.SubItems.Add(entry.AssetType);
            item.SubItems.Add(entry.ResourceIdHex);
            item.SubItems.Add(entry.StatusText);
            item.SubItems.Add(sizeBase >= 0 ? FormatSize(sizeBase) : "—");
            item.SubItems.Add(sizeTarget >= 0 ? FormatSize(sizeTarget) : "—");
            item.SubItems.Add(sizeDonor >= 0 ? FormatSize(sizeDonor) : "—");
            item.SubItems.Add(FormatMergeActionText(entry));

            item.BackColor = entry.Status switch
            {
                ThreeWayStatus.DonorCleanChange => Color.FromArgb(39, 58, 48),
                ThreeWayStatus.DonorNewResource => Color.FromArgb(38, 53, 66),
                ThreeWayStatus.ThreeWayConflict => Color.FromArgb(67, 43, 39),
                ThreeWayStatus.TargetOnlyChange => Color.FromArgb(48, 45, 61),
                _ => NfsColors.Surface
            };
            item.ForeColor = NfsColors.Text;

            _listCompare.Items.Add(item);
        }

        _listCompare.EndUpdate();
        _suppressCompareEvents = false;
        UpdateCompareSummary();
    }

    private void UpdateCompareSummary()
    {
        if (_compareEntries.Count == 0)
            return;

        int cleanDonor = _compareEntries.Count(e => e.Status == ThreeWayStatus.DonorCleanChange);
        int newDonor = _compareEntries.Count(e => e.Status == ThreeWayStatus.DonorNewResource);
        int conflicts = _compareEntries.Count(e => e.Status == ThreeWayStatus.ThreeWayConflict);
        int targetPreserved = _compareEntries.Count(e => e.Status == ThreeWayStatus.TargetOnlyChange);
        int selected = _compareEntries.Count(e => e.SelectedForMerge);

        _lblCompareSummary.Text =
            $"Clean Donor Changes: {cleanDonor}  |  New in Donor: {newDonor}  |  3-Way Conflicts: {conflicts}  |  Target-Only Preserved: {targetPreserved}  |  Selected to Write: {selected}";

        _btnMergeSave.Enabled = selected > 0;
    }

    private async Task MergeAndSaveBundleAsync()
    {
        var baseSession = (_cmbSlot1Base.SelectedItem as SlotChoice)?.Session;
        var targetSession = (_cmbSlot2Target.SelectedItem as SlotChoice)?.Session;
        var donorSession = (_cmbSlot3Donor.SelectedItem as SlotChoice)?.Session;
        if (baseSession == null || targetSession == null || donorSession == null)
            return;

        var replacements = _compareEntries
            .Where(e => e.SelectedForMerge && e.TargetResource != null && e.DonorResource != null)
            .ToDictionary(e => e.Key, e => e.DonorResource!);

        var additions = _compareEntries
            .Where(e => e.SelectedForMerge && e.TargetResource == null && e.DonorResource != null)
            .Select(e => e.DonorResource!)
            .ToList();

        if (replacements.Count == 0 && additions.Count == 0)
        {
            MessageBox.Show(this, "No donor resources are checked for importing into Target Mod.", "Nothing Selected",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string defaultName = Path.GetFileNameWithoutExtension(targetSession.FileName) + "_3way_merged.BNDL";
        using var saveDialog = new SaveFileDialog
        {
            Title = "Save 3-Way Merged .BNDL File",
            InitialDirectory = Path.GetDirectoryName(targetSession.SourcePath),
            FileName = defaultName,
            Filter = "BNDL Archive Files (*.bndl)|*.bndl|All Files (*.*)|*.*"
        };

        if (saveDialog.ShowDialog(this) != DialogResult.OK)
            return;

        string targetPath = Path.GetFullPath(saveDialog.FileName);

        _btnMergeSave.Enabled = false;
        UseWaitCursor = true;
        _lblStatus.Text = $"Writing {replacements.Count} replacement(s) & {additions.Count} addition(s) onto Target Mod...";

        try
        {
            byte[] mergedBytes = await Task.Run(() =>
                BndlRepacker.BuildMergedArchive(targetSession.Archive, replacements, additions));

            await File.WriteAllBytesAsync(targetPath, mergedBytes);
            await LoadBundlesAsync(new[] { targetPath });

            _lblStatus.Text =
                $"3-Way Merge Verified! Replaced {replacements.Count}, added {additions.Count} into '{Path.GetFileName(targetPath)}' ({FormatSize(mergedBytes.Length)}).";

            MessageBox.Show(this,
                $"3-Way Merge and byte-level verification passed!\n\n" +
                $"• Base Reference (Slot 1): {baseSession.FileName}\n" +
                $"• Target Base (Slot 2): {targetSession.FileName}\n" +
                $"• Donor Source (Slot 3): {donorSession.FileName}\n" +
                $"• Resources replaced in Target: {replacements.Count}\n" +
                $"• New resources added to Target: {additions.Count}\n" +
                $"• Saved to: {targetPath}",
                "3-Way Merge Verified",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _lblStatus.Text = "3-Way Merge failed.";
            MessageBox.Show(this, $"Failed to build merged .BNDL:\n\n{ex.Message}", "Merge Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
            UpdateCompareSummary();
        }
    }

    private void InspectSelectedComparisonEntry()
    {
        if (_listCompare.SelectedItems.Count == 0 || _listCompare.SelectedItems[0].Tag is not ThreeWayCompareEntry entry)
            return;

        var primarySession = (_cmbSlot3Donor.SelectedItem as SlotChoice)?.Session
                          ?? (_cmbSlot2Target.SelectedItem as SlotChoice)?.Session
                          ?? (_cmbSlot1Base.SelectedItem as SlotChoice)?.Session;
        bool isLe = primarySession?.Archive.Header.IsLittleEndian ?? true;

        string report = GenesysPayloadDecoder.BuildDetailedThreeWayReport(entry, isLe);

        using var popup = new Form
        {
            Text = $"3-Way Imports & Word Decoder — {entry.AssetType}_{entry.ResourceIdHex}",
            Width = 1140,
            Height = 580,
            StartPosition = FormStartPosition.CenterParent,
            BackColor = NfsColors.Background,
            ForeColor = NfsColors.Text,
            Font = new Font("Segoe UI", 9.5f)
        };
        var box = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font("Consolas", 9.5f),
            BackColor = NfsColors.Surface,
            ForeColor = NfsColors.Text,
            BorderStyle = BorderStyle.None,
            Text = report
        };
        popup.Controls.Add(box);
        popup.ShowDialog(this);
    }

    private void OnSelectedBundleChanged()
    {
        var session = GetActiveSession();
        _btnRemoveBndl.Enabled = session != null;
        _btnClearBndls.Enabled = _sessions.Count > 0;
        _btnOpenFolder.Enabled = session != null;

        if (session == null)
        {
            _lblActiveBundle.Text = "No .BNDL selected — Click '+ Add .BNDL File(s)...' on the left or drag & drop files here.";
            _cmbTypeFilter.Items.Clear();
            _cmbTypeFilter.Items.Add("All Asset Types");
            _cmbTypeFilter.SelectedIndex = 0;
            _listFiles.Items.Clear();
            _lblStatus.Text = $"Ready — {BndlNameDictionary.TotalKnownEntries} hardcoded IDs loaded. Add Base Game, Target Mod, and Donor Mod .BNDL files.";
            return;
        }

        string bundleTag = string.IsNullOrEmpty(session.BundleName) ? string.Empty : $" [{session.BundleName}]";
        _lblActiveBundle.Text = $"{session.FileName}{bundleTag}  —  {session.SourcePath}";

        _cmbTypeFilter.BeginUpdate();
        _cmbTypeFilter.Items.Clear();
        _cmbTypeFilter.Items.Add($"All Asset Types ({session.Files.Count})");

        foreach (var group in session.Files.GroupBy(f => f.AssetType).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            _cmbTypeFilter.Items.Add(new TypeFilterOption(group.Key, group.Count()));

        _cmbTypeFilter.SelectedIndex = 0;
        _cmbTypeFilter.EndUpdate();
        RefreshFileList();
    }

    private void RefreshFileList()
    {
        var session = GetActiveSession();
        if (session == null)
            return;

        string query = _txtSearch.Text.Trim();
        string? selectedType = _cmbTypeFilter.SelectedItem is TypeFilterOption opt ? opt.TypeName : null;

        _listFiles.BeginUpdate();
        _listFiles.Items.Clear();

        int shownCount = 0;
        foreach (UnpackedFileEntry file in session.Files)
        {
            if (selectedType != null && !file.AssetType.Equals(selectedType, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrEmpty(query) &&
                !file.FileName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !file.ResolvedName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !file.DecodedSummary.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !file.AssetType.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !file.ResourceId.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !$"pool {file.ChunkIndex}".Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var item = new ListViewItem(file.FileName) { Tag = file };
            item.BackColor = shownCount % 2 == 0 ? NfsColors.Surface : NfsColors.SurfaceAlt;
            item.ForeColor = NfsColors.Text;
            item.SubItems.Add(string.IsNullOrEmpty(file.ResolvedName) ? "(Unnamed)" : file.ResolvedName);
            item.SubItems.Add(file.DecodedSummary);
            item.SubItems.Add(file.AssetType);
            item.SubItems.Add(file.ResourceId);
            item.SubItems.Add($"Pool {file.ChunkIndex}");
            item.SubItems.Add(FormatSize(file.SizeBytes));
            item.SubItems.Add(file.FullPath);

            _listFiles.Items.Add(item);
            shownCount++;
        }

        _listFiles.EndUpdate();

        int namedCount = session.Files.Count(f => !string.IsNullOrEmpty(f.ResolvedName));
        _lblStatus.Text = shownCount == session.Files.Count
            ? $"[{session.FileName}] {session.Files.Count} files ({namedCount} resolved schemas/names, {FormatSize(session.TotalUnpackedBytes)}) | {session.PlatformInfo}"
            : $"[{session.FileName}] Showing {shownCount} of {session.Files.Count} files | {session.PlatformInfo}";
    }

    private void ListBundles_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _sessions.Count)
            return;

        var session = _sessions[e.Index];
        bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        Color bgColor = isSelected ? NfsColors.Selection : NfsColors.Sidebar;
        Color titleColor = isSelected ? NfsColors.Accent : NfsColors.Text;
        Color subColor = isSelected ? NfsColors.Text : NfsColors.Muted;

        using var bgBrush = new SolidBrush(bgColor);
        using var borderPen = new Pen(NfsColors.Divider);
        using var accentBrush = new SolidBrush(NfsColors.Accent);

        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        if (isSelected)
            e.Graphics.FillRectangle(accentBrush, e.Bounds.Left, e.Bounds.Top, 4, e.Bounds.Height);

        string parentFolder = Path.GetFileName(Path.GetDirectoryName(session.SourcePath) ?? string.Empty);
        string titleText = $"{session.FileName}  ({parentFolder})";
        string bundlePart = string.IsNullOrEmpty(session.BundleName) ? string.Empty : $"{session.BundleName} • ";
        string subText = $"{bundlePart}{session.Files.Count} files • {FormatSize(session.TotalUnpackedBytes)}";

        using var titleFont = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 8.25f);

        var titleRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 6, e.Bounds.Width - 16, 20);
        var subRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 27, e.Bounds.Width - 16, 18);

        TextRenderer.DrawText(e.Graphics, titleText, titleFont, titleRect, titleColor,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(e.Graphics, subText, subFont, subRect, subColor,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        e.Graphics.DrawLine(borderPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    private static LoadedBundleSession UnpackSingleBundleIsolated(string bndlPath, string outputDir)
    {
        byte[] fileBytes = File.ReadAllBytes(bndlPath);
        BndlArchive archive = BndlArchive.Parse(Path.GetFileName(bndlPath), fileBytes);

        Directory.CreateDirectory(outputDir);

        var extractedFiles = new List<UnpackedFileEntry>();
        var manifestEntries = new List<object>();
        long totalBytes = 0;

        foreach (BndlResource res in archive.Resources)
        {
            var chunkRecords = new List<object>();
            string nameSuffix = string.IsNullOrEmpty(res.InternalName) ? string.Empty : $"_{res.InternalName}";

            foreach (BndlChunk chunk in res.Chunks)
            {
                string flatFileName = $"{res.TypeName}_{res.ResourceId:X16}{nameSuffix}_pool{chunk.Index}.bin";
                string fullPath = Path.Combine(outputDir, flatFileName);

                if (extractedFiles.Any(f => f.FullPath.Equals(fullPath, StringComparison.OrdinalIgnoreCase)))
                {
                    flatFileName = $"{res.TypeName}_{res.ResourceId:X16}{nameSuffix}_idx{res.Index:D4}_pool{chunk.Index}.bin";
                    fullPath = Path.Combine(outputDir, flatFileName);
                }

                File.WriteAllBytes(fullPath, chunk.Data);
                totalBytes += chunk.Data.Length;

                extractedFiles.Add(new UnpackedFileEntry(
                    flatFileName,
                    res.TypeName,
                    res.InternalName,
                    res.DecodedSummary,
                    $"{res.ResourceId:X16}",
                    chunk.Index,
                    chunk.Data.Length,
                    fullPath));

                chunkRecords.Add(new
                {
                    pool = chunk.Index,
                    file = flatFileName,
                    offset = $"0x{chunk.AbsoluteOffset:X}",
                    compressedSize = chunk.CompressedSize,
                    uncompressedSize = chunk.Data.Length,
                    alignment = chunk.Alignment
                });
            }

            manifestEntries.Add(new
            {
                index = res.Index,
                resourceId = $"{res.ResourceId:X16}",
                resolvedName = res.InternalName,
                decodedSummary = res.DecodedSummary,
                importHash = $"{res.ImportHash:X16}",
                typeId = $"0x{res.TypeId:X4}",
                typeName = res.TypeName,
                importOffset = $"0x{res.ImportOffset:X}",
                importCount = res.ImportCount,
                imports = res.Imports.Select(imp => new
                {
                    resourceId = $"{imp.ImportedResourceId:X16}",
                    name = imp.ResolvedName,
                    patchOffset = $"0x{imp.PatchOffset:X}",
                    flags = $"0x{imp.Flags:X}"
                }),
                chunks = chunkRecords
            });
        }

        var manifest = new
        {
            sourceFile = archive.FileName,
            bundleName = archive.Header.BundleName,
            version = archive.Header.Version,
            platform = archive.Header.PlatformName,
            resourceCount = archive.Resources.Count,
            totalFiles = extractedFiles.Count,
            totalUnpackedBytes = totalBytes,
            resources = manifestEntries
        };

        string json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(outputDir, "manifest.json"), json, Encoding.UTF8);

        string platformInfo = $"{archive.Header.PlatformName}, v{archive.Header.Version}";
        return new LoadedBundleSession(
            archive.FileName,
            archive.Header.BundleName,
            bndlPath,
            outputDir,
            platformInfo,
            totalBytes,
            extractedFiles,
            archive);
    }

    private void OpenSelectedFile()
    {
        if (_listFiles.SelectedItems.Count == 0 || _listFiles.SelectedItems[0].Tag is not UnpackedFileEntry entry)
            return;

        if (File.Exists(entry.FullPath))
            Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true });
    }

    private void SaveCopyOfSelectedFile()
    {
        if (_listFiles.SelectedItems.Count == 0 || _listFiles.SelectedItems[0].Tag is not UnpackedFileEntry entry)
            return;

        using var dialog = new SaveFileDialog
        {
            Title = "Save Unpacked File Copy",
            FileName = entry.FileName,
            Filter = "Binary Files (*.bin)|*.bin|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            File.Copy(entry.FullPath, dialog.FileName, overwrite: true);
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        _ => $"{bytes / (1024.0 * 1024.0):F2} MB"
    };

    private sealed record TypeFilterOption(string TypeName, int Count)
    {
        public override string ToString() => $"{TypeName} ({Count})";
    }

    private sealed record SlotChoice(LoadedBundleSession Session)
    {
        public override string ToString()
        {
            string folder = Path.GetFileName(Path.GetDirectoryName(Session.SourcePath) ?? string.Empty);
            string tag = string.IsNullOrEmpty(Session.BundleName) ? string.Empty : $" [{Session.BundleName}]";
            return $"{Session.FileName}{tag}  —  {folder} ({Session.Files.Count} files)";
        }
    }

    private sealed class FileListSorter : IComparer
    {
        private int _column;
        private bool _ascending = true;

        public void SortByColumn(int column)
        {
            if (_column == column)
                _ascending = !_ascending;
            else
            {
                _column = column;
                _ascending = true;
            }
        }

        public int Compare(object? x, object? y)
        {
            if (x is not ListViewItem itemX || y is not ListViewItem itemY)
                return 0;

            int result;
            if (_column == 6 && itemX.Tag is UnpackedFileEntry entryX && itemY.Tag is UnpackedFileEntry entryY)
                result = entryX.SizeBytes.CompareTo(entryY.SizeBytes);
            else
            {
                string textX = _column < itemX.SubItems.Count ? itemX.SubItems[_column].Text : string.Empty;
                string textY = _column < itemY.SubItems.Count ? itemY.SubItems[_column].Text : string.Empty;
                result = string.Compare(textX, textY, StringComparison.OrdinalIgnoreCase);
            }

            return _ascending ? result : -result;
        }
    }
}