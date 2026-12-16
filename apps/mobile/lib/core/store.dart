import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:path/path.dart' as p;
import 'package:path_provider/path_provider.dart';
import 'package:sqflite_common_ffi/sqflite_ffi.dart';
import 'package:uuid/uuid.dart';

import 'api.dart';
import 'db.dart';
import 'format.dart';
import 'strings.dart';

// ------------------------------------------------------------------ small records

class Currency {
  Currency(this.id, this.code, this.name, this.isBase, this.isActive);
  final int id;
  final String code;
  final String name;
  final bool isBase;
  final bool isActive;
}

class Group {
  Group(this.id, this.key, this.names, this.type, this.isActive);
  final int id;
  final String key;
  final List<String> names; // en, fa, ps
  final String type; // money | party
  final bool isActive;
  bool get isMoney => type == 'money';
  String get name => lang == 'fa' ? (names[1].isNotEmpty ? names[1] : names[0]) : (lang == 'ps' ? (names[2].isNotEmpty ? names[2] : (names[1].isNotEmpty ? names[1] : names[0])) : names[0]);
}

class Category {
  Category(this.id, this.key, this.name, this.nameLocal, this.nature);
  final int id;
  final String key;
  final String name;
  final String nameLocal;
  final String nature;
  String get label => isRtl && nameLocal.isNotEmpty ? nameLocal : name;
}

class Party {
  Party(this.row) : key = row['key'] as String;
  final Map<String, Object?> row;
  final String key;
  int? get id => row['id'] as int?;
  int get groupId => (row['group_id'] as int?) ?? 0;
  String get name => (row['name'] as String?) ?? '';
  String get phone => (row['phone'] as String?) ?? '';
  String get address => (row['address'] as String?) ?? '';
  String get notes => (row['notes'] as String?) ?? '';
  String? get creditLimit => row['credit_limit'] as String?;
  bool get isSystem => row['is_system'] == 1;
  bool get isActive => row['is_active'] != 0;
  bool get isLocal => key.startsWith('l:');
  Map<String, dynamic> get base => row['base'] == null ? {} : jsonDecode(row['base'] as String) as Map<String, dynamic>;

  /// currency id => balance in cents as the books hold it: above zero the party owes the business.
  Map<int, int> balances = {};
}

class MoneyAccount {
  MoneyAccount(this.accountId, this.partyKey, this.name, this.currencyId, this.groupKey);
  final int accountId;
  final String? partyKey;
  final String name;
  final int currencyId;
  final String groupKey;
  int cents = 0;
}

class Item {
  Item(this.row) : key = row['key'] as String;
  final Map<String, Object?> row;
  final String key;
  int? get id => row['id'] as int?;
  String get name => (row['name'] as String?) ?? '';
  String get code => (row['code'] as String?) ?? '';
  String get unit => (row['unit'] as String?) ?? 'pcs';
  int get salePrice => cents(row['sale_price'] as String?) ?? 0;
  int get costPrice => cents(row['cost_price'] as String?) ?? 0;
  bool get trackStock => row['track_stock'] != 0;
  int? get reorder => thousandths(row['reorder_level'] as String?);
  bool get isActive => row['is_active'] != 0;
  Map<String, dynamic> get base => row['base'] == null ? {} : jsonDecode(row['base'] as String) as Map<String, dynamic>;
  String get category => (row['category'] as String?) ?? '';
  String? get image => row['image'] as String?;
  int stock = 0; // thousandths, all warehouses
}

class StatementLine {
  StatementLine(this.date, this.memo, this.number, this.debit, this.credit, {this.pending = false});
  final String date;
  final String memo;
  final String? number;
  final int debit;
  final int credit;
  final bool pending;
  int balance = 0;
}

class InvoiceLine {
  InvoiceLine(this.itemKey, this.qty, this.price);
  String itemKey;
  int qty; // thousandths
  int price; // cents
  int get amount => timesQty(price, qty);
}

/// The app may not record now: the subscription ended, or it has not checked in for too long.
class LicenceBlocked implements Exception {
  LicenceBlocked(this.message);
  final String message;
  @override
  String toString() => message;
}

// ------------------------------------------------------------------ the store

/// Everything the screens need, read from the copy on the device, and the sync with the server.
class Store extends ChangeNotifier {
  Store._();
  static final Store i = Store._();

  final _uuid = const Uuid();

  // the session
  String? host;
  String? token;
  String userName = '';
  String email = '';
  bool isOwner = false;
  String plan = 'starter';
  String businessName = '';
  int baseCurrencyId = 0;
  Map<String, dynamic> abilities = {};
  bool shamsi = true;
  DateTime? lastSync;

  // the state of the sync
  bool syncing = false;
  bool offline = false;
  bool signedOutByServer = false;
  bool locked = false;
  String? lastError;
  int waiting = 0;
  Timer? _timer;
  Timer? _soon;

  /// Off in tests: no timers, the test syncs when it wants.
  bool autoSync = true;

  // the lists, kept in memory
  List<Currency> currencies = [];
  Map<int, Currency> currencyById = {};
  List<Group> groups = [];
  List<Category> categories = [];
  List<Map<String, Object?>> warehouses = [];
  List<Map<String, Object?>> units = [];
  Map<int, String> rates = {};
  List<Map<String, dynamic>> conflicts = [];

  // what is waiting in the outbox, added to the balances the server gave
  Map<String, int> _effects = {};

  // the subscription: the last day the app may record, and the clock it trusts
  static const checkInDays = 7;
  String? licenceUntil;
  DateTime? _confirmed; // the server's time at the last pull
  DateTime? _seenAtStart; // the latest time ever seen, when the app started
  final Stopwatch _running = Stopwatch()..start();

  bool get signedIn => token != null && host != null;
  bool get isPro => plan == 'pro';
  Currency? get base => currencyById[baseCurrencyId];

  bool can(String area, [String what = 'manage']) {
    final a = abilities[area];
    return a is Map && a[what] == true;
  }

  bool mayGroup(Group g) => can('accounts') || can('group-${g.key}');

  String code(int? currencyId) => currencyById[currencyId]?.code ?? '';

  Group? group(int id) => groups.where((g) => g.id == id).firstOrNull;

  // -------------------------------------------------------------- start

  Future<void> load() async {
    host = await Db.meta('host');
    token = await Db.meta('token');
    lang = await Db.meta('lang') ?? 'fa';
    final s = await Db.meta('session');
    if (s != null) _readSession(jsonDecode(s) as Map<String, dynamic>);
    final last = await Db.meta('last_sync');
    lastSync = last == null ? null : DateTime.tryParse(last);
    shamsi = (await Db.meta('calendar') ?? 'shamsi') == 'shamsi';
    licenceUntil = await Db.meta('licence_until');
    _confirmed = DateTime.tryParse(await Db.meta('confirmed') ?? '');
    _seenAtStart = DateTime.tryParse(await Db.meta('seen') ?? '');
    _running.reset();
    await _loadLists();
    await refreshEffects();
    if (signedIn) startTimer();
  }

  void _readSession(Map<String, dynamic> s) {
    userName = (s['user']?['name'] ?? '') as String;
    email = (s['user']?['email'] ?? '') as String;
    isOwner = s['user']?['is_owner'] == true;
    abilities = (s['user']?['can'] as Map?)?.cast<String, dynamic>() ?? {};
    plan = (s['business']?['plan'] ?? 'starter') as String;
    businessName = (s['business']?['name'] ?? '') as String;
    baseCurrencyId = (s['business']?['base_currency_id'] ?? 0) as int;
  }

  Future<void> _loadLists() async {
    final d = Db.db;
    currencies = (await d.query('currencies', orderBy: 'sort, id')).map((r) => Currency(r['id'] as int, r['code'] as String, (isRtl ? (r['name_local'] as String?) : null) ?? (r['name'] as String? ?? ''), r['is_base'] == 1, r['is_active'] == 1)).toList();
    currencyById = {for (final c in currencies) c.id: c};
    groups = (await d.query('groups', orderBy: 'sort, id')).map((r) => Group(r['id'] as int, r['key'] as String, [(r['name'] ?? '') as String, (r['name_fa'] ?? '') as String, (r['name_ps'] ?? '') as String], r['type'] as String, r['is_active'] == 1)).toList();
    categories = (await d.query('categories', orderBy: 'id')).map((r) => Category(r['id'] as int, r['key'] as String, (r['name'] ?? '') as String, (r['name_local'] ?? '') as String, r['nature'] as String)).toList();
    warehouses = await d.query('warehouses', where: 'is_active = 1', orderBy: 'is_default DESC, id');
    units = await d.query('units', orderBy: 'id');
    rates = {for (final r in await d.query('rates')) r['currency_id'] as int: (r['rate'] ?? '') as String};
    conflicts = (await d.query('conflicts', orderBy: 'id')).map((r) => jsonDecode(r['data'] as String) as Map<String, dynamic>).toList();
  }

  Future<void> setLanguage(String code) async {
    lang = code;
    await Db.setMeta('lang', code);
    await _loadLists();
    notifyListeners();
  }

  Future<void> setCalendar(bool solar) async {
    shamsi = solar;
    await Db.setMeta('calendar', solar ? 'shamsi' : 'gregorian');
    notifyListeners();
  }

  String date(String? iso) => showDate(iso, shamsi: shamsi, rtl: isRtl);

  // -------------------------------------------------------------- signing in and out

  Future<void> signIn(String address, String mail, String password, {String? code}) async {
    final h = Api.normalizeHost(address);
    final api = Api(h);
    final device = Platform.isAndroid ? 'Android phone' : (Platform.isWindows ? 'Windows computer (${Platform.localHostname})' : Platform.operatingSystem);
    final r = await api.post('login', {'email': mail.trim(), 'password': password, if (code != null) 'code': code, 'device': device, 'platform': Platform.operatingSystem});
    // the same person on the same business signs in again (the server asked for it): everything on the
    // phone stays, the papers waiting to be sent too. Someone else starts from a clean copy.
    final same = await keepsBooks(address, mail);
    if (!same) await _wipe();
    await Db.setMeta('host', h);
    await Db.setMeta('last_email', mail.trim());
    await Db.setMeta('token', r['token'] as String);
    await Db.setMeta('lang', lang);
    host = h;
    token = r['token'] as String;
    signedOutByServer = false;
    locked = false;
    final ui = r['user']?['locale'];
    if (ui is String && ['en', 'fa', 'ps'].contains(ui) && await Db.meta('lang_chosen') == null) {
      lang = ui;
      await Db.setMeta('lang', ui);
    }
    if (same) await push();
    await pull();
    startTimer();
    notifyListeners();
  }

  /// Would signing in with these keep the books on this phone? Only for the same person on the same business.
  Future<bool> keepsBooks(String address, String mail) async {
    final h = await Db.meta('host');
    final e = await Db.meta('last_email') ?? email;
    if (h == null || h != Api.normalizeHost(address) || e.toLowerCase() != mail.trim().toLowerCase()) return false;
    final n = await Db.db.rawQuery('SELECT COUNT(*) AS n FROM currencies');
    return ((n.first['n'] as int?) ?? 0) > 0;
  }

  /// The books leave the phone; the language, the last address and email and the calendar stay for the next sign-in.
  Future<void> _wipe() async {
    final keep = <String, String?>{};
    for (final k in ['lang', 'lang_chosen', 'last_host', 'last_email', 'calendar']) {
      keep[k] = await Db.meta(k);
    }
    await Db.wipe();
    for (final e in keep.entries) {
      if (e.value != null) await Db.setMeta(e.key, e.value!);
    }
  }

  Future<void> signOut() async {
    try {
      if (signedIn) await Api(host!, token).post('logout', {});
    } catch (_) {}
    _timer?.cancel();
    await _wipe();
    host = null;
    token = null;
    lastSync = null;
    currencies = [];
    groups = [];
    _effects = {};
    waiting = 0;
    notifyListeners();
  }

  // -------------------------------------------------------------- sync

  void startTimer() {
    _timer?.cancel();
    if (!autoSync) return;
    _timer = Timer.periodic(const Duration(seconds: 45), (_) => sync());
    scheduleSync();
  }

  /// A moment after something was recorded, so several quick papers travel together.
  void scheduleSync() {
    _soon?.cancel();
    if (!autoSync) return;
    _soon = Timer(const Duration(milliseconds: 800), () => sync());
  }

  Future<void> sync() async {
    if (!signedIn || syncing || signedOutByServer) return;
    syncing = true;
    notifyListeners();
    try {
      await push();
      await pull();
      offline = false;
      locked = false;
      lastError = null;
    } on ApiError catch (e) {
      offline = e.offline;
      if (e.signedOut) signedOutByServer = true;
      if (e.locked) locked = true;
      if (!e.offline) lastError = e.message;
    } catch (e) {
      lastError = e.toString();
    } finally {
      syncing = false;
      await refreshEffects();
      notifyListeners();
    }
  }

  Future<void> push() async {
    final api = Api(host!, token);
    while (true) {
      final rows = await Db.db.query('outbox', where: "status = 'pending'", orderBy: 'seq', limit: 100);
      if (rows.isEmpty) return;
      final r = await api.post('push', {'operations': [for (final o in rows) {'id': o['uuid'], 'type': o['type'], 'data': jsonDecode(o['data'] as String)}]});
      final results = (r['results'] as List).cast<Map<String, dynamic>>();
      await Db.db.transaction((t) async {
        for (final res in results) {
          final uuid = res['id'] as String;
          final status = res['status'] as String;
          final serverId = res['server_id'] as int?;
          final subject = res['subject'] as String?;
          await t.update('outbox', {'status': status == 'error' ? 'error' : 'sent', 'message': res['message'], 'server_type': subject, 'server_id': serverId, 'number': res['number']}, where: 'uuid = ?', whereArgs: [uuid]);
          await t.update('papers', {'status': status == 'error' ? 'error' : (status == 'conflict' ? 'conflict' : 'sent'), 'message': res['message'], 'number': res['number']}, where: 'key = ?', whereArgs: ['op:$uuid']);
          if (status != 'error' && serverId != null && (subject == 'party' || subject == 'item')) {
            await _adopt(t, subject!, uuid, serverId);
          }
        }
      });
      if (rows.length < 100) return;
    }
  }

  /// A customer or an item made on the device now has its number from the server.
  Future<void> _adopt(Transaction t, String subject, String uuid, int id) async {
    final table = subject == 'party' ? 'parties' : 'items';
    final local = await t.query(table, where: 'key = ?', whereArgs: ['l:$uuid']);
    if (local.isEmpty) return;
    final row = Map<String, Object?>.from(local.first)
      ..['key'] = 's:$id'
      ..['id'] = id
      ..['local'] = 0;
    await t.delete(table, where: 'key = ? OR key = ?', whereArgs: ['l:$uuid', 's:$id']);
    await t.insert(table, row);
    if (subject == 'party') await t.update('papers', {'party_key': 's:$id'}, where: 'party_key = ?', whereArgs: ['l:$uuid']);
  }

  Future<void> pull() async {
    final api = Api(host!, token);
    final since = await Db.meta('since');
    final line = await Db.meta('line');
    final r = await api.get('pull', since == null ? null : {'since': since, 'line': line ?? '0'});
    await _store(r);
    lastSync = DateTime.now();
    await Db.setMeta('last_sync', lastSync!.toIso8601String());
    await _loadLists();
  }

  int _c(Object? v) => cents(v?.toString()) ?? 0;

  Future<void> _store(Map<String, dynamic> r) async {
    final full = r['full'] == true;
    await Db.db.transaction((t) async {
      await Db.setMeta('session', jsonEncode({'business': r['business'], 'user': r['user']}), on: t);
      _readSession(r);
      // the short lists come whole every time
      for (final table in ['currencies', 'rates', 'groups', 'categories', 'warehouses', 'units', 'conflicts']) {
        await t.delete(table);
      }
      final b = t.batch();
      for (final c in r['currencies'] as List) {
        b.insert('currencies', {'id': c['id'], 'code': c['code'], 'name': c['name'], 'name_local': c['name_local'], 'symbol': c['symbol'], 'is_base': c['is_base'] == true || c['is_base'] == 1 ? 1 : 0, 'is_active': c['is_active'] == true || c['is_active'] == 1 ? 1 : 0, 'sort': c['sort'] ?? 0});
      }
      for (final x in r['rates'] as List) {
        b.insert('rates', {'currency_id': x['currency_id'], 'rate': x['rate'], 'buy': x['buy'], 'sell': x['sell'], 'at': x['at']});
      }
      for (final g in r['groups'] as List) {
        b.insert('groups', {'id': g['id'], 'key': g['key'], 'name': g['name'], 'name_fa': g['name_fa'], 'name_ps': g['name_ps'], 'type': g['type'], 'is_active': g['is_active'] == true || g['is_active'] == 1 ? 1 : 0, 'sort': g['sort'] ?? 0});
      }
      for (final c in r['categories'] as List) {
        b.insert('categories', {'id': c['id'], 'key': c['key'], 'name': c['name'], 'name_local': c['name_local'], 'nature': c['nature']});
      }
      for (final w in r['warehouses'] as List) {
        b.insert('warehouses', {'id': w['id'], 'name': w['name'], 'is_default': w['is_default'] == true || w['is_default'] == 1 ? 1 : 0, 'is_active': w['is_active'] == true || w['is_active'] == 1 ? 1 : 0});
      }
      for (final u in r['units'] as List) {
        b.insert('units', {'id': u['id'], 'name': u['name'], 'name_local': u['name_local']});
      }
      for (final c in r['conflicts'] as List) {
        b.insert('conflicts', {'id': c['id'], 'data': jsonEncode(c)});
      }
      if (full) {
        for (final table in ['accounts', 'balances', 'openings', 'lines', 'stocks']) {
          b.delete(table);
        }
        b.delete('parties', where: 'local = 0');
        b.delete('items', where: 'local = 0');
        b.delete('papers', where: "key NOT LIKE 'op:%'");
      }
      await b.commit(noResult: true);

      // customers and items: one the device is still changing keeps what the device shows
      final editing = <String>{};
      for (final o in await t.query('outbox', columns: ['data', 'type'], where: "status = 'pending' AND type IN ('party.save', 'item.save')")) {
        final d = jsonDecode(o['data'] as String) as Map<String, dynamic>;
        final ref = d['party'] ?? d['item'];
        if (ref is Map && ref['id'] != null) editing.add('${o['type'] == 'party.save' ? 'p' : 'i'}:${ref['id']}');
      }
      final b2 = t.batch();
      for (final p in r['parties'] as List) {
        final base = {'name': p['name'], 'phone': p['phone'], 'address': p['address'], 'notes': p['notes'], 'credit_limit': p['credit_limit'], 'group': p['account_group_id'], 'is_active': p['is_active'] == true || p['is_active'] == 1};
        if (editing.contains('p:${p['id']}')) {
          b2.update('parties', {'base': jsonEncode(base)}, where: 'key = ?', whereArgs: ['s:${p['id']}']);
          continue;
        }
        b2.insert('parties', {'key': 's:${p['id']}', 'id': p['id'], 'group_id': p['account_group_id'], 'name': p['name'], 'phone': p['phone'], 'address': p['address'], 'notes': p['notes'],
          'credit_limit': p['credit_limit']?.toString(), 'is_system': p['is_system'] == true || p['is_system'] == 1 ? 1 : 0, 'is_active': base['is_active'] == true ? 1 : 0,
          'user_id': p['user_id'], 'updated_at': p['updated_at'], 'local': 0, 'base': jsonEncode(base)}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      for (final a in r['accounts'] as List) {
        b2.insert('accounts', {'id': a['id'], 'party_id': a['party_id'], 'currency_id': a['currency_id'], 'category_id': a['category_id'], 'name': a['name'], 'name_local': a['name_local'],
          'system_key': a['system_key'], 'is_active': a['is_active'] == true ? 1 : 0, 'money': a['money'] == true ? 1 : 0}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      for (final x in r['balances'] as List) {
        b2.insert('balances', {'account_id': x['account_id'], 'cents': _c(x['balance'])}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      for (final x in r['openings'] as List) {
        b2.insert('openings', {'account_id': x['account_id'], 'cents': _c(x['balance'])}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      for (final l in r['lines'] as List) {
        b2.insert('lines', {'id': l['id'], 'account_id': l['account_id'], 'date': l['date'], 'debit': _c(l['debit']), 'credit': _c(l['credit']), 'memo': l['memo'], 'number': l['number'],
          'type': l['type'], 'void': l['void'] == true ? 1 : 0, 'source': l['source'], 'source_id': l['source_id']}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      for (final it in r['items'] as List) {
        final base = {'name': it['name'], 'code': it['code'], 'unit': it['unit'], 'sale_price': it['sale_price']?.toString(), 'cost_price': it['cost_price']?.toString(),
          'reorder_level': it['reorder_level']?.toString(), 'track_stock': it['track_stock'] == true || it['track_stock'] == 1, 'is_active': it['is_active'] == true || it['is_active'] == 1};
        if (editing.contains('i:${it['id']}')) {
          b2.update('items', {'base': jsonEncode(base)}, where: 'key = ?', whereArgs: ['s:${it['id']}']);
          continue;
        }
        b2.insert('items', {'key': 's:${it['id']}', 'id': it['id'], 'name': it['name'], 'code': it['code'], 'unit': it['unit'], 'sale_price': it['sale_price']?.toString(),
          'cost_price': it['cost_price']?.toString(), 'track_stock': base['track_stock'] == true ? 1 : 0, 'reorder_level': it['reorder_level']?.toString(),
          'is_active': base['is_active'] == true ? 1 : 0, 'notes': it['notes'], 'updated_at': it['updated_at'], 'local': 0, 'base': jsonEncode(base),
          'category': it['category'], 'image': it['image']}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      if ((r['stocks'] as List).isNotEmpty || !full) b2.delete('stocks');
      for (final s in r['stocks'] as List) {
        b2.insert('stocks', {'item_id': s['item_id'], 'warehouse_id': s['warehouse_id'], 'qty': thousandths(s['stock']?.toString()) ?? 0, 'avg_cost': s['avg_cost']?.toString()}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      for (final v in r['vouchers'] as List) {
        b2.insert('papers', {'key': 'v:${v['id']}', 'kind': v['kind'], 'number': v['number'], 'date': v['date'], 'party_key': v['party_id'] == null ? null : 's:${v['party_id']}',
          'account_id': v['account_id'], 'other_account_id': v['other_account_id'], 'currency_id': v['currency_id'], 'amount': _c(v['amount']),
          'other_currency_id': v['other_currency_id'], 'other_amount': v['other_amount'] == null ? null : _c(v['other_amount']), 'fee': v['fee'] == null ? null : _c(v['fee']),
          'note': v['note'], 'by_name': v['by'], 'cancelled': v['cancelled'] == true ? 1 : 0, 'status': 'synced', 'op': v['op'], 'at': v['at'],
          'extra': jsonEncode({'due': v['due'], 'profit': v['profit']})}, conflictAlgorithm: ConflictAlgorithm.replace);
        if (v['op'] != null) b2.delete('papers', where: 'key = ?', whereArgs: ['op:${v['op']}']);
      }
      for (final inv in r['invoices'] as List) {
        b2.insert('papers', {'key': 'i:${inv['id']}', 'kind': inv['kind'], 'number': inv['number'], 'date': inv['date'], 'party_key': inv['party_id'] == null ? null : 's:${inv['party_id']}',
          'currency_id': inv['currency_id'], 'amount': _c(inv['total']), 'note': inv['note'], 'by_name': inv['by'], 'cancelled': inv['cancelled'] == true ? 1 : 0, 'status': 'synced', 'at': inv['at'],
          'extra': jsonEncode({'subtotal': inv['subtotal'], 'discount': inv['discount'], 'paid': inv['paid'], 'due': inv['due'], 'warehouse_id': inv['warehouse_id'], 'lines': inv['lines']})}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      for (final e in r['expenses'] as List) {
        b2.insert('papers', {'key': 'e:${e['id']}', 'kind': 'expense', 'date': e['date'], 'account_id': e['account_id'], 'currency_id': e['currency_id'], 'amount': _c(e['amount']),
          'note': e['note'], 'cancelled': e['cancelled'] == true ? 1 : 0, 'status': 'synced', 'at': e['at'], 'extra': jsonEncode({'category_id': e['category_id']})}, conflictAlgorithm: ConflictAlgorithm.replace);
      }
      await b2.commit(noResult: true);

      // what was sent is now in what the server answered: the copies of the outbox go
      for (final o in await t.query('outbox', where: "status = 'sent'")) {
        await t.delete('papers', where: 'key = ?', whereArgs: ['op:${o['uuid']}']);
        if (o['type'] == 'cancel') {
          final d = jsonDecode(o['data'] as String) as Map<String, dynamic>;
          final ref = d['paper'] as Map<String, dynamic>;
          if (ref['id'] != null) {
            await t.update('papers', {'status': 'synced'}, where: 'key = ? AND status = ?', whereArgs: ['${(ref['type'] as String)[0]}:${ref['id']}', 'cancel_pending']);
          }
        }
      }
      await t.delete('outbox', where: "status = 'sent'");
      await Db.setMeta('since', r['server_time'] as String, on: t);
      licenceUntil = r['business']?['licence_until'] as String?;
      await Db.setMeta('licence_until', licenceUntil, on: t);
      final st = DateTime.tryParse(r['server_time'] as String? ?? '')?.toLocal();
      if (st != null) {
        _confirmed = st;
        await Db.setMeta('confirmed', st.toIso8601String(), on: t);
        if (_seenAtStart == null || st.isAfter(_seenAtStart!.add(_running.elapsed))) {
          _seenAtStart = st;
          _running.reset();
        }
      }
      await Db.setMeta('line', '${r['line'] ?? 0}', on: t);
    });
  }

  // -------------------------------------------------------------- the outbox added to the balances

  /// Balances move as soon as a paper is recorded, before the server confirms it.
  Future<void> refreshEffects() async {
    final e = <String, int>{};
    void add(String k, int v) => e[k] = (e[k] ?? 0) + v;
    final rows = await Db.db.query('outbox', where: "status IN ('pending', 'sent')", orderBy: 'seq');
    waiting = (await Db.db.rawQuery("SELECT COUNT(*) c FROM outbox WHERE status = 'pending'")).first['c'] as int? ?? 0;
    final accountCurrency = <int, int>{for (final a in await Db.db.query('accounts', columns: ['id', 'currency_id'], where: 'money = 1')) a['id'] as int: a['currency_id'] as int};
    for (final o in rows) {
      final d = jsonDecode(o['data'] as String) as Map<String, dynamic>;
      int amt(String k) => cents(d[k]?.toString()) ?? 0;
      final money = d['money'] as int?;
      switch (o['type']) {
        case 'money_in':
          add('a:$money', amt('amount'));
          add('p:${await refKey(d['party'], 'party')}:${accountCurrency[money]}', -amt('amount'));
        case 'money_out':
          add('a:$money', -amt('amount'));
          add('p:${await refKey(d['party'], 'party')}:${accountCurrency[money]}', amt('amount'));
        case 'transfer':
          add('a:${d['from']}', -amt('amount'));
          add('a:${d['to']}', amt('amount') - amt('fee'));
        case 'exchange':
          add('a:${d['from']}', -amt('given'));
          add('a:${d['to']}', amt('received'));
        case 'income':
          add('a:$money', amt('amount'));
        case 'expense':
          add('a:$money', -amt('amount'));
        case 'pos_sale':
          if (d['party'] != null) add('p:${await refKey(d['party'], 'party')}:${d['currency']}', amt('total') - amt('settled'));
          for (final pay in (d['payments'] as List? ?? [])) {
            add('a:${pay['money']}', cents(pay['amount']?.toString()) ?? 0);
          }
          for (final l in (d['lines'] as List? ?? [])) {
            add('i:${await refKey(l['item'], 'item')}', -(thousandths(l['qty']?.toString()) ?? 0));
          }
        case 'sale' || 'purchase' || 'sale_return' || 'purchase_return':
          final kind = o['type'] as String;
          final total = amt('total');
          final paid = amt('paid');
          final sign = (kind == 'sale' || kind == 'purchase_return') ? 1 : -1;
          if (d['party'] != null) add('p:${await refKey(d['party'], 'party')}:${d['currency']}', sign * (total - paid));
          if (money != null && paid > 0) add('a:$money', sign * paid);
          final stockSign = (kind == 'purchase' || kind == 'sale_return') ? 1 : -1;
          for (final l in (d['lines'] as List? ?? [])) {
            add('i:${await refKey(l['item'], 'item')}', stockSign * (thousandths(l['qty']?.toString()) ?? 0));
          }
      }
    }
    _effects = e;
  }

  /// {"id": 12} → "s:12"; {"op": uuid} → "s:<id from the server>" once known, else "l:uuid".
  Future<String> refKey(Object? ref, String subject) async {
    if (ref is Map) {
      if (ref['id'] != null) return 's:${ref['id']}';
      final op = ref['op'] as String?;
      if (op != null) {
        final r = await Db.db.query('outbox', columns: ['server_id'], where: 'uuid = ?', whereArgs: [op]);
        if (r.isNotEmpty && r.first['server_id'] != null) return 's:${r.first['server_id']}';
        return 'l:$op';
      }
    }
    return '';
  }

  Map<String, Object> ref(String key) => key.startsWith('s:') ? {'id': int.parse(key.substring(2))} : {'op': key.substring(2)};

  // -------------------------------------------------------------- the subscription

  /// The time the app goes by: the phone's clock, but never earlier than the latest time it has seen
  /// (its own or the server's) plus the time it has been running since. A clock turned back does not
  /// stop the days from counting.
  DateTime get now {
    final wall = DateTime.now();
    final trusted = _seenAtStart == null ? wall : _seenAtStart!.add(_running.elapsed);
    final n = wall.isAfter(trusted) ? wall : trusted;
    if (_seenAtStart == null || n.difference(_seenAtStart!) > const Duration(minutes: 5)) {
      _seenAtStart = n;
      _running.reset();
      Db.setMeta('seen', n.toIso8601String());
    }
    return n;
  }

  /// Why the app may only show the books now (null: it may record).
  String? get blockReason {
    if (!signedIn) return null;
    if (locked) return tr('locked');
    final n = now;
    if (licenceUntil != null && isoDate(n).compareTo(licenceUntil!) > 0) return tr('blocked_ended');
    if (_confirmed == null || n.difference(_confirmed!) > const Duration(days: checkInDays)) return tr('blocked_sync', {'days': checkInDays});
    return null;
  }

  bool get mayRecord => blockReason == null;

  void _guard() {
    final why = blockReason;
    if (why != null) throw LicenceBlocked(why);
  }

  // -------------------------------------------------------------- reading

  Future<List<Party>> parties({String? groupType, int? groupId, String search = '', bool activeOnly = true}) async {
    final where = <String>[];
    final args = <Object?>[];
    if (activeOnly) where.add('p.is_active = 1');
    if (groupId != null) {
      where.add('p.group_id = ?');
      args.add(groupId);
    } else if (groupType != null) {
      where.add('g.type = ?');
      args.add(groupType);
    }
    if (search.trim().isNotEmpty) {
      where.add('(p.name LIKE ? OR p.phone LIKE ?)');
      final like = '%${latinDigits(search.trim())}%';
      args.addAll(['%${search.trim()}%', like]);
    }
    final rows = await Db.db.rawQuery('SELECT p.* FROM parties p LEFT JOIN groups g ON g.id = p.group_id ${where.isEmpty ? '' : 'WHERE ${where.join(' AND ')}'} ORDER BY p.name COLLATE NOCASE', args);
    final list = rows.map(Party.new).toList();
    await _fillBalances(list);
    return list;
  }

  Future<Party?> party(String key) async {
    final rows = await Db.db.query('parties', where: 'key = ?', whereArgs: [key]);
    if (rows.isEmpty) return null;
    final p = Party(rows.first);
    await _fillBalances([p]);
    return p;
  }

  Future<void> _fillBalances(List<Party> list) async {
    if (list.isEmpty) return;
    final rows = await Db.db.rawQuery('SELECT a.party_id, a.currency_id, COALESCE(b.cents, 0) cents FROM accounts a LEFT JOIN balances b ON b.account_id = a.id WHERE a.party_id IS NOT NULL');
    final byParty = <int, Map<int, int>>{};
    for (final r in rows) {
      final m = byParty.putIfAbsent(r['party_id'] as int, () => {});
      m[r['currency_id'] as int] = (m[r['currency_id'] as int] ?? 0) + (r['cents'] as int);
    }
    for (final p in list) {
      final m = Map<int, int>.from(p.id == null ? <int, int>{} : (byParty[p.id] ?? {}));
      for (final c in currencies) {
        final extra = _effects['p:${p.key}:${c.id}'];
        if (extra != null) m[c.id] = (m[c.id] ?? 0) + extra;
      }
      m.removeWhere((_, v) => v == 0);
      p.balances = m;
    }
  }

  /// The cash boxes, banks and sarafs of the branch, one line per currency.
  Future<List<MoneyAccount>> moneyAccounts({int? currencyId}) async {
    final rows = await Db.db.rawQuery(
        'SELECT a.id, a.currency_id, a.name, a.name_local, p.key pkey, p.name pname, g.key gkey, COALESCE(b.cents, 0) cents FROM accounts a '
        'LEFT JOIN parties p ON p.id = a.party_id LEFT JOIN groups g ON g.id = p.group_id LEFT JOIN balances b ON b.account_id = a.id '
        "WHERE a.money = 1 AND a.is_active = 1 AND (p.key IS NULL OR p.is_active = 1) ${currencyId != null ? 'AND a.currency_id = ?' : ''} "
        "ORDER BY CASE g.key WHEN 'cash' THEN 0 ELSE 1 END, pname, a.currency_id",
        [if (currencyId != null) currencyId]);
    return rows.map((r) {
      final label = (r['pname'] as String?) ?? (isRtl ? (r['name_local'] as String?) : null) ?? (r['name'] as String? ?? '');
      final m = MoneyAccount(r['id'] as int, r['pkey'] as String?, label, r['currency_id'] as int, (r['gkey'] as String?) ?? 'cash');
      m.cents = (r['cents'] as int) + (_effects['a:${m.accountId}'] ?? 0);
      return m;
    }).toList();
  }

  /// The lines of one account of a party in one currency, with the balance after each.
  Future<List<StatementLine>> statement(Party p, int currencyId, {int? accountId}) async {
    final out = <StatementLine>[];
    var opening = 0;
    final ids = accountId != null
        ? [accountId]
        : p.id == null
            ? <int>[]
            : (await Db.db.query('accounts', columns: ['id'], where: 'party_id = ? AND currency_id = ?', whereArgs: [p.id, currencyId])).map((r) => r['id'] as int).toList();
    if (ids.isNotEmpty) {
      final marks = List.filled(ids.length, '?').join(',');
      opening = ((await Db.db.rawQuery('SELECT COALESCE(SUM(cents), 0) s FROM openings WHERE account_id IN ($marks)', ids)).first['s'] as int?) ?? 0;
      for (final l in await Db.db.rawQuery('SELECT * FROM lines WHERE account_id IN ($marks) AND void = 0 ORDER BY date, id', ids)) {
        out.add(StatementLine(l['date'] as String, (l['memo'] as String?) ?? '', l['number'] as String?, l['debit'] as int, l['credit'] as int));
      }
    }
    // what is still waiting to be sent
    for (final paper in await Db.db.query('papers', where: "key LIKE 'op:%' AND status IN ('pending', 'sent')", orderBy: 'date, at')) {
      final o = (await Db.db.query('outbox', where: 'uuid = ?', whereArgs: [paper['op']])).firstOrNull;
      if (o == null) continue;
      final d = jsonDecode(o['data'] as String) as Map<String, dynamic>;
      final type = o['type'] as String;
      int effect = 0;
      if (accountId != null) {
        if (type == 'money_in' && d['money'] == accountId) effect = paper['amount'] as int;
        if (type == 'money_out' && d['money'] == accountId) effect = -(paper['amount'] as int);
        if ((type == 'expense') && d['money'] == accountId) effect = -(paper['amount'] as int);
        if ((type == 'income') && d['money'] == accountId) effect = paper['amount'] as int;
        if (type == 'transfer') effect = d['from'] == accountId ? -(cents(d['amount'].toString()) ?? 0) : (d['to'] == accountId ? (cents(d['amount'].toString()) ?? 0) - (cents(d['fee']?.toString()) ?? 0) : 0);
        if (type == 'exchange') effect = d['from'] == accountId ? -(cents(d['given'].toString()) ?? 0) : (d['to'] == accountId ? (cents(d['received'].toString()) ?? 0) : 0);
        if (['sale', 'purchase', 'sale_return', 'purchase_return'].contains(type) && d['money'] == accountId) {
          final sign = (type == 'sale' || type == 'purchase_return') ? 1 : -1;
          effect = sign * (cents(d['paid']?.toString()) ?? 0);
        }
      } else if (paper['party_key'] == p.key || (d['party'] != null && await refKey(d['party'], 'party') == p.key)) {
        if (type == 'money_in' && paper['currency_id'] == currencyId) effect = -(paper['amount'] as int);
        if (type == 'money_out' && paper['currency_id'] == currencyId) effect = paper['amount'] as int;
        if (['sale', 'purchase', 'sale_return', 'purchase_return'].contains(type) && d['currency'] == currencyId) {
          final sign = (type == 'sale' || type == 'purchase_return') ? 1 : -1;
          effect = sign * ((cents(d['total']?.toString()) ?? 0) - (cents(d['paid']?.toString()) ?? 0));
        }
      }
      if (effect != 0) {
        out.add(StatementLine(paper['date'] as String, tr(type), null, effect > 0 ? effect : 0, effect < 0 ? -effect : 0, pending: true));
      }
    }
    out.sort((a, b) => a.date.compareTo(b.date));
    var running = opening;
    for (final l in out) {
      running += l.debit - l.credit;
      l.balance = running;
    }
    return [StatementLine('', tr('opening'), null, 0, 0)..balance = opening, ...out];
  }

  Future<List<Map<String, Object?>>> papers({String? from, String? to, String? kind, String? partyKey, String search = '', int limit = 300}) async {
    final where = <String>[];
    final args = <Object?>[];
    if (from != null) {
      where.add('date >= ?');
      args.add(from);
    }
    if (to != null) {
      where.add('date <= ?');
      args.add(to);
    }
    if (kind != null) {
      where.add('kind = ?');
      args.add(kind);
    }
    if (partyKey != null) {
      where.add('party_key = ?');
      args.add(partyKey);
    }
    if (search.trim().isNotEmpty) {
      where.add('(number LIKE ? OR note LIKE ?)');
      args.addAll(['%${latinDigits(search.trim())}%', '%${search.trim()}%']);
    }
    return Db.db.query('papers', where: where.isEmpty ? null : where.join(' AND '), whereArgs: args, orderBy: "CASE WHEN key LIKE 'op:%' THEN 0 ELSE 1 END, date DESC, at DESC, key DESC", limit: limit);
  }

  Future<Map<String, Object?>?> paper(String key) async => (await Db.db.query('papers', where: 'key = ?', whereArgs: [key])).firstOrNull;

  Future<String> partyName(String? key) async {
    if (key == null) return '';
    final r = await Db.db.query('parties', columns: ['name'], where: 'key = ?', whereArgs: [key]);
    return r.isEmpty ? '' : (r.first['name'] as String? ?? '');
  }

  Future<String> accountName(int? id) async {
    if (id == null) return '';
    final r = await Db.db.rawQuery('SELECT a.name, a.name_local, p.name pname, a.currency_id FROM accounts a LEFT JOIN parties p ON p.id = a.party_id WHERE a.id = ?', [id]);
    if (r.isEmpty) return '';
    final x = r.first;
    return '${(x['pname'] as String?) ?? (isRtl ? x['name_local'] as String? : null) ?? x['name'] ?? ''} · ${code(x['currency_id'] as int?)}';
  }

  Future<List<Item>> items({String search = '', bool activeOnly = true}) async {
    final where = <String>[];
    final args = <Object?>[];
    if (activeOnly) where.add('is_active = 1');
    if (search.trim().isNotEmpty) {
      where.add('(name LIKE ? OR code LIKE ?)');
      args.addAll(['%${search.trim()}%', '%${latinDigits(search.trim())}%']);
    }
    final list = (await Db.db.query('items', where: where.isEmpty ? null : where.join(' AND '), whereArgs: args, orderBy: 'name COLLATE NOCASE')).map(Item.new).toList();
    final stock = <int, int>{};
    for (final s in await Db.db.query('stocks')) {
      stock[s['item_id'] as int] = (stock[s['item_id'] as int] ?? 0) + (s['qty'] as int);
    }
    for (final it in list) {
      it.stock = (it.id == null ? 0 : (stock[it.id] ?? 0)) + (_effects['i:${it.key}'] ?? 0);
    }
    return list;
  }

  Future<Item?> item(String key) async {
    final all = await items(activeOnly: false);
    return all.where((i) => i.key == key).firstOrNull;
  }

  /// What a sum of money in one currency is worth in another, at the rates of the business.
  int? convert(int amount, int fromId, int toId) {
    if (fromId == toId) return amount;
    double? toBase(int id) => id == baseCurrencyId ? 1 : double.tryParse(rates[id] ?? '');
    final a = toBase(fromId);
    final b = toBase(toId);
    if (a == null || b == null || b == 0) return null;
    return (amount * a / b).round();
  }

  // -------------------------------------------------------------- recording

  Future<String> _record(String type, Map<String, Object?> data, {Map<String, Object?>? paper}) async {
    _guard();
    final uuid = _uuid.v4();
    await Db.db.transaction((t) async {
      await t.insert('outbox', {'uuid': uuid, 'type': type, 'data': jsonEncode(data), 'status': 'pending', 'created_at': DateTime.now().toIso8601String()});
      if (paper != null) {
        await t.insert('papers', {'key': 'op:$uuid', 'kind': type, 'status': 'pending', 'op': uuid, 'at': DateTime.now().toIso8601String(), 'by_name': userName, ...paper});
      }
    });
    await refreshEffects();
    notifyListeners();
    scheduleSync();
    return uuid;
  }

  Future<void> recordMoney(String kind, String partyKey, MoneyAccount money, int amount, String date, String note, {String? due}) => _record(kind, {
        'party': ref(partyKey), 'money': money.accountId, 'amount': plainMoney(amount), 'date': date, 'note': note, if (due != null) 'due': due,
      }, paper: {'date': date, 'party_key': partyKey, 'account_id': money.accountId, 'currency_id': money.currencyId, 'amount': amount, 'note': note});

  Future<void> recordTransfer(MoneyAccount from, MoneyAccount to, int amount, int fee, String date, String note) => _record('transfer', {
        'from': from.accountId, 'to': to.accountId, 'amount': plainMoney(amount), 'fee': plainMoney(fee), 'date': date, 'note': note,
      }, paper: {'date': date, 'account_id': from.accountId, 'other_account_id': to.accountId, 'currency_id': from.currencyId, 'amount': amount, 'fee': fee, 'note': note});

  Future<void> recordExchange(MoneyAccount from, MoneyAccount to, int given, int received, String date, String note) => _record('exchange', {
        'from': from.accountId, 'to': to.accountId, 'given': plainMoney(given), 'received': plainMoney(received), 'date': date, 'note': note,
      }, paper: {'date': date, 'account_id': from.accountId, 'other_account_id': to.accountId, 'currency_id': from.currencyId, 'amount': given, 'other_currency_id': to.currencyId, 'other_amount': received, 'note': note});

  Future<void> recordExpense(String kind, Category category, MoneyAccount money, int amount, String date, String note) => _record(kind, {
        'category': category.id, 'money': money.accountId, 'amount': plainMoney(amount), 'date': date, 'note': note,
      }, paper: {'date': date, 'account_id': money.accountId, 'currency_id': money.currencyId, 'amount': amount, 'note': note.isEmpty ? category.label : note, 'extra': jsonEncode({'category_id': category.id})});

  /// A sale at the till, without internet: paid from one or more boxes in any currency, the rest on the
  /// account of the customer (a cash customer pays it all). Answers the key of its paper.
  Future<String> recordPos({String? partyKey, required int currencyId, required List<InvoiceLine> lines, int discount = 0, required List<(MoneyAccount, int)> payments, int? warehouseId, required String date, String note = ''}) async {
    if (lines.isEmpty) throw StateError(tr('need_a_product'));
    final subtotal = lines.fold<int>(0, (a, l) => a + l.amount);
    final total = subtotal - discount;
    var settled = 0;
    final pays = <Map<String, Object?>>[];
    for (final (box, amount) in payments) {
      if (amount <= 0) continue;
      final worth = convert(amount, box.currencyId, currencyId);
      if (worth == null) throw StateError(tr('no_rate_for', {'code': code(box.currencyId)}));
      settled += worth;
      pays.add({'money': box.accountId, 'amount': plainMoney(amount), 'worth': plainMoney(worth)});
    }
    if (partyKey == null && (total - settled).abs() > 100) throw StateError(tr('cash_customer_pays_all'));
    if (partyKey == null) settled = total;
    if (settled > total + 100) throw StateError(tr('paid_more_than_total'));
    final uuid = await _record('pos_sale', {
      'party': partyKey == null ? null : ref(partyKey), 'currency': currencyId, 'discount': plainMoney(discount), 'payments': pays, 'warehouse': warehouseId,
      'date': date, 'note': note, 'total': plainMoney(total), 'settled': plainMoney(settled),
      'lines': [for (final l in lines) {'item': ref(l.itemKey), 'qty': plainQty(l.qty), 'price': plainMoney(l.price)}],
    }, paper: {
      'date': date, 'party_key': partyKey, 'currency_id': currencyId, 'amount': total, 'note': note, 'account_id': payments.isEmpty ? null : payments.first.$1.accountId,
      'extra': jsonEncode({'subtotal': plainMoney(subtotal), 'discount': plainMoney(discount), 'paid': plainMoney(settled), 'payments': pays,
        'lines': [for (final l in lines) {'item_key': l.itemKey, 'qty': plainQty(l.qty), 'price': plainMoney(l.price), 'amount': plainMoney(l.amount)}]}),
    });
    return 'op:$uuid';
  }

  /// The small picture of a product, kept on the phone; fetched once when there is internet.
  Future<File?> picture(Item item) async {
    final id = item.id;
    final image = item.image;
    if (id == null || image == null || image.isEmpty || host == null) return null;
    final dir = Directory(p.join((await getApplicationSupportDirectory()).path, 'pictures'));
    if (!await dir.exists()) await dir.create(recursive: true);
    final file = File(p.join(dir.path, '$id-${image.hashCode.toUnsigned(32).toRadixString(16)}.jpg'));
    if (await file.exists()) return file;
    final bytes = await Api(host!, token).bytes('items/$id/image', {'size': 'thumb'});
    if (bytes == null || bytes.isEmpty) return null;
    await file.writeAsBytes(bytes);
    return file;
  }

  Future<void> recordInvoice(String kind, {String? partyKey, required int currencyId, required List<InvoiceLine> lines, int discount = 0, int paid = 0, MoneyAccount? money, int? warehouseId, required String date, String note = '', String? due}) {
    final subtotal = lines.fold<int>(0, (s, l) => s + l.amount);
    final total = subtotal - discount;
    return _record(kind, {
      'party': partyKey == null ? null : ref(partyKey), 'currency': currencyId, 'discount': plainMoney(discount), 'paid': plainMoney(paid), 'money': money?.accountId, 'warehouse': warehouseId,
      'date': date, 'note': note, 'due': due, 'total': plainMoney(total),
      'lines': [for (final l in lines) {'item': ref(l.itemKey), 'qty': plainQty(l.qty), 'price': plainMoney(l.price)}],
    }, paper: {'date': date, 'party_key': partyKey, 'currency_id': currencyId, 'amount': total, 'note': note, 'account_id': money?.accountId,
      'extra': jsonEncode({'subtotal': plainMoney(subtotal), 'discount': plainMoney(discount), 'paid': plainMoney(paid), 'lines': [for (final l in lines) {'item_key': l.itemKey, 'qty': plainQty(l.qty), 'price': plainMoney(l.price), 'amount': plainMoney(l.amount)}]})});
  }

  /// A new customer (existing == null) or a change to one. Answers the key of the customer.
  Future<String> saveParty(Party? existing, Map<String, Object?> values) async {
    _guard();
    if (existing == null) {
      final uuid = _uuid.v4();
      await Db.db.insert('parties', {'key': 'l:$uuid', 'id': null, 'group_id': values['group'], 'name': values['name'], 'phone': values['phone'], 'address': values['address'],
        'notes': values['notes'], 'credit_limit': values['credit_limit'], 'is_active': 1, 'local': 1});
      await Db.db.insert('outbox', {'uuid': uuid, 'type': 'party.save', 'data': jsonEncode({'after': values}), 'status': 'pending', 'created_at': DateTime.now().toIso8601String()});
      await refreshEffects();
      notifyListeners();
      scheduleSync();
      return 'l:$uuid';
    }
    await Db.db.update('parties', {'group_id': values['group'], 'name': values['name'], 'phone': values['phone'], 'address': values['address'], 'notes': values['notes'],
      'credit_limit': values['credit_limit'], 'is_active': values['is_active'] == false ? 0 : 1, if (!existing.isLocal) 'local': 1}, where: 'key = ?', whereArgs: [existing.key]);
    if (existing.isLocal) {
      // not sent yet: the new values go with the first sending
      final uuid = existing.key.substring(2);
      final row = (await Db.db.query('outbox', where: 'uuid = ?', whereArgs: [uuid])).firstOrNull;
      if (row != null && row['status'] == 'pending') {
        await Db.db.update('outbox', {'data': jsonEncode({'after': values})}, where: 'uuid = ?', whereArgs: [uuid]);
        notifyListeners();
        return existing.key;
      }
    }
    await _record('party.save', {'party': ref(existing.key), 'before': existing.base, 'after': values});
    return existing.key;
  }

  Future<String> saveItem(Item? existing, Map<String, Object?> values) async {
    _guard();
    if (existing == null) {
      final uuid = _uuid.v4();
      await Db.db.insert('items', {'key': 'l:$uuid', 'name': values['name'], 'code': values['code'], 'unit': values['unit'], 'sale_price': values['sale_price'], 'cost_price': values['cost_price'],
        'track_stock': values['track_stock'] == false ? 0 : 1, 'reorder_level': values['reorder_level'], 'is_active': 1, 'local': 1});
      await Db.db.insert('outbox', {'uuid': uuid, 'type': 'item.save', 'data': jsonEncode({'after': values}), 'status': 'pending', 'created_at': DateTime.now().toIso8601String()});
      await refreshEffects();
      notifyListeners();
      scheduleSync();
      return 'l:$uuid';
    }
    await Db.db.update('items', {'name': values['name'], 'code': values['code'], 'unit': values['unit'], 'sale_price': values['sale_price'], 'cost_price': values['cost_price'],
      'track_stock': values['track_stock'] == false ? 0 : 1, 'reorder_level': values['reorder_level'], 'is_active': values['is_active'] == false ? 0 : 1, if (!existing.isLocalItem) 'local': 1},
      where: 'key = ?', whereArgs: [existing.key]);
    if (existing.isLocalItem) {
      final uuid = existing.key.substring(2);
      final row = (await Db.db.query('outbox', where: 'uuid = ?', whereArgs: [uuid])).firstOrNull;
      if (row != null && row['status'] == 'pending') {
        await Db.db.update('outbox', {'data': jsonEncode({'after': values})}, where: 'uuid = ?', whereArgs: [uuid]);
        notifyListeners();
        return existing.key;
      }
    }
    await _record('item.save', {'item': ref(existing.key), 'before': existing.base, 'after': values});
    return existing.key;
  }

  Future<void> setRate(int currencyId, String rate) async {
    _guard();
    await Db.db.insert('rates', {'currency_id': currencyId, 'rate': rate, 'at': DateTime.now().toIso8601String()}, conflictAlgorithm: ConflictAlgorithm.replace);
    rates[currencyId] = rate;
    await _record('rate', {'currency': currencyId, 'rate': rate});
  }

  /// Cancel a paper: one still in the outbox is simply taken out; one the server has is cancelled there.
  Future<void> cancelPaper(Map<String, Object?> paper, String reason) async {
    final key = paper['key'] as String;
    if (key.startsWith('op:')) {
      final uuid = key.substring(3);
      final o = (await Db.db.query('outbox', where: 'uuid = ?', whereArgs: [uuid])).firstOrNull;
      if (o != null && (o['status'] == 'pending' || o['status'] == 'error')) {
        await Db.db.delete('outbox', where: 'uuid = ?', whereArgs: [uuid]);
        await Db.db.delete('papers', where: 'key = ?', whereArgs: [key]);
        await refreshEffects();
        notifyListeners();
        return;
      }
      _guard();
      await _record('cancel', {'paper': {'op': uuid}, 'reason': reason});
      return;
    }
    _guard();
    final type = {'v': 'voucher', 'i': 'invoice', 'e': 'expense'}[key[0]]!;
    await Db.db.update('papers', {'status': 'cancel_pending'}, where: 'key = ?', whereArgs: [key]);
    await _record('cancel', {'paper': {'type': type, 'id': int.parse(key.substring(2))}, 'reason': reason});
  }

  /// A paper the server did not accept goes back to waiting (after the cause was fixed on the website).
  Future<void> retry(String uuid) async {
    _guard();
    await Db.db.update('outbox', {'status': 'pending', 'message': null}, where: 'uuid = ?', whereArgs: [uuid]);
    await Db.db.update('papers', {'status': 'pending', 'message': null}, where: 'key = ?', whereArgs: ['op:$uuid']);
    await refreshEffects();
    notifyListeners();
    scheduleSync();
  }

  Future<List<Map<String, Object?>>> rejected() => Db.db.query('outbox', where: "status = 'error'", orderBy: 'seq');

  Future<void> resolveConflict(int id, String choice) async {
    await Api(host!, token).post('conflicts/$id', {'choice': choice});
    await sync();
  }
}

extension on Item {
  bool get isLocalItem => key.startsWith('l:');
}
