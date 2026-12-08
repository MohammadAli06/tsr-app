import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/programmes/attendance_review.dart';

void main() {
  testWidgets(
    'Review shows the change and requires an explicit skip before confirming',
    (tester) async {
      List<int>? reviewed;
      await tester.pumpWidget(
        MaterialApp(
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () async {
                reviewed = await Navigator.push<List<int>>(
                  context,
                  MaterialPageRoute(
                    builder: (_) => const AttendanceReview(
                      names: {900001: 'Example member'},
                      sessions: {12: '2026-12-07'},
                      rows: [
                        {
                          'row': 5,
                          'memberReference': 900001,
                          'error': null,
                          'changes': [
                            {'sessionId': 12, 'previous': null, 'mark': 1},
                          ],
                        },
                        {
                          'row': 6,
                          'memberReference': null,
                          'error': 'Missing row reference',
                          'changes': [],
                        },
                      ],
                    ),
                  ),
                );
              },
              child: const Text('Review'),
            ),
          ),
        ),
      );
      await tester.tap(find.text('Review'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Unmarked → Online'), findsOneWidget);
      expect(
        tester.widget<FilledButton>(find.byType(FilledButton)).onPressed,
        isNull,
      );
      await tester.tap(find.byType(CheckboxListTile));
      await tester.pump();
      await tester.tap(find.text('Confirm attendance'));
      await tester.pumpAndSettle();
      expect(reviewed, [6]);
    },
  );
}
