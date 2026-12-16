import 'package:flutter/material.dart';

import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'daybook.dart';
import 'more.dart';
import 'widgets.dart';

/// What the owner looks at first: the money in hand, who owes whom, and the latest papers.
class HomePage extends StatefulWidget {
  const HomePage({super.key, required this.onOpenTab});
  final ValueChanged<int> onOpenTab;

  @override
  State<HomePage> createState() => _HomePageState();
}

class _HomePageState extends State<HomePage> with Reloads {
  Map<int, int> _money = {};
  Map<int, int> _owed = {};
  Map<int, int> _owing = {};
  Map<int, int> _in = {};
  Map<int, int> _out = {};
  List<Map<String, Object?>> _recent = [];
  int _rejected = 0;

  @override
  Future<void> reload() async {
    final s = Store.i;
    final money = <int, int>{};
    for (final m in await s.moneyAccounts()) {
      money[m.currencyId] = (money[m.currencyId] ?? 0) + m.cents;
    }
    final owed = <int, int>{};
    final owing = <int, int>{};
    for (final p in await s.parties(groupType: 'party')) {
      for (final e in p.balances.entries) {
        if (e.value > 0) owed[e.key] = (owed[e.key] ?? 0) + e.value;
        if (e.value < 0) owing[e.key] = (owing[e.key] ?? 0) - e.value;
      }
    }
    final inToday = <int, int>{};
    final outToday = <int, int>{};
    for (final p in await s.papers(from: todayIso(), to: todayIso(), limit: 2000)) {
      if (p['cancelled'] == 1) continue;
      final c = p['currency_id'] as int? ?? 0;
      final a = p['amount'] as int? ?? 0;
      if (p['kind'] == 'money_in' || p['kind'] == 'income') inToday[c] = (inToday[c] ?? 0) + a;
      if (p['kind'] == 'money_out' || p['kind'] == 'expense') outToday[c] = (outToday[c] ?? 0) + a;
    }
    final recent = await s.papers(limit: 6);
    final rejected = (await s.rejected()).length;
    money.removeWhere((_, v) => v == 0);
    if (mounted) {
      setState(() {
        _money = money;
        _owed = owed;
        _owing = owing;
        _in = inToday;
        _out = outToday;
        _recent = recent;
        _rejected = rejected;
      });
    }
  }

  Widget _figures(String title, Map<int, int> values, IconData icon, Color color, {VoidCallback? onTap}) {
    final s = Store.i;
    return Card(
      child: InkWell(
        borderRadius: BorderRadius.circular(20),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              CircleAvatar(radius: 16, backgroundColor: color.withValues(alpha: .12), child: Icon(icon, size: 18, color: color)),
              const SizedBox(width: 8),
              Expanded(child: Text(title, style: const TextStyle(fontWeight: FontWeight.w700, color: kMuted, fontSize: 13))),
            ]),
            const SizedBox(height: 10),
            if (values.isEmpty) const Text('0', style: TextStyle(fontSize: 20, fontWeight: FontWeight.w800)),
            for (final e in values.entries)
              Padding(
                padding: const EdgeInsets.only(bottom: 2),
                child: FittedBox(
                  fit: BoxFit.scaleDown,
                  alignment: AlignmentDirectional.centerStart,
                  child: Amount(e.value, s.code(e.key), colored: false, style: TextStyle(fontSize: values.length > 2 ? 16 : 20, fontWeight: FontWeight.w800, color: color)),
                ),
              ),
          ]),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final wide = MediaQuery.sizeOf(context).width >= 700;
    final cards = [
      _figures(tr('money_held'), _money, Icons.account_balance_wallet_outlined, kGreen, onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const MoneyReport()))),
      _figures(tr('they_owe'), _owed, Icons.call_received, const Color(0xFF2B6CB0), onTap: () => widget.onOpenTab(1)),
      _figures(tr('you_owe'), _owing, Icons.call_made, kRed, onTap: () => widget.onOpenTab(1)),
    ];
    return Scaffold(
      body: SafeArea(
        child: RefreshIndicator(
          onRefresh: () => s.sync(),
          child: Narrow(
            width: 980,
            child: ListView(padding: const EdgeInsets.fromLTRB(16, 12, 16, 100), children: [
              Row(children: [
                Expanded(
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text(tr('hello', {'name': s.userName.split(' ').first}), style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800)),
                    Text(s.businessName, style: const TextStyle(color: kMuted)),
                  ]),
                ),
                const LanguageButton(),
                const SyncChip(),
              ]),
              if (_rejected > 0 || s.conflicts.isNotEmpty) ...[
                const SizedBox(height: 12),
                Material(
                  color: kRed.withValues(alpha: .08),
                  borderRadius: BorderRadius.circular(16),
                  child: ListTile(
                    leading: const Icon(Icons.error_outline, color: kRed),
                    title: Text(_rejected > 0 ? '${tr('rejected_title')} ($_rejected)' : tr('conflicts'), style: const TextStyle(color: kRed, fontWeight: FontWeight.w700)),
                    trailing: const Icon(Icons.chevron_right, color: kRed),
                    onTap: () => _rejected > 0 ? widget.onOpenTab(2) : Navigator.of(context).push(MaterialPageRoute(builder: (_) => const ConflictsPage())),
                  ),
                ),
              ],
              const SizedBox(height: 14),
              if (wide)
                Row(crossAxisAlignment: CrossAxisAlignment.start, children: [for (final c in cards) Expanded(child: Padding(padding: const EdgeInsets.symmetric(horizontal: 5), child: c))])
              else ...[
                cards[0],
                const SizedBox(height: 10),
                Row(crossAxisAlignment: CrossAxisAlignment.start, children: [Expanded(child: cards[1]), const SizedBox(width: 10), Expanded(child: cards[2])]),
              ],
              const SizedBox(height: 10),
              Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Expanded(child: _figures(tr('today_in'), _in, Icons.south_west, kGreen)),
                const SizedBox(width: 10),
                Expanded(child: _figures(tr('today_out'), _out, Icons.north_east, kRed)),
              ]),
              SectionTitle(tr('recent'), trailing: TextButton(onPressed: () => widget.onOpenTab(2), child: Text(tr('see_all')))),
              if (_recent.isEmpty)
                Card(child: EmptyState(tr('nothing_yet'), icon: Icons.receipt_long_outlined))
              else
                Card(
                  child: Column(children: [
                    for (var i = 0; i < _recent.length; i++) ...[if (i > 0) const Divider(indent: 72), PaperTile(_recent[i])],
                  ]),
                ),
            ]),
          ),
        ),
      ),
    );
  }
}
