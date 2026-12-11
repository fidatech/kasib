import 'dart:convert';
import 'dart:io';

import 'package:http/http.dart' as http;

import 'strings.dart';

/// Why a call to the server did not work, in words the user can read.
class ApiError implements Exception {
  ApiError(this.message, {this.status = 0, this.signedOut = false, this.locked = false, this.twoStep = false, this.offline = false});

  final String message;
  final int status;
  final bool signedOut;
  final bool locked;
  final bool twoStep;
  final bool offline;

  @override
  String toString() => message;
}

/// The server of one business: https://<business>/api/app/...
class Api {
  Api(this.host, [this.token]);

  final String host;
  String? token;

  static const _timeout = Duration(seconds: 40);

  /// "mystore", "mystore.kasib.af", "https://mystore.kasib.af/login" all become "mystore.kasib.af".
  static String normalizeHost(String input) {
    var h = input.trim().toLowerCase();
    h = h.replaceFirst(RegExp(r'^https?://'), '');
    h = h.split('/').first.split('?').first;
    if (h.isEmpty) return h;
    if (!h.contains('.')) h = '$h.kasib.af';
    return h;
  }

  Uri _uri(String path, [Map<String, String>? query]) {
    final name = host.split(':').first;
    final local = name == 'localhost' || name.startsWith('127.') || name == '10.0.2.2' || name.endsWith('.test');
    return Uri(scheme: local ? 'http' : 'https', host: host.split(':').first, port: host.contains(':') ? int.parse(host.split(':').last) : null, path: '/api/app/$path', queryParameters: query);
  }

  Map<String, String> get _headers => {
        'Accept': 'application/json',
        'Content-Type': 'application/json',
        'User-Agent': 'KasibApp/2 (${Platform.operatingSystem})',
        if (token != null) 'Authorization': 'Bearer $token',
        'X-Kasib-Lang': lang,
      };

  /// A file (a picture): its bytes, or null when the server has none.
  Future<List<int>?> bytes(String path, [Map<String, String>? query]) async {
    try {
      final r = await http.get(_uri(path, query), headers: _headers).timeout(const Duration(seconds: 30));
      return r.statusCode == 200 ? r.bodyBytes : null;
    } catch (_) {
      return null;
    }
  }

  Future<Map<String, dynamic>> get(String path, [Map<String, String>? query]) => _send(() => http.get(_uri(path, query), headers: _headers));

  Future<Map<String, dynamic>> post(String path, Map<String, dynamic> body) => _send(() => http.post(_uri(path), headers: _headers, body: jsonEncode(body)));

  Future<Map<String, dynamic>> _send(Future<http.Response> Function() call) async {
    http.Response r;
    try {
      r = await call().timeout(_timeout);
    } on SocketException {
      throw ApiError('offline', offline: true);
    } on HandshakeException {
      throw ApiError('offline', offline: true);
    } on http.ClientException {
      throw ApiError('offline', offline: true);
    } catch (e) {
      if (e.toString().contains('TimeoutException')) throw ApiError('offline', offline: true);
      rethrow;
    }
    Map<String, dynamic> body = {};
    try {
      final decoded = jsonDecode(utf8.decode(r.bodyBytes));
      if (decoded is Map<String, dynamic>) body = decoded;
    } catch (_) {
      // a page instead of JSON: the server is being updated (503) or something in between answered
      throw ApiError(r.statusCode == 503 ? 'updating' : 'Error ${r.statusCode}', status: r.statusCode, offline: r.statusCode == 503 || r.statusCode >= 500);
    }
    if (r.statusCode >= 200 && r.statusCode < 300) return body;
    var message = (body['message'] ?? 'Error ${r.statusCode}').toString();
    final errors = body['errors'];
    if (errors is Map && errors.isNotEmpty) {
      final first = errors.values.first;
      if (first is List && first.isNotEmpty) message = first.first.toString();
    }
    throw ApiError(message, status: r.statusCode, signedOut: body['signed_out'] == true || r.statusCode == 401, locked: body['locked'] == true, twoStep: body['two_step'] == true, offline: r.statusCode >= 500);
  }
}
