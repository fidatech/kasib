using System.Text;
using System.Text.Json.Nodes;
using Kasib.Data;

namespace Kasib;

/// <summary>
/// The pages of the website, as the program shows them: the menu of the sidebar and each page read as
/// parts (see AppPages on the server). Every page that was opened is kept on the computer, so without
/// internet the last copy still opens, with the time it was read.
/// </summary>
public static class Pages
{
    private static Store S => Store.I;

    /// <summary>The menu for this user, from the server, or the last one kept.</summary>
    public static async Task<JsonObject?> Menu()
    {
        try
        {
            var m = await new Api(S.Host!, S.Token).Get("menu").ConfigureAwait(false);
            S.SetMeta("menu_" + L.Lang, m.ToJsonString());
            return m;
        }
        catch (ApiException e) when (!e.SignedOut || S.Meta("menu_" + L.Lang) != null)
        {
            return Kept();
        }
    }

    public static JsonObject? Kept() => S.Meta("menu_" + L.Lang) is { } k ? JsonNode.Parse(k) as JsonObject : null;

    /// <summary>
    /// Open a page (GET), or send a form to it. A page read is kept; offline the kept copy comes back
    /// with "offline": true. Sending a form needs the internet.
    /// </summary>
    public static async Task<JsonObject> Open(string path, string method = "GET", IEnumerable<KeyValuePair<string, string>>? fields = null, string? from = null, JsonObject? files = null)
    {
        var body = new JsonObject { ["path"] = path, ["method"] = method };
        if (fields != null) body["body"] = Encode(fields);
        if (from != null) body["from"] = from;
        if (files != null) body["files"] = files;
        try
        {
            var r = await new Api(S.Host!, S.Token).Post("page", body).ConfigureAwait(false);
            if (method == "GET" && r["kind"]?.ToString() == "page" && (J.Int(r["status"]) ?? 200) < 400)
                S.Db.Exec("INSERT OR REPLACE INTO pages (path, lang, data, at) VALUES (?, ?, ?, ?)", path, L.Lang, r.ToJsonString(), DateTime.UtcNow.ToString("o"));
            return r;
        }
        catch (ApiException e) when (e.Offline && method == "GET" && Cached(path) is { } kept)
        {
            kept["offline"] = true;
            return kept;
        }
    }

    public static JsonObject? Cached(string path)
    {
        var row = S.Db.One("SELECT data FROM pages WHERE path = ? AND lang = ?", path, L.Lang);
        return row?.S("data") is { } d ? JsonNode.Parse(d) as JsonObject : null;
    }

    /// <summary>The fields of a form as a browser sends them: "a=1&amp;lines[0][qty]=2", names repeated for lists.</summary>
    public static string Encode(IEnumerable<KeyValuePair<string, string>> fields) =>
        string.Join("&", fields.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value ?? "")));

    /// <summary>A page address with these filters: the old filters of the same names are replaced, the page number starts again.</summary>
    public static string WithQuery(string action, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var path = action.Split('?')[0];
        var parts = fields.Where(kv => !string.IsNullOrEmpty(kv.Value)).ToList();
        return parts.Count == 0 ? path : path + "?" + Encode(parts);
    }
}

/// <summary>A table as an Excel workbook (.xlsx) written by hand: no other program or library is needed.</summary>
public static class Xlsx
{
    /// <param name="numeric">for each column: try to keep its cells as numbers Excel can add up</param>
    public static void Write(string file, string title, IReadOnlyList<string> head, IEnumerable<IReadOnlyList<string>> rows, IReadOnlyList<bool>? numeric = null, bool rtl = false, string? subtitle = null)
    {
        string X(string s) => System.Security.SecurityElement.Escape(Clean(s)) ?? "";
        string Col(int i) { var n = ""; i++; while (i > 0) { var m = (i - 1) % 26; n = (char)('A' + m) + n; i = (i - 1) / 26; } return n; }
        var sheet = new StringBuilder();
        sheet.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
        sheet.Append($"<sheetViews><sheetView workbookViewId=\"0\"{(rtl ? " rightToLeft=\"1\"" : "")}><pane ySplit=\"{(subtitle != null ? 3 : 2)}\" topLeftCell=\"A{(subtitle != null ? 4 : 3)}\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
        sheet.Append("<cols>");
        for (var i = 0; i < head.Count; i++) sheet.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{(numeric != null && i < numeric.Count && numeric[i] ? 16 : 24)}\" customWidth=\"1\"/>");
        sheet.Append("</cols><sheetData>");
        var r = 1;
        void Text(int row, int col, string v, int style) => sheet.Append($"<c r=\"{Col(col)}{row}\" t=\"inlineStr\" s=\"{style}\"><is><t xml:space=\"preserve\">{X(v)}</t></is></c>");
        sheet.Append($"<row r=\"{r}\">"); Text(r, 0, title, 2); sheet.Append("</row>"); r++;
        if (subtitle != null) { sheet.Append($"<row r=\"{r}\">"); Text(r, 0, subtitle, 0); sheet.Append("</row>"); r++; }
        sheet.Append($"<row r=\"{r}\">");
        for (var i = 0; i < head.Count; i++) Text(r, i, head[i], 1);
        sheet.Append("</row>"); r++;
        foreach (var row in rows)
        {
            sheet.Append($"<row r=\"{r}\">");
            for (var i = 0; i < row.Count; i++)
            {
                var v = row[i] ?? "";
                if (numeric != null && i < numeric.Count && numeric[i] && Number(v) is { } n)
                    sheet.Append($"<c r=\"{Col(i)}{r}\" s=\"3\"><v>{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}</v></c>");
                else if (v.Length > 0) Text(r, i, v, 0);
            }
            sheet.Append("</row>"); r++;
        }
        sheet.Append("</sheetData></worksheet>");

        var name = X(title.Length > 30 ? title[..30] : title).Replace("/", "-").Replace("\\", "-").Replace("?", "").Replace("*", "").Replace("[", "(").Replace("]", ")").Replace(":", "-");
        if (name.Length == 0) name = "Kasib";
        var files = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>",
            ["_rels/.rels"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>",
            ["xl/workbook.xml"] = $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"{name}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
            ["xl/_rels/workbook.xml.rels"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>",
            ["xl/styles.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"#,##0.00\"/></numFmts><fonts count=\"3\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"14\"/><color rgb=\"FF0F4C3A\"/><name val=\"Calibri\"/></font></fonts><fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF0EBDE\"/></patternFill></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"4\"><xf/><xf fontId=\"1\" fillId=\"2\" applyFont=\"1\" applyFill=\"1\"/><xf fontId=\"2\" applyFont=\"1\"/><xf numFmtId=\"164\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>",
            ["xl/worksheets/sheet1.xml"] = sheet.ToString(),
        };
        if (File.Exists(file)) File.Delete(file);
        using var zip = System.IO.Compression.ZipFile.Open(file, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var (path, text) in files)
        {
            using var w = new StreamWriter(zip.CreateEntry(path, System.IO.Compression.CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
            w.Write(text);
        }
    }

    /// <summary>"12,500.00 AFN", "(1,200)", "−300", "۱۲۵٬۰۰۰" as a number; text that is not one stays text.</summary>
    public static decimal? Number(string text)
    {
        var t = Clean(text).Trim();
        if (t.Length == 0) return null;
        var sb = new StringBuilder();
        foreach (var ch in t)
        {
            if (ch >= '۰' && ch <= '۹') sb.Append((char)('0' + (ch - '۰')));
            else if (ch >= '٠' && ch <= '٩') sb.Append((char)('0' + (ch - '٠')));
            else if (ch == '٫') sb.Append('.');
            else if (ch == '−' || ch == '–') sb.Append('-');
            else if (ch == ',' || ch == '٬' || ch == ' ') continue;
            else sb.Append(ch);
        }
        var s = sb.ToString();
        var negative = s.StartsWith('(') && s.EndsWith(')');
        if (negative) s = s[1..^1];
        // a currency code after the amount
        var m = System.Text.RegularExpressions.Regex.Match(s, @"^(-?\d+(\.\d+)?)([A-Za-z]{3})?$");
        if (!m.Success) return null;
        return decimal.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) ? (negative ? -d : d) : null;
    }

    /// <summary>The marks that keep numbers left to right on screen are not wanted in a file.</summary>
    public static string Clean(string s) => new(s.Where(c => c != '‪' && c != '‫' && c != '‬' && c != '‎' && c != '‏' && c != '⁦' && c != '⁧' && c != '⁨' && c != '⁩' && !char.IsControl(c)).ToArray());
}

/// <summary>A paper told to its customer on WhatsApp: what was received or paid, and where the account stands after it.</summary>
public static class WhatsApp
{
    /// <summary>"0700 123 456" → "93700123456"; "+93…" and "0093…" stay the same number. Empty when there is none.</summary>
    public static string Number(string? phone)
    {
        var d = new string((phone ?? "").Select(c => c >= '۰' && c <= '۹' ? (char)('0' + (c - '۰')) : c >= '٠' && c <= '٩' ? (char)('0' + (c - '٠')) : c).Where(char.IsAsciiDigit).ToArray());
        if (d.StartsWith("00")) d = d[2..];
        else if (d.StartsWith('0') && d.Length == 10) d = "93" + d[1..];
        return d.Length >= 8 ? d : "";
    }

    public static string Link(string? phone, string text) => "https://wa.me/" + Number(phone) + "?text=" + Uri.EscapeDataString(text);

    /// <summary>The message for a Money In or Money Out paper, in the language of the program.</summary>
    public static string PaperText(Row paper)
    {
        var s = Store.I;
        var party = paper.S("party_key") is { } k ? s.PartyByKey(k) : null;
        var cur = paper.IN("currency_id") ?? s.BaseCurrencyId;
        var amount = Fmt.Money(paper.L("amount")) + " " + s.Code(cur);
        var date = s.Date(paper.S("date"));
        var lines = new List<string>();
        if (party != null) lines.Add(L.T("wa_dear", ("name", party.Name)));
        lines.Add(paper.S("kind") == "money_out" ? L.T("wa_paid", ("amount", amount), ("date", date)) : L.T("wa_received", ("amount", amount), ("date", date)));
        if (paper.S("number") is { Length: > 0 } n) lines.Add(L.T("wa_number", ("number", n)));
        if (paper.S("note") is { Length: > 0 } note) lines.Add(note);
        if (party != null)
        {
            var st = s.Statement(party, cur);
            var balance = st.Count > 0 ? st[^1].Balance : 0;
            var b = Fmt.Money(Math.Abs(balance)) + " " + s.Code(cur);
            lines.Add(balance > 0 ? L.T("wa_they_owe", ("amount", b)) : balance < 0 ? L.T("wa_we_owe", ("amount", b)) : L.T("wa_settled"));
        }
        lines.Add(L.T("wa_thanks", ("business", s.BusinessName)));
        return string.Join("\n", lines);
    }
}
