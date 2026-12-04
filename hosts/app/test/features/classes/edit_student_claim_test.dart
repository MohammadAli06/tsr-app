import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/claim/models/student_claim.dart';
import 'package:the_strong_rope/features/claim/providers/student_claim_provider.dart';
import 'package:the_strong_rope/features/claim/repositories/student_claim_repository.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_students_tab.dart';

Map<String, dynamic> _payload({
  required bool canLink,
  required bool extraStudent,
}) => {
  'class': {
    'id': 27,
    'code': 'AY-7',
    'name': 'Sulsi',
    'levelId': 4,
    'levelName': 'AMMAR',
    'gender': 1,
    'genderName': 'Gents',
    'teacher': 12757,
  },
  'tags': <dynamic>[],
  'schedules': <dynamic>[],
  'lookups': <String, dynamic>{},
  'can': {
    'update': true,
    'enrol': true,
    'setClassAdmin': false,
    'transfer': false,
    'link': canLink,
  },
  'students': [
    {'token': 5001, 'name': 'Extra Eve', 'extraStudent': extraStudent},
  ],
  'removedStudents': <dynamic>[],
  'mcqStudents': <dynamic>[],
  'transferHistory': null,
  'destinations': null,
};

class _FakeManage extends ClassManageRepository {
  final bool canLink;
  final bool extraStudent;

  _FakeManage({this.canLink = true, this.extraStudent = true});

  @override
  Future<ClassManagePayload> getManage(int classId) async =>
      ClassManagePayload.fromJson(
        _payload(canLink: canLink, extraStudent: extraStudent),
      );
}

class _FakeClaims extends StudentClaimRepository {
  ClaimState current = const ClaimState(state: ClaimLinkState.none);
  Object? shareFailure;
  int stateCalls = 0;
  final List<int> shared = [];

  @override
  Future<ClaimState> state(int extraToken) async {
    stateCalls++;
    return current;
  }

  @override
  Future<ClaimShare> share(int extraToken) async {
    final failure = shareFailure;
    if (failure != null) throw failure;
    shared.add(extraToken);
    current = ClaimState(
      state: ClaimLinkState.valid,
      expiresAt: DateTime.utc(2026, 12, 6, 12),
    );
    return ClaimShare(
      code: 'abc123',
      url: 'https://account.thestrongrope.com/claim/abc123',
      expiresAt: DateTime.utc(2026, 12, 6, 12),
    );
  }
}

const _shareLabel = 'Share claim link';
const _shareNewLabel = 'Share a new claim link';

Future<void> _open(
  WidgetTester tester,
  _FakeClaims claims, {
  bool canLink = true,
  bool extraStudent = true,
  List<String>? sheet,
}) async {
  await tester.pumpWidget(
    ProviderScope(
      retry: (_, _) => null,
      overrides: [
        classManageRepositoryProvider.overrideWithValue(
          _FakeManage(canLink: canLink, extraStudent: extraStudent),
        ),
        studentClaimRepositoryProvider.overrideWithValue(claims),
        claimShareSheetProvider.overrideWithValue((text) async {
          sheet?.add(text);
        }),
      ],
      child: MaterialApp(
        home: Scaffold(
          body: Consumer(
            builder: (context, ref, _) =>
                ref.watch(classManageProvider(27)).payload == null
                ? const SizedBox()
                : const ManageStudentsTab(classId: 27),
          ),
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
  await tester.tap(find.byType(PopupMenuButton<String>));
  await tester.pumpAndSettle();
  await tester.tap(find.text('Edit details'));
  await tester.pumpAndSettle();
}

/// The dialog scrolls: bring the button into view before tapping it.
Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

/// Edit student (#1136): a class admin who may already link shares a claim
/// link for an extra student, and sees where it stands.
void main() {
  late _FakeClaims claims;

  setUp(() => claims = _FakeClaims());

  testWidgets('the share button shows for an extra student to someone who '
      'may link, and nobody else', (tester) async {
    for (final (canLink, extra) in [
      (true, true),
      (true, false),
      (false, true),
      (false, false),
    ]) {
      await _open(tester, claims, canLink: canLink, extraStudent: extra);

      expect(
        find.text(_shareLabel),
        canLink && extra ? findsOneWidget : findsNothing,
        reason: 'canLink=$canLink extraStudent=$extra',
      );
      await tester.pumpWidget(const SizedBox());
    }
  });

  testWidgets('nothing is asked of the server when the button is not shown', (
    tester,
  ) async {
    await _open(tester, claims, canLink: false);

    expect(claims.stateCalls, 0);
  });

  testWidgets('sharing makes a link, opens the share sheet with it and shows '
      'the expiry date', (tester) async {
    final sheet = <String>[];
    await _open(tester, claims, sheet: sheet);

    await _tap(tester, find.text(_shareLabel));
    await tester.pumpAndSettle();

    expect(claims.shared, [5001]);
    expect(
      sheet.single,
      contains('https://account.thestrongrope.com/claim/abc123'),
    );
    expect(find.textContaining('Expires on 6 Dec 2026'), findsOneWidget);
    expect(find.text(_shareNewLabel), findsOneWidget);
  });

  testWidgets('a link that is still valid shows its expiry date', (
    tester,
  ) async {
    claims.current = ClaimState(
      state: ClaimLinkState.valid,
      expiresAt: DateTime.utc(2026, 12, 6, 12),
    );
    await _open(tester, claims);

    expect(find.textContaining('Expires on 6 Dec 2026'), findsOneWidget);
    expect(find.text(_shareNewLabel), findsOneWidget);
  });

  testWidgets('an expired unused link says so and offers a new one', (
    tester,
  ) async {
    claims.current = ClaimState(
      state: ClaimLinkState.expired,
      expiresAt: DateTime.utc(2026, 11, 1, 12),
    );
    final sheet = <String>[];
    await _open(tester, claims, sheet: sheet);

    expect(find.textContaining('expired unused'), findsOneWidget);

    await _tap(tester, find.text(_shareNewLabel));
    await tester.pumpAndSettle();

    expect(claims.shared, [5001]);
    expect(sheet, hasLength(1));
    expect(find.textContaining('Expires on 6 Dec 2026'), findsOneWidget);
  });

  testWidgets('a waiting claim shows the member and opens Link with their '
      'token filled in', (tester) async {
    claims.current = const ClaimState(
      state: ClaimLinkState.waiting,
      claimedByToken: 7001,
    );
    await _open(tester, claims);

    expect(find.textContaining('7001'), findsOneWidget);

    await _tap(tester, find.text('Link this member'));
    await tester.pumpAndSettle();

    final field = tester.widget<TextField>(
      find.byKey(const Key('link-token-field')),
    );
    expect(field.controller!.text, '7001');
    expect(
      tester.widget<FilledButton>(find.byKey(const Key('link-find'))).onPressed,
      isNotNull,
    );
  });

  testWidgets('the plain Link button opens with the token empty', (
    tester,
  ) async {
    await _open(tester, claims);

    await _tap(tester, find.text('Link to an existing member'));
    await tester.pumpAndSettle();

    final field = tester.widget<TextField>(
      find.byKey(const Key('link-token-field')),
    );
    expect(field.controller!.text, isEmpty);
  });

  testWidgets('a failed share says so and keeps the button', (tester) async {
    claims.shareFailure = ApiException('offline', 0);
    await _open(tester, claims);

    await _tap(tester, find.text(_shareLabel));
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('claim-share-error')), findsOneWidget);
    expect(find.text(_shareLabel), findsOneWidget);
  });

  testWidgets('offline when reading the state: Try again reads it again', (
    tester,
  ) async {
    claims.current = const ClaimState(state: ClaimLinkState.none);
    var calls = 0;
    final failing = _FailingOnce(claims, () => calls++);
    await _open(tester, failing);

    expect(find.text('Try again'), findsOneWidget);
    expect(find.text(_shareLabel), findsNothing);

    await _tap(tester, find.text('Try again'));
    await tester.pumpAndSettle();

    expect(find.text(_shareLabel), findsOneWidget);
    expect(calls, 2);
  });
}

class _FailingOnce extends _FakeClaims {
  final _FakeClaims inner;
  final void Function() onCall;

  _FailingOnce(this.inner, this.onCall);

  @override
  Future<ClaimState> state(int extraToken) async {
    onCall();
    if (stateCalls++ == 0) throw ApiException('offline', 0);
    return inner.current;
  }
}
