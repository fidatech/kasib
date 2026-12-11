// The core of the desktop app, tested without packages: run with `dotnet run --project Kasib.Tests`.
// With KASIB_TEST_HOST (e.g. demo.kasib.test:8000) it also goes the whole way against a real server.
using System.Text.Json.Nodes;
using Kasib;

var failed = 0;
var passed = 0;
void Check(bool ok, string what)
{
    if (ok) { passed++; return; }
    failed++;
    Console.WriteLine("FAIL  " + what);
}
void Eq<T>(T actual, T expected, string what) => Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{what}: expected {expected}, got {actual}");

// amounts and dates
Eq(Fmt.Cents("1,250.5"), 125050L, "cents from latin digits");
Eq(Fmt.Cents("۱۲۵۰٫۵"), 125050L, "cents from persian digits");
Eq(Fmt.Cents("٣٠٠"), 30000L, "cents from arabic digits");
Eq(Fmt.Cents("abc"), null, "not a number");
Eq(Fmt.Money(125050), "1,250.50", "money shown");
Eq(Fmt.Money(100000), "1,000", "whole money shown");
Eq(Fmt.PlainMoney(125050), "1250.50", "money for the server");
Eq(Fmt.Qty(2500), "2.5", "quantity shown");
Eq(Fmt.TimesQty(300000, 2500), 750000L, "price times quantity");
Eq(Fmt.ToShamsi(2026, 10, 27), (1405, 8, 5), "to shamsi");
Eq(Fmt.ToShamsi(2026, 3, 21), (1405, 1, 1), "nowruz");
foreach (var d in new[] { new DateTime(2024, 2, 29), new DateTime(2026, 12, 6), new DateTime(2030, 1, 1) })
{
    var s = Fmt.ToShamsi(d.Year, d.Month, d.Day);
    Eq(Fmt.FromShamsi(s.y, s.m, s.d), (d.Year, d.Month, d.Day), "shamsi round trip " + d.ToShortDateString());
}
Eq(Fmt.ParseUserDate("1405/08/05", true), "2026-10-27", "typed shamsi date");
Eq(Fmt.ParseUserDate("27/10/2026", false), "2026-10-27", "typed gregorian date");
Eq(Api.NormalizeHost("https://MyStore.kasib.af/login"), "mystore.kasib.af", "address of a business");
Eq(Api.NormalizeHost("mystore"), "mystore.kasib.af", "short address");
L.Lang = "fa";
Eq(L.T("money_in"), "دریافت پول", "dari words");

// the database
var dir = Directory.CreateTempSubdirectory("kasib");
var store = Store.I;
store.AutoSync = false;
store.Open(Path.Combine(dir.FullName, "test.db"));
store.SetMeta("x", "یک");
Eq(store.Meta("x"), "یک", "sqlite keeps unicode");

var host = Environment.GetEnvironmentVariable("KASIB_TEST_HOST");
var run = Guid.NewGuid().ToString("N")[..6];
if (host != null)
{
    await store.SignIn(host, "demo@kasib.af", "demo1234");
    Check(store.SignedIn, "signed in");
    Check(store.BusinessName.Length > 0, "business name");
    var customers = store.Parties("party");
    Check(customers.Count > 0, "customers pulled");
    var money = store.DefaultMoney()!;
    Check(money != null, "a cash box");

    // the books add up: opening + lines = the server's balance, for every account
    var bad = 0;
    foreach (var a in store.Db.Query("SELECT account_id, cents FROM balances"))
    {
        var id = a.I("account_id");
        var sum = store.Db.Scalar("SELECT COALESCE((SELECT cents FROM openings WHERE account_id = ?), 0) + COALESCE((SELECT SUM(debit - credit) FROM lines WHERE account_id = ? AND void = 0), 0)", id, id);
        if (sum != a.L("cents")) bad++;
    }
    Eq(bad, 0, "opening + lines = balance");

    // offline: the server is out of reach
    var real = typeof(Store).GetProperty("Host")!;
    real.SetValue(store, "offline.invalid");
    var target = customers.First(p => !p.IsSystem);
    var before = target.Balances.GetValueOrDefault(store.BaseCurrencyId);
    var cashBefore = money!.Cents;
    store.RecordMoney("money_in", target.Key, money, 125000, Fmt.Today(), "Desktop offline test " + run);
    Eq(store.Waiting, 1, "one waiting");
    Eq(store.PartyByKey(target.Key)!.Balances.GetValueOrDefault(store.BaseCurrencyId), before - 125000, "the customer's balance moves at once");
    Eq(store.DefaultMoney()!.Cents, cashBefore + 125000, "the cash moves at once");
    Check(store.Statement(target, store.BaseCurrencyId).Any(l => l.Pending && l.Credit == 125000), "the statement shows it as waiting");
    var key = store.SaveParty(null, new JsonObject { ["name"] = "Desktop Customer " + run, ["phone"] = "0700000002", ["group"] = store.Groups.First(g => g.Key == "customers").Id });
    if (store.IsPro)
    {
        var it = store.Items().First(i => i.SalePrice > 0);
        store.RecordInvoice("sale", key, store.BaseCurrencyId, [new InvoiceLine(it.Key, 2000, it.SalePrice)], 0, it.SalePrice * 2, money, null, Fmt.Today(), "Desktop sale " + run);
    }
    await store.Sync();
    Check(store.Offline, "offline is noticed");

    real.SetValue(store, host);
    await store.Sync();
    Eq(store.LastError, null, "no error");
    Eq(store.Waiting, 0, "nothing waiting");
    Eq(store.Rejected().Count, 0, "nothing rejected: " + string.Join(", ", store.Rejected().Select(r => r.S("message"))));
    var paper = store.Papers(search: "Desktop offline test " + run).SingleOrDefault();
    Check(paper?.S("number") != null && paper.S("status") == "synced", "the paper came back with its number");
    Check(store.Parties(search: "Desktop Customer " + run).Single().Key.StartsWith("s:"), "the new customer has its server number");
    Eq(store.PartyByKey(target.Key)!.Balances.GetValueOrDefault(store.BaseCurrencyId), before - 125000, "the balance from the server agrees");
    if (store.IsPro) Check(store.Papers(search: "Desktop sale " + run).Single().S("number")!.Length > 0, "the sale came back with its number");

    // cancelling it on the server
    store.CancelPaper(store.Papers(search: "Desktop offline test " + run).Single(), "test");
    await store.Sync();
    Check(store.Papers(search: "Desktop offline test " + run).Single().L("cancelled") == 1, "cancelled on the server");
    Eq(store.PartyByKey(target.Key)!.Balances.GetValueOrDefault(store.BaseCurrencyId), before, "the balance goes back");
}

// the till of the program: a sale paid in two currencies, recorded offline, sent as one paper
if (host != null && store.IsPro)
{
    var item = store.Items().First(i => i.SalePrice > 0);
    var usd = store.Currencies.FirstOrDefault(c => c.Code == "USD");
    var afnBox = store.DefaultMoney()!;
    var usdBox = usd == null ? null : store.MoneyAccounts(usd.Id).FirstOrDefault();
    var lines = new List<InvoiceLine> { new(item.Key, 2000, item.SalePrice) };
    var total = lines.Sum(l => l.Amount);
    var refused = false;
    try { store.RecordPos(null, store.BaseCurrencyId, lines, 0, [(afnBox, total / 2)], null, Fmt.Today(), "should not record"); } catch (InvalidOperationException) { refused = true; }
    Check(refused, "a cash customer at the till pays all of it");
    var pays = new List<(MoneyAccount, long)>();
    if (usdBox != null && store.RateOf(usd!.Id) is decimal rate)
    {
        var usdCents = (long)Math.Floor(total / 2m / rate);
        pays.Add((usdBox, usdCents));
        pays.Add((afnBox, total - store.Convert(usdCents, usd.Id, store.BaseCurrencyId)!.Value));
    }
    else pays.Add((afnBox, total));
    var op = store.RecordPos(null, store.BaseCurrencyId, lines, 0, pays, null, Fmt.Today(), "Desktop till " + run);
    Check(store.Paper("op:" + op)?.S("kind") == "pos_sale", "the till sale waits on the computer");
    await store.Sync();
    var sold = store.Papers(search: "Desktop till " + run).FirstOrDefault();
    Check(sold?.S("number") is { Length: > 0 }, "the till sale came back with its number: " + (sold?.S("number") ?? store.LastError ?? store.Rejected().FirstOrDefault()?.S("message") ?? "-"));
}

// the subscription: the app records only while the business is paid and it has checked in lately
if (host != null)
{
    var t = typeof(Store);
    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    Eq(store.BlockReason, null, "a paid business that just synced may record");
    var money2 = store.DefaultMoney()!;
    var someone = store.Parties("party").First(p => !p.IsSystem);

    t.GetProperty("LicenceUntil")!.SetValue(store, Fmt.Iso(DateTime.Today.AddDays(-1)));
    Check(store.BlockReason == L.T("blocked_ended"), "after the last day: blocked");
    var refused = false;
    try { store.RecordMoney("money_in", someone.Key, money2, 100, Fmt.Today(), "should not record"); } catch (LicenceException) { refused = true; }
    Check(refused, "recording is refused after the last day");
    Eq(store.Papers(search: "should not record").Count, 0, "nothing was recorded");
    t.GetProperty("LicenceUntil")!.SetValue(store, null);

    t.GetField("_confirmed", flags)!.SetValue(store, DateTime.Now.AddDays(-(Store.CheckInDays + 1)));
    Check(store.BlockReason?.Contains(Store.CheckInDays.ToString()) == true, "no check-in for too long: blocked");
    t.GetField("_confirmed", flags)!.SetValue(store, DateTime.Now);
    Eq(store.BlockReason, null, "checked in again: may record");

    // a clock turned back: the app keeps the latest time it has seen
    t.GetField("_seenAtStart", flags)!.SetValue(store, DateTime.Now.AddDays(30));
    Check(store.Now > DateTime.Now.AddDays(29), "time does not go back with the clock");
    Check(store.BlockReason != null, "and the check-in counts from that time");
}

// updates of the program
{
    var answer = System.Text.Json.Nodes.JsonNode.Parse("{\"windows\":{\"version\":\"2.1.120\",\"url\":\"https://kasib.af/download/kasib-setup.exe\",\"sha256\":\"ABC\",\"size\":5}}")!.AsObject();
    Eq(Updates.Newer(answer, new Version(2, 1, 107))?.Version.ToString(), "2.1.120", "a newer version is offered");
    Eq(Updates.Newer(answer, new Version(2, 1, 120, 0)), null, "the same version is not");
    Eq(Updates.Newer(answer, new Version(2, 2, 0)), null, "an older one is not");
    Eq(Updates.Newer(new System.Text.Json.Nodes.JsonObject(), new Version(2, 1, 0)), null, "nothing published, nothing offered");
    var f = Path.Combine(dir.FullName, "u.bin");
    File.WriteAllText(f, "kasib");
    Check(Updates.Matches(f, "4d9a18b8a9cd0cb0e9e6ae2c43b16fb7c9e1fa4fe9c0e3c6b0a8b1a2c4c0f5b1") == false, "a wrong SHA-256 is refused");
    Check(Updates.Matches(f, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))), "the right SHA-256 is accepted");
    Check(!Updates.Matches(f, null), "a file without a SHA-256 is refused");
}

// WhatsApp
Eq(WhatsApp.Number("0700 123 456"), "93700123456", "an Afghan mobile number for WhatsApp");
Eq(WhatsApp.Number("+90 532 111 2233"), "905321112233", "a number with its country");
Eq(WhatsApp.Number("۰۷۹۹۸۸۷۷۶۶"), "93799887766", "persian digits");
Eq(WhatsApp.Number(""), "", "no number");
if (host != null)
{
    var paper = store.Papers(limit: 200).FirstOrDefault(p => p.S("kind") == "money_in" && p.S("party_key") != null);
    if (paper != null)
    {
        var text = WhatsApp.PaperText(paper);
        var who = store.PartyByKey(paper.S("party_key")!)!;
        Check(text.Contains(who.Name) && text.Contains(Fmt.Money(paper.L("amount"))) && text.Contains(store.BusinessName), "the WhatsApp message names the customer, the amount and the business");
        Check(WhatsApp.Link(who.Phone, text).StartsWith("https://wa.me/"), "the WhatsApp link");
    }
    else Check(false, "a Money In paper to tell on WhatsApp");
}

// a table as an Excel workbook
{
    Eq(Xlsx.Number("12,500.00 AFN"), 12500.00m, "an amount with its currency is a number");
    Eq(Xlsx.Number("(1,200)"), -1200m, "brackets are minus");
    Eq(Xlsx.Number("۱۲۵٬۰۰۰٫۵"), 125000.5m, "persian digits are a number");
    Eq(Xlsx.Number("MI-000123"), null, "a paper number stays text");
    var file = Path.Combine(dir.FullName, "t.xlsx");
    Xlsx.Write(file, "دفتر روزنامچه", ["No.", "Account", "Amount"], [["MI-1", "کریم", "\u202A1,250.50\u202C AFN"], ["MI-2", "<Ali & Sons>", "300"]], [false, false, true], rtl: true, subtitle: "1405/09/16");
    using var zip = System.IO.Compression.ZipFile.OpenRead(file);
    var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
    Check(sheet.Contains("<v>1250.50</v>") && sheet.Contains("rightToLeft=\"1\"") && sheet.Contains("کریم") && sheet.Contains("&lt;Ali &amp; Sons&gt;"), "the workbook holds the rows, numbers as numbers");
    Check(zip.GetEntry("xl/styles.xml") != null && zip.GetEntry("[Content_Types].xml") != null, "the workbook has its parts");
}

// the pages of the website in the program, and their copy for offline
if (host != null)
{
    var menu = await Pages.Menu();
    var entries = menu!["menu"]!.AsArray().SelectMany(m => m!["children"]?.AsArray().Select(c => c!) ?? (m!["url"] != null ? [m!] : [])).ToList();
    Check(entries.Count > 30, "the menu of the website: " + entries.Count + " pages");
    Check(entries.Any(e => e!["url"]!.ToString() == "/units"), "the menu has Units");
    var units = await Pages.Open("/units");
    Eq(units["kind"]?.ToString(), "page", "a page opens");
    var blocks = units["blocks"]!.AsArray();
    Check(blocks.Any(b => b!["t"]!.ToString() == "header") && blocks.Any(b => b!["t"]!.ToString() == "table"), "the page has its header and table");
    var add = blocks.First(b => b!["t"]!.ToString() == "header")!["actions"]!.AsArray().First(a => a!["kind"]!.ToString() == "add")!;
    var form = (await Pages.Open(add["url"]!.ToString()))["blocks"]!.AsArray().First(b => b!["t"]!.ToString() == "form")!;
    var fields = form["fields"]!.AsArray().Where(f => f!["type"]!.ToString() != "checkbox" || f["checked"]?.GetValue<bool>() == true)
        .Select(f => new KeyValuePair<string, string>(f!["name"]!.ToString(), f["name"]!.ToString() == "name" ? "Desktop unit " + run : f["value"]?.ToString() ?? "")).ToList();
    var saved = await Pages.Open(form["action"]!.ToString(), form["method"]!.ToString(), fields, add["url"]!.ToString());
    Eq(saved["messages"]?[0]?["tone"]?.ToString(), "success", "a record is saved from the program");
    Check(saved.ToJsonString().Contains("Desktop unit " + run), "and is in the list after it");
    var kept = Pages.Cached("/units");
    Check(kept != null, "the page is kept on the computer");
    var real = Store.I.Host;
    typeof(Store).GetProperty("Host")!.SetValue(store, "127.0.0.1:9");
    var offline = await Pages.Open("/units");
    Check(offline["offline"]?.GetValue<bool>() == true && offline["blocks"] != null, "offline, the kept page still opens");
    typeof(Store).GetProperty("Host")!.SetValue(store, real);
}

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
