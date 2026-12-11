using System.Text.Json;
using System.Text.Json.Nodes;
using Kasib.Data;

namespace Kasib.Desktop;

/// <summary>The first time on a computer: the address of the business, the email and the password.</summary>
public sealed class LoginForm : Form
{
    private readonly TextBox _host = new() { RightToLeft = RightToLeft.No };
    private readonly TextBox _email = new() { RightToLeft = RightToLeft.No };
    private readonly TextBox _password = new() { RightToLeft = RightToLeft.No, UseSystemPasswordChar = true };
    private readonly TextBox _code = new() { RightToLeft = RightToLeft.No, Visible = false };
    private readonly Label _codeLabel = new() { Visible = false, AutoSize = true };
    private readonly Label _error = new() { ForeColor = Ui.Red, AutoSize = true, MaximumSize = new Size(380, 0) };
    private readonly Button _go = new() { Height = 40, Dock = DockStyle.Top, BackColor = Ui.Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
    private readonly ComboBox _lang = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _remember = new() { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
    private readonly bool _again;

    /// <param name="again">the server asked for a new sign-in: the books stay, the address and email are fixed</param>
    public LoginForm(bool again = false)
    {
        _again = again;
        Build();
    }

    private void Build()
    {
        Controls.Clear();
        Ui.Apply(this);
        Text = L.T("app") + " — " + L.T("sign_in");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(820, 590);
        BackColor = Color.White;

        // the green side
        var side = new Panel { Dock = DockStyle.Left, Width = 360, BackColor = Ui.Green };
        var logo = new PictureBox { Image = Ui.Logo(96), SizeMode = PictureBoxSizeMode.CenterImage, Dock = DockStyle.Top, Height = 190, BackColor = Ui.Green };
        var name = new Label { Text = L.T("app"), Dock = DockStyle.Top, Height = 60, ForeColor = Color.White, Font = new Font(Ui.Font.FontFamily, 26f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter };
        var tag = new Label { Text = L.T("welcome"), Dock = DockStyle.Top, Height = 40, ForeColor = Color.FromArgb(220, 235, 228), TextAlign = ContentAlignment.MiddleCenter };
        var help = new Label { Text = L.T("help_offline"), Dock = DockStyle.Bottom, Height = 130, ForeColor = Color.FromArgb(200, 225, 215), Padding = new Padding(26, 10, 26, 20), Font = Ui.Small };
        side.Controls.Add(help);
        side.Controls.Add(tag);
        side.Controls.Add(name);
        side.Controls.Add(logo);

        // the form
        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(40, 24, 40, 20) };
        foreach (var (code, label) in new[] { ("fa", "دری"), ("ps", "پښتو"), ("en", "English") }) _lang.Items.Add(new LangItem(code, label));
        _lang.SelectedItem = _lang.Items.Cast<LangItem>().First(x => x.Code == L.Lang);
        _lang.SelectedIndexChanged += (_, _) =>
        {
            var keep = (_host.Text, _email.Text);
            Store.I.SetLanguage(((LangItem)_lang.SelectedItem!).Code);
            Store.I.SetMeta("lang_chosen", "1");
            Build();
            (_host.Text, _email.Text) = keep;
        };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, FlowDirection = FlowDirection.RightToLeft };
        top.Controls.Add(_lang);
        form.Controls.Add(top);
        form.Controls.Add(new Label { Text = _again ? L.T("sign_in_again") : L.T("sign_in"), Font = Ui.Big, ForeColor = Ui.Ink, AutoSize = true, Margin = new Padding(0, 6, 0, _again ? 4 : 14) });
        if (_again) form.Controls.Add(new Label { Text = L.T("sign_in_again_text"), ForeColor = Ui.Muted, AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(0, 0, 0, 8) });
        void Field(string label, Control box)
        {
            form.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 6, 0, 2) });
            box.Dock = DockStyle.Top;
            box.Font = new Font("Segoe UI", 11f);
            form.Controls.Add(box);
        }
        Field(L.T("business_address") + "  (" + L.T("business_hint") + ")", _host);
        Field(L.T("email"), _email);
        Field(L.T("password"), _password);
        _remember.Text = L.T("remember_password");
        form.Controls.Add(_remember);
        _codeLabel.Text = L.T("two_step_code");
        form.Controls.Add(_codeLabel);
        _code.Dock = DockStyle.Top;
        form.Controls.Add(_code);
        form.Controls.Add(_error);
        _go.Text = L.T("sign_in");
        _go.Font = Ui.Bold;
        _go.Margin = new Padding(0, 16, 0, 8);
        _go.Click += async (_, _) => await Go();
        form.Controls.Add(_go);
        form.Controls.Add(new Label { Text = L.T("need_internet_first"), AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Small, MaximumSize = new Size(380, 0) });
        var link = new LinkLabel { Text = L.T("no_account"), AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(0, 8, 0, 0) };
        link.LinkClicked += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://kasib.af/register") { UseShellExecute = true });
        form.Controls.Add(link);

        Controls.Add(form);
        Controls.Add(side);
        AcceptButton = _go;
        var s = Store.I;
        _host.Text = s.Meta("last_host") ?? "";
        _email.Text = s.Meta("last_email") ?? s.Email;
        var saved = Secret.Unlock(s.Meta("saved_password"));
        _remember.Checked = saved != null;
        if (saved != null) _password.Text = saved;
        _host.ReadOnly = _email.ReadOnly = _again && _host.Text.Length > 0 && _email.Text.Length > 0;
        Shown += (_, _) =>
        {
            if (_host.Text.Length == 0) _host.Focus();
            else if (_email.Text.Length == 0) _email.Focus();
            else if (_password.Text.Length == 0) _password.Focus();
            else _go.Focus();
        };
    }

    private sealed record LangItem(string Code, string Label)
    {
        public override string ToString() => Label;
    }

    private async Task Go()
    {
        if (_host.Text.Trim().Length == 0 || !_email.Text.Contains('@') || _password.Text.Length == 0)
        {
            _error.Text = L.T("required");
            return;
        }
        var s = Store.I;
        if (!s.KeepsBooks(_host.Text, _email.Text) && s.Waiting > 0 && !Ui.Ask(this, L.T("other_account_waiting", ("n", s.Waiting)))) return;
        _go.Enabled = false;
        _go.Text = L.T("first_sync");
        _error.Text = "";
        UseWaitCursor = true;
        try
        {
            await Store.I.SignIn(_host.Text, _email.Text, _password.Text, _code.Visible ? _code.Text : null);
            Store.I.SetMeta("saved_password", _remember.Checked ? Secret.Lock(_password.Text) : null);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (ApiException e)
        {
            if (e.TwoStep)
            {
                _code.Visible = _codeLabel.Visible = true;
                _code.Focus();
            }
            _error.Text = e.Offline ? L.T("cannot_reach") : e.Locked ? L.T("locked") : e.Message;
        }
        catch (Exception e)
        {
            _error.Text = L.T("cannot_reach") + "\n" + e.Message;
        }
        finally
        {
            UseWaitCursor = false;
            _go.Enabled = true;
            _go.Text = L.T("sign_in");
        }
    }
}

/// <summary>One paper in full: what, with whom, how much, its state; cancel it, or send it again.</summary>
public sealed class PaperDialog : Form
{
    public PaperDialog(string key)
    {
        var s = Store.I;
        var p = s.Paper(key) ?? s.Papers(limit: 5000).FirstOrDefault(r => key.StartsWith("op:") && r.S("op") == key[3..]);
        Ui.Apply(this);
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(600, 520);
        BackColor = Color.White;
        if (p == null)
        {
            Text = L.T("paper");
            Controls.Add(new Label { Text = L.T("nothing_yet"), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
            return;
        }
        var kind = p.S("kind") ?? "";
        var cancelled = p.L("cancelled") == 1;
        var status = p.S("status");
        Text = L.T(kind) + (p.S("number") is { } n ? " " + n : "");
        var extra = p.S("extra") is { } x ? JsonNode.Parse(x) as JsonObject ?? new JsonObject() : new JsonObject();

        var band = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = cancelled ? Ui.Muted : Ui.Green };
        band.Controls.Add(new Label { Text = Ui.Money(p.L("amount"), p.IN("currency_id")) + (kind == "exchange" && p.LN("other_amount") is long oa ? "  →  " + Ui.Money(oa, p.IN("other_currency_id")) : ""), Dock = DockStyle.Fill, ForeColor = Color.White, Font = new Font(Ui.Font.FontFamily, 20f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, RightToLeft = RightToLeft.No });
        band.Controls.Add(new Label { Text = L.T(kind) + (cancelled ? " — " + L.T("status_cancelled") : ""), Dock = DockStyle.Top, Height = 30, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter });

        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(20, 12, 20, 12) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(string label, string? value)
        {
            if (string.IsNullOrEmpty(value)) return;
            grid.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(3, 6, 3, 6) });
            grid.Controls.Add(new Label { Text = value, AutoSize = true, Font = Ui.Bold, Margin = new Padding(3, 6, 3, 6), MaximumSize = new Size(380, 0) });
        }
        Row(L.T("number"), p.S("number"));
        Row(L.T("date"), Fmt.LongDate(p.S("date"), s.Shamsi, L.Rtl) + "  (" + s.Date(p.S("date")) + ")");
        Row(L.T("party"), s.PartyName(p.S("party_key")));
        Row(kind is "money_in" or "income" ? L.T("received_into") : kind is "transfer" or "exchange" ? L.T("from") : L.T("paid_from"), s.AccountName(p.IN("account_id")));
        Row(L.T("to"), s.AccountName(p.IN("other_account_id")));
        if (p.L("fee") > 0) Row(L.T("fee"), Ui.Money(p.L("fee"), p.IN("currency_id")));
        Row(L.T("due"), J.Str(extra["due"]) is { } due ? s.Date(due) : null);
        Row(L.T("note"), p.S("note"));
        Row(L.T("user"), p.S("by_name"));
        if (status is "pending" or "sent") Row(L.T("status"), L.T("status_pending"));
        if (status is "error" or "conflict") Row(L.T("status"), (status == "error" ? L.T("rejected_title") : L.T("status_conflict")) + (p.S("message") is { } m ? ": " + m : ""));

        var lines = extra["lines"] as JsonArray;
        DataGridView? linesGrid = null;
        if (lines is { Count: > 0 })
        {
            linesGrid = Ui.Grid();
            linesGrid.Columns.Add(Ui.Col("item", L.T("item"), 220));
            linesGrid.Columns.Add(Ui.Col("qty", L.T("qty"), 70, true));
            linesGrid.Columns.Add(Ui.Col("price", L.T("price"), 90, true));
            linesGrid.Columns.Add(Ui.Col("amount", L.T("amount"), 100, true));
            foreach (var l in lines.OfType<JsonObject>())
            {
                var itemKey = J.Str(l["item_key"]) ?? "s:" + J.Int(l["item_id"]);
                linesGrid.Rows.Add(s.ItemByKey(itemKey)?.Name ?? J.Str(l["description"]) ?? "", Fmt.Qty(Fmt.Thousandths(J.Str(l["qty"])) ?? 0), Fmt.Money(Fmt.Cents(J.Str(l["price"])) ?? 0), Fmt.Money(Fmt.Cents(J.Str(l["amount"])) ?? 0));
            }
            ClientSize = new Size(700, 640);
        }

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 56, Padding = new Padding(12, 10, 12, 10), BackColor = Ui.Paper };
        var close = new Button { Text = L.T("close"), AutoSize = true, MinimumSize = new Size(100, 32), DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(close);
        CancelButton = close;
        var canCancel = !cancelled && status != "cancel_pending" && (kind == "expense" ? s.Can("expenses") : s.Can("transactions"));
        // the customer told on WhatsApp: what was received or paid, and where the account stands
        if (kind is "money_in" or "money_out" && p.S("party_key") is { } partyKey && !cancelled)
        {
            var wa = new Button { Text = "✆ " + L.T("whatsapp"), AutoSize = true, MinimumSize = new Size(120, 32), BackColor = Color.FromArgb(37, 211, 102), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            wa.Click += (_, _) => Ui.WhatsApp(this, s.PartyByKey(partyKey)?.Phone, WhatsApp.PaperText(p));
            buttons.Controls.Add(wa);
        }
        if (status == "error")
        {
            var retry = new Button { Text = L.T("retry"), AutoSize = true, MinimumSize = new Size(110, 32) };
            retry.Click += (_, _) => { if (!Ui.MayRecord(this)) return; s.Retry(key[3..]); Close(); };
            buttons.Controls.Add(retry);
        }
        if (canCancel || status == "error")
        {
            var pending = key.StartsWith("op:") && status is "pending" or "error";
            var cancel = new Button { Text = pending ? L.T("remove_pending") : L.T("cancel_paper"), AutoSize = true, MinimumSize = new Size(130, 32), ForeColor = Ui.Red };
            cancel.Click += (_, _) =>
            {
                if (!pending && !Ui.MayRecord(this)) return;
                var reason = pending ? "" : Prompt.Ask(this, L.T("cancel_paper"), L.T("cancel_confirm") + "\n\n" + L.T("cancel_reason"));
                if (reason == null) return;
                s.CancelPaper(p, reason);
                Close();
            };
            buttons.Controls.Add(cancel);
        }

        if (linesGrid != null)
        {
            var box = new GroupBox { Text = L.T("lines"), Dock = DockStyle.Fill, Padding = new Padding(10) };
            box.Controls.Add(linesGrid);
            Controls.Add(box);
        }
        Controls.Add(grid);
        Controls.Add(band);
        Controls.Add(buttons);
    }
}

/// <summary>A short question with a text answer; null when the user stepped back.</summary>
public static class Prompt
{
    public static string? Ask(IWin32Window owner, string title, string text, string value = "")
    {
        using var f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ClientSize = new Size(460, 190), Icon = Ui.AppIcon() };
        Ui.Apply(f);
        var label = new Label { Text = text, Dock = DockStyle.Top, Height = 80, Padding = new Padding(14, 12, 14, 0) };
        var box = new TextBox { Text = value, Dock = DockStyle.Top, Margin = new Padding(14) };
        var panel = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(14, 4, 14, 4) };
        panel.Controls.Add(box);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 50, Padding = new Padding(10) };
        var back = new Button { Text = L.T("back"), DialogResult = DialogResult.Cancel, AutoSize = true };
        var ok = new Button { Text = L.T("ok"), DialogResult = DialogResult.OK, AutoSize = true };
        buttons.Controls.Add(back);
        buttons.Controls.Add(ok);
        f.Controls.Add(panel);
        f.Controls.Add(label);
        f.Controls.Add(buttons);
        f.AcceptButton = ok;
        f.CancelButton = back;
        return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
    }
}

/// <summary>Language and calendar.</summary>
public sealed class SettingsDialog : EntryDialog
{
    private readonly ComboBox _lang = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _calendar = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    public SettingsDialog() : base(L.T("settings"), allowNew: false)
    {
        _lang.Items.AddRange(new object[] { "دری", "پښتو", "English" });
        _lang.SelectedIndex = L.Lang switch { "fa" => 0, "ps" => 1, _ => 2 };
        _calendar.Items.AddRange(new object[] { L.T("shamsi"), L.T("gregorian") });
        _calendar.SelectedIndex = Store.I.Shamsi ? 0 : 1;
        AddRow(L.T("language"), _lang);
        AddRow(L.T("calendar"), _calendar);
        AddNote(new Label { Text = L.T("device_info", ("name", Store.I.UserName), ("business", Store.I.BusinessName)) + "\n" + Store.I.Host });
    }

    protected override string? Save()
    {
        Store.I.SetMeta("lang_chosen", "1");
        Store.I.SetCalendar(_calendar.SelectedIndex == 0);
        Store.I.SetLanguage(_lang.SelectedIndex switch { 0 => "fa", 1 => "ps", _ => "en" });
        return null;
    }
}

/// <summary>Changes from an offline device that met another change: both versions, and the owner's choice.</summary>
public sealed class ConflictsDialog : Form
{
    public ConflictsDialog()
    {
        var s = Store.I;
        Ui.Apply(this);
        Text = L.T("conflicts");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(760, 520);
        ShowInTaskbar = false;
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(14) };
        flow.Controls.Add(new Label { Text = L.T("conflicts_help"), AutoSize = true, MaximumSize = new Size(700, 0), ForeColor = Ui.Muted, Margin = new Padding(0, 0, 0, 10) });
        if (s.Conflicts.Count == 0) flow.Controls.Add(new Label { Text = L.T("nothing_yet"), AutoSize = true });
        foreach (var c in s.Conflicts)
        {
            var box = new GroupBox { Text = (J.Str(c["name"]) ?? "") + "  ·  " + (J.Str(c["user"]) ?? "") + "  ·  " + (J.Str(c["device"]) ?? ""), Width = 700, Height = 70 + ((c["fields"] as JsonObject)?.Count ?? 0) * 28 + 50, Padding = new Padding(10) };
            var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
            table.Controls.Add(new Label());
            table.Controls.Add(new Label { Text = L.T("in_books"), AutoSize = true, ForeColor = Ui.Muted });
            table.Controls.Add(new Label { Text = L.T("from_device"), AutoSize = true, ForeColor = Ui.Muted });
            foreach (var f in (c["fields"] as JsonObject ?? new JsonObject()))
            {
                table.Controls.Add(new Label { Text = L.Has(f.Key) ? L.T(f.Key) : f.Key, AutoSize = true });
                table.Controls.Add(new Label { Text = J.Str(f.Value?["server"]) ?? "—", AutoSize = true, Font = Ui.Bold });
                table.Controls.Add(new Label { Text = J.Str(f.Value?["device"]) ?? "—", AutoSize = true, Font = Ui.Bold, ForeColor = Ui.Green });
            }
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.LeftToRight };
            var id = J.Int(c["id"]) ?? 0;
            if (s.IsOwner)
            {
                foreach (var (choice, label) in new[] { ("server", L.T("keep_books")), ("device", L.T("use_device")) })
                {
                    var b = new Button { Text = label, AutoSize = true };
                    b.Click += async (_, _) =>
                    {
                        b.Enabled = false;
                        try { await s.ResolveConflict(id, choice); Close(); }
                        catch (Exception) { Ui.Error(this, L.T("cannot_reach")); b.Enabled = true; }
                    };
                    buttons.Controls.Add(b);
                }
            }
            else buttons.Controls.Add(new Label { Text = L.T("owner_chooses"), AutoSize = true, ForeColor = Ui.Muted });
            box.Controls.Add(buttons);
            box.Controls.Add(table);
            flow.Controls.Add(box);
        }
        Controls.Add(flow);
    }
}
