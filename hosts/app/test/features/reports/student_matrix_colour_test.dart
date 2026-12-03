import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/reports/models/student_matrix.dart';

void main() {
  // TC-MATRIX-R11-01
  test(
    'bands: red below 50, amber 50-79, green 80 and above, none for null',
    () {
      expect(matrixBand(49), MatrixBand.red);
      expect(matrixBand(50), MatrixBand.amber);
      expect(matrixBand(79), MatrixBand.amber);
      expect(matrixBand(80), MatrixBand.green);
      expect(matrixBand(0), MatrixBand.red);
      expect(matrixBand(100), MatrixBand.green);
      expect(matrixBand(null), isNull);
    },
  );

  test('parses a report, keeping nulls as null', () {
    final report = StudentMatrix.fromJson({
      'from': '2025-11-27',
      'to': '2026-11-27',
      'months': 12,
      'rows': [
        {
          'token': '101',
          'name': 'Ann',
          'level': 'ABUZAR',
          'class': 'A1',
          'teacher': 'Tea Cher',
          'attendance': null,
          'mcqAttempted': 0,
          'mcqScore': 75,
          'conduction': null,
          'teaches': null,
        },
      ],
    });
    expect(report.months, 12);
    expect(report.from, '2025-11-27');
    final row = report.rows.single;
    expect(row.className, 'A1');
    expect(row.attendance, isNull);
    expect(row.mcqAttempted, 0);
    expect(row.mcqScore, 75);
    expect(row.teaches, isNull);
  });

  test('a body without rows is not a report', () {
    expect(
      () => StudentMatrix.fromJson({'from': 'x'}),
      throwsA(isA<FormatException>()),
    );
  });
}
