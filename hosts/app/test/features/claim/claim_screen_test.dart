import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/claim/models/student_claim.dart';
import 'package:the_strong_rope/features/claim/providers/student_claim_provider.dart';
import 'package:the_strong_rope/features/claim/repositories/student_claim_repository.dart';
import 'package:the_strong_rope/features/claim/screens/claim_screen.dart';

class _FakeRepository extends StudentClaimRepository {
  ClaimPreview preview = const ClaimPreview(
    state: 'valid',
    extraName: 'Extra Eve',
    classes: [
      ClaimClass(code: 'AY-7', name: 'Sulsi', current: true),
      ClaimClass(code: 'MB-1', name: 'Old class', current: false),
    ],
  );
  Object? inspectError;
  Object? acceptError;
  ClaimOutcome outcome = ClaimOutcome.linked;
  int inspectCalls = 0;
  final List<String> accepted = [];

  @override
  Future<ClaimPreview> inspect(String code) async {
    inspectCalls++;
    final error = inspectError;
    if (error != null && inspectCalls == 1) throw error;
    return preview;
  }

  @override
  Future<ClaimOutcome> accept(String code) async {
    final error = acceptError;
    if (error != null) throw error;
    accepted.add(code);
    return outcome;
  }
}

/// A member opens a claim link in the app (#1136): sees whose records it
/// moves, accepts, and is told plainly when the link cannot be used.
void main() {
  late _FakeRepository repo;

  Future<void> pumpClaim(WidgetTester tester) async {
    final router = GoRouter(
      initialLocation: '/claim/AbCd123456',
      routes: [
        GoRoute(
          path: AppRoutes.claimLink,
          builder: (_, state) =>
              ClaimScreen(code: state.pathParameters['code']!),
        ),
        GoRoute(
          path: AppRoutes.home,
          builder: (_, _) => const Text('Home page'),
        ),
      ],
    );
    await tester.pumpWidget(
      ProviderScope(
        retry: (_, _) => null,
        overrides: [studentClaimRepositoryProvider.overrideWithValue(repo)],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();
  }

  Future<void> accept(WidgetTester tester) async {
    await tester.tap(find.text('Accept'));
    await tester.pumpAndSettle();
  }

  setUp(() => repo = _FakeRepository());

  testWidgets('a valid link names the student and their classes', (
    tester,
  ) async {
    await pumpClaim(tester);

    expect(find.textContaining('Extra Eve'), findsWidgets);
    expect(find.textContaining('AY-7'), findsOneWidget);
    expect(find.textContaining('MB-1'), findsOneWidget);
    expect(find.text('Accept'), findsOneWidget);
  });

  testWidgets('accepting says the records are yours and goes home', (
    tester,
  ) async {
    await pumpClaim(tester);
    await accept(tester);

    expect(repo.accepted, ['AbCd123456']);
    expect(find.textContaining('now on your account'), findsOneWidget);
    expect(find.text('Accept'), findsNothing);

    await tester.tap(find.text('Go to home'));
    await tester.pumpAndSettle();
    expect(find.text('Home page'), findsOneWidget);
  });

  testWidgets('a link that needs a super admin says one will finish it', (
    tester,
  ) async {
    repo.outcome = ClaimOutcome.waiting;
    await pumpClaim(tester);
    await accept(tester);

    expect(find.textContaining('super admin will finish'), findsOneWidget);
    expect(find.text('Accept'), findsNothing);
  });

  for (final entry in {
    'expired': 'expired',
    'used': 'already been used',
    'cancelled': 'was cancelled',
    'refused': 'cannot be used with this account',
    'not_found': 'could not find',
    'waiting': 'super admin will finish',
  }.entries) {
    testWidgets('a ${entry.key} link is told so and offers no Accept', (
      tester,
    ) async {
      repo.preview = ClaimPreview(state: entry.key);
      await pumpClaim(tester);

      expect(find.textContaining(entry.value), findsOneWidget);
      expect(find.text('Accept'), findsNothing);
    });
  }

  for (final c in [
    (410, 'expired', 'expired'),
    (410, 'used', 'already been used'),
    (410, 'cancelled', 'was cancelled'),
    (409, 'refused', 'cannot be used with this account'),
    (404, 'not_found', 'could not find'),
  ]) {
    testWidgets('accepting a link that turned ${c.$2} says so', (tester) async {
      repo.acceptError = ApiException('x', c.$1, body: {'code': c.$2});
      await pumpClaim(tester);
      await accept(tester);

      expect(find.textContaining(c.$3), findsOneWidget);
      expect(find.text('Accept'), findsNothing);
    });
  }

  testWidgets('offline when opening: Try again loads the link', (tester) async {
    repo.inspectError = ApiException('offline', 0);
    await pumpClaim(tester);

    expect(find.text('Try again'), findsOneWidget);
    expect(find.text('Accept'), findsNothing);

    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();
    expect(find.text('Accept'), findsOneWidget);
  });

  testWidgets('offline when accepting: a message, and Accept stays', (
    tester,
  ) async {
    repo.acceptError = ApiException('offline', 0);
    await pumpClaim(tester);
    await accept(tester);

    expect(find.byType(SnackBar), findsOneWidget);
    expect(find.text('Accept'), findsOneWidget);

    repo.acceptError = null;
    await accept(tester);
    expect(find.textContaining('now on your account'), findsOneWidget);
  });

  testWidgets('no email or token is ever shown', (tester) async {
    await pumpClaim(tester);

    expect(find.textContaining('@'), findsNothing);
    expect(find.textContaining('token'), findsNothing);
  });
}
