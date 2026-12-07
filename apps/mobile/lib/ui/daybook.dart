import 'dart:convert';

import 'package:flutter/material.dart';

import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'widgets.dart';

const kindIcons = {
  'money_in': Icons.south_west,
  'money_out': Icons.north_east,
  'transfer': Icons.swap_horiz,
  'exchange': Icons.currency_exchange,
  'income': Icons.savings_outlined,
  'expense': Icons.receipt_outlined,
  'sale': Icons.shopping_bag_outlined,
  'purchase': Icons.local_shipping_outlined,
  'sale_return': Icons.assignment_return_outlined,
  'purchase_return': Icons.assignment_returned_outlined,
};

Color kindColor(String? kind) => switch (kind) {
      'money_in' || 'income' || 'sale' || 'purchase_return' => kGreen,
      'money_out' || 'expense' || 'purchase' || 'sale_return' => kRed,
      _ => const Color(0xFF2C7A7B),
    };

/// One paper in a list: what, with whom, how much, and whether it reached the server.
class PaperTile extends StatefulWidget {
  const PaperTile(this.paper, {super.key, this.showDate = true});
  final Map<String, Object?> paper;
  final bool showDate;

  @override
  State<PaperTile> createState() => _PaperTileState();
}

class _PaperTileState extends State<PaperTile> {
  String _who = '';

  @override
  void initState() {
    super.initState();
    _name();
  }

  @override
  void didUpdateWidget(PaperTile old) {
    super.didUpdateWidget(old);
    if (old.paper['key'] != widget.paper['key'] || old.paper['party_key'] != widget.paper['party_key']) _name();
  }

  Future<void> _name() async {
    final p = widget.paper;
    final s = Store.i;
    String who;
    if (p['party_key'] != null) {
      who = await s.partyName(p['party_key'] as String?);
    } else if (p['kind'] == 'expense' || p['kind'] == 'income') {
      final extra = p['extra'] == null ? {} : jsonDecode(p['extra'] as String) as Map;
      who = s.categories.where((c) => c.id == extra['category_id']).firstOrNull?.label ?? await s.accountName(p['account_id'] as int?);
    } else if (p['kind'] == 'transfer' || p['kind'] == 'exchange') {
      who = '${await s.accountName(p['account_id'] as int?)} → ${await s.accountName(p['other_account_id'] as int?)}';
    } else if (['sale', 'purchase', 'sale_return', 'purchase_return'].contains(p['kind'])) {
      who = tr('cash_customer');
    } else {
      who = '';
    }
    if (mounted) setState(() => _who = who);
  }

  @override
  Widget build(BuildContext context) {
    final p = widget.paper;
    final s = Store.i;
    final kind = p['kind'] as String?;
    final cancelled = p['cancelled'] == 1;
    final status = p['status'] as String?;
    final subtitle = [
      tr(kind ?? 'paper'),
      if (p['number'] != null) p['number'] as String,
      if (widget.showDate) s.date(p['date'] as String?),
    ].join(' · ');
    return ListTile(
      onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => PaperPage(paperKey: p['key'] as String))),
      leading: CircleAvatar(backgroundColor: kindColor(kind).withValues(alpha: .1), foregroundColor: kindColor(kind), child: Icon(kindIcons[kind] ?? Icons.description_outlined, size: 20)),
      title: Text(_who.isEmpty ? tr(kind ?? 'paper') : _who, maxLines: 1, overflow: TextOverflow.ellipsis,
          style: TextStyle(fontWeight: FontWeight.w700, decoration: cancelled ? TextDecoration.lineThrough : null, color: cancelled ? kMuted : kInk)),
      subtitle: Wrap(spacing: 6, crossAxisAlignment: WrapCrossAlignment.center, children: [
        Text(subtitle, style: const TextStyle(fontSize: 12.5, color: kMuted)),
        if (cancelled || (status != null && status != 'synced')) StatusBadge(status, cancelled: cancelled),
      ]),
      trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
        Amount(p['amount'] as int? ?? 0, s.code(p['currency_id'] as int?), colored: false,
            style: TextStyle(fontWeight: FontWeight.w800, fontSize: 15, decoration: cancelled ? TextDecoration.lineThrough : null)),
        if (kind == 'exchange' && p['other_amount'] != null) Amount(p['other_amount'] as int, s.code(p['other_currency_id'] as int?), colored: false, style: const TextStyle(fontSize: 12, color: kMuted)),
      ]),
    );
  }
}

/// The day book: every paper, newest first, those still waiting to be sent on top.
class DaybookPage extends StatefulWidget {
  const DaybookPage({super.key});

  @override
  State<DaybookPage> createState() => _DaybookPageState();
}

class _DaybookPageState extends State<DaybookPage> with Reloads {
  String? _day;
  String? _kind;
  String _search = '';
  List<Map<String, Object?>> _rows = [];

  @override
  Future<void> reload() async {
    final rows = await Store.i.papers(from: _day, to: _day, kind: _kind, search: _search);
    if (mounted) setState(() => _rows = rows);
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final kinds = ['money_in', 'money_out', 'exchange', 'transfer', 'expense', 'income', if (s.isPro) ...['sale', 'purchase']];
    // the papers grouped by day
    final groups = <String, List<Map<String, Object?>>>{};
    for (final r in _rows) {
      final k = (r['key'] as String).startsWith('op:') && r['status'] != 'synced' ? '~pending' : (r['date'] as String? ?? '');
      groups.putIfAbsent(k, () => []).add(r);
    }
    return Scaffold(
      appBar: AppBar(title: Text(tr('daybook')), actions: [
        IconButton(
          tooltip: tr('date'),
          icon: Icon(_day == null ? Icons.event_outlined : Icons.event_available, color: _day == null ? null : kGreen),
          onPressed: () async {
            final now = DateTime.now();
            final d = await showDatePicker(context: context, initialDate: _day == null ? now : parseIso(_day!), firstDate: DateTime(now.year - 2), lastDate: now);
            setState(() => _day = d == null ? null : isoDate(d));
            reload();
          },
        ),
        const Padding(padding: EdgeInsetsDirectional.only(end: 12), child: SyncChip()),
      ]),
      body: Narrow(
        child: Column(children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 4, 16, 8),
            child: TextField(decoration: InputDecoration(hintText: tr('search'), prefixIcon: const Icon(Icons.search), isDense: true), onChanged: (v) {
              _search = v;
              reload();
            }),
          ),
          SizedBox(
            height: 44,
            child: ListView(scrollDirection: Axis.horizontal, padding: const EdgeInsets.symmetric(horizontal: 12), children: [
              if (_day != null)
                Padding(padding: const EdgeInsets.symmetric(horizontal: 4), child: InputChip(label: Text(s.date(_day)), onDeleted: () {
                  setState(() => _day = null);
                  reload();
                })),
              Padding(padding: const EdgeInsets.symmetric(horizontal: 4), child: ChoiceChip(label: Text(tr('all')), selected: _kind == null, onSelected: (_) {
                setState(() => _kind = null);
                reload();
              })),
              for (final k in kinds)
                Padding(padding: const EdgeInsets.symmetric(horizontal: 4), child: ChoiceChip(label: Text(tr(k)), selected: _kind == k, onSelected: (_) {
                  setState(() => _kind = _kind == k ? null : k);
                  reload();
                })),
            ]),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () => s.sync(),
              child: _rows.isEmpty
                  ? ListView(children: [SizedBox(height: 300, child: EmptyState(tr('nothing_yet'), icon: Icons.receipt_long_outlined))])
                  : ListView(padding: const EdgeInsets.only(bottom: 96), children: [
                      for (final g in groups.entries) ...[
                        Padding(
                          padding: const EdgeInsets.fromLTRB(20, 14, 20, 4),
                          child: Text(g.key == '~pending' ? tr('pending_section') : (g.key == todayIso() ? '${tr('today')} · ${s.date(g.key)}' : s.date(g.key)),
                              style: TextStyle(fontWeight: FontWeight.w800, color: g.key == '~pending' ? const Color(0xFFB7791F) : kMuted, fontSize: 13)),
                        ),
                        Card(
                          margin: const EdgeInsets.symmetric(horizontal: 12),
                          child: Column(children: [
                            for (var i = 0; i < g.value.length; i++) ...[
                              if (i > 0) const Divider(indent: 72),
                              PaperTile(g.value[i], showDate: g.key == '~pending'),
                            ],
                          ]),
                        ),
                      ],
                    ]),
            ),
          ),
        ]),
      ),
    );
  }
}

/// One paper in full, with its state, and cancelling it.
class PaperPage extends StatefulWidget {
  const PaperPage({super.key, required this.paperKey});
  final String paperKey;

  @override
  State<PaperPage> createState() => _PaperPageState();
}

class _PaperPageState extends State<PaperPage> with Reloads {
  Map<String, Object?>? _p;
  final _names = <String, String>{};

  @override
  Future<void> reload() async {
    final s = Store.i;
    var p = await s.paper(widget.paperKey);
    // a paper from the outbox that reached the server lives on under its server key
    if (p == null && widget.paperKey.startsWith('op:')) {
      final rows = await s.papers(limit: 1000);
      p = rows.where((r) => r['op'] == widget.paperKey.substring(3)).firstOrNull;
    }
    if (p == null) {
      if (mounted) setState(() => _p = null);
      return;
    }
    _names['party'] = await s.partyName(p['party_key'] as String?);
    _names['account'] = await s.accountName(p['account_id'] as int?);
    _names['other'] = await s.accountName(p['other_account_id'] as int?);
    final extra = p['extra'] == null ? <String, dynamic>{} : jsonDecode(p['extra'] as String) as Map<String, dynamic>;
    for (final l in (extra['lines'] as List? ?? [])) {
      final k = l['item_key'] as String? ?? 's:${l['item_id']}';
      _names[k] = (await s.item(k))?.name ?? (l['description'] as String? ?? '');
    }
    if (mounted) setState(() => _p = p);
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final p = _p;
    if (p == null) return Scaffold(appBar: AppBar(), body: EmptyState(tr('nothing_yet')));
    final kind = p['kind'] as String? ?? '';
    final cancelled = p['cancelled'] == 1;
    final status = p['status'] as String?;
    final extra = p['extra'] == null ? <String, dynamic>{} : jsonDecode(p['extra'] as String) as Map<String, dynamic>;
    final code = s.code(p['currency_id'] as int?);
    final canCancel = !cancelled && status != 'cancel_pending' && (kind == 'expense' ? s.can('expenses') : s.can('transactions'));
    Widget row(String label, String? value, {Widget? child}) => (value == null || value.isEmpty) && child == null
        ? const SizedBox.shrink()
        : Padding(
            padding: const EdgeInsets.symmetric(vertical: 8),
            child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              SizedBox(width: 130, child: Text(label, style: const TextStyle(color: kMuted))),
              Expanded(child: child ?? Text(value!, style: const TextStyle(fontWeight: FontWeight.w600))),
            ]),
          );
    return Scaffold(
      appBar: AppBar(title: Text(tr(kind))),
      body: Narrow(
        width: 640,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Card(
            child: Padding(
              padding: const EdgeInsets.all(20),
              child: Column(children: [
                CircleAvatar(radius: 28, backgroundColor: kindColor(kind).withValues(alpha: .1), foregroundColor: kindColor(kind), child: Icon(kindIcons[kind] ?? Icons.description_outlined)),
                const SizedBox(height: 10),
                Amount(p['amount'] as int? ?? 0, code, colored: false, style: TextStyle(fontSize: 30, fontWeight: FontWeight.w800, decoration: cancelled ? TextDecoration.lineThrough : null)),
                if (kind == 'exchange' && p['other_amount'] != null) ...[
                  const Icon(Icons.arrow_downward, color: kMuted),
                  Amount(p['other_amount'] as int, s.code(p['other_currency_id'] as int?), colored: false, style: const TextStyle(fontSize: 24, fontWeight: FontWeight.w800)),
                ],
                const SizedBox(height: 8),
                StatusBadge(status == 'synced' ? null : status, cancelled: cancelled),
              ]),
            ),
          ),
          if (status == 'error' || status == 'conflict') ...[
            const SizedBox(height: 12),
            Container(
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(color: kRed.withValues(alpha: .07), borderRadius: BorderRadius.circular(16)),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(status == 'error' ? tr('rejected_title') : tr('status_conflict'), style: const TextStyle(fontWeight: FontWeight.w800, color: kRed)),
                if (p['message'] != null) Padding(padding: const EdgeInsets.only(top: 4), child: Text(p['message'] as String)),
                if (status == 'error') ...[
                  const SizedBox(height: 6),
                  Text(tr('rejected_help'), style: const TextStyle(color: kMuted, fontSize: 13)),
                  const SizedBox(height: 8),
                  Wrap(spacing: 8, children: [
                    OutlinedButton.icon(
                        onPressed: () => s.blockReason != null ? snack(context, s.blockReason!, error: true) : s.retry(widget.paperKey.substring(3)),
                        icon: const Icon(Icons.refresh),
                        label: Text(tr('retry'))),
                    OutlinedButton.icon(
                      onPressed: () async {
                        await s.cancelPaper(p, '');
                        if (context.mounted) Navigator.pop(context);
                      },
                      icon: const Icon(Icons.delete_outline),
                      label: Text(tr('remove')),
                    ),
                  ]),
                ],
              ]),
            ),
          ],
          const SizedBox(height: 12),
          Card(
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
              child: Column(children: [
                row(tr('number'), p['number'] as String?),
                row(tr('date'), s.date(p['date'] as String?)),
                row(tr('party'), _names['party']),
                row(kind == 'money_in' || kind == 'income' ? tr('received_into') : (kind == 'transfer' || kind == 'exchange' ? tr('from') : tr('paid_from')), _names['account']),
                row(tr('to'), _names['other']),
                if ((p['fee'] as int? ?? 0) > 0) row(tr('fee'), '${money(p['fee'] as int)} $code'),
                if (extra['due'] != null) row(tr('due'), s.date(extra['due'] as String?)),
                row(tr('note'), p['note'] as String?),
                row('', p['by_name'] == null ? null : tr('by', {'name': p['by_name']})),
              ]),
            ),
          ),
          if ((extra['lines'] as List?)?.isNotEmpty == true) ...[
            SectionTitle(tr('lines')),
            Card(
              child: Column(children: [
                for (final l in extra['lines'] as List)
                  ListTile(
                    title: Text(_names[l['item_key'] as String? ?? 's:${l['item_id']}'] ?? ''),
                    subtitle: Text('${qty(thousandths(l['qty']?.toString()) ?? 0)} × ${money(cents(l['price']?.toString()) ?? 0)}', textDirection: TextDirection.ltr, textAlign: isRtl ? TextAlign.right : TextAlign.left),
                    trailing: Text(money(cents(l['amount']?.toString()) ?? 0), style: const TextStyle(fontWeight: FontWeight.w700)),
                  ),
                const Divider(),
                if ((cents(extra['discount']?.toString()) ?? 0) > 0) ListTile(dense: true, title: Text(tr('discount')), trailing: Text(money(cents(extra['discount'].toString()) ?? 0))),
                ListTile(dense: true, title: Text(tr('paid_now')), trailing: Text(money(cents(extra['paid']?.toString()) ?? 0))),
                ListTile(title: Text(tr('total'), style: const TextStyle(fontWeight: FontWeight.w800)), trailing: Amount(p['amount'] as int? ?? 0, code, colored: false)),
              ]),
            ),
          ],
          const SizedBox(height: 20),
          if (canCancel && status != 'error')
            OutlinedButton.icon(
              style: OutlinedButton.styleFrom(foregroundColor: kRed),
              icon: const Icon(Icons.block),
              label: Text(widget.paperKey.startsWith('op:') && status == 'pending' ? tr('remove_pending') : tr('cancel_paper')),
              onPressed: () async {
                if (s.blockReason != null && !(widget.paperKey.startsWith('op:') && status == 'pending')) {
                  snack(context, s.blockReason!, error: true);
                  return;
                }
                final reason = TextEditingController();
                final ok = await showDialog<bool>(
                  context: context,
                  builder: (c) => AlertDialog(
                    title: Text(tr('cancel_paper')),
                    content: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text(tr('cancel_confirm')),
                      const SizedBox(height: 12),
                      TextField(controller: reason, decoration: InputDecoration(labelText: tr('cancel_reason'))),
                    ]),
                    actions: [
                      TextButton(onPressed: () => Navigator.pop(c, false), child: Text(tr('back'))),
                      FilledButton(style: FilledButton.styleFrom(backgroundColor: kRed), onPressed: () => Navigator.pop(c, true), child: Text(tr('cancel_paper'))),
                    ],
                  ),
                );
                if (ok == true) {
                  await s.cancelPaper(p, reason.text.trim());
                  if (context.mounted) Navigator.pop(context);
                }
              },
            ),
        ]),
      ),
    );
  }
}
