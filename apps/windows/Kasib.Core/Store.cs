using System.Text.Json;
using System.Text.Json.Nodes;
using Kasib.Data;

namespace Kasib;

// ------------------------------------------------------------------ records

public sealed record Currency(int Id, string Code, string Name, bool IsBase, bool IsActive);

public sealed record Group(int Id, string Key, string En, string Fa, string Ps, string Type, bool IsActive)
{
    public bool IsMoney => Type == "money";
    public string Name => L.Lang == "fa" ? (Fa.Length > 0 ? Fa : En) : L.Lang == "ps" ? (Ps.Length > 0 ? Ps : Fa.Length > 0 ? Fa : En) : En;
    public override string ToString() => Name;
}

public sealed record Category(int Id, string Key, string Name, string NameLocal, string Nature)
{
    public string Label => L.Rtl && NameLocal.Length > 0 ? NameLocal : Name;
    public override string ToString() => Label;
}

public sealed class Party(Row row)
{
    public Row Row { get; } = row;
    public string Key => Row.S("key")!;
    public int? Id => Row.IN("id");
    public int GroupId => Row.I("group_id");
    public string Name => Row.S("name") ?? "";
    public string Phone => Row.S("phone") ?? "";
    public string Address => Row.S("address") ?? "";
    public string Notes => Row.S("notes") ?? "";
    public string? CreditLimit => Row.S("credit_limit");
    public bool IsSystem => Row.L("is_system") == 1;
    public bool IsActive => Row.L("is_active") != 0;
    public bool IsLocal => Key.StartsWith("l:");
    public string Category => Row.S("category") ?? "";
    public string? Image => Row.S("image");
    public JsonObject Base => Row.S("base") is { } b ? JsonNode.Parse(b) as JsonObject ?? new JsonObject() : new JsonObject();

    /// <summary>currency id → balance in cents as the books hold it: above zero the party owes the business.</summary>
    public Dictionary<int, long> Balances { get; set; } = [];

    public override string ToString() => Name + (Phone.Length > 0 ? "  ·  " + Phone : "");
}

public sealed class MoneyAccount(int accountId, string? partyKey, string name, int currencyId, string groupKey)
{
    public int AccountId { get; } = accountId;
    public string? PartyKey { get; } = partyKey;
    public string Name { get; } = name;
    public int CurrencyId { get; } = currencyId;
    public string GroupKey { get; } = groupKey;
    public long Cents { get; set; }
    public override string ToString() => $"{Name} · {Store.I.Code(CurrencyId)}";
}

public sealed class Item(Row row)
{
    public Row Row { get; } = row;
    public string Key => Row.S("key")!;
    public int? Id => Row.IN("id");
    public string Name => Row.S("name") ?? "";
    public string Code => Row.S("code") ?? "";
    public string Unit => Row.S("unit") ?? "pcs";
    public long SalePrice => Fmt.Cents(Row.S("sale_price")) ?? 0;
    public long CostPrice => Fmt.Cents(Row.S("cost_price")) ?? 0;
    public bool TrackStock => Row.L("track_stock") != 0;
    public long? Reorder => Fmt.Thousandths(Row.S("reorder_level"));
    public bool IsActive => Row.L("is_active") != 0;
    public bool IsLocal => Key.StartsWith("l:");
    public string Category => Row.S("category") ?? "";
    public string? Image => Row.S("image");
    public JsonObject Base => Row.S("base") is { } b ? JsonNode.Parse(b) as JsonObject ?? new JsonObject() : new JsonObject();
    public long Stock { get; set; }
    public override string ToString() => Name + (Code.Length > 0 ? "  ·  " + Code : "");
}

public sealed class StatementLine(string date, string memo, string? number, long debit, long credit, bool pending = false)
{
    public string Date { get; } = date;
    public string Memo { get; } = memo;
    public string? Number { get; } = number;
    public long Debit { get; } = debit;
    public long Credit { get; } = credit;
    public bool Pending { get; } = pending;
    public long Balance { get; set; }
}

public sealed class InvoiceLine(string itemKey, long qty, long price)
{
    public string ItemKey { get; set; } = itemKey;
    public long Qty { get; set; } = qty;     // thousandths
    public long Price { get; set; } = price; // cents
    public long Amount => Fmt.TimesQty(Price, Qty);
}

// ------------------------------------------------------------------ the store

/// <summary>
/// The books kept on this computer and their sync with the server. Every screen reads from here.
/// What is recorded goes first into the outbox, moves the balances at once, and travels to the
/// server when there is internet; what others record arrives the same way.
/// </summary>
public sealed class Store
{
    public static Store I { get; } = new();

    public SqliteDb Db { get; private set; } = null!;

    // the session
    public string? Host { get; private set; }
    public string? Token { get; private set; }
    public string UserName { get; private set; } = "";
    public string Email { get; private set; } = "";
    public bool IsOwner { get; private set; }
    public string Plan { get; private set; } = "starter";
    public string BusinessName { get; private set; } = "";
    public string BranchName { get; private set; } = "";
    public int BaseCurrencyId { get; private set; }
    public JsonObject Abilities { get; private set; } = new();
    public bool Shamsi { get; private set; } = true;
    public DateTime? LastSync { get; private set; }

    // the sync
    public bool Syncing { get; private set; }
    public bool Offline { get; private set; }
    public bool SignedOutByServer { get; private set; }
    public bool Locked { get; private set; }
    public string? LastError { get; private set; }
    public int Waiting { get; private set; }
    public bool AutoSync { get; set; } = true;
    private Timer? _timer;
    private readonly SemaphoreSlim _syncGate = new(1, 1);

    // the lists, in memory
    public List<Currency> Currencies { get; private set; } = [];
    public Dictionary<int, Currency> CurrencyById { get; private set; } = [];
    public List<Group> Groups { get; private set; } = [];
    public List<Category> Categories { get; private set; } = [];
    public List<Row> Warehouses { get; private set; } = [];
    public List<Row> Units { get; private set; } = [];
    public Dictionary<int, string> Rates { get; private set; } = [];
    public List<JsonObject> Conflicts { get; private set; } = [];

    private Dictionary<string, long> _effects = [];

    // the subscription: the last day the app may record, and the clock it trusts
    public const int CheckInDays = 7;
    public string? LicenceUntil { get; private set; }
    private DateTime? _confirmed;                         // the server's time at the last pull
    private DateTime _seenAtStart = DateTime.MinValue;    // the latest time ever seen, when the program started
    private readonly System.Diagnostics.Stopwatch _running = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>Raised (on any thread) when the copy on the computer changed or the sync state moved.</summary>
    public event Action? Changed;

    public bool SignedIn => Token != null && Host != null;
    public bool IsPro => Plan == "pro";

    public bool Can(string area, string what = "manage") => Abilities[area] is JsonObject a && a[what]?.GetValue<bool>() == true;

    public bool MayGroup(Group g) => Can("accounts") || Can("group-" + g.Key);

    public string Code(int? currencyId) => currencyId is int c && CurrencyById.TryGetValue(c, out var x) ? x.Code : "";

    public Group? GroupOf(int id) => Groups.FirstOrDefault(g => g.Id == id);

    public string Date(string? iso) => Fmt.ShowDate(iso, Shamsi);

    private void Notify() => Changed?.Invoke();

    // -------------------------------------------------------------- start

    public void Open(string path)
    {
        Db = new SqliteDb(path);
        Schema.Create(Db);
        Host = Meta("host");
        Token = Meta("token");
        L.Lang = Meta("lang") ?? "fa";
        if (Meta("session") is { } s) ReadSession(JsonNode.Parse(s)!.AsObject());
        LastSync = Meta("last_sync") is { } ls && DateTime.TryParse(ls, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : null;
        Shamsi = (Meta("calendar") ?? "shamsi") == "shamsi";
        LicenceUntil = Meta("licence_until");
        _confirmed = Meta("confirmed") is { } cf && DateTime.TryParse(cf, null, System.Globalization.DateTimeStyles.RoundtripKind, out var cd) ? cd : null;
        _seenAtStart = Meta("seen") is { } sn && DateTime.TryParse(sn, null, System.Globalization.DateTimeStyles.RoundtripKind, out var sd) ? sd : DateTime.MinValue;
        _running.Restart();
        LoadLists();
        RefreshEffects();
        if (SignedIn) StartTimer();
    }

    public string? Meta(string k) => Db.One("SELECT v FROM meta WHERE k = ?", k)?.S("v");

    public void SetMeta(string k, string? v)
    {
        if (v == null) Db.Exec("DELETE FROM meta WHERE k = ?", k);
        else Db.Exec("INSERT OR REPLACE INTO meta (k, v) VALUES (?, ?)", k, v);
    }

    private void ReadSession(JsonObject s)
    {
        UserName = s["user"]?["name"]?.ToString() ?? "";
        Email = s["user"]?["email"]?.ToString() ?? "";
        IsOwner = s["user"]?["is_owner"]?.GetValue<bool>() == true;
        Abilities = s["user"]?["can"] as JsonObject is { } c ? (JsonObject)c.DeepClone() : new JsonObject();
        Plan = s["business"]?["plan"]?.ToString() ?? "starter";
        BusinessName = s["business"]?["name"]?.ToString() ?? "";
        BranchName = s["business"]?["branch"]?["name"]?.ToString() ?? "";
        BaseCurrencyId = J.Int(s["business"]?["base_currency_id"]) ?? 0;
    }

    private void LoadLists()
    {
        Currencies = Db.Query("SELECT * FROM currencies ORDER BY sort, id")
            .Select(r => new Currency(r.I("id"), r.S("code")!, (L.Rtl ? r.S("name_local") : null) ?? r.S("name") ?? "", r.B("is_base"), r.B("is_active"))).ToList();
        CurrencyById = Currencies.ToDictionary(c => c.Id);
        Groups = Db.Query("SELECT * FROM groups ORDER BY sort, id")
            .Select(r => new Group(r.I("id"), r.S("key")!, r.S("name") ?? "", r.S("name_fa") ?? "", r.S("name_ps") ?? "", r.S("type")!, r.B("is_active"))).ToList();
        Categories = Db.Query("SELECT * FROM categories ORDER BY id")
            .Select(r => new Category(r.I("id"), r.S("key")!, r.S("name") ?? "", r.S("name_local") ?? "", r.S("nature")!)).ToList();
        Warehouses = Db.Query("SELECT * FROM warehouses WHERE is_active = 1 ORDER BY is_default DESC, id");
        Units = Db.Query("SELECT * FROM units ORDER BY id");
        Rates = Db.Query("SELECT * FROM rates").ToDictionary(r => r.I("currency_id"), r => r.S("rate") ?? "");
        Conflicts = Db.Query("SELECT data FROM conflicts ORDER BY id").Select(r => JsonNode.Parse(r.S("data")!)!.AsObject()).ToList();
    }

    public void SetLanguage(string code)
    {
        L.Lang = code;
        SetMeta("lang", code);
        LoadLists();
        Notify();
    }

    public void SetCalendar(bool shamsi)
    {
        Shamsi = shamsi;
        SetMeta("calendar", shamsi ? "shamsi" : "gregorian");
        Notify();
    }

    // -------------------------------------------------------------- signing in and out

    public async Task SignIn(string address, string email, string password, string? code = null)
    {
        var host = Api.NormalizeHost(address);
        var api = new Api(host);
        var body = new JsonObject { ["email"] = email.Trim(), ["password"] = password, ["device"] = $"Windows computer ({Environment.MachineName})", ["platform"] = "windows" };
        if (!string.IsNullOrWhiteSpace(code)) body["code"] = code.Trim();
        var r = await api.Post("login", body).ConfigureAwait(false);
        // the same person on the same business signs in again (the server asked for it): everything on the
        // computer stays, the papers waiting to be sent included. Someone else starts from a clean copy.
        var same = KeepsBooks(address, email);
        var lang = L.Lang;
        if (!same) Wipe();
        SetMeta("host", host);
        SetMeta("token", r["token"]!.ToString());
        SetMeta("lang", lang);
        SetMeta("last_host", address.Trim());
        SetMeta("last_email", email.Trim());
        Host = host;
        Token = r["token"]!.ToString();
        SignedOutByServer = false;
        Locked = false;
        if (same) await Push().ConfigureAwait(false);
        await Pull().ConfigureAwait(false);
        StartTimer();
        Notify();
    }

    public async Task SignOut()
    {
        try
        {
            if (SignedIn) await new Api(Host!, Token).Post("logout", new JsonObject()).ConfigureAwait(false);
        }
        catch (Exception) { /* offline: the device is forgotten here anyway */ }
        _timer?.Dispose();
        Wipe();
        Host = null;
        Token = null;
        LastSync = null;
        _effects = [];
        Waiting = 0;
        LoadLists();
        Notify();
    }

    /// <summary>Would signing in with these keep the books on this computer? Only for the same person on the same business.</summary>
    public bool KeepsBooks(string address, string email) =>
        Meta("host") is { } h && h == Api.NormalizeHost(address) && string.Equals(Meta("last_email") ?? Email, email.Trim(), StringComparison.OrdinalIgnoreCase)
        && Db.One("SELECT COUNT(*) AS n FROM currencies")?.I("n") > 0;

    /// <summary>The books leave the computer; the language, the last address and email and a remembered password stay for the next sign-in.</summary>
    private void Wipe()
    {
        var keep = new[] { "lang", "lang_chosen", "last_host", "last_email", "saved_password", "calendar" }.ToDictionary(k => k, Meta);
        Schema.Wipe(Db);
        foreach (var (k, v) in keep) SetMeta(k, v);
    }

    // -------------------------------------------------------------- sync

    public void StartTimer()
    {
        _timer?.Dispose();
        if (!AutoSync) return;
        _timer = new Timer(_ => _ = Sync(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(45));
    }

    /// <summary>A moment after something was recorded, so several quick papers travel together.</summary>
    public void SyncSoon()
    {
        if (AutoSync) _timer?.Change(TimeSpan.FromMilliseconds(800), TimeSpan.FromSeconds(45));
    }

    public async Task Sync()
    {
        if (!SignedIn || SignedOutByServer) return;
        if (!await _syncGate.WaitAsync(0).ConfigureAwait(false)) return;
        Syncing = true;
        Notify();
        try
        {
            await Push().ConfigureAwait(false);
            await Pull().ConfigureAwait(false);
            Offline = false;
            Locked = false;
            LastError = null;
        }
        catch (ApiException e)
        {
            Offline = e.Offline;
            if (e.SignedOut) SignedOutByServer = true;
            if (e.Locked) Locked = true;
            if (!e.Offline) LastError = e.Message;
        }
        catch (Exception e)
        {
            LastError = e.Message;
        }
        finally
        {
            Syncing = false;
            RefreshEffects();
            _syncGate.Release();
            Notify();
        }
    }

    public async Task Push()
    {
        var api = new Api(Host!, Token);
        while (true)
        {
            var rows = Db.Query("SELECT * FROM outbox WHERE status = 'pending' ORDER BY seq LIMIT 100");
            if (rows.Count == 0) return;
            var ops = new JsonArray();
            foreach (var o in rows) ops.Add(new JsonObject { ["id"] = o.S("uuid"), ["type"] = o.S("type"), ["data"] = JsonNode.Parse(o.S("data")!) });
            var r = await api.Post("push", new JsonObject { ["operations"] = ops }).ConfigureAwait(false);
            Db.Transaction(() =>
            {
                foreach (var res in r["results"]!.AsArray().OfType<JsonObject>())
                {
                    var uuid = res["id"]!.ToString();
                    var status = res["status"]!.ToString();
                    var serverId = J.Int(res["server_id"]);
                    var subject = res["subject"]?.ToString();
                    var message = res["message"]?.ToString();
                    var number = res["number"]?.ToString();
                    Db.Exec("UPDATE outbox SET status = ?, message = ?, server_type = ?, server_id = ?, number = ? WHERE uuid = ?",
                        status == "error" ? "error" : "sent", message, subject, serverId, number, uuid);
                    Db.Exec("UPDATE papers SET status = ?, message = ?, number = ? WHERE key = ?",
                        status == "error" ? "error" : status == "conflict" ? "conflict" : "sent", message, number, "op:" + uuid);
                    if (status != "error" && serverId != null && subject is "party" or "item") Adopt(subject, uuid, serverId.Value);
                }
            });
            if (rows.Count < 100) return;
        }
    }

    /// <summary>A customer or an item made here now has its number from the server.</summary>
    private void Adopt(string subject, string uuid, int id)
    {
        var table = subject == "party" ? "parties" : "items";
        var local = Db.One($"SELECT * FROM {table} WHERE key = ?", "l:" + uuid);
        if (local == null) return;
        local["key"] = "s:" + id;
        local["id"] = (long)id;
        local["local"] = 0L;
        Db.Exec($"DELETE FROM {table} WHERE key = ? OR key = ?", "l:" + uuid, "s:" + id);
        Db.Insert(table, local);
        if (subject == "party") Db.Exec("UPDATE papers SET party_key = ? WHERE party_key = ?", "s:" + id, "l:" + uuid);
    }

    public async Task Pull()
    {
        var api = new Api(Host!, Token);
        var since = Meta("since");
        var r = await api.Get("pull", since == null ? null : new Dictionary<string, string> { ["since"] = since, ["line"] = Meta("line") ?? "0" }).ConfigureAwait(false);
        Db.Transaction(() => StorePull(r));
        LastSync = DateTime.Now;
        SetMeta("last_sync", LastSync.Value.ToString("o"));
        LoadLists();
    }

    private static long C(JsonNode? n) => Fmt.Cents(J.Str(n)) ?? 0;

    private void StorePull(JsonObject r)
    {
        var full = J.Bool(r["full"]);
        SetMeta("session", new JsonObject { ["business"] = r["business"]?.DeepClone(), ["user"] = r["user"]?.DeepClone() }.ToJsonString());
        ReadSession(r);
        foreach (var t in new[] { "currencies", "rates", "groups", "categories", "warehouses", "units", "conflicts" }) Db.Exec($"DELETE FROM {t}");
        foreach (var c in J.Arr(r, "currencies"))
            Db.Insert("currencies", new Dictionary<string, object?> { ["id"] = J.Int(c["id"]), ["code"] = J.Str(c["code"]), ["name"] = J.Str(c["name"]), ["name_local"] = J.Str(c["name_local"]), ["is_base"] = J.Bool(c["is_base"]), ["is_active"] = J.Bool(c["is_active"]), ["sort"] = J.Int(c["sort"]) ?? 0 });
        foreach (var x in J.Arr(r, "rates"))
            Db.Insert("rates", new Dictionary<string, object?> { ["currency_id"] = J.Int(x["currency_id"]), ["rate"] = J.Str(x["rate"]), ["buy"] = J.Str(x["buy"]), ["sell"] = J.Str(x["sell"]), ["at"] = J.Str(x["at"]) });
        foreach (var g in J.Arr(r, "groups"))
            Db.Insert("groups", new Dictionary<string, object?> { ["id"] = J.Int(g["id"]), ["key"] = J.Str(g["key"]), ["name"] = J.Str(g["name"]), ["name_fa"] = J.Str(g["name_fa"]), ["name_ps"] = J.Str(g["name_ps"]), ["type"] = J.Str(g["type"]), ["is_active"] = J.Bool(g["is_active"]), ["sort"] = J.Int(g["sort"]) ?? 0 });
        foreach (var c in J.Arr(r, "categories"))
            Db.Insert("categories", new Dictionary<string, object?> { ["id"] = J.Int(c["id"]), ["key"] = J.Str(c["key"]), ["name"] = J.Str(c["name"]), ["name_local"] = J.Str(c["name_local"]), ["nature"] = J.Str(c["nature"]) });
        foreach (var w in J.Arr(r, "warehouses"))
            Db.Insert("warehouses", new Dictionary<string, object?> { ["id"] = J.Int(w["id"]), ["name"] = J.Str(w["name"]), ["is_default"] = J.Bool(w["is_default"]), ["is_active"] = J.Bool(w["is_active"]) });
        foreach (var u in J.Arr(r, "units"))
            Db.Insert("units", new Dictionary<string, object?> { ["id"] = J.Int(u["id"]), ["name"] = J.Str(u["name"]), ["name_local"] = J.Str(u["name_local"]) });
        foreach (var c in J.Arr(r, "conflicts"))
            Db.Insert("conflicts", new Dictionary<string, object?> { ["id"] = J.Int(c["id"]), ["data"] = c.ToJsonString() });
        if (full)
        {
            foreach (var t in new[] { "accounts", "balances", "openings", "lines", "stocks" }) Db.Exec($"DELETE FROM {t}");
            Db.Exec("DELETE FROM parties WHERE local = 0");
            Db.Exec("DELETE FROM items WHERE local = 0");
            Db.Exec("DELETE FROM papers WHERE key NOT LIKE 'op:%'");
        }

        // a customer or an item this computer is still changing keeps what it shows
        var editing = new HashSet<string>();
        foreach (var o in Db.Query("SELECT type, data FROM outbox WHERE status = 'pending' AND type IN ('party.save', 'item.save')"))
        {
            var d = JsonNode.Parse(o.S("data")!)!.AsObject();
            var refNode = d["party"] ?? d["item"];
            if (refNode is JsonObject rf && rf["id"] != null) editing.Add((o.S("type") == "party.save" ? "p:" : "i:") + J.Int(rf["id"]));
        }
        foreach (var p in J.Arr(r, "parties"))
        {
            var id = J.Int(p["id"]);
            var bas = new JsonObject { ["name"] = J.Str(p["name"]), ["phone"] = J.Str(p["phone"]), ["address"] = J.Str(p["address"]), ["notes"] = J.Str(p["notes"]), ["credit_limit"] = J.Str(p["credit_limit"]), ["group"] = J.Int(p["account_group_id"]), ["is_active"] = J.Bool(p["is_active"]) };
            if (editing.Contains("p:" + id))
            {
                Db.Exec("UPDATE parties SET base = ? WHERE key = ?", bas.ToJsonString(), "s:" + id);
                continue;
            }
            Db.Insert("parties", new Dictionary<string, object?>
            {
                ["key"] = "s:" + id, ["id"] = id, ["group_id"] = J.Int(p["account_group_id"]), ["name"] = J.Str(p["name"]), ["phone"] = J.Str(p["phone"]), ["address"] = J.Str(p["address"]),
                ["notes"] = J.Str(p["notes"]), ["credit_limit"] = J.Str(p["credit_limit"]), ["is_system"] = J.Bool(p["is_system"]), ["is_active"] = J.Bool(p["is_active"]),
                ["user_id"] = J.Int(p["user_id"]), ["updated_at"] = J.Str(p["updated_at"]), ["local"] = 0, ["base"] = bas.ToJsonString(),
            }, replace: true);
        }
        foreach (var a in J.Arr(r, "accounts"))
            Db.Insert("accounts", new Dictionary<string, object?> { ["id"] = J.Int(a["id"]), ["party_id"] = J.Int(a["party_id"]), ["currency_id"] = J.Int(a["currency_id"]), ["category_id"] = J.Int(a["category_id"]), ["name"] = J.Str(a["name"]), ["name_local"] = J.Str(a["name_local"]), ["system_key"] = J.Str(a["system_key"]), ["is_active"] = J.Bool(a["is_active"]), ["money"] = J.Bool(a["money"]) }, replace: true);
        foreach (var x in J.Arr(r, "balances")) Db.Exec("INSERT OR REPLACE INTO balances (account_id, cents) VALUES (?, ?)", J.Int(x["account_id"]), C(x["balance"]));
        foreach (var x in J.Arr(r, "openings")) Db.Exec("INSERT OR REPLACE INTO openings (account_id, cents) VALUES (?, ?)", J.Int(x["account_id"]), C(x["balance"]));
        foreach (var l in J.Arr(r, "lines"))
            Db.Exec("INSERT OR REPLACE INTO lines (id, account_id, date, debit, credit, memo, number, type, void, source, source_id) VALUES (?,?,?,?,?,?,?,?,?,?,?)",
                J.Int(l["id"]), J.Int(l["account_id"]), J.Str(l["date"]), C(l["debit"]), C(l["credit"]), J.Str(l["memo"]), J.Str(l["number"]), J.Str(l["type"]), J.Bool(l["void"]), J.Str(l["source"]), J.Int(l["source_id"]));
        foreach (var it in J.Arr(r, "items"))
        {
            var id = J.Int(it["id"]);
            var bas = new JsonObject { ["name"] = J.Str(it["name"]), ["code"] = J.Str(it["code"]), ["unit"] = J.Str(it["unit"]), ["sale_price"] = J.Str(it["sale_price"]), ["cost_price"] = J.Str(it["cost_price"]), ["reorder_level"] = J.Str(it["reorder_level"]), ["track_stock"] = J.Bool(it["track_stock"]), ["is_active"] = J.Bool(it["is_active"]) };
            if (editing.Contains("i:" + id))
            {
                Db.Exec("UPDATE items SET base = ? WHERE key = ?", bas.ToJsonString(), "s:" + id);
                continue;
            }
            Db.Insert("items", new Dictionary<string, object?>
            {
                ["key"] = "s:" + id, ["id"] = id, ["name"] = J.Str(it["name"]), ["code"] = J.Str(it["code"]), ["unit"] = J.Str(it["unit"]), ["sale_price"] = J.Str(it["sale_price"]), ["cost_price"] = J.Str(it["cost_price"]),
                ["track_stock"] = J.Bool(it["track_stock"]), ["reorder_level"] = J.Str(it["reorder_level"]), ["is_active"] = J.Bool(it["is_active"]), ["notes"] = J.Str(it["notes"]), ["updated_at"] = J.Str(it["updated_at"]), ["local"] = 0, ["base"] = bas.ToJsonString(),
                ["category"] = J.Str(it["category"]), ["image"] = J.Str(it["image"]),
            }, replace: true);
        }
        if (J.Arr(r, "stocks").Any() || !full) Db.Exec("DELETE FROM stocks");
        foreach (var s in J.Arr(r, "stocks"))
            Db.Exec("INSERT OR REPLACE INTO stocks (item_id, warehouse_id, qty, avg_cost) VALUES (?,?,?,?)", J.Int(s["item_id"]), J.Int(s["warehouse_id"]), Fmt.Thousandths(J.Str(s["stock"])) ?? 0, J.Str(s["avg_cost"]));
        foreach (var v in J.Arr(r, "vouchers"))
        {
            var op = J.Str(v["op"]);
            Db.Insert("papers", new Dictionary<string, object?>
            {
                ["key"] = "v:" + J.Int(v["id"]), ["kind"] = J.Str(v["kind"]), ["number"] = J.Str(v["number"]), ["date"] = J.Str(v["date"]), ["party_key"] = J.Int(v["party_id"]) is int pid ? "s:" + pid : null,
                ["account_id"] = J.Int(v["account_id"]), ["other_account_id"] = J.Int(v["other_account_id"]), ["currency_id"] = J.Int(v["currency_id"]), ["amount"] = C(v["amount"]),
                ["other_currency_id"] = J.Int(v["other_currency_id"]), ["other_amount"] = v["other_amount"] == null ? null : C(v["other_amount"]), ["fee"] = v["fee"] == null ? null : C(v["fee"]),
                ["note"] = J.Str(v["note"]), ["by_name"] = J.Str(v["by"]), ["cancelled"] = J.Bool(v["cancelled"]), ["status"] = "synced", ["op"] = op, ["at"] = J.Str(v["at"]),
                ["extra"] = new JsonObject { ["due"] = J.Str(v["due"]), ["profit"] = J.Str(v["profit"]) }.ToJsonString(),
            }, replace: true);
            if (op != null) Db.Exec("DELETE FROM papers WHERE key = ?", "op:" + op);
        }
        foreach (var inv in J.Arr(r, "invoices"))
            Db.Insert("papers", new Dictionary<string, object?>
            {
                ["key"] = "i:" + J.Int(inv["id"]), ["kind"] = J.Str(inv["kind"]), ["number"] = J.Str(inv["number"]), ["date"] = J.Str(inv["date"]), ["party_key"] = J.Int(inv["party_id"]) is int pid ? "s:" + pid : null,
                ["currency_id"] = J.Int(inv["currency_id"]), ["amount"] = C(inv["total"]), ["note"] = J.Str(inv["note"]), ["by_name"] = J.Str(inv["by"]), ["cancelled"] = J.Bool(inv["cancelled"]), ["status"] = "synced", ["at"] = J.Str(inv["at"]),
                ["extra"] = new JsonObject { ["subtotal"] = J.Str(inv["subtotal"]), ["discount"] = J.Str(inv["discount"]), ["paid"] = J.Str(inv["paid"]), ["due"] = J.Str(inv["due"]), ["warehouse_id"] = J.Int(inv["warehouse_id"]), ["lines"] = inv["lines"]?.DeepClone() }.ToJsonString(),
            }, replace: true);
        foreach (var e in J.Arr(r, "expenses"))
            Db.Insert("papers", new Dictionary<string, object?>
            {
                ["key"] = "e:" + J.Int(e["id"]), ["kind"] = "expense", ["date"] = J.Str(e["date"]), ["account_id"] = J.Int(e["account_id"]), ["currency_id"] = J.Int(e["currency_id"]), ["amount"] = C(e["amount"]),
                ["note"] = J.Str(e["note"]), ["cancelled"] = J.Bool(e["cancelled"]), ["status"] = "synced", ["at"] = J.Str(e["at"]), ["extra"] = new JsonObject { ["category_id"] = J.Int(e["category_id"]) }.ToJsonString(),
            }, replace: true);

        // what was sent is now in what the server answered: the outbox copies go
        foreach (var o in Db.Query("SELECT * FROM outbox WHERE status = 'sent'"))
        {
            Db.Exec("DELETE FROM papers WHERE key = ?", "op:" + o.S("uuid"));
            if (o.S("type") == "cancel" && JsonNode.Parse(o.S("data")!)?["paper"] is JsonObject rf && rf["id"] != null)
                Db.Exec("UPDATE papers SET status = 'synced' WHERE key = ? AND status = 'cancel_pending'", rf["type"]!.ToString()[0] + ":" + J.Int(rf["id"]));
        }
        Db.Exec("DELETE FROM outbox WHERE status = 'sent'");
        SetMeta("since", J.Str(r["server_time"]));
        LicenceUntil = J.Str(r["business"]?["licence_until"]);
        SetMeta("licence_until", LicenceUntil);
        if (DateTime.TryParse(J.Str(r["server_time"]), null, System.Globalization.DateTimeStyles.RoundtripKind, out var st))
        {
            _confirmed = st.ToLocalTime();
            SetMeta("confirmed", _confirmed.Value.ToString("o"));
            if (_confirmed.Value > _seenAtStart + _running.Elapsed) { _seenAtStart = _confirmed.Value; _running.Restart(); }
        }
        SetMeta("line", (J.Int(r["line"]) ?? 0).ToString());
    }

    // -------------------------------------------------------------- the outbox added to the balances

    public void RefreshEffects()
    {
        var e = new Dictionary<string, long>();
        void Add(string k, long v) => e[k] = e.GetValueOrDefault(k) + v;
        Waiting = (int)Db.Scalar("SELECT COUNT(*) FROM outbox WHERE status = 'pending'");
        var accountCurrency = Db.Query("SELECT id, currency_id FROM accounts WHERE money = 1").ToDictionary(a => a.I("id"), a => a.I("currency_id"));
        foreach (var o in Db.Query("SELECT * FROM outbox WHERE status IN ('pending', 'sent') ORDER BY seq"))
        {
            var d = JsonNode.Parse(o.S("data")!)!.AsObject();
            long Amt(string k) => Fmt.Cents(J.Str(d[k])) ?? 0;
            var money = J.Int(d["money"]);
            var cur = money is int m && accountCurrency.TryGetValue(m, out var cc) ? cc : 0;
            switch (o.S("type"))
            {
                case "money_in":
                    Add("a:" + money, Amt("amount"));
                    Add($"p:{RefKey(d["party"])}:{cur}", -Amt("amount"));
                    break;
                case "money_out":
                    Add("a:" + money, -Amt("amount"));
                    Add($"p:{RefKey(d["party"])}:{cur}", Amt("amount"));
                    break;
                case "transfer":
                    Add("a:" + J.Int(d["from"]), -Amt("amount"));
                    Add("a:" + J.Int(d["to"]), Amt("amount") - Amt("fee"));
                    break;
                case "exchange":
                    Add("a:" + J.Int(d["from"]), -Amt("given"));
                    Add("a:" + J.Int(d["to"]), Amt("received"));
                    break;
                case "income":
                    Add("a:" + money, Amt("amount"));
                    break;
                case "expense":
                    Add("a:" + money, -Amt("amount"));
                    break;
                case "pos_sale":
                    if (d["party"] != null) Add($"p:{RefKey(d["party"])}:{J.Int(d["currency"])}", Amt("total") - Amt("settled"));
                    foreach (var pay in (d["payments"] as JsonArray ?? []).OfType<JsonObject>())
                        Add("a:" + J.Int(pay["money"]), Fmt.Cents(J.Str(pay["amount"])) ?? 0);
                    foreach (var l in (d["lines"] as JsonArray ?? []).OfType<JsonObject>())
                        Add("i:" + RefKey(l["item"]), -(Fmt.Thousandths(J.Str(l["qty"])) ?? 0));
                    break;
                case "sale" or "purchase" or "sale_return" or "purchase_return":
                    var kind = o.S("type");
                    var sign = kind is "sale" or "purchase_return" ? 1 : -1;
                    if (d["party"] != null) Add($"p:{RefKey(d["party"])}:{J.Int(d["currency"])}", sign * (Amt("total") - Amt("paid")));
                    if (money != null && Amt("paid") > 0) Add("a:" + money, sign * Amt("paid"));
                    var stockSign = kind is "purchase" or "sale_return" ? 1 : -1;
                    foreach (var l in (d["lines"] as JsonArray ?? []).OfType<JsonObject>())
                        Add("i:" + RefKey(l["item"]), stockSign * (Fmt.Thousandths(J.Str(l["qty"])) ?? 0));
                    break;
            }
        }
        _effects = e;
    }

    /// <summary>{"id": 12} → "s:12"; {"op": uuid} → "s:&lt;server id&gt;" once known, else "l:uuid".</summary>
    public string RefKey(JsonNode? rf)
    {
        if (rf is not JsonObject o) return "";
        if (o["id"] != null) return "s:" + J.Int(o["id"]);
        var op = J.Str(o["op"]);
        if (op == null) return "";
        var id = Db.One("SELECT server_id FROM outbox WHERE uuid = ?", op)?.IN("server_id");
        return id != null ? "s:" + id : "l:" + op;
    }

    public static JsonObject Ref(string key) => key.StartsWith("s:") ? new JsonObject { ["id"] = int.Parse(key[2..]) } : new JsonObject { ["op"] = key[2..] };

    // -------------------------------------------------------------- the subscription

    /// <summary>
    /// The time the app goes by: the computer's clock, but never earlier than the latest time it has
    /// seen (its own or the server's) plus the time it has been running since. A clock turned back
    /// does not stop the days from counting.
    /// </summary>
    public DateTime Now
    {
        get
        {
            var trusted = _seenAtStart == DateTime.MinValue ? DateTime.Now : _seenAtStart + _running.Elapsed;
            var now = DateTime.Now > trusted ? DateTime.Now : trusted;
            if (now - _seenAtStart > TimeSpan.FromMinutes(5) || _seenAtStart == DateTime.MinValue)
            {
                _seenAtStart = now;
                _running.Restart();
                try { SetMeta("seen", now.ToString("o")); } catch (Exception) { /* the next look writes it */ }
            }
            return now;
        }
    }

    /// <summary>Why the app may only show the books now (null: it may record).</summary>
    public string? BlockReason
    {
        get
        {
            if (!SignedIn) return null;
            if (Locked) return L.T("locked");
            var now = Now;
            if (LicenceUntil != null && string.CompareOrdinal(Fmt.Iso(now), LicenceUntil) > 0) return L.T("blocked_ended");
            if (_confirmed == null || now - _confirmed.Value > TimeSpan.FromDays(CheckInDays)) return L.T("blocked_sync", ("days", CheckInDays));
            return null;
        }
    }

    public bool MayRecord => BlockReason == null;

    private void Guard()
    {
        if (BlockReason is { } why) throw new LicenceException(why);
    }

    // -------------------------------------------------------------- reading

    public List<Party> Parties(string? groupType = null, int? groupId = null, string search = "", bool activeOnly = true)
    {
        var where = new List<string>();
        var args = new List<object?>();
        if (activeOnly) where.Add("p.is_active = 1");
        if (groupId != null) { where.Add("p.group_id = ?"); args.Add(groupId); }
        else if (groupType != null) { where.Add("g.type = ?"); args.Add(groupType); }
        if (!string.IsNullOrWhiteSpace(search))
        {
            where.Add("(p.name LIKE ? OR p.phone LIKE ?)");
            args.Add($"%{search.Trim()}%");
            args.Add($"%{Fmt.LatinDigits(search.Trim())}%");
        }
        var list = Db.Query($"SELECT p.* FROM parties p LEFT JOIN groups g ON g.id = p.group_id {(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")} ORDER BY p.name COLLATE NOCASE", args.ToArray())
            .Select(r => new Party(r)).ToList();
        FillBalances(list);
        return list;
    }

    public Party? PartyByKey(string key)
    {
        var r = Db.One("SELECT * FROM parties WHERE key = ?", key);
        if (r == null) return null;
        var p = new Party(r);
        FillBalances([p]);
        return p;
    }

    private void FillBalances(List<Party> list)
    {
        if (list.Count == 0) return;
        var byParty = new Dictionary<int, Dictionary<int, long>>();
        foreach (var r in Db.Query("SELECT a.party_id, a.currency_id, COALESCE(b.cents, 0) cents FROM accounts a LEFT JOIN balances b ON b.account_id = a.id WHERE a.party_id IS NOT NULL"))
        {
            var m = byParty.TryGetValue(r.I("party_id"), out var x) ? x : byParty[r.I("party_id")] = [];
            m[r.I("currency_id")] = m.GetValueOrDefault(r.I("currency_id")) + r.L("cents");
        }
        foreach (var p in list)
        {
            var m = p.Id is int id && byParty.TryGetValue(id, out var b) ? new Dictionary<int, long>(b) : [];
            foreach (var c in Currencies)
                if (_effects.TryGetValue($"p:{p.Key}:{c.Id}", out var extra)) m[c.Id] = m.GetValueOrDefault(c.Id) + extra;
            foreach (var k in m.Where(kv => kv.Value == 0).Select(kv => kv.Key).ToList()) m.Remove(k);
            p.Balances = m;
        }
    }

    public List<MoneyAccount> MoneyAccounts(int? currencyId = null)
    {
        var rows = Db.Query(
            "SELECT a.id, a.currency_id, a.name, a.name_local, p.key pkey, p.name pname, g.key gkey, COALESCE(b.cents, 0) cents FROM accounts a " +
            "LEFT JOIN parties p ON p.id = a.party_id LEFT JOIN groups g ON g.id = p.group_id LEFT JOIN balances b ON b.account_id = a.id " +
            "WHERE a.money = 1 AND a.is_active = 1 AND (p.key IS NULL OR p.is_active = 1) " + (currencyId != null ? "AND a.currency_id = ? " : "") +
            "ORDER BY CASE g.key WHEN 'cash' THEN 0 ELSE 1 END, pname, a.currency_id", currencyId != null ? [currencyId] : []);
        return rows.Select(r =>
        {
            var label = r.S("pname") ?? (L.Rtl ? r.S("name_local") : null) ?? r.S("name") ?? "";
            return new MoneyAccount(r.I("id"), r.S("pkey"), label, r.I("currency_id"), r.S("gkey") ?? "cash") { Cents = r.L("cents") + _effects.GetValueOrDefault("a:" + r.I("id")) };
        }).ToList();
    }

    public MoneyAccount? DefaultMoney(int? currencyId = null)
    {
        var c = currencyId ?? BaseCurrencyId;
        var list = MoneyAccounts(currencyId);
        return list.FirstOrDefault(m => m.CurrencyId == c && m.GroupKey == "cash") ?? list.FirstOrDefault(m => m.CurrencyId == c) ?? list.FirstOrDefault();
    }

    /// <summary>The account ids of a party in one currency (its statement), or one money account.</summary>
    public List<int> AccountIds(Party p, int currencyId) =>
        p.Id == null ? [] : Db.Query("SELECT id FROM accounts WHERE party_id = ? AND currency_id = ?", p.Id, currencyId).Select(r => r.I("id")).ToList();

    public List<(int currencyId, int? accountId)> StatementTabs(Party p)
    {
        var tabs = new List<(int, int?)>();
        var g = GroupOf(p.GroupId);
        if (g?.IsMoney == true && p.Id != null)
        {
            foreach (var a in Db.Query("SELECT id, currency_id FROM accounts WHERE party_id = ? AND is_active = 1 ORDER BY currency_id", p.Id)) tabs.Add((a.I("currency_id"), a.I("id")));
            return tabs;
        }
        var ids = new HashSet<int>(p.Balances.Keys);
        if (p.Id != null) foreach (var a in Db.Query("SELECT currency_id FROM accounts WHERE party_id = ?", p.Id)) ids.Add(a.I("currency_id"));
        if (ids.Count == 0) ids.Add(BaseCurrencyId);
        foreach (var c in Currencies) if (ids.Contains(c.Id)) tabs.Add((c.Id, null));
        return tabs;
    }

    public List<StatementLine> Statement(Party p, int currencyId, int? accountId = null, string? from = null, string? to = null)
    {
        var outList = new List<StatementLine>();
        var ids = accountId != null ? [accountId.Value] : AccountIds(p, currencyId);
        long opening = 0;
        if (ids.Count > 0)
        {
            var marks = string.Join(",", ids.Select(_ => "?"));
            opening = Db.Scalar($"SELECT COALESCE(SUM(cents), 0) FROM openings WHERE account_id IN ({marks})", ids.Cast<object?>().ToArray());
            foreach (var l in Db.Query($"SELECT * FROM lines WHERE account_id IN ({marks}) AND void = 0 ORDER BY date, id", ids.Cast<object?>().ToArray()))
                outList.Add(new StatementLine(l.S("date")!, l.S("memo") ?? "", l.S("number"), l.L("debit"), l.L("credit")));
        }
        foreach (var paper in Db.Query("SELECT p.*, o.type otype, o.data odata FROM papers p JOIN outbox o ON o.uuid = p.op WHERE p.key LIKE 'op:%' AND p.status IN ('pending', 'sent') ORDER BY p.date, p.at"))
        {
            var d = JsonNode.Parse(paper.S("odata")!)!.AsObject();
            var type = paper.S("otype")!;
            long effect = 0;
            long A(string k) => Fmt.Cents(J.Str(d[k])) ?? 0;
            var invoice = type is "sale" or "purchase" or "sale_return" or "purchase_return";
            var sign = type is "sale" or "purchase_return" ? 1 : -1;
            if (accountId != null)
            {
                var money = J.Int(d["money"]);
                if (type == "money_in" && money == accountId) effect = paper.L("amount");
                if (type == "money_out" && money == accountId) effect = -paper.L("amount");
                if (type == "expense" && money == accountId) effect = -paper.L("amount");
                if (type == "income" && money == accountId) effect = paper.L("amount");
                if (type == "transfer") effect = J.Int(d["from"]) == accountId ? -A("amount") : J.Int(d["to"]) == accountId ? A("amount") - A("fee") : 0;
                if (type == "exchange") effect = J.Int(d["from"]) == accountId ? -A("given") : J.Int(d["to"]) == accountId ? A("received") : 0;
                if (invoice && money == accountId) effect = sign * A("paid");
                if (type == "pos_sale") effect = (d["payments"] as JsonArray ?? []).OfType<JsonObject>().Where(x => J.Int(x["money"]) == accountId).Sum(x => Fmt.Cents(J.Str(x["amount"])) ?? 0);
            }
            else if (paper.S("party_key") == p.Key || (d["party"] != null && RefKey(d["party"]) == p.Key))
            {
                if (type == "money_in" && paper.I("currency_id") == currencyId) effect = -paper.L("amount");
                if (type == "money_out" && paper.I("currency_id") == currencyId) effect = paper.L("amount");
                if (invoice && J.Int(d["currency"]) == currencyId) effect = sign * (A("total") - A("paid"));
                if (type == "pos_sale" && J.Int(d["currency"]) == currencyId) effect = A("total") - A("settled");
            }
            if (effect != 0) outList.Add(new StatementLine(paper.S("date")!, L.T(type) + (paper.S("note") is { Length: > 0 } n ? " · " + n : ""), null, Math.Max(effect, 0), Math.Max(-effect, 0), true));
        }
        outList = outList.OrderBy(l => l.Date, StringComparer.Ordinal).ToList();
        // a period: what came before it joins the opening
        var running = opening;
        var shown = new List<StatementLine>();
        foreach (var l in outList)
        {
            if (from != null && string.CompareOrdinal(l.Date, from) < 0) { running += l.Debit - l.Credit; continue; }
            if (to != null && string.CompareOrdinal(l.Date, to) > 0) continue;
            shown.Add(l);
        }
        var head = new StatementLine(from ?? "", L.T("opening"), null, 0, 0) { Balance = running };
        foreach (var l in shown)
        {
            running += l.Debit - l.Credit;
            l.Balance = running;
        }
        return [head, .. shown];
    }

    public List<Row> Papers(string? from = null, string? to = null, string? kind = null, string? partyKey = null, string search = "", int limit = 2000)
    {
        var where = new List<string>();
        var args = new List<object?>();
        if (from != null) { where.Add("date >= ?"); args.Add(from); }
        if (to != null) { where.Add("date <= ?"); args.Add(to); }
        if (kind != null) { where.Add("kind = ?"); args.Add(kind); }
        if (partyKey != null) { where.Add("party_key = ?"); args.Add(partyKey); }
        if (!string.IsNullOrWhiteSpace(search))
        {
            where.Add("(number LIKE ? OR note LIKE ?)");
            args.Add($"%{Fmt.LatinDigits(search.Trim())}%");
            args.Add($"%{search.Trim()}%");
        }
        args.Add(limit);
        return Db.Query($"SELECT * FROM papers {(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")} ORDER BY CASE WHEN key LIKE 'op:%' THEN 0 ELSE 1 END, date DESC, at DESC, key DESC LIMIT ?", args.ToArray());
    }

    public Row? Paper(string key) => Db.One("SELECT * FROM papers WHERE key = ?", key);

    public string PartyName(string? key) => key == null ? "" : Db.One("SELECT name FROM parties WHERE key = ?", key)?.S("name") ?? "";

    public string AccountName(int? id)
    {
        if (id == null) return "";
        var x = Db.One("SELECT a.name, a.name_local, p.name pname, a.currency_id FROM accounts a LEFT JOIN parties p ON p.id = a.party_id WHERE a.id = ?", id);
        return x == null ? "" : $"{x.S("pname") ?? (L.Rtl ? x.S("name_local") : null) ?? x.S("name")} · {Code(x.IN("currency_id"))}";
    }

    public List<Item> Items(string search = "", bool activeOnly = true)
    {
        var where = new List<string>();
        var args = new List<object?>();
        if (activeOnly) where.Add("is_active = 1");
        if (!string.IsNullOrWhiteSpace(search))
        {
            where.Add("(name LIKE ? OR code LIKE ?)");
            args.Add($"%{search.Trim()}%");
            args.Add($"%{Fmt.LatinDigits(search.Trim())}%");
        }
        var list = Db.Query($"SELECT * FROM items {(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")} ORDER BY name COLLATE NOCASE", args.ToArray()).Select(r => new Item(r)).ToList();
        var stock = new Dictionary<int, long>();
        foreach (var s in Db.Query("SELECT item_id, SUM(qty) q FROM stocks GROUP BY item_id")) stock[s.I("item_id")] = s.L("q");
        foreach (var it in list) it.Stock = (it.Id is int id ? stock.GetValueOrDefault(id) : 0) + _effects.GetValueOrDefault("i:" + it.Key);
        return list;
    }

    public Item? ItemByKey(string key) => Items(activeOnly: false).FirstOrDefault(i => i.Key == key);

    public long? Convert(long amount, int fromId, int toId)
    {
        if (fromId == toId) return amount;
        decimal? ToBase(int id) => id == BaseCurrencyId ? 1m : decimal.TryParse(Rates.GetValueOrDefault(id), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : null;
        var a = ToBase(fromId);
        var b = ToBase(toId);
        if (a == null || b == null || b == 0) return null;
        return (long)Math.Round(amount * a.Value / b.Value, MidpointRounding.AwayFromZero);
    }

    public List<Row> Rejected() => Db.Query("SELECT * FROM outbox WHERE status = 'error' ORDER BY seq");

    // -------------------------------------------------------------- recording

    private string Record(string type, JsonObject data, Dictionary<string, object?>? paper = null)
    {
        Guard();
        var uuid = Guid.NewGuid().ToString();
        var now = DateTime.Now.ToString("o");
        Db.Transaction(() =>
        {
            Db.Exec("INSERT INTO outbox (uuid, type, data, status, created_at) VALUES (?, ?, ?, 'pending', ?)", uuid, type, data.ToJsonString(), now);
            if (paper != null)
            {
                var row = new Dictionary<string, object?> { ["key"] = "op:" + uuid, ["kind"] = type, ["status"] = "pending", ["op"] = uuid, ["at"] = now, ["by_name"] = UserName };
                foreach (var kv in paper) row[kv.Key] = kv.Value;
                Db.Insert("papers", row);
            }
        });
        RefreshEffects();
        Notify();
        SyncSoon();
        return uuid;
    }

    public string RecordMoney(string kind, string partyKey, MoneyAccount money, long amount, string date, string note, string? due = null)
    {
        var d = new JsonObject { ["party"] = Ref(partyKey), ["money"] = money.AccountId, ["amount"] = Fmt.PlainMoney(amount), ["date"] = date, ["note"] = note };
        if (due != null && kind == "money_in") d["due"] = due;
        return Record(kind, d, new() { ["date"] = date, ["party_key"] = partyKey, ["account_id"] = money.AccountId, ["currency_id"] = money.CurrencyId, ["amount"] = amount, ["note"] = note });
    }

    public string RecordTransfer(MoneyAccount from, MoneyAccount to, long amount, long fee, string date, string note) =>
        Record("transfer", new JsonObject { ["from"] = from.AccountId, ["to"] = to.AccountId, ["amount"] = Fmt.PlainMoney(amount), ["fee"] = Fmt.PlainMoney(fee), ["date"] = date, ["note"] = note },
            new() { ["date"] = date, ["account_id"] = from.AccountId, ["other_account_id"] = to.AccountId, ["currency_id"] = from.CurrencyId, ["amount"] = amount, ["fee"] = fee, ["note"] = note });

    public string RecordExchange(MoneyAccount from, MoneyAccount to, long given, long received, string date, string note) =>
        Record("exchange", new JsonObject { ["from"] = from.AccountId, ["to"] = to.AccountId, ["given"] = Fmt.PlainMoney(given), ["received"] = Fmt.PlainMoney(received), ["date"] = date, ["note"] = note },
            new() { ["date"] = date, ["account_id"] = from.AccountId, ["other_account_id"] = to.AccountId, ["currency_id"] = from.CurrencyId, ["amount"] = given, ["other_currency_id"] = to.CurrencyId, ["other_amount"] = received, ["note"] = note });

    public string RecordExpense(string kind, Category category, MoneyAccount money, long amount, string date, string note) =>
        Record(kind, new JsonObject { ["category"] = category.Id, ["money"] = money.AccountId, ["amount"] = Fmt.PlainMoney(amount), ["date"] = date, ["note"] = note },
            new() { ["date"] = date, ["account_id"] = money.AccountId, ["currency_id"] = money.CurrencyId, ["amount"] = amount, ["note"] = note.Length == 0 ? category.Label : note, ["extra"] = new JsonObject { ["category_id"] = category.Id }.ToJsonString() });

    public string RecordInvoice(string kind, string? partyKey, int currencyId, List<InvoiceLine> lines, long discount, long paid, MoneyAccount? money, int? warehouseId, string date, string note)
    {
        var subtotal = lines.Sum(l => l.Amount);
        var total = subtotal - discount;
        var jl = new JsonArray();
        var el = new JsonArray();
        foreach (var l in lines)
        {
            jl.Add(new JsonObject { ["item"] = Ref(l.ItemKey), ["qty"] = Fmt.PlainQty(l.Qty), ["price"] = Fmt.PlainMoney(l.Price) });
            el.Add(new JsonObject { ["item_key"] = l.ItemKey, ["qty"] = Fmt.PlainQty(l.Qty), ["price"] = Fmt.PlainMoney(l.Price), ["amount"] = Fmt.PlainMoney(l.Amount) });
        }
        var d = new JsonObject
        {
            ["party"] = partyKey == null ? null : Ref(partyKey), ["currency"] = currencyId, ["discount"] = Fmt.PlainMoney(discount), ["paid"] = Fmt.PlainMoney(paid),
            ["money"] = money?.AccountId, ["warehouse"] = warehouseId, ["date"] = date, ["note"] = note, ["total"] = Fmt.PlainMoney(total), ["lines"] = jl,
        };
        return Record(kind, d, new()
        {
            ["date"] = date, ["party_key"] = partyKey, ["currency_id"] = currencyId, ["amount"] = total, ["note"] = note, ["account_id"] = money?.AccountId,
            ["extra"] = new JsonObject { ["subtotal"] = Fmt.PlainMoney(subtotal), ["discount"] = Fmt.PlainMoney(discount), ["paid"] = Fmt.PlainMoney(paid), ["lines"] = el }.ToJsonString(),
        });
    }

    /// <summary>What one unit of a currency is worth in the base currency (1 for the base, null without a rate).</summary>
    public decimal? RateOf(int currencyId)
    {
        if (currencyId == BaseCurrencyId) return 1m;
        return Rates.TryGetValue(currencyId, out var r) && decimal.TryParse(r, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
    }

    /// <summary>
    /// A sale at the till, without internet: paid from one or more boxes, in any currency, the rest left on the
    /// account of the customer (a cash customer pays it all). Sent as one paper when there is internet.
    /// </summary>
    public string RecordPos(string? partyKey, int currencyId, List<InvoiceLine> lines, long discount, List<(MoneyAccount box, long cents)> payments, int? warehouseId, string date, string note)
    {
        var subtotal = lines.Sum(l => l.Amount);
        var total = subtotal - discount;
        if (lines.Count == 0) throw new InvalidOperationException(L.T("need_a_product"));
        var pays = new JsonArray();
        long settled = 0;
        foreach (var (box, cents) in payments.Where(p => p.cents > 0))
        {
            var worth = Convert(cents, box.CurrencyId, currencyId) ?? throw new InvalidOperationException(L.T("no_rate_for", ("code", Code(box.CurrencyId))));
            settled += worth;
            pays.Add(new JsonObject { ["money"] = box.AccountId, ["amount"] = Fmt.PlainMoney(cents), ["worth"] = Fmt.PlainMoney(worth) });
        }
        if (partyKey == null && Math.Abs(total - settled) > 100) throw new InvalidOperationException(L.T("cash_customer_pays_all"));
        if (partyKey == null) settled = total;
        if (settled > total + 100) throw new InvalidOperationException(L.T("paid_more_than_total"));
        var jl = new JsonArray();
        var el = new JsonArray();
        foreach (var l in lines)
        {
            jl.Add(new JsonObject { ["item"] = Ref(l.ItemKey), ["qty"] = Fmt.PlainQty(l.Qty), ["price"] = Fmt.PlainMoney(l.Price) });
            el.Add(new JsonObject { ["item_key"] = l.ItemKey, ["qty"] = Fmt.PlainQty(l.Qty), ["price"] = Fmt.PlainMoney(l.Price), ["amount"] = Fmt.PlainMoney(l.Amount) });
        }
        var d = new JsonObject
        {
            ["party"] = partyKey == null ? null : Ref(partyKey), ["currency"] = currencyId, ["discount"] = Fmt.PlainMoney(discount), ["payments"] = pays,
            ["warehouse"] = warehouseId, ["date"] = date, ["note"] = note, ["total"] = Fmt.PlainMoney(total), ["settled"] = Fmt.PlainMoney(settled), ["lines"] = jl,
        };
        return Record("pos_sale", d, new()
        {
            ["date"] = date, ["party_key"] = partyKey, ["currency_id"] = currencyId, ["amount"] = total, ["note"] = note, ["account_id"] = payments.FirstOrDefault().box?.AccountId,
            ["extra"] = new JsonObject { ["subtotal"] = Fmt.PlainMoney(subtotal), ["discount"] = Fmt.PlainMoney(discount), ["paid"] = Fmt.PlainMoney(settled), ["lines"] = el, ["payments"] = pays.DeepClone() }.ToJsonString(),
        });
    }

    /// <summary>The small picture of a product, kept beside the books; fetched when there is internet.</summary>
    public async Task<string?> Picture(Item item)
    {
        if (item.Id is not int id || string.IsNullOrEmpty(item.Image)) return null;
        var dir = Path.Combine(Path.GetDirectoryName(Db.Path) ?? Path.GetTempPath(), "pictures");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{id}-{(uint)item.Image.GetHashCode():x8}.jpg");
        if (File.Exists(file)) return file;
        try
        {
            var bytes = await new Api(Host!, Token).GetBytes($"items/{id}/image?size=thumb").ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0) return null;
            await File.WriteAllBytesAsync(file, bytes).ConfigureAwait(false);
            return file;
        }
        catch (Exception) { return null; }
    }

    /// <summary>A new account (existing == null) or a change to one. Answers the key of the account.</summary>
    public string SaveParty(Party? existing, JsonObject values)
    {
        Guard();
        if (existing == null)
        {
            var uuid = Guid.NewGuid().ToString();
            Db.Transaction(() =>
            {
                Db.Insert("parties", new Dictionary<string, object?> { ["key"] = "l:" + uuid, ["group_id"] = J.Int(values["group"]), ["name"] = J.Str(values["name"]), ["phone"] = J.Str(values["phone"]), ["address"] = J.Str(values["address"]), ["notes"] = J.Str(values["notes"]), ["credit_limit"] = J.Str(values["credit_limit"]), ["is_active"] = 1, ["local"] = 1 });
                Db.Exec("INSERT INTO outbox (uuid, type, data, status, created_at) VALUES (?, 'party.save', ?, 'pending', ?)", uuid, new JsonObject { ["after"] = values.DeepClone() }.ToJsonString(), DateTime.Now.ToString("o"));
            });
            RefreshEffects();
            Notify();
            SyncSoon();
            return "l:" + uuid;
        }
        Db.Exec("UPDATE parties SET group_id = ?, name = ?, phone = ?, address = ?, notes = ?, credit_limit = ?, is_active = ?, local = CASE WHEN key LIKE 'l:%' THEN local ELSE 1 END WHERE key = ?",
            J.Int(values["group"]), J.Str(values["name"]), J.Str(values["phone"]), J.Str(values["address"]), J.Str(values["notes"]), J.Str(values["credit_limit"]), values["is_active"]?.GetValue<bool>() == false ? 0 : 1, existing.Key);
        if (existing.IsLocal && Db.One("SELECT status FROM outbox WHERE uuid = ?", existing.Key[2..])?.S("status") == "pending")
        {
            Db.Exec("UPDATE outbox SET data = ? WHERE uuid = ?", new JsonObject { ["after"] = values.DeepClone() }.ToJsonString(), existing.Key[2..]);
            Notify();
            return existing.Key;
        }
        Record("party.save", new JsonObject { ["party"] = Ref(existing.Key), ["before"] = existing.Base, ["after"] = values.DeepClone() });
        return existing.Key;
    }

    public string SaveItem(Item? existing, JsonObject values)
    {
        Guard();
        if (existing == null)
        {
            var uuid = Guid.NewGuid().ToString();
            Db.Transaction(() =>
            {
                Db.Insert("items", new Dictionary<string, object?> { ["key"] = "l:" + uuid, ["name"] = J.Str(values["name"]), ["code"] = J.Str(values["code"]), ["unit"] = J.Str(values["unit"]), ["sale_price"] = J.Str(values["sale_price"]), ["cost_price"] = J.Str(values["cost_price"]), ["track_stock"] = values["track_stock"]?.GetValue<bool>() == false ? 0 : 1, ["reorder_level"] = J.Str(values["reorder_level"]), ["is_active"] = 1, ["local"] = 1 });
                Db.Exec("INSERT INTO outbox (uuid, type, data, status, created_at) VALUES (?, 'item.save', ?, 'pending', ?)", uuid, new JsonObject { ["after"] = values.DeepClone() }.ToJsonString(), DateTime.Now.ToString("o"));
            });
            RefreshEffects();
            Notify();
            SyncSoon();
            return "l:" + uuid;
        }
        Db.Exec("UPDATE items SET name = ?, code = ?, unit = ?, sale_price = ?, cost_price = ?, track_stock = ?, reorder_level = ?, is_active = ?, local = CASE WHEN key LIKE 'l:%' THEN local ELSE 1 END WHERE key = ?",
            J.Str(values["name"]), J.Str(values["code"]), J.Str(values["unit"]), J.Str(values["sale_price"]), J.Str(values["cost_price"]), values["track_stock"]?.GetValue<bool>() == false ? 0 : 1, J.Str(values["reorder_level"]), values["is_active"]?.GetValue<bool>() == false ? 0 : 1, existing.Key);
        if (existing.IsLocal && Db.One("SELECT status FROM outbox WHERE uuid = ?", existing.Key[2..])?.S("status") == "pending")
        {
            Db.Exec("UPDATE outbox SET data = ? WHERE uuid = ?", new JsonObject { ["after"] = values.DeepClone() }.ToJsonString(), existing.Key[2..]);
            Notify();
            return existing.Key;
        }
        Record("item.save", new JsonObject { ["item"] = Ref(existing.Key), ["before"] = existing.Base, ["after"] = values.DeepClone() });
        return existing.Key;
    }

    public void SetRate(int currencyId, string rate)
    {
        Guard();
        Db.Exec("INSERT OR REPLACE INTO rates (currency_id, rate, at) VALUES (?, ?, ?)", currencyId, rate, DateTime.Now.ToString("o"));
        Rates[currencyId] = rate;
        Record("rate", new JsonObject { ["currency"] = currencyId, ["rate"] = rate });
    }

    /// <summary>A paper still in the outbox is simply taken out; one the server has is cancelled there.</summary>
    public void CancelPaper(Row paper, string reason)
    {
        var key = paper.S("key")!;
        if (key.StartsWith("op:"))
        {
            var uuid = key[3..];
            var status = Db.One("SELECT status FROM outbox WHERE uuid = ?", uuid)?.S("status");
            if (status is "pending" or "error")
            {
                Db.Exec("DELETE FROM outbox WHERE uuid = ?", uuid);
                Db.Exec("DELETE FROM papers WHERE key = ?", key);
                RefreshEffects();
                Notify();
                return;
            }
            Record("cancel", new JsonObject { ["paper"] = new JsonObject { ["op"] = uuid }, ["reason"] = reason });
            return;
        }
        Guard();
        var type = key[0] switch { 'v' => "voucher", 'i' => "invoice", _ => "expense" };
        Db.Exec("UPDATE papers SET status = 'cancel_pending' WHERE key = ?", key);
        Record("cancel", new JsonObject { ["paper"] = new JsonObject { ["type"] = type, ["id"] = int.Parse(key[2..]) }, ["reason"] = reason });
    }

    public void Retry(string uuid)
    {
        Db.Exec("UPDATE outbox SET status = 'pending', message = NULL WHERE uuid = ?", uuid);
        Db.Exec("UPDATE papers SET status = 'pending', message = NULL WHERE key = ?", "op:" + uuid);
        RefreshEffects();
        Notify();
        SyncSoon();
    }

    public async Task ResolveConflict(int id, string choice)
    {
        await new Api(Host!, Token).Post($"conflicts/{id}", new JsonObject { ["choice"] = choice }).ConfigureAwait(false);
        await Sync().ConfigureAwait(false);
    }
}

/// <summary>The app may not record now (the subscription ended, or it has not checked in for too long).</summary>
public sealed class LicenceException(string message) : Exception(message);

/// <summary>Reading JSON values the server sends as numbers, strings or booleans.</summary>
public static class J
{
    public static string? Str(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.ToJsonString(),
        _ => n.ToJsonString(),
    };

    public static int? Int(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<int>(out var i) => i,
        JsonValue v when v.TryGetValue<long>(out var l) => (int)l,
        JsonValue v when v.TryGetValue<string>(out var s) && int.TryParse(s, out var i2) => i2,
        _ => null,
    };

    public static long? Long(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<long>(out var l) => l,
        JsonValue v when v.TryGetValue<int>(out var i) => i,
        JsonValue v when v.TryGetValue<string>(out var s) && long.TryParse(s, out var l2) => l2,
        _ => null,
    };

    public static bool Bool(JsonNode? n) => n switch
    {
        null => false,
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        JsonValue v when v.TryGetValue<int>(out var i) => i != 0,
        JsonValue v when v.TryGetValue<string>(out var s) => s is "1" or "true",
        _ => false,
    };

    public static IEnumerable<JsonObject> Arr(JsonObject o, string key) => (o[key] as JsonArray ?? []).OfType<JsonObject>();
}

/// <summary>The tables of the copy on the computer (the same as the phone app).</summary>
public static class Schema
{
    public static void Create(SqliteDb d)
    {
        foreach (var sql in new[]
        {
            "CREATE TABLE IF NOT EXISTS meta (k TEXT PRIMARY KEY, v TEXT)",
            "CREATE TABLE IF NOT EXISTS pages (path TEXT, lang TEXT, data TEXT, at TEXT, PRIMARY KEY (path, lang))",
            "CREATE TABLE IF NOT EXISTS currencies (id INTEGER PRIMARY KEY, code TEXT, name TEXT, name_local TEXT, symbol TEXT, is_base INTEGER, is_active INTEGER, sort INTEGER)",
            "CREATE TABLE IF NOT EXISTS rates (currency_id INTEGER PRIMARY KEY, rate TEXT, buy TEXT, sell TEXT, at TEXT)",
            "CREATE TABLE IF NOT EXISTS groups (id INTEGER PRIMARY KEY, key TEXT, name TEXT, name_fa TEXT, name_ps TEXT, type TEXT, is_active INTEGER, sort INTEGER)",
            "CREATE TABLE IF NOT EXISTS categories (id INTEGER PRIMARY KEY, key TEXT, name TEXT, name_local TEXT, nature TEXT)",
            "CREATE TABLE IF NOT EXISTS warehouses (id INTEGER PRIMARY KEY, name TEXT, is_default INTEGER, is_active INTEGER)",
            "CREATE TABLE IF NOT EXISTS units (id INTEGER PRIMARY KEY, name TEXT, name_local TEXT)",
            "CREATE TABLE IF NOT EXISTS parties (key TEXT PRIMARY KEY, id INTEGER, group_id INTEGER, name TEXT, phone TEXT, address TEXT, notes TEXT, credit_limit TEXT, is_system INTEGER DEFAULT 0, is_active INTEGER DEFAULT 1, user_id INTEGER, updated_at TEXT, local INTEGER DEFAULT 0, base TEXT)",
            "CREATE INDEX IF NOT EXISTS parties_id ON parties(id)",
            "CREATE TABLE IF NOT EXISTS accounts (id INTEGER PRIMARY KEY, party_id INTEGER, currency_id INTEGER, category_id INTEGER, name TEXT, name_local TEXT, system_key TEXT, is_active INTEGER, money INTEGER)",
            "CREATE INDEX IF NOT EXISTS accounts_party ON accounts(party_id, currency_id)",
            "CREATE TABLE IF NOT EXISTS balances (account_id INTEGER PRIMARY KEY, cents INTEGER)",
            "CREATE TABLE IF NOT EXISTS openings (account_id INTEGER PRIMARY KEY, cents INTEGER)",
            "CREATE TABLE IF NOT EXISTS lines (id INTEGER PRIMARY KEY, account_id INTEGER, date TEXT, debit INTEGER, credit INTEGER, memo TEXT, number TEXT, type TEXT, void INTEGER, source TEXT, source_id INTEGER)",
            "CREATE INDEX IF NOT EXISTS lines_account ON lines(account_id, date, id)",
            "CREATE TABLE IF NOT EXISTS items (key TEXT PRIMARY KEY, id INTEGER, name TEXT, code TEXT, unit TEXT, sale_price TEXT, cost_price TEXT, track_stock INTEGER, reorder_level TEXT, is_active INTEGER, notes TEXT, updated_at TEXT, local INTEGER DEFAULT 0, base TEXT)",
            "CREATE INDEX IF NOT EXISTS items_id ON items(id)",
            "CREATE TABLE IF NOT EXISTS stocks (item_id INTEGER, warehouse_id INTEGER, qty INTEGER, avg_cost TEXT, PRIMARY KEY (item_id, warehouse_id))",
            "CREATE TABLE IF NOT EXISTS papers (key TEXT PRIMARY KEY, kind TEXT, number TEXT, date TEXT, party_key TEXT, account_id INTEGER, other_account_id INTEGER, currency_id INTEGER, amount INTEGER, other_currency_id INTEGER, other_amount INTEGER, fee INTEGER, note TEXT, by_name TEXT, cancelled INTEGER DEFAULT 0, status TEXT, op TEXT, message TEXT, at TEXT, extra TEXT)",
            "CREATE INDEX IF NOT EXISTS papers_date ON papers(date, at)",
            "CREATE INDEX IF NOT EXISTS papers_op ON papers(op)",
            "CREATE TABLE IF NOT EXISTS outbox (seq INTEGER PRIMARY KEY AUTOINCREMENT, uuid TEXT UNIQUE, type TEXT, data TEXT, status TEXT, message TEXT, created_at TEXT, server_type TEXT, server_id INTEGER, number TEXT)",
            "CREATE TABLE IF NOT EXISTS conflicts (id INTEGER PRIMARY KEY, data TEXT)",
        }) d.Exec(sql);
        // added later: the picture and the shelf of a product
        foreach (var col in new[] { "category TEXT", "image TEXT" })
        {
            try { d.Exec("ALTER TABLE items ADD COLUMN " + col); }
            catch (Exception) { /* there already */ }
        }
    }

    public static void Wipe(SqliteDb d) => d.Transaction(() =>
    {
        foreach (var t in new[] { "meta", "currencies", "rates", "groups", "categories", "warehouses", "units", "parties", "accounts", "balances", "openings", "lines", "items", "stocks", "papers", "outbox", "conflicts", "pages" })
            d.Exec($"DELETE FROM {t}");
    });
}
