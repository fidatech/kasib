using System.Drawing.Drawing2D;
using System.Text.Json.Nodes;
using Kasib.Data;

namespace Kasib.Desktop;

/// <summary>
/// The first page: the day and its month, the subscription and how long it runs, money at hand and who owes,
/// two graphs (money in and out of the last days, income and expenses of six months), who owes most and
/// the latest papers. The figures of the books on this computer come first; the graphs and the
/// subscription come from the server and stay on the computer for the days without internet.
/// </summary>
public sealed class DashboardView : View
{
    private readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Paper };
    private readonly TableLayoutPanel _top = new() { ColumnCount = 3, Height = 196, Margin = new Padding(0) };
    private readonly TableLayoutPanel _tiles = new() { ColumnCount = 5, Height = 150, Margin = new Padding(0) };
    private readonly TableLayoutPanel _charts = new() { ColumnCount = 2, Height = 270, Margin = new Padding(0) };
    private readonly TableLayoutPanel _lists = new() { ColumnCount = 2, Height = 250, Margin = new Padding(0) };
    private readonly Label _alert = new() { Height = 0, BackColor = Color.FromArgb(253, 236, 234), ForeColor = Ui.Red, Padding = new Padding(12, 8, 12, 8), Cursor = Cursors.Hand };
    private readonly Label _latest = new() { Height = 34, Padding = new Padding(4, 8, 10, 4), Font = Ui.Title };
    private readonly BarChart _flow = new();
    private readonly BarChart _months = new();
    private readonly MonthCard _calendar = new();
    private JsonObject? _server;

    public override string Title => L.T("dashboard");
    protected override string? Subtitle => $"{Store.I.BusinessName}   ·   {Fmt.LongDate(Fmt.Today(), Store.I.Shamsi, L.Rtl)}";

    public DashboardView()
    {
        Bar.Visible = false;
        Foot.Visible = false;
        for (var i = 0; i < 3; i++) _top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i == 0 ? 38 : 31));
        for (var i = 0; i < 5; i++) _tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        for (var i = 0; i < 2; i++) _charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i == 0 ? 58 : 42));
        for (var i = 0; i < 2; i++) _lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _latest.Text = L.T("recent");
        Controls.Remove(Grid);
        Grid.Height = 380;
        Grid.Dock = DockStyle.None;
        // laid out top to bottom in the scrolling page, each as wide as the page
        var parts = new Control[] { _alert, _top, _tiles, _charts, _lists, _latest, Grid };
        foreach (var c in parts.Reverse()) { c.Dock = DockStyle.Top; _scroll.Controls.Add(c); }
        Controls.Add(_scroll);
        _scroll.BringToFront();
        _alert.Click += (_, _) => { if (Store.I.Conflicts.Count > 0) new ConflictsDialog().ShowDialog(FindForm()); else Main.OpenView(new DaybookView()); };
        _calendar.Click += (_, _) => Main.OpenPage("/calendar", L.T("calendar"));
        Grid.Columns.Add(Ui.Col("date", L.T("col_date"), 70));
        Grid.Columns.Add(Ui.Col("number", L.T("col_number"), 70));
        Grid.Columns.Add(Ui.Col("kind", L.T("kind"), 80));
        Grid.Columns.Add(Ui.Col("party", L.T("col_party"), 160));
        Grid.Columns.Add(Ui.Col("amount", L.T("col_amount"), 100, true));
        Grid.Columns.Add(Ui.Col("status", L.T("status"), 80));
        _server = Pages.Cached("/")?["dashboard"] as JsonObject;
    }

    // ------------------------------------------------------------------ cards

    private static Panel Card(Color accent, out Panel body, string? title = null, Action? click = null)
    {
        var p = new Panel { Dock = DockStyle.Fill, Margin = new Padding(6), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Cursor = click == null ? Cursors.Default : Cursors.Hand };
        body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 8), BackColor = Color.White };
        p.Controls.Add(body);
        if (title != null) p.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = 30, ForeColor = Ui.Muted, Padding = new Padding(12, 9, 12, 0) });
        p.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 5, BackColor = accent });
        if (click != null) Clicks(p, click);
        return p;
    }

    private static void Clicks(Control c, Action click)
    {
        c.Click += (_, _) => click();
        foreach (Control k in c.Controls) if (k is not Button) Clicks(k, click);
    }

    private static Panel Tile(string title, Color color, Dictionary<int, long> values, Action? click = null)
    {
        var p = Card(color, out var body, title);
        body.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, ForeColor = color, RightToLeft = RightToLeft.No,
            Font = new Font("Segoe UI", values.Count > 2 ? 11.5f : 15f, FontStyle.Bold),
            Text = values.Count == 0 ? "0" : string.Join("\n", values.Select(kv => Ui.Money(kv.Value, kv.Key))),
            TextAlign = L.Rtl ? ContentAlignment.TopRight : ContentAlignment.TopLeft,
        });
        if (click != null) Clicks(p, click);
        return p;
    }

    /// <summary>The subscription: the plan, the last day, the days left, and the way to pay for more.</summary>
    private Panel Subscription()
    {
        var s = Store.I;
        var lic = _server?["licence"] as JsonObject;
        var demo = lic?["demo"]?.GetValue<bool>() == true;
        var until = J.Str(lic?["until"]);
        int? left = J.Int(lic?["days_left"]);
        if (lic == null && s.LicenceUntil != null)
        {
            until = s.LicenceUntil;
            left = (int)(Fmt.ParseIso(s.LicenceUntil) - DateTime.Today).TotalDays;
        }
        var color = left is < 0 ? Ui.Red : left is <= 10 ? Ui.Amber : Ui.Green;
        var p = Card(color, out var body, L.T("subscription"));
        var plan = (lic?["plan"]?.ToString() ?? s.Plan) == "pro" ? L.T("plan_pro") : L.T("plan_starter");
        string big, small;
        if (demo) { big = L.T("demo_business"); small = plan; }
        else if (until == null) { big = plan; small = L.T("no_end_date"); }
        else
        {
            big = left < 0 ? L.T("subscription_ended") : L.T("days_left", ("n", left));
            small = plan + "   ·   " + L.T("until_date", ("date", s.Date(until)));
        }
        var renew = new Button { Text = L.T("renew"), AutoSize = true, Height = 30, Dock = DockStyle.Bottom, FlatStyle = FlatStyle.Flat, BackColor = color, ForeColor = Color.White, Visible = !demo };
        renew.Click += (_, _) => Main.OpenPage(J.Str(lic?["renew"]) ?? "/service/licence", L.T("subscription"));
        body.Controls.Add(new Label { Text = small, Dock = DockStyle.Top, Height = 26, ForeColor = Ui.Muted });
        body.Controls.Add(new Label { Text = big, Dock = DockStyle.Top, Height = 44, ForeColor = color, Font = new Font(Ui.Font.FontFamily, 17f, FontStyle.Bold) });
        body.Controls.Add(renew);
        return p;
    }

    private Panel TodayCard()
    {
        var s = Store.I;
        int ins = 0, outs = 0, exchanges = 0;
        foreach (var paper in s.Papers(Fmt.Today(), Fmt.Today(), limit: 5000))
        {
            if (paper.L("cancelled") == 1) continue;
            if (paper.S("kind") == "money_in") ins++;
            if (paper.S("kind") == "money_out") outs++;
            if (paper.S("kind") == "exchange") exchanges++;
        }
        var p = Card(Color.FromArgb(43, 108, 176), out var body, L.T("today"));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        void Row(string label, int n, Color c)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 6, 0, 0) });
            t.Controls.Add(new Label { Text = n.ToString(), AutoSize = true, ForeColor = c, Font = Ui.Bold, Margin = new Padding(0, 6, 0, 0) });
        }
        Row(L.T("money_in"), ins, Ui.Green);
        Row(L.T("money_out"), outs, Ui.Red);
        if (s.Currencies.Count(c => c.IsActive) > 1) Row(L.T("exchange"), exchanges, Ui.Amber);
        body.Controls.Add(t);
        return p;
    }

    /// <summary>Who owes the business most, or whom it owes most, from the books on this computer, in the base currency.</summary>
    private Panel Ranking(bool owe)
    {
        var s = Store.I;
        var color = owe ? Ui.Green : Ui.Red;
        var p = Card(color, out var body, owe ? L.T("owes_most") : L.T("owed_most"), () => Main.OpenView(new BalancesReportView(owe)));
        var rows = s.Parties("party").Select(x => (party: x, cents: x.Balances.GetValueOrDefault(s.BaseCurrencyId)))
            .Where(x => owe ? x.cents > 0 : x.cents < 0).OrderByDescending(x => Math.Abs(x.cents)).Take(6).ToList();
        var top = rows.Count == 0 ? 1 : Math.Abs(rows[0].cents);
        var list = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        foreach (var (party, cents) in rows)
        {
            var line = new RankLine(party.Name, Ui.Money(Math.Abs(cents), s.BaseCurrencyId), (float)Math.Abs(cents) / top, color) { Dock = DockStyle.Top, Height = 28, Cursor = Cursors.Hand };
            var key = party.Key;
            line.Click += (_, _) => Main.OpenView(new StatementView(key));
            list.Controls.Add(line);
        }
        if (rows.Count == 0) list.Controls.Add(new Label { Text = L.T("nothing_yet"), AutoSize = true, ForeColor = Ui.Muted });
        body.Controls.Add(list);
        return p;
    }

    // ------------------------------------------------------------------ filling

    public override void Reload()
    {
        var s = Store.I;
        Fill();
        _ = Refresh();

        var rejected = s.Rejected().Count;
        _alert.Text = rejected > 0 ? $"⚠  {L.T("rejected_title")} ({rejected}) — {L.T("rejected_help")}" : s.Conflicts.Count > 0 ? $"⚠  {L.T("conflicts")} ({s.Conflicts.Count})" : "";
        _alert.Height = _alert.Text.Length > 0 ? 36 : 0;

        Refill(() =>
        {
            foreach (var p in s.Papers(limit: 40)) DaybookView.AddPaperRow(Grid, p, compact: true);
        });
    }

    /// <summary>The graphs and the subscription of the server, read again when there is internet.</summary>
    private async Task Refresh()
    {
        if (!Store.I.SignedIn || Store.I.SignedOutByServer) return;
        try
        {
            var page = await Pages.Open("/");
            if (page["dashboard"] is JsonObject d && page["offline"] == null && !IsDisposed)
            {
                _server = d;
                Fill();
            }
        }
        catch (Exception) { /* the copy on the computer stays */ }
    }

    private void Fill()
    {
        var s = Store.I;
        var money = new Dictionary<int, long>();
        foreach (var m in s.MoneyAccounts()) money[m.CurrencyId] = money.GetValueOrDefault(m.CurrencyId) + m.Cents;
        foreach (var k in money.Where(kv => kv.Value == 0).Select(kv => kv.Key).ToList()) money.Remove(k);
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

        SuspendLayout();
        // the graphs and the month stay; the cards around them are made again
        foreach (var keep in new Control[] { _flow, _months, _calendar }) keep.Parent?.Controls.Remove(keep);
        _calendar.Dock = DockStyle.Fill;
        _calendar.Margin = new Padding(6);
        _calendar.Invalidate();
        Replace(_top, _calendar, Subscription(), TodayCard());
        Replace(_tiles,
            Tile(L.T("money_held"), Ui.Green, money, () => Main.OpenView(new MoneyReportView())),
            Tile(L.T("they_owe"), Color.FromArgb(43, 108, 176), owed, () => Main.OpenView(new BalancesReportView(true))),
            Tile(L.T("you_owe"), Ui.Red, owing, () => Main.OpenView(new BalancesReportView(false))),
            Tile(L.T("today_in"), Ui.Green, inToday),
            Tile(L.T("today_out"), Ui.Red, outToday));

        // the graphs: from the server (all branches of the books, in the base currency), or from this computer
        var b = _server?["base"]?.ToString() ?? s.Code(s.BaseCurrencyId);
        var flow = _server?["flow"] as JsonArray;
        if (flow is { Count: > 0 })
            _flow.Set(L.T("chart_flow"), b, L.T("in"), L.T("out"), flow.Select(x => (x!["label"]!.ToString(), Dec(x["in"]), Dec(x["out"]), x["date"]?.ToString() ?? "")).ToList());
        else _flow.Set(L.T("chart_flow"), b, L.T("in"), L.T("out"), LocalFlow());
        var months = _server?["months"] as JsonArray;
        _months.Set(L.T("chart_months"), b, L.T("income"), L.T("expense"), months?.Select(x => (x!["label"]!.ToString(), Dec(x["income"]), Dec(x["expense"]), "")).ToList() ?? []);
        var f = Card(Ui.Green, out var fb, null);
        _flow.Dock = DockStyle.Fill;
        fb.Controls.Add(_flow);
        var m2 = Card(Color.FromArgb(107, 70, 193), out var mb, null);
        _months.Dock = DockStyle.Fill;
        mb.Controls.Add(_months);
        Replace(_charts, f, m2);
        Replace(_lists, Ranking(true), Ranking(false));
        ResumeLayout();
    }

    private static decimal Dec(JsonNode? n) => decimal.TryParse(n?.ToString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;

    /// <summary>Money in and out of the last 14 days in the base currency, from the papers on this computer.</summary>
    private static List<(string, decimal, decimal, string)> LocalFlow()
    {
        var s = Store.I;
        var outList = new List<(string, decimal, decimal, string)>();
        var from = DateTime.Today.AddDays(-13);
        var papers = s.Papers(Fmt.Iso(from), Fmt.Today(), limit: 20000).Where(p => p.L("cancelled") == 0 && p.I("currency_id") == s.BaseCurrencyId).ToList();
        for (var d = from; d <= DateTime.Today; d = d.AddDays(1))
        {
            var iso = Fmt.Iso(d);
            var day = papers.Where(p => p.S("date") == iso).ToList();
            outList.Add((d.Day.ToString(), day.Where(p => p.S("kind") is "money_in" or "income").Sum(p => p.L("amount")) / 100m,
                day.Where(p => p.S("kind") is "money_out" or "expense").Sum(p => p.L("amount")) / 100m, s.Date(iso)));
        }
        return outList;
    }

    private static void Replace(TableLayoutPanel t, params Control[] parts)
    {
        var old = t.Controls.Cast<Control>().ToList();
        t.Controls.Clear();
        foreach (var c in old) if (c is not BarChart and not MonthCard) c.Dispose();
        t.RowCount = 1;
        t.RowStyles.Clear();
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var i = 0; i < parts.Length; i++) t.Controls.Add(parts[i], i, 0);
    }

    protected override void Open(DataGridViewRow row)
    {
        if (row.Tag is string key) new PaperDialog(key).ShowDialog(FindForm());
    }
}

/// <summary>Two bars a day (or a month): in and out, income and expenses. The amount shows on the bar under the mouse.</summary>
public sealed class BarChart : Control
{
    private string _title = "", _unit = "", _a = "", _b = "";
    private List<(string label, decimal a, decimal b, string tip)> _points = [];
    private readonly ToolTip _tip = new();
    private int _hover = -1;

    public BarChart()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Color.White;
        Font = Ui.Font;
    }

    public void Set(string title, string unit, string a, string b, List<(string, decimal, decimal, string)> points)
    {
        (_title, _unit, _a, _b, _points) = (title, unit, a, b, points);
        Invalidate();
    }

    private Rectangle Plot => new(Padding.Left + 54, 42, Math.Max(10, Width - 54 - 14), Math.Max(10, Height - 42 - 28));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var r = Plot;
        var i = _points.Count == 0 || !r.Contains(e.Location) ? -1 : Math.Clamp((int)((e.X - r.Left) / (r.Width / (float)_points.Count)), 0, _points.Count - 1);
        if (L.Rtl && i >= 0) i = _points.Count - 1 - i;
        if (i == _hover) return;
        _hover = i;
        Invalidate();
        if (i >= 0)
        {
            var p = _points[i];
            _tip.Show($"{(p.tip.Length > 0 ? p.tip : p.label)}\n{_a}: {p.a:#,0.##} {_unit}\n{_b}: {p.b:#,0.##} {_unit}", this, e.X + 12, e.Y + 12, 4000);
        }
        else _tip.Hide(this);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        _tip.Hide(this);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var rtl = L.Rtl ? new StringFormat(StringFormatFlags.DirectionRightToLeft) : new StringFormat();
        using var bold = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);
        using var small = new Font(Font.FontFamily, 8f);
        g.DrawString(_title, bold, new SolidBrush(Ui.Ink), new RectangleF(8, 6, Width - 16, 22), rtl);
        // the legend
        var lx = L.Rtl ? 8f : Width - 220f;
        foreach (var (text, color) in new[] { (_a, Ui.Green), (_b, Ui.Red) })
        {
            g.FillRectangle(new SolidBrush(color), lx, 31, 10, 10);
            g.DrawString(text, small, Brushes.DimGray, lx + 13, 28);
            lx += 16 + g.MeasureString(text, small).Width + 10;
        }
        g.DrawString(_unit, small, Brushes.Gray, lx, 28);
        var r = Plot;
        if (_points.Count == 0)
        {
            g.DrawString(L.T("nothing_yet"), Font, Brushes.Gray, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            return;
        }
        var top = Math.Max(1m, _points.Max(p => Math.Max(p.a, p.b)));
        top = Nice(top);
        using var grid = new Pen(Color.FromArgb(236, 231, 220));
        for (var i = 0; i <= 4; i++)
        {
            var y = r.Bottom - r.Height * i / 4f;
            g.DrawLine(grid, r.Left, y, r.Right, y);
            g.DrawString(Short(top * i / 4), small, Brushes.Gray, new RectangleF(0, y - 8, r.Left - 4, 16), new StringFormat { Alignment = StringAlignment.Far });
        }
        var slot = r.Width / (float)_points.Count;
        var w = Math.Max(2f, Math.Min(18f, slot * 0.34f));
        for (var n = 0; n < _points.Count; n++)
        {
            var i = L.Rtl ? _points.Count - 1 - n : n;
            var p = _points[i];
            var x = r.Left + slot * n + slot / 2;
            if (i == _hover) g.FillRectangle(new SolidBrush(Color.FromArgb(246, 243, 236)), r.Left + slot * n, r.Top, slot, r.Height);
            var ha = (float)(p.a / top) * r.Height;
            var hb = (float)(p.b / top) * r.Height;
            g.FillRectangle(new SolidBrush(Ui.Green), x - w - 1, r.Bottom - ha, w, ha);
            g.FillRectangle(new SolidBrush(Ui.Red), x + 1, r.Bottom - hb, w, hb);
            if (_points.Count <= 16 || n % 2 == 0)
                g.DrawString(p.label, small, Brushes.DimGray, new RectangleF(x - slot / 2, r.Bottom + 4, slot, 16), new StringFormat { Alignment = StringAlignment.Center });
        }
    }

    private static decimal Nice(decimal v)
    {
        var p = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)v)));
        foreach (var m in new[] { 1m, 2m, 2.5m, 5m, 10m }) if (v <= m * p) return m * p;
        return 10 * p;
    }

    private static string Short(decimal v) => v >= 1_000_000_000 ? (v / 1_000_000_000m).ToString("0.#") + "B" : v >= 1_000_000 ? (v / 1_000_000m).ToString("0.#") + "M" : v >= 1000 ? (v / 1000m).ToString("0.#") + "K" : v.ToString("0");
}

/// <summary>A name, an amount and a bar as long as its share of the first.</summary>
public sealed class RankLine : Control
{
    private readonly string _name, _amount;
    private readonly float _share;
    private readonly Color _color;

    public RankLine(string name, string amount, float share, Color color)
    {
        (_name, _amount, _share, _color) = (name, amount, share, color);
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        Font = Ui.Font;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var bar = new RectangleF(0, Height - 6, Width * Math.Clamp(_share, 0.02f, 1f), 4);
        if (L.Rtl) bar.X = Width - bar.Width;
        using var fill = new SolidBrush(Color.FromArgb(70, _color));
        g.FillRectangle(fill, bar);
        var rtl = L.Rtl ? new StringFormat(StringFormatFlags.DirectionRightToLeft) { Trimming = StringTrimming.EllipsisCharacter } : new StringFormat { Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString(_name, Font, new SolidBrush(Ui.Ink), new RectangleF(0, 2, Width * 0.62f, Height - 8), rtl);
        var amount = new StringFormat { Alignment = L.Rtl ? StringAlignment.Near : StringAlignment.Far };
        using var bold = new Font(Font, FontStyle.Bold);
        g.DrawString(_amount, bold, new SolidBrush(_color), new RectangleF(0, 2, Width, Height - 8), amount);
    }
}

/// <summary>The month of today, Solar Hijri or Gregorian as the business keeps its dates, today marked; both dates above it.</summary>
public sealed class MonthCard : Control
{
    public MonthCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Color.White;
        Font = Ui.Font;
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        using (var border = new Pen(Ui.Line)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        g.FillRectangle(new SolidBrush(Ui.Green), 0, 0, Width, 5);
        var s = Store.I;
        var today = DateTime.Today;
        var sh = Fmt.ToShamsi(today.Year, today.Month, today.Day);
        var rtl = L.Rtl;
        using var big = new Font(Font.FontFamily, 26f, FontStyle.Bold);
        using var bold = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);
        using var small = new Font(Font.FontFamily, 8.5f);
        var dir = rtl ? new StringFormat(StringFormatFlags.DirectionRightToLeft) : new StringFormat();

        // the day, large, and both calendars beside it
        var left = new RectangleF(10, 12, 92, Height - 22);
        g.FillRectangle(new SolidBrush(Color.FromArgb(232, 243, 238)), left);
        var day = s.Shamsi ? sh.d : today.Day;
        g.DrawString(day.ToString(), big, new SolidBrush(Ui.Green), new RectangleF(left.X, left.Y + 10, left.Width, 48), new StringFormat { Alignment = StringAlignment.Center });
        var weekday = today.ToString("dddd", rtl ? new System.Globalization.CultureInfo("fa-IR") : System.Globalization.CultureInfo.InvariantCulture);
        g.DrawString(weekday, bold, new SolidBrush(Ui.Ink), new RectangleF(left.X, left.Y + 62, left.Width, 22), new StringFormat { Alignment = StringAlignment.Center });
        g.DrawString(Fmt.LongDate(Fmt.Today(), true, rtl), small, Brushes.DimGray, new RectangleF(left.X, left.Y + 88, left.Width, 34), new StringFormat { Alignment = StringAlignment.Center });
        g.DrawString(today.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture), small, Brushes.DimGray, new RectangleF(left.X, left.Y + 124, left.Width, 18), new StringFormat { Alignment = StringAlignment.Center });

        // the month
        var area = new RectangleF(left.Right + 10, 10, Width - left.Right - 20, Height - 18);
        int year, month, days, firstDow, todayN;
        string title;
        if (s.Shamsi)
        {
            (year, month) = (sh.y, sh.m);
            var start = Fmt.FromShamsi(year, month, 1);
            var next = month == 12 ? Fmt.FromShamsi(year + 1, 1, 1) : Fmt.FromShamsi(year, month + 1, 1);
            var startDate = new DateTime(start.y, start.m, start.d);
            days = (int)(new DateTime(next.y, next.m, next.d) - startDate).TotalDays;
            firstDow = ((int)startDate.DayOfWeek + 1) % 7;   // the week starts on Saturday
            todayN = sh.d;
            title = (rtl ? Fmt.MonthsFa : Fmt.MonthsEn)[month - 1] + " " + year;
        }
        else
        {
            (year, month) = (today.Year, today.Month);
            days = DateTime.DaysInMonth(year, month);
            firstDow = ((int)new DateTime(year, month, 1).DayOfWeek + 1) % 7;
            todayN = today.Day;
            title = today.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        }
        g.DrawString(title, bold, new SolidBrush(Ui.Ink), new RectangleF(area.X, area.Y, area.Width, 20), new StringFormat(dir) { Alignment = StringAlignment.Center });
        var names = rtl ? new[] { "ش", "ی", "د", "س", "چ", "پ", "ج" } : new[] { "Sa", "Su", "Mo", "Tu", "We", "Th", "Fr" };
        var cw = area.Width / 7f;
        var rows = (int)Math.Ceiling((firstDow + days) / 7f);
        var ch = (area.Height - 44) / Math.Max(5, rows);
        float X(int col) => rtl ? area.Right - cw * (col + 1) : area.X + cw * col;
        var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        for (var c = 0; c < 7; c++)
            g.DrawString(names[c], small, c == 6 ? Brushes.IndianRed : Brushes.Gray, new RectangleF(X(c), area.Y + 22, cw, 18), center);
        for (var n = 1; n <= days; n++)
        {
            var i = firstDow + n - 1;
            var cell = new RectangleF(X(i % 7), area.Y + 42 + ch * (i / 7), cw, ch);
            if (n == todayN)
            {
                var d = Math.Min(cell.Width, cell.Height) - 2;
                g.FillEllipse(new SolidBrush(Ui.Green), cell.X + (cell.Width - d) / 2, cell.Y + (cell.Height - d) / 2, d, d);
            }
            g.DrawString(n.ToString(), small, n == todayN ? Brushes.White : i % 7 == 6 ? Brushes.IndianRed : new SolidBrush(Ui.Ink), cell, center);
        }
    }
}
