using System.Globalization;
using System.Text;

namespace Kasib;

/// <summary>
/// Money is kept as whole cents (a long), quantities as thousandths, so sums never drift.
/// What the user types may be in Persian or Arabic digits, with separators.
/// </summary>
public static class Fmt
{
    private const string Persian = "۰۱۲۳۴۵۶۷۸۹";
    private const string Arabic = "٠١٢٣٤٥٦٧٨٩";

    public static string LatinDigits(string text)
    {
        var b = new StringBuilder();
        foreach (var ch in text)
        {
            var p = Persian.IndexOf(ch);
            var a = Arabic.IndexOf(ch);
            if (p >= 0) b.Append((char)('0' + p));
            else if (a >= 0) b.Append((char)('0' + a));
            else if (ch == '٫') b.Append('.');
            else if (ch is ',' or '٬' or '،' or ' ') continue;
            else b.Append(ch);
        }
        return b.ToString();
    }

    public static long? ParseScaled(string? text, int places)
    {
        if (text == null) return null;
        var s = LatinDigits(text.Trim());
        if (s.Length == 0) return null;
        var negative = s.StartsWith('-');
        if (negative) s = s[1..];
        if (s == "." || s.Count(c => c == '.') > 1 || s.Any(c => c != '.' && !char.IsAsciiDigit(c))) return null;
        var parts = s.Split('.');
        var whole = parts[0].Length == 0 ? "0" : parts[0];
        var frac = parts.Length > 1 ? parts[1] : "";
        var up = false;
        if (frac.Length > places)
        {
            up = frac[places] >= '5';
            frac = frac[..places];
        }
        frac = frac.PadRight(places, '0');
        if (whole.Length > 15) return null;
        var value = long.Parse(whole, CultureInfo.InvariantCulture) * Pow10(places) + (places > 0 ? long.Parse(frac, CultureInfo.InvariantCulture) : 0);
        if (up) value++;
        return negative ? -value : value;
    }

    private static long Pow10(int n)
    {
        long v = 1;
        for (var i = 0; i < n; i++) v *= 10;
        return v;
    }

    public static long? Cents(string? t) => ParseScaled(t, 2);
    public static long? Thousandths(string? t) => ParseScaled(t, 3);

    /// <summary>125050 → "1250.50": the form the server reads.</summary>
    public static string Plain(long value, int places)
    {
        var neg = value < 0;
        var v = Math.Abs(value);
        var p = Pow10(places);
        var s = (v / p).ToString(CultureInfo.InvariantCulture) + (places > 0 ? "." + (v % p).ToString(CultureInfo.InvariantCulture).PadLeft(places, '0') : "");
        return (neg ? "-" : "") + s;
    }

    public static string PlainMoney(long c) => Plain(c, 2);
    public static string PlainQty(long t) => Plain(t, 3);

    /// <summary>125050 → "1,250.50"; whole amounts without ".00".</summary>
    public static string Money(long cents, bool signed = false)
    {
        var neg = cents < 0;
        var v = Math.Abs(cents);
        var whole = (v / 100).ToString("#,0", CultureInfo.InvariantCulture);
        var frac = v % 100;
        var text = frac == 0 ? whole : whole + "." + frac.ToString("00", CultureInfo.InvariantCulture);
        return (neg ? "-" : (signed && cents > 0 ? "+" : "")) + text;
    }

    public static string Qty(long thousandths)
    {
        var neg = thousandths < 0;
        var v = Math.Abs(thousandths);
        var whole = (v / 1000).ToString("#,0", CultureInfo.InvariantCulture);
        var frac = (v % 1000).ToString("000", CultureInfo.InvariantCulture).TrimEnd('0');
        return (neg ? "-" : "") + whole + (frac.Length > 0 ? "." + frac : "");
    }

    /// <summary>price (cents) × quantity (thousandths), in cents, rounded half up.</summary>
    public static long TimesQty(long priceCents, long qtyThousandths)
    {
        var raw = (decimal)priceCents * qtyThousandths / 1000m;
        return (long)Math.Round(raw, MidpointRounding.AwayFromZero);
    }

    public static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Today() => Iso(DateTime.Today);
    public static DateTime ParseIso(string iso) => DateTime.ParseExact(iso[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Solar Hijri (Afghan) from Gregorian.</summary>
    public static (int y, int m, int d) ToShamsi(int gy, int gm, int gd)
    {
        int[] cumulative = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
        var gy2 = gm > 2 ? gy + 1 : gy;
        long days = 355666 + 365L * gy + (gy2 + 3) / 4 - (gy2 + 99) / 100 + (gy2 + 399) / 400 + gd + cumulative[gm - 1];
        var jy = -1595 + 33 * (int)(days / 12053);
        days %= 12053;
        jy += 4 * (int)(days / 1461);
        days %= 1461;
        if (days > 365)
        {
            jy += (int)((days - 1) / 365);
            days = (days - 1) % 365;
        }
        return days < 186 ? (jy, 1 + (int)(days / 31), 1 + (int)(days % 31)) : (jy, 7 + (int)((days - 186) / 30), 1 + (int)((days - 186) % 30));
    }

    public static (int y, int m, int d) FromShamsi(int jy, int jm, int jd)
    {
        jy += 1595;
        long days = -355668 + 365L * jy + jy / 33 * 8 + (jy % 33 + 3) / 4 + jd + (jm < 7 ? (jm - 1) * 31 : (jm - 7) * 30 + 186);
        var gy = 400 * (int)(days / 146097);
        days %= 146097;
        if (days > 36524)
        {
            days--;
            gy += 100 * (int)(days / 36524);
            days %= 36524;
            if (days >= 365) days++;
        }
        gy += 4 * (int)(days / 1461);
        days %= 1461;
        if (days > 365)
        {
            gy += (int)((days - 1) / 365);
            days = (days - 1) % 365;
        }
        var gd = (int)days + 1;
        var leap = (gy % 4 == 0 && gy % 100 != 0) || gy % 400 == 0;
        int[] lengths = [0, 31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
        var gm = 0;
        while (gm < 13 && gd > lengths[gm])
        {
            gd -= lengths[gm];
            gm++;
        }
        return (gy, gm, gd);
    }

    public static readonly string[] MonthsFa = ["حمل", "ثور", "جوزا", "سرطان", "اسد", "سنبله", "میزان", "عقرب", "قوس", "جدی", "دلو", "حوت"];
    public static readonly string[] MonthsEn = ["Hamal", "Sawr", "Jawza", "Saratan", "Asad", "Sunbula", "Mizan", "Aqrab", "Qaws", "Jadi", "Dalw", "Hoot"];

    /// <summary>"2026-11-13" as people read it: "1405/08/22" (Shamsi) or "13/11/2026".</summary>
    public static string ShowDate(string? iso, bool shamsi)
    {
        if (string.IsNullOrEmpty(iso) || iso.Length < 10) return "";
        var d = ParseIso(iso);
        if (!shamsi) return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var s = ToShamsi(d.Year, d.Month, d.Day);
        return $"{s.y:0000}/{s.m:00}/{s.d:00}";
    }

    /// <summary>"22 Aqrab 1405": the long form, for titles and printouts.</summary>
    public static string LongDate(string? iso, bool shamsi, bool rtl)
    {
        if (string.IsNullOrEmpty(iso) || iso.Length < 10) return "";
        var d = ParseIso(iso);
        if (!shamsi) return d.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        var s = ToShamsi(d.Year, d.Month, d.Day);
        return $"{s.d} {(rtl ? MonthsFa : MonthsEn)[s.m - 1]} {s.y}";
    }

    /// <summary>"1405/08/22" or "1405-8-22" → "2026-11-13"; a Gregorian "13/11/2026" or ISO too.</summary>
    public static string? ParseUserDate(string text, bool shamsi)
    {
        var t = LatinDigits(text.Trim()).Replace('-', '/').Replace('.', '/');
        var p = t.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3 || !p.All(x => int.TryParse(x, out _))) return null;
        var n = p.Select(int.Parse).ToArray();
        try
        {
            if (n[0] > 1000 && n[0] < 1600)
            {
                var g = FromShamsi(n[0], n[1], n[2]);
                if (n[1] < 1 || n[1] > 12 || n[2] < 1 || n[2] > 31) return null;
                return Iso(new DateTime(g.y, g.m, g.d));
            }
            if (n[0] > 1900) return Iso(new DateTime(n[0], n[1], n[2]));
            return Iso(new DateTime(n[2], n[1], n[0]));
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }
}
