import 'package:flutter/material.dart';

import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'forms.dart';
import 'items.dart';
import 'widgets.dart';

/// A sale, a purchase or a return: the items, a discount, what is paid now, and the rest on credit.
class InvoiceForm extends StatefulWidget {
  const InvoiceForm({super.key, required this.kind, this.partyKey});
  final String kind;
  final String? partyKey;

  @override
  State<InvoiceForm> createState() => _InvoiceFormState();
}

class _InvoiceFormState extends State<InvoiceForm> {
  final _form = GlobalKey<FormState>();
  final _discount = TextEditingController();
  final _paid = TextEditingController();
  final _note = TextEditingController();
  final List<InvoiceLine> _lines = [];
  final Map<String, Item> _items = {};
  Party? _party;
  MoneyAccount? _money;
  int? _currency;
  int? _warehouse;
  String _date = todayIso();
  String? _error;
  bool _saving = false;
  bool _paidTyped = false;

  bool get _sale => widget.kind == 'sale' || widget.kind == 'sale_return';

  @override
  void initState() {
    super.initState();
    _currency = Store.i.baseCurrencyId;
    _warehouse = Store.i.warehouses.firstOrNull?['id'] as int?;
    defaultMoney().then((m) => setState(() => _money = m));
    if (widget.partyKey != null) Store.i.party(widget.partyKey!).then((p) => setState(() => _party = p));
  }

  int get _subtotal => _lines.fold(0, (s, l) => s + l.amount);
  int get _total => _subtotal - (cents(_discount.text) ?? 0);

  void _syncPaid() {
    // over the counter the whole amount is paid; on credit nothing, unless typed
    if (!_paidTyped) _paid.text = _party == null ? plainMoney(_total < 0 ? 0 : _total).replaceAll(RegExp(r'\.00$'), '') : '';
  }

  Future<void> _addLine() async {
    final s = Store.i;
    final item = await pickFrom<Item>(
      context,
      title: tr('add_line'),
      load: (q) => s.items(search: q),
      footer: Padding(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
        child: OutlinedButton.icon(
          icon: const Icon(Icons.add),
          label: Text(tr('new_item')),
          onPressed: () {
            Navigator.pop(context);
            Navigator.of(context).push(MaterialPageRoute(builder: (_) => ItemForm(onSaved: (key) async {
              final it = await s.item(key);
              if (it != null) _put(it);
            })));
          },
        ),
      ),
      tile: (it) => ListTile(
        title: Text(it.name, style: const TextStyle(fontWeight: FontWeight.w700)),
        subtitle: Text([if (it.code.isNotEmpty) it.code, if (it.trackStock) tr('in_stock', {'n': qty(it.stock)})].join(' · ')),
        trailing: Text(money(_sale ? it.salePrice : it.costPrice), style: const TextStyle(fontWeight: FontWeight.w700)),
        onTap: () => Navigator.pop(context, it),
      ),
    );
    if (item != null) _put(item);
  }

  void _put(Item it) {
    setState(() {
      _items[it.key] = it;
      final same = _lines.where((l) => l.itemKey == it.key).firstOrNull;
      if (same != null) {
        same.qty += 1000;
      } else {
        _lines.add(InvoiceLine(it.key, 1000, _sale ? it.salePrice : it.costPrice));
      }
      _syncPaid();
    });
  }

  Future<void> _editLine(InvoiceLine l) async {
    final q = TextEditingController(text: plainQty(l.qty).replaceAll(RegExp(r'\.?0+$'), ''));
    final p = TextEditingController(text: plainMoney(l.price).replaceAll(RegExp(r'\.00$'), ''));
    final key = GlobalKey<FormState>();
    final r = await showDialog<String>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(_items[l.itemKey]?.name ?? ''),
        content: Form(
          key: key,
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            AmountField(controller: q, label: tr('qty'), places: 3, autofocus: true),
            const SizedBox(height: 12),
            AmountField(controller: p, label: tr('price'), suffix: Store.i.code(_currency), validator: (v) => (cents(v) ?? -1) >= 0 ? null : tr('required')),
          ]),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, 'remove'), child: Text(tr('remove'), style: const TextStyle(color: kRed))),
          FilledButton(onPressed: () => key.currentState!.validate() ? Navigator.pop(c, 'ok') : null, child: Text(tr('ok'))),
        ],
      ),
    );
    setState(() {
      if (r == 'remove') _lines.remove(l);
      if (r == 'ok') {
        l.qty = thousandths(q.text) ?? l.qty;
        l.price = cents(p.text) ?? l.price;
      }
      _syncPaid();
    });
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final code = s.code(_currency);
    final paid = cents(_paid.text) ?? 0;
    return FormPage(
      title: tr(widget.kind),
      formKey: _form,
      saving: _saving,
      onSave: () async {
        String? error;
        if (_lines.isEmpty) error = tr('add_one_line');
        if (_total <= 0) error ??= tr('bad_amount');
        if (paid > _total) error ??= tr('paid_too_much');
        if (_party == null && paid != _total) error ??= tr('cash_pays_full');
        if (paid > 0 && _money == null) error ??= tr('choose_money');
        if (_money != null && paid > 0 && _money!.currencyId != _currency) error ??= tr('choose_money');
        setState(() => _error = error);
        if (!_form.currentState!.validate() || error != null) return;
        setState(() => _saving = true);
        await s.recordInvoice(widget.kind, partyKey: _party?.key, currencyId: _currency!, lines: _lines, discount: cents(_discount.text) ?? 0, paid: paid,
            money: paid > 0 ? _money : null, warehouseId: _warehouse, date: _date, note: _note.text.trim());
        if (!context.mounted) return;
        snack(context, tr('saved_offline'));
        Navigator.pop(context);
      },
      children: [
        PickField(
          label: tr('party'),
          icon: Icons.person_outline,
          value: _party?.name ?? (_sale ? tr('cash_customer') : null),
          trailing: _party == null ? null : IconButton(tooltip: tr('remove'), icon: const Icon(Icons.close), onPressed: () => setState(() {
                _party = null;
                _syncPaid();
              })),
          onTap: () async {
            final p = await pickParty(context);
            if (p != null) {
              setState(() {
                _party = p;
                _syncPaid();
              });
            }
          },
        ),
        Row(children: [
          if (s.currencies.where((c) => c.isActive).length > 1)
            Expanded(
              child: DropdownButtonFormField<int>(
                initialValue: _currency,
                decoration: InputDecoration(labelText: tr('currency')),
                items: [for (final c in s.currencies.where((c) => c.isActive)) DropdownMenuItem(value: c.id, child: Text(c.code))],
                onChanged: (v) async {
                  final m = await defaultMoney(currencyId: v);
                  setState(() {
                    _currency = v;
                    _money = m;
                  });
                },
              ),
            ),
          if (s.warehouses.length > 1) ...[
            const SizedBox(width: 10),
            Expanded(
              child: DropdownButtonFormField<int>(
                initialValue: _warehouse,
                decoration: InputDecoration(labelText: tr('warehouse')),
                items: [for (final w in s.warehouses) DropdownMenuItem(value: w['id'] as int, child: Text(w['name'] as String))],
                onChanged: (v) => setState(() => _warehouse = v),
              ),
            ),
          ],
        ]),
        Card(
          child: Column(children: [
            for (final l in _lines)
              ListTile(
                onTap: () => _editLine(l),
                title: Text(_items[l.itemKey]?.name ?? '', style: const TextStyle(fontWeight: FontWeight.w700)),
                subtitle: Text('${qty(l.qty)} × ${money(l.price)}', textDirection: TextDirection.ltr, textAlign: isRtl ? TextAlign.right : TextAlign.left),
                trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                  IconButton(tooltip: '-1', icon: const Icon(Icons.remove_circle_outline), onPressed: () => setState(() {
                    l.qty = l.qty > 1000 ? l.qty - 1000 : l.qty;
                    _syncPaid();
                  })),
                  Text(money(l.amount), style: const TextStyle(fontWeight: FontWeight.w800)),
                  IconButton(tooltip: '+1', icon: const Icon(Icons.add_circle_outline), onPressed: () => setState(() {
                    l.qty += 1000;
                    _syncPaid();
                  })),
                ]),
              ),
            ListTile(leading: const Icon(Icons.add, color: kGreen), title: Text(tr('add_line'), style: const TextStyle(color: kGreen, fontWeight: FontWeight.w700)), onTap: _addLine),
          ]),
        ),
        Row(children: [
          Expanded(child: AmountField(controller: _discount, label: tr('discount'), suffix: code, validator: (_) => null, onChanged: (_) => setState(_syncPaid))),
          const SizedBox(width: 10),
          Expanded(child: AmountField(controller: _paid, label: tr('paid_now'), suffix: code, validator: (_) => null, onChanged: (_) => setState(() => _paidTyped = true))),
        ]),
        if (paid > 0)
          PickField(
            label: tr('paid_into'),
            icon: Icons.account_balance_wallet_outlined,
            value: _money == null ? null : '${_money!.name} · ${s.code(_money!.currencyId)}',
            onTap: () async {
              final m = await pickMoney(context, currencyId: _currency);
              if (m != null) setState(() => _money = m);
            },
          ),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(children: [
              _sum(tr('subtotal'), _subtotal, code),
              if ((cents(_discount.text) ?? 0) > 0) _sum(tr('discount'), -(cents(_discount.text) ?? 0), code),
              const Divider(height: 18),
              _sum(tr('total'), _total, code, big: true),
              if (_party != null) _sum(tr('left_to_pay'), _total - paid, code),
            ]),
          ),
        ),
        if (_error != null) Text(_error!, style: const TextStyle(color: kRed, fontWeight: FontWeight.w700)),
        DateField(value: _date, onChanged: (v) => setState(() => _date = v)),
        TextFormField(controller: _note, decoration: InputDecoration(labelText: tr('note'))),
      ],
    );
  }

  Widget _sum(String label, int value, String code, {bool big = false}) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 3),
        child: Row(children: [
          Expanded(child: Text(label, style: TextStyle(fontWeight: big ? FontWeight.w800 : FontWeight.w500, fontSize: big ? 17 : 14))),
          Amount(value, code, colored: false, signed: value < 0, style: TextStyle(fontWeight: FontWeight.w800, fontSize: big ? 20 : 14)),
        ]),
      );
}
