import 'package:flutter_test/flutter_test.dart';

import '../harness/app_links.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/login_screen.dart';

/// Persona journey: a member accepts a claim link in the app (#1136).
///
/// The persona fixture (scripts/persona-cohort.sql, section 10) has an invented
/// extra student, "Persona Claim Accept Student", in AYD2, with two claim links a
/// super admin shared: one open and one past its expiry. The journey, as the
/// persona member:
///   - signed out, taps the open link: is asked to sign in, signs in, and is
///     shown the same link naming the student (AC5, AC6);
///   - accepts it: is told the records are now theirs (AC6);
///   - taps the open link again, now used: is told so and nothing changes (AC7);
///   - taps the expired link: is told it expired (AC7).
///
/// The coordinator's side, sharing, is persona_coordinator_claim_link_test.dart.
/// Needs the persona fixture; run it through scripts/patrol-personas.sh.
///
/// Assertions are Patrol waits or a thrown `StateError`, never `expect`: a
/// failing `expect` inside a Patrol test hangs until the watchdog without
/// reporting its reason.
/// 32 hex, as the API requires; the same codes as the seed (section 10).
const _openCode = '44f10c2a4e18c70edbf9afcb15c6aa46';
const _expiredCode = '45f082a5dbe21dbff871d754606110f4';
const _student = 'Persona Claim Accept Student';

void main() {
  patrolAppTest('a member signs in, accepts a claim link, and is refused a '
      'used one', ($) async {
    final login = LoginScreenObject($);
    await login.inviteButton.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );

    // Signed out: the link asks for sign-in, then shows the same claim.
    await openAppLink($, '/claim/$_openCode');
    await login.signInButton.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );
    await signInOnLoginScreen($, Persona.member);
    await $(
      find.textContaining(_student),
    ).waitUntilVisible(timeout: const Duration(seconds: 60));

    await $('Accept').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(
      'Done. The records are now on your account.',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    // The link is used now: refused, and nothing changes. Leave the screen
    // first: opening the link it already shows keeps that screen as it is.
    await $('Go to home').tap();
    await $.pumpAndSettle();
    await openAppLink($, '/claim/$_openCode');
    await $(
      'This link has already been used.',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    if ($('Accept').exists) {
      throw StateError('a used claim link still offers to accept');
    }

    // An expired link: told it expired.
    await openAppLink($, '/claim/$_expiredCode');
    await $(
      'This link has expired. Ask for a new one.',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    if ($('Accept').exists) {
      throw StateError('an expired claim link still offers to accept');
    }
  });
}
