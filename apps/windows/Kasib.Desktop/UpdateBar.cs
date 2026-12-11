using System.Diagnostics;
using System.Reflection;

namespace Kasib.Desktop;

/// <summary>
/// The bar that offers a new version of the program: it looks at start and every six hours, fetches the
/// installer in the background when asked, checks it, and then closes Kasib, installs and opens it again.
/// </summary>
public sealed class UpdateBar : Panel
{
    private readonly Label _text = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White, Font = Ui.Bold };
    private readonly Button _go = new() { AutoSize = true, Height = 30, FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Color.FromArgb(15, 76, 58), Margin = new Padding(4, 7, 4, 0) };
    private readonly Button _later = new() { AutoSize = true, Height = 30, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, Margin = new Padding(4, 7, 4, 0) };
    private readonly ProgressBar _progress = new() { Width = 160, Height = 14, Margin = new Padding(8, 15, 8, 0), Visible = false };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 6 * 60 * 60 * 1000 };
    private UpdateInfo? _update;
    private string? _file;
    private bool _busy;
    private bool _dismissed;

    public static Version Current => Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0);

    public UpdateBar()
    {
        Dock = DockStyle.Top;
        Height = 0;
        BackColor = Color.FromArgb(43, 108, 176);
        Padding = new Padding(12, 0, 8, 0);
        var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.Transparent };
        _later.FlatAppearance.BorderColor = Color.White;
        _go.FlatAppearance.BorderColor = Color.White;
        _later.Text = L.T("update_later");
        right.Controls.Add(_later);
        right.Controls.Add(_go);
        right.Controls.Add(_progress);
        Controls.Add(_text);
        Controls.Add(right);
        _later.Click += (_, _) => { _dismissed = true; Height = 0; };
        _go.Click += async (_, _) => await Go();
        _timer.Tick += async (_, _) => await Check(false);
    }

    /// <summary>Starts looking: a little after the program opens, then every six hours.</summary>
    public void Start()
    {
        if (Program.Shots) return;
        _timer.Start();
        var first = new System.Windows.Forms.Timer { Interval = 15000 };
        first.Tick += async (_, _) => { first.Stop(); first.Dispose(); await Check(false); };
        first.Start();
    }

    /// <summary>Looks for a newer version; asked from the menu, it also says when this one is the newest.</summary>
    public async Task Check(bool asked)
    {
        if (_busy) return;
        var host = Store.I.Host ?? "kasib.af";
        var u = await Updates.Check(host, Current);
        if (u == null)
        {
            if (asked) Ui.Info(FindForm(), L.T("up_to_date", ("v", Version(Current))));
            return;
        }
        if (_dismissed && !asked && _update?.Version == u.Version) return;
        _update = u;
        _file = null;
        _dismissed = false;
        BackColor = Color.FromArgb(43, 108, 176);
        Offer(L.T("update_ready", ("v", u.Version.ToString(3))) + (u.Notes is { Length: > 0 } n ? "   " + n : ""), L.T("update_now"));
    }

    /// <summary>For the screenshots of the build.</summary>
    public void OfferForShots() => Offer(L.T("update_ready", ("v", "2.1.999")), L.T("update_now"));

    private static string Version(Version v) => $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";

    private void Offer(string text, string button)
    {
        _text.Text = text;
        _go.Text = button;
        _go.Visible = true;
        Height = 44;
    }

    private async Task Go()
    {
        if (_update == null || _busy) return;
        if (_file != null) { Install(); return; }
        _busy = true;
        _go.Visible = false;
        _later.Enabled = false;
        _progress.Visible = true;
        var progress = new Progress<double>(p =>
        {
            _progress.Value = (int)(p * 100);
            _text.Text = L.T("update_downloading", ("p", (int)(p * 100)));
        });
        try
        {
            _file = await Updates.Download(_update, progress);
            _progress.Visible = false;
            Offer(L.T("update_downloaded", ("v", _update.Version.ToString(3))), L.T("update_restart"));
            BackColor = Ui.Green;
        }
        catch (Exception e)
        {
            _progress.Visible = false;
            Offer(L.T("update_failed", ("why", e.Message)), L.T("update_now"));
        }
        finally
        {
            _busy = false;
            _later.Enabled = true;
        }
    }

    /// <summary>The installer runs silently once Kasib has closed, and opens it again; the books stay where they are.</summary>
    private void Install()
    {
        if (_file == null || !File.Exists(_file)) { _file = null; _ = Go(); return; }
        try
        {
            Process.Start(new ProcessStartInfo(_file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS") { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Ui.Error(FindForm(), e.Message);
            return;
        }
        Application.Exit();
    }
}
