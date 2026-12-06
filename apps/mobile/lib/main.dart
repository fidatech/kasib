import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'core/db.dart';
import 'core/store.dart';
import 'core/strings.dart';
import 'ui/login.dart';
import 'ui/shell.dart';
import 'ui/widgets.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await Db.open();
  await Store.i.load();
  runApp(const KasibApp());
}

class KasibApp extends StatefulWidget {
  const KasibApp({super.key});

  @override
  State<KasibApp> createState() => _KasibAppState();
}

class _KasibAppState extends State<KasibApp> with WidgetsBindingObserver {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    // coming back to the app: bring what changed meanwhile
    if (state == AppLifecycleState.resumed) Store.i.sync();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
        listenable: Store.i,
        builder: (context, _) => MaterialApp(
          title: tr('app'),
          debugShowCheckedModeBanner: false,
          theme: kasibTheme(),
          // Dari and Pashto read right to left; Material has its words in Persian for both
          locale: Locale(lang == 'en' ? 'en' : 'fa'),
          supportedLocales: const [Locale('en'), Locale('fa')],
          localizationsDelegates: GlobalMaterialLocalizations.delegates,
          builder: (context, child) => Directionality(textDirection: isRtl ? TextDirection.rtl : TextDirection.ltr, child: child!),
          home: Store.i.signedIn ? const Shell() : const LoginPage(),
        ),
      );
}
