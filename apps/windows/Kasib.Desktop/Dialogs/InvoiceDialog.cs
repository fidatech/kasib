namespace Kasib.Desktop;

/// <summary>
/// A sale, a purchase or a return: the lines in a grid you type into (item, quantity, price),
/// a discount, what is paid now and into which box; the rest stays on the account.
/// </summary>
public sealed class InvoiceDialog : Form
{
    private readonly string _kind;
    private readonly bool _sale;
    private readonly Lookup<Party> _party = new();
    private readonly ComboBox _currency = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _warehouse = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly DateBox _date = new() { Width = 170 };
    private readonly DataGridView _grid = Ui.Grid();
    private readonly AmountBox _discount = new() { Width = 160 };
    private readonly AmountBox _paid = new() { Width = 160 };
    private readonly Lookup<MoneyAccount> _money = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly TextBox _note = new();
    private readonly Label _subtotal = new() { AutoSize = true, Font = Ui.Bold };
    private readonly Label _total = new() { AutoSize = true, Font = Ui.Big, ForeColor = Ui.Green };
    private readonly Label _credit = new() { AutoSize = true };
    private readonly Label _problem = new() { AutoSize = true, ForeColor = Ui.Red };
    private readonly List<Item> _items;
    private bool _paidTyped;
    private readonly Party _walkIn = new(new Data.Row { ["key"] = "", ["name"] = L.T("cash_customer"), ["is_active"] = 1L });

    public InvoiceDialog(string kind, string? partyKey = null)
    {
        _kind = kind;
        _sale = kind is "sale" or "sale_return";
        var s = Store.I;
        Ui.Apply(this);
        Text = L.T(kind);
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(980, 680);
        MinimumSize = new Size(860, 560);
        KeyPreview = true;
        ShowInTaskbar = false;
        BackColor = Color.White;

        _items = s.Items();
        var parties = s.Parties("party");
        _party.Fill(_sale ? new[] { _walkIn }.Concat(parties) : parties);
        _party.SelectedItem = partyKey != null ? _party.Items.Cast<Party>().FirstOrDefault(p => p.Key == partyKey) : _sale ? _walkIn : null;
        foreach (var c in s.Currencies.Where(c => c.IsActive)) _currency.Items.Add(c.Code);
        _currency.SelectedItem = s.Code(s.BaseCurrencyId);
        foreach (var w in s.Warehouses) _warehouse.Items.Add(new WarehouseItem(w.I("id"), w.S("name") ?? ""));
        if (_warehouse.Items.Count > 0) _warehouse.SelectedIndex = 0;
        FillMoney();

        // ---- the head
        var band = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Ui.Green };
        band.Controls.Add(new Label { Text = L.T(kind), Dock = DockStyle.Fill, ForeColor = Color.White, Font = Ui.Title, Padding = new Padding(16, 0, 16, 0), TextAlign = L.Rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft });
        var head = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(14, 10, 14, 6) };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        void Cell(string label, Control c)
        {
            head.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, ForeColor = Ui.Muted, Padding = new Padding(0, 6, 0, 0) });
            c.Dock = DockStyle.Fill;
            c.Margin = new Padding(3, 4, 12, 4);
            head.Controls.Add(c);
        }
        Cell(L.T("party"), _party);
        Cell(L.T("date"), _date);
        if (s.Currencies.Count(c => c.IsActive) > 1) Cell(L.T("currency"), _currency);
        if (s.Warehouses.Count > 1) Cell(L.T("warehouse"), _warehouse);

        // ---- the lines
        var itemCol = new DataGridViewComboBoxColumn { Name = "item", HeaderText = L.T("item"), FillWeight = 260, DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox, FlatStyle = FlatStyle.Flat };
        foreach (var it in _items) itemCol.Items.Add(it.Name);
        _grid.Columns.Add(Ui.Col("no", L.T("line_no"), 30, min: 36));
        _grid.Columns.Add(itemCol);
        _grid.Columns.Add(Ui.Col("stock", L.T("stock"), 70, number: true));
        _grid.Columns.Add(Ui.Col("qty", L.T("qty"), 80, number: true));
        _grid.Columns.Add(Ui.Col("price", L.T("price"), 100, number: true));
        _grid.Columns.Add(Ui.Col("amount", L.T("amount"), 110, number: true));
        _grid.ReadOnly = false;
        _grid.AllowUserToAddRows = true;
        _grid.AllowUserToDeleteRows = true;
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.Columns["no"]!.ReadOnly = true;
        _grid.Columns["stock"]!.ReadOnly = true;
        _grid.Columns["amount"]!.ReadOnly = true;
        _grid.CellValueChanged += (_, e) => LineChanged(e.RowIndex, e.ColumnIndex);
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewComboBoxCell) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _grid.RowsRemoved += (_, _) => Totals();
        _grid.DataError += (_, e) => e.ThrowException = false;
        _grid.EditingControlShowing += (_, e) =>
        {
            if (e.Control is ComboBox cb)
            {
                cb.DropDownStyle = ComboBoxStyle.DropDown;
                cb.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                cb.AutoCompleteSource = AutoCompleteSource.ListItems;
            }
        };
        var gridBox = new GroupBox { Text = L.T("lines"), Dock = DockStyle.Fill, Padding = new Padding(10) };
        gridBox.Controls.Add(_grid);

        // ---- the foot
        var foot = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 150, ColumnCount = 2, Padding = new Padding(14, 6, 14, 6) };
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void LeftRow(string label, Control c)
        {
            left.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Padding = new Padding(0, 6, 0, 0) });
            c.Margin = new Padding(3, 3, 3, 3);
            left.Controls.Add(c);
        }
        LeftRow(L.T("discount"), _discount);
        LeftRow(L.T("paid_now"), _paid);
        LeftRow(L.T("paid_into"), _money);
        LeftRow(L.T("note"), _note);
        _note.Dock = DockStyle.Fill;
        var right = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(10, 4, 10, 4), BackColor = Ui.Paper };
        right.Controls.Add(_subtotal);
        right.Controls.Add(_total);
        right.Controls.Add(_credit);
        right.Controls.Add(_problem);
        foot.Controls.Add(left);
        foot.Controls.Add(right);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 58, Padding = new Padding(14, 10, 14, 10), BackColor = Ui.Paper };
        var cancel = new Button { Text = L.T("cancel"), AutoSize = true, MinimumSize = new Size(100, 34), DialogResult = DialogResult.Cancel };
        var save = new Button { Text = L.T("save_close"), AutoSize = true, MinimumSize = new Size(140, 34), BackColor = Ui.Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = Ui.Bold };
        var item = new Button { Text = L.T("new_item"), AutoSize = true, MinimumSize = new Size(110, 34) };
        save.Click += (_, _) => TrySave();
        item.Click += (_, _) => NewItem();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        buttons.Controls.Add(item);
        CancelButton = cancel;

        Controls.Add(gridBox);
        Controls.Add(head);
        Controls.Add(band);
        Controls.Add(foot);
        Controls.Add(buttons);

        _party.SelectedIndexChanged += (_, _) => { SyncPaid(); Totals(); };
        _currency.SelectedIndexChanged += (_, _) => { FillMoney(); Totals(); };
        _discount.TextChanged += (_, _) => { SyncPaid(); Totals(); };
        _paid.KeyPress += (_, _) => _paidTyped = true;
        _paid.TextChanged += (_, _) => Totals();
        Totals();
    }

    private sealed record WarehouseItem(int Id, string Name)
    {
        public override string ToString() => Name;
    }

    private int CurrencyId => Store.I.Currencies.FirstOrDefault(c => c.Code == (_currency.SelectedItem as string))?.Id ?? Store.I.BaseCurrencyId;

    private void FillMoney()
    {
        var list = Store.I.MoneyAccounts(CurrencyId);
        _money.Fill(list);
        var def = Store.I.DefaultMoney(CurrencyId);
        _money.SelectedItem = _money.Items.Cast<MoneyAccount>().FirstOrDefault(m => m.AccountId == def?.AccountId);
    }

    private Item? ItemOf(int row) => _grid.Rows[row].Cells["item"].Value is string name ? _items.FirstOrDefault(i => i.Name == name) : null;

    private void LineChanged(int row, int col)
    {
        if (row < 0 || row >= _grid.Rows.Count) return;
        var r = _grid.Rows[row];
        if (_grid.Columns[col].Name == "item" && ItemOf(row) is { } it)
        {
            if (string.IsNullOrEmpty(r.Cells["qty"].Value as string)) r.Cells["qty"].Value = "1";
            r.Cells["price"].Value = Fmt.Plain(_sale ? it.SalePrice : it.CostPrice, 2).TrimEnd('0').TrimEnd('.');
            r.Cells["stock"].Value = it.TrackStock ? Fmt.Qty(it.Stock) + " " + it.Unit : "";
            if (it.TrackStock && it.Stock <= 0) r.Cells["stock"].Style.ForeColor = Ui.Red;
        }
        var qty = Fmt.Thousandths(r.Cells["qty"].Value as string);
        var price = Fmt.Cents(r.Cells["price"].Value as string);
        r.Cells["amount"].Value = qty != null && price != null ? Fmt.Money(Fmt.TimesQty(price.Value, qty.Value)) : "";
        r.Cells["no"].Value = (row + 1).ToString();
        SyncPaid();
        Totals();
    }

    private List<InvoiceLine> Lines()
    {
        var list = new List<InvoiceLine>();
        for (var i = 0; i < _grid.Rows.Count; i++)
        {
            if (_grid.Rows[i].IsNewRow) continue;
            var it = ItemOf(i);
            var qty = Fmt.Thousandths(_grid.Rows[i].Cells["qty"].Value as string);
            var price = Fmt.Cents(_grid.Rows[i].Cells["price"].Value as string);
            if (it != null && qty is > 0 && price is >= 0) list.Add(new InvoiceLine(it.Key, qty.Value, price.Value));
        }
        return list;
    }

    private long Total => Lines().Sum(l => l.Amount) - (_discount.Value ?? 0);

    private bool WalkIn => _party.Value == null || _party.Value.Key.Length == 0;

    private void SyncPaid()
    {
        if (_paidTyped) return;
        _paid.Value = WalkIn ? Math.Max(Total, 0) : null;
    }

    private void Totals()
    {
        var sub = Lines().Sum(l => l.Amount);
        _subtotal.Text = $"{L.T("subtotal")}: {Ui.Money(sub, CurrencyId)}";
        _total.Text = $"{L.T("total")}: {Ui.Money(Total, CurrencyId)}";
        _credit.Text = WalkIn ? "" : $"{L.T("left_to_pay")}: {Ui.Money(Total - (_paid.Value ?? 0), CurrencyId)}";
    }

    private void NewItem()
    {
        using var d = new ItemDialog();
        if (d.ShowDialog(this) != DialogResult.OK || d.SavedKey == null) return;
        var it = Store.I.ItemByKey(d.SavedKey);
        if (it == null) return;
        _items.Add(it);
        ((DataGridViewComboBoxColumn)_grid.Columns["item"]!).Items.Add(it.Name);
        var row = _grid.Rows.Add();
        _grid.Rows[row].Cells["item"].Value = it.Name;
        LineChanged(row, _grid.Columns["item"]!.Index);
    }

    private void TrySave()
    {
        _grid.EndEdit();
        var lines = Lines();
        var paid = _paid.Value ?? 0;
        string? problem = null;
        if (lines.Count == 0) problem = L.T("add_one_line");
        else if (Total <= 0) problem = L.T("bad_amount");
        else if (paid > Total) problem = L.T("paid_too_much");
        else if (WalkIn && paid != Total) problem = L.T("cash_pays_full");
        else if (paid > 0 && _money.Value == null) problem = L.T("choose_money");
        else if (!_date.Valid || string.CompareOrdinal(_date.Iso, Fmt.Today()) > 0) problem = L.T("future_date");
        if (problem != null)
        {
            _problem.Text = problem;
            System.Media.SystemSounds.Beep.Play();
            return;
        }
        if (!Ui.MayRecord(this)) return;
        Store.I.RecordInvoice(_kind, WalkIn ? null : _party.Value!.Key, CurrencyId, lines, _discount.Value ?? 0, paid, paid > 0 ? _money.Value : null,
            (_warehouse.SelectedItem as WarehouseItem)?.Id, _date.Iso, _note.Text.Trim());
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Control && e.KeyCode == Keys.S) { TrySave(); e.SuppressKeyPress = true; }
        if (e.Control && e.KeyCode == Keys.I) { NewItem(); e.SuppressKeyPress = true; }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_party.Value != null) { _grid.Focus(); _grid.CurrentCell = _grid.Rows[0].Cells["item"]; }
        else _party.Focus();
    }
}
