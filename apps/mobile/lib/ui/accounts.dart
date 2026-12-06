import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:url_launcher/url_launcher.dart';

import '../core/db.dart';
import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'shell.dart';
import 'widgets.dart';

/// Customers, suppliers, cash boxes, banks and sarafs, with what each owes.
class AccountsPage extends StatefulWidget {
  const AccountsPage({super.key});

  @override
  State<AccountsPage> createState() => _AccountsPageState();
}

class _AccountsPageState extends State<AccountsPage> with Reloads {
  int? _group;
  String _search = '';
  List<Party> _rows = [];

  @override
  Future<void> reload() async {
    final s = Store.i;
    final rows = await s.parties(groupId: _group, search: _search);
    // a party the user may not see is not shown
    rows.removeWhere((p) {
      final g = s.group(p.groupId);
      return g == null || !(s.can('accounts', 'view') || s.can('group-${g.key}', 'view'));
    });
    if (mounted) setState(() => _rows = rows);
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final groups = s.groups.where((g) => g.isActive && (s.can('accounts', 'view') || s.can('group-${g.key}', 'view'))).toList();
    return Scaffold(
      appBar: AppBar(title: Text(tr('accounts')), actions: [
        if (groups.any(s.mayGroup))
          IconButton(tooltip: tr('new_account'), icon: const Icon(Icons.person_add_alt), onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => PartyForm(groupId: _group)))),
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
              Padding(padding: const EdgeInsets.symmetric(horizontal: 4), child: ChoiceChip(label: Text(tr('all')), selected: _group == null, onSelected: (_) {
                setState(() => _group = null);
                reload();
              })),
              for (final g in groups)
                Padding(padding: const EdgeInsets.symmetric(horizontal: 4), child: ChoiceChip(label: Text(g.name), selected: _group == g.id, onSelected: (_) {
                  setState(() => _group = _group == g.id ? null : g.id);
                  reload();
                })),
            ]),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () => s.sync(),
              child: _rows.isEmpty
                  ? ListView(children: [SizedBox(height: 320, child: EmptyState(_search.isEmpty ? tr('no_accounts') : tr('nothing_yet'), icon: Icons.people_outline))])
                  : ListView.separated(
                      padding: const EdgeInsets.only(bottom: 96),
                      itemCount: _rows.length,
                      separatorBuilder: (_, i) => const Divider(indent: 72),
                      itemBuilder: (_, i) {
                        final p = _rows[i];
                        final g = s.group(p.groupId);
                        return ListTile(
                          onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => PartyPage(partyKey: p.key))),
                          leading: CircleAvatar(backgroundColor: kGreenSoft, foregroundColor: kGreen, child: Text(p.name.isEmpty ? '?' : p.name.characters.first, style: const TextStyle(fontWeight: FontWeight.w800))),
                          title: Text(p.name, style: const TextStyle(fontWeight: FontWeight.w700)),
                          subtitle: Wrap(spacing: 6, crossAxisAlignment: WrapCrossAlignment.center, children: [
                            Text([g?.name ?? '', if (p.phone.isNotEmpty) ltr(p.phone)].join(' · '), style: const TextStyle(fontSize: 12.5, color: kMuted)),
                            if (p.isLocal) const StatusBadge('pending'),
                          ]),
                          trailing: Balances(p.balances, money: g?.isMoney == true, compact: true),
                        );
                      },
                    ),
            ),
          ),
        ]),
      ),
    );
  }
}

/// One account: its balances, its statement in each currency, and what can be recorded with it.
class PartyPage extends StatefulWidget {
  const PartyPage({super.key, required this.partyKey});
  final String partyKey;

  @override
  State<PartyPage> createState() => _PartyPageState();
}

class _PartyPageState extends State<PartyPage> with Reloads {
  Party? _p;
  String _key = '';
  List<(int currencyId, int? accountId)> _tabs = [];
  int _tab = 0;
  List<StatementLine> _lines = [];

  @override
  void initState() {
    _key = widget.partyKey;
    super.initState();
  }

  @override
  Future<void> reload() async {
    final s = Store.i;
    var p = await s.party(_key);
    // a customer made here got its number from the server meanwhile
    if (p == null && _key.startsWith('l:')) {
      final key = await s.refKey({'op': _key.substring(2)}, 'party');
      if (key != _key) {
        _key = key;
        p = await s.party(_key);
      }
    }
    if (p == null) return;
    final g = s.group(p.groupId);
    final tabs = <(int, int?)>[];
    if (g?.isMoney == true && p.id != null) {
      for (final a in await Db.db.query('accounts', where: 'party_id = ? AND is_active = 1', whereArgs: [p.id], orderBy: 'currency_id')) {
        tabs.add((a['currency_id'] as int, a['id'] as int));
      }
    } else {
      final ids = {...p.balances.keys};
      if (p.id != null) {
        for (final a in await Db.db.query('accounts', columns: ['currency_id'], where: 'party_id = ?', whereArgs: [p.id])) {
          ids.add(a['currency_id'] as int);
        }
      }
      if (ids.isEmpty) ids.add(s.baseCurrencyId);
      for (final c in s.currencies) {
        if (ids.contains(c.id)) tabs.add((c.id, null));
      }
    }
    if (_tab >= tabs.length) _tab = 0;
    final lines = tabs.isEmpty ? <StatementLine>[] : await s.statement(p, tabs[_tab].$1, accountId: tabs[_tab].$2);
    if (mounted) {
      setState(() {
        _p = p;
        _tabs = tabs;
        _lines = lines;
      });
    }
  }

  String _statementText(Party p) {
    final s = Store.i;
    final code = _tabs.isEmpty ? '' : s.code(_tabs[_tab].$1);
    final b = StringBuffer(tr('statement_text', {'name': p.name, 'business': s.businessName}))..writeln()..writeln();
    for (final l in _lines) {
      b.writeln('${l.date.isEmpty ? '' : s.date(l.date)}  ${l.memo}  ${l.debit > 0 ? '+${money(l.debit)}' : (l.credit > 0 ? '-${money(l.credit)}' : '')}  = ${money(l.balance)} $code');
    }
    return b.toString();
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final p = _p;
    if (p == null) return Scaffold(appBar: AppBar(), body: const Center(child: CircularProgressIndicator()));
    final g = s.group(p.groupId);
    final isMoney = g?.isMoney == true;
    return Scaffold(
      appBar: AppBar(title: Text(p.name), actions: [
        if (p.phone.isNotEmpty) IconButton(tooltip: tr('call'), icon: const Icon(Icons.call_outlined), onPressed: () => launchUrl(Uri(scheme: 'tel', path: p.phone))),
        IconButton(
          tooltip: tr('share'),
          icon: const Icon(Icons.copy_all_outlined),
          onPressed: () {
            Clipboard.setData(ClipboardData(text: _statementText(p)));
            snack(context, tr('saved'));
          },
        ),
        if (g != null && s.mayGroup(g) && !p.isSystem)
          IconButton(tooltip: tr('edit'), icon: const Icon(Icons.edit_outlined), onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => PartyForm(party: p)))),
      ]),
      floatingActionButton: isMoney || !s.can('transactions')
          ? null
          : FloatingActionButton.extended(
              onPressed: () => showRecordSheet(context, partyKey: p.key),
              backgroundColor: kGreen,
              foregroundColor: Colors.white,
              icon: const Icon(Icons.add),
              label: Text(tr('quick'), style: const TextStyle(fontWeight: FontWeight.w800)),
            ),
      body: Narrow(
        child: RefreshIndicator(
          onRefresh: () => s.sync(),
          child: ListView(padding: const EdgeInsets.fromLTRB(16, 4, 16, 100), children: [
            Card(
              child: Padding(
                padding: const EdgeInsets.all(18),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Row(children: [
                    Expanded(child: Text([g?.name ?? '', if (p.phone.isNotEmpty) ltr(p.phone)].join(' · '), style: const TextStyle(color: kMuted))),
                    if (p.isLocal) const StatusBadge('pending'),
                    if (!p.isActive) Text(tr('switched_off'), style: const TextStyle(color: kRed)),
                  ]),
                  const SizedBox(height: 10),
                  if (p.balances.isEmpty && !isMoney) Text(tr('settled'), style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800, color: kMuted)),
                  for (final e in p.balances.entries)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 4),
                      child: Row(children: [
                        Amount(e.value, s.code(e.key), colored: !isMoney, style: const TextStyle(fontSize: 24, fontWeight: FontWeight.w800)),
                        const SizedBox(width: 10),
                        if (!isMoney) Text(e.value > 0 ? tr('owes_you') : tr('you_owe_him'), style: TextStyle(color: e.value > 0 ? kGreen : kRed, fontWeight: FontWeight.w700)),
                      ]),
                    ),
                  if (p.address.isNotEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(p.address, style: const TextStyle(color: kMuted))),
                ]),
              ),
            ),
            SectionTitle(tr('statement')),
            if (_tabs.length > 1)
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: SegmentedButton<int>(
                  segments: [for (var i = 0; i < _tabs.length; i++) ButtonSegment(value: i, label: Text(s.code(_tabs[i].$1)))],
                  selected: {_tab},
                  showSelectedIcon: false,
                  onSelectionChanged: (v) {
                    setState(() => _tab = v.first);
                    reload();
                  },
                ),
              ),
            Card(
              child: Column(children: [
                for (final l in _lines.reversed)
                  ListTile(
                    dense: true,
                    title: Text(l.memo.isEmpty ? (l.number ?? '') : l.memo, maxLines: 2, overflow: TextOverflow.ellipsis, style: TextStyle(fontWeight: l.date.isEmpty ? FontWeight.w800 : FontWeight.w600)),
                    subtitle: l.date.isEmpty
                        ? null
                        : Wrap(spacing: 6, children: [
                            Text([s.date(l.date), if (l.number != null) l.number!].join(' · ')),
                            if (l.pending) const StatusBadge('pending'),
                          ]),
                    trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
                      if (l.debit > 0) Text('+${money(l.debit)}', textDirection: TextDirection.ltr, style: const TextStyle(color: kGreen, fontWeight: FontWeight.w700)),
                      if (l.credit > 0) Text('-${money(l.credit)}', textDirection: TextDirection.ltr, style: const TextStyle(color: kRed, fontWeight: FontWeight.w700)),
                      Text(money(l.balance), textDirection: TextDirection.ltr, style: const TextStyle(color: kMuted, fontSize: 12)),
                    ]),
                  ),
              ]),
            ),
            Padding(padding: const EdgeInsets.all(8), child: Text(tr('only_recent'), style: const TextStyle(color: kMuted, fontSize: 12))),
          ]),
        ),
      ),
    );
  }
}

/// A new account, or a change to one.
class PartyForm extends StatefulWidget {
  const PartyForm({super.key, this.party, this.groupId, this.onSaved});
  final Party? party;
  final int? groupId;
  final ValueChanged<String>? onSaved;

  @override
  State<PartyForm> createState() => _PartyFormState();
}

class _PartyFormState extends State<PartyForm> {
  final _form = GlobalKey<FormState>();
  late final _name = TextEditingController(text: widget.party?.name);
  late final _phone = TextEditingController(text: widget.party?.phone);
  late final _address = TextEditingController(text: widget.party?.address);
  late final _notes = TextEditingController(text: widget.party?.notes);
  late final _limit = TextEditingController(text: widget.party?.creditLimit == null ? '' : money(cents(widget.party!.creditLimit) ?? 0).replaceAll(',', ''));
  late int? _group = widget.party?.groupId ?? widget.groupId;
  late bool _active = widget.party?.isActive ?? true;

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final groups = s.groups.where((g) => g.isActive && s.mayGroup(g) && (widget.party != null || !g.isMoney || s.can('accounts'))).toList();
    _group ??= groups.where((g) => !g.isMoney).firstOrNull?.id ?? groups.firstOrNull?.id;
    return FormPage(
      title: widget.party == null ? tr('new_account') : widget.party!.name,
      formKey: _form,
      onSave: () async {
        if (!_form.currentState!.validate()) return;
        final values = <String, Object?>{
          'name': _name.text.trim(),
          'phone': latinDigits(_phone.text.trim()).isEmpty ? null : latinDigits(_phone.text.trim()),
          'address': _address.text.trim().isEmpty ? null : _address.text.trim(),
          'notes': _notes.text.trim().isEmpty ? null : _notes.text.trim(),
          'credit_limit': _limit.text.trim().isEmpty ? null : plainMoney(cents(_limit.text) ?? 0),
          'group': _group,
          if (widget.party != null) 'is_active': _active,
        };
        final key = await s.saveParty(widget.party, values);
        if (!context.mounted) return;
        snack(context, tr('saved_offline'));
        Navigator.pop(context);
        widget.onSaved?.call(key);
      },
      children: [
        TextFormField(controller: _name, autofocus: widget.party == null, textCapitalization: TextCapitalization.words, decoration: InputDecoration(labelText: tr('name')),
            validator: (v) => (v ?? '').trim().isEmpty ? tr('required') : null),
        TextFormField(controller: _phone, keyboardType: TextInputType.phone, textDirection: TextDirection.ltr, decoration: InputDecoration(labelText: tr('phone'), prefixIcon: const Icon(Icons.phone_outlined))),
        DropdownButtonFormField<int>(
          initialValue: _group,
          decoration: InputDecoration(labelText: tr('group')),
          items: [for (final g in groups) DropdownMenuItem(value: g.id, child: Text(g.name))],
          onChanged: (v) => setState(() => _group = v),
          validator: (v) => v == null ? tr('required') : null,
        ),
        TextFormField(controller: _address, decoration: InputDecoration(labelText: tr('address'))),
        if (s.group(_group ?? 0)?.isMoney != true) AmountField(controller: _limit, label: tr('credit_limit'), validator: (_) => null),
        TextFormField(controller: _notes, maxLines: 3, decoration: InputDecoration(labelText: tr('notes'))),
        if (widget.party != null) SwitchListTile(value: _active, onChanged: (v) => setState(() => _active = v), title: Text(tr('in_use')), contentPadding: EdgeInsets.zero),
      ],
    );
  }
}
