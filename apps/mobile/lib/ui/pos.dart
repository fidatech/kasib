import 'dart:convert';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:mobile_scanner/mobile_scanner.dart';
import 'package:pdf/pdf.dart';
import 'package:pdf/widgets.dart' as pw;
import 'package:printing/printing.dart';
import 'package:url_launcher/url_launcher.dart';

import '../core/db.dart';
import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'widgets.dart';

/// The till (POS), without internet: products by picture and shelf, the camera as a barcode scanner, the cart,
/// payment from one or more boxes in any currency, the rest on the account, held sales, receipts and WhatsApp.
class PosPage extends StatefulWidget {
  const PosPage({super.key});

  @override
  State<PosPage> createState() => _PosPageState();
}

class _Line {
  _Line(this.item, this.qty, this.price);
  final Item item;
  int qty; // thousandths
  int price; // cents
  int get amount => timesQty(price, qty);
}

class _PosPageState extends State<PosPage> {
  final _find = TextEditingController();
  final _discount = TextEditingController();
  List<Item> _items = [];
  final List<_Line> _lines = [];
  String _shelf = '';
  Party? _party;
  late int _currency = Store.i.baseCurrencyId;
  int _heldCount = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final items = await Store.i.items();
    final held = await _held();
    if (mounted) {
      setState(() {
        _items = items;
        _heldCount = held.length;
      });
    }
  }

  int get _subtotal => _lines.fold(0, (a, l) => a + l.amount);
  int get _disc => (cents(_discount.text) ?? 0).clamp(0, _subtotal);
  int get _total => _subtotal - _disc;
  String get _code => Store.i.code(_currency);

  int _price(Item it) => Store.i.convert(it.salePrice, Store.i.baseCurrencyId, _currency) ?? it.salePrice;

  void _add(Item it) {
    HapticFeedback.selectionClick();
    setState(() {
      final line = _lines.where((l) => l.item.key == it.key).firstOrNull;
      if (line != null) {
        line.qty += 1000;
      } else {
        _lines.add(_Line(it, 1000, _price(it)));
      }
    });
  }

  /// A code typed, scanned by the camera or by a scanner joined to the phone.
  bool _addCode(String code) {
    final c = latinDigits(code.trim());
    if (c.isEmpty) return false;
    final it = _items.where((i) => i.code.isNotEmpty && i.code.toLowerCase() == c.toLowerCase()).firstOrNull;
    if (it == null) {
      snack(context, tr('not_found_code'), error: true);
      return false;
    }
    _add(it);
    return true;
  }

  Future<void> _scan() async {
    final code = await Navigator.of(context).push<String>(MaterialPageRoute(builder: (_) => const _ScanPage()));
    if (code != null && mounted && _addCode(code)) _find.clear();
  }

  void _changeCurrency(int id) {
    if (id == _currency) return;
    setState(() {
      for (final l in _lines) {
        l.price = Store.i.convert(l.price, _currency, id) ?? l.price;
      }
      _currency = id;
    });
  }

  void _newSale() => setState(() {
        _lines.clear();
        _discount.clear();
        _party = null;
      });

  // ------------------------------------------------ held sales

  static Future<List<Map<String, dynamic>>> _held() async {
    final h = await Db.meta('pos_held');
    return h == null ? [] : (jsonDecode(h) as List).cast<Map<String, dynamic>>();
  }

  Future<void> _hold() async {
    if (_lines.isEmpty) return;
    final held = await _held();
    held.add({
      'at': TimeOfDay.now().format(context), 'party': _party?.key, 'currency': _currency, 'discount': _disc, 'total': _total,
      'lines': [for (final l in _lines) {'item': l.item.key, 'qty': l.qty, 'price': l.price}],
    });
    await Db.setMeta('pos_held', jsonEncode(held));
    _newSale();
    await _load();
  }

  Future<void> _resume() async {
    final held = await _held();
    if (!mounted) return;
    if (held.isEmpty) {
      snack(context, tr('nothing_yet'));
      return;
    }
    final s = Store.i;
    final names = <String, String>{};
    for (final h in held) {
      final k = h['party'] as String?;
      if (k != null) names[k] = (await s.party(k))?.name ?? '';
    }
    if (!mounted) return;
    final i = await showModalBottomSheet<int>(
      context: context,
      builder: (c) => SafeArea(
        child: ListView(shrinkWrap: true, children: [
          ListTile(title: Text(tr('held_sales'), style: const TextStyle(fontWeight: FontWeight.w800))),
          for (var n = 0; n < held.length; n++)
            ListTile(
              leading: const Icon(Icons.pause_circle_outline),
              title: Text('${held[n]['at']}  ·  ${held[n]['party'] == null ? tr('cash_customer') : names[held[n]['party']]}'),
              trailing: Amount(held[n]['total'] as int? ?? 0, s.code(held[n]['currency'] as int?), colored: false),
              onTap: () => Navigator.pop(c, n),
            ),
        ]),
      ),
    );
    if (i == null) return;
    if (_lines.isNotEmpty) await _hold();
    final all = await _held();
    final pick = all.removeAt(i.clamp(0, all.length - 1));
    await Db.setMeta('pos_held', jsonEncode(all));
    final lines = <_Line>[];
    for (final l in (pick['lines'] as List)) {
      final it = _items.where((x) => x.key == l['item']).firstOrNull;
      if (it != null) lines.add(_Line(it, l['qty'] as int, l['price'] as int));
    }
    final party = pick['party'] == null ? null : await s.party(pick['party'] as String);
    setState(() {
      _lines
        ..clear()
        ..addAll(lines);
      _currency = pick['currency'] as int? ?? s.baseCurrencyId;
      _discount.text = (pick['discount'] as int? ?? 0) > 0 ? plainMoney(pick['discount'] as int) : '';
      _party = party;
    });
    await _load();
  }

  // ------------------------------------------------ paying

  Future<void> _pay() async {
    final s = Store.i;
    if (_lines.isEmpty) return;
    final why = s.blockReason;
    if (why != null) {
      snack(context, why, error: true);
      return;
    }
    final result = await showModalBottomSheet<(List<(MoneyAccount, int)>, int)>(
      context: context,
      isScrollControlled: true,
      builder: (_) => _PaySheet(total: _total, currency: _currency, party: _party),
    );
    if (result == null || !mounted) return;
    try {
      final key = await s.recordPos(
        partyKey: _party?.key, currencyId: _currency, discount: _disc, payments: result.$1, date: todayIso(),
        warehouseId: s.warehouses.isEmpty ? null : s.warehouses.first['id'] as int?,
        lines: [for (final l in _lines) InvoiceLine(l.item.key, l.qty, l.price)],
      );
      final receipt = _Receipt(
        lines: [for (final l in _lines) (l.item.name, l.qty, l.price, l.amount)], total: _total, discount: _disc, currency: _currency, party: _party,
        payments: result.$1, change: result.$2, paperKey: key,
      );
      _newSale();
      await _load();
      if (mounted) await showModalBottomSheet(context: context, builder: (_) => _DoneSheet(receipt));
    } on StateError catch (e) {
      if (mounted) snack(context, e.message, error: true);
    } on LicenceBlocked catch (e) {
      if (mounted) snack(context, e.message, error: true);
    }
  }

  // ------------------------------------------------ the screen

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final shelves = _items.map((i) => i.category).where((c) => c.isNotEmpty).toSet().toList()..sort();
    final find = latinDigits(_find.text.trim()).toLowerCase();
    final shown = _items.where((i) => (_shelf.isEmpty || i.category == _shelf) && (find.isEmpty || i.name.toLowerCase().contains(find) || i.code.toLowerCase().contains(find))).take(300).toList();
    final wide = MediaQuery.sizeOf(context).width >= 840;

    final products = Column(children: [
      Padding(
        padding: const EdgeInsets.fromLTRB(12, 8, 12, 4),
        child: TextField(
          controller: _find,
          textInputAction: TextInputAction.done,
          decoration: InputDecoration(
            hintText: tr('scan_or_search'),
            prefixIcon: const Icon(Icons.search),
            suffixIcon: IconButton(tooltip: tr('scan'), icon: const Icon(Icons.qr_code_scanner, color: kGreen), onPressed: _scan),
          ),
          onChanged: (_) => setState(() {}),
          onSubmitted: (v) {
            if (_addCode(v)) _find.clear();
            setState(() {});
          },
        ),
      ),
      if (shelves.isNotEmpty)
        SizedBox(
          height: 46,
          child: ListView(scrollDirection: Axis.horizontal, padding: const EdgeInsets.symmetric(horizontal: 8), children: [
            for (final shelf in ['', ...shelves])
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 6),
                child: ChoiceChip(label: Text(shelf.isEmpty ? tr('all') : shelf), selected: shelf == _shelf, onSelected: (_) => setState(() => _shelf = shelf)),
              ),
          ]),
        ),
      Expanded(
        child: shown.isEmpty
            ? EmptyState(icon: Icons.inventory_2_outlined, text: tr('nothing_yet'))
            : GridView.builder(
                padding: const EdgeInsets.all(10),
                gridDelegate: const SliverGridDelegateWithMaxCrossAxisExtent(maxCrossAxisExtent: 170, childAspectRatio: .78, mainAxisSpacing: 8, crossAxisSpacing: 8),
                itemCount: shown.length,
                itemBuilder: (_, i) => _Tile(item: shown[i], price: _price(shown[i]), code: _code, onTap: () => _add(shown[i])),
              ),
      ),
    ]);

    final cart = _Cart(
      lines: _lines,
      code: _code,
      party: _party,
      currency: _currency,
      discount: _discount,
      subtotal: _subtotal,
      total: _total,
      onParty: () async {
        final p = await pickParty(context);
        if (p != null) setState(() => _party = p);
      },
      onCash: () => setState(() => _party = null),
      onCurrency: _changeCurrency,
      onChanged: () => setState(() {}),
    );

    final payBar = SafeArea(
      top: false,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(12, 6, 12, 10),
        child: Row(children: [
          OutlinedButton(onPressed: _lines.isEmpty ? null : _hold, child: Text(tr('hold'))),
          const SizedBox(width: 6),
          OutlinedButton(onPressed: _resume, child: Text('${tr('resume')} ($_heldCount)')),
          const SizedBox(width: 8),
          Expanded(
            child: FilledButton(
              key: const Key('pos-pay'),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52), backgroundColor: const Color(0xFF2B6CB0)),
              onPressed: _lines.isEmpty ? null : _pay,
              child: FittedBox(child: Text('${tr('pay')}  ${ltr('${money(_total)} $_code')}', style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800))),
            ),
          ),
        ]),
      ),
    );

    return Scaffold(
      appBar: AppBar(
        title: Text(tr('pos')),
        actions: [
          if (!wide)
            IconButton(
              tooltip: tr('cart'),
              icon: Badge(isLabelVisible: _lines.isNotEmpty, label: Text('${_lines.length}'), child: const Icon(Icons.shopping_cart_outlined)),
              onPressed: () => showModalBottomSheet(context: context, isScrollControlled: true, builder: (_) => StatefulBuilder(builder: (c, set) => SizedBox(height: MediaQuery.sizeOf(c).height * .8, child: cart))).then((_) => setState(() {})),
            ),
          IconButton(tooltip: tr('scan'), icon: const Icon(Icons.qr_code_scanner), onPressed: _scan),
        ],
      ),
      body: wide
          ? Row(children: [Expanded(child: products), const VerticalDivider(width: 1), SizedBox(width: 420, child: cart)])
          : products,
      bottomNavigationBar: payBar,
    );
  }
}

class _Tile extends StatelessWidget {
  const _Tile({required this.item, required this.price, required this.code, required this.onTap});
  final Item item;
  final int price;
  final String code;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Card(
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onTap,
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Expanded(
              child: FutureBuilder<File?>(
                future: Store.i.picture(item),
                builder: (_, snap) => snap.data != null
                    ? Image.file(snap.data!, fit: BoxFit.cover)
                    : Container(color: kGreenSoft, alignment: Alignment.center, child: Text(item.name.isEmpty ? '?' : item.name.characters.first.toUpperCase(), style: const TextStyle(fontSize: 32, fontWeight: FontWeight.w800, color: kGreen))),
              ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(8, 6, 8, 2),
              child: Text(item.name, maxLines: 2, overflow: TextOverflow.ellipsis, textAlign: TextAlign.center, style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13)),
            ),
            Text(ltr('${money(price)} $code'), textAlign: TextAlign.center, style: const TextStyle(color: kGreen, fontWeight: FontWeight.w800)),
            if (item.trackStock)
              Padding(
                padding: const EdgeInsets.only(bottom: 6),
                child: Text(tr('in_stock', {'n': '${qty(item.stock)} ${item.unit}'}), textAlign: TextAlign.center, style: TextStyle(fontSize: 11, color: item.stock <= 0 ? kRed : kMuted)),
              )
            else
              const SizedBox(height: 6),
          ]),
        ),
      );
}

class _Cart extends StatelessWidget {
  const _Cart({required this.lines, required this.code, required this.party, required this.currency, required this.discount, required this.subtotal, required this.total, required this.onParty, required this.onCash, required this.onCurrency, required this.onChanged});
  final List<_Line> lines;
  final String code;
  final Party? party;
  final int currency;
  final TextEditingController discount;
  final int subtotal;
  final int total;
  final VoidCallback onParty;
  final VoidCallback onCash;
  final ValueChanged<int> onCurrency;
  final VoidCallback onChanged;

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final currencies = s.currencies.where((c) => c.isActive).toList();
    return StatefulBuilder(builder: (context, set) {
      void changed() {
        set(() {});
        onChanged();
      }

      return Column(children: [
        ListTile(
          leading: const Icon(Icons.person_outline),
          title: Text(party?.name ?? tr('cash_customer'), style: const TextStyle(fontWeight: FontWeight.w700)),
          subtitle: party == null ? null : Text(tr('on_account_hint')),
          trailing: party == null ? const Icon(Icons.chevron_right) : IconButton(tooltip: tr('cash_customer'), icon: const Icon(Icons.close), onPressed: onCash),
          onTap: onParty,
        ),
        if (currencies.length > 1)
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 12),
            child: SegmentedButton<int>(
              segments: [for (final c in currencies) ButtonSegment(value: c.id, label: Text(c.code))],
              selected: {currency},
              showSelectedIcon: false,
              onSelectionChanged: (v) {
                onCurrency(v.first);
                set(() {});
              },
            ),
          ),
        const Divider(),
        Expanded(
          child: lines.isEmpty
              ? EmptyState(icon: Icons.shopping_cart_outlined, text: tr('tap_a_product'))
              : ListView.separated(
                  itemCount: lines.length,
                  separatorBuilder: (_, __) => const Divider(height: 1),
                  itemBuilder: (_, i) {
                    final l = lines[i];
                    return ListTile(
                      title: Text(l.item.name, style: const TextStyle(fontWeight: FontWeight.w700)),
                      subtitle: Text(ltr('${qty(l.qty)} × ${money(l.price)}')),
                      leading: IconButton(tooltip: tr('remove'), icon: const Icon(Icons.remove_circle_outline, color: kRed), onPressed: () {
                        if (l.qty > 1000) {
                          l.qty -= 1000;
                        } else {
                          lines.removeAt(i);
                        }
                        changed();
                      }),
                      trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                        Text(ltr(money(l.amount)), style: const TextStyle(fontWeight: FontWeight.w800)),
                        IconButton(tooltip: tr('add'), icon: const Icon(Icons.add_circle_outline, color: kGreen), onPressed: () {
                          l.qty += 1000;
                          changed();
                        }),
                      ]),
                      onLongPress: () async {
                        final price = TextEditingController(text: plainMoney(l.price));
                        final q = TextEditingController(text: plainQty(l.qty));
                        final ok = await showDialog<bool>(
                          context: context,
                          builder: (c) => AlertDialog(
                            title: Text(l.item.name),
                            content: Column(mainAxisSize: MainAxisSize.min, children: [
                              AmountField(controller: q, label: tr('qty_short'), places: 3),
                              const SizedBox(height: 10),
                              AmountField(controller: price, label: tr('price'), suffix: code),
                            ]),
                            actions: [
                              TextButton(onPressed: () => Navigator.pop(c, false), child: Text(tr('cancel'))),
                              FilledButton(onPressed: () => Navigator.pop(c, true), child: Text(tr('ok'))),
                            ],
                          ),
                        );
                        if (ok == true) {
                          l.qty = thousandths(q.text) ?? l.qty;
                          l.price = cents(price.text) ?? l.price;
                          if (l.qty <= 0) lines.removeAt(i);
                          changed();
                        }
                      },
                    );
                  },
                ),
        ),
        const Divider(height: 1),
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
          child: Column(children: [
            Row(children: [Expanded(child: Text(tr('subtotal'), style: const TextStyle(color: kMuted))), Text(ltr('${money(subtotal)} $code'))]),
            const SizedBox(height: 6),
            Row(children: [
              Expanded(child: Text(tr('discount'), style: const TextStyle(color: kMuted))),
              SizedBox(width: 140, child: AmountField(controller: discount, label: '', suffix: code, validator: (_) => null, onChanged: (_) => changed())),
            ]),
            const SizedBox(height: 6),
            Row(children: [
              Expanded(child: Text(tr('total'), style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800))),
              Text(ltr('${money(total)} $code'), style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800, color: kGreen)),
            ]),
          ]),
        ),
      ]);
    });
  }
}

/// The payment: one or more boxes in any currency, the cash given and the change, the rest on the account.
class _PaySheet extends StatefulWidget {
  const _PaySheet({required this.total, required this.currency, required this.party});
  final int total;
  final int currency;
  final Party? party;

  @override
  State<_PaySheet> createState() => _PaySheetState();
}

class _PaySheetState extends State<_PaySheet> {
  final List<(MoneyAccount?, TextEditingController)> _rows = [];
  final _given = TextEditingController();
  String? _problem;

  @override
  void initState() {
    super.initState();
    Store.i.moneyAccounts().then((all) {
      final first = all.where((m) => m.currencyId == widget.currency && m.groupKey == 'cash').firstOrNull ?? all.where((m) => m.currencyId == widget.currency).firstOrNull ?? all.firstOrNull;
      final amount = first == null ? widget.total : (Store.i.convert(widget.total, widget.currency, first.currencyId) ?? widget.total);
      if (mounted) setState(() => _rows.add((first, TextEditingController(text: plainMoney(amount)))));
    });
  }

  int get _settled {
    var sum = 0;
    for (final (box, c) in _rows) {
      final a = cents(c.text) ?? 0;
      if (box != null && a > 0) sum += Store.i.convert(a, box.currencyId, widget.currency) ?? 0;
    }
    return sum;
  }

  Future<void> _addRow() async {
    final box = await pickMoney(context);
    if (box == null) return;
    final rest = widget.total - _settled;
    setState(() => _rows.add((box, TextEditingController(text: rest > 0 ? plainMoney(Store.i.convert(rest, widget.currency, box.currencyId) ?? 0) : ''))));
  }

  void _finish() {
    final left = widget.total - _settled;
    if (widget.party == null && left.abs() > 100) return setState(() => _problem = tr('cash_customer_pays_all'));
    if (left < -100) return setState(() => _problem = tr('paid_more_than_total'));
    final pays = <(MoneyAccount, int)>[];
    for (final (box, c) in _rows) {
      final a = cents(c.text) ?? 0;
      if (box != null && a > 0) pays.add((box, a));
    }
    final cash = _rows.where((r) => r.$1?.groupKey == 'cash').firstOrNull;
    final given = cents(_given.text) ?? 0;
    final paidCash = cash == null ? 0 : (cents(cash.$2.text) ?? 0);
    Navigator.pop(context, (pays, given > paidCash ? given - paidCash : 0));
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final code = s.code(widget.currency);
    final left = widget.total - _settled;
    final cash = _rows.where((r) => r.$1?.groupKey == 'cash').firstOrNull;
    final given = cents(_given.text) ?? 0;
    final paidCash = cash == null ? 0 : (cents(cash.$2.text) ?? 0);
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(tr('payment'), style: const TextStyle(color: kMuted)),
            Text(ltr('${money(widget.total)} $code'), style: const TextStyle(fontSize: 28, fontWeight: FontWeight.w800, color: kGreen)),
            const SizedBox(height: 12),
            for (var i = 0; i < _rows.length; i++)
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: Row(children: [
                  Expanded(
                    flex: 5,
                    child: OutlinedButton(
                      onPressed: () async {
                        final box = await pickMoney(context);
                        if (box != null) setState(() => _rows[i] = (box, _rows[i].$2));
                      },
                      child: Text(_rows[i].$1 == null ? tr('choose_money') : '${_rows[i].$1!.name} · ${s.code(_rows[i].$1!.currencyId)}', overflow: TextOverflow.ellipsis),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(flex: 4, child: AmountField(controller: _rows[i].$2, label: s.code(_rows[i].$1?.currencyId), validator: (_) => null, onChanged: (_) => setState(() {}))),
                  if (_rows.length > 1) IconButton(tooltip: tr('remove'), icon: const Icon(Icons.close), onPressed: () => setState(() => _rows.removeAt(i))),
                ]),
              ),
            TextButton.icon(onPressed: _addRow, icon: const Icon(Icons.add), label: Text(tr('another_box'))),
            if (cash != null) ...[
              AmountField(controller: _given, label: tr('cash_given'), suffix: s.code(cash.$1?.currencyId), validator: (_) => null, onChanged: (_) => setState(() {})),
              if (given > paidCash)
                Padding(
                  padding: const EdgeInsets.only(top: 8),
                  child: Text('${tr('change_back')}: ${ltr('${money(given - paidCash)} ${s.code(cash.$1?.currencyId)}')}', style: const TextStyle(color: kGreen, fontWeight: FontWeight.w800, fontSize: 16)),
                ),
            ],
            if (widget.party != null && left > 0)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text('${tr('on_account')}: ${ltr('${money(left)} $code')}', style: const TextStyle(color: kRed, fontWeight: FontWeight.w700)),
              ),
            if (_problem != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_problem!, style: const TextStyle(color: kRed))),
            const SizedBox(height: 14),
            FilledButton(key: const Key('pos-finish'), style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)), onPressed: _finish, child: Text(tr('finish_sale'), style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800))),
          ]),
        ),
      ),
    );
  }
}

class _Receipt {
  _Receipt({required this.lines, required this.total, required this.discount, required this.currency, required this.party, required this.payments, required this.change, required this.paperKey});
  final List<(String, int, int, int)> lines;
  final int total;
  final int discount;
  final int currency;
  final Party? party;
  final List<(MoneyAccount, int)> payments;
  final int change;
  final String paperKey;
}

/// Sold: the receipt on a printer (80 mm, 58 mm or A4) or on WhatsApp, then the next sale.
class _DoneSheet extends StatelessWidget {
  const _DoneSheet(this.r);
  final _Receipt r;

  String _text() {
    final s = Store.i;
    final code = s.code(r.currency);
    return [
      s.businessName,
      '${tr('receipt')} · ${s.date(todayIso())}',
      for (final l in r.lines) '${l.$1}  ${qty(l.$2)} × ${money(l.$3)} = ${money(l.$4)}',
      '${tr('total')}: ${money(r.total)} $code',
      tr('thank_you'),
    ].join('\n');
  }

  Future<void> _print(PdfPageFormat format) async {
    final s = Store.i;
    final font = pw.Font.ttf(await rootBundle.load('assets/fonts/Vazirmatn-Regular.ttf'));
    final bold = pw.Font.ttf(await rootBundle.load('assets/fonts/Vazirmatn-Bold.ttf'));
    final narrow = format.width < 300;
    final size = narrow ? (format.width < 180 ? 7.0 : 8.5) : 11.0;
    final code = s.code(r.currency);
    final doc = pw.Document();
    pw.Widget row(String a, String b, {bool strong = false}) => pw.Row(children: [
          pw.Expanded(child: pw.Text(a, style: pw.TextStyle(font: strong ? bold : font, fontSize: size))),
          pw.Text(b, textDirection: pw.TextDirection.ltr, style: pw.TextStyle(font: strong ? bold : font, fontSize: size)),
        ]);
    doc.addPage(pw.Page(
      pageFormat: format.copyWith(marginLeft: 8, marginRight: 8, marginTop: 8, marginBottom: 8),
      textDirection: isRtl ? pw.TextDirection.rtl : pw.TextDirection.ltr,
      build: (_) => pw.Column(crossAxisAlignment: pw.CrossAxisAlignment.stretch, children: [
        pw.Text(s.businessName, textAlign: pw.TextAlign.center, style: pw.TextStyle(font: bold, fontSize: size + 4)),
        pw.Text('${tr('receipt')}   ${s.date(todayIso())}', textAlign: pw.TextAlign.center, style: pw.TextStyle(font: font, fontSize: size)),
        if (r.party != null) pw.Text(r.party!.name, textAlign: pw.TextAlign.center, style: pw.TextStyle(font: bold, fontSize: size)),
        pw.Divider(),
        for (final l in r.lines) ...[
          pw.Text(l.$1, style: pw.TextStyle(font: font, fontSize: size)),
          row('${qty(l.$2)} × ${money(l.$3)}', money(l.$4)),
        ],
        pw.Divider(),
        if (r.discount > 0) row(tr('discount'), money(r.discount)),
        row(tr('total'), '${money(r.total)} $code', strong: true),
        for (final (box, amount) in r.payments) row(box.name, '${money(amount)} ${s.code(box.currencyId)}'),
        if (r.change > 0) row(tr('change_back'), money(r.change)),
        pw.SizedBox(height: 8),
        pw.Text(tr('thank_you'), textAlign: pw.TextAlign.center, style: pw.TextStyle(font: bold, fontSize: size)),
      ]),
    ));
    await Printing.layoutPdf(onLayout: (_) async => doc.save(), format: format, name: tr('receipt'));
  }

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          const Icon(Icons.check_circle, color: kGreen, size: 54),
          Text(tr('sold'), textAlign: TextAlign.center, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 18)),
          Text(ltr('${money(r.total)} ${s.code(r.currency)}'), textAlign: TextAlign.center, style: const TextStyle(fontSize: 26, fontWeight: FontWeight.w800, color: kGreen)),
          if (r.change > 0) Text('${tr('change_back')}: ${ltr(money(r.change))}', textAlign: TextAlign.center, style: const TextStyle(color: kGreen, fontWeight: FontWeight.w700)),
          const SizedBox(height: 14),
          Wrap(alignment: WrapAlignment.center, spacing: 8, runSpacing: 8, children: [
            OutlinedButton.icon(onPressed: () => _print(PdfPageFormat.roll80), icon: const Icon(Icons.print), label: const Text('80 mm')),
            OutlinedButton.icon(onPressed: () => _print(PdfPageFormat.roll57), icon: const Icon(Icons.print), label: const Text('58 mm')),
            OutlinedButton.icon(onPressed: () => _print(PdfPageFormat.a4), icon: const Icon(Icons.print), label: const Text('A4')),
            FilledButton.icon(
              style: FilledButton.styleFrom(backgroundColor: const Color(0xFF25D366)),
              onPressed: () {
                var phone = latinDigits(r.party?.phone ?? '').replaceAll(RegExp(r'[^0-9]'), '');
                if (phone.startsWith('00')) phone = phone.substring(2);
                if (phone.startsWith('0') && phone.length == 10) phone = '93${phone.substring(1)}';
                launchUrl(Uri.parse('https://wa.me/$phone?text=${Uri.encodeComponent(_text())}'), mode: LaunchMode.externalApplication);
              },
              icon: const Icon(Icons.chat),
              label: Text(tr('whatsapp')),
            ),
          ]),
          const SizedBox(height: 12),
          FilledButton(key: const Key('pos-new'), style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(50)), onPressed: () => Navigator.pop(context), child: Text(tr('new_sale'))),
        ]),
      ),
    );
  }
}

/// The camera as a barcode scanner: the first code seen goes back to the till.
class _ScanPage extends StatefulWidget {
  const _ScanPage();

  @override
  State<_ScanPage> createState() => _ScanPageState();
}

class _ScanPageState extends State<_ScanPage> {
  bool _done = false;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('scan'))),
        body: Stack(children: [
          MobileScanner(onDetect: (capture) {
            final code = capture.barcodes.map((b) => b.rawValue).whereType<String>().firstOrNull;
            if (code == null || _done) return;
            _done = true;
            HapticFeedback.mediumImpact();
            Navigator.pop(context, code);
          }),
          Center(child: Container(width: 260, height: 160, decoration: BoxDecoration(border: Border.all(color: Colors.white, width: 3), borderRadius: BorderRadius.circular(16)))),
        ]),
      );
}
