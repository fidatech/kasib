using System.Text.Json.Nodes;
using Kasib.Data;

namespace Kasib.Desktop;

/// <summary>A document in a tab of the main window: a bar of filters, a grid, a line of totals.</summary>
public abstract class View : UserControl
{
    protected readonly FlowLayoutPanel Bar = new() { Dock = DockStyle.Top, Height = 46, Padding = new Padding(8, 8, 8, 4), WrapContents = false, BackColor = Ui.Paper };
    protected readonly DataGridView Grid = Ui.Grid();
    protected readonly Label Foot = new() { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(10, 6, 10, 4), BackColor = Ui.Paper, ForeColor = Ui.Ink };
    protected readonly TextBox Search = new() { Width = 220, PlaceholderText = "" };
    private readonly System.Windows.Forms.Timer _typing = new() { Interval = 300 };

    public abstract string Title { get; }
    public virtual string Key => GetType().Name;
    public MainForm Main => (MainForm)FindForm()!;

    protected View()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Ui.Apply(this);
        Search.PlaceholderText = L.T("search");
        _typing.Tick += (_, _) => { _typing.Stop(); Reload(); };
        Search.TextChanged += (_, _) => { _typing.Stop(); _typing.Start(); };
        Grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Open(Grid.Rows[e.RowIndex]); };
        Grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && Grid.CurrentRow != null) { Open(Grid.CurrentRow); e.SuppressKeyPress = true; } };
        Controls.Add(Grid);
        Controls.Add(Foot);
        Controls.Add(Bar);
    }

    public abstract void Reload();
    protected virtual void Open(DataGridViewRow row) { }
    public virtual void Print() => Ui.Print(Grid, Title, FindForm()!);
    public void Export() => Ui.ExportCsv(Grid, Title, FindForm()!);
    public void FocusSearch() { if (Search.Parent != null) { Search.Focus(); Search.SelectAll(); } }

    protected Button Btn(string text, Action click, bool primary = false)
    {
        var b = new Button { Text = text, AutoSize = true, Height = 30, Margin = new Padding(3, 0, 3, 0) };
        if (primary) { b.BackColor = Ui.Green; b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat; }
        b.Click += (_, _) => click();
        Bar.Controls.Add(b);
        return b;
    }

    protected Label Caption(string text)
    {
        var l = new Label { Text = text, AutoSize = true, Margin = new Padding(8, 6, 2, 0), ForeColor = Ui.Muted };
        Bar.Controls.Add(l);
        return l;
    }

    /// <summary>Keep the row the user was on while the grid is filled again after a sync.</summary>
    protected void Refill(Action fill)
    {
        var key = Grid.CurrentRow?.Tag;
        var first = Grid.FirstDisplayedScrollingRowIndex;
        Grid.SuspendLayout();
        Grid.Rows.Clear();
        fill();
        Grid.ResumeLayout();
        if (key != null)
        {
            foreach (DataGridViewRow r in Grid.Rows)
                if (Equals(r.Tag, key)) { Grid.CurrentCell = r.Cells.Cast<DataGridViewCell>().First(c => c.Visible); break; }
        }
        if (first >= 0 && first < Grid.Rows.Count) Grid.FirstDisplayedScrollingRowIndex = first;
    }
}

// ================================================================== dashboard

public sealed class DashboardView : View
{
    private readonly TableLayoutPanel _tiles = new() { Dock = DockStyle.Top, Height = 190, ColumnCount = 5, Padding = new Padding(8) };
    private readonly Label _alert = new() { Dock = DockStyle.Top, Height = 0, BackColor = Color.FromArgb(253, 236, 234), ForeColor = Ui.Red, Padding = new Padding(12, 8, 12, 8), Cursor = Cursors.Hand };
    private readonly Label _latest = new() { Dock = DockStyle.Top, Height = 34, Padding = new Padding(10, 8, 10, 4), Font = Ui.Title };

    public override string Title => L.T("dashboard");

    public DashboardView()
    {
        Bar.Visible = false;
        for (var i = 0; i < 5; i++) _tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        _latest.Text = L.T("recent");
        Controls.Add(_latest);
        Controls.Add(_tiles);
        Controls.Add(_alert);
        Controls.SetChildIndex(Grid, 0);
        _alert.Click += (_, _) => { if (Store.I.Conflicts.Count > 0) new ConflictsDialog().ShowDialog(FindForm()); else Main.OpenView(new DaybookView()); };
        Grid.Columns.Add(Ui.Col("date", L.T("col_date"), 70));
        Grid.Columns.Add(Ui.Col("number", L.T("col_number"), 70));
        Grid.Columns.Add(Ui.Col("kind", L.T("kind"), 80));
        Grid.Columns.Add(Ui.Col("party", L.T("col_party"), 160));
        Grid.Columns.Add(Ui.Col("amount", L.T("col_amount"), 100, true));
        Grid.Columns.Add(Ui.Col("status", L.T("status"), 80));
    }

    private static Panel Tile(string title, Color color, Dictionary<int, long> values, Action? click = null)
    {
        var p = new Panel { Dock = DockStyle.Fill, Margin = new Padding(6), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Cursor = click == null ? Cursors.Default : Cursors.Hand };
        var bar = new Panel { Dock = DockStyle.Top, Height = 5, BackColor = color };
        var head = new Label { Text = title, Dock = DockStyle.Top, Height = 30, ForeColor = Ui.Muted, Padding = new Padding(10, 8, 10, 0) };
        var body = new Label
        {
            Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 4), ForeColor = color, RightToLeft = RightToLeft.No,
            Font = new Font("Segoe UI", values.Count > 2 ? 11.5f : 15f, FontStyle.Bold),
            Text = values.Count == 0 ? "0" : string.Join("\n", values.Select(kv => Ui.Money(kv.Value, kv.Key))),
            TextAlign = L.Rtl ? ContentAlignment.TopRight : ContentAlignment.TopLeft,
        };
        p.Controls.Add(body);
        p.Controls.Add(head);
        p.Controls.Add(bar);
        if (click != null) foreach (Control c in new Control[] { p, head, body }) c.Click += (_, _) => click();
        return p;
    }

    public override void Reload()
    {
        var s = Store.I;
        var money = new Dictionary<int, long>();
        foreach (var m in s.MoneyAccounts()) money[m.CurrencyId] = money.GetValueOrDefault(m.CurrencyId) + m.Cents;
        var owed = new Dictionary<int, long>();
        var owing = new Dictionary<int, long>();
        foreach (var p in s.Parties("party"))
            foreach (var (c, v) in p.Balances)
            {
                if (v > 0) owed[c] = owed.GetValueOrDefault(c) + v;
                if (v < 0) owing[c] = owing.GetValueOrDefault(c) - v;
            }
        var inToday = new Dictionary<int, long>();
        var outToday = new Dictionary<int, long>();
        foreach (var p in s.Papers(Fmt.Today(), Fmt.Today(), limit: 5000))
        {
            if (p.L("cancelled") == 1) continue;
            var c = p.I("currency_id");
            if (p.S("kind") is "money_in" or "income") inToday[c] = inToday.GetValueOrDefault(c) + p.L("amount");
            if (p.S("kind") is "money_out" or "expense") outToday[c] = outToday.GetValueOrDefault(c) + p.L("amount");
        }
        foreach (var k in money.Where(kv => kv.Value == 0).Select(kv => kv.Key).ToList()) money.Remove(k);

        _tiles.SuspendLayout();
        _tiles.Controls.Clear();
        _tiles.Controls.Add(Tile(L.T("money_held"), Ui.Green, money, () => Main.OpenView(new MoneyReportView())));
        _tiles.Controls.Add(Tile(L.T("they_owe"), Color.FromArgb(43, 108, 176), owed, () => Main.OpenView(new BalancesReportView(true))));
        _tiles.Controls.Add(Tile(L.T("you_owe"), Ui.Red, owing, () => Main.OpenView(new BalancesReportView(false))));
        _tiles.Controls.Add(Tile(L.T("today_in"), Ui.Green, inToday));
        _tiles.Controls.Add(Tile(L.T("today_out"), Ui.Red, outToday));
        _tiles.ResumeLayout();

        var rejected = s.Rejected().Count;
        _alert.Text = rejected > 0 ? $"⚠  {L.T("rejected_title")} ({rejected}) — {L.T("rejected_help")}" : s.Conflicts.Count > 0 ? $"⚠  {L.T("conflicts")} ({s.Conflicts.Count})" : "";
        _alert.Height = _alert.Text.Length > 0 ? 36 : 0;

        Refill(() =>
        {
            foreach (var p in s.Papers(limit: 40)) DaybookView.AddPaperRow(Grid, p, compact: true);
        });
        Foot.Text = $"{s.BusinessName}   ·   {s.BranchName}   ·   {Fmt.LongDate(Fmt.Today(), s.Shamsi, L.Rtl)}";
    }

    protected override void Open(DataGridViewRow row)
    {
        if (row.Tag is string key) new PaperDialog(key).ShowDialog(FindForm());
    }
}

// ================================================================== accounts

public sealed class AccountsView : View
{
    private readonly ComboBox _group = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly CheckBox _all = new() { Text = L.T("switched_off"), AutoSize = true, Margin = new Padding(8, 6, 3, 0) };
    private List<Currency> _cols = [];

    public override string Title => L.T("accounts");

    public AccountsView()
    {
        var s = Store.I;
        Bar.Controls.Add(Search);
        _group.Items.Add(L.T("any"));
        foreach (var g in s.Groups.Where(g => g.IsActive && (s.Can("accounts", "view") || s.Can("group-" + g.Key, "view")))) _group.Items.Add(g);
        _group.SelectedIndex = 0;
        _group.SelectedIndexChanged += (_, _) => Reload();
        _all.CheckedChanged += (_, _) => Reload();
        Caption(L.T("group"));
        Bar.Controls.Add(_group);
        Bar.Controls.Add(_all);
        if (s.Groups.Any(s.MayGroup)) Btn(L.T("new_account"), NewAccount, primary: true);
        Btn(L.T("edit"), Edit);
        Btn(L.T("statement"), () => { if (Grid.CurrentRow != null) Open(Grid.CurrentRow); });
        if (s.Can("transactions"))
        {
            Btn(L.T("money_in"), () => Record("money_in"));
            Btn(L.T("money_out"), () => Record("money_out"));
        }
    }

    private string? CurrentKey => Grid.CurrentRow?.Tag as string;

    public void NewAccount()
    {
        if (!Ui.MayRecord(FindForm())) return;
        using var d = new PartyDialog(groupId: (_group.SelectedItem as Group)?.Id);
        d.ShowDialog(FindForm());
    }

    private void Edit()
    {
        if (CurrentKey is not { } key || Store.I.PartyByKey(key) is not { } p) { Ui.Info(FindForm(), L.T("select_row")); return; }
        if (!Ui.MayRecord(FindForm())) return;
        using var d = new PartyDialog(p);
        d.ShowDialog(FindForm());
    }

    private void Record(string kind)
    {
        if (!Ui.MayRecord(FindForm())) return;
        using var d = new MoneyDialog(kind, CurrentKey);
        d.ShowDialog(FindForm());
    }

    public override void Reload()
    {
        var s = Store.I;
        var groupId = (_group.SelectedItem as Group)?.Id;
        var rows = s.Parties(groupId: groupId, search: Search.Text, activeOnly: !_all.Checked)
            .Where(p => s.GroupOf(p.GroupId) is { } g && (s.Can("accounts", "view") || s.Can("group-" + g.Key, "view"))).ToList();
        // one column per currency that has a balance somewhere, the base currency first
        var used = rows.SelectMany(p => p.Balances.Keys).ToHashSet();
        used.Add(s.BaseCurrencyId);
        var cols = s.Currencies.Where(c => used.Contains(c.Id)).OrderByDescending(c => c.IsBase).ToList();
        if (!cols.Select(c => c.Id).SequenceEqual(_cols.Select(c => c.Id)) || Grid.Columns.Count == 0)
        {
            _cols = cols;
            Grid.Columns.Clear();
            Grid.Columns.Add(Ui.Col("name", L.T("col_name"), 200));
            Grid.Columns.Add(Ui.Col("group", L.T("col_group"), 90));
            Grid.Columns.Add(Ui.Col("phone", L.T("col_phone"), 100));
            foreach (var c in cols) Grid.Columns.Add(Ui.Col("c" + c.Id, L.T("balance_col", ("code", c.Code)), 110, true));
            Grid.Columns.Add(Ui.Col("state", L.T("status"), 80));
        }
        var totals = new Dictionary<int, long>();
        Refill(() =>
        {
            foreach (var p in rows)
            {
                var g = s.GroupOf(p.GroupId)!;
                var values = new List<object?> { p.Name, g.Name, p.Phone };
                foreach (var c in _cols)
                {
                    var v = p.Balances.GetValueOrDefault(c.Id);
                    values.Add(v == 0 ? "" : Fmt.Money(v));
                    if (!g.IsMoney) totals[c.Id] = totals.GetValueOrDefault(c.Id) + v;
                }
                values.Add(p.IsLocal ? L.T("status_pending") : p.IsActive ? "" : L.T("switched_off"));
                var i = Grid.Rows.Add(values.ToArray());
                var row = Grid.Rows[i];
                row.Tag = p.Key;
                foreach (var c in _cols) Ui.Colour(row.Cells["c" + c.Id], p.Balances.GetValueOrDefault(c.Id), !g.IsMoney);
                if (p.IsLocal) row.Cells["state"].Style.ForeColor = Ui.Amber;
            }
        });
        Foot.Text = L.T("rows_n", ("n", rows.Count)) + "     " + string.Join("     ", totals.Where(t => t.Value != 0).Select(t => $"{L.T("total")}: {Ui.Money(t.Value, t.Key)}"));
    }

    protected override void Open(DataGridViewRow row)
    {
        if (row.Tag is string key) Main.OpenView(new StatementView(key));
    }
}

// ================================================================== statement

public sealed class StatementView : View
{
    private string _key;
    private readonly ComboBox _currency = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly DateBox _from = new() { Width = 150 };
    private readonly DateBox _to = new() { Width = 150 };
    private readonly CheckBox _period = new() { Text = L.T("from_date"), AutoSize = true, Margin = new Padding(8, 6, 3, 0) };
    private readonly Label _head = new() { Dock = DockStyle.Top, Height = 64, Padding = new Padding(12, 8, 12, 4), BackColor = Color.White };
    private List<(int currencyId, int? accountId)> _tabs = [];
    private Party? _party;

    public StatementView(string key)
    {
        _key = key;
        _from.Iso = Fmt.Iso(DateTime.Today.AddMonths(-1));
        _from.Enabled = _to.Enabled = false;
        Caption(L.T("currency"));
        Bar.Controls.Add(_currency);
        Bar.Controls.Add(_period);
        Bar.Controls.Add(_from);
        Caption(L.T("to_date"));
        Bar.Controls.Add(_to);
        if (Store.I.Can("transactions"))
        {
            Btn(L.T("money_in"), () => Record("money_in"));
            Btn(L.T("money_out"), () => Record("money_out"));
        }
        Btn(L.T("edit"), () => { if (_party != null && Ui.MayRecord(FindForm())) { using var d = new PartyDialog(_party); d.ShowDialog(FindForm()); } });
        _currency.SelectedIndexChanged += (_, _) => Reload();
        _period.CheckedChanged += (_, _) => { _from.Enabled = _to.Enabled = _period.Checked; Reload(); };
        _from.ValueChanged += (_, _) => Reload();
        _to.ValueChanged += (_, _) => Reload();
        Controls.Add(_head);
        Controls.SetChildIndex(_head, 1);
        Grid.Columns.Add(Ui.Col("date", L.T("col_date"), 70));
        Grid.Columns.Add(Ui.Col("number", L.T("col_number"), 70));
        Grid.Columns.Add(Ui.Col("memo", L.T("col_note"), 220));
        Grid.Columns.Add(Ui.Col("debit", L.T("debit"), 90, true));
        Grid.Columns.Add(Ui.Col("credit", L.T("credit"), 90, true));
        Grid.Columns.Add(Ui.Col("balance", L.T("balance"), 100, true));
    }

    public override string Title => _party?.Name ?? L.T("statement");
    public override string Key => "statement:" + _key;

    private void Record(string kind)
    {
        if (!Ui.MayRecord(FindForm())) return;
        using var d = new MoneyDialog(kind, _key);
        d.ShowDialog(FindForm());
    }

    public override void Reload()
    {
        var s = Store.I;
        var p = s.PartyByKey(_key);
        if (p == null && _key.StartsWith("l:"))
        {
            var k = s.RefKey(new JsonObject { ["op"] = _key[2..] });
            if (k != _key) { _key = k; p = s.PartyByKey(k); }
        }
        if (p == null) return;
        _party = p;
        if (Parent is TabPage tab) tab.Text = p.Name + "   ";
        var g = s.GroupOf(p.GroupId);
        var tabs = s.StatementTabs(p);
        if (!tabs.SequenceEqual(_tabs))
        {
            var keep = _currency.SelectedIndex;
            _tabs = tabs;
            _currency.Items.Clear();
            foreach (var t in tabs) _currency.Items.Add(s.Code(t.currencyId));
            if (_currency.Items.Count > 0) _currency.SelectedIndex = keep >= 0 && keep < _currency.Items.Count ? keep : 0;
            return; // the change of the currency reloads
        }
        var (cid, aid) = _tabs.Count == 0 ? (s.BaseCurrencyId, (int?)null) : _tabs[Math.Max(0, _currency.SelectedIndex)];
        var lines = s.Statement(p, cid, aid, _period.Checked ? _from.Iso : null, _period.Checked ? _to.Iso : null);
        var money = g?.IsMoney == true;
        var bal = p.Balances.GetValueOrDefault(cid);
        _head.Text = $"{p.Name}\n{g?.Name}{(p.Phone.Length > 0 ? "  ·  " + p.Phone : "")}{(p.Address.Length > 0 ? "  ·  " + p.Address : "")}     —     {L.T("balance")}: {Ui.Money(Math.Abs(bal), cid)} {(money || bal == 0 ? "" : bal > 0 ? L.T("owes_you") : L.T("you_owe_him"))}";
        _head.Font = Ui.Bold;
        Refill(() =>
        {
            foreach (var l in lines)
            {
                var i = Grid.Rows.Add(l.Date.Length == 0 ? "" : s.Date(l.Date), l.Number ?? "", l.Memo, l.Debit > 0 ? Fmt.Money(l.Debit) : "", l.Credit > 0 ? Fmt.Money(l.Credit) : "", Fmt.Money(l.Balance));
                var row = Grid.Rows[i];
                if (l.Date.Length == 0 || l.Memo == L.T("opening")) row.DefaultCellStyle.Font = Ui.Bold;
                if (l.Pending) row.DefaultCellStyle.ForeColor = Ui.Amber;
                Ui.Colour(row.Cells["balance"], l.Balance, !money);
            }
        });
        if (Grid.Rows.Count > 0) Grid.FirstDisplayedScrollingRowIndex = Grid.Rows.Count - 1;
        var debit = lines.Sum(l => l.Debit);
        var credit = lines.Sum(l => l.Credit);
        Foot.Text = $"{L.T("debit")}: {Ui.Ltr(Fmt.Money(debit))}     {L.T("credit")}: {Ui.Ltr(Fmt.Money(credit))}     {L.T("balance")}: {Ui.Money(lines.LastOrDefault()?.Balance ?? 0, cid)}        {L.T("only_recent")}";
    }

    public override void Print() => Ui.Print(Grid, L.T("statement") + " — " + (_party?.Name ?? ""), FindForm()!, _head.Text.Replace("\n", "   ·   "));
}

// ================================================================== day book

public sealed class DaybookView : View
{
    private readonly DateBox _from = new() { Width = 150 };
    private readonly DateBox _to = new() { Width = 150 };
    private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private static readonly string[] Kinds = ["money_in", "money_out", "exchange", "transfer", "expense", "income", "sale", "purchase", "sale_return", "purchase_return"];

    public override string Title => L.T("daybook");

    public DaybookView()
    {
        _from.Iso = Fmt.Iso(DateTime.Today.AddDays(-7));
        Caption(L.T("from_date"));
        Bar.Controls.Add(_from);
        Caption(L.T("to_date"));
        Bar.Controls.Add(_to);
        _kind.Items.Add(L.T("any"));
        foreach (var k in Kinds.Where(k => Store.I.IsPro || !k.Contains("sale") && !k.Contains("purchase"))) _kind.Items.Add(new KindItem(k));
        _kind.SelectedIndex = 0;
        Caption(L.T("kind"));
        Bar.Controls.Add(_kind);
        Bar.Controls.Add(Search);
        Btn(L.T("open"), () => { if (Grid.CurrentRow != null) Open(Grid.CurrentRow); });
        _from.ValueChanged += (_, _) => Reload();
        _to.ValueChanged += (_, _) => Reload();
        _kind.SelectedIndexChanged += (_, _) => Reload();
        AddColumns(Grid);
    }

    private sealed record KindItem(string Kind)
    {
        public override string ToString() => L.T(Kind);
    }

    public static void AddColumns(DataGridView g)
    {
        g.Columns.Add(Ui.Col("date", L.T("col_date"), 70));
        g.Columns.Add(Ui.Col("number", L.T("col_number"), 75));
        g.Columns.Add(Ui.Col("kind", L.T("kind"), 80));
        g.Columns.Add(Ui.Col("party", L.T("col_party"), 160));
        g.Columns.Add(Ui.Col("note", L.T("col_note"), 160));
        g.Columns.Add(Ui.Col("amount", L.T("col_amount"), 100, true));
        g.Columns.Add(Ui.Col("money", L.T("col_money"), 120));
        g.Columns.Add(Ui.Col("by", L.T("col_by"), 70));
        g.Columns.Add(Ui.Col("status", L.T("status"), 80));
    }

    public static void AddPaperRow(DataGridView g, Row p, bool compact = false)
    {
        var s = Store.I;
        var kind = p.S("kind") ?? "";
        var who = p.S("party_key") is { } pk ? s.PartyName(pk)
            : kind is "transfer" or "exchange" ? s.AccountName(p.IN("account_id")) + " → " + s.AccountName(p.IN("other_account_id"))
            : kind is "expense" or "income" ? (p.S("extra") is { } x && JsonNode.Parse(x)?["category_id"] is { } cid ? s.Categories.FirstOrDefault(c => c.Id == J.Int(cid))?.Label ?? "" : "")
            : kind.Contains("sale") || kind.Contains("purchase") ? L.T("cash_customer") : "";
        var amount = Ui.Money(p.L("amount"), p.IN("currency_id")) + (kind == "exchange" && p.LN("other_amount") is long oa ? " → " + Ui.Money(oa, p.IN("other_currency_id")) : "");
        var status = p.L("cancelled") == 1 ? L.T("status_cancelled") : p.S("status") switch
        {
            "pending" or "sent" => L.T("status_pending"),
            "error" => L.T("status_error"),
            "conflict" => L.T("status_conflict"),
            "cancel_pending" => L.T("status_cancel_pending"),
            _ => "",
        };
        int i;
        if (compact) i = g.Rows.Add(s.Date(p.S("date")), p.S("number") ?? "", L.T(kind), who, amount, status);
        else i = g.Rows.Add(s.Date(p.S("date")), p.S("number") ?? "", L.T(kind), who, p.S("note") ?? "", amount, kind is "transfer" or "exchange" ? "" : s.AccountName(p.IN("account_id")), p.S("by_name") ?? "", status);
        var row = g.Rows[i];
        row.Tag = p.S("key");
        if (p.L("cancelled") == 1) { row.DefaultCellStyle.ForeColor = Ui.Muted; row.DefaultCellStyle.Font = new Font(Ui.Font, FontStyle.Strikeout); }
        else if (p.S("status") is "pending" or "sent") row.Cells["status"].Style.ForeColor = Ui.Amber;
        else if (p.S("status") is "error" or "conflict") { row.Cells["status"].Style.ForeColor = Ui.Red; row.DefaultCellStyle.BackColor = Color.FromArgb(253, 236, 234); }
        row.Cells["amount"].Style.ForeColor = kind is "money_in" or "income" or "sale" or "purchase_return" ? Ui.Green : kind is "money_out" or "expense" or "purchase" or "sale_return" ? Ui.Red : Ui.Ink;
    }

    public override void Reload()
    {
        var s = Store.I;
        var kind = (_kind.SelectedItem as KindItem)?.Kind;
        var rows = s.Papers(_from.Iso, _to.Iso, kind, search: Search.Text, limit: 20000);
        // papers still waiting show whatever their date
        var waiting = s.Papers(kind: kind, search: Search.Text, limit: 500).Where(p => p.S("key")!.StartsWith("op:") && p.S("status") != "synced" && !rows.Any(r => r.S("key") == p.S("key")));
        var all = waiting.Concat(rows).ToList();
        var ins = new Dictionary<int, long>();
        var outs = new Dictionary<int, long>();
        Refill(() =>
        {
            foreach (var p in all)
            {
                AddPaperRow(Grid, p);
                if (p.L("cancelled") == 1) continue;
                var c = p.I("currency_id");
                if (p.S("kind") is "money_in" or "income") ins[c] = ins.GetValueOrDefault(c) + p.L("amount");
                if (p.S("kind") is "money_out" or "expense") outs[c] = outs.GetValueOrDefault(c) + p.L("amount");
            }
        });
        Foot.Text = L.T("rows_n", ("n", all.Count)) + "     " + L.T("today_in").Split(' ')[0] + ": " + string.Join(", ", ins.Select(kv => Ui.Money(kv.Value, kv.Key))) + "     " + L.T("today_out").Split(' ')[0] + ": " + string.Join(", ", outs.Select(kv => Ui.Money(kv.Value, kv.Key)));
    }

    protected override void Open(DataGridViewRow row)
    {
        if (row.Tag is string key) new PaperDialog(key).ShowDialog(FindForm());
    }

    public override void Print() => Ui.Print(Grid, L.T("daybook"), FindForm()!, $"{Store.I.Date(_from.Iso)} — {Store.I.Date(_to.Iso)}");
}

// ================================================================== items

public sealed class ItemsView : View
{
    private readonly CheckBox _all = new() { Text = L.T("switched_off"), AutoSize = true, Margin = new Padding(8, 6, 3, 0) };

    public override string Title => L.T("items");

    public ItemsView()
    {
        Bar.Controls.Add(Search);
        Bar.Controls.Add(_all);
        _all.CheckedChanged += (_, _) => Reload();
        if (Store.I.Can("transactions"))
        {
            Btn(L.T("new_item"), () => { if (!Ui.MayRecord(FindForm())) return; using var d = new ItemDialog(); d.ShowDialog(FindForm()); }, primary: true);
            Btn(L.T("edit"), () => { if (Grid.CurrentRow != null) Open(Grid.CurrentRow); });
        }
        var code = Store.I.Code(Store.I.BaseCurrencyId);
        Grid.Columns.Add(Ui.Col("name", L.T("col_name"), 200));
        Grid.Columns.Add(Ui.Col("code", L.T("code"), 100));
        Grid.Columns.Add(Ui.Col("unit", L.T("unit"), 60));
        Grid.Columns.Add(Ui.Col("sale", L.T("sale_price") + " " + code, 90, true));
        Grid.Columns.Add(Ui.Col("cost", L.T("cost_price") + " " + code, 90, true));
        Grid.Columns.Add(Ui.Col("stock", L.T("stock"), 80, true));
        Grid.Columns.Add(Ui.Col("value", L.T("stock_value"), 100, true));
    }

    public override void Reload()
    {
        var items = Store.I.Items(Search.Text, activeOnly: !_all.Checked);
        long value = 0;
        Refill(() =>
        {
            foreach (var it in items)
            {
                var v = it.TrackStock && it.Stock > 0 ? Fmt.TimesQty(it.CostPrice, it.Stock) : 0;
                value += v;
                var i = Grid.Rows.Add(it.Name, it.Code, it.Unit, Fmt.Money(it.SalePrice), Fmt.Money(it.CostPrice), it.TrackStock ? Fmt.Qty(it.Stock) : "", v == 0 ? "" : Fmt.Money(v));
                var row = Grid.Rows[i];
                row.Tag = it.Key;
                if (it.TrackStock && (it.Stock < 0 || (it.Reorder is long r && it.Stock <= r))) row.Cells["stock"].Style.ForeColor = Ui.Red;
                if (!it.IsActive) row.DefaultCellStyle.ForeColor = Ui.Muted;
                if (it.IsLocal) row.DefaultCellStyle.BackColor = Color.FromArgb(255, 248, 230);
            }
        });
        Foot.Text = L.T("rows_n", ("n", items.Count)) + "     " + L.T("stock_value") + ": " + Ui.Money(value, Store.I.BaseCurrencyId);
    }

    protected override void Open(DataGridViewRow row)
    {
        if (!Store.I.Can("transactions") || row.Tag is not string key || Store.I.ItemByKey(key) is not { } it || !Ui.MayRecord(FindForm())) return;
        using var d = new ItemDialog(it);
        d.ShowDialog(FindForm());
    }
}

// ================================================================== rates

public sealed class RatesView : View
{
    public override string Title => L.T("rates");

    public RatesView()
    {
        if (Store.I.Can("days")) Btn(L.T("set_rate"), () => { if (Grid.CurrentRow != null) Open(Grid.CurrentRow); }, primary: true);
        Grid.Columns.Add(Ui.Col("code", L.T("currency"), 80));
        Grid.Columns.Add(Ui.Col("name", L.T("col_name"), 160));
        Grid.Columns.Add(Ui.Col("rate", L.T("rate_of", ("code", ""), ("base", Store.I.Code(Store.I.BaseCurrencyId))), 120, true));
    }

    public override void Reload()
    {
        var s = Store.I;
        Refill(() =>
        {
            foreach (var c in s.Currencies.Where(c => c.IsActive && !c.IsBase))
            {
                var i = Grid.Rows.Add(c.Code, c.Name, s.Rates.GetValueOrDefault(c.Id, "—"));
                Grid.Rows[i].Tag = c.Id;
            }
        });
        Foot.Text = L.T("rate_of", ("code", "1"), ("base", s.Code(s.BaseCurrencyId)));
    }

    protected override void Open(DataGridViewRow row)
    {
        var s = Store.I;
        if (!s.Can("days") || row.Tag is not int id || !Ui.MayRecord(FindForm())) return;
        var text = Prompt.Ask(FindForm()!, L.T("set_rate"), L.T("rate_of", ("code", s.Code(id)), ("base", s.Code(s.BaseCurrencyId))), s.Rates.GetValueOrDefault(id, ""));
        if (text == null) return;
        var v = Fmt.ParseScaled(text, 6);
        if (v is not > 0) { Ui.Error(FindForm(), L.T("bad_amount")); return; }
        s.SetRate(id, Fmt.Plain(v.Value, 6));
    }
}

// ================================================================== reports

public sealed class MoneyReportView : View
{
    public override string Title => L.T("report_money");

    public MoneyReportView()
    {
        Grid.Columns.Add(Ui.Col("name", L.T("col_name"), 220));
        Grid.Columns.Add(Ui.Col("currency", L.T("col_currency"), 70));
        Grid.Columns.Add(Ui.Col("amount", L.T("balance"), 120, true));
    }

    public override void Reload()
    {
        var rows = Store.I.MoneyAccounts();
        Refill(() =>
        {
            foreach (var m in rows)
            {
                var i = Grid.Rows.Add(m.Name, Store.I.Code(m.CurrencyId), Fmt.Money(m.Cents));
                Grid.Rows[i].Tag = m.PartyKey;
                if (m.Cents < 0) Grid.Rows[i].Cells["amount"].Style.ForeColor = Ui.Red;
            }
        });
        Foot.Text = L.T("total") + ":  " + string.Join("     ", rows.GroupBy(m => m.CurrencyId).Select(g => Ui.Money(g.Sum(m => m.Cents), g.Key)));
    }

    protected override void Open(DataGridViewRow row)
    {
        if (row.Tag is string key) Main.OpenView(new StatementView(key));
    }
}

public sealed class BalancesReportView(bool owed) : View
{
    public override string Title => L.T("report_balances") + " — " + (owed ? L.T("they_owe") : L.T("you_owe"));
    public override string Key => "balances:" + owed;

    public override void Reload()
    {
        var s = Store.I;
        var parties = s.Parties("party").Where(p => p.Balances.Values.Any(v => owed ? v > 0 : v < 0)).ToList();
        var cols = s.Currencies.Where(c => parties.Any(p => p.Balances.TryGetValue(c.Id, out var v) && (owed ? v > 0 : v < 0))).ToList();
        Grid.Columns.Clear();
        Grid.Columns.Add(Ui.Col("name", L.T("col_name"), 220));
        Grid.Columns.Add(Ui.Col("phone", L.T("col_phone"), 100));
        foreach (var c in cols) Grid.Columns.Add(Ui.Col("c" + c.Id, c.Code, 110, true));
        var totals = new Dictionary<int, long>();
        Refill(() =>
        {
            foreach (var p in parties.OrderByDescending(p => Math.Abs(p.Balances.GetValueOrDefault(s.BaseCurrencyId))))
            {
                var values = new List<object?> { p.Name, p.Phone };
                foreach (var c in cols)
                {
                    var v = p.Balances.GetValueOrDefault(c.Id);
                    var show = owed ? v > 0 : v < 0;
                    values.Add(show ? Fmt.Money(Math.Abs(v)) : "");
                    if (show) totals[c.Id] = totals.GetValueOrDefault(c.Id) + Math.Abs(v);
                }
                var i = Grid.Rows.Add(values.ToArray());
                Grid.Rows[i].Tag = p.Key;
                Grid.Rows[i].DefaultCellStyle.ForeColor = owed ? Ui.Green : Ui.Red;
            }
        });
        Foot.Text = L.T("rows_n", ("n", parties.Count)) + "     " + L.T("grand_total") + ":  " + string.Join("     ", totals.Select(t => Ui.Money(t.Value, t.Key)));
    }

    protected override void Open(DataGridViewRow row)
    {
        if (row.Tag is string key) Main.OpenView(new StatementView(key));
    }
}

public sealed class SummaryReportView : View
{
    private readonly DateBox _from = new() { Width = 150 };
    private readonly DateBox _to = new() { Width = 150 };

    public override string Title => L.T("report_summary");

    public SummaryReportView()
    {
        _from.Iso = Fmt.Iso(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
        Caption(L.T("from_date"));
        Bar.Controls.Add(_from);
        Caption(L.T("to_date"));
        Bar.Controls.Add(_to);
        _from.ValueChanged += (_, _) => Reload();
        _to.ValueChanged += (_, _) => Reload();
        Grid.Columns.Add(Ui.Col("what", L.T("kind"), 200));
        Grid.Columns.Add(Ui.Col("count", L.T("rows_n", ("n", "")).Trim(), 60, true));
        Grid.Columns.Add(Ui.Col("amount", L.T("total"), 220, true));
    }

    public override void Reload()
    {
        var s = Store.I;
        var sums = new Dictionary<string, Dictionary<int, long>>();
        var counts = new Dictionary<string, int>();
        foreach (var p in s.Papers(_from.Iso, _to.Iso, limit: 200000))
        {
            if (p.L("cancelled") == 1 || p.S("status") == "error") continue;
            var k = p.S("kind") ?? "";
            var m = sums.TryGetValue(k, out var x) ? x : sums[k] = [];
            m[p.I("currency_id")] = m.GetValueOrDefault(p.I("currency_id")) + p.L("amount");
            counts[k] = counts.GetValueOrDefault(k) + 1;
            if (k == "exchange" && p.S("extra") is { } e && Fmt.Cents(J.Str(JsonNode.Parse(e)?["profit"])) is long profit)
            {
                var pm = sums.TryGetValue("exchange_profit", out var y) ? y : sums["exchange_profit"] = [];
                pm[s.BaseCurrencyId] = pm.GetValueOrDefault(s.BaseCurrencyId) + profit;
            }
        }
        Refill(() =>
        {
            foreach (var k in new[] { "money_in", "money_out", "sale", "purchase", "sale_return", "purchase_return", "expense", "income", "exchange", "transfer", "exchange_profit" })
            {
                if (!sums.ContainsKey(k) && k is "sale_return" or "purchase_return" or "transfer") continue;
                if (!s.IsPro && k.Contains("sale") || !s.IsPro && k.Contains("purchase")) continue;
                var label = k switch { "sale" => L.T("sales_total"), "purchase" => L.T("purchases_total"), "expense" => L.T("expenses_total"), _ => L.T(k) };
                var i = Grid.Rows.Add(label, counts.GetValueOrDefault(k) is var n and > 0 ? n.ToString() : "", string.Join("   ", (sums.GetValueOrDefault(k) ?? []).Select(kv => Ui.Money(kv.Value, kv.Key))));
                if (k == "exchange_profit") Grid.Rows[i].DefaultCellStyle.Font = Ui.Bold;
            }
        });
        Foot.Text = $"{s.Date(_from.Iso)} — {s.Date(_to.Iso)}";
    }

    public override void Print() => Ui.Print(Grid, Title, FindForm()!, Foot.Text);
}
