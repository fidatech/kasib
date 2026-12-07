using System.Drawing.Printing;
using System.Text.Json.Nodes;
using Kasib.Data;

namespace Kasib.Desktop;

/// <summary>
/// The till (POS), without internet: products by picture and shelf, a USB barcode scanner or a search,
/// the cart, payment from one or more boxes in any currency, the rest on the account of a customer,
/// sales held and taken up again, a receipt on any printer (80 mm, 58 mm or A4) and WhatsApp.
/// </summary>
public sealed class TillView : View
{
    private readonly TextBox _find = new() { Font = new Font("Segoe UI", 13f) };
    private readonly FlowLayoutPanel _shelves = new() { Dock = DockStyle.Top, Height = 44, WrapContents = false, AutoScroll = true, Padding = new Padding(8, 6, 8, 2), BackColor = Ui.Paper };
    private readonly FlowLayoutPanel _products = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8), BackColor = Ui.Paper };
    private readonly Lookup<PartyChoice> _party = new() { Dock = DockStyle.Top };
    private readonly ComboBox _currency = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _warehouse = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly DataGridView _cart = Ui.Grid();
    private readonly AmountBox _discount = new() { Width = 130 };
    private readonly Label _subtotal = new() { AutoSize = true, Font = Ui.Bold };
    private readonly Label _total = new() { AutoSize = true, Font = new Font("Segoe UI", 20f, FontStyle.Bold), ForeColor = Ui.Green, RightToLeft = RightToLeft.No };
    private readonly Button _held = new() { AutoSize = true, Height = 40 };
    private readonly List<CartLine> _lines = [];
    private string _shelf = "";
    private List<Item> _items = [];
    private int _saleCurrency;

    public override string Title => L.T("pos");
    public override string Key => "till";
    protected override DataGridView? Printed => _cart;

    private sealed class CartLine(Item item, long qty, long price)
    {
        public Item Item { get; } = item;
        public long Qty { get; set; } = qty;
        public long Price { get; set; } = price;
        public long Amount => Fmt.TimesQty(Price, Qty);
    }

    private sealed record PartyChoice(Party? Party)
    {
        public override string ToString() => Party?.ToString() ?? L.T("cash_customer");
    }

    public TillView()
    {
        var s = Store.I;
        Grid.Visible = false;
        Controls.Remove(Grid);
        Foot.Visible = false;
        _saleCurrency = s.BaseCurrencyId;

        // ------------------------------------------------ the products
        _find.PlaceholderText = L.T("scan_or_search");
        _find.Dock = DockStyle.Fill;
        var findWrap = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(10, 8, 10, 4), BackColor = Ui.Paper };
        findWrap.Controls.Add(_find);
        _find.TextChanged += (_, _) => FillProducts();
        _find.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddByCode(); }
            if (e.KeyCode == Keys.F12) { e.SuppressKeyPress = true; Pay(); }
        };
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_products);
        left.Controls.Add(_shelves);
        left.Controls.Add(findWrap);

        // ------------------------------------------------ the cart
        var right = new Panel { Dock = L.Rtl ? DockStyle.Left : DockStyle.Right, Width = 460, BackColor = Color.White, Padding = new Padding(10) };
        var choose = new TableLayoutPanel { Dock = DockStyle.Top, Height = 76, ColumnCount = 2 };
        choose.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        choose.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        choose.Controls.Add(_party, 0, 0);
        choose.SetColumnSpan(_party, 2);
        choose.Controls.Add(_currency, 0, 1);
        choose.Controls.Add(_warehouse, 1, 1);
        _party.Fill(new[] { new PartyChoice(null) }.Concat(s.Parties("party").Where(p => !p.IsSystem).Select(p => new PartyChoice(p))));
        _party.SelectedIndex = 0;
        _currency.DisplayMember = "Code";
        foreach (var c in s.Currencies.Where(c => c.IsActive)) _currency.Items.Add(c);
        _currency.SelectedItem = s.Currencies.FirstOrDefault(c => c.Id == s.BaseCurrencyId);
        _currency.SelectedIndexChanged += (_, _) => ChangeCurrency();
        foreach (var w in s.Warehouses) _warehouse.Items.Add(new WarehouseChoice(w.I("id"), w.S("name") ?? ""));
        if (_warehouse.Items.Count > 0) _warehouse.SelectedIndex = 0;
        _warehouse.Visible = _warehouse.Items.Count > 1;
        _currency.Visible = _currency.Items.Count > 1;

        _cart.Dock = DockStyle.Fill;
        _cart.ReadOnly = false;
        _cart.Columns.Add(Ui.Col("name", L.T("item"), 170));
        var qty = Ui.Col("qty", L.T("qty_short"), 60, true);
        qty.ReadOnly = false;
        _cart.Columns.Add(qty);
        var price = Ui.Col("price", L.T("price"), 80, true);
        price.ReadOnly = false;
        _cart.Columns.Add(price);
        _cart.Columns.Add(Ui.Col("amount", L.T("amount"), 90, true));
        var remove = new DataGridViewButtonColumn { Name = "remove", HeaderText = "", Text = "✕", UseColumnTextForButtonValue = true, Width = 34, FillWeight = 20 };
        _cart.Columns.Add(remove);
        foreach (DataGridViewColumn c in _cart.Columns) if (c.Name is "name" or "amount") c.ReadOnly = true;
        _cart.CellEndEdit += (_, e) => EditLine(e.RowIndex, e.ColumnIndex);
        _cart.CellContentClick += (_, e) => { if (e.RowIndex >= 0 && _cart.Columns[e.ColumnIndex].Name == "remove") { _lines.RemoveAt(e.RowIndex); ShowCart(); } };
        _cart.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete && _cart.CurrentRow is { } r && !_cart.IsCurrentCellInEditMode) { _lines.RemoveAt(r.Index); ShowCart(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.F12) { e.SuppressKeyPress = true; Pay(); }
        };
        // a scanner types into whatever is in front: the letters go to the search box
        _cart.KeyPress += (_, e) => { if (!_cart.IsCurrentCellInEditMode && !char.IsControl(e.KeyChar)) { _find.Focus(); _find.AppendText(e.KeyChar.ToString()); e.Handled = true; } };

        var sums = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 196, ColumnCount = 2 };
        sums.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        sums.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        sums.Controls.Add(new Label { Text = L.T("subtotal"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 8, 0, 0) }, 0, 0);
        sums.Controls.Add(_subtotal, 1, 0);
        sums.Controls.Add(new Label { Text = L.T("discount"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 8, 0, 0) }, 0, 1);
        sums.Controls.Add(_discount, 1, 1);
        sums.Controls.Add(new Label { Text = L.T("total"), AutoSize = true, Font = Ui.Title, Margin = new Padding(0, 10, 0, 0) }, 0, 2);
        sums.Controls.Add(_total, 1, 2);
        _discount.TextChanged += (_, _) => ShowTotals();
        var buttons = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 58, ColumnCount = 4 };
        foreach (var w in new[] { 20f, 22f, 18f, 40f }) buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, w));
        Button Big(string text, Color back, Color fore, Action click)
        {
            var b = new Button { Text = text, Dock = DockStyle.Fill, Height = 46, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Font = Ui.Bold, Margin = new Padding(3) };
            b.FlatAppearance.BorderColor = back == Color.White ? Ui.Line : back;
            b.Click += (_, _) => click();
            return b;
        }
        buttons.Controls.Add(Big(L.T("hold"), Color.White, Ui.Ink, Hold), 0, 0);
        _held.Dock = DockStyle.Fill;
        _held.FlatStyle = FlatStyle.Flat;
        _held.BackColor = Color.White;
        _held.FlatAppearance.BorderColor = Ui.Line;
        _held.Click += (_, _) => Resume();
        buttons.Controls.Add(_held, 1, 0);
        buttons.Controls.Add(Big(L.T("clear"), Color.White, Ui.Red, () => { if (_lines.Count == 0 || Ui.Ask(FindForm(), L.T("clear") + "?")) NewSale(); }), 2, 0);
        buttons.Controls.Add(Big(L.T("pay") + "  F12", Color.FromArgb(43, 108, 176), Color.White, Pay), 3, 0);

        right.Controls.Add(_cart);
        right.Controls.Add(choose);
        right.Controls.Add(sums);
        right.Controls.Add(buttons);

        Controls.Add(left);
        Controls.Add(right);
        left.BringToFront();
        // the cart takes about two fifths of the till, the products the rest
        Resize += (_, _) => right.Width = Math.Clamp((int)(Width * 0.4), 330, 520);
        HandleCreated += (_, _) => BeginInvoke(new Action(() => _find.Focus()));
    }

    private sealed record WarehouseChoice(int Id, string Name)
    {
        public override string ToString() => Name;
    }

    public override void Reload()
    {
        _items = Store.I.Items().ToList();
        // the shelves: one button for each category
        _shelves.Controls.Clear();
        var shelves = _items.Select(i => i.Category).Where(c => c.Length > 0).Distinct().OrderBy(c => c).ToList();
        _shelves.Visible = shelves.Count > 0;
        foreach (var shelf in new[] { "" }.Concat(shelves))
        {
            var b = new Button { Text = shelf.Length == 0 ? L.T("all") : shelf, AutoSize = true, Height = 32, FlatStyle = FlatStyle.Flat, Margin = new Padding(3, 0, 3, 0), BackColor = shelf == _shelf ? Ui.Green : Color.White, ForeColor = shelf == _shelf ? Color.White : Ui.Ink };
            b.FlatAppearance.BorderColor = Ui.Line;
            b.Click += (_, _) => { _shelf = shelf; Reload(); };
            _shelves.Controls.Add(b);
        }
        FillProducts();
        ShowCart();
    }

    private void FillProducts()
    {
        var find = Fmt.LatinDigits(_find.Text.Trim());
        var list = _items.Where(i => (_shelf.Length == 0 || i.Category == _shelf) && (find.Length == 0 || i.Name.Contains(find, StringComparison.CurrentCultureIgnoreCase) || i.Code.Contains(find, StringComparison.OrdinalIgnoreCase))).Take(300).ToList();
        _products.SuspendLayout();
        foreach (var c in _products.Controls.Cast<Control>().ToList()) { _products.Controls.Remove(c); c.Dispose(); }
        foreach (var item in list) _products.Controls.Add(Tile(item));
        _products.ResumeLayout();
    }

    private Control Tile(Item item)
    {
        var s = Store.I;
        var tile = new Panel { Width = 150, Height = 186, Margin = new Padding(5), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
        var pic = new PictureBox { Dock = DockStyle.Top, Height = 104, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(232, 243, 238) };
        var letter = new Label { Text = item.Name.Length > 0 ? item.Name[..1].ToUpperInvariant() : "?", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 28f, FontStyle.Bold), ForeColor = Ui.Green, BackColor = Color.Transparent };
        pic.Controls.Add(letter);
        var name = new Label { Text = item.Name, Dock = DockStyle.Top, Height = 38, TextAlign = ContentAlignment.MiddleCenter, Font = Ui.Bold, AutoEllipsis = true };
        var price = new Label { Text = Ui.Money(Price(item), _saleCurrency), Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Ui.Green, Font = Ui.Bold };
        var stock = new Label { Text = item.TrackStock ? L.T("in_stock", ("n", Fmt.Qty(item.Stock) + " " + item.Unit)) : "", Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopCenter, ForeColor = item.TrackStock && item.Stock <= 0 ? Ui.Red : Ui.Muted, Font = Ui.Small };
        tile.Controls.Add(stock);
        tile.Controls.Add(price);
        tile.Controls.Add(name);
        tile.Controls.Add(pic);
        void Add(object? _, EventArgs __) => AddItem(item);
        foreach (var c in new Control[] { tile, pic, letter, name, price, stock }) c.Click += Add;
        // the picture comes from the computer, or from the server the first time
        _ = s.Picture(item).ContinueWith(t =>
        {
            if (t.Result is not { } file || tile.IsDisposed) return;
            try
            {
                var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(file)));
                tile.BeginInvoke(new Action(() => { if (!pic.IsDisposed) { pic.Image = img; letter.Visible = false; } }));
            }
            catch (Exception) { /* a broken picture: the letter stays */ }
        }, TaskScheduler.Default);
        return tile;
    }

    /// <summary>The price of a product in the currency of the sale.</summary>
    private long Price(Item item) => Store.I.Convert(item.SalePrice, Store.I.BaseCurrencyId, _saleCurrency) ?? item.SalePrice;

    private void AddByCode()
    {
        var code = Fmt.LatinDigits(_find.Text.Trim());
        if (code.Length == 0) return;
        var exact = _items.FirstOrDefault(i => i.Code.Length > 0 && string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
        var only = _products.Controls.Count == 1 ? _items.FirstOrDefault(i => i.Name.Contains(code, StringComparison.CurrentCultureIgnoreCase) || i.Code.Contains(code, StringComparison.OrdinalIgnoreCase)) : null;
        if ((exact ?? only) is { } item)
        {
            AddItem(item);
            _find.Text = "";
        }
        else
        {
            System.Media.SystemSounds.Beep.Play();
            _find.SelectAll();
        }
    }

    /// <summary>For the screenshots of the build: a few products in the cart.</summary>
    public void AddForShots(int count)
    {
        foreach (var it in _items.Take(count)) AddItem(it);
    }

    public void PayForShots() => BeginInvoke(new Action(Pay));

    private void AddItem(Item item)
    {
        var line = _lines.FirstOrDefault(l => l.Item.Key == item.Key);
        if (line != null) line.Qty += 1000;
        else _lines.Add(new CartLine(item, 1000, Price(item)));
        ShowCart();
        _find.Focus();
    }

    private void EditLine(int row, int col)
    {
        if (row < 0 || row >= _lines.Count) return;
        var text = _cart.Rows[row].Cells[col].Value?.ToString();
        var name = _cart.Columns[col].Name;
        if (name == "qty" && Fmt.Thousandths(text) is long q) { if (q <= 0) _lines.RemoveAt(row); else _lines[row].Qty = q; }
        if (name == "price" && Fmt.Cents(text) is long p && p >= 0) _lines[row].Price = p;
        BeginInvoke(new Action(ShowCart));
    }

    private void ShowCart()
    {
        _cart.Rows.Clear();
        foreach (var l in _lines) _cart.Rows.Add(l.Item.Name, Fmt.Qty(l.Qty), Fmt.Money(l.Price), Fmt.Money(l.Amount));
        if (_cart.Rows.Count > 0) _cart.CurrentCell = _cart.Rows[^1].Cells[0];
        ShowTotals();
        _held.Text = L.T("held_sales") + $" ({Held().Count})";
    }

    private long Subtotal => _lines.Sum(l => l.Amount);
    private long Discount => Math.Min(_discount.Value ?? 0, Subtotal);
    private long Total => Subtotal - Discount;

    private void ShowTotals()
    {
        _subtotal.Text = Ui.Money(Subtotal, _saleCurrency);
        _total.Text = Ui.Money(Total, _saleCurrency);
    }

    private void ChangeCurrency()
    {
        if (_currency.SelectedItem is not Currency c || c.Id == _saleCurrency) return;
        foreach (var l in _lines) l.Price = Store.I.Convert(l.Price, _saleCurrency, c.Id) ?? l.Price;
        _saleCurrency = c.Id;
        FillProducts();
        ShowCart();
    }

    private void NewSale()
    {
        _lines.Clear();
        _discount.Text = "";
        _party.SelectedIndex = 0;
        ShowCart();
        _find.Focus();
    }

    // ------------------------------------------------ held sales

    private static List<JsonObject> Held() =>
        Store.I.Meta("pos_held") is { } h ? (JsonNode.Parse(h) as JsonArray ?? []).OfType<JsonObject>().ToList() : [];

    private static void SaveHeld(List<JsonObject> held)
    {
        var a = new JsonArray();
        foreach (var h in held) a.Add(h.DeepClone());
        Store.I.SetMeta("pos_held", a.ToJsonString());
    }

    private void Hold()
    {
        if (_lines.Count == 0) return;
        var held = Held();
        var lines = new JsonArray();
        foreach (var l in _lines) lines.Add(new JsonObject { ["item"] = l.Item.Key, ["qty"] = l.Qty, ["price"] = l.Price });
        held.Add(new JsonObject
        {
            ["at"] = DateTime.Now.ToString("HH:mm"), ["party"] = (_party.Value?.Party)?.Key, ["currency"] = _saleCurrency, ["discount"] = _discount.Value ?? 0,
            ["total"] = Total, ["lines"] = lines,
        });
        SaveHeld(held);
        NewSale();
    }

    private void Resume()
    {
        var held = Held();
        if (held.Count == 0) { Ui.Info(FindForm(), L.T("nothing_yet")); return; }
        var menu = new ContextMenuStrip { RightToLeft = L.Rtl ? RightToLeft.Yes : RightToLeft.No };
        for (var i = 0; i < held.Count; i++)
        {
            var h = held[i];
            var at = i;
            var who = h["party"]?.ToString() is { } pk ? Store.I.PartyByKey(pk)?.Name ?? "" : L.T("cash_customer");
            menu.Items.Add($"{h["at"]}  ·  {who}  ·  {Ui.Money(J.Long(h["total"]) ?? 0, J.Int(h["currency"]))}", null, (_, _) =>
            {
                if (_lines.Count > 0) Hold();
                var all = Held();
                var pick = all[Math.Min(at, all.Count - 1)];
                all.Remove(pick);
                SaveHeld(all);
                _lines.Clear();
                _saleCurrency = J.Int(pick["currency"]) ?? Store.I.BaseCurrencyId;
                _currency.SelectedItem = Store.I.Currencies.FirstOrDefault(c => c.Id == _saleCurrency);
                foreach (var l in (pick["lines"] as JsonArray ?? []).OfType<JsonObject>())
                    if (Store.I.ItemByKey(l["item"]?.ToString() ?? "") is { } it) _lines.Add(new CartLine(it, J.Long(l["qty"]) ?? 1000, J.Long(l["price"]) ?? it.SalePrice));
                _discount.Value = J.Long(pick["discount"]) is long d && d > 0 ? d : null;
                var key = pick["party"]?.ToString();
                _party.SelectedItem = _party.Items.Cast<PartyChoice>().FirstOrDefault(p => p.Party?.Key == key) ?? _party.Items[0];
                FillProducts();
                ShowCart();
            });
        }
        menu.Show(_held, new Point(0, _held.Height));
    }

    // ------------------------------------------------ paying

    private void Pay()
    {
        if (_lines.Count == 0) { System.Media.SystemSounds.Beep.Play(); return; }
        if (!Ui.MayRecord(FindForm())) return;
        var party = _party.Value?.Party;
        using var d = new TillPayDialog(Total, _saleCurrency, party);
        if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
        var s = Store.I;
        string op;
        try
        {
            op = s.RecordPos(party?.Key, _saleCurrency, _lines.Select(l => new InvoiceLine(l.Item.Key, l.Qty, l.Price)).ToList(), Discount, d.Payments,
                (_warehouse.SelectedItem as WarehouseChoice)?.Id, Fmt.Today(), "");
        }
        catch (Exception e) when (e is InvalidOperationException or LicenceException)
        {
            Ui.Error(FindForm(), e.Message);
            return;
        }
        var receipt = new TillReceipt(s.Paper("op:" + op)!, _lines.Select(l => (l.Item.Name, l.Qty, l.Price, l.Amount)).ToList(), party, d.Change);
        NewSale();
        using var done = new TillDoneDialog(receipt);
        done.ShowDialog(FindForm());
        Reload();
    }
}

/// <summary>The payment of a till sale: one or more boxes and currencies, the cash given and the change, the rest on the account.</summary>
public sealed class TillPayDialog : Form
{
    private readonly long _total;
    private readonly int _currency;
    private readonly Party? _party;
    private readonly TableLayoutPanel _rows = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(16, 8, 16, 4) };
    private readonly List<(ComboBox box, AmountBox amount, Label worth)> _pays = [];
    private readonly AmountBox _given = new() { Width = 160 };
    private readonly Label _change = new() { AutoSize = true, Font = Ui.Bold, ForeColor = Ui.Green };
    private readonly Label _left = new() { AutoSize = true, Font = Ui.Bold };
    private readonly Label _problem = new() { AutoSize = true, ForeColor = Ui.Red, MaximumSize = new Size(560, 0) };

    public List<(MoneyAccount, long)> Payments { get; } = [];
    public long Change { get; private set; }

    public TillPayDialog(long total, int currency, Party? party)
    {
        (_total, _currency, _party) = (total, currency, party);
        Ui.Apply(this);
        Text = L.T("payment") + " — " + Ui.Money(total, currency);
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(640, 430);
        BackColor = Color.White;
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        var head = new Label { Text = Ui.Money(total, currency), Dock = DockStyle.Top, Height = 56, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 22f, FontStyle.Bold), ForeColor = Color.White, BackColor = Ui.Green, RightToLeft = RightToLeft.No };
        var another = new LinkLabel { Text = "+ " + L.T("another_box"), AutoSize = true, Margin = new Padding(16, 4, 0, 8) };
        another.LinkClicked += (_, _) => AddRow(null);
        var more = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(16, 4, 16, 4) };
        more.Controls.Add(new Label { Text = L.T("cash_given"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 8, 8, 0) }, 0, 0);
        more.Controls.Add(_given, 1, 0);
        more.Controls.Add(new Label { Text = L.T("change_back"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 8, 8, 0) }, 0, 1);
        more.Controls.Add(_change, 1, 1);
        more.Controls.Add(new Label { Text = L.T("on_account"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 8, 8, 0), Visible = party != null }, 0, 2);
        more.Controls.Add(_left, 1, 2);
        _left.Visible = party != null;
        _given.TextChanged += (_, _) => Recount();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, FlowDirection = L.Rtl ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, Padding = new Padding(12, 10, 12, 10), BackColor = Ui.Paper };
        var finish = new Button { Text = L.T("finish_sale"), AutoSize = true, MinimumSize = new Size(170, 38), BackColor = Ui.Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = Ui.Bold };
        var back = new Button { Text = L.T("back"), AutoSize = true, MinimumSize = new Size(100, 38), DialogResult = DialogResult.Cancel };
        finish.Click += (_, _) => Finish();
        buttons.Controls.Add(finish);
        buttons.Controls.Add(back);
        AcceptButton = finish;
        CancelButton = back;

        Controls.Add(_problem);
        _problem.Dock = DockStyle.Top;
        _problem.Padding = new Padding(16, 4, 16, 4);
        Controls.Add(more);
        Controls.Add(another);
        another.Dock = DockStyle.Top;
        Controls.Add(_rows);
        Controls.Add(head);
        Controls.Add(buttons);
        AddRow(Store.I.DefaultMoney(currency));
        _pays[0].amount.Value = total;
        Recount();
        Shown += (_, _) => { _pays[0].amount.Focus(); _pays[0].amount.SelectAll(); };
    }

    private void AddRow(MoneyAccount? first)
    {
        var s = Store.I;
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 8, 4) };
        foreach (var m in s.MoneyAccounts()) box.Items.Add(m);
        box.SelectedItem = box.Items.Cast<MoneyAccount>().FirstOrDefault(m => m.AccountId == (first ?? s.DefaultMoney(_currency))?.AccountId) ?? (box.Items.Count > 0 ? box.Items[0] : null);
        var amount = new AmountBox { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 8, 4) };
        var worth = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 10, 0, 0) };
        _rows.Controls.Add(box);
        _rows.Controls.Add(amount);
        _rows.Controls.Add(worth);
        _pays.Add((box, amount, worth));
        box.SelectedIndexChanged += (_, _) => Recount();
        amount.TextChanged += (_, _) => Recount();
        // a new row offers what is still to pay, in its own currency
        if (first == null && box.SelectedItem is MoneyAccount m2)
        {
            var rest = _total - Settled();
            if (rest > 0) amount.Value = s.Convert(rest, _currency, m2.CurrencyId);
        }
        amount.Focus();
        Recount();
    }

    private long Settled()
    {
        long sum = 0;
        foreach (var (box, amount, _) in _pays)
            if (box.SelectedItem is MoneyAccount m && amount.Value is > 0 && Store.I.Convert(amount.Value.Value, m.CurrencyId, _currency) is long w) sum += w;
        return sum;
    }

    private void Recount()
    {
        var s = Store.I;
        foreach (var (box, amount, worth) in _pays)
        {
            worth.Text = box.SelectedItem is MoneyAccount m && m.CurrencyId != _currency && amount.Value is > 0
                ? "≈ " + (s.Convert(amount.Value.Value, m.CurrencyId, _currency) is long w ? Ui.Money(w, _currency) : L.T("no_rate_for", ("code", s.Code(m.CurrencyId))))
                : "";
        }
        var cashPay = _pays.FirstOrDefault(p => p.box.SelectedItem is MoneyAccount m && m.GroupKey == "cash");
        Change = cashPay.amount?.Value is long paidCash && _given.Value is long given && given > paidCash ? given - paidCash : 0;
        _change.Text = Change > 0 && cashPay.box?.SelectedItem is MoneyAccount cm ? Ui.Money(Change, cm.CurrencyId) : "—";
        var left = _total - Settled();
        _left.Text = Ui.Money(Math.Max(0, left), _currency);
        _left.ForeColor = left > 0 ? Ui.Red : Ui.Green;
        _problem.Text = "";
    }

    private void Finish()
    {
        Payments.Clear();
        foreach (var (box, amount, _) in _pays)
            if (box.SelectedItem is MoneyAccount m && amount.Value is > 0) Payments.Add((m, amount.Value.Value));
        var left = _total - Settled();
        if (_party == null && Math.Abs(left) > 100) { _problem.Text = L.T("cash_customer_pays_all"); System.Media.SystemSounds.Beep.Play(); return; }
        if (left < -100) { _problem.Text = L.T("paid_more_than_total"); System.Media.SystemSounds.Beep.Play(); return; }
        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>What a receipt shows, kept from the moment of the sale.</summary>
public sealed record TillReceipt(Row Paper, List<(string name, long qty, long price, long amount)> Lines, Party? Party, long Change);

/// <summary>Sold: the receipt on any printer (80 mm, 58 mm or A4) or on WhatsApp, then the next sale.</summary>
public sealed class TillDoneDialog : Form
{
    private readonly TillReceipt _r;
    private readonly ComboBox _paper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };

    public TillDoneDialog(TillReceipt r)
    {
        _r = r;
        var s = Store.I;
        Ui.Apply(this);
        Text = L.T("receipt");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(520, 300);
        BackColor = Color.White;
        foreach (var p in new[] { "80 mm", "58 mm", "A4" }) _paper.Items.Add(p);
        _paper.SelectedItem = s.Meta("pos_paper") ?? "80 mm";
        _paper.SelectedIndexChanged += (_, _) => s.SetMeta("pos_paper", _paper.SelectedItem?.ToString());

        var head = new Label { Text = "✔  " + L.T("sold"), Dock = DockStyle.Top, Height = 64, TextAlign = ContentAlignment.MiddleCenter, Font = Ui.Title, ForeColor = Color.White, BackColor = Ui.Green };
        var total = new Label { Text = Ui.Money(r.Paper.L("amount"), r.Paper.IN("currency_id")), Dock = DockStyle.Top, Height = 54, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 20f, FontStyle.Bold), RightToLeft = RightToLeft.No };
        var change = new Label { Text = r.Change > 0 ? L.T("change_back") + ":  " + Ui.Money(r.Change, r.Paper.IN("currency_id")) : "", Dock = DockStyle.Top, Height = 30, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Ui.Green, Font = Ui.Bold };
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, FlowDirection = L.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Padding = new Padding(16, 6, 16, 0) };
        row.Controls.Add(new Label { Text = L.T("paper_size"), AutoSize = true, Margin = new Padding(0, 8, 6, 0), ForeColor = Ui.Muted });
        row.Controls.Add(_paper);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 62, FlowDirection = L.Rtl ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, Padding = new Padding(12, 10, 12, 10), BackColor = Ui.Paper };
        var next = new Button { Text = L.T("new_sale"), AutoSize = true, MinimumSize = new Size(130, 38), DialogResult = DialogResult.OK, BackColor = Ui.Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        var print = new Button { Text = "🖶  " + L.T("print_receipt"), AutoSize = true, MinimumSize = new Size(150, 38) };
        print.Click += (_, _) => Print();
        buttons.Controls.Add(next);
        buttons.Controls.Add(print);
        if (r.Party != null)
        {
            var wa = new Button { Text = "✆ " + L.T("whatsapp"), AutoSize = true, MinimumSize = new Size(120, 38), BackColor = Color.FromArgb(37, 211, 102), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            wa.Click += (_, _) => Ui.WhatsApp(this, r.Party.Phone, Text_());
            buttons.Controls.Add(wa);
        }
        AcceptButton = next;
        CancelButton = next;
        Controls.Add(row);
        Controls.Add(change);
        Controls.Add(total);
        Controls.Add(head);
        Controls.Add(buttons);
    }

    private string Text_()
    {
        var s = Store.I;
        var cur = _r.Paper.IN("currency_id");
        var lines = new List<string> { s.BusinessName, L.T("receipt") + " · " + s.Date(_r.Paper.S("date")) };
        foreach (var l in _r.Lines) lines.Add($"{l.name}  {Fmt.Qty(l.qty)} × {Fmt.Money(l.price)} = {Fmt.Money(l.amount)}");
        lines.Add(L.T("total") + ": " + Fmt.Money(_r.Paper.L("amount")) + " " + s.Code(cur));
        lines.Add(L.T("thank_you"));
        return string.Join("\n", lines);
    }

    /// <summary>The receipt on the printer the user chooses, as wide as its paper.</summary>
    private void Print()
    {
        var s = Store.I;
        var size = _paper.SelectedItem?.ToString() ?? "80 mm";
        using var doc = new PrintDocument { DocumentName = L.T("receipt") };
        var narrow = size != "A4";
        if (narrow)
        {
            // hundredths of an inch: 80 mm ≈ 315, 58 mm ≈ 228; the roll is as long as the receipt
            var width = size == "58 mm" ? 228 : 315;
            var height = 260 + _r.Lines.Count * 34 + 200;
            doc.DefaultPageSettings.PaperSize = new PaperSize("Kasib " + size, width, height);
            doc.DefaultPageSettings.Margins = new Margins(8, 8, 8, 8);
        }
        using var dlg = new PrintDialog { Document = doc, UseEXDialog = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            var area = e.MarginBounds;
            var cur = _r.Paper.IN("currency_id");
            var scale = narrow ? (size == "58 mm" ? 7.5f : 8.5f) : 10.5f;
            using var font = new Font(Ui.Font.FontFamily, scale);
            using var bold = new Font(Ui.Font.FontFamily, scale, FontStyle.Bold);
            using var big = new Font(Ui.Font.FontFamily, scale + 4, FontStyle.Bold);
            var rtl = L.Rtl ? new StringFormat(StringFormatFlags.DirectionRightToLeft) : new StringFormat();
            var center = new StringFormat(rtl) { Alignment = StringAlignment.Center };
            var end = new StringFormat { Alignment = L.Rtl ? StringAlignment.Near : StringAlignment.Far };
            float y = area.Top;
            void Line(string text, Font f, StringFormat fmt, float h)
            {
                g.DrawString(text, f, Brushes.Black, new RectangleF(area.Left, y, area.Width, h), fmt);
                y += h;
            }
            Line(s.BusinessName, big, center, big.Height + 6);
            if (s.BranchName.Length > 0) Line(s.BranchName, font, center, font.Height + 2);
            Line(L.T("receipt") + (_r.Paper.S("number") is { Length: > 0 } n ? " " + n : "") + "   " + s.Date(_r.Paper.S("date")) + " " + DateTime.Now.ToString("HH:mm"), font, center, font.Height + 4);
            if (_r.Party != null) Line(_r.Party.Name, bold, center, bold.Height + 4);
            g.DrawLine(Pens.Black, area.Left, y + 2, area.Right, y + 2);
            y += 6;
            foreach (var l in _r.Lines)
            {
                Line(l.name, font, rtl, font.Height + 1);
                g.DrawString($"{Fmt.Qty(l.qty)} × {Fmt.Money(l.price)}", font, Brushes.DimGray, new RectangleF(area.Left, y, area.Width, font.Height + 2), rtl);
                Line(Fmt.Money(l.amount), font, end, font.Height + 4);
            }
            g.DrawLine(Pens.Black, area.Left, y + 2, area.Right, y + 2);
            y += 6;
            var extra = _r.Paper.S("extra") is { } x ? JsonNode.Parse(x) as JsonObject : null;
            if (Fmt.Cents(J.Str(extra?["discount"])) is long disc && disc > 0)
            {
                g.DrawString(L.T("discount"), font, Brushes.Black, new RectangleF(area.Left, y, area.Width, font.Height + 2), rtl);
                Line(Fmt.Money(disc), font, end, font.Height + 2);
            }
            g.DrawString(L.T("total"), big, Brushes.Black, new RectangleF(area.Left, y, area.Width, big.Height + 4), rtl);
            Line(Fmt.Money(_r.Paper.L("amount")) + " " + s.Code(cur), big, end, big.Height + 6);
            foreach (var p in (extra?["payments"] as JsonArray ?? []).OfType<JsonObject>())
            {
                var box = s.MoneyAccounts().FirstOrDefault(m => m.AccountId == J.Int(p["money"]));
                g.DrawString(box?.Name ?? L.T("payment"), font, Brushes.Black, new RectangleF(area.Left, y, area.Width, font.Height + 2), rtl);
                Line(J.Str(p["amount"]) is { } a ? Fmt.Money(Fmt.Cents(a) ?? 0) + " " + s.Code(box?.CurrencyId) : "", font, end, font.Height + 2);
            }
            var paid = Fmt.Cents(J.Str(extra?["paid"])) ?? 0;
            if (_r.Party != null && _r.Paper.L("amount") - paid > 0)
            {
                g.DrawString(L.T("on_account"), bold, Brushes.Black, new RectangleF(area.Left, y, area.Width, bold.Height + 2), rtl);
                Line(Fmt.Money(_r.Paper.L("amount") - paid) + " " + s.Code(cur), bold, end, bold.Height + 4);
            }
            if (_r.Change > 0)
            {
                g.DrawString(L.T("change_back"), font, Brushes.Black, new RectangleF(area.Left, y, area.Width, font.Height + 2), rtl);
                Line(Fmt.Money(_r.Change), font, end, font.Height + 4);
            }
            y += 8;
            Line(L.T("thank_you"), bold, center, bold.Height + 4);
        };
        try { doc.Print(); }
        catch (Exception ex) { Ui.Error(this, ex.Message); }
    }
}
