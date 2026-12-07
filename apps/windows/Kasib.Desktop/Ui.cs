using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Text;

namespace Kasib.Desktop;

/// <summary>The look of the program and the small pieces every window uses.</summary>
public static class Ui
{
    public static readonly Color Green = Color.FromArgb(15, 76, 58);
    public static readonly Color GreenSoft = Color.FromArgb(227, 239, 233);
    public static readonly Color Gold = Color.FromArgb(242, 165, 22);
    public static readonly Color Paper = Color.FromArgb(250, 247, 240);
    public static readonly Color Line = Color.FromArgb(222, 214, 196);
    public static readonly Color Ink = Color.FromArgb(36, 50, 44);
    public static readonly Color Muted = Color.FromArgb(102, 115, 108);
    public static readonly Color Red = Color.FromArgb(192, 57, 43);
    public static readonly Color Amber = Color.FromArgb(183, 121, 31);
    public static readonly Color RowAlt = Color.FromArgb(248, 246, 240);

    /// <summary>Tahoma reads Dari and Pashto well and is on every Windows; Segoe UI for English.</summary>
    public static Font Font => L.Rtl ? new Font("Tahoma", 9.75f) : new Font("Segoe UI", 9.75f);
    public static Font Bold => new(Font, FontStyle.Bold);
    public static Font Big => new(Font.FontFamily, 15f, FontStyle.Bold);
    public static Font Title => new(Font.FontFamily, 12.5f, FontStyle.Bold);
    public static Font Small => new(Font.FontFamily, 8.5f);

    public static Store S => Store.I;

    public static void Apply(Control c)
    {
        c.Font = Font;
        c.RightToLeft = L.Rtl ? RightToLeft.Yes : RightToLeft.No;
        if (c is Form f) f.RightToLeftLayout = L.Rtl;
    }

    public static string Money(long cents, int? currencyId) => Ltr(Fmt.Money(cents) + " " + S.Code(currencyId));

    /// <summary>Amounts read left to right inside Dari and Pashto too: "2,500 AFN", "-55,000".</summary>
    public static string Ltr(string text) => L.Rtl && text.Length > 0 && text[0] != '\u202A' ? "\u202A" + text + "\u202C" : text;

    public static string Plain(string? text) => (text ?? "").Replace("\u202A", "").Replace("\u202C", "");

    // ---------------------------------------------------------------- grids

    public static DataGridView Grid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Line,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 34,
            StandardTab = true,
        };
        g.RowTemplate.Height = 30;
        g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(240, 235, 222);
        g.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        g.ColumnHeadersDefaultCellStyle.Font = Bold;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(240, 235, 222);
        g.DefaultCellStyle.SelectionBackColor = GreenSoft;
        g.DefaultCellStyle.SelectionForeColor = Ink;
        g.DefaultCellStyle.ForeColor = Ink;
        g.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        g.AlternatingRowsDefaultCellStyle.BackColor = RowAlt;
        // numbers keep their order in right-to-left grids
        g.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex >= 0 && g.Columns[e.ColumnIndex].Tag as string == "num" && e.Value is string v && v.Length > 0)
            {
                e.Value = Ltr(v);
                e.FormattingApplied = true;
            }
        };
        // double buffering: no flicker on large lists
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(g, true);
        return g;
    }

    public static DataGridViewTextBoxColumn Col(string name, string header, float weight = 100, bool number = false, int min = 60)
    {
        var c = new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight, MinimumWidth = min, SortMode = DataGridViewColumnSortMode.Automatic };
        if (number)
        {
            c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            c.DefaultCellStyle.Font = new Font("Consolas", 10f);
            c.Tag = "num";
        }
        return c;
    }

    /// <summary>A money cell: green when they owe the business, red when the business owes.</summary>
    public static void Colour(DataGridViewCell cell, long cents, bool colored = true)
    {
        if (!colored || cents == 0) return;
        cell.Style.ForeColor = cents > 0 ? Green : Red;
    }

    // ---------------------------------------------------------------- printing and export

    /// <summary>The rows of a grid as an Excel workbook (.xlsx): numbers stay numbers, Dari and Pashto read right to left.</summary>
    public static void ExportExcel(DataGridView grid, string name, IWin32Window owner, string? subtitle = null)
    {
        using var dlg = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = SafeName(name) + ".xlsx" };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return;
        var cols = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && c is not DataGridViewButtonColumn).OrderBy(c => c.DisplayIndex).ToList();
        var rows = grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(r => (IReadOnlyList<string>)cols.Select(c => Plain(r.Cells[c.Index].FormattedValue?.ToString())).ToList());
        try
        {
            Xlsx.Write(dlg.FileName, name, cols.Select(c => c.HeaderText).ToList(), rows, cols.Select(c => Equals(c.Tag, "num") || c.DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight).ToList(), L.Rtl, subtitle);
        }
        catch (IOException e) { Error(owner, e.Message); return; }
        OpenAfterSave(owner, dlg.FileName);
    }

    /// <summary>Kept for the old menu item: the same as Excel.</summary>
    public static void ExportCsv(DataGridView grid, string name, IWin32Window owner) => ExportExcel(grid, name, owner);

    /// <summary>A grid as a PDF file, through the "Microsoft Print to PDF" printer of Windows (any script and direction prints right).</summary>
    public static void Pdf(DataGridView grid, string title, IWin32Window owner, string? subtitle = null)
    {
        const string printer = "Microsoft Print to PDF";
        if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(printer)) { Error(owner, L.T("no_pdf_printer")); return; }
        using var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = SafeName(title) + ".pdf" };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return;
        using var doc = Document(grid, title, subtitle);
        doc.PrinterSettings.PrinterName = printer;
        doc.PrinterSettings.PrintToFile = true;
        doc.PrinterSettings.PrintFileName = dlg.FileName;
        doc.PrintController = new StandardPrintController();
        try { doc.Print(); }
        catch (Exception e) { Error(owner, e.Message); return; }
        OpenAfterSave(owner, dlg.FileName);
    }

    public static void OpenAfterSave(IWin32Window owner, string file)
    {
        if (Ask(owner, L.T("open_file_now") + "\n\n" + file)) Shell(file);
    }

    public static void Shell(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) { Error(null, e.Message); }
    }

    /// <summary>WhatsApp with the message ready, to this phone (or to choose the person when there is none).</summary>
    public static void WhatsApp(IWin32Window owner, string? phone, string text)
    {
        if (global::Kasib.WhatsApp.Number(phone).Length == 0) Info(owner, L.T("wa_no_phone"));
        Shell(global::Kasib.WhatsApp.Link(phone, text));
    }

    public static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();

    /// <summary>A grid on paper: the title, the business, the columns, page after page.</summary>
    public static void Print(DataGridView grid, string title, IWin32Window owner, string? subtitle = null)
    {
        using var doc = Document(grid, title, subtitle);
        using var preview = new PrintPreviewDialog { Document = doc, Width = 1000, Height = 760, UseAntiAlias = true, RightToLeft = L.Rtl ? RightToLeft.Yes : RightToLeft.No };
        preview.ShowDialog(owner);
    }

    public static PrintDocument Document(DataGridView grid, string title, string? subtitle = null)
    {
        var cols = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && c is not DataGridViewButtonColumn).OrderBy(c => c.DisplayIndex).ToList();
        if (L.Rtl) cols.Reverse();
        var rows = grid.Rows.Cast<DataGridViewRow>().ToList();
        var next = 0;
        var page = 0;
        var doc = new PrintDocument { DocumentName = title };
        doc.DefaultPageSettings.Landscape = cols.Count > 6;
        doc.BeginPrint += (_, _) => { next = 0; page = 0; };
        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var area = e.MarginBounds;
            using var font = new Font(Font.FontFamily, 9f);
            using var bold = new Font(Font.FontFamily, 9f, FontStyle.Bold);
            using var big = new Font(Font.FontFamily, 14f, FontStyle.Bold);
            var rtl = L.Rtl ? new StringFormat(StringFormatFlags.DirectionRightToLeft) : new StringFormat();
            rtl.Trimming = StringTrimming.EllipsisCharacter;
            rtl.LineAlignment = StringAlignment.Center;
            var y = (float)area.Top;
            page++;
            if (page == 1)
            {
                g.DrawString(S.BusinessName, bold, Brushes.Gray, new RectangleF(area.Left, y, area.Width, 20), rtl);
                y += 22;
                g.DrawString(title, big, new SolidBrush(Green), new RectangleF(area.Left, y, area.Width, 30), rtl);
                y += 32;
                if (subtitle != null)
                {
                    g.DrawString(subtitle, font, Brushes.Black, new RectangleF(area.Left, y, area.Width, 20), rtl);
                    y += 24;
                }
            }
            var total = cols.Sum(c => c.FillWeight);
            var widths = cols.Select(c => area.Width * c.FillWeight / total).ToList();
            float X(int i) => area.Left + widths.Take(i).Sum();
            var rowH = 22f;
            g.FillRectangle(new SolidBrush(Color.FromArgb(240, 235, 222)), area.Left, y, area.Width, rowH);
            for (var i = 0; i < cols.Count; i++) g.DrawString(cols[i].HeaderText, bold, Brushes.Black, new RectangleF(X(i) + 3, y, widths[i] - 6, rowH), rtl);
            y += rowH;
            while (next < rows.Count && y + rowH < area.Bottom - 20)
            {
                var r = rows[next++];
                for (var i = 0; i < cols.Count; i++)
                {
                    var f = new StringFormat(rtl);
                    if (cols[i].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight) f.Alignment = L.Rtl ? StringAlignment.Near : StringAlignment.Far;
                    var color = r.Cells[cols[i].Index].Style.ForeColor;
                    using var brush = new SolidBrush(color.IsEmpty ? Color.Black : color);
                    g.DrawString(r.Cells[cols[i].Index].FormattedValue?.ToString() ?? "", font, brush, new RectangleF(X(i) + 3, y, widths[i] - 6, rowH), f);
                }
                g.DrawLine(new Pen(Line), area.Left, y + rowH, area.Right, y + rowH);
                y += rowH;
            }
            g.DrawString(L.T("printed_on", ("date", Fmt.LongDate(Fmt.Today(), S.Shamsi, L.Rtl))) + "   ·   " + L.T("page_n", ("n", page)), font, Brushes.Gray, new RectangleF(area.Left, area.Bottom - 16, area.Width, 16), rtl);
            e.HasMorePages = next < rows.Count;
        };
        return doc;
    }

    // ---------------------------------------------------------------- messages

    public static void Info(IWin32Window? owner, string text) =>
        MessageBox.Show(owner, text, L.T("app"), MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, L.Rtl ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0);

    public static void Error(IWin32Window? owner, string text) =>
        MessageBox.Show(owner, text, L.T("app"), MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, L.Rtl ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0);

    public static bool Ask(IWin32Window? owner, string text) =>
        MessageBox.Show(owner, text, L.T("app"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, L.Rtl ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0) == DialogResult.Yes;

    /// <summary>Whether the app may record now; when not, the user is told why.</summary>
    public static bool MayRecord(IWin32Window? owner)
    {
        if (S.BlockReason is not { } why) return true;
        Error(owner, why);
        return false;
    }

    public static Image Logo(int size)
    {
        using var s = typeof(Ui).Assembly.GetManifestResourceStream("logo.png")!;
        using var img = Image.FromStream(s);
        return new Bitmap(img, size, size);
    }

    public static Icon AppIcon()
    {
        using var s = typeof(Ui).Assembly.GetManifestResourceStream("kasib.ico")!;
        return new Icon(s);
    }
}

// ---------------------------------------------------------------- input boxes

/// <summary>An amount: digits in any script, separators allowed, right-aligned like a ledger.</summary>
public sealed class AmountBox : TextBox
{
    public int Places { get; set; } = 2;

    public AmountBox()
    {
        TextAlign = HorizontalAlignment.Right;
        Font = new Font("Consolas", 12f);
        RightToLeft = RightToLeft.No;
    }

    public long? Value
    {
        get => Fmt.ParseScaled(Text, Places);
        set => Text = value == null ? "" : Fmt.Plain(value.Value, Places).TrimEnd('0').TrimEnd('.');
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && "., ٫٬".IndexOf(e.KeyChar) < 0 && !"۰۱۲۳۴۵۶۷۸۹٠١٢٣٤٥٦٧٨٩".Contains(e.KeyChar)) e.Handled = true;
        base.OnKeyPress(e);
    }
}

/// <summary>A day: typed as 1405/08/22 (or in Gregorian), or chosen from the calendar button.</summary>
public sealed class DateBox : UserControl
{
    private readonly TextBox _text = new() { Dock = DockStyle.Fill, RightToLeft = RightToLeft.No, TextAlign = HorizontalAlignment.Center };
    private readonly Button _pick = new() { Dock = DockStyle.Right, Width = 32, Text = "…", FlatStyle = FlatStyle.System };
    private string _iso = Fmt.Today();

    public event EventHandler? ValueChanged;

    public DateBox()
    {
        Height = 27;
        Controls.Add(_text);
        Controls.Add(_pick);
        _text.Leave += (_, _) => Commit();
        _text.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) Commit(); };
        _pick.Click += (_, _) => Pick();
        Show();
    }

    public string Iso
    {
        get { Commit(); return _iso; }
        set { _iso = value; Show(); }
    }

    public bool Valid => Fmt.ParseUserDate(_text.Text, Store.I.Shamsi) != null;

    private new void Show() => _text.Text = Fmt.ShowDate(_iso, Store.I.Shamsi);

    private void Commit()
    {
        var iso = Fmt.ParseUserDate(_text.Text, Store.I.Shamsi);
        if (iso != null && iso != _iso)
        {
            _iso = iso;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
        Show();
    }

    private void Pick()
    {
        var cal = new MonthCalendar { MaxSelectionCount = 1, SelectionStart = Fmt.ParseIso(_iso), MaxDate = DateTime.Today.AddYears(5) };
        var host = new ToolStripControlHost(cal) { Margin = Padding.Empty, Padding = Padding.Empty };
        var drop = new ToolStripDropDown { Padding = Padding.Empty };
        drop.Items.Add(host);
        cal.DateSelected += (_, e) =>
        {
            _iso = Fmt.Iso(e.Start);
            Show();
            drop.Close();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };
        drop.Show(_pick, new Point(0, _pick.Height));
    }
}

/// <summary>A list to choose from with typing: the first letters find the line.</summary>
public sealed class Lookup<T> : ComboBox where T : class
{
    public Lookup()
    {
        DropDownStyle = ComboBoxStyle.DropDown;
        AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        AutoCompleteSource = AutoCompleteSource.ListItems;
        MaxDropDownItems = 18;
        IntegralHeight = false;
        DropDownHeight = 360;
    }

    public void Fill(IEnumerable<T> items, T? selected = null)
    {
        BeginUpdate();
        Items.Clear();
        foreach (var i in items) Items.Add(i);
        EndUpdate();
        if (selected != null) SelectedItem = selected;
    }

    public T? Value
    {
        get
        {
            if (SelectedItem is T t) return t;
            // typed but not chosen: the line whose text is typed
            return Items.Cast<T>().FirstOrDefault(i => string.Equals(i.ToString(), Text, StringComparison.CurrentCultureIgnoreCase));
        }
        set => SelectedItem = value;
    }
}
