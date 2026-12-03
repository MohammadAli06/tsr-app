import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/reports/models/student_matrix.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/student_matrix_screen.dart';

StudentMatrixRow _row(String name, {int? attendance = 90}) => StudentMatrixRow(
  token: '101',
  name: name,
  level: 'ABUZAR',
  className: 'A1',
  teacher: 'Tea Cher',
  attendance: attendance,
  mcqAttempted: 40,
  mcqScore: null,
  conduction: null,
  teaches: null,
);

StudentMatrix _report({int months = 12, List<StudentMatrixRow>? rows}) =>
    StudentMatrix(
      from: '2025-11-27',
      to: '2026-11-27',
      months: months,
      rows: rows ?? [_row('Ann Test'), _row('Bob Test', attendance: null)],
    );

Widget _wrap(
  Future<StudentMatrix> Function(int months) load, {
  ShareStudentMatrix? share,
}) => ProviderScope(
  key: UniqueKey(),
  overrides: [
    studentMatrixProvider.overrideWith((ref, months) => load(months)),
    if (share != null) shareStudentMatrixProvider.overrideWithValue(share),
  ],
  child: const MaterialApp(home: StudentMatrixScreen()),
);

void main() {
  // TC-MATRIX-R1-01 and R3-01 (screen parts)
  testWidgets('opens on 12 months and states the period', (tester) async {
    final asked = <int>[];
    await tester.pumpWidget(
      _wrap((m) async {
        asked.add(m);
        return _report();
      }),
    );
    await tester.pumpAndSettle();

    expect(asked, [12]);
    expect(find.text('2025-11-27 to 2026-11-27'), findsOneWidget);
    final picker = tester.widget<SegmentedButton<int>>(
      find.byType(SegmentedButton<int>),
    );
    expect(picker.selected, {12});
    expect(find.text('Ann Test'), findsOneWidget);
    expect(find.text('Bob Test'), findsOneWidget);
  });

  testWidgets('choosing 3 months asks for 3', (tester) async {
    final asked = <int>[];
    await tester.pumpWidget(
      _wrap((m) async {
        asked.add(m);
        return _report(months: m);
      }),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.text('3 months'));
    await tester.pumpAndSettle();
    expect(asked, [12, 3]);
  });

  testWidgets('prints the colour legend', (tester) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();
    expect(find.text('Below 50%'), findsOneWidget);
    expect(find.text('50% to 79%'), findsOneWidget);
    expect(find.text('80% and above'), findsOneWidget);
  });

  // TC-MATRIX-R14-01 screen part
  testWidgets('says there are no classes to show when rows are empty', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report(rows: const [])));
    await tester.pumpAndSettle();
    expect(find.text('There are no classes to show.'), findsOneWidget);
    expect(find.byType(DataTable), findsNothing);
  });

  // TC-MATRIX-R15-01 screen part
  testWidgets('shows an error and no table when loading fails', (tester) async {
    await tester.pumpWidget(_wrap((_) async => throw Exception('boom')));
    await tester.pumpAndSettle();
    expect(find.text('The report could not be loaded.'), findsOneWidget);
    expect(find.text('Try again'), findsOneWidget);
    expect(find.byType(DataTable), findsNothing);
  });

  // TC-MATRIXDL-R1-01 screen part
  testWidgets('Share sends the period and format on screen', (tester) async {
    final shared = <(int, ReportFormat)>[];
    await tester.pumpWidget(
      _wrap(
        (m) async => _report(months: m),
        share: (months, format) async => shared.add((months, format)),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.text('6 months'));
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as Excel'));
    await tester.pumpAndSettle();

    expect(shared, [(6, ReportFormat.xlsx)]);
  });

  // TC-MATRIXDL-R2-01 screen part
  testWidgets('a failed download says so and leaves the report as it was', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        share: (months, format) async => throw Exception('offline'),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as PDF'));
    await tester.pumpAndSettle();

    expect(
      find.text('The file could not be prepared. Please try again.'),
      findsOneWidget,
    );
    expect(find.text('Ann Test'), findsOneWidget);
  });

  testWidgets('there is nothing to share while the report is loading', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) => Completer<StudentMatrix>().future));
    await tester.pump();
    expect(find.byTooltip('Share'), findsNothing);
  });
}
