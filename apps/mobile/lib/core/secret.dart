import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// The remembered password, in the protected storage of Android (the keystore of the phone),
/// never in the file of the books.
class Secret {
  static const _store = FlutterSecureStorage(aOptions: AndroidOptions(encryptedSharedPreferences: true));
  static const _key = 'kasib_password';

  static Future<String?> password() async {
    try {
      return await _store.read(key: _key);
    } catch (_) {
      return null;
    }
  }

  static Future<void> remember(String? password) async {
    try {
      if (password == null || password.isEmpty) {
        await _store.delete(key: _key);
      } else {
        await _store.write(key: _key, value: password);
      }
    } catch (_) {}
  }
}
