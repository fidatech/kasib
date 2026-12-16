import 'package:flutter/material.dart';

import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'widgets.dart';

/// The goods and services of the business, with their stock.
class ItemsPage extends StatefulWidget {
  const ItemsPage({super.key});

  @override
  State<ItemsPage> createState() => _ItemsPageState();
}

class _ItemsPageState extends State<ItemsPage> with Reloads {
  String _search = '';
  List<Item> _rows = [];

  @override
  Future<void> reload() async {
    final rows = await Store.i.items(search: _search, activeOnly: false);
    if (mounted) setState(() => _rows = rows);
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    return Scaffold(
      appBar: AppBar(title: Text(tr('items')), actions: [
        if (s.can('transactions')) IconButton(tooltip: tr('new_item'), icon: const Icon(Icons.add_box_outlined), onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const ItemForm()))),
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
          Expanded(
            child: RefreshIndicator(
              onRefresh: () => s.sync(),
              child: _rows.isEmpty
                  ? ListView(children: [SizedBox(height: 320, child: EmptyState(tr('no_items'), icon: Icons.inventory_2_outlined))])
                  : ListView.separated(
                      padding: const EdgeInsets.only(bottom: 96),
                      itemCount: _rows.length,
                      separatorBuilder: (_, i) => const Divider(indent: 16),
                      itemBuilder: (_, i) {
                        final it = _rows[i];
                        final low = it.trackStock && it.reorder != null && it.stock <= it.reorder!;
                        return ListTile(
                          onTap: s.can('transactions') ? () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => ItemForm(item: it))) : null,
                          title: Text(it.name, style: TextStyle(fontWeight: FontWeight.w700, color: it.isActive ? kInk : kMuted)),
                          subtitle: Wrap(spacing: 6, children: [
                            Text([if (it.code.isNotEmpty) it.code, '${money(it.salePrice)} ${s.code(s.baseCurrencyId)}'].join(' · '), style: const TextStyle(fontSize: 12.5, color: kMuted)),
                            if (it.key.startsWith('l:')) const StatusBadge('pending'),
                          ]),
                          trailing: it.trackStock
                              ? Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
                                  Text('${qty(it.stock)} ${it.unit}', style: TextStyle(fontWeight: FontWeight.w800, color: low || it.stock < 0 ? kRed : kInk)),
                                  if (low) Text(tr('low_stock'), style: const TextStyle(color: kRed, fontSize: 11)),
                                ])
                              : null,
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

/// A new item, or a change to one.
class ItemForm extends StatefulWidget {
  const ItemForm({super.key, this.item, this.onSaved});
  final Item? item;
  final ValueChanged<String>? onSaved;

  @override
  State<ItemForm> createState() => _ItemFormState();
}

class _ItemFormState extends State<ItemForm> {
  final _form = GlobalKey<FormState>();
  late final _name = TextEditingController(text: widget.item?.name);
  late final _code = TextEditingController(text: widget.item?.code);
  late final _sale = TextEditingController(text: widget.item == null ? '' : plainMoney(widget.item!.salePrice).replaceAll(RegExp(r'\.00$'), ''));
  late final _cost = TextEditingController(text: widget.item == null ? '' : plainMoney(widget.item!.costPrice).replaceAll(RegExp(r'\.00$'), ''));
  late final _reorder = TextEditingController(text: widget.item?.reorder == null ? '' : plainQty(widget.item!.reorder!).replaceAll(RegExp(r'\.?0+$'), ''));
  late String _unit = widget.item?.unit ?? (Store.i.units.firstOrNull?['name'] as String? ?? 'pcs');
  late bool _track = widget.item?.trackStock ?? true;
  late bool _active = widget.item?.isActive ?? true;

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final base = s.code(s.baseCurrencyId);
    final units = s.units.map((u) => u['name'] as String).toList();
    if (!units.contains(_unit)) units.insert(0, _unit);
    return FormPage(
      title: widget.item == null ? tr('new_item') : widget.item!.name,
      formKey: _form,
      onSave: () async {
        if (!_form.currentState!.validate()) return;
        final values = <String, Object?>{
          'name': _name.text.trim(),
          'code': latinDigits(_code.text.trim()).isEmpty ? null : latinDigits(_code.text.trim()),
          'unit': _unit,
          'sale_price': plainMoney(cents(_sale.text) ?? 0),
          'cost_price': plainMoney(cents(_cost.text) ?? 0),
          'reorder_level': _reorder.text.trim().isEmpty ? null : plainQty(thousandths(_reorder.text) ?? 0),
          'track_stock': _track,
          if (widget.item != null) 'is_active': _active,
        };
        final key = await s.saveItem(widget.item, values);
        if (!context.mounted) return;
        snack(context, tr('saved_offline'));
        Navigator.pop(context);
        widget.onSaved?.call(key);
      },
      children: [
        TextFormField(controller: _name, autofocus: widget.item == null, decoration: InputDecoration(labelText: tr('name')), validator: (v) => (v ?? '').trim().isEmpty ? tr('required') : null),
        TextFormField(controller: _code, textDirection: TextDirection.ltr, decoration: InputDecoration(labelText: tr('code'), prefixIcon: const Icon(Icons.qr_code))),
        DropdownButtonFormField<String>(
          initialValue: _unit,
          decoration: InputDecoration(labelText: tr('unit')),
          items: [for (final u in units) DropdownMenuItem(value: u, child: Text(isRtl ? (s.units.where((x) => x['name'] == u).firstOrNull?['name_local'] as String? ?? u) : u))],
          onChanged: (v) => setState(() => _unit = v ?? _unit),
        ),
        Row(children: [
          Expanded(child: AmountField(controller: _sale, label: tr('sale_price'), suffix: base, validator: (_) => null)),
          const SizedBox(width: 10),
          Expanded(child: AmountField(controller: _cost, label: tr('cost_price'), suffix: base, validator: (_) => null)),
        ]),
        SwitchListTile(value: _track, onChanged: (v) => setState(() => _track = v), title: Text(tr('track_stock')), contentPadding: EdgeInsets.zero),
        if (_track) AmountField(controller: _reorder, label: tr('reorder'), places: 3, validator: (_) => null),
        if (widget.item != null) SwitchListTile(value: _active, onChanged: (v) => setState(() => _active = v), title: Text(tr('in_use')), contentPadding: EdgeInsets.zero),
      ],
    );
  }
}
