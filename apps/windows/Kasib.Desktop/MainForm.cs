using System.Text.Json.Nodes;

namespace Kasib.Desktop;

/// <summary>
/// The main window: the menu, the toolbar with the daily papers on F-keys, the documents in tabs,
/// and the status bar that tells whether the copy on this computer is in step with the server.
/// </summary>
public sealed class MainForm : Form
{
    private readonly MenuStrip _menu = new();
    private readonly ToolStrip _tools = new() { ImageScalingSize = new Size(22, 22), Padding = new Padding(6, 4, 6, 4), GripStyle = ToolStripGripStyle.Hidden };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new Point(14, 5) };
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _sync = new() { IsLink = false, Spring = false, Padding = new Padding(4, 0, 12, 0) };
    private readonly ToolStripStatusLabel _who = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _day = new();
    private readonly System.Windows.Forms.Timer _changed = new() { Interval = 350 };
    private readonly HashSet<View> _stale = [];
    private readonly TreeView _nav = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, FullRowSelect = true, HideSelection = false, ShowLines = false, ItemHeight = 30, Indent = 14, BackColor = Color.FromArgb(15, 76, 58), ForeColor = Color.White };
    private readonly TextBox _find = new() { Dock = DockStyle.Top };
    private readonly Panel _side = new() { Width = 260, BackColor = Color.FromArgb(15, 76, 58) };
    private JsonObject? _menuData;
    private readonly UpdateBar _updates = new();
    public void UpdateBarForShots() => _updates.OfferForShots();
    private readonly Label _blocked = new() { Dock = DockStyle.Top, Height = 0, BackColor = Color.FromArgb(192, 57, 43), ForeColor = Color.White, Padding = new Padding(14, 9, 14, 9) };

    public MainForm()
    {
        Ui.Apply(this);
        Text = $"{L.T("app")} — {Store.I.BusinessName}";
        Icon = Ui.AppIcon();
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1000, 640);
        KeyPreview = true;
        BackColor = Ui.Paper;
        _tabs.RightToLeftLayout = L.Rtl;

        BuildMenu();
        BuildTools();
        _status.Items.AddRange(new ToolStripItem[] { _sync, _who, _day });
        _status.BackColor = Color.White;
        _sync.Click += async (_, _) => { if (Store.I.SignedOutByServer) SignInAgain(); else await Store.I.Sync(); };
        _sync.IsLink = true;
        _sync.LinkBehavior = LinkBehavior.HoverUnderline;

        // the window is mirrored in Dari and Pashto (RightToLeftLayout): docked "left", the sidebar is drawn on the
        // right there, where the reader starts, and on the left in English
        _side.Dock = DockStyle.Left;
        _nav.RightToLeftLayout = L.Rtl;
        _nav.RightToLeft = L.Rtl ? RightToLeft.Yes : RightToLeft.No;
        _nav.Font = Ui.Font;
        _find.PlaceholderText = L.T("menu_search");
        _find.Margin = new Padding(8);
        var findWrap = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 8, 8, 4), BackColor = _side.BackColor };
        findWrap.Controls.Add(_find);
        _side.Controls.Add(_nav);
        _side.Controls.Add(findWrap);
        _find.TextChanged += (_, _) => FillMenu();
        _find.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var first = Leaves(_nav.Nodes).FirstOrDefault(); if (first != null) OpenNode(first); }
            if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; _nav.Focus(); _nav.SelectedNode = Leaves(_nav.Nodes).FirstOrDefault(); }
        };
        _nav.NodeMouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenNode(e.Node); };
        _nav.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && _nav.SelectedNode != null) { e.SuppressKeyPress = true; OpenNode(_nav.SelectedNode); } };
        _menuData = Pages.Kept();
        FillMenu();
        var splitter = new Splitter { Dock = _side.Dock, Width = 3, BackColor = Ui.Line };
        _splitter = splitter;

        Controls.Add(_tabs);
        Controls.Add(splitter);
        Controls.Add(_side);
        Controls.Add(_blocked);
        Controls.Add(_updates);
        Controls.Add(_tools);
        Controls.Add(_menu);
        Controls.Add(_status);
        MainMenuStrip = _menu;

        var tabMenu = new ContextMenuStrip();
        tabMenu.Items.Add(L.T("close_tab"), null, (_, _) => CloseTab());
        tabMenu.Items.Add(L.T("refresh"), null, (_, _) => (Current as View)?.Reload());
        _tabs.MouseUp += (_, e) =>
        {
            for (var i = 0; i < _tabs.TabCount; i++)
            {
                if (!_tabs.GetTabRect(i).Contains(e.Location)) continue;
                _tabs.SelectedIndex = i;
                if (e.Button == MouseButtons.Middle) CloseTab();
                else if (e.Button == MouseButtons.Right) tabMenu.Show(_tabs, e.Location);
            }
        };
        _tabs.SelectedIndexChanged += (_, _) =>
        {
            if (Current is View v && _stale.Remove(v)) v.Reload();
            FitSidebar();
        };
        _tabs.ControlRemoved += (_, _) => BeginInvoke(new Action(FitSidebar));

        _changed.Tick += (_, _) => { _changed.Stop(); Changed(); };
        Store.I.Changed += OnStoreChanged;
        void OnStoreChanged()
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => { _changed.Stop(); _changed.Start(); }));
        }
        FormClosed += (_, _) => Store.I.Changed -= OnStoreChanged;
        OpenView(new DashboardView());
        Status();
        // the days pass without a sync too: the bar is looked at again every minute
        var minute = new System.Windows.Forms.Timer { Interval = 60000 };
        minute.Tick += (_, _) => Status();
        minute.Start();
        FormClosed += (_, _) => minute.Dispose();
    }

    private View? Current => _tabs.SelectedTab?.Controls.OfType<View>().FirstOrDefault();

    // ---------------------------------------------------------------- menus and toolbar

    private static Image? Glyph(char code, Color color)
    {
        try
        {
            using var font = new Font("Segoe MDL2 Assets", 15f);
            if (font.Name != "Segoe MDL2 Assets") return null;
            var bmp = new Bitmap(24, 24);
            using var g = Graphics.FromImage(bmp);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var brush = new SolidBrush(color);
            var size = g.MeasureString(code.ToString(), font);
            g.DrawString(code.ToString(), font, brush, (24 - size.Width) / 2, (24 - size.Height) / 2);
            return bmp;
        }
        catch (Exception) { return null; }
    }

    private void BuildMenu()
    {
        var s = Store.I;
        _menu.Items.Clear();
        _menu.BackColor = Color.White;
        ToolStripMenuItem Item(string text, Action click, Keys keys = Keys.None, bool enabled = true)
        {
            var i = new ToolStripMenuItem(text, null, (_, _) => click()) { ShortcutKeys = keys, Enabled = enabled };
            return i;
        }
        var file = new ToolStripMenuItem(L.T("file"));
        file.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item(L.T("sync_now"), async () => await s.Sync(), Keys.Control | Keys.R),
            new ToolStripSeparator(),
            Item(L.T("print"), () => Current?.Print(), Keys.Control | Keys.P),
            Item(L.T("export"), () => Current?.Export(), Keys.Control | Keys.E),
            Item(L.T("close_tab"), CloseTab, Keys.Control | Keys.W),
            new ToolStripSeparator(),
            Item(L.T("settings"), Settings),
            Item(L.T("open_website"), () => Web("https://" + s.Host)),
            Item(L.T("sign_out"), SignOut),
            new ToolStripSeparator(),
            Item(L.T("exit"), Close, Keys.Alt | Keys.F4),
        });
        var records = new ToolStripMenuItem(L.T("records"));
        var t = s.Can("transactions");
        records.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item(L.T("pos"), () => OpenView(new TillView()), Keys.F11, t && s.IsPro),
            new ToolStripSeparator(),
            Item(L.T("money_in"), () => Dialog(new MoneyDialog("money_in")), Keys.F2, t),
            Item(L.T("money_out"), () => Dialog(new MoneyDialog("money_out")), Keys.F3, t),
            new ToolStripSeparator(),
            Item(L.T("sale"), () => Dialog(new InvoiceDialog("sale")), Keys.F4, t && s.IsPro),
            Item(L.T("purchase"), () => Dialog(new InvoiceDialog("purchase")), Keys.F5, t && s.IsPro),
            Item(L.T("sale_return"), () => Dialog(new InvoiceDialog("sale_return")), Keys.None, t && s.IsPro),
            Item(L.T("purchase_return"), () => Dialog(new InvoiceDialog("purchase_return")), Keys.None, t && s.IsPro),
            new ToolStripSeparator(),
            Item(L.T("exchange"), () => Dialog(new ExchangeDialog()), Keys.F6, t && s.Currencies.Count(c => c.IsActive) > 1),
            Item(L.T("transfer"), () => Dialog(new TransferDialog()), Keys.None, t),
            Item(L.T("expense"), () => Dialog(new ExpenseDialog("expense")), Keys.F7, s.Can("expenses")),
            Item(L.T("income"), () => Dialog(new ExpenseDialog("income")), Keys.None, t),
        });
        var accounts = new ToolStripMenuItem(L.T("accounts"));
        accounts.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item(L.T("accounts"), () => OpenView(new AccountsView()), Keys.F8),
            Item(L.T("new_account"), () => Dialog(new PartyDialog()), Keys.Control | Keys.N, s.Groups.Any(s.MayGroup)),
        });
        var view = new ToolStripMenuItem(L.T("view"));
        view.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item(L.T("dashboard"), () => OpenView(new DashboardView()), Keys.Control | Keys.D),
            Item(L.T("daybook"), () => OpenView(new DaybookView()), Keys.F9),
            Item(L.T("items"), () => OpenView(new ItemsView()), Keys.F10, s.IsPro),
            Item(L.T("rates"), () => OpenView(new RatesView()), Keys.None, s.Currencies.Count(c => c.IsActive) > 1),
            new ToolStripSeparator(),
            Item(L.T("refresh"), () => Current?.Reload(), Keys.Control | Keys.F5),
            Item(L.T("search"), () => Current?.FocusSearch(), Keys.Control | Keys.F),
        });
        var reports = new ToolStripMenuItem(L.T("reports"));
        reports.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item(L.T("report_money"), () => OpenView(new MoneyReportView())),
            Item(L.T("they_owe"), () => OpenView(new BalancesReportView(true))),
            Item(L.T("you_owe"), () => OpenView(new BalancesReportView(false))),
            Item(L.T("report_summary"), () => OpenView(new SummaryReportView())),
            Item(L.T("report_stock"), () => OpenView(new ItemsView()), Keys.None, s.IsPro),
        });
        var tools = new ToolStripMenuItem(L.T("tools"));
        tools.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item(L.T("conflicts"), () => Dialog(new ConflictsDialog())),
            Item(L.T("settings"), Settings),
        });
        var help = new ToolStripMenuItem(L.T("help"));
        help.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item(L.T("check_updates"), async () => await _updates.Check(true)),
            Item(L.T("shortcuts"), () => Ui.Info(this, L.T("shortcuts_text").Replace(" · ", "\n"))),
            Item(L.T("about_title"), () => Ui.Info(this, L.T("about_text") + "\n\n" + L.T("about", ("version", Application.ProductVersion.Split('+')[0])))),
        });
        _menu.Items.AddRange(new ToolStripItem[] { file, records, accounts, view, reports, tools, help });
    }

    private void BuildTools()
    {
        var s = Store.I;
        _tools.Items.Clear();
        _tools.BackColor = Color.White;
        void Button(string text, char glyph, Color color, Action click, string key, bool enabled = true)
        {
            var b = new ToolStripButton(text, Glyph(glyph, color), (_, _) => click())
            {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                TextImageRelation = TextImageRelation.ImageAboveText,
                ToolTipText = $"{text} ({key})",
                Enabled = enabled,
                Padding = new Padding(6, 2, 6, 2),
                AutoSize = true,
            };
            if (b.Image == null) b.DisplayStyle = ToolStripItemDisplayStyle.Text;
            _tools.Items.Add(b);
        }
        var t = s.Can("transactions");
        // the till first, where the hand goes to sell
        if (s.IsPro) Button(L.T("pos"), '\uE719', Color.FromArgb(19, 111, 99), () => OpenView(new TillView()), "F11", t);
        Button(L.T("money_in"), '', Ui.Green, () => Dialog(new MoneyDialog("money_in")), "F2", t);
        Button(L.T("money_out"), '', Ui.Red, () => Dialog(new MoneyDialog("money_out")), "F3", t);
        if (s.IsPro)
        {
            Button(L.T("sale"), '', Color.FromArgb(43, 108, 176), () => Dialog(new InvoiceDialog("sale")), "F4", t);
            Button(L.T("purchase"), '', Color.FromArgb(107, 70, 193), () => Dialog(new InvoiceDialog("purchase")), "F5", t);
        }
        if (s.Currencies.Count(c => c.IsActive) > 1) Button(L.T("exchange"), '', Ui.Amber, () => Dialog(new ExchangeDialog()), "F6", t);
        Button(L.T("expense"), '', Color.FromArgb(192, 86, 33), () => Dialog(new ExpenseDialog("expense")), "F7", s.Can("expenses"));
        _tools.Items.Add(new ToolStripSeparator());
        Button(L.T("accounts"), '', Ui.Ink, () => OpenView(new AccountsView()), "F8");
        Button(L.T("daybook"), '', Ui.Ink, () => OpenView(new DaybookView()), "F9");
        if (s.IsPro) Button(L.T("items"), '', Ui.Ink, () => OpenView(new ItemsView()), "F10");
        Button(L.T("dashboard"), '', Ui.Ink, () => OpenView(new DashboardView()), "Ctrl+D");
        _tools.Items.Add(new ToolStripSeparator());
        Button(L.T("print"), '', Ui.Muted, () => Current?.Print(), "Ctrl+P");
        Button(L.T("sync_now"), '', Ui.Muted, async () => await s.Sync(), "Ctrl+R");

        // the language, always at hand
        var lang = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Alignment = ToolStripItemAlignment.Right, AutoSize = false, Width = 110, ToolTipText = L.T("language") };
        lang.Items.AddRange(new object[] { "دری", "پښتو", "English" });
        var codes = new[] { "fa", "ps", "en" };
        lang.SelectedIndex = Math.Max(0, Array.IndexOf(codes, L.Lang));
        lang.SelectedIndexChanged += (_, _) =>
        {
            var code = codes[lang.SelectedIndex];
            if (code == L.Lang) return;
            s.SetLanguage(code);
            s.SetMeta("lang_chosen", "1");
            BeginInvoke(new Action(Restart));
        };
        _tools.Items.Add(lang);
        _tools.Items.Add(new ToolStripLabel(L.T("language")) { Alignment = ToolStripItemAlignment.Right, ForeColor = Ui.Muted });
    }

    // ---------------------------------------------------------------- the menu of the website

    private async Task LoadMenu()
    {
        if (!Store.I.SignedIn) return;
        var m = await Pages.Menu();
        if (m == null || IsDisposed) return;
        _menuData = m;
        FillMenu();
    }

    private static IEnumerable<TreeNode> Leaves(TreeNodeCollection nodes)
    {
        foreach (TreeNode n in nodes)
        {
            if (n.Tag != null) yield return n;
            foreach (var c in Leaves(n.Nodes)) yield return c;
        }
    }

    /// <summary>The sidebar as on the website: the same pages, names and order, for this user and plan; a word finds a page.</summary>
    private void FillMenu()
    {
        var find = _find.Text.Trim();
        _nav.BeginUpdate();
        _nav.Nodes.Clear();
        var bold = new Font(Ui.Font, FontStyle.Bold);
        var items = _menuData?["menu"]?.AsArray().OfType<JsonObject>().ToList();
        if (items == null || items.Count == 0)
        {
            // before the first menu came from the server: what the program has itself
            items =
            [
                new JsonObject { ["label"] = L.T("dashboard"), ["url"] = "/" },
                new JsonObject { ["label"] = L.T("accounts"), ["url"] = "native:accounts" },
                new JsonObject { ["label"] = L.T("daybook"), ["url"] = "native:daybook" },
            ];
        }
        foreach (var item in items)
        {
            if (item["heading"] != null) continue;
            bool Match(JsonObject x) => find.Length == 0 || (x["label"]?.ToString() ?? "").Contains(find, StringComparison.CurrentCultureIgnoreCase);
            if (item["children"] is JsonArray children)
            {
                var kids = children.OfType<JsonObject>().Where(c => Match(c) || Match(item)).ToList();
                if (kids.Count == 0) continue;
                var group = new TreeNode(item["label"]?.ToString() ?? "") { NodeFont = bold, ForeColor = Color.FromArgb(200, 228, 216) };
                foreach (var c in kids) group.Nodes.Add(new TreeNode("   " + c["label"]) { Tag = c });
                _nav.Nodes.Add(group);
                if (find.Length > 0) group.Expand();
            }
            else if (Match(item)) _nav.Nodes.Add(new TreeNode(item["label"]?.ToString() ?? "") { Tag = item, NodeFont = bold });
        }
        _nav.EndUpdate();
    }

    private void OpenNode(TreeNode node)
    {
        if (node.Tag is not JsonObject item) { if (node.IsExpanded) node.Collapse(); else node.Expand(); return; }
        var url = item["url"]?.ToString() ?? "/";
        if (item["external"]?.GetValue<bool>() == true) { Ui.Shell(url); return; }
        if (url == "native:accounts") { OpenView(new AccountsView()); return; }
        if (url == "native:daybook") { OpenView(new DaybookView()); return; }
        OpenPage(url, item["label"]?.ToString()?.Trim() ?? "");
    }

    /// <summary>A page of the website in a tab of its own, or the window of the program that does the same without internet.</summary>
    public void OpenPage(string url, string title)
    {
        if (url.StartsWith("http://") || url.StartsWith("https://")) { Ui.Shell(url); return; }
        if (url == "/" || url == "/dashboard") { OpenView(new DashboardView()); return; }
        if (OpenNative(url, null)) return;
        OpenView(new PageView(url, title));
    }

    /// <summary>
    /// The pages the program has its own window for: the daily papers, recorded without internet, and the
    /// statement of an account. True when one was opened; "after" runs when it was saved.
    /// </summary>
    public bool OpenNative(string url, Action? after)
    {
        var s = Store.I;
        var path = url.Split('?')[0].TrimEnd('/');
        Form? d = path switch
        {
            "/money-in/create" => new MoneyDialog("money_in"),
            "/money-out/create" => new MoneyDialog("money_out"),
            "/exchanges/create" when s.Currencies.Count(c => c.IsActive) > 1 => new ExchangeDialog(),
            "/transfers/create" => new TransferDialog(),
            "/expenses/create" => new ExpenseDialog("expense"),
            "/income/create" => new ExpenseDialog("income"),
            "/trade/sales/create" when s.IsPro => new InvoiceDialog("sale"),
            "/trade/purchases/create" when s.IsPro => new InvoiceDialog("purchase"),
            "/trade/sale-returns/create" when s.IsPro => new InvoiceDialog("sale_return"),
            "/trade/purchase-returns/create" when s.IsPro => new InvoiceDialog("purchase_return"),
            _ => null,
        };
        if (d != null)
        {
            Dialog(d);
            after?.Invoke();
            return true;
        }
        // the statement of an account: /accounts/customers/12/statement
        var m = System.Text.RegularExpressions.Regex.Match(path, @"^/accounts/[a-z0-9_-]+/(\d+)/statement$");
        if (m.Success && s.PartyByKey("s:" + m.Groups[1].Value) != null && !url.Contains('?'))
        {
            OpenView(new StatementView("s:" + m.Groups[1].Value));
            return true;
        }
        // the till is a screen of its own on the website
        if (path == "/pos" && s.IsPro) { OpenView(new TillView()); return true; }
        return false;
    }

    // ---------------------------------------------------------------- documents

    /// <summary>Open a document in a tab, or bring forward the one already open.</summary>
    public void OpenView(View v)
    {
        foreach (TabPage p in _tabs.TabPages)
        {
            if (p.Controls.OfType<View>().FirstOrDefault() is { } open && open.Key == v.Key)
            {
                _tabs.SelectedTab = p;
                v.Dispose();
                return;
            }
        }
        var page = new TabPage(v.Title + "   ") { BackColor = Color.White };
        page.Controls.Add(v);
        _tabs.TabPages.Add(page);
        _tabs.SelectedTab = page;
        FitSidebar();
        try { v.Reload(); }
        catch (Exception e) { Ui.Error(this, e.Message); }
    }

    private void CloseTab()
    {
        if (_tabs.SelectedTab is not { } p || _tabs.TabCount <= 1) return;
        var i = _tabs.SelectedIndex;
        _tabs.TabPages.Remove(p);
        p.Dispose();
        _tabs.SelectedIndex = Math.Max(0, i - 1);
    }

    private void Dialog(Form d)
    {
        using (d)
        {
            if (d is EntryDialog and not SettingsDialog || d is InvoiceDialog) { if (!Ui.MayRecord(this)) return; }
            d.ShowDialog(this);
        }
    }

    private void Changed()
    {
        Status();
        foreach (TabPage p in _tabs.TabPages)
        {
            if (p.Controls.OfType<View>().FirstOrDefault() is not { } v) continue;
            if (p == _tabs.SelectedTab)
            {
                try { v.Reload(); } catch (Exception) { /* the next change tries again */ }
            }
            else _stale.Add(v);
        }
    }

    private Splitter? _splitter;

    /// <summary>The till takes the whole window: no sidebar while its tab is in front; the other tabs have it back.</summary>
    private void FitSidebar()
    {
        var show = Current is not TillView;
        if (_side.Visible == show) return;
        SuspendLayout();
        _side.Visible = show;
        if (_splitter != null) _splitter.Visible = show;
        ResumeLayout();
    }

    private bool _askingSignIn;

    /// <summary>
    /// The server no longer knows the key of this computer: nothing is removed, the program stays open,
    /// and the sign-in window comes up with the address and email filled in. Closed without signing in,
    /// everything can still be looked at; the bar below opens it again.
    /// </summary>
    private void SignInAgain()
    {
        if (_askingSignIn || !Store.I.SignedOutByServer || Program.Shots || !Visible) return;
        _askingSignIn = true;
        try
        {
            using var login = new LoginForm(again: true);
            if (login.ShowDialog(this) == DialogResult.OK)
            {
                BuildMenu();
                BuildTools();
                Changed();
            }
        }
        finally { _askingSignIn = false; }
    }

    private void Status()
    {
        var s = Store.I;
        if (s.SignedOutByServer)
        {
            _sync.Text = "⚠ " + L.T("read_only_until_sign_in");
            _sync.ForeColor = Ui.Red;
            if (!_askingSignIn && IsHandleCreated) BeginInvoke(new Action(SignInAgain));
        }
        else if (s.Locked)
        {
            _sync.Text = "⚠ " + L.T("locked");
            _sync.ForeColor = Ui.Red;
        }
        else if (s.Syncing)
        {
            _sync.Text = "⟳ " + L.T("syncing");
            _sync.ForeColor = Ui.Green;
        }
        else if (s.Offline)
        {
            _sync.Text = "● " + L.T("offline") + (s.Waiting > 0 ? " · " + L.T("waiting_n", ("n", s.Waiting)) : "");
            _sync.ForeColor = Ui.Amber;
        }
        else if (s.Waiting > 0)
        {
            _sync.Text = "● " + L.T("waiting_n", ("n", s.Waiting));
            _sync.ForeColor = Ui.Amber;
        }
        else
        {
            _sync.Text = "✔ " + L.T("synced_ago", ("when", Ago(s.LastSync)));
            _sync.ForeColor = Ui.Green;
        }
        var why = s.BlockReason;
        _blocked.Text = why == null ? "" : "⚠  " + why;
        _blocked.Height = why == null ? 0 : 40;
        _who.Text = $"{L.T("user")}: {s.UserName}    {L.T("business")}: {s.BusinessName}    {L.T("branch")}: {s.BranchName}";
        _day.Text = Fmt.LongDate(Fmt.Today(), s.Shamsi, L.Rtl);
        Text = $"{L.T("app")} — {s.BusinessName}";
    }

    private static string Ago(DateTime? when)
    {
        if (when == null) return L.T("never");
        var d = DateTime.Now - when.Value;
        if (d.TotalMinutes < 1) return L.T("just_now");
        if (d.TotalHours < 1) return L.T("minutes_ago", ("n", (int)d.TotalMinutes));
        if (d.TotalDays < 1) return L.T("hours_ago", ("n", (int)d.TotalHours));
        return L.T("days_ago", ("n", (int)d.TotalDays));
    }

    private void Settings()
    {
        var lang = L.Lang;
        using var d = new SettingsDialog();
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (lang != L.Lang) Restart();
        else Changed();
    }

    private void SignOut()
    {
        var s = Store.I;
        if (s.Waiting > 0 && !Ui.Ask(this, L.T("sign_out_wait") + "\n\n" + L.T("sign_out_anyway") + "?")) return;
        if (s.Waiting == 0 && !Ui.Ask(this, L.T("sign_out_confirm"))) return;
        _ = s.SignOut().ContinueWith(_ => BeginInvoke(new Action(Restart)));
    }

    /// <summary>The language or the user changed: the windows are built again.</summary>
    private void Restart()
    {
        Program.RestartWindows = true;
        Close();
    }

    private static void Web(string url) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ = Store.I.Sync();
        _ = LoadMenu();
        _updates.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!Program.RestartWindows && e.CloseReason == CloseReason.UserClosing && Store.I.Waiting > 0 && !Program.Shots &&
            !Ui.Ask(this, L.T("confirm_exit_waiting", ("n", Store.I.Waiting))))
        {
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Ctrl+Tab between the documents
        if (e.Control && e.KeyCode == Keys.Tab && _tabs.TabCount > 1)
        {
            _tabs.SelectedIndex = (_tabs.SelectedIndex + (e.Shift ? _tabs.TabCount - 1 : 1)) % _tabs.TabCount;
            e.SuppressKeyPress = true;
        }
    }

    // ---------------------------------------------------------------- for the screenshots of the build

    public void OpenForShots(string name)
    {
        switch (name)
        {
            case "accounts": OpenView(new AccountsView()); break;
            case "daybook": OpenView(new DaybookView()); break;
            case "items": OpenView(new ItemsView()); break;
            case "summary": OpenView(new SummaryReportView()); break;
            case "owed": OpenView(new BalancesReportView(true)); break;
            case "dashboard": OpenView(new DashboardView()); break;
        }
    }

    public void OpenStatementForShots(string key) => OpenView(new StatementView(key));
}
