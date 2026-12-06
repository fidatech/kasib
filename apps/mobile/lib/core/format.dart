// Numbers and dates as the people of Kasib read and type them.
//
// Money is kept as whole cents (an int), quantities as thousandths, so adding and subtracting
// never drifts. What the user types may be in Persian or Arabic digits, with commas.

const _persian = '۰۱۲۳۴۵۶۷۸۹';
const _arabic = '٠١٢٣٤٥٦٧٨٩';

/// "۱٬۲۵۰.۵" or "1,250.5" becomes "1250.5".
String latinDigits(String text) {
  final b = StringBuffer();
  for (final ch in text.split('')) {
    final p = _persian.indexOf(ch);
    final a = _arabic.indexOf(ch);
    if (p >= 0) {
      b.write(p);
    } else if (a >= 0) {
      b.write(a);
    } else if (ch == '٫') {
      b.write('.');
    } else if (ch == ',' || ch == '٬' || ch == '،' || ch == ' ') {
      continue;
    } else {
      b.write(ch);
    }
  }
  return b.toString();
}

/// A decimal text as an int scaled by 10^places, or null when it is not a number.
int? parseScaled(String? text, int places) {
  if (text == null) return null;
  var s = latinDigits(text.trim());
  if (s.isEmpty) return null;
  var negative = false;
  if (s.startsWith('-')) {
    negative = true;
    s = s.substring(1);
  }
  if (!RegExp(r'^\d*\.?\d*$').hasMatch(s) || s == '.') return null;
  final parts = s.split('.');
  final whole = parts[0].isEmpty ? '0' : parts[0];
  var frac = parts.length > 1 ? parts[1] : '';
  // round half up at the last place kept
  var roundUp = false;
  if (frac.length > places) {
    roundUp = int.parse(frac[places]) >= 5;
    frac = frac.substring(0, places);
  }
  frac = frac.padRight(places, '0');
  var value = int.parse(whole) * _pow10(places) + (places > 0 ? int.parse(frac) : 0);
  if (roundUp) value += 1;
  return negative ? -value : value;
}

int _pow10(int n) {
  var v = 1;
  for (var i = 0; i < n; i++) {
    v *= 10;
  }
  return v;
}

int? cents(String? text) => parseScaled(text, 2);
int? thousandths(String? text) => parseScaled(text, 3);

/// 125050 → "1250.50": the form the server reads.
String plainScaled(int value, int places) {
  final negative = value < 0;
  final v = value.abs();
  final p = _pow10(places);
  final whole = v ~/ p;
  final frac = (v % p).toString().padLeft(places, '0');
  return '${negative ? '-' : ''}$whole${places > 0 ? '.$frac' : ''}';
}

String plainMoney(int cents) => plainScaled(cents, 2);
String plainQty(int thousandths) => plainScaled(thousandths, 3);

String _group(String digits) {
  final b = StringBuffer();
  for (var i = 0; i < digits.length; i++) {
    if (i > 0 && (digits.length - i) % 3 == 0) b.write(',');
    b.write(digits[i]);
  }
  return b.toString();
}

/// 125050 → "1,250.50"; whole amounts without ".00".
String money(int cents, {bool signed = false}) {
  final negative = cents < 0;
  final v = cents.abs();
  final whole = _group((v ~/ 100).toString());
  final frac = v % 100;
  final text = frac == 0 ? whole : '$whole.${frac.toString().padLeft(2, '0')}';
  return '${negative ? '-' : (signed && cents > 0 ? '+' : '')}$text';
}

/// 2500 → "2.5"; 3000 → "3".
String qty(int thousandths) {
  final negative = thousandths < 0;
  final v = thousandths.abs();
  final whole = _group((v ~/ 1000).toString());
  var frac = (v % 1000).toString().padLeft(3, '0').replaceAll(RegExp(r'0+$'), '');
  return '${negative ? '-' : ''}$whole${frac.isEmpty ? '' : '.$frac'}';
}

/// a * b, with a in cents and b in thousandths, in cents (rounded half up).
int timesQty(int priceCents, int qtyThousandths) {
  final raw = priceCents * qtyThousandths;
  final q = raw ~/ 1000;
  final r = (raw % 1000).abs();
  return r >= 500 ? (raw >= 0 ? q + 1 : q - 1) : q;
}

// ------------------------------------------------------------------ dates

String isoDate(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

String todayIso() => isoDate(DateTime.now());

DateTime parseIso(String iso) {
  final p = iso.substring(0, 10).split('-').map(int.parse).toList();
  return DateTime(p[0], p[1], p[2]);
}

/// Solar Hijri (Afghan) from Gregorian: [year, month, day].
List<int> toShamsi(int gy, int gm, int gd) {
  const cumulative = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
  final gy2 = gm > 2 ? gy + 1 : gy;
  var days = 355666 + (365 * gy) + (gy2 + 3) ~/ 4 - (gy2 + 99) ~/ 100 + (gy2 + 399) ~/ 400 + gd + cumulative[gm - 1];
  var jy = -1595 + (33 * (days ~/ 12053));
  days %= 12053;
  jy += 4 * (days ~/ 1461);
  days %= 1461;
  if (days > 365) {
    jy += (days - 1) ~/ 365;
    days = (days - 1) % 365;
  }
  if (days < 186) return [jy, 1 + days ~/ 31, 1 + days % 31];
  return [jy, 7 + (days - 186) ~/ 30, 1 + (days - 186) % 30];
}

/// Gregorian from Solar Hijri: [year, month, day].
List<int> fromShamsi(int jy, int jm, int jd) {
  jy += 1595;
  var days = -355668 + (365 * jy) + ((jy ~/ 33) * 8) + ((jy % 33) + 3) ~/ 4 + jd + (jm < 7 ? (jm - 1) * 31 : ((jm - 7) * 30) + 186);
  var gy = 400 * (days ~/ 146097);
  days %= 146097;
  if (days > 36524) {
    days--;
    gy += 100 * (days ~/ 36524);
    days %= 36524;
    if (days >= 365) days++;
  }
  gy += 4 * (days ~/ 1461);
  days %= 1461;
  if (days > 365) {
    gy += (days - 1) ~/ 365;
    days = (days - 1) % 365;
  }
  var gd = days + 1;
  final leap = (gy % 4 == 0 && gy % 100 != 0) || gy % 400 == 0;
  final lengths = [0, 31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  var gm = 0;
  while (gm < 13 && gd > lengths[gm]) {
    gd -= lengths[gm];
    gm++;
  }
  return [gy, gm, gd];
}

const shamsiMonthsFa = ['حمل', 'ثور', 'جوزا', 'سرطان', 'اسد', 'سنبله', 'میزان', 'عقرب', 'قوس', 'جدی', 'دلو', 'حوت'];
const shamsiMonthsEn = ['Hamal', 'Sawr', 'Jawza', 'Saratan', 'Asad', 'Sunbula', 'Mizan', 'Aqrab', 'Qaws', 'Jadi', 'Dalw', 'Hoot'];
const gregorianMonthsEn = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/// "2026-11-13" as the user reads dates: "22 Aqrab 1405" (Shamsi) or "13 Nov 2026".
String showDate(String? iso, {required bool shamsi, required bool rtl}) {
  if (iso == null || iso.length < 10) return '';
  final d = parseIso(iso);
  if (shamsi) {
    final s = toShamsi(d.year, d.month, d.day);
    return '${s[2]} ${(rtl ? shamsiMonthsFa : shamsiMonthsEn)[s[1] - 1]} ${s[0]}';
  }
  return '${d.day} ${gregorianMonthsEn[d.month - 1]} ${d.year}';
}

/// Numbers like phones read left to right even inside Dari or Pashto text.
String ltr(String text) => text.isEmpty ? text : '\u2066$text\u2069';
