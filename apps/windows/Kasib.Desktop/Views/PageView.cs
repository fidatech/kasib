using System.Text.Json.Nodes;

namespace Kasib.Desktop;

/// <summary>
/// A page of the website drawn with the controls of the program: its header and buttons, notices, number
/// cards, filters, tables with Edit, Delete and the other buttons of each row, forms and page numbers.
/// The same names and figures as on the website; every page opened is kept for the days without internet.
/// </summary>
public sealed class PageView : View
{
    private string _path;
    private string _title;
    private readonly Stack<string> _back = new();
    private readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Paper };
    private readonly Button _backButton = new() { Text = "←", Width = 40, Height = 30, Margin = new Padding(3, 0, 3, 0), Visible = false };
    private readonly Button _refresh = new() { AutoSize = true, Height = 30, Margin = new Padding(3, 0, 3, 0) };
    private readonly Label _state = new() { AutoSize = true, Margin = new Padding(8, 7, 3, 0), ForeColor = Ui.Muted };
    private readonly List<DataGridView> _tables = [];
    private JsonObject? _page;
    private bool _loading;

    public PageView(string path, string title)
    {
        _path = path;
        _title = title;
        Grid.Visible = false;
        Foot.Visible = false;
        Controls.Remove(Grid);
        Controls.Add(_scroll);
        _scroll.BringToFront();
        _refresh.Text = L.T("refresh");
        _backButton.Click += (_, _) => { if (_back.Count > 0) { _path = _back.Pop(); Reload(); } };
        _refresh.Click += (_, _) => Reload();
        Bar.Controls.Add(_backButton);
        Bar.Controls.Add(_refresh);
        Bar.Controls.Add(_state);
        _scroll.Resize += (_, _) => Widths();
    }

    public override string Title => _title;
    public override string Key => "page:" + _path.Split('?')[0];
    protected override string? Subtitle => Header()?["sub"]?.ToString() is { Length: > 0 } s ? s : null;

    /// <summary>The largest table of the page is the one printed and exported.</summary>
    protected override DataGridView? Printed => _tables.OrderByDescending(t => t.Rows.Count * Math.Max(1, t.Columns.Count)).FirstOrDefault();

    private JsonObject? Header() => _page?["blocks"]?.AsArray().FirstOrDefault(b => b?["t"]?.ToString() == "header") as JsonObject;

    public override void Reload() => _ = LoadPage();

    private async Task LoadPage()
    {
        if (_loading) return;
        _loading = true;
        _state.Text = L.T("loading");
        _backButton.Visible = _back.Count > 0;
        try
        {
            var page = await Pages.Open(_path);
            Render(page);
        }
        catch (ApiException e) when (e.Offline)
        {
            ShowNote(L.T("page_needs_internet"), "warning");
        }
        catch (ApiException e)
        {
            ShowNote(e.Message, "danger");
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Go to another page in this tab (Back returns), or do what a link of the page asks.</summary>
    public void Go(string url, string? label = null, bool file = false)
    {
        if (url.StartsWith("http://") || url.StartsWith("https://")) { Ui.Shell(url); return; }
        if (file || url.Contains("print=1") || url.Contains("export=") || url.Contains("format=")) { _ = Download(url); return; }
        if (Main.OpenNative(url, Reload)) return;
        if (IsForm(url))
        {
            using var d = new FormDialog(url, label ?? _title);
            if (d.ShowDialog(FindForm()) == DialogResult.OK)
            {
                if (d.Result is { } r && r["kind"]?.ToString() == "page" && r["path"]?.ToString()?.Split('?')[0] == _path.Split('?')[0]) Render(r);
                else Reload();
            }
            return;
        }
        _back.Push(_path);
        _path = url;
        Reload();
    }

    private static bool IsForm(string url)
    {
        var p = url.Split('?')[0].TrimEnd('/');
        return p.EndsWith("/create") || p.EndsWith("/edit") || p.EndsWith("/new");
    }

    /// <summary>A button of the page that sends something (Delete, Cancel, Approve …): asked first, then sent.</summary>
    private async Task Post(JsonObject action)
    {
        var kind = action["kind"]?.ToString();
        var label = action["label"]?.ToString() ?? "";
        var confirm = action["confirm"]?.ToString();
        if (kind is "delete" or "cancel" || confirm != null)
        {
            if (!Ui.Ask(FindForm(), (confirm ?? (kind == "delete" ? L.T("delete_confirm") : label + "?")))) return;
        }
        var fields = (action["fields"] as JsonObject)?.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value?.ToString() ?? "")).ToList() ?? [];
        var method = fields.FirstOrDefault(f => f.Key == "_method").Value ?? "POST";
        fields.RemoveAll(f => f.Key == "_method");
        try
        {
            var r = await Pages.Open(action["url"]!.ToString(), method.ToUpperInvariant(), fields, _path);
            Answer(r);
        }
        catch (ApiException e) { Ui.Error(FindForm(), e.Offline ? L.T("save_needs_internet") : e.Message); }
    }

    private void Answer(JsonObject r)
    {
        switch (r["kind"]?.ToString())
        {
            case "page":
                if (r["path"]?.ToString() is { } p && p.Split('?')[0] != _path.Split('?')[0]) { _back.Push(_path); _path = p; }
                Render(r);
                break;
            case "file": SaveFile(r); break;
            case "away": if (r["url"]?.ToString() is { } u) Ui.Shell(u.StartsWith('/') ? "https://" + Store.I.Host + u : u); break;
            default: Reload(); break;
        }
    }

    private async Task Download(string url)
    {
        try { Answer(await Pages.Open(url)); }
        catch (ApiException e) { Ui.Error(FindForm(), e.Offline ? L.T("save_needs_internet") : e.Message); }
    }

    private void SaveFile(JsonObject r)
    {
        var name = Ui.SafeName(r["name"]?.ToString() ?? "kasib");
        var type = r["type"]?.ToString() ?? "";
        if (!Path.HasExtension(name)) name += type.Contains("pdf") ? ".pdf" : type.Contains("sheet") ? ".xlsx" : type.Contains("csv") ? ".csv" : type.Contains("html") ? ".html" : "";
        using var dlg = new SaveFileDialog { FileName = name, Filter = "*" + Path.GetExtension(name) + "|*" + Path.GetExtension(name) };
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        File.WriteAllBytes(dlg.FileName, Convert.FromBase64String(r["data"]!.ToString()));
        Ui.OpenAfterSave(FindForm()!, dlg.FileName);
    }

    // ------------------------------------------------------------------ drawing the parts

    private void ShowNote(string text, string tone)
    {
        _state.Text = "";
        if (_page != null) { Render(_page, text, tone); return; }
        Clear();
        Add(Note(text, tone));
        Finish();
    }

    private void Clear()
    {
        _scroll.SuspendLayout();
        foreach (var c in _scroll.Controls.Cast<Control>().ToList()) { _scroll.Controls.Remove(c); c.Dispose(); }
        _tables.Clear();
        _order.Clear();
    }

    private readonly List<Control> _order = [];

    private void Add(Control c)
    {
        c.Margin = new Padding(0, 0, 0, 10);
        _order.Add(c);
    }

    private void Finish()
    {
        // docked to the top in reverse, so the first part comes first
        for (var i = _order.Count - 1; i >= 0; i--)
        {
            var c = _order[i];
            c.Dock = DockStyle.Top;
            _scroll.Controls.Add(c);
            _scroll.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Ui.Paper });
        }
        _scroll.Padding = new Padding(16, 6, 16, 20);
        _scroll.ResumeLayout();
        Widths();
    }

    private void Widths()
    {
        foreach (var t in _tables) Fit(t);
    }

    private void Render(JsonObject page, string? note = null, string tone = "info")
    {
        _page = page;
        if (page["title"]?.ToString() is { Length: > 0 } t && t != _title)
        {
            _title = t;
            if (Parent is TabPage tab) tab.Text = t + "   ";
        }
        Clear();
        _state.Text = page["offline"]?.GetValue<bool>() == true ? L.T("offline_copy", ("when", When(page["at"]?.ToString()))) : "";
        _state.ForeColor = page["offline"] != null ? Ui.Amber : Ui.Muted;
        if (note != null) Add(Note(note, tone));
        foreach (var m in page["messages"]?.AsArray() ?? new JsonArray())
            Add(Note(m!["text"]!.ToString(), m["tone"]?.ToString() ?? "info"));
        foreach (var node in page["blocks"]?.AsArray() ?? new JsonArray())
        {
            if (node is not JsonObject b) continue;
            switch (b["t"]?.ToString())
            {
                case "header": Add(HeaderPart(b)); break;
                case "note": if (b["tone"]?.ToString() != "info" || !b["text"]!.ToString().Contains("demo", StringComparison.OrdinalIgnoreCase)) Add(Note(b["text"]!.ToString(), b["tone"]?.ToString() ?? "info")); break;
                case "kpis": Add(Kpis(b)); break;
                case "heading": Add(new Label { Text = b["text"]!.ToString(), Font = Ui.Title, ForeColor = Ui.Ink, Height = 30, Padding = new Padding(2, 8, 2, 0) }); break;
                case "text": Add(Wrapped(b["text"]!.ToString(), Ui.Muted)); break;
                case "filters": Add(Filters(b)); break;
                case "table": Add(Table(b)); break;
                case "form": Add(InlineForm(b)); break;
                case "pages": Add(PagesPart(b)); break;
                case "actions": Add(Buttons(b["items"] as JsonArray)); break;
            }
        }
        Finish();
        _backButton.Visible = _back.Count > 0;
    }

    private static string When(string? iso) =>
        DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? Store.I.Date(Fmt.Iso(d.ToLocalTime())) + " " + d.ToLocalTime().ToString("HH:mm") : "";

    private static Label Wrapped(string text, Color color) => new() { Text = text, ForeColor = color, AutoSize = false, Height = Math.Max(24, 20 * (1 + text.Length / 140)), Padding = new Padding(2, 2, 2, 2) };

    private static Control Note(string text, string tone)
    {
        var (back, fore) = tone switch
        {
            "success" => (Color.FromArgb(225, 243, 233), Ui.Green),
            "danger" => (Color.FromArgb(253, 236, 234), Ui.Red),
            "warning" => (Color.FromArgb(253, 244, 225), Color.FromArgb(146, 94, 0)),
            "empty" => (Color.White, Ui.Muted),
            _ => (Color.FromArgb(232, 240, 250), Color.FromArgb(30, 78, 140)),
        };
        return new Label { Text = text, BackColor = back, ForeColor = fore, AutoSize = false, Height = Math.Max(36, 22 * (1 + text.Length / 130)), Padding = new Padding(12, 9, 12, 6), TextAlign = tone == "empty" ? ContentAlignment.MiddleCenter : ContentAlignment.TopLeft };
    }

    private Control HeaderPart(JsonObject b)
    {
        var p = new Panel { Height = 64, BackColor = Ui.Paper };
        var actions = Buttons(b["actions"] as JsonArray);
        actions.Dock = L.Rtl ? DockStyle.Left : DockStyle.Right;
        actions.AutoSize = true;
        var text = new Panel { Dock = DockStyle.Fill };
        text.Controls.Add(new Label { Text = b["sub"]?.ToString() ?? "", Dock = DockStyle.Top, Height = 22, ForeColor = Ui.Muted });
        text.Controls.Add(new Label { Text = b["title"]?.ToString() ?? "", Dock = DockStyle.Top, Height = 38, Font = Ui.Big, ForeColor = Ui.Ink });
        p.Controls.Add(text);
        p.Controls.Add(actions);
        return p;
    }

    private FlowLayoutPanel Buttons(JsonArray? items)
    {
        var f = new FlowLayoutPanel { Height = 40, WrapContents = false, FlowDirection = L.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Padding = new Padding(0, 6, 0, 0), AutoSize = true };
        foreach (var n in items ?? new JsonArray())
        {
            if (n is not JsonObject a) continue;
            f.Controls.Add(ActionButton(a));
        }
        return f;
    }

    private Button ActionButton(JsonObject a, bool small = false)
    {
        var kind = a["kind"]?.ToString() ?? "link";
        var label = a["label"]?.ToString() ?? "";
        var (back, fore) = kind switch
        {
            "add" => (Ui.Green, Color.White),
            "edit" => (Color.FromArgb(253, 244, 225), Color.FromArgb(146, 94, 0)),
            "delete" or "cancel" => (Color.FromArgb(253, 236, 234), Ui.Red),
            "whatsapp" => (Color.FromArgb(37, 211, 102), Color.White),
            "receipt" or "print" => (Color.FromArgb(225, 243, 240), Color.FromArgb(19, 111, 99)),
            _ => (Color.White, Ui.Ink),
        };
        var icon = kind switch { "edit" => "✎ ", "delete" => "🗑 ", "cancel" => "⊘ ", "add" => "+ ", "whatsapp" => "✆ ", "receipt" or "print" => "🖶 ", "view" => "👁 ", _ => "" };
        var b = new Button { Text = icon + label, AutoSize = true, Height = small ? 28 : 32, Margin = new Padding(3, 0, 3, 0), FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Tag = a };
        b.FlatAppearance.BorderColor = kind == "link" ? Ui.Line : back;
        b.Click += async (_, _) => await Act(a);
        return b;
    }

    private async Task Act(JsonObject a)
    {
        if (a["post"]?.GetValue<bool>() == true) await Post(a);
        else if (a["url"]?.ToString() is { } u) Go(u, a["label"]?.ToString(), a["file"]?.GetValue<bool>() == true);
    }

    private Control Kpis(JsonObject b)
    {
        var items = b["items"]!.AsArray();
        var t = new TableLayoutPanel { Height = 104, ColumnCount = Math.Max(1, items.Count), BackColor = Ui.Paper };
        for (var i = 0; i < items.Count; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / items.Count));
        foreach (var n in items)
        {
            if (n is not JsonObject k) continue;
            var color = k["tone"]?.ToString() == "out" ? Ui.Red : k["tone"]?.ToString() == "in" ? Ui.Green : Ui.Ink;
            var card = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            card.Controls.Add(new Label { Text = k["note"]?.ToString() ?? "", Dock = DockStyle.Top, Height = 22, ForeColor = Ui.Muted, Font = Ui.Small, Padding = new Padding(10, 2, 10, 0) });
            card.Controls.Add(new Label { Text = k["value"]?.ToString() ?? "", Dock = DockStyle.Top, Height = 34, ForeColor = color, Font = new Font(Ui.Font.FontFamily, 15f, FontStyle.Bold), Padding = new Padding(10, 2, 10, 0), RightToLeft = RightToLeft.No, TextAlign = L.Rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft });
            card.Controls.Add(new Label { Text = k["label"]?.ToString() ?? "", Dock = DockStyle.Top, Height = 28, ForeColor = Ui.Muted, Padding = new Padding(10, 8, 10, 0) });
            if (k["url"]?.ToString() is { Length: > 0 } url)
            {
                card.Cursor = Cursors.Hand;
                void Click(object? _, EventArgs __) => Go(url, k["label"]?.ToString());
                card.Click += Click;
                foreach (Control c in card.Controls) { c.Click += Click; c.Cursor = Cursors.Hand; }
            }
            t.Controls.Add(card);
        }
        return t;
    }

    private Control Filters(JsonObject b)
    {
        var bar = new FlowLayoutPanel { AutoSize = false, Height = 64, WrapContents = true, FlowDirection = L.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, BackColor = Color.White, Padding = new Padding(8, 6, 8, 6) };
        var form = new FormFields(b, compact: true);
        foreach (var c in form.Parts) bar.Controls.Add(c);
        var show = new Button { Text = L.T("show"), AutoSize = true, Height = 30, Margin = new Padding(6, 18, 3, 0), BackColor = Ui.Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        void Apply() => Go(Pages.WithQuery(b["action"]?.ToString() is { Length: > 0 } a ? a : _path, form.Values().Where(v => v.Key != "page")));
        show.Click += (_, _) => Apply();
        form.Submit = Apply;
        bar.Controls.Add(show);
        // as many lines as the boxes need
        bar.Layout += (_, _) =>
        {
            var bottom = bar.Controls.Cast<Control>().Select(c => c.Bottom).DefaultIfEmpty(0).Max();
            if (bar.Height != bottom + 10) bar.Height = bottom + 10;
        };
        return bar;
    }

    private Control InlineForm(JsonObject b)
    {
        var panel = new Panel { BackColor = Color.White, Padding = new Padding(14, 10, 14, 10) };
        var form = new FormFields(b, compact: false);
        var layout = form.Layout();
        layout.Dock = DockStyle.Top;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, FlowDirection = L.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Padding = new Padding(0, 8, 0, 0) };
        foreach (var label in form.ButtonLabels())
        {
            var (text, name, value) = label;
            var save = new Button { Text = text, AutoSize = true, Height = 32, BackColor = Ui.Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Margin = new Padding(3, 0, 3, 0) };
            save.Click += async (_, _) =>
            {
                var values = form.Values();
                if (name != null) values.Add(new(name, value ?? ""));
                save.Enabled = false;
                try { Answer(await Pages.Open(form.Action(_path), form.Method, values, _path, form.Files())); }
                catch (ApiException e) { Ui.Error(FindForm(), e.Offline ? L.T("save_needs_internet") : e.Message); }
                finally { if (!save.IsDisposed) save.Enabled = true; }
            };
            buttons.Controls.Add(save);
        }
        panel.Controls.Add(buttons);
        panel.Controls.Add(layout);
        panel.Height = layout.PreferredSize.Height + 70;
        return panel;
    }

    private Control PagesPart(JsonObject b)
    {
        var f = new FlowLayoutPanel { Height = 40, FlowDirection = L.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        foreach (var (key, text) in new[] { ("prev", L.T("previous")), ("next", L.T("next")) })
        {
            var url = b[key]?.ToString();
            var btn = new Button { Text = text, AutoSize = true, Height = 30, Enabled = url != null };
            if (url != null) btn.Click += (_, _) => { _path = url; Reload(); };
            f.Controls.Add(btn);
        }
        f.Controls.Add(new Label { Text = b["text"]?.ToString() ?? "", AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(10, 8, 0, 0) });
        return f;
    }

    // ------------------------------------------------------------------ tables

    private Control Table(JsonObject b)
    {
        var head = b["head"]?.AsArray().Select(h => h?.ToString() ?? "").ToList() ?? [];
        var rows = b["rows"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var foot = b["foot"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var num = b["num"]?.AsArray().Select(n => n?.GetValue<bool>() == true).ToList() ?? [];
        var width = Math.Max(head.Count, rows.Concat(foot).Select(r => r["cells"]?.AsArray().Count ?? 0).DefaultIfEmpty(0).Max());
        var hasActions = rows.Any(r => r["actions"]?.AsArray().Count > 0);

        var grid = Ui.Grid();
        grid.Dock = DockStyle.Fill;
        grid.ColumnHeadersVisible = head.Count > 0;
        for (var i = 0; i < width; i++)
        {
            var isNum = i < num.Count && num[i];
            var c = Ui.Col("c" + i, i < head.Count ? head[i] : "", isNum ? 130 : 150, isNum);
            grid.Columns.Add(c);
        }
        void AddRow(JsonObject r, bool bold)
        {
            var cells = r["cells"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
            var values = new object[width];
            for (var i = 0; i < width; i++) values[i] = "";
            var col = 0;
            foreach (var cell in cells)
            {
                if (col >= width) break;
                values[col] = cell["text"]?.ToString() ?? "";
                col += Math.Max(1, J.Int(cell["span"]) ?? 1);
            }
            var at = grid.Rows.Add(values);
            var row = grid.Rows[at];
            row.Tag = r;
            col = 0;
            foreach (var cell in cells)
            {
                if (col >= width) break;
                var c = row.Cells[col];
                if (cell["tone"]?.ToString() == "out") c.Style.ForeColor = Ui.Red;
                if (cell["tone"]?.ToString() == "in") c.Style.ForeColor = Ui.Green;
                if (cell["url"] != null) { c.Style.ForeColor = Color.FromArgb(30, 78, 140); c.Style.Font = new Font(Ui.Font, FontStyle.Underline); c.Tag = cell["url"]!.ToString(); }
                col += Math.Max(1, J.Int(cell["span"]) ?? 1);
            }
            if (bold || r["bold"]?.GetValue<bool>() == true) row.DefaultCellStyle.Font = Ui.Bold;
            if (bold) row.DefaultCellStyle.BackColor = Color.FromArgb(246, 243, 236);
        }
        foreach (var r in rows) AddRow(r, false);
        foreach (var r in foot) AddRow(r, true);

        // the buttons of the selected row, above the table: Edit, Delete, Receipt …, as on each line of the website
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = hasActions ? 40 : 0, FlowDirection = L.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Padding = new Padding(4, 6, 4, 0), BackColor = Color.White, WrapContents = false };
        var menu = new ContextMenuStrip();
        void ShowRow()
        {
            foreach (var c in bar.Controls.Cast<Control>().ToList()) { bar.Controls.Remove(c); c.Dispose(); }
            menu.Items.Clear();
            if (grid.CurrentRow?.Tag is not JsonObject r) return;
            foreach (var a in r["actions"]?.AsArray().OfType<JsonObject>() ?? [])
            {
                bar.Controls.Add(ActionButton(a, small: true));
                var item = new ToolStripMenuItem(a["label"]?.ToString() ?? "");
                item.Click += async (_, _) => await Act(a);
                if (a["kind"]?.ToString() is "delete" or "cancel") item.ForeColor = Ui.Red;
                menu.Items.Add(item);
            }
        }
        grid.SelectionChanged += (_, _) => ShowRow();
        grid.CellMouseDown += (_, e) => { if (e.Button == MouseButtons.Right && e.RowIndex >= 0) grid.CurrentCell = grid.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)]; };
        grid.ContextMenuStrip = hasActions ? menu : null;
        grid.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Tag is string url) Go(url);
        };
        JsonObject? Pick(JsonObject r, params string[] kinds) => r["actions"]?.AsArray().OfType<JsonObject>().FirstOrDefault(a => kinds.Contains(a["kind"]?.ToString()));
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || grid.Rows[e.RowIndex].Tag is not JsonObject r) return;
            if (Pick(r, "view", "edit", "link", "receipt") is { } a) await Act(a);
            else if (r["cells"]?.AsArray().OfType<JsonObject>().FirstOrDefault(c => c["url"] != null)?["url"]?.ToString() is { } u) Go(u);
        };
        grid.KeyDown += async (_, e) =>
        {
            if (grid.CurrentRow?.Tag is not JsonObject r) return;
            if (e.KeyCode == Keys.Delete && Pick(r, "delete", "cancel") is { } del) { e.SuppressKeyPress = true; await Act(del); }
            if (e.KeyCode == Keys.F2 && Pick(r, "edit") is { } edit) { e.SuppressKeyPress = true; await Act(edit); }
            if (e.KeyCode == Keys.Enter && Pick(r, "view", "edit", "link", "receipt") is { } open) { e.SuppressKeyPress = true; await Act(open); }
        };
        _tables.Add(grid);

        var box = new Panel { BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        box.Controls.Add(grid);
        box.Controls.Add(bar);
        grid.Tag = box;
        Fit(grid);
        if (grid.Rows.Count > 0) grid.CurrentCell = grid.Rows[0].Cells[0];
        // the first row is chosen before its buttons can show: shown once more when the table is on screen
        grid.HandleCreated += (_, _) => ShowRow();
        ShowRow();
        return box;
    }

    /// <summary>A table as tall as its rows (up to about 22 rows; more scroll inside it).</summary>
    private static void Fit(DataGridView grid)
    {
        if (grid.Tag is not Panel box) return;
        var rows = Math.Min(grid.Rows.Count, 22);
        var h = (grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0) + rows * (grid.RowTemplate.Height + 1) + 4;
        if (grid.Rows.Count == 0) h += 30;
        var bar = box.Controls.OfType<FlowLayoutPanel>().FirstOrDefault()?.Height ?? 0;
        box.Height = h + bar + 4;
    }
}

/// <summary>The boxes of a form of the website as controls: text, amounts, dates, lists, ticks, files; with the mistakes beside them.</summary>
public sealed class FormFields
{
    private readonly JsonObject _form;
    private readonly List<(JsonObject field, Control? box)> _boxes = [];
    private readonly Dictionary<string, (string name, string data)> _files = [];
    public List<Control> Parts { get; } = [];
    public Action? Submit { get; set; }

    public FormFields(JsonObject form, bool compact)
    {
        _form = form;
        foreach (var n in form["fields"]?.AsArray() ?? new JsonArray())
        {
            if (n is not JsonObject f) continue;
            var type = f["type"]?.ToString() ?? "text";
            if (type == "hidden") { _boxes.Add((f, null)); continue; }
            var box = Box(f, type);
            _boxes.Add((f, box));
            var label = f["label"]?.ToString()?.TrimEnd('*', ' ') ?? "";
            if (f["required"]?.GetValue<bool>() == true && !compact) label += " *";
            var wrap = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(4, 0, 4, 0) };
            if (type != "checkbox") wrap.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 2, 0, 2), Font = compact ? Ui.Small : Ui.Font });
            wrap.Controls.Add(box);
            if (f["error"]?.ToString() is { Length: > 0 } err) wrap.Controls.Add(new Label { Text = err, AutoSize = true, ForeColor = Ui.Red, MaximumSize = new Size(420, 0) });
            if (!compact && f["help"]?.ToString() is { Length: > 0 } help) wrap.Controls.Add(new Label { Text = help, AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Small, MaximumSize = new Size(420, 0) });
            Parts.Add(wrap);
            if (compact) box.Width = type is "select" ? 170 : type is "date" ? 110 : type is "decimal" or "number" ? 100 : 170;
        }
    }

    public string Method => _form["method"]?.ToString() ?? "POST";

    public string Action(string fallback) => _form["action"]?.ToString() is { Length: > 0 } a ? a : fallback;

    public IEnumerable<(string text, string? name, string? value)> ButtonLabels()
    {
        var b = _form["buttons"]?.AsArray().OfType<JsonObject>().Select(x => (x["label"]?.ToString() ?? L.T("save"), x["name"]?.ToString(), x["value"]?.ToString())).ToList() ?? [];
        return b.Count > 0 ? b : [(L.T("save"), null, null)];
    }

    /// <summary>The boxes in rows of two, as the form on the website.</summary>
    public TableLayoutPanel Layout()
    {
        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        foreach (var p in Parts)
        {
            p.Dock = DockStyle.Fill;
            p.Margin = new Padding(4, 4, 12, 8);
            var wide = p.Controls.OfType<Control>().Any(c => c is TextBox { Multiline: true } || c is CheckedListBox);
            t.Controls.Add(p);
            if (wide) t.SetColumnSpan(p, 2);
            foreach (Control c in p.Controls) if (c is TextBox or ComboBox or CheckedListBox) c.Width = wide ? 760 : 360;
        }
        return t;
    }

    private Control Box(JsonObject f, string type)
    {
        var value = f["value"]?.ToString() ?? "";
        var ro = f["readonly"]?.GetValue<bool>() == true;
        switch (type)
        {
            case "select" when f["multiple"]?.GetValue<bool>() == true:
            {
                var list = new CheckedListBox { Height = 110, CheckOnClick = true, Enabled = !ro };
                foreach (var o in f["options"]?.AsArray().OfType<JsonArray>() ?? []) list.Items.Add(new Option(o[0]?.ToString() ?? "", o[1]?.ToString() ?? ""));
                return list;
            }
            case "select":
            case "radio":
            {
                var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Enabled = !ro, Height = 30 };
                foreach (var o in f["options"]?.AsArray().OfType<JsonArray>() ?? []) c.Items.Add(new Option(o[0]?.ToString() ?? "", o[1]?.ToString() ?? ""));
                c.SelectedItem = c.Items.Cast<Option>().FirstOrDefault(o => o.Value == value) ?? (c.Items.Count > 0 && type == "select" ? c.Items[0] : null);
                if (c.Items.Count > 12) { c.DropDownStyle = ComboBoxStyle.DropDown; c.AutoCompleteMode = AutoCompleteMode.SuggestAppend; c.AutoCompleteSource = AutoCompleteSource.ListItems; }
                c.SelectionChangeCommitted += (_, _) => { if (_form["t"]?.ToString() == "filters") Submit?.Invoke(); };
                return c;
            }
            case "checkbox":
                return new CheckBox { Text = f["label"]?.ToString() ?? "", Checked = f["checked"]?.GetValue<bool>() == true, AutoSize = true, Enabled = !ro };
            case "textarea":
                return new TextBox { Multiline = true, Height = 70, Text = value, ReadOnly = ro, ScrollBars = ScrollBars.Vertical };
            case "file":
            {
                var b = new Button { Text = L.T("choose_file"), AutoSize = true, Height = 30, Enabled = !ro };
                var name = f["name"]!.ToString();
                b.Click += (_, _) =>
                {
                    using var dlg = new OpenFileDialog();
                    if (dlg.ShowDialog() != DialogResult.OK) return;
                    _files[name] = (Path.GetFileName(dlg.FileName), Convert.ToBase64String(File.ReadAllBytes(dlg.FileName)));
                    b.Text = "✔ " + Path.GetFileName(dlg.FileName);
                };
                return b;
            }
            default:
            {
                var box = new TextBox { Text = value, ReadOnly = ro, UseSystemPasswordChar = type == "password", PlaceholderText = f["placeholder"]?.ToString() ?? "" };
                if (type is "decimal" or "number" or "date" or "email" or "tel" or "url" || f["calendar"] != null) { box.RightToLeft = RightToLeft.No; box.TextAlign = HorizontalAlignment.Left; }
                if (type == "date" && box.PlaceholderText.Length == 0) box.PlaceholderText = f["calendar"]?.ToString() == "shamsi" ? "1405/09/16" : "2026-12-07";
                box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && _form["t"]?.ToString() == "filters") { e.SuppressKeyPress = true; Submit?.Invoke(); } };
                return box;
            }
        }
    }

    /// <summary>The form as a browser sends it, in the order of its boxes.</summary>
    public List<KeyValuePair<string, string>> Values()
    {
        var outList = new List<KeyValuePair<string, string>>();
        foreach (var (f, box) in _boxes)
        {
            var name = f["name"]!.ToString();
            switch (box)
            {
                case null: outList.Add(new(name, f["value"]?.ToString() ?? "")); break;
                case CheckBox c: if (c.Checked) outList.Add(new(name, f["value"]?.ToString() ?? "1")); break;
                case CheckedListBox l:
                    var many = name.EndsWith("[]") ? name : name + "[]";
                    foreach (Option o in l.CheckedItems) outList.Add(new(many, o.Value));
                    break;
                case ComboBox c:
                    var chosen = c.SelectedItem as Option ?? c.Items.Cast<Option>().FirstOrDefault(o => o.Text == c.Text);
                    if (chosen != null || f["type"]?.ToString() != "radio") outList.Add(new(name, chosen?.Value ?? ""));
                    break;
                case TextBox t: outList.Add(new(name, t.Text)); break;
            }
        }
        return outList;
    }

    public JsonObject? Files()
    {
        if (_files.Count == 0) return null;
        var o = new JsonObject();
        foreach (var (k, (name, data)) in _files) o[k] = new JsonObject { ["name"] = name, ["data"] = data };
        return o;
    }

    private sealed record Option(string Value, string Text)
    {
        public override string ToString() => Text;
    }
}

/// <summary>Add or Edit of a page of the website in a window: saved, it closes and the list behind it is read again.</summary>
public sealed class FormDialog : Form
{
    private readonly string _url;
    private readonly Panel _body = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18, 12, 18, 8), BackColor = Color.White };
    private readonly FlowLayoutPanel _buttons = new() { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(12, 10, 12, 10), BackColor = Ui.Paper };
    private readonly Label _problem = new() { Dock = DockStyle.Top, AutoSize = false, Height = 0, ForeColor = Ui.Red, Padding = new Padding(18, 6, 18, 4), BackColor = Color.FromArgb(253, 236, 234) };
    private FormFields? _form;

    /// <summary>What the server answered after saving: the page it led to.</summary>
    public JsonObject? Result { get; private set; }

    public FormDialog(string url, string title)
    {
        _url = url;
        Ui.Apply(this);
        Text = title;
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Size = new Size(860, 640);
        MinimumSize = new Size(600, 400);
        BackColor = Color.White;
        _buttons.FlowDirection = L.Rtl ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        Controls.Add(_body);
        Controls.Add(_problem);
        Controls.Add(_buttons);
        _body.Controls.Add(new Label { Text = L.T("loading"), AutoSize = true, ForeColor = Ui.Muted });
        Shown += async (_, _) => await LoadPage(url);
    }

    private async Task LoadPage(string url)
    {
        try { Fill(await Pages.Open(url)); }
        catch (ApiException e) { Problem(e.Offline ? L.T("save_needs_internet") : e.Message); }
    }

    private void Problem(string text)
    {
        _problem.Text = text;
        _problem.Height = text.Length == 0 ? 0 : 34;
    }

    private void Fill(JsonObject page)
    {
        var form = page["blocks"]?.AsArray().OfType<JsonObject>().FirstOrDefault(b => b["t"]?.ToString() == "form");
        if (page["title"]?.ToString() is { Length: > 0 } t) Text = t;
        foreach (var c in _body.Controls.Cast<Control>().ToList()) { _body.Controls.Remove(c); c.Dispose(); }
        foreach (var c in _buttons.Controls.Cast<Control>().ToList()) { _buttons.Controls.Remove(c); c.Dispose(); }
        var errors = page["messages"]?.AsArray().OfType<JsonObject>().Where(m => m["tone"]?.ToString() is "danger" or "warning").Select(m => m["text"]?.ToString()).ToList() ?? [];
        Problem(string.Join("  ·  ", errors));
        var cancel = new Button { Text = L.T("cancel"), AutoSize = true, MinimumSize = new Size(100, 34), DialogResult = DialogResult.Cancel };
        CancelButton = cancel;
        if (form == null)
        {
            _body.Controls.Add(new Label { Text = page["blocks"]?.AsArray().OfType<JsonObject>().FirstOrDefault(b => b["t"]?.ToString() == "note")?["text"]?.ToString() ?? L.T("nothing_yet"), Dock = DockStyle.Top, ForeColor = Ui.Muted, Height = 60 });
            _buttons.Controls.Add(cancel);
            return;
        }
        _form = new FormFields(form, compact: false);
        var layout = _form.Layout();
        layout.Dock = DockStyle.Top;
        _body.Controls.Add(layout);
        // as tall as its boxes, within the screen
        var screen = Screen.FromControl(this).WorkingArea.Height;
        Height = Math.Clamp(layout.PreferredSize.Height + _buttons.Height + _problem.Height + 90, 300, Math.Max(400, screen - 80));
        foreach (var (text, name, value) in _form.ButtonLabels())
        {
            var save = new Button { Text = text, AutoSize = true, MinimumSize = new Size(130, 34), BackColor = Ui.Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            save.Click += async (_, _) => await Save(form, name, value, save);
            _buttons.Controls.Add(save);
            AcceptButton ??= save;
        }
        _buttons.Controls.Add(cancel);
        var first = layout.Controls.OfType<FlowLayoutPanel>().SelectMany(p => p.Controls.Cast<Control>()).FirstOrDefault(c => c is TextBox or ComboBox);
        first?.Focus();
    }

    private async Task Save(JsonObject form, string? name, string? value, Button button)
    {
        if (_form == null) return;
        var values = _form.Values();
        if (name != null) values.Add(new(name, value ?? ""));
        button.Enabled = false;
        UseWaitCursor = true;
        try
        {
            var r = await Pages.Open(_form.Action(_url), _form.Method, values, _url, _form.Files());
            var again = r["kind"]?.ToString() == "page" ? r["blocks"]?.AsArray().OfType<JsonObject>().FirstOrDefault(b => b["t"]?.ToString() == "form") : null;
            var mistakes = again?["fields"]?.AsArray().OfType<JsonObject>().Any(f => f["error"] != null) == true;
            var refused = r["messages"]?.AsArray().OfType<JsonObject>().Any(m => m["tone"]?.ToString() == "danger") == true;
            var saved = r["messages"]?.AsArray().OfType<JsonObject>().Any(m => m["tone"]?.ToString() == "success") == true;
            if ((mistakes || refused) && !saved)
            {
                Fill(r);
                System.Media.SystemSounds.Beep.Play();
                return;
            }
            Result = r;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (ApiException e) { Problem(e.Offline ? L.T("save_needs_internet") : e.Message); }
        finally
        {
            UseWaitCursor = false;
            if (!button.IsDisposed) button.Enabled = true;
        }
    }
}
