import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

/// The code in a claim link is a credential (#1136): it must not reach
/// Crashlytics in a request path.
void main() {
  test('the code in a claim path is replaced, accept and inspect alike', () {
    expect(redactClaimCode('/claims/${'a' * 32}'), '/claims/{code}');
    expect(
      redactClaimCode('/claims/${'a' * 32}/accept'),
      '/claims/{code}/accept',
    );
  });

  test('a code that is not 32 hex is replaced too', () {
    expect(redactClaimCode('/claims/whatever%2Fx'), '/claims/{code}');
  });

  test(
    'a failed claim request reports no exception text that holds the code',
    () {
      final code = 'a' * 32;
      final error = DioException(
        requestOptions: RequestOptions(path: '/claims/$code/accept'),
        type: DioExceptionType.connectionError,
        error: HttpException(
          'Connection closed',
          uri: Uri.parse('https://mobile-api.example/claims/$code/accept'),
        ),
      );

      final reported = reportableApiError(
        error,
        'API POST /claims/{code}/accept',
      );

      expect(reported.toString(), isNot(contains(code)));
      expect(reported.toString(), contains('/claims/{code}/accept'));
    },
  );

  test('any other failed request is reported as the exception itself', () {
    final error = DioException(
      requestOptions: RequestOptions(path: '/classes/27'),
      type: DioExceptionType.connectionError,
    );

    expect(reportableApiError(error, 'API GET /classes/27'), same(error));
  });

  test('every other path is left as it is', () {
    for (final path in [
      '/me/children/link/abc',
      '/admin/extra-students/5001/claim-link',
      '/classes/27',
      '/claimsx/abc',
    ]) {
      expect(redactClaimCode(path), path);
    }
  });
}
