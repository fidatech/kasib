import 'package:flutter/material.dart';

import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'accounts.dart';
import 'widgets.dart';

/// Shared by the forms: the cash box in the base currency comes first.
Future<MoneyAccount?> defaultMoney({int? currencyId}) async {
  final list = await Store.i.moneyAccounts(currencyId: currencyId);
  return list.where((m) => m.currencyId == (currencyId ?? Store.i.baseCurrencyId) && m.groupKey == 'cash').firstOrNull ??
      list.where((m) => m.currencyId == (currencyId ?? Store.i.baseCurrencyId)).firstOrNull ??
      list.firstOrNull;
}

String? checkDate(String date) => date.compareTo(todayIso()) > 0 ? tr('future_date') : null;

/// Money in from a party, or money out to one.
class MoneyForm extends StatefulWidget {
  const MoneyForm({super.key, required this.kind, this.partyKey});
  final String kind;
  final String? partyKey;

  @override
  State<MoneyForm> createState() => _MoneyFormState();
}

class _MoneyFormState extends State<MoneyForm> {
  final _form = GlobalKey<FormState>();
  final _amount = TextEditingController();
  final _note = TextEditingController();
  Party? _party;
  MoneyAccount? _money;
  String _date = todayIso();
  String? _due;
  bool _tried = false;
  bool _saving = false;

  @override
  void initState() {
    super.initState();
    defaultMoney().then((m) => setState(() => _money = m));
    if (widget.partyKey != null) Store.i.party(widget.partyKey!).then((p) => setState(() => _party = p));
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final into = widget.kind == 'money_in';
    final code = s.code(_money?.currencyId);
    final now = _party?.balances[_money?.currencyId];
    return FormPage(
      title: tr(widget.kind),
      formKey: _form,
      saving: _saving,
      onSave: () async {
        setState(() => _tried = true);
        if (!_form.currentState!.validate() || _party == null || _money == null) return;
        setState(() => _saving = true);
        await s.recordMoney(widget.kind, _party!.key, _money!, cents(_amount.text)!, _date, _note.text.trim(), due: into ? _due : null);
        if (!context.mounted) return;
        snack(context, tr('saved_offline'));
        Navigator.pop(context);
      },
      children: [
        PickField(
          label: tr('party'),
          icon: Icons.person_outline,
          value: _party?.name,
          error: _tried && _party == null ? tr('required') : null,
          trailing: _party == null ? null : Balances(_party!.balances, compact: true),
          onTap: () async {
            final p = await pickParty(context, footer: s.groups.any((g) => !g.isMoney && s.mayGroup(g))
                ? Padding(
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
                    child: OutlinedButton.icon(
                      icon: const Icon(Icons.person_add_alt),
                      label: Text(tr('new_account')),
                      onPressed: () {
                        Navigator.pop(context);
                        Navigator.of(context).push(MaterialPageRoute(builder: (_) => PartyForm(onSaved: (key) async {
                          final np = await s.party(key);
                          if (mounted) setState(() => _party = np);
                        })));
                      },
                    ),
                  )
                : null);
            if (p != null) setState(() => _party = p);
          },
        ),
        AmountField(controller: _amount, label: tr('amount'), suffix: code, autofocus: widget.partyKey != null),
        PickField(
          label: into ? tr('received_into') : tr('paid_from'),
          icon: Icons.account_balance_wallet_outlined,
          value: _money == null ? null : '${_money!.name} · ${s.code(_money!.currencyId)}',
          error: _tried && _money == null ? tr('required') : null,
          onTap: () async {
            final m = await pickMoney(context);
            if (m != null) setState(() => _money = m);
          },
        ),
        if (now != null) Text(tr('balance_now', {'value': '${money(now.abs())} $code ${now > 0 ? tr('owes_you') : tr('you_owe_him')}'}), style: const TextStyle(color: kMuted)),
        DateField(value: _date, onChanged: (v) => setState(() => _date = v)),
        if (into)
          PickField(
            label: tr('due'),
            icon: Icons.event_repeat_outlined,
            value: _due == null ? '' : s.date(_due),
            onTap: () async {
              final now = DateTime.now();
              final d = await showDatePicker(context: context, initialDate: now, firstDate: now.subtract(const Duration(days: 1)), lastDate: DateTime(now.year + 5));
              setState(() => _due = d == null ? null : isoDate(d));
            },
          ),
        TextFormField(controller: _note, maxLines: 2, decoration: InputDecoration(labelText: tr('note'))),
      ],
    );
  }
}

/// Money moved between two boxes, banks or sarafs of the same currency.
class TransferForm extends StatefulWidget {
  const TransferForm({super.key});

  @override
  State<TransferForm> createState() => _TransferFormState();
}

class _TransferFormState extends State<TransferForm> {
  final _form = GlobalKey<FormState>();
  final _amount = TextEditingController();
  final _fee = TextEditingController();
  final _note = TextEditingController();
  MoneyAccount? _from;
  MoneyAccount? _to;
  String _date = todayIso();
  String? _error;
  bool _saving = false;

  @override
  void initState() {
    super.initState();
    defaultMoney().then((m) => setState(() => _from = m));
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final code = s.code(_from?.currencyId);
    return FormPage(
      title: tr('transfer'),
      formKey: _form,
      saving: _saving,
      onSave: () async {
        setState(() => _error = (_from == null || _to == null || _from!.accountId == _to!.accountId || _from!.currencyId != _to!.currencyId) ? tr('same_box') : null);
        if (!_form.currentState!.validate() || _error != null) return;
        setState(() => _saving = true);
        await s.recordTransfer(_from!, _to!, cents(_amount.text)!, cents(_fee.text) ?? 0, _date, _note.text.trim());
        if (!context.mounted) return;
        snack(context, tr('saved_offline'));
        Navigator.pop(context);
      },
      children: [
        PickField(label: tr('from'), icon: Icons.logout, value: _from == null ? null : '${_from!.name} · $code', onTap: () async {
          final m = await pickMoney(context);
          if (m != null) setState(() => _from = m);
        }),
        PickField(label: tr('to'), icon: Icons.login, value: _to == null ? null : '${_to!.name} · ${s.code(_to!.currencyId)}', error: _error, onTap: () async {
          final m = await pickMoney(context, currencyId: _from?.currencyId, except: _from?.accountId);
          if (m != null) setState(() => _to = m);
        }),
        AmountField(controller: _amount, label: tr('amount'), suffix: code),
        AmountField(controller: _fee, label: tr('fee'), suffix: code, validator: (_) => null),
        DateField(value: _date, onChanged: (v) => setState(() => _date = v)),
        TextFormField(controller: _note, decoration: InputDecoration(labelText: tr('note'))),
      ],
    );
  }
}

/// One currency given, another received; the rate of the business is offered.
class ExchangeForm extends StatefulWidget {
  const ExchangeForm({super.key});

  @override
  State<ExchangeForm> createState() => _ExchangeFormState();
}

class _ExchangeFormState extends State<ExchangeForm> {
  final _form = GlobalKey<FormState>();
  final _given = TextEditingController();
  final _received = TextEditingController();
  final _note = TextEditingController();
  MoneyAccount? _from;
  MoneyAccount? _to;
  String _date = todayIso();
  String? _error;
  bool _typedReceived = false;
  bool _saving = false;

  void _suggest() {
    if (_typedReceived || _from == null || _to == null) return;
    final g = cents(_given.text);
    final r = g == null ? null : Store.i.convert(g, _from!.currencyId, _to!.currencyId);
    _received.text = r == null ? '' : plainMoney(r).replaceAll(RegExp(r'\.00$'), '');
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final g = cents(_given.text) ?? 0;
    final r = cents(_received.text) ?? 0;
    return FormPage(
      title: tr('exchange'),
      formKey: _form,
      saving: _saving,
      onSave: () async {
        setState(() => _error = (_from == null || _to == null || _from!.currencyId == _to!.currencyId) ? tr('same_currency') : null);
        if (!_form.currentState!.validate() || _error != null) return;
        setState(() => _saving = true);
        await s.recordExchange(_from!, _to!, g, r, _date, _note.text.trim());
        if (!context.mounted) return;
        snack(context, tr('saved_offline'));
        Navigator.pop(context);
      },
      children: [
        PickField(label: tr('given'), icon: Icons.logout, value: _from == null ? null : '${_from!.name} · ${s.code(_from!.currencyId)}', onTap: () async {
          final m = await pickMoney(context);
          if (m != null) {
            setState(() {
              _from = m;
              _suggest();
            });
          }
        }),
        AmountField(controller: _given, label: tr('given'), suffix: s.code(_from?.currencyId), onChanged: (_) => setState(_suggest)),
        PickField(label: tr('received'), icon: Icons.login, value: _to == null ? null : '${_to!.name} · ${s.code(_to!.currencyId)}', error: _error, onTap: () async {
          final m = await pickMoney(context, except: _from?.accountId);
          if (m != null) {
            setState(() {
              _to = m;
              _suggest();
            });
          }
        }),
        AmountField(controller: _received, label: tr('received'), suffix: s.code(_to?.currencyId), onChanged: (_) => setState(() => _typedReceived = true)),
        if (g > 0 && r > 0 && _from != null && _to != null)
          Text(tr('rate_used', {'from': s.code(_from!.currencyId), 'rate': (r / g).toStringAsFixed(4).replaceAll(RegExp(r'0+$'), '').replaceAll(RegExp(r'\.$'), ''), 'to': s.code(_to!.currencyId)}),
              style: const TextStyle(color: kMuted)),
        DateField(value: _date, onChanged: (v) => setState(() => _date = v)),
        TextFormField(controller: _note, decoration: InputDecoration(labelText: tr('note'))),
      ],
    );
  }
}

/// An expense paid, or income received, under one of the categories.
class ExpenseForm extends StatefulWidget {
  const ExpenseForm({super.key, required this.kind});
  final String kind; // expense | income

  @override
  State<ExpenseForm> createState() => _ExpenseFormState();
}

class _ExpenseFormState extends State<ExpenseForm> {
  final _form = GlobalKey<FormState>();
  final _amount = TextEditingController();
  final _note = TextEditingController();
  Category? _category;
  MoneyAccount? _money;
  String _date = todayIso();
  bool _saving = false;

  @override
  void initState() {
    super.initState();
    defaultMoney().then((m) => setState(() => _money = m));
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final cats = s.categories.where((c) => c.nature == widget.kind).toList();
    _category ??= cats.firstOrNull;
    return FormPage(
      title: tr(widget.kind),
      formKey: _form,
      saving: _saving,
      onSave: () async {
        if (!_form.currentState!.validate() || _category == null || _money == null) return;
        setState(() => _saving = true);
        await s.recordExpense(widget.kind, _category!, _money!, cents(_amount.text)!, _date, _note.text.trim());
        if (!context.mounted) return;
        snack(context, tr('saved_offline'));
        Navigator.pop(context);
      },
      children: [
        Wrap(spacing: 8, runSpacing: 8, children: [
          for (final c in cats) ChoiceChip(label: Text(c.label), selected: _category?.id == c.id, onSelected: (_) => setState(() => _category = c)),
        ]),
        AmountField(controller: _amount, label: tr('amount'), suffix: s.code(_money?.currencyId), autofocus: true),
        PickField(
          label: widget.kind == 'income' ? tr('received_into') : tr('paid_from'),
          icon: Icons.account_balance_wallet_outlined,
          value: _money == null ? null : '${_money!.name} · ${s.code(_money!.currencyId)}',
          onTap: () async {
            final m = await pickMoney(context);
            if (m != null) setState(() => _money = m);
          },
        ),
        DateField(value: _date, onChanged: (v) => setState(() => _date = v)),
        TextFormField(controller: _note, decoration: InputDecoration(labelText: tr('note'))),
      ],
    );
  }
}
