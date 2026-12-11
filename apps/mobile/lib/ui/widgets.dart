import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../core/db.dart';
import '../core/format.dart';
import '../core/store.dart';
import '../core/strings.dart';

const kGreen = Color(0xFF0F4C3A);
const kGreenSoft = Color(0xFFE3EFE9);
const kGold = Color(0xFFF2A516);
const kPaper = Color(0xFFF7F1E3);
const kInk = Color(0xFF24322C);
const kMuted = Color(0xFF66736C);
const kRed = Color(0xFFC0392B);
const kLine = Color(0xFFEAE1CC);

ThemeData kasibTheme() {
  final scheme = ColorScheme.fromSeed(seedColor: kGreen, primary: kGreen, secondary: kGold, surface: Colors.white, error: kRed);
  final base = ThemeData(useMaterial3: true, colorScheme: scheme, fontFamily: 'Vazirmatn', scaffoldBackgroundColor: kPaper);
  return base.copyWith(
    appBarTheme: const AppBarTheme(backgroundColor: kPaper, foregroundColor: kInk, elevation: 0, scrolledUnderElevation: 0, centerTitle: false,
        titleTextStyle: TextStyle(fontFamily: 'Vazirmatn', fontSize: 20, fontWeight: FontWeight.w800, color: kInk)),
    cardTheme: CardThemeData(color: Colors.white, elevation: 0, margin: EdgeInsets.zero, shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20), side: const BorderSide(color: kLine))),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: Colors.white,
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
      border: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: const BorderSide(color: kLine)),
      enabledBorder: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: const BorderSide(color: kLine)),
      focusedBorder: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: const BorderSide(color: kGreen, width: 2)),
    ),
    filledButtonTheme: FilledButtonThemeData(style: FilledButton.styleFrom(minimumSize: const Size(64, 52), shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
        textStyle: const TextStyle(fontFamily: 'Vazirmatn', fontSize: 16, fontWeight: FontWeight.w700))),
    outlinedButtonTheme: OutlinedButtonThemeData(style: OutlinedButton.styleFrom(minimumSize: const Size(64, 48), shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
        side: const BorderSide(color: kLine), foregroundColor: kInk)),
    chipTheme: base.chipTheme.copyWith(shape: const StadiumBorder(side: BorderSide(color: kLine)), backgroundColor: Colors.white, selectedColor: kGreenSoft),
    navigationBarTheme: NavigationBarThemeData(backgroundColor: Colors.white, indicatorColor: kGreenSoft, height: 68,
        labelTextStyle: WidgetStateProperty.all(const TextStyle(fontFamily: 'Vazirmatn', fontSize: 12, fontWeight: FontWeight.w700))),
    dividerTheme: const DividerThemeData(color: kLine, space: 1),
    listTileTheme: const ListTileThemeData(contentPadding: EdgeInsets.symmetric(horizontal: 16)),
  );
}

void snack(BuildContext context, String message, {bool error = false}) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(message), backgroundColor: error ? kRed : kInk, behavior: SnackBarBehavior.floating));
}

/// "1,250 AFN" in the color of who owes whom: green when they owe the business, red when the business owes.
class Amount extends StatelessWidget {
  const Amount(this.cents, this.code, {super.key, this.style, this.colored = true, this.signed = false});
  final int cents;
  final String code;
  final TextStyle? style;
  final bool colored;
  final bool signed;

  @override
  Widget build(BuildContext context) {
    final color = !colored || cents == 0 ? kInk : (cents > 0 ? kGreen : kRed);
    return Text('${money(signed ? cents : cents.abs(), signed: signed)} $code', textDirection: TextDirection.ltr,
        style: (style ?? const TextStyle(fontWeight: FontWeight.w700)).copyWith(color: color, fontFeatures: const [FontFeature.tabularFigures()]));
  }
}

/// The balances of a party, one chip per currency, with "owes you" / "you owe".
class Balances extends StatelessWidget {
  const Balances(this.balances, {super.key, this.money = false, this.compact = false});
  final Map<int, int> balances;
  final bool money;
  final bool compact;

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    if (balances.isEmpty) return Text(tr('settled'), style: const TextStyle(color: kMuted, fontSize: 13));
    return Wrap(spacing: 6, runSpacing: 4, alignment: WrapAlignment.end, children: [
      for (final e in balances.entries)
        Column(crossAxisAlignment: CrossAxisAlignment.end, mainAxisSize: MainAxisSize.min, children: [
          Amount(e.value, s.code(e.key), colored: !money),
          if (!compact && !money) Text(e.value > 0 ? tr('owes_you') : tr('you_owe_him'), style: TextStyle(fontSize: 11, color: e.value > 0 ? kGreen : kRed)),
        ]),
    ]);
  }
}

class StatusBadge extends StatelessWidget {
  const StatusBadge(this.status, {super.key, this.cancelled = false});
  final String? status;
  final bool cancelled;

  @override
  Widget build(BuildContext context) {
    String? text;
    Color color = kMuted;
    IconData icon = Icons.schedule;
    if (cancelled) {
      text = tr('status_cancelled');
      icon = Icons.block;
    } else {
      switch (status) {
        case 'pending' || 'sent':
          text = tr('status_pending');
          color = const Color(0xFFB7791F);
          icon = Icons.cloud_upload_outlined;
        case 'error':
          text = tr('status_error');
          color = kRed;
          icon = Icons.error_outline;
        case 'conflict':
          text = tr('status_conflict');
          color = kRed;
          icon = Icons.call_split;
        case 'cancel_pending':
          text = tr('status_cancel_pending');
          icon = Icons.hourglass_top;
      }
    }
    if (text == null) return const SizedBox.shrink();
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
      decoration: BoxDecoration(color: color.withValues(alpha: .1), borderRadius: BorderRadius.circular(20)),
      child: Row(mainAxisSize: MainAxisSize.min, children: [Icon(icon, size: 13, color: color), const SizedBox(width: 4), Text(text, style: TextStyle(fontSize: 11.5, color: color, fontWeight: FontWeight.w700))]),
    );
  }
}

/// Whether the copy on the device is up to date, and a tap to sync now.
/// The language, always at hand: Dari, Pashto or English.
class LanguageButton extends StatelessWidget {
  const LanguageButton({super.key});

  @override
  Widget build(BuildContext context) => PopupMenuButton<String>(
        tooltip: tr('language'),
        icon: const Icon(Icons.translate, color: kGreen),
        initialValue: lang,
        onSelected: (code) async {
          await Db.setMeta('lang_chosen', '1');
          await Store.i.setLanguage(code);
        },
        itemBuilder: (_) => const [
          PopupMenuItem(value: 'fa', child: Text('دری')),
          PopupMenuItem(value: 'ps', child: Text('پښتو')),
          PopupMenuItem(value: 'en', child: Text('English')),
        ],
      );
}

class SyncChip extends StatelessWidget {
  const SyncChip({super.key});

  @override
  Widget build(BuildContext context) {
    final s = Store.i;
    String text;
    IconData icon;
    Color color = kGreen;
    if (s.syncing) {
      text = tr('syncing');
      icon = Icons.sync;
    } else if (s.offline) {
      text = s.waiting > 0 ? '${tr('offline')} · ${tr('waiting_n', {'n': s.waiting})}' : tr('offline');
      icon = Icons.cloud_off;
      color = const Color(0xFFB7791F);
    } else if (s.waiting > 0) {
      text = tr('waiting_n', {'n': s.waiting});
      icon = Icons.cloud_upload_outlined;
      color = const Color(0xFFB7791F);
    } else {
      text = tr('synced_ago', {'when': ago(s.lastSync)});
      icon = Icons.cloud_done_outlined;
    }
    return Semantics(
      button: true,
      label: '$text. ${tr('sync_now')}',
      child: InkWell(
        borderRadius: BorderRadius.circular(30),
        onTap: () => s.sync(),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 7),
          decoration: BoxDecoration(color: color.withValues(alpha: .1), borderRadius: BorderRadius.circular(30)),
          child: Row(mainAxisSize: MainAxisSize.min, children: [
            s.syncing ? SizedBox(width: 14, height: 14, child: CircularProgressIndicator(strokeWidth: 2, color: color)) : Icon(icon, size: 16, color: color),
            const SizedBox(width: 6),
            Flexible(child: Text(text, overflow: TextOverflow.ellipsis, style: TextStyle(fontSize: 12.5, color: color, fontWeight: FontWeight.w700))),
          ]),
        ),
      ),
    );
  }
}

String ago(DateTime? when) {
  if (when == null) return tr('never');
  final d = DateTime.now().difference(when);
  if (d.inMinutes < 1) return tr('just_now');
  if (d.inHours < 1) return tr('minutes_ago', {'n': d.inMinutes});
  if (d.inDays < 1) return tr('hours_ago', {'n': d.inHours});
  return tr('days_ago', {'n': d.inDays});
}

class EmptyState extends StatelessWidget {
  const EmptyState(this.text, {super.key, this.icon = Icons.inbox_outlined, this.action});
  final String text;
  final IconData icon;
  final Widget? action;

  @override
  Widget build(BuildContext context) => Center(
        child: Padding(
          padding: const EdgeInsets.all(32),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Icon(icon, size: 48, color: kMuted.withValues(alpha: .5)),
            const SizedBox(height: 12),
            Text(text, textAlign: TextAlign.center, style: const TextStyle(color: kMuted)),
            if (action != null) ...[const SizedBox(height: 16), action!],
          ]),
        ),
      );
}

class SectionTitle extends StatelessWidget {
  const SectionTitle(this.text, {super.key, this.trailing});
  final String text;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.fromLTRB(4, 18, 4, 8),
        child: Row(children: [
          Expanded(child: Text(text, style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800, color: kInk))),
          if (trailing != null) trailing!,
        ]),
      );
}

/// Digits in any script, with thousands separators shown while typing is not forced: what is typed stays.
class AmountField extends StatelessWidget {
  const AmountField({super.key, required this.controller, required this.label, this.suffix, this.onChanged, this.places = 2, this.autofocus = false, this.validator});
  final TextEditingController controller;
  final String label;
  final String? suffix;
  final ValueChanged<String>? onChanged;
  final int places;
  final bool autofocus;
  final FormFieldValidator<String>? validator;

  @override
  Widget build(BuildContext context) => TextFormField(
        controller: controller,
        autofocus: autofocus,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'[0-9۰-۹٠-٩.,٫٬]'))],
        textDirection: TextDirection.ltr,
        style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
        decoration: InputDecoration(labelText: label, suffix: suffix == null ? null : Padding(padding: const EdgeInsets.symmetric(horizontal: 8), child: Text(suffix!, style: const TextStyle(color: kMuted, fontWeight: FontWeight.w700, fontSize: 14)))),
        onChanged: onChanged,
        validator: validator ?? (v) => (parseScaled(v, places) ?? 0) > 0 ? null : tr('bad_amount'),
      );
}

/// A field that opens a list to choose from (accounts, money, items).
class PickField extends StatelessWidget {
  const PickField({super.key, required this.label, required this.value, required this.onTap, this.icon, this.error, this.trailing});
  final String label;
  final String? value;
  final VoidCallback onTap;
  final IconData? icon;
  final String? error;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) => InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(14),
        child: InputDecorator(
          decoration: InputDecoration(labelText: label, errorText: error, prefixIcon: icon == null ? null : Icon(icon), suffixIcon: const Icon(Icons.unfold_more)),
          isEmpty: value == null || value!.isEmpty,
          child: Row(children: [Expanded(child: Text(value ?? '', style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w600), overflow: TextOverflow.ellipsis)), if (trailing != null) trailing!]),
        ),
      );
}

/// The day a paper is dated: today by default, never in the future.
class DateField extends StatelessWidget {
  const DateField({super.key, required this.value, required this.onChanged, this.label});
  final String value;
  final ValueChanged<String> onChanged;
  final String? label;

  @override
  Widget build(BuildContext context) => PickField(
        label: label ?? tr('date'),
        value: value == todayIso() ? '${tr('today')} · ${Store.i.date(value)}' : Store.i.date(value),
        icon: Icons.event_outlined,
        onTap: () async {
          final now = DateTime.now();
          final picked = await showDatePicker(context: context, initialDate: parseIso(value), firstDate: DateTime(now.year - 2), lastDate: now, helpText: label ?? tr('date'));
          if (picked != null) onChanged(isoDate(picked));
        },
      );
}

/// A list to choose from, with a search box, in a sheet from the bottom.
Future<T?> pickFrom<T>(BuildContext context, {required String title, required Future<List<T>> Function(String search) load, required Widget Function(T) tile, Widget? footer}) {
  return showModalBottomSheet<T>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    backgroundColor: kPaper,
    shape: const RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(24))),
    builder: (context) => _Picker<T>(title: title, load: load, tile: tile, footer: footer),
  );
}

class _Picker<T> extends StatefulWidget {
  const _Picker({required this.title, required this.load, required this.tile, this.footer});
  final String title;
  final Future<List<T>> Function(String) load;
  final Widget Function(T) tile;
  final Widget? footer;

  @override
  State<_Picker<T>> createState() => _PickerState<T>();
}

class _PickerState<T> extends State<_Picker<T>> {
  String search = '';
  List<T> rows = [];

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final r = await widget.load(search);
    if (mounted) setState(() => rows = r);
  }

  @override
  Widget build(BuildContext context) => DraggableScrollableSheet(
        expand: false,
        initialChildSize: .85,
        maxChildSize: .95,
        builder: (context, scroll) => Column(children: [
          const SizedBox(height: 8),
          Container(width: 40, height: 4, decoration: BoxDecoration(color: kLine, borderRadius: BorderRadius.circular(2))),
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: Row(children: [
              Expanded(child: Text(widget.title, style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800))),
              IconButton(tooltip: tr('close'), onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close)),
            ]),
          ),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: TextField(
              autofocus: false,
              decoration: InputDecoration(hintText: tr('search'), prefixIcon: const Icon(Icons.search)),
              onChanged: (v) {
                search = v;
                _load();
              },
            ),
          ),
          if (widget.footer != null) widget.footer!,
          const SizedBox(height: 6),
          Expanded(
            child: rows.isEmpty
                ? EmptyState(tr('nothing_yet'))
                : ListView.separated(controller: scroll, itemCount: rows.length, separatorBuilder: (_, i) => const Divider(indent: 16, endIndent: 16), itemBuilder: (_, i) => widget.tile(rows[i])),
          ),
        ]),
      );
}

Future<Party?> pickParty(BuildContext context, {String type = 'party', Widget? footer}) => pickFrom<Party>(
      context,
      title: tr('choose_party'),
      footer: footer,
      load: (q) => Store.i.parties(groupType: type, search: q),
      tile: (p) => ListTile(
        leading: CircleAvatar(backgroundColor: kGreenSoft, foregroundColor: kGreen, child: Text(p.name.isEmpty ? '?' : p.name.characters.first)),
        title: Text(p.name, style: const TextStyle(fontWeight: FontWeight.w700)),
        subtitle: Text([Store.i.group(p.groupId)?.name ?? '', if (p.phone.isNotEmpty) ltr(p.phone)].join(' · ')),
        trailing: Balances(p.balances, compact: true),
        onTap: () => Navigator.pop(context, p),
      ),
    );

Future<MoneyAccount?> pickMoney(BuildContext context, {int? currencyId, int? except}) => pickFrom<MoneyAccount>(
      context,
      title: tr('choose_money'),
      load: (q) async => (await Store.i.moneyAccounts(currencyId: currencyId))
          .where((m) => m.accountId != except && (q.isEmpty || m.name.toLowerCase().contains(q.toLowerCase()) || Store.i.code(m.currencyId).toLowerCase().contains(q.toLowerCase())))
          .toList(),
      tile: (m) => ListTile(
        leading: CircleAvatar(backgroundColor: kGreenSoft, foregroundColor: kGreen, child: Icon(m.groupKey == 'bank' ? Icons.account_balance : (m.groupKey == 'saraf' ? Icons.storefront : Icons.payments_outlined))),
        title: Text(m.name, style: const TextStyle(fontWeight: FontWeight.w700)),
        subtitle: Text(Store.i.code(m.currencyId)),
        trailing: Amount(m.cents, Store.i.code(m.currencyId), colored: false),
        onTap: () => Navigator.pop(context, m),
      ),
    );

Future<bool> confirm(BuildContext context, String text, {String? ok, bool danger = false}) async {
  final r = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      content: Text(text),
      actions: [
        TextButton(onPressed: () => Navigator.pop(c, false), child: Text(tr('back'))),
        FilledButton(style: danger ? FilledButton.styleFrom(backgroundColor: kRed) : null, onPressed: () => Navigator.pop(c, true), child: Text(ok ?? tr('ok'))),
      ],
    ),
  );
  return r == true;
}

/// A page with a form and one big button at the bottom.
class FormPage extends StatelessWidget {
  const FormPage({super.key, required this.title, required this.formKey, required this.children, required this.onSave, this.saving = false, this.saveLabel});
  final String title;
  final GlobalKey<FormState> formKey;
  final List<Widget> children;
  final VoidCallback onSave;
  final bool saving;
  final String? saveLabel;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(title)),
        body: Form(
          key: formKey,
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 640),
              child: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 120), children: [
                for (final c in children) Padding(padding: const EdgeInsets.only(bottom: 14), child: c),
              ]),
            ),
          ),
        ),
        bottomNavigationBar: SafeArea(
          child: Padding(
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
            child: Align(
              heightFactor: 1,
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 640),
                child: FilledButton.icon(
                  onPressed: saving
                      ? null
                      : () {
                          final why = Store.i.blockReason;
                          if (why != null) {
                            snack(context, why, error: true);
                            return;
                          }
                          onSave();
                        },
                  icon: const Icon(Icons.check),
                  label: Text(saveLabel ?? tr('save')),
                ),
              ),
            ),
          ),
        ),
      );
}

/// A screen that reads the copy on the device again whenever it changes (a sync, a new paper).
mixin Reloads<T extends StatefulWidget> on State<T> {
  Future<void> reload();

  void _changed() {
    if (mounted) reload();
  }

  @override
  void initState() {
    super.initState();
    Store.i.addListener(_changed);
    reload();
  }

  @override
  void dispose() {
    Store.i.removeListener(_changed);
    super.dispose();
  }
}

/// A page that is at most so wide on a big screen.
class Narrow extends StatelessWidget {
  const Narrow({super.key, required this.child, this.width = 760});
  final Widget child;
  final double width;

  @override
  Widget build(BuildContext context) => Center(child: ConstrainedBox(constraints: BoxConstraints(maxWidth: width), child: child));
}
