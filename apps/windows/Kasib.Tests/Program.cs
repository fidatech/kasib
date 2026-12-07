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

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
