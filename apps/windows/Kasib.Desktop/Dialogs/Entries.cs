using System.Text.Json.Nodes;

namespace Kasib.Desktop;

/// <summary>Money in from an account, or money out to one.</summary>
public sealed class MoneyDialog : EntryDialog
{
    private readonly string _kind;
    private readonly Lookup<Party> _party = new();
    private readonly AmountBox _amount = new();
    private readonly Lookup<MoneyAccount> _money = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateBox _date = new();
    private readonly DateBox _due = new();
    private readonly CheckBox _hasDue = new() { Text = L.T("due"), AutoSize = true };
    private readonly TextBox _note = new();
    private readonly Label _balance = new();
    private readonly CheckBox _whatsapp = new() { AutoSize = true };

    public MoneyDialog(string kind, string? partyKey = null) : base(L.T(kind))
    {
        _kind = kind;
        var s = Store.I;
        _party.Fill(s.Parties("party"), partyKey == null ? null : s.Parties("party").FirstOrDefault(p => p.Key == partyKey));
        if (partyKey != null) _party.SelectedItem = _party.Items.Cast<Party>().FirstOrDefault(p => p.Key == partyKey);
        _money.Fill(s.MoneyAccounts());
        var def = s.DefaultMoney();
        _money.SelectedItem = _money.Items.Cast<MoneyAccount>().FirstOrDefault(m => m.AccountId == def?.AccountId);
        AddRow(L.T("party"), _party);
        AddNote(_balance);
        AddRow(L.T("amount"), _amount);
        AddRow(kind == "money_in" ? L.T("received_into") : L.T("paid_from"), _money);
        AddRow(L.T("date"), _date);
        if (kind == "money_in")
        {
            var duePanel = new FlowLayoutPanel { AutoSize = true, FlowDirection = L.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, WrapContents = false };
            _due.Width = 200;
            _due.Enabled = false;
            duePanel.Controls.Add(_hasDue);
            duePanel.Controls.Add(_due);
            _hasDue.CheckedChanged += (_, _) => _due.Enabled = _hasDue.Checked;
            AddRow("", duePanel);
        }
        AddRow(L.T("note"), _note);
        _whatsapp.Text = L.T("send_whatsapp_after");
        _whatsapp.Checked = s.Meta("wa_after_" + kind) == "1";
        _whatsapp.CheckedChanged += (_, _) => s.SetMeta("wa_after_" + kind, _whatsapp.Checked ? "1" : "0");
        AddRow("", _whatsapp);
        _party.SelectedIndexChanged += (_, _) => ShowBalance();
        _money.SelectedIndexChanged += (_, _) => ShowBalance();
        ShowBalance();
    }

    private void ShowBalance()
    {
        var p = _party.Value;
        var m = _money.Value;
        if (p == null || m == null) { _balance.Text = ""; return; }
        var now = p.Balances.GetValueOrDefault(m.CurrencyId);
        _balance.Text = now == 0 ? L.T("settled") : L.T("balance_now", ("value", $"{Ui.Money(Math.Abs(now), m.CurrencyId)} {(now > 0 ? L.T("owes_you") : L.T("you_owe_him"))}"));
        _balance.ForeColor = now > 0 ? Ui.Green : now < 0 ? Ui.Red : Ui.Muted;
    }

    protected override string? Save()
    {
        var p = _party.Value;
        if (p == null) { _party.Focus(); return L.T("choose_party"); }
        if (_amount.Value is not > 0) { _amount.Focus(); return L.T("bad_amount"); }
        if (_money.Value == null) return L.T("choose_money");
        if (!_date.Valid) return L.T("invalid_date");
        if (string.CompareOrdinal(_date.Iso, Fmt.Today()) > 0) return L.T("future_date");
        var op = Store.I.RecordMoney(_kind, p.Key, _money.Value, _amount.Value.Value, _date.Iso, _note.Text.Trim(), _hasDue.Checked ? _due.Iso : null);
        if (_whatsapp.Checked && Store.I.Paper("op:" + op) is { } paper) Ui.WhatsApp(this, p.Phone, WhatsApp.PaperText(paper));
        return null;
    }

    protected override void Clear()
    {
        _amount.Text = "";
        _note.Text = "";
        _party.SelectedIndex = -1;
        _party.Text = "";
        _hasDue.Checked = false;
    }
}

/// <summary>Money moved between two boxes, banks or sarafs of one currency.</summary>
public sealed class TransferDialog : EntryDialog
{
    private readonly Lookup<MoneyAccount> _from = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Lookup<MoneyAccount> _to = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly AmountBox _amount = new();
    private readonly AmountBox _fee = new();
    private readonly DateBox _date = new();
    private readonly TextBox _note = new();

    public TransferDialog() : base(L.T("transfer"))
    {
        var all = Store.I.MoneyAccounts();
        _from.Fill(all);
        _to.Fill(all);
        AddRow(L.T("from"), _from);
        AddRow(L.T("to"), _to);
        AddRow(L.T("amount"), _amount);
        AddRow(L.T("fee"), _fee);
        AddRow(L.T("date"), _date);
        AddRow(L.T("note"), _note);
    }

    protected override string? Save()
    {
        var f = _from.Value;
        var t = _to.Value;
        if (f == null || t == null || f.AccountId == t.AccountId || f.CurrencyId != t.CurrencyId) return L.T("same_box");
        if (_amount.Value is not > 0) return L.T("bad_amount");
        if (!_date.Valid || string.CompareOrdinal(_date.Iso, Fmt.Today()) > 0) return L.T("future_date");
        Store.I.RecordTransfer(f, t, _amount.Value.Value, _fee.Value ?? 0, _date.Iso, _note.Text.Trim());
        return null;
    }

    protected override void Clear()
    {
        _amount.Text = "";
        _fee.Text = "";
        _note.Text = "";
    }
}

/// <summary>One currency given, another received; the rate of the business is offered.</summary>
public sealed class ExchangeDialog : EntryDialog
{
    private readonly Lookup<MoneyAccount> _from = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Lookup<MoneyAccount> _to = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly AmountBox _given = new();
    private readonly AmountBox _received = new();
    private readonly Label _rate = new();
    private readonly DateBox _date = new();
    private readonly TextBox _note = new();
    private bool _typed;

    public ExchangeDialog() : base(L.T("exchange"))
    {
        var all = Store.I.MoneyAccounts();
        _from.Fill(all);
        _to.Fill(all);
        var def = Store.I.DefaultMoney();
        _from.SelectedItem = _from.Items.Cast<MoneyAccount>().FirstOrDefault(m => m.AccountId == def?.AccountId);
        AddRow(L.T("given"), _from);
        AddRow(L.T("amount"), _given);
        AddRow(L.T("received"), _to);
        AddRow(L.T("amount"), _received);
        AddNote(_rate);
        AddRow(L.T("date"), _date);
        AddRow(L.T("note"), _note);
        _from.SelectedIndexChanged += (_, _) => Suggest();
        _to.SelectedIndexChanged += (_, _) => Suggest();
        _given.TextChanged += (_, _) => Suggest();
        _received.KeyPress += (_, _) => _typed = true;
        _received.TextChanged += (_, _) => ShowRate();
    }

    private void Suggest()
    {
        if (!_typed && _from.Value is { } f && _to.Value is { } t && _given.Value is { } g)
        {
            var r = Store.I.Convert(g, f.CurrencyId, t.CurrencyId);
            _received.Value = r;
        }
        ShowRate();
    }

    private void ShowRate()
    {
        if (_from.Value is { } f && _to.Value is { } t && _given.Value is > 0 && _received.Value is > 0)
        {
            var rate = (decimal)_received.Value.Value / _given.Value.Value;
            _rate.Text = L.T("rate_used", ("from", Store.I.Code(f.CurrencyId)), ("rate", rate.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)), ("to", Store.I.Code(t.CurrencyId)));
        }
        else _rate.Text = "";
    }

    protected override string? Save()
    {
        var f = _from.Value;
        var t = _to.Value;
        if (f == null || t == null || f.CurrencyId == t.CurrencyId) return L.T("same_currency");
        if (_given.Value is not > 0 || _received.Value is not > 0) return L.T("bad_amount");
        if (!_date.Valid || string.CompareOrdinal(_date.Iso, Fmt.Today()) > 0) return L.T("future_date");
        Store.I.RecordExchange(f, t, _given.Value.Value, _received.Value.Value, _date.Iso, _note.Text.Trim());
        return null;
    }

    protected override void Clear()
    {
        _typed = false;
        _given.Text = "";
        _received.Text = "";
        _note.Text = "";
    }
}

/// <summary>An expense paid, or income received, under a category.</summary>
public sealed class ExpenseDialog : EntryDialog
{
    private readonly string _kind;
    private readonly Lookup<Category> _category = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly AmountBox _amount = new();
    private readonly Lookup<MoneyAccount> _money = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateBox _date = new();
    private readonly TextBox _note = new();

    public ExpenseDialog(string kind) : base(L.T(kind))
    {
        _kind = kind;
        _category.Fill(Store.I.Categories.Where(c => c.Nature == kind));
        if (_category.Items.Count > 0) _category.SelectedIndex = 0;
        _money.Fill(Store.I.MoneyAccounts());
        var def = Store.I.DefaultMoney();
        _money.SelectedItem = _money.Items.Cast<MoneyAccount>().FirstOrDefault(m => m.AccountId == def?.AccountId);
        AddRow(L.T("category"), _category);
        AddRow(L.T("amount"), _amount);
        AddRow(kind == "income" ? L.T("received_into") : L.T("paid_from"), _money);
        AddRow(L.T("date"), _date);
        AddRow(L.T("note"), _note);
    }

    protected override Control? FirstField() => _amount;

    protected override string? Save()
    {
        if (_category.Value == null) return L.T("category");
        if (_amount.Value is not > 0) return L.T("bad_amount");
        if (_money.Value == null) return L.T("choose_money");
        if (!_date.Valid || string.CompareOrdinal(_date.Iso, Fmt.Today()) > 0) return L.T("future_date");
        Store.I.RecordExpense(_kind, _category.Value, _money.Value, _amount.Value.Value, _date.Iso, _note.Text.Trim());
        return null;
    }

    protected override void Clear()
    {
        _amount.Text = "";
        _note.Text = "";
    }
}

/// <summary>A new account, or a change to one.</summary>
public sealed class PartyDialog : EntryDialog
{
    private readonly Party? _party;
    private readonly TextBox _name = new();
    private readonly TextBox _phone = new() { RightToLeft = RightToLeft.No };
    private readonly ComboBox _group = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _address = new();
    private readonly AmountBox _limit = new();
    private readonly TextBox _notes = new() { Multiline = true, Height = 60 };
    private readonly CheckBox _active = new() { Text = L.T("in_use"), Checked = true, AutoSize = true };

    public string? SavedKey { get; private set; }

    public PartyDialog(Party? party = null, int? groupId = null) : base(party == null ? L.T("new_account") : party.Name, allowNew: party == null)
    {
        _party = party;
        var s = Store.I;
        foreach (var g in s.Groups.Where(g => g.IsActive && s.MayGroup(g) && (party != null || !g.IsMoney || s.Can("accounts")))) _group.Items.Add(g);
        _group.SelectedItem = _group.Items.Cast<Group>().FirstOrDefault(g => g.Id == (party?.GroupId ?? groupId)) ?? _group.Items.Cast<Group>().FirstOrDefault(g => !g.IsMoney);
        _name.Text = party?.Name ?? "";
        _phone.Text = party?.Phone ?? "";
        _address.Text = party?.Address ?? "";
        _notes.Text = party?.Notes ?? "";
        _limit.Value = party?.CreditLimit is { } cl ? Fmt.Cents(cl) : null;
        _active.Checked = party?.IsActive ?? true;
        AddRow(L.T("name"), _name);
        AddRow(L.T("phone"), _phone);
        AddRow(L.T("group"), _group);
        AddRow(L.T("address"), _address);
        AddRow(L.T("credit_limit"), _limit);
        AddRow(L.T("notes"), _notes, 60);
        if (party != null) AddRow("", _active);
    }

    protected override string? Save()
    {
        if (_name.Text.Trim().Length == 0) { _name.Focus(); return L.T("required"); }
        if (_group.SelectedItem is not Group g) return L.T("group");
        var values = new JsonObject
        {
            ["name"] = _name.Text.Trim(),
            ["phone"] = Fmt.LatinDigits(_phone.Text.Trim()) is { Length: > 0 } ph ? ph : null,
            ["address"] = _address.Text.Trim() is { Length: > 0 } a ? a : null,
            ["notes"] = _notes.Text.Trim() is { Length: > 0 } n ? n : null,
            ["credit_limit"] = _limit.Value is long l ? Fmt.PlainMoney(l) : null,
            ["group"] = g.Id,
        };
        if (_party != null) values["is_active"] = _active.Checked;
        SavedKey = Store.I.SaveParty(_party, values);
        return null;
    }

    protected override void Clear()
    {
        _name.Text = _phone.Text = _address.Text = _notes.Text = _limit.Text = "";
    }
}

/// <summary>A new item, or a change to one.</summary>
public sealed class ItemDialog : EntryDialog
{
    private readonly Item? _item;
    private readonly TextBox _name = new();
    private readonly TextBox _code = new() { RightToLeft = RightToLeft.No };
    private readonly ComboBox _unit = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly AmountBox _sale = new();
    private readonly AmountBox _cost = new();
    private readonly CheckBox _track = new() { Text = L.T("track_stock"), Checked = true, AutoSize = true };
    private readonly AmountBox _reorder = new() { Places = 3 };
    private readonly CheckBox _active = new() { Text = L.T("in_use"), Checked = true, AutoSize = true };

    public string? SavedKey { get; private set; }

    public ItemDialog(Item? item = null) : base(item == null ? L.T("new_item") : item.Name, allowNew: item == null)
    {
        _item = item;
        var s = Store.I;
        foreach (var u in s.Units) _unit.Items.Add(u.S("name")!);
        var unit = item?.Unit ?? (s.Units.FirstOrDefault()?.S("name") ?? "pcs");
        if (!_unit.Items.Contains(unit)) _unit.Items.Insert(0, unit);
        _unit.SelectedItem = unit;
        _name.Text = item?.Name ?? "";
        _code.Text = item?.Code ?? "";
        if (item != null)
        {
            _sale.Value = item.SalePrice;
            _cost.Value = item.CostPrice;
            _reorder.Value = item.Reorder;
            _track.Checked = item.TrackStock;
            _active.Checked = item.IsActive;
        }
        var baseCode = s.Code(s.BaseCurrencyId);
        AddRow(L.T("name"), _name);
        AddRow(L.T("code"), _code);
        AddRow(L.T("unit"), _unit);
        AddRow(L.T("sale_price") + " (" + baseCode + ")", _sale);
        AddRow(L.T("cost_price") + " (" + baseCode + ")", _cost);
        AddRow("", _track);
        AddRow(L.T("reorder"), _reorder);
        if (item != null) AddRow("", _active);
    }

    protected override string? Save()
    {
        if (_name.Text.Trim().Length == 0) return L.T("required");
        var values = new JsonObject
        {
            ["name"] = _name.Text.Trim(),
            ["code"] = Fmt.LatinDigits(_code.Text.Trim()) is { Length: > 0 } c ? c : null,
            ["unit"] = _unit.SelectedItem?.ToString() ?? "pcs",
            ["sale_price"] = Fmt.PlainMoney(_sale.Value ?? 0),
            ["cost_price"] = Fmt.PlainMoney(_cost.Value ?? 0),
            ["reorder_level"] = _reorder.Value is long r ? Fmt.PlainQty(r) : null,
            ["track_stock"] = _track.Checked,
        };
        if (_item != null) values["is_active"] = _active.Checked;
        SavedKey = Store.I.SaveItem(_item, values);
        return null;
    }

    protected override void Clear()
    {
        _name.Text = _code.Text = _sale.Text = _cost.Text = _reorder.Text = "";
    }
}
