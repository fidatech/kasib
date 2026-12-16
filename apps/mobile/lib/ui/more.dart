import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../core/db.dart';
import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'accounts.dart';
import 'widgets.dart';

/// Rates, reports, the changes that met, and the settings of the app.
class MorePage extends StatelessWidget {
  const MorePage({super.key});

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    Widget tile(IconData icon, String title, Widget Function() page, {String? subtitle, Color? color}) => ListTile(
          leading: CircleAvatar(backgroundColor: (color ?? kGreen).withValues(alpha: .1), foregroundColor: color ?? kGreen, child: Icon(icon)),
          title: Text(title, style: const TextStyle(fontWeight: FontWeight.w700)),
          subtitle: subtitle == null ? null : Text(subtitle),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => page())),
        );
    return Scaffold(
      appBar: AppBar(title: Text(tr('more')), actions: const [Padding(padding: EdgeInsetsDirectional.only(end: 12), child: SyncChip())]),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.fromLTRB(16, 4, 16, 100), children: [
          if (s.conflicts.isNotEmpty) ...[
            Card(child: tile(Icons.call_split, tr('conflicts'), () => const ConflictsPage(), subtitle: '${s.conflicts.length}', color: kRed)),
            const SizedBox(height: 12),
          ],
          Card(
            child: Column(children: [
              if (s.currencies.where((c) => c.isActive && !c.isBase).isNotEmpty) tile(Icons.trending_up, tr('rates'), () => const RatesPage()),
              tile(Icons.account_balance_outlined, tr('report_money'), () => const MoneyReport()),
              tile(Icons.people_alt_outlined, tr('report_balances'), () => const BalancesReport()),
              tile(Icons.insights_outlined, tr('report_summary'), () => const SummaryReport()),
              if (s.isPro) tile(Icons.inventory_outlined, tr('report_stock'), () => const StockReport()),
            ]),
          ),
          const SizedBox(height: 12),
          Card(child: tile(Icons.settings_outlined, tr('settings'), () => const SettingsPage())),
        ]),
      ),
    );
  }
}

// ------------------------------------------------------------------ rates

class RatesPage extends StatefulWidget {
  const RatesPage({super.key});

  @override
  State<RatesPage> createState() => _RatesPageState();
}

class _RatesPageState extends State<RatesPage> with Reloads {
  @override
  Future<void> reload() async {
    if (mounted) setState(() {});
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final base = s.code(s.baseCurrencyId);
    return Scaffold(
      appBar: AppBar(title: Text(tr('rates'))),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Card(
            child: Column(children: [
              for (final c in s.currencies.where((c) => c.isActive && !c.isBase))
                ListTile(
                  title: Text(c.code, style: const TextStyle(fontWeight: FontWeight.w800)),
                  subtitle: Text(tr('rate_of', {'code': c.code, 'base': base})),
                  trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                    Text(s.rates[c.id] ?? '—', textDirection: TextDirection.ltr, style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800)),
                    if (s.can('days')) IconButton(tooltip: tr('set_rate'), icon: const Icon(Icons.edit_outlined), onPressed: () => _edit(c)),
                  ]),
                ),
            ]),
          ),
        ]),
      ),
    );
  }

  Future<void> _edit(Currency c) async {
    final s = Store.i;
    if (s.blockReason != null) {
      snack(context, s.blockReason!, error: true);
      return;
    }
    final ctrl = TextEditingController(text: s.rates[c.id] ?? '');
    final key = GlobalKey<FormState>();
    final ok = await showDialog<bool>(
      context: context,
      builder: (d) => AlertDialog(
        title: Text(tr('set_rate')),
        content: Form(key: key, child: AmountField(controller: ctrl, label: tr('rate_of', {'code': c.code, 'base': s.code(s.baseCurrencyId)}), places: 6, autofocus: true)),
        actions: [
          TextButton(onPressed: () => Navigator.pop(d, false), child: Text(tr('back'))),
          FilledButton(onPressed: () => key.currentState!.validate() ? Navigator.pop(d, true) : null, child: Text(tr('save'))),
        ],
      ),
    );
    if (ok == true) {
      await s.setRate(c.id, plainScaled(parseScaled(ctrl.text, 6)!, 6));
      if (mounted) snack(context, tr('saved_offline'));
    }
  }
}

// ------------------------------------------------------------------ reports

class MoneyReport extends StatefulWidget {
  const MoneyReport({super.key});

  @override
  State<MoneyReport> createState() => _MoneyReportState();
}

class _MoneyReportState extends State<MoneyReport> with Reloads {
  List<MoneyAccount> _rows = [];

  @override
  Future<void> reload() async {
    final rows = await Store.i.moneyAccounts();
    if (mounted) setState(() => _rows = rows);
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final totals = <int, int>{};
    for (final m in _rows) {
      totals[m.currencyId] = (totals[m.currencyId] ?? 0) + m.cents;
    }
    return Scaffold(
      appBar: AppBar(title: Text(tr('report_money'))),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Card(
            child: Column(children: [
              for (final m in _rows)
                ListTile(
                  title: Text(m.name, style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text(s.code(m.currencyId)),
                  trailing: Amount(m.cents, s.code(m.currencyId), colored: false),
                  onTap: m.partyKey == null ? null : () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => _openParty(m.partyKey!))),
                ),
            ]),
          ),
          SectionTitle(tr('total')),
          Card(child: Column(children: [for (final e in totals.entries) ListTile(title: Text(s.code(e.key)), trailing: Amount(e.value, s.code(e.key), colored: false))])),
        ]),
      ),
    );
  }
}

Widget _openParty(String key) => PartyPage(partyKey: key);

class BalancesReport extends StatefulWidget {
  const BalancesReport({super.key});

  @override
  State<BalancesReport> createState() => _BalancesReportState();
}

class _BalancesReportState extends State<BalancesReport> with Reloads {
  List<Party> _rows = [];
  bool _owed = true;

  @override
  Future<void> reload() async {
    final rows = (await Store.i.parties(groupType: 'party')).where((p) => p.balances.isNotEmpty).toList();
    if (mounted) setState(() => _rows = rows);
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final rows = _rows.where((p) => p.balances.values.any((v) => _owed ? v > 0 : v < 0)).toList();
    final totals = <int, int>{};
    for (final p in rows) {
      for (final e in p.balances.entries) {
        if (_owed ? e.value > 0 : e.value < 0) totals[e.key] = (totals[e.key] ?? 0) + e.value;
      }
    }
    return Scaffold(
      appBar: AppBar(title: Text(tr('report_balances'))),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.all(16), children: [
          SegmentedButton<bool>(
            segments: [ButtonSegment(value: true, label: Text(tr('they_owe'))), ButtonSegment(value: false, label: Text(tr('you_owe')))],
            selected: {_owed},
            showSelectedIcon: false,
            onSelectionChanged: (v) => setState(() => _owed = v.first),
          ),
          const SizedBox(height: 12),
          Card(
            child: Column(children: [
              for (final e in totals.entries) ListTile(title: Text('${tr('total')} · ${s.code(e.key)}', style: const TextStyle(fontWeight: FontWeight.w800)), trailing: Amount(e.value, s.code(e.key))),
            ]),
          ),
          const SizedBox(height: 12),
          Card(
            child: Column(children: [
              for (final p in rows)
                ListTile(
                  title: Text(p.name, style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: p.phone.isEmpty ? null : Text(ltr(p.phone)),
                  trailing: Balances(Map.fromEntries(p.balances.entries.where((e) => _owed ? e.value > 0 : e.value < 0)), compact: true),
                  onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => _openParty(p.key))),
                ),
            ]),
          ),
        ]),
      ),
    );
  }
}

class StockReport extends StatefulWidget {
  const StockReport({super.key});

  @override
  State<StockReport> createState() => _StockReportState();
}

class _StockReportState extends State<StockReport> with Reloads {
  List<Item> _rows = [];

  @override
  Future<void> reload() async {
    final rows = (await Store.i.items()).where((i) => i.trackStock).toList();
    if (mounted) setState(() => _rows = rows);
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final value = _rows.fold<int>(0, (t, i) => t + timesQty(i.costPrice, i.stock < 0 ? 0 : i.stock));
    return Scaffold(
      appBar: AppBar(title: Text(tr('report_stock'))),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Card(child: ListTile(title: Text(tr('stock_value'), style: const TextStyle(fontWeight: FontWeight.w800)), trailing: Amount(value, s.code(s.baseCurrencyId), colored: false))),
          const SizedBox(height: 12),
          Card(
            child: Column(children: [
              for (final i in _rows)
                ListTile(
                  title: Text(i.name),
                  subtitle: Text('${money(i.costPrice)} × ${qty(i.stock)}', textDirection: TextDirection.ltr, textAlign: isRtl ? TextAlign.right : TextAlign.left),
                  trailing: Text('${qty(i.stock)} ${i.unit}', style: TextStyle(fontWeight: FontWeight.w800, color: i.stock <= (i.reorder ?? -1) ? kRed : kInk)),
                ),
            ]),
          ),
        ]),
      ),
    );
  }
}

/// What came in and went out in a period, from the papers on the device.
class SummaryReport extends StatefulWidget {
  const SummaryReport({super.key});

  @override
  State<SummaryReport> createState() => _SummaryReportState();
}

class _SummaryReportState extends State<SummaryReport> with Reloads {
  bool _month = true;
  final Map<String, Map<int, int>> _sums = {};

  @override
  Future<void> reload() async {
    final now = DateTime.now();
    final from = _month ? isoDate(DateTime(now.year, now.month, 1)) : isoDate(now.subtract(const Duration(days: 30)));
    final sums = <String, Map<int, int>>{};
    for (final p in await Store.i.papers(from: from, to: todayIso(), limit: 100000)) {
      if (p['cancelled'] == 1 || p['status'] == 'error') continue;
      final k = p['kind'] as String? ?? '';
      final m = sums.putIfAbsent(k, () => {});
      final c = p['currency_id'] as int? ?? 0;
      m[c] = (m[c] ?? 0) + (p['amount'] as int? ?? 0);
      if (k == 'exchange' && p['extra'] != null) {
        final profit = cents((jsonDecode(p['extra'] as String) as Map)['profit']?.toString());
        if (profit != null) {
          final pm = sums.putIfAbsent('exchange_profit', () => {});
          pm[Store.i.baseCurrencyId] = (pm[Store.i.baseCurrencyId] ?? 0) + profit;
        }
      }
    }
    if (mounted) {
      setState(() {
        _sums
          ..clear()
          ..addAll(sums);
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final rows = [
      ('money_in', tr('money_in')),
      ('money_out', tr('money_out')),
      if (s.isPro) ('sale', tr('sales_total')),
      if (s.isPro) ('purchase', tr('purchases_total')),
      ('expense', tr('expenses_total')),
      ('income', tr('income')),
      ('exchange', tr('exchange')),
      ('exchange_profit', tr('exchange_profit')),
    ];
    return Scaffold(
      appBar: AppBar(title: Text(tr('report_summary'))),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.all(16), children: [
          SegmentedButton<bool>(
            segments: [ButtonSegment(value: true, label: Text(tr('this_month'))), ButtonSegment(value: false, label: Text(tr('last_30')))],
            selected: {_month},
            showSelectedIcon: false,
            onSelectionChanged: (v) {
              setState(() => _month = v.first);
              reload();
            },
          ),
          const SizedBox(height: 12),
          Card(
            child: Column(children: [
              for (final r in rows)
                ListTile(
                  title: Text(r.$2, style: const TextStyle(fontWeight: FontWeight.w700)),
                  trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
                    if ((_sums[r.$1] ?? {}).isEmpty) const Text('0'),
                    for (final e in (_sums[r.$1] ?? {}).entries) Amount(e.value, s.code(e.key), colored: false),
                  ]),
                ),
            ]),
          ),
        ]),
      ),
    );
  }
}

// ------------------------------------------------------------------ conflicts

class ConflictsPage extends StatefulWidget {
  const ConflictsPage({super.key});

  @override
  State<ConflictsPage> createState() => _ConflictsPageState();
}

class _ConflictsPageState extends State<ConflictsPage> with Reloads {
  bool _busy = false;

  @override
  Future<void> reload() async {
    if (mounted) setState(() {});
  }

  String _show(Object? v) => v is bool ? (v ? tr('yes') : tr('no')) : (v?.toString() ?? '—');

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    return Scaffold(
      appBar: AppBar(title: Text(tr('conflicts'))),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Text(tr('conflicts_help'), style: const TextStyle(color: kMuted)),
          const SizedBox(height: 12),
          if (s.conflicts.isEmpty) EmptyState(tr('nothing_yet')),
          for (final c in s.conflicts)
            Padding(
              padding: const EdgeInsets.only(bottom: 12),
              child: Card(
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text((c['name'] ?? '') as String, style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800)),
                    Text([c['user'], c['device']].whereType<String>().join(' · '), style: const TextStyle(color: kMuted, fontSize: 12.5)),
                    const SizedBox(height: 10),
                    Table(columnWidths: const {0: FlexColumnWidth(1.2)}, children: [
                      TableRow(children: [const SizedBox(), Text(tr('in_books'), style: const TextStyle(color: kMuted)), Text(tr('from_device'), style: const TextStyle(color: kMuted))]),
                      for (final f in (c['fields'] as Map).entries)
                        TableRow(children: [
                          Padding(padding: const EdgeInsets.symmetric(vertical: 4), child: Text(hasString(f.key as String) ? tr(f.key as String) : f.key as String)),
                          Text(_show((f.value as Map)['server']), style: const TextStyle(fontWeight: FontWeight.w700)),
                          Text(_show((f.value as Map)['device']), style: const TextStyle(fontWeight: FontWeight.w700, color: kGreen)),
                        ]),
                    ]),
                    const SizedBox(height: 12),
                    if (s.isOwner)
                      Wrap(spacing: 8, runSpacing: 8, children: [
                        OutlinedButton(onPressed: _busy ? null : () => _choose(c['id'] as int, 'server'), child: Text(tr('keep_books'))),
                        FilledButton(onPressed: _busy ? null : () => _choose(c['id'] as int, 'device'), child: Text(tr('use_device'))),
                      ])
                    else
                      Text(tr('owner_chooses'), style: const TextStyle(color: kMuted)),
                  ]),
                ),
              ),
            ),
        ]),
      ),
    );
  }

  Future<void> _choose(int id, String choice) async {
    setState(() => _busy = true);
    try {
      await Store.i.resolveConflict(id, choice);
    } catch (e) {
      if (mounted) snack(context, tr('cannot_reach'), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }
}

// ------------------------------------------------------------------ settings

class SettingsPage extends StatefulWidget {
  const SettingsPage({super.key});

  @override
  State<SettingsPage> createState() => _SettingsPageState();
}

class _SettingsPageState extends State<SettingsPage> with Reloads {
  @override
  Future<void> reload() async {
    if (mounted) setState(() {});
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    return Scaffold(
      appBar: AppBar(title: Text(tr('settings'))),
      body: Narrow(
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(tr('language'), style: const TextStyle(fontWeight: FontWeight.w800)),
                const SizedBox(height: 8),
                SegmentedButton<String>(
                  segments: const [ButtonSegment(value: 'fa', label: Text('دری')), ButtonSegment(value: 'ps', label: Text('پښتو')), ButtonSegment(value: 'en', label: Text('English'))],
                  selected: {lang},
                  showSelectedIcon: false,
                  onSelectionChanged: (v) async {
                    await Db.setMeta('lang_chosen', '1');
                    await s.setLanguage(v.first);
                  },
                ),
                const SizedBox(height: 18),
                Text(tr('calendar'), style: const TextStyle(fontWeight: FontWeight.w800)),
                const SizedBox(height: 8),
                SegmentedButton<bool>(
                  segments: [ButtonSegment(value: true, label: Text(tr('shamsi'))), ButtonSegment(value: false, label: Text(tr('gregorian')))],
                  selected: {s.shamsi},
                  showSelectedIcon: false,
                  onSelectionChanged: (v) => s.setCalendar(v.first),
                ),
              ]),
            ),
          ),
          const SizedBox(height: 12),
          Card(
            child: Column(children: [
              ListTile(leading: const Icon(Icons.sync), title: Text(tr('sync_now')), subtitle: Text(tr('synced_ago', {'when': ago(s.lastSync)})), onTap: () => s.sync()),
              ListTile(leading: const Icon(Icons.open_in_new), title: Text(tr('open_website')), subtitle: Text(s.host ?? '', textDirection: TextDirection.ltr),
                  onTap: () => launchUrl(Uri.parse('https://${s.host}'), mode: LaunchMode.externalApplication)),
              ListTile(
                leading: const Icon(Icons.logout, color: kRed),
                title: Text(tr('sign_out'), style: const TextStyle(color: kRed)),
                onTap: () async {
                  if (s.waiting > 0 && !await confirm(context, tr('sign_out_wait'), ok: tr('sign_out_anyway'), danger: true)) return;
                  if (!context.mounted) return;
                  if (s.waiting == 0 && !await confirm(context, tr('sign_out_confirm'), ok: tr('sign_out'), danger: true)) return;
                  await s.signOut();
                  if (context.mounted) Navigator.of(context).popUntil((r) => r.isFirst);
                },
              ),
            ]),
          ),
          const SizedBox(height: 16),
          Padding(padding: const EdgeInsets.symmetric(horizontal: 8), child: Text(tr('help_offline'), style: const TextStyle(color: kMuted))),
          const SizedBox(height: 16),
          Text(tr('device_info', {'name': s.userName, 'business': s.businessName}), textAlign: TextAlign.center, style: const TextStyle(color: kMuted, fontSize: 12)),
          Text(tr('about', {'version': '2.0'}), textAlign: TextAlign.center, style: const TextStyle(color: kMuted, fontSize: 12)),
        ]),
      ),
    );
  }
}
