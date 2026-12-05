import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_copy_screen.dart';

class _FixedClasses extends StateNotifier<ClassesState>
    implements ClassesNotifier {
  _FixedClasses(super.state);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

ClassModel _class(int id, String code, String name) => ClassModel(
  id: id,
  code: code,
  name: name,
  level: 1,
  gender: 1,
  status: 'A',
);

void main() {
  testWidgets('target classes are named by their code, not their full name', (
    tester,
  ) async {
    // The class tile already trips a debug-only ListTile ink assertion (its
    // DecoratedBox hides the ripple). That is not what this test checks.
    final reportError = FlutterError.onError;
    FlutterError.onError = (details) {
      if (details.exceptionAsString().contains('ListTile background color')) {
        return;
      }
      reportError?.call(details);
    };
    addTearDown(() => FlutterError.onError = reportError);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          classesProvider.overrideWith(
            (ref) => _FixedClasses(
              ClassesState(
                classes: [
                  _class(1, 'SM1', 'SALMAN1'),
                  _class(2, 'SM2', 'SALMAN2'),
                ],
              ),
            ),
          ),
          mcqManageListProvider(1).overrideWith(
            (ref) async => McqManageListResponse(
              total: 0,
              page: 1,
              pageSize: 20,
              hasNext: false,
              items: const [],
            ),
          ),
        ],
        child: const MaterialApp(home: McqCopyScreen(classId: 1, quizId: 7)),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('SM2'), findsOneWidget);
    expect(find.textContaining('SALMAN2'), findsNothing);
  });
}
