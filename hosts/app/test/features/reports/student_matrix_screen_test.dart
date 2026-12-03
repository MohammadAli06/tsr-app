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

Widget _wrap(Future<StudentMatrix> Function(int months) load) => ProviderScope(
  key: UniqueKey(),
  overrides: [
    studentMatrixProvider.overrideWith((ref, months) => load(months)),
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
}
