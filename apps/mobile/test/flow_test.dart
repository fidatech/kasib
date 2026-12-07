// The whole way of the app against a real Kasib server (the build machine starts one with the demo
// business): sign in, record while offline, see the balances move, sync, and find the papers on the
// server. Screenshots of the screens are written to shots/ on the way.
//
// Runs only when KASIB_TEST_HOST is set, e.g. KASIB_TEST_HOST=demo.kasib.test:8000.
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:kasib/core/db.dart';
import 'package:kasib/core/store.dart';
import 'package:kasib/core/strings.dart';
import 'package:kasib/main.dart';
import 'package:kasib/ui/widgets.dart';

final host = Platform.environment['KASIB_TEST_HOST'];

Future<void> loadFonts() async {
  final family = FontLoader('Vazirmatn');
  for (final w in ['Regular', 'Medium', 'Bold', 'ExtraBold']) {
    family.addFont(File('assets/fonts/Vazirmatn-$w.ttf').readAsBytes().then((b) => ByteData.view(b.buffer)));
  }
  await family.load();
  final root = Platform.environment['KASIB_FLUTTER_ROOT'];
  if (root != null) {
    final icons = File('$root/bin/cache/artifacts/material_fonts/MaterialIcons-Regular.otf');
    if (icons.existsSync()) {
      final l = FontLoader('MaterialIcons')..addFont(icons.readAsBytes().then((b) => ByteData.view(b.buffer)));
      await l.load();
    }
  }
}

void main() {
  testWidgets('offline, then sync, against the server', (tester) async {
    HttpOverrides.global = null;
    final store = Store.i..autoSync = false;

    // let the database and the network answer between frames
    Future<void> settle([int rounds = 6]) async {
      for (var i = 0; i < rounds; i++) {
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 120)));
        await tester.pump(const Duration(milliseconds: 100));
      }
    }

    var shot = 0;
    Future<void> snap(String name) async {
      await settle(3);
      shot++;
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('shots/${shot.toString().padLeft(2, '0')}-$lang-$name.png'));
    }

    void phone() {
      tester.view.physicalSize = const Size(1080, 2340);
      tester.view.devicePixelRatio = 3;
    }

    void desktop() {
      tester.view.physicalSize = const Size(1366, 860);
      tester.view.devicePixelRatio = 1;
    }

    phone();
    await tester.runAsync(() async {
      await loadFonts();
      final dir = await Directory.systemTemp.createTemp('kasib');
      await Db.open(path: '${dir.path}/test.db');
      await store.load();
      lang = 'fa';
    });

    // the sign-in page
    await tester.pumpWidget(const KasibApp());
    await snap('login');

    // signing in brings the books
    await tester.runAsync(() => store.signIn(host!, 'demo@kasib.af', 'demo1234'));
    expect(store.signedIn, isTrue);
    expect(store.businessName, isNotEmpty);
    final customers = await tester.runAsync(() => store.parties(groupType: 'party'));
    expect(customers!, isNotEmpty);
    await tester.pumpWidget(const KasibApp());
    await snap('home');

    // the accounts, and one of them
    await tester.tap(find.text(tr('accounts')).last);
    await snap('accounts');
    await tester.tap(find.text(customers.first.name).first);
    await snap('account');
    tester.state<NavigatorState>(find.byType(Navigator).first).pop();
    await settle();

    // offline: the server is out of reach from now on
    final realHost = store.host;
    store.host = 'offline.invalid';

    // money in, through the screens
    await tester.tap(find.byType(FloatingActionButton).first);
    await settle();
    await snap('record');
    await tester.tap(find.text(tr('money_in')).last);
    await settle();
    await snap('money-in-empty');
    await tester.tap(find.byType(PickField).first);
    await settle();
    await snap('pick-party');
    final target = customers.first;
    await tester.tap(find.text(target.name).last);
    await settle();
    await tester.enterText(find.byType(TextFormField).first, '1250');
    await tester.enterText(find.widgetWithText(TextFormField, tr('note')), 'Offline test');
    await snap('money-in');
    final before = target.balances[store.baseCurrencyId] ?? 0;
    await tester.tap(find.text(tr('save')).last);
    await settle();
    expect(store.waiting, 1);
    final after = await tester.runAsync(() => store.party(target.key));
    expect(after!.balances[store.baseCurrencyId] ?? 0, before - 125000, reason: 'the balance moves before the server knows');

    // a new customer and a sale to it, still offline
    final key = await tester.runAsync(() => store.saveParty(null, {'name': 'Offline Customer', 'phone': '0700000001', 'group': store.groups.firstWhere((g) => g.key == 'customers').id}));
    if (store.isPro) {
      final items = await tester.runAsync(() => store.items());
      final money = (await tester.runAsync(() => store.moneyAccounts(currencyId: store.baseCurrencyId)))!.first;
      final it = items!.firstWhere((i) => i.salePrice > 0);
      await tester.runAsync(() => store.recordInvoice('sale', partyKey: key, currencyId: store.baseCurrencyId, lines: [InvoiceLine(it.key, 2000, it.salePrice)], paid: it.salePrice, money: money, date: DateTime.now().toIso8601String().substring(0, 10), note: 'Offline sale'));
    }
    await tester.runAsync(() => store.sync());
    expect(store.offline, isTrue);
    await tester.pumpWidget(const KasibApp());
    await tester.tap(find.text(tr('daybook')).last);
    await snap('daybook-offline');

    // back online: everything goes, and comes back with its number
    store.host = realHost;
    await tester.runAsync(() => store.sync());
    expect(store.lastError, isNull);
    expect(store.waiting, 0);
    final rejected = await tester.runAsync(() => store.rejected());
    expect(rejected, isEmpty, reason: rejected.toString());
    final papers = await tester.runAsync(() => store.papers(search: 'Offline test'));
    expect(papers!.single['number'], isNotNull);
    expect(papers.single['status'], 'synced');
    final made = await tester.runAsync(() => store.parties(search: 'Offline Customer'));
    expect(made!.single.key, startsWith('s:'), reason: 'the new customer has its number from the server');
    await snap('daybook-synced');

    // the till: a product tapped, paid in cash, sent and numbered
    if (store.isPro) {
      await tester.tap(find.byType(FloatingActionButton).first);
      await settle();
      await tester.tap(find.text(tr('pos')).last);
      await settle(10);
      await snap('till');
      await tester.tap(find.descendant(of: find.byType(GridView), matching: find.byType(InkWell)).first);
      await tester.tap(find.descendant(of: find.byType(GridView), matching: find.byType(InkWell)).first);
      await settle();
      await snap('till-cart');
      await tester.tap(find.byKey(const Key('pos-pay')));
      await settle(8);
      await snap('till-pay');
      await tester.tap(find.byKey(const Key('pos-finish')));
      await settle(8);
      await snap('till-done');
      await tester.tap(find.byKey(const Key('pos-new')));
      await settle();
      final till = (await tester.runAsync(() => store.papers(limit: 5)))!.firstWhere((p) => p['kind'] == 'pos_sale');
      expect(till['status'], 'pending');
      await tester.runAsync(() => store.sync());
      expect(store.waiting, 0, reason: (await tester.runAsync(() => store.rejected())).toString());
      tester.state<NavigatorState>(find.byType(Navigator).first).pop();
      await settle();
    }

    // English, and a computer screen
    await tester.runAsync(() => store.setLanguage('en'));
    await tester.pumpWidget(const KasibApp());
    await tester.tap(find.text(tr('home')).last);
    await snap('home');
    desktop();
    await tester.pumpWidget(const KasibApp());
    await snap('desktop-home');
    await tester.tap(find.text(tr('accounts')).last);
    await settle();
    await tester.tap(find.text(target.name).first);
    await snap('desktop-account');
    await tester.runAsync(() => store.setLanguage('ps'));
    phone();
    await tester.pumpWidget(const KasibApp());
    await snap('home');
    addTearDown(tester.view.reset);
  }, skip: host == null, timeout: const Timeout(Duration(minutes: 5)));
}
