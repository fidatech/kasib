import 'package:flutter_test/flutter_test.dart';
import 'package:kasib/core/api.dart';
import 'package:kasib/core/format.dart';

void main() {
  test('amounts typed in any digits become cents', () {
    expect(cents('1,250.5'), 125050);
    expect(cents('۱۲۵۰٫۵'), 125050);
    expect(cents('٣٠٠'), 30000);
    expect(cents('0.005'), 1);
    expect(cents('abc'), null);
    expect(cents(''), null);
    expect(thousandths('2.5'), 2500);
  });

  test('cents are shown and sent back the same', () {
    expect(money(125050), '1,250.50');
    expect(money(100000), '1,000');
    expect(money(-500), '-5');
    expect(plainMoney(125050), '1250.50');
    expect(plainQty(2500), '2.500');
    expect(qty(2500), '2.5');
    expect(timesQty(300000, 2500), 750000);
  });

  test('the Afghan calendar matches the server', () {
    expect(toShamsi(2026, 10, 27), [1405, 8, 5]);
    expect(toShamsi(2026, 3, 21), [1405, 1, 1]);
    for (final d in [DateTime(2024, 2, 29), DateTime(2026, 12, 6), DateTime(2030, 1, 1)]) {
      final s = toShamsi(d.year, d.month, d.day);
      expect(fromShamsi(s[0], s[1], s[2]), [d.year, d.month, d.day]);
    }
    expect(showDate('2026-10-27', shamsi: true, rtl: true), '5 عقرب 1405');
  });

  test('the address of a business is understood however it is typed', () {
    expect(Api.normalizeHost('mystore'), 'mystore.kasib.af');
    expect(Api.normalizeHost('https://MyStore.kasib.af/login'), 'mystore.kasib.af');
    expect(Api.normalizeHost(' shop.example.com '), 'shop.example.com');
  });
}
