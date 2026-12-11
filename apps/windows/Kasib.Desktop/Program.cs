using System.Text.Json.Nodes;
using System.Drawing.Imaging;

namespace Kasib.Desktop;

internal static class Program
{
    public static bool RestartWindows;
    public static bool Shots;

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Report(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception);

        var shots = Array.IndexOf(args, "--shots");
        if (shots >= 0)
        {
            Shots = true;
            ShotRunner.Run(args[shots + 1], args[shots + 2]);
            return;
        }

        // one Kasib at a time on a computer: the books are one file
        using var single = new Mutex(true, "Kasib.Desktop.Single", out var first);
        if (!first)
        {
            MessageBox.Show("Kasib is already open.", "Kasib");
            return;
        }

        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kasib");
        Directory.CreateDirectory(dir);
        Store.I.Open(Path.Combine(dir, "kasib.db"));

        while (true)
        {
            RestartWindows = false;
            if (!Store.I.SignedIn)
            {
                using var login = new LoginForm();
                if (login.ShowDialog() != DialogResult.OK) return;
            }
            Application.Run(new MainForm());
            if (!RestartWindows) return;
        }
    }

    private static void Report(Exception? e)
    {
        if (e == null) return;
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kasib");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "errors.log"), $"{DateTime.Now:o}  {e}\n\n");
        }
        catch (Exception) { /* nothing more to do */ }
        if (!Shots) Ui.Error(null, e.Message);
    }
}

/// <summary>
/// For the build machine: sign in to a test server, open every window and save a picture of each,
/// in Dari, Pashto and English. Usage: Kasib.exe --shots &lt;host&gt; &lt;folder&gt;
/// </summary>
internal static class ShotRunner
{
    public static void Run(string host, string folder)
    {
        Directory.CreateDirectory(folder);
        var log = Path.Combine(folder, "shots.log");
        void Log(string text) => File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss} {text}\n");
        try
        {
            var db = Path.Combine(Path.GetTempPath(), "kasib-shots-" + Guid.NewGuid().ToString("N") + ".db");
            var s = Store.I;
            s.AutoSync = false;
            s.Open(db);
            L.Lang = "fa";
            using (var login = new LoginForm())
            {
                login.Show();
                Settle();
                Save(login, folder, "01-fa-login");
                login.Hide();
            }
            s.SignIn(host, "demo@kasib.af", "demo1234").GetAwaiter().GetResult();
            Log($"signed in: {s.BusinessName}, {s.Parties().Count} accounts");

            // a paper recorded offline, so the pictures show one waiting
            var hostProp = typeof(Store).GetProperty("Host")!;
            hostProp.SetValue(s, "offline.invalid");
            var customer = s.Parties("party").First(p => !p.IsSystem && p.Balances.Count > 0);
            s.RecordMoney("money_in", customer.Key, s.DefaultMoney()!, 250000, Fmt.Today(), "Windows offline test");
            s.Sync().GetAwaiter().GetResult();
            Log($"offline: {s.Offline}, waiting {s.Waiting}");

            var n = 1;
            foreach (var lang in new[] { "fa", "en", "ps" })
            {
                s.SetLanguage(lang);
                using var main = new MainForm { WindowState = FormWindowState.Normal, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(1366, 800) };
                main.Show();
                Settle();
                Save(main, folder, $"{++n:00}-{lang}-dashboard");
                if (lang == "ps") { main.Close(); continue; }
                foreach (var view in new[] { "accounts", "daybook", "items", "summary" })
                {
                    main.OpenForShots(view);
                    Settle();
                    Save(main, folder, $"{++n:00}-{lang}-{view}");
                }
                main.OpenStatementForShots(customer.Key);
                Settle();
                Save(main, folder, $"{++n:00}-{lang}-statement");
                foreach (var (name, make) in new (string, Func<Form>)[]
                {
                    ("money-in", () => new MoneyDialog("money_in", customer.Key)),
                    ("sale", () => new InvoiceDialog("sale")),
                    ("exchange", () => new ExchangeDialog()),
                    ("account", () => new PartyDialog()),
                })
                {
                    using var d = make();
                    d.StartPosition = FormStartPosition.Manual;
                    d.Location = new Point(60, 60);
                    d.Show(main);
                    Settle();
                    Save(d, folder, $"{++n:00}-{lang}-{name}");
                    d.Close();
                }
                main.Close();
            }

            // back online: the paper goes and comes back with its number
            hostProp.SetValue(s, Api.NormalizeHost(host));
            s.Sync().GetAwaiter().GetResult();
            var paper = s.Papers(search: "Windows offline test").FirstOrDefault();
            Log($"synced: waiting {s.Waiting}, error {s.LastError ?? "-"}, number {paper?.S("number") ?? "-"}, status {paper?.S("status") ?? "-"}");
            var ok = s.Waiting == 0 && s.LastError == null && paper?.S("number") != null;

            // online: the pages of the website in the program, the dashboard with its graphs, Add in a window
            s.SetLanguage("fa");
            var menu = Pages.Menu().GetAwaiter().GetResult();
            var urls = menu?["menu"]?.AsArray().SelectMany(m => m?["children"]?.AsArray().Select(c => c?["url"]?.ToString()) ?? [m?["url"]?.ToString()])
                .Where(u => u != null && u.StartsWith('/')).Select(u => u!).ToList() ?? [];
            Log($"menu: {urls.Count} pages");
            using (var main = new MainForm { WindowState = FormWindowState.Normal, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(1366, 800) })
            {
                main.Show();
                Settle(4000);
                main.UpdateBarForShots();
                Settle();
                Save(main, folder, $"{++n:00}-fa-dashboard-online");
                foreach (var url in new[] { "/money-in", "/units", "/reports/trial-balance" }.Concat(urls.Where(u => u.StartsWith("/reports/")).Take(2)).Distinct())
                {
                    main.OpenPage(url, url);
                    Settle(3500);
                    Save(main, folder, $"{++n:00}-fa-page{url.Replace('/', '-').Replace('?', '-')}");
                }
                if (s.IsPro)
                {
                    var till = new TillView();
                    main.OpenView(till);
                    Settle(2500);
                    till.AddForShots(3);
                    Settle(1500);
                    Save(main, folder, $"{++n:00}-fa-till");
                    using var pay = new TillPayDialog(s.Items().Take(3).Sum(i => i.SalePrice), s.BaseCurrencyId, null) { StartPosition = FormStartPosition.Manual, Location = new Point(200, 120) };
                    pay.Show(main);
                    Settle();
                    Save(pay, folder, $"{++n:00}-fa-till-pay");
                    pay.Close();
                }
                using (var d = new FormDialog("/units/create", "Units") { StartPosition = FormStartPosition.Manual, Location = new Point(60, 60) })
                {
                    d.Show(main);
                    Settle(3000);
                    Save(d, folder, $"{++n:00}-fa-page-form");
                    d.Close();
                }
                using (var again = new LoginForm(again: true))
                {
                    again.Show(main);
                    Settle();
                    Save(again, folder, $"{++n:00}-fa-sign-in-again");
                    again.Close();
                }
                main.Close();
            }
            File.WriteAllText(Path.Combine(folder, "result.txt"), ok && urls.Count > 30 ? "ok" : "failed");
        }
        catch (Exception e)
        {
            Log("ERROR " + e);
            File.WriteAllText(Path.Combine(folder, "result.txt"), "failed");
        }
    }

    private static void Settle(int ms = 800)
    {
        for (var i = 0; i < ms / 40; i++)
        {
            Application.DoEvents();
            Thread.Sleep(40);
        }
    }

    private static void Save(Form f, string folder, string name)
    {
        f.Activate();
        Settle();
        var bounds = f.Bounds;
        using var bmp = new Bitmap(bounds.Width, bounds.Height);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        }
        catch (Exception)
        {
            f.DrawToBitmap(bmp, new Rectangle(Point.Empty, bounds.Size));
        }
        bmp.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
    }
}
