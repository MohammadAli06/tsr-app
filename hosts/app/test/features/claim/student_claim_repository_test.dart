import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/claim/models/student_claim.dart';
import 'package:the_strong_rope/features/claim/repositories/student_claim_repository.dart';

class _FakeApi implements ApiClient {
  final List<String> gets = [];
  final List<String> posts = [];
  Object answer = <String, dynamic>{};

  Future<T> _reply<T>() async {
    final value = answer;
    if (value is Exception) throw value;
    return value as T;
  }

  @override
  Future<T> get<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) {
    gets.add(path);
    return _reply<T>();
  }

  @override
  Future<T> post<T>(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) {
    posts.add(path);
    return _reply<T>();
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// The four calls behind the claim link (#1136), read from the API contract.
void main() {
  late _FakeApi api;
  late StudentClaimRepository repo;

  setUp(() {
    api = _FakeApi();
    repo = StudentClaimRepository(apiClient: api);
  });

  group('inspect', () {
    test('a valid claim carries the extra student and their classes', () async {
      api.answer = {
        'state': 'valid',
        'extra': {
          'name': 'Extra Eve',
          'classes': [
            {'id': 27, 'code': 'AY-7', 'name': 'Sulsi', 'current': true},
            {'id': 9, 'code': 'MB-1', 'name': 'Old', 'current': false},
          ],
        },
      };

      final preview = await repo.inspect('abc123');

      expect(api.gets.single, '/claims/abc123');
      expect(preview.state, 'valid');
      expect(preview.extraName, 'Extra Eve');
      expect(preview.classes.map((c) => c.code), ['AY-7', 'MB-1']);
      expect(preview.classes.last.current, isFalse);
    });

    test('any other state carries nothing about anyone', () async {
      api.answer = {'state': 'used', 'extra': null};

      final preview = await repo.inspect('abc123');

      expect(preview.state, 'used');
      expect(preview.extraName, isNull);
      expect(preview.classes, isEmpty);
    });

    test('the code is escaped in the path', () async {
      api.answer = {'state': 'not_found'};

      await repo.inspect('a/b');

      expect(api.gets.single, '/claims/a%2Fb');
    });
  });

  group('accept', () {
    test('linked and waiting are the two answers', () async {
      api.answer = {'state': 'linked'};
      expect(await repo.accept('abc123'), ClaimOutcome.linked);
      expect(api.posts.single, '/claims/abc123/accept');

      api.answer = {'state': 'waiting'};
      expect(await repo.accept('abc123'), ClaimOutcome.waiting);
    });

    test('an answer it does not know is an error, not a success', () async {
      api.answer = {'state': 'surprise'};

      expect(() => repo.accept('abc123'), throwsA(isA<ApiException>()));
    });

    test('a refusal is passed on as the server sent it', () async {
      api.answer = ApiException('gone', 410, body: const {'code': 'expired'});

      expect(
        () => repo.accept('abc123'),
        throwsA(isA<ApiException>().having((e) => e.statusCode, 'status', 410)),
      );
    });
  });

  group('share and state', () {
    test('share returns the code, link and expiry', () async {
      api.answer = {
        'code': 'abc123',
        'url': 'https://account.thestrongrope.com/claim/abc123',
        'expiresAt': '2026-12-06T10:00:00+00:00',
      };

      final share = await repo.share(5001);

      expect(api.posts.single, '/admin/extra-students/5001/claim-link');
      expect(share.url, 'https://account.thestrongrope.com/claim/abc123');
      expect(share.expiresAt, DateTime.utc(2026, 12, 6, 10));
    });

    test('a time without a zone is read as UTC, as the API sends it', () async {
      api.answer = {
        'code': 'abc123',
        'url': 'https://account.thestrongrope.com/claim/abc123',
        'expiresAt': '2026-12-06T12:00:00',
      };
      expect((await repo.share(5001)).expiresAt, DateTime.utc(2026, 12, 6, 12));

      api.answer = {'state': 'valid', 'expiresAt': '2026-12-06T12:00:00'};
      expect((await repo.state(5001)).expiresAt, DateTime.utc(2026, 12, 6, 12));
    });

    test('state reads none, valid, expired and waiting', () async {
      api.answer = {'state': 'none', 'expiresAt': null, 'claimedByToken': null};
      expect((await repo.state(5001)).state, ClaimLinkState.none);
      expect(api.gets.single, '/admin/extra-students/5001/claim-link');

      api.answer = {
        'state': 'valid',
        'expiresAt': '2026-12-06T10:00:00+00:00',
        'claimedByToken': null,
      };
      final valid = await repo.state(5001);
      expect(valid.state, ClaimLinkState.valid);
      expect(valid.expiresAt, DateTime.utc(2026, 12, 6, 10));

      api.answer = {
        'state': 'expired',
        'expiresAt': '2026-11-01T10:00:00+00:00',
      };
      expect((await repo.state(5001)).state, ClaimLinkState.expired);

      api.answer = {'state': 'waiting', 'claimedByToken': 7001};
      final waiting = await repo.state(5001);
      expect(waiting.state, ClaimLinkState.waiting);
      expect(waiting.claimedByToken, 7001);
    });

    test('an unknown state reads as none', () async {
      api.answer = {'state': 'surprise'};

      expect((await repo.state(5001)).state, ClaimLinkState.none);
    });
  });
}
