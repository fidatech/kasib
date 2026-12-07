namespace Kasib.Desktop;

/// <summary>
/// The frame of every entry window: a title band, fields in two columns (label and control),
/// and Save / Save and new / Cancel at the bottom. Enter moves to the next field; Ctrl+S saves.
/// </summary>
public abstract class EntryDialog : Form
{
    protected readonly TableLayoutPanel Fields = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(18, 14, 18, 6) };
    protected readonly Label Problem = new() { Dock = DockStyle.Top, AutoSize = false, Height = 0, ForeColor = Ui.Red, Padding = new Padding(18, 4, 18, 4) };
    protected readonly Button SaveButton = new() { Text = L.T("save_close"), AutoSize = true, MinimumSize = new Size(130, 34) };
    protected readonly Button SaveNewButton = new() { Text = L.T("save_new"), AutoSize = true, MinimumSize = new Size(120, 34) };
    protected readonly Button CancelButtonX = new() { Text = L.T("cancel"), AutoSize = true, MinimumSize = new Size(100, 34), DialogResult = DialogResult.Cancel };
    private readonly Panel _band = new() { Dock = DockStyle.Top, Height = 54, BackColor = Ui.Green };
    private readonly Label _title = new() { Dock = DockStyle.Fill, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 0, 16, 0) };

    protected EntryDialog(string title, IconLike icon = IconLike.None, bool allowNew = true)
    {
        Ui.Apply(this);
        Text = title;
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Color.White;
        AutoScaleMode = AutoScaleMode.Dpi;
        Width = 620;

        _title.Font = Ui.Title;
        _title.Text = title;
        if (L.Rtl) _title.TextAlign = ContentAlignment.MiddleRight;
        _band.Controls.Add(_title);

        Fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        Fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 58, Padding = new Padding(14, 10, 14, 10), BackColor = Ui.Paper };
        buttons.Controls.Add(CancelButtonX);
        if (allowNew) buttons.Controls.Add(SaveNewButton);
        buttons.Controls.Add(SaveButton);
        SaveButton.BackColor = Ui.Green;
        SaveButton.ForeColor = Color.White;
        SaveButton.FlatStyle = FlatStyle.Flat;
        SaveButton.Font = Ui.Bold;
        SaveButton.Click += (_, _) => TrySave(close: true);
        SaveNewButton.Click += (_, _) => TrySave(close: false);
        CancelButton = CancelButtonX;
        AcceptButton = null;

        Controls.Add(Problem);
        Controls.Add(Fields);
        Controls.Add(_band);
        Controls.Add(buttons);
        _ = icon;
    }

    protected Label AddRow(string label, Control control, int height = 0)
    {
        var l = new Label { Text = label, AutoSize = false, Dock = DockStyle.Fill, TextAlign = L.Rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, ForeColor = Ui.Muted };
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(3, 5, 3, 5);
        if (height > 0) control.Height = height;
        Fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Fields.Controls.Add(l);
        Fields.Controls.Add(control);
        return l;
    }

    protected void AddNote(Label note)
    {
        note.AutoSize = true;
        note.ForeColor = Ui.Muted;
        note.Margin = new Padding(3, 0, 3, 6);
        Fields.Controls.Add(new Label());
        Fields.Controls.Add(note);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Height = _band.Height + Fields.PreferredSize.Height + 58 + 60 + Problem.Height;
        FirstField()?.Focus();
    }

    protected virtual Control? FirstField() => Fields.Controls.Count > 1 ? Fields.Controls[1] : null;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Control && e.KeyCode == Keys.S)
        {
            TrySave(close: true);
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Enter && ActiveControl is not Button && ActiveControl is not TextBox { Multiline: true } && !(ActiveControl is ComboBox { DroppedDown: true }))
        {
            SelectNextControl(ActiveControl, true, true, true, true);
            e.SuppressKeyPress = true;
        }
    }

    protected void Fail(string message)
    {
        Problem.Text = message;
        Problem.Height = 30;
        Height = _band.Height + Fields.PreferredSize.Height + 58 + 60 + Problem.Height;
        System.Media.SystemSounds.Beep.Play();
    }

    private void TrySave(bool close)
    {
        Problem.Text = "";
        Problem.Height = 0;
        string? error;
        try { error = Save(); }
        catch (LicenceException e) { error = e.Message; }
        if (error != null)
        {
            Fail(error);
            return;
        }
        if (close)
        {
            DialogResult = DialogResult.OK;
            Close();
        }
        else
        {
            Clear();
            FirstField()?.Focus();
        }
    }

    /// <summary>Record what is in the fields; answer why not, or null when it was recorded.</summary>
    protected abstract string? Save();

    /// <summary>Empty the fields for the next paper, keeping the choices that usually repeat.</summary>
    protected virtual void Clear() { }
}

public enum IconLike { None }
