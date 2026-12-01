import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/reports/screens/search_report_screen.dart';

Map<String, dynamic> _report({
  List<Map<String, dynamic>> top = const [],
  List<Map<String, dynamic>> noResults = const [],
  int leftOut = 0,
}) => {
  'from': '2026-11-01',
  'to': '2026-11-30',
  'top': top,
  'no_results': noResults,
  'left_out': leftOut,
};

Map<String, dynamic> _row(String query, {int searches = 2, int none = 0}) => {
  'surface': 'articles',
  'query': query,
  'searches': searches,
  'no_results': none,
};

/// Answers each call in order (the last answer repeats) and keeps the periods asked for.
class _FakeApi implements ApiClient {
  _FakeApi(this.answers);

  final List<Object> answers;
  final List<({String from, String to})> asked = [];

  @override
  Future<Map<String, dynamic>> getSearchReport({
    required String from,
    required String to,
  }) async {
    asked.add((from: from, to: to));
    final answer = answers[(asked.length - 1).clamp(0, answers.length - 1)];
    if (answer is ApiException) throw answer;
    return answer as Map<String, dynamic>;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

// 30 November 2026, late in the evening in UTC.
DateTime _clock() => DateTime.utc(2026, 11, 30, 23, 30);

Future<void> _open(WidgetTester tester, _FakeApi api) async {
  await tester.pumpWidget(
    ProviderScope(
      key: UniqueKey(),
      overrides: [apiClientProvider.overrideWithValue(api)],
      child: MaterialApp(home: SearchReportScreen(now: _clock)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('An_empty_list_says_no_searches_in_this_period', (tester) async {
    await _open(tester, _FakeApi([_report()]));

    expect(find.text('No searches in this period'), findsNWidgets(2));
    expect(find.textContaining('could not'), findsNothing);
    expect(find.textContaining('unavailable'), findsNothing);
  });

  // A row of the second list has no `no_results` field: its count is `searches`.
  testWidgets('A_search_that_found_nothing_shows_its_count', (tester) async {
    await _open(
      tester,
      _FakeApi([
        _report(
          noResults: [
            {'surface': 'articles', 'query': 'qzxreportprobe', 'searches': 4},
          ],
        ),
      ]),
    );

    expect(find.text('qzxreportprobe'), findsOneWidget);
    expect(find.text('4'), findsOneWidget);
    expect(find.text('null'), findsNothing);
  });

  testWidgets('The_number_left_out_is_shown_when_above_zero', (tester) async {
    await _open(tester, _FakeApi([_report(leftOut: 5)]));
    expect(find.text('5 searches left out'), findsOneWidget);

    await _open(tester, _FakeApi([_report()]));
    expect(find.textContaining('left out'), findsNothing);
  });

  testWidgets('The_screen_opens_on_the_30_days_ending_today', (tester) async {
    final api = _FakeApi([_report()]);
    await _open(tester, api);

    expect(api.asked, [(from: '2026-11-01', to: '2026-11-30')]);
    expect(find.text('Days are counted in UTC'), findsOneWidget);
  });

  testWidgets('Choosing_days_asks_for_that_period', (tester) async {
    final api = _FakeApi([
      _report(top: [_row('zorvath')]),
      _report(top: [_row('qzxreportprobe', searches: 7)]),
    ]);
    await _open(tester, api);
    expect(find.text('zorvath'), findsOneWidget);

    await tester.tap(find.byIcon(Icons.date_range));
    await tester.pumpAndSettle();
    await tester.tap(find.text('10'));
    await tester.pump();
    await tester.tap(find.text('12'));
    await tester.pump();
    await tester.tap(find.text('Save'));
    await tester.pumpAndSettle();

    expect(api.asked.last, (from: '2026-11-10', to: '2026-11-12'));
    expect(find.text('qzxreportprobe'), findsOneWidget);
    expect(find.text('zorvath'), findsNothing);
  });

  testWidgets('An_unavailable_report_shows_the_message_and_no_list', (
    tester,
  ) async {
    await _open(
      tester,
      _FakeApi([const ApiException('The search report is unavailable', 503)]),
    );

    expect(find.text('The search report is unavailable'), findsOneWidget);
    expect(find.text('No searches in this period'), findsNothing);
    expect(find.text('Most searched'), findsNothing);
  });
}
