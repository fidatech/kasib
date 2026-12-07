import 'package:flutter/material.dart';

import '../core/store.dart';
import '../core/strings.dart';
import 'accounts.dart';
import 'daybook.dart';
import 'forms.dart';
import 'home.dart';
import 'invoice.dart';
import 'items.dart';
import 'login.dart';
import 'more.dart';
import 'pos.dart';
import 'widgets.dart';

/// The frame of the app: a bar at the bottom on a phone, a rail at the side on a computer.
class Shell extends StatefulWidget {
  const Shell({super.key});

  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> {
  int _tab = 0;

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    final tabs = <(IconData, IconData, String, Widget)>[
      (Icons.home_outlined, Icons.home, tr('home'), HomePage(onOpenTab: (i) => setState(() => _tab = i))),
      (Icons.people_outline, Icons.people, tr('accounts'), const AccountsPage()),
      (Icons.receipt_long_outlined, Icons.receipt_long, tr('daybook'), const DaybookPage()),
      if (s.isPro) (Icons.inventory_2_outlined, Icons.inventory_2, tr('items'), const ItemsPage()),
      (Icons.grid_view_outlined, Icons.grid_view, tr('more'), const MorePage()),
    ];
    if (_tab >= tabs.length) _tab = 0;
    final wide = MediaQuery.sizeOf(context).width >= 840;
    final body = Column(children: [
      if (s.signedOutByServer || s.locked) _Banner(signedOut: s.signedOutByServer)
      else if (s.blockReason != null) _Banner(signedOut: false, text: s.blockReason),
      Expanded(child: IndexedStack(index: _tab, children: [for (final t in tabs) t.$4])),
    ]);
    final fab = FloatingActionButton.extended(
      onPressed: () => showRecordSheet(context),
      backgroundColor: kGreen,
      foregroundColor: Colors.white,
      icon: const Icon(Icons.add),
      label: Text(tr('quick'), style: const TextStyle(fontWeight: FontWeight.w800)),
    );
    if (wide) {
      return Scaffold(
        floatingActionButton: fab,
        body: Row(children: [
          NavigationRail(
            backgroundColor: Colors.white,
            selectedIndex: _tab,
            labelType: NavigationRailLabelType.all,
            leading: Padding(padding: const EdgeInsets.symmetric(vertical: 16), child: ClipRRect(borderRadius: BorderRadius.circular(12), child: Image.asset('assets/logo.png', width: 44, height: 44))),
            onDestinationSelected: (i) => setState(() => _tab = i),
            destinations: [for (final t in tabs) NavigationRailDestination(icon: Icon(t.$1), selectedIcon: Icon(t.$2), label: Text(t.$3))],
          ),
          const VerticalDivider(width: 1),
          Expanded(child: body),
        ]),
      );
    }
    return Scaffold(
      body: body,
      floatingActionButton: fab,
      bottomNavigationBar: NavigationBar(
        selectedIndex: _tab,
        onDestinationSelected: (i) => setState(() => _tab = i),
        destinations: [for (final t in tabs) NavigationDestination(icon: Icon(t.$1), selectedIcon: Icon(t.$2), label: t.$3)],
      ),
    );
  }
}

class _Banner extends StatelessWidget {
  const _Banner({required this.signedOut, this.text});
  final bool signedOut;
  final String? text;

  @override
  Widget build(BuildContext context) => Material(
        color: kRed,
        child: SafeArea(
          bottom: false,
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 10),
            child: Row(children: [
              const Icon(Icons.warning_amber, color: Colors.white),
              const SizedBox(width: 10),
              Expanded(child: Text(signedOut ? tr('read_only_until_sign_in') : (text ?? tr('locked')), style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w600))),
              // signing in again keeps everything on the phone: it never erases the books by itself
              if (signedOut)
                TextButton(
                  onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const LoginPage(again: true))),
                  child: Text(tr('sign_in_again'), style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800)),
                ),
            ]),
          ),
        ),
      );
}

/// What can be recorded, as big buttons: the things done every day first.
void showRecordSheet(BuildContext context, {String? partyKey}) {
  final s = Store.i;
  final why = s.blockReason;
  if (why != null) {
    showDialog(context: context, builder: (c) => AlertDialog(content: Text(why), actions: [FilledButton(onPressed: () => Navigator.pop(c), child: Text(tr('ok')))]));
    return;
  }
  final actions = <(IconData, String, Color, Widget Function())>[
    if (s.can('transactions')) (Icons.south_west, tr('money_in'), kGreen, () => MoneyForm(kind: 'money_in', partyKey: partyKey)),
    if (s.can('transactions')) (Icons.north_east, tr('money_out'), kRed, () => MoneyForm(kind: 'money_out', partyKey: partyKey)),
    if (s.can('transactions') && s.isPro && partyKey == null) (Icons.point_of_sale, tr('pos'), const Color(0xFF136F63), () => const PosPage()),
    if (s.can('transactions') && s.isPro) (Icons.shopping_bag_outlined, tr('sale'), const Color(0xFF2B6CB0), () => InvoiceForm(kind: 'sale', partyKey: partyKey)),
    if (s.can('transactions') && s.isPro) (Icons.local_shipping_outlined, tr('purchase'), const Color(0xFF6B46C1), () => InvoiceForm(kind: 'purchase', partyKey: partyKey)),
    if (s.can('transactions') && s.currencies.where((c) => c.isActive).length > 1) (Icons.currency_exchange, tr('exchange'), const Color(0xFFB7791F), () => const ExchangeForm()),
    if (s.can('transactions')) (Icons.swap_horiz, tr('transfer'), const Color(0xFF2C7A7B), () => const TransferForm()),
    if (s.can('expenses')) (Icons.receipt_outlined, tr('expense'), const Color(0xFFC05621), () => const ExpenseForm(kind: 'expense')),
    if (s.can('transactions')) (Icons.savings_outlined, tr('income'), const Color(0xFF276749), () => const ExpenseForm(kind: 'income')),
    if (s.isPro && s.can('transactions')) (Icons.assignment_return_outlined, tr('sale_return'), kMuted, () => InvoiceForm(kind: 'sale_return', partyKey: partyKey)),
    if (s.isPro && s.can('transactions')) (Icons.assignment_returned_outlined, tr('purchase_return'), kMuted, () => InvoiceForm(kind: 'purchase_return', partyKey: partyKey)),
    if (partyKey == null) (Icons.person_add_alt, tr('new_account'), kInk, () => const PartyForm()),
  ];
  showModalBottomSheet(
    context: context,
    backgroundColor: kPaper,
    useSafeArea: true,
    isScrollControlled: true,
    shape: const RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(24))),
    builder: (c) => Padding(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 20),
      child: Column(mainAxisSize: MainAxisSize.min, children: [
        Container(width: 40, height: 4, decoration: BoxDecoration(color: kLine, borderRadius: BorderRadius.circular(2))),
        const SizedBox(height: 14),
        if (actions.isEmpty) EmptyState(tr('no_permission')),
        GridView.count(
          shrinkWrap: true,
          physics: const NeverScrollableScrollPhysics(),
          crossAxisCount: MediaQuery.sizeOf(c).width > 600 ? 5 : 3,
          mainAxisSpacing: 10,
          crossAxisSpacing: 10,
          childAspectRatio: 1.05,
          children: [
            for (final a in actions)
              Material(
                color: Colors.white,
                borderRadius: BorderRadius.circular(18),
                child: InkWell(
                  borderRadius: BorderRadius.circular(18),
                  onTap: () {
                    Navigator.pop(c);
                    Navigator.of(context).push(MaterialPageRoute(builder: (_) => a.$4()));
                  },
                  child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
                    CircleAvatar(radius: 22, backgroundColor: a.$3.withValues(alpha: .12), child: Icon(a.$1, color: a.$3)),
                    const SizedBox(height: 8),
                    Padding(padding: const EdgeInsets.symmetric(horizontal: 4), child: Text(a.$2, textAlign: TextAlign.center, maxLines: 2, style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w700))),
                  ]),
                ),
              ),
          ],
        ),
      ]),
    ),
  );
}
