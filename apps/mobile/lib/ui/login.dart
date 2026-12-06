import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../core/api.dart';
import '../core/db.dart';
import '../core/store.dart';
import '../core/strings.dart';
import 'widgets.dart';

/// The first time on a device: the address of the business, the email and the password.
class LoginPage extends StatefulWidget {
  const LoginPage({super.key});

  @override
  State<LoginPage> createState() => _LoginPageState();
}

class _LoginPageState extends State<LoginPage> {
  final _form = GlobalKey<FormState>();
  final _host = TextEditingController();
  final _email = TextEditingController();
  final _password = TextEditingController();
  final _code = TextEditingController();
  bool _busy = false;
  bool _twoStep = false;
  bool _hide = true;
  String? _error;

  @override
  void initState() {
    super.initState();
    Db.meta('last_host').then((h) {
      if (h != null && mounted) setState(() => _host.text = h);
    });
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await Db.setMeta('last_host', _host.text.trim());
      await Store.i.signIn(_host.text, _email.text, _password.text, code: _twoStep ? _code.text.trim() : null);
      await Db.setMeta('last_host', _host.text.trim());
    } on ApiError catch (e) {
      setState(() {
        _twoStep = _twoStep || e.twoStep;
        _error = e.offline ? tr('cannot_reach') : (e.locked ? tr('locked') : e.message);
      });
    } catch (e) {
      setState(() => _error = tr('cannot_reach'));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: Form(
                key: _form,
                child: AutofillGroup(
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    Align(
                      alignment: AlignmentDirectional.centerEnd,
                      child: SegmentedButton<String>(
                        segments: const [ButtonSegment(value: 'fa', label: Text('دری')), ButtonSegment(value: 'ps', label: Text('پښتو')), ButtonSegment(value: 'en', label: Text('EN'))],
                        selected: {lang},
                        showSelectedIcon: false,
                        onSelectionChanged: (v) async {
                          await Db.setMeta('lang_chosen', '1');
                          await Store.i.setLanguage(v.first);
                        },
                      ),
                    ),
                    const SizedBox(height: 28),
                    Center(child: ClipRRect(borderRadius: BorderRadius.circular(22), child: Image.asset('assets/logo.png', width: 84, height: 84))),
                    const SizedBox(height: 16),
                    Text(tr('app'), textAlign: TextAlign.center, style: const TextStyle(fontSize: 30, fontWeight: FontWeight.w800, color: kGreen)),
                    Text(tr('welcome'), textAlign: TextAlign.center, style: const TextStyle(color: kMuted, fontSize: 15)),
                    const SizedBox(height: 28),
                    TextFormField(
                      controller: _host,
                      keyboardType: TextInputType.url,
                      textDirection: TextDirection.ltr,
                      autocorrect: false,
                      decoration: InputDecoration(labelText: tr('business_address'), hintText: tr('business_hint'), prefixIcon: const Icon(Icons.storefront_outlined)),
                      validator: (v) => (v ?? '').trim().isEmpty ? tr('required') : null,
                    ),
                    const SizedBox(height: 14),
                    TextFormField(
                      controller: _email,
                      keyboardType: TextInputType.emailAddress,
                      textDirection: TextDirection.ltr,
                      autocorrect: false,
                      autofillHints: const [AutofillHints.email, AutofillHints.username],
                      decoration: InputDecoration(labelText: tr('email'), prefixIcon: const Icon(Icons.alternate_email)),
                      validator: (v) => (v ?? '').contains('@') ? null : tr('required'),
                    ),
                    const SizedBox(height: 14),
                    TextFormField(
                      controller: _password,
                      obscureText: _hide,
                      textDirection: TextDirection.ltr,
                      autofillHints: const [AutofillHints.password],
                      decoration: InputDecoration(
                        labelText: tr('password'),
                        prefixIcon: const Icon(Icons.lock_outline),
                        suffixIcon: IconButton(tooltip: tr('password'), icon: Icon(_hide ? Icons.visibility_outlined : Icons.visibility_off_outlined), onPressed: () => setState(() => _hide = !_hide)),
                      ),
                      validator: (v) => (v ?? '').isEmpty ? tr('required') : null,
                      onFieldSubmitted: (_) => _submit(),
                    ),
                    if (_twoStep) ...[
                      const SizedBox(height: 14),
                      TextFormField(
                        controller: _code,
                        keyboardType: TextInputType.number,
                        textDirection: TextDirection.ltr,
                        autofocus: true,
                        autofillHints: const [AutofillHints.oneTimeCode],
                        decoration: InputDecoration(labelText: tr('two_step_code'), prefixIcon: const Icon(Icons.pin_outlined)),
                        validator: (v) => (v ?? '').trim().length < 6 ? tr('required') : null,
                      ),
                    ],
                    if (_error != null) ...[
                      const SizedBox(height: 14),
                      Container(
                        padding: const EdgeInsets.all(12),
                        decoration: BoxDecoration(color: kRed.withValues(alpha: .08), borderRadius: BorderRadius.circular(12)),
                        child: Text(_error!, style: const TextStyle(color: kRed)),
                      ),
                    ],
                    const SizedBox(height: 22),
                    FilledButton(
                      onPressed: _busy ? null : _submit,
                      child: _busy
                          ? Row(mainAxisSize: MainAxisSize.min, children: [const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white)), const SizedBox(width: 10), Text(tr('first_sync'))])
                          : Text(tr('sign_in')),
                    ),
                    const SizedBox(height: 14),
                    Text(tr('need_internet_first'), textAlign: TextAlign.center, style: const TextStyle(color: kMuted, fontSize: 12.5)),
                    const SizedBox(height: 8),
                    TextButton(onPressed: () => launchUrl(Uri.parse('https://kasib.af/register'), mode: LaunchMode.externalApplication), child: Text(tr('no_account'), textAlign: TextAlign.center)),
                  ]),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
