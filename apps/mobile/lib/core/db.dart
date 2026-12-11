import 'package:path/path.dart' as p;
import 'package:path_provider/path_provider.dart';
import 'package:sqflite_common_ffi/sqflite_ffi.dart';

/// The copy of the books kept on the device. Everything the screens show is read from here;
/// the sync fills it from the server and empties the outbox into the server.
///
/// Records the server knows have their server id. A customer or an item made on the device
/// before it reached the server is keyed by the id of the operation that made it: the "key"
/// column is "s:12" for a server record and "l:<uuid>" for a local one.
class Db {
  static late Database db;

  static Future<void> open({String? path}) async {
    sqfliteFfiInit();
    final factory = databaseFactoryFfi;
    final file = path ?? p.join((await getApplicationSupportDirectory()).path, 'kasib.db');
    db = await factory.openDatabase(file, options: OpenDatabaseOptions(version: 2, onCreate: (d, _) => create(d), onUpgrade: upgrade, onConfigure: (d) async {
      await d.rawQuery('PRAGMA journal_mode = WAL');
    }));
  }

  /// Books made by an older app: the picture and the shelf of a product were added in version 2.
  static Future<void> upgrade(Database d, int from, int to) async {
    if (from < 2) {
      for (final col in ['category TEXT', 'image TEXT']) {
        try {
          await d.execute('ALTER TABLE items ADD COLUMN $col');
        } catch (_) {}
      }
    }
  }

  static Future<void> create(Database d) async {
    final b = d.batch();
    b.execute('CREATE TABLE meta (k TEXT PRIMARY KEY, v TEXT)');
    b.execute('CREATE TABLE currencies (id INTEGER PRIMARY KEY, code TEXT, name TEXT, name_local TEXT, symbol TEXT, is_base INTEGER, is_active INTEGER, sort INTEGER)');
    b.execute('CREATE TABLE rates (currency_id INTEGER PRIMARY KEY, rate TEXT, buy TEXT, sell TEXT, at TEXT)');
    b.execute('CREATE TABLE groups (id INTEGER PRIMARY KEY, key TEXT, name TEXT, name_fa TEXT, name_ps TEXT, type TEXT, is_active INTEGER, sort INTEGER)');
    b.execute('CREATE TABLE categories (id INTEGER PRIMARY KEY, key TEXT, name TEXT, name_local TEXT, nature TEXT)');
    b.execute('CREATE TABLE warehouses (id INTEGER PRIMARY KEY, name TEXT, is_default INTEGER, is_active INTEGER)');
    b.execute('CREATE TABLE units (id INTEGER PRIMARY KEY, name TEXT, name_local TEXT)');
    b.execute('CREATE TABLE parties (key TEXT PRIMARY KEY, id INTEGER, group_id INTEGER, name TEXT, phone TEXT, address TEXT, notes TEXT, credit_limit TEXT, '
        'is_system INTEGER DEFAULT 0, is_active INTEGER DEFAULT 1, user_id INTEGER, updated_at TEXT, local INTEGER DEFAULT 0, base TEXT)');
    b.execute('CREATE INDEX parties_id ON parties(id)');
    b.execute('CREATE TABLE accounts (id INTEGER PRIMARY KEY, party_id INTEGER, currency_id INTEGER, category_id INTEGER, name TEXT, name_local TEXT, system_key TEXT, is_active INTEGER, money INTEGER)');
    b.execute('CREATE INDEX accounts_party ON accounts(party_id, currency_id)');
    b.execute('CREATE TABLE balances (account_id INTEGER PRIMARY KEY, cents INTEGER)');
    b.execute('CREATE TABLE openings (account_id INTEGER PRIMARY KEY, cents INTEGER)');
    b.execute('CREATE TABLE lines (id INTEGER PRIMARY KEY, account_id INTEGER, date TEXT, debit INTEGER, credit INTEGER, memo TEXT, number TEXT, type TEXT, void INTEGER, source TEXT, source_id INTEGER)');
    b.execute('CREATE INDEX lines_account ON lines(account_id, date, id)');
    b.execute('CREATE TABLE items (key TEXT PRIMARY KEY, id INTEGER, name TEXT, code TEXT, unit TEXT, sale_price TEXT, cost_price TEXT, track_stock INTEGER, reorder_level TEXT, '
        'is_active INTEGER, notes TEXT, updated_at TEXT, local INTEGER DEFAULT 0, base TEXT, category TEXT, image TEXT)');
    b.execute('CREATE INDEX items_id ON items(id)');
    b.execute('CREATE TABLE stocks (item_id INTEGER, warehouse_id INTEGER, qty INTEGER, avg_cost TEXT, PRIMARY KEY (item_id, warehouse_id))');
    // the papers of the day book: from the server ("v:12", "i:3", "e:4") and those still in the outbox ("op:<uuid>")
    b.execute('CREATE TABLE papers (key TEXT PRIMARY KEY, kind TEXT, number TEXT, date TEXT, party_key TEXT, account_id INTEGER, other_account_id INTEGER, '
        'currency_id INTEGER, amount INTEGER, other_currency_id INTEGER, other_amount INTEGER, fee INTEGER, note TEXT, by_name TEXT, cancelled INTEGER DEFAULT 0, '
        'status TEXT, op TEXT, message TEXT, at TEXT, extra TEXT)');
    b.execute('CREATE INDEX papers_date ON papers(date, at)');
    b.execute('CREATE INDEX papers_op ON papers(op)');
    b.execute('CREATE TABLE outbox (seq INTEGER PRIMARY KEY AUTOINCREMENT, uuid TEXT UNIQUE, type TEXT, data TEXT, status TEXT, message TEXT, created_at TEXT, '
        'server_type TEXT, server_id INTEGER, number TEXT)');
    b.execute('CREATE TABLE conflicts (id INTEGER PRIMARY KEY, data TEXT)');
    await b.commit(noResult: true);
  }

  static Future<String?> meta(String k) async {
    final r = await db.query('meta', where: 'k = ?', whereArgs: [k]);
    return r.isEmpty ? null : r.first['v'] as String?;
  }

  static Future<void> setMeta(String k, String? v, {DatabaseExecutor? on}) async {
    final e = on ?? db;
    if (v == null) {
      await e.delete('meta', where: 'k = ?', whereArgs: [k]);
    } else {
      await e.insert('meta', {'k': k, 'v': v}, conflictAlgorithm: ConflictAlgorithm.replace);
    }
  }

  /// Everything of one business: used when signing out, so the next person starts clean.
  static Future<void> wipe() async {
    await db.transaction((t) async {
      for (final table in ['meta', 'currencies', 'rates', 'groups', 'categories', 'warehouses', 'units', 'parties', 'accounts', 'balances', 'openings', 'lines', 'items', 'stocks', 'papers', 'outbox', 'conflicts']) {
        await t.delete(table);
      }
    });
  }
}
