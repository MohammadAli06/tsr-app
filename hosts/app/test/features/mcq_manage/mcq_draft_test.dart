import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/form_draft_provider.dart';
import 'package:the_strong_rope/core/services/form_draft_store.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/repositories/mcq_manage_repository.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_edit_screen.dart';

import '../../support/memory_box.dart';

const _classId = 42;
const _quizId = 5;
const _addId = 'class:$_classId:new';
const _editId = 'class:$_classId:quiz:$_quizId';

class _Repository implements McqManageRepository {
  var created = 0;
  var updated = 0;

  @override
  Future<List<String>> getTopics(int classId) async => ['Quran'];

  @override
  Future<int> createQuiz(
    int classId, {
    required String name,
    required String topic,
    int restrictToClass = 1,
  }) async {
    created++;
    return 7;
  }

  @override
  Future<void> updateQuiz(
    int quizId, {
    required String name,
    required String topic,
    int? restrictToClass,
    required List<McqManageQuestion> questions,
  }) async => updated++;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

McqManageDetail _detail({String name = 'Imams', String answer = 'Musa'}) =>
    McqManageDetail(
      id: _quizId,
      code: 'X',
      name: name,
      topic: 'Aqaid',
      classId: _classId,
      questions: [McqManageQuestion(question: 'Who is 7th?', answer: answer)],
    );

void main() {
  late MemoryBox box;
  late DateTime clock;
  late FormDraftStore store;
  late _Repository repository;
  late ValueNotifier<int?> signedIn;

  setUp(() {
    box = MemoryBox();
    clock = DateTime(2026, 11, 29, 10);
    store = FormDraftStore(box, () => clock);
    repository = _Repository();
    signedIn = ValueNotifier<int?>(7);
  });

  Future<void> open(
    WidgetTester tester, {
    int? quizId,
    Future<McqManageDetail> Function()? detail,
  }) async {
    tester.view.physicalSize = const Size(1080, 4000);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.reset);
    final router = GoRouter(
      initialLocation: '/edit',
      routes: [
        GoRoute(path: '/', builder: (_, _) => const Scaffold()),
        GoRoute(
          path: '/edit',
          builder: (_, _) => McqEditScreen(classId: _classId, quizId: quizId),
        ),
      ],
    );
    await tester.pumpWidget(
      ProviderScope(
        key: UniqueKey(),
        overrides: [
          mcqManageRepositoryProvider.overrideWithValue(repository),
          formDraftStoreProvider.overrideWithValue(store),
          draftMemberProvider.overrideWith((ref) {
            void listener() => ref.invalidateSelf();
            signedIn.addListener(listener);
            ref.onDispose(() => signedIn.removeListener(listener));
            return signedIn.value;
          }),
          if (detail != null)
            mcqManageDetailProvider(_quizId).overrideWith((ref) => detail()),
        ],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();
  }

  /// Leaves the screen the way the member does: the route is disposed.
  Future<void> leave(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox());
    await tester.pump();
  }

  Finder field(String label) => find.widgetWithText(TextFormField, label);

  Future<void> typeQuiz(WidgetTester tester) async {
    await tester.enterText(field('Quiz Name *'), 'Imams');
    await tester.enterText(field('Topic *'), 'Aqaid');
    await tester.pumpAndSettle();
    final add = find.widgetWithText(OutlinedButton, 'Add Question');
    await tester.ensureVisible(add);
    await tester.tap(add);
    await tester.pumpAndSettle();
    await tester.enterText(field('Question *'), 'Who is the 7th Imam?');
    await tester.enterText(field('Correct Answer *'), 'Musa');
    await tester.enterText(field('Option 2'), 'Ali');
    await tester.pumpAndSettle();
  }

  String? textOf(WidgetTester tester, String label) =>
      tester.widget<TextFormField>(field(label)).controller?.text ??
      tester.state<FormFieldState<String>>(field(label)).value;

  testWidgets('TC-1190-R2-01 restores every question and option on return', (
    tester,
  ) async {
    await open(tester);
    await typeQuiz(tester);
    await leave(tester);

    await open(tester);

    expect(textOf(tester, 'Quiz Name *'), 'Imams');
    expect(textOf(tester, 'Topic *'), 'Aqaid');
    expect(textOf(tester, 'Question *'), 'Who is the 7th Imam?');
    expect(textOf(tester, 'Correct Answer *'), 'Musa');
    expect(textOf(tester, 'Option 2'), 'Ali');
    expect(find.text('Restored your unfinished entry.'), findsOneWidget);
  });

  testWidgets(
    'TC-1190-R10-04 opening a form makes no draft, restoring does not re-stamp',
    (tester) async {
      await open(tester);
      await leave(tester);
      expect(box.data, isEmpty);

      await open(tester);
      await typeQuiz(tester);
      await leave(tester);
      final stamped = store.read(7, FormDraftKind.mcq, _addId)!.savedAt;

      clock = clock.add(const Duration(days: 3));
      await open(tester);
      await leave(tester);

      expect(store.read(7, FormDraftKind.mcq, _addId)!.savedAt, stamped);
    },
  );

  testWidgets('TC-1190-R7-02 a form open across sign-out writes no draft', (
    tester,
  ) async {
    await open(tester);
    await tester.enterText(field('Quiz Name *'), 'Typed just before sign-out');

    signedIn.value = null;
    await tester.pump();
    await store.clearAll();
    await leave(tester);

    expect(box.data, isEmpty);
  });

  testWidgets('TC-1190-R7-03 a different member signing in is not written to', (
    tester,
  ) async {
    await open(tester);
    await tester.enterText(field('Quiz Name *'), 'Typed by the first member');

    signedIn.value = 8;
    await tester.pump();
    await leave(tester);

    expect(box.data, isEmpty);
  });

  testWidgets('TC-1190-R4-02 creating the quiz discards the draft', (
    tester,
  ) async {
    await open(tester);
    await typeQuiz(tester);
    await tester.pump(const Duration(seconds: 1));
    expect(store.read(7, FormDraftKind.mcq, _addId), isNotNull);

    await tester.ensureVisible(find.text('Create Quiz'));
    await tester.tap(find.text('Create Quiz'));
    await tester.pumpAndSettle();

    expect(repository.created, 1);
    expect(store.read(7, FormDraftKind.mcq, _addId), isNull);
    await leave(tester);
    expect(box.data, isEmpty);
  });

  testWidgets('TC-1190-R5-02 Start over empties the form and the draft', (
    tester,
  ) async {
    await open(tester);
    await typeQuiz(tester);
    await leave(tester);
    await open(tester);

    await tester.tap(find.text('Start over'));
    await tester.pumpAndSettle();

    expect(textOf(tester, 'Quiz Name *'), isEmpty);
    expect(find.text('Restored your unfinished entry.'), findsNothing);
    expect(store.read(7, FormDraftKind.mcq, _addId), isNull);
  });

  testWidgets('TC-1190-R8-02 unreadable draft opens an empty form', (
    tester,
  ) async {
    box.data['form_draft:7:mcq:$_addId'] = '{broken';

    await open(tester);

    expect(textOf(tester, 'Quiz Name *'), isEmpty);
    expect(find.text('Restored your unfinished entry.'), findsNothing);
  });

  testWidgets('TC-1190-R8-03 a draft that fails to apply opens an empty form', (
    tester,
  ) async {
    await store.save(
      7,
      FormDraft(
        kind: FormDraftKind.mcq,
        recordId: _addId,
        fields: const {'name': 'x', 'topic': 'y', 'questions': 'not a list'},
        savedAt: clock,
      ),
    );

    await open(tester);

    expect(textOf(tester, 'Quiz Name *'), isEmpty);
    expect(store.read(7, FormDraftKind.mcq, _addId), isNull);
  });

  group('editing an existing set', () {
    Future<void> seedEdit({required String baseline}) => store.save(
      7,
      FormDraft(
        kind: FormDraftKind.mcq,
        recordId: _editId,
        fields: const {
          'name': 'My draft name',
          'topic': 'Aqaid',
          'restrictToClass': true,
          'questions': [
            {'question': 'Mine?', 'answer': 'Yes'},
          ],
        },
        baseline: baseline,
        savedAt: clock,
      ),
    );

    testWidgets('TC-1190-R9-01 a changed set asks before overwriting either', (
      tester,
    ) async {
      await seedEdit(baseline: 'older-fingerprint');

      await open(tester, quizId: _quizId, detail: () async => _detail());

      expect(find.textContaining('changed since you started'), findsOneWidget);
      expect(repository.updated, 0);
      expect(store.read(7, FormDraftKind.mcq, _editId), isNotNull);

      await tester.tap(find.text('Keep my version'));
      await tester.pumpAndSettle();
      expect(textOf(tester, 'Quiz Name *'), 'My draft name');

      final stamped = store.read(7, FormDraftKind.mcq, _editId)!.savedAt;
      clock = clock.add(const Duration(days: 3));
      await leave(tester);

      final kept = store.read(7, FormDraftKind.mcq, _editId)!;
      expect(kept.baseline, mcqFingerprint(_detail()));
      expect(kept.savedAt, stamped, reason: 'keeping is not an edit');
    });

    testWidgets('TC-1190-R9-02 Use the current quiz discards my version', (
      tester,
    ) async {
      await seedEdit(baseline: 'older-fingerprint');
      await open(tester, quizId: _quizId, detail: () async => _detail());

      await tester.tap(find.text('Use the current quiz'));
      await tester.pumpAndSettle();

      expect(textOf(tester, 'Quiz Name *'), 'Imams');
      expect(store.read(7, FormDraftKind.mcq, _editId), isNull);
    });

    testWidgets('TC-1190-R9-03 an unchanged set restores silently', (
      tester,
    ) async {
      await seedEdit(baseline: mcqFingerprint(_detail()));

      await open(tester, quizId: _quizId, detail: () async => _detail());

      expect(find.textContaining('changed since you started'), findsNothing);
      expect(textOf(tester, 'Quiz Name *'), 'My draft name');
    });

    testWidgets(
      'TC-1190-R9-04 the fingerprint moves with every editable field',
      (tester) async {
        McqManageDetail detail({
          String name = 'Imams',
          String? topic = 'Aqaid',
          int restrict = 1,
          String text = 'Who is 7th?',
          String? answer = 'Musa',
          String? o2,
          String? o3,
          String? o4,
          String? o5,
        }) => McqManageDetail(
          id: _quizId,
          code: 'X',
          name: name,
          topic: topic,
          classId: _classId,
          restrictToClass: restrict,
          questions: [
            McqManageQuestion(
              question: text,
              answer: answer,
              option2: o2,
              option3: o3,
              option4: o4,
              option5: o5,
            ),
          ],
        );

        final base = mcqFingerprint(detail());
        final changed = <String, McqManageDetail>{
          'name': detail(name: 'Other'),
          'topic': detail(topic: 'Fiqh'),
          'restrictToClass': detail(restrict: 0),
          'question text': detail(text: 'Who is 8th?'),
          'correct answer': detail(answer: 'Ali'),
          'option 2': detail(o2: 'x'),
          'option 3': detail(o3: 'x'),
          'option 4': detail(o4: 'x'),
          'option 5': detail(o5: 'x'),
        };
        for (final e in changed.entries) {
          expect(mcqFingerprint(e.value), isNot(base), reason: e.key);
        }
        expect(mcqFingerprint(detail()), base);
      },
    );

    testWidgets(
      'TC-1190-R6-03 a set the member can no longer reach drops the draft',
      (tester) async {
        await seedEdit(baseline: 'x');

        await open(
          tester,
          quizId: _quizId,
          detail: () async => throw const ApiException('Quiz not found', 404),
        );

        expect(find.text('My draft name'), findsNothing);
        expect(store.read(7, FormDraftKind.mcq, _editId), isNull);
      },
    );

    testWidgets('TC-1190-R6-04 offline hides the draft but keeps it', (
      tester,
    ) async {
      await seedEdit(baseline: 'x');

      await open(
        tester,
        quizId: _quizId,
        detail: () async => throw const ApiException('offline', 0),
      );

      expect(store.read(7, FormDraftKind.mcq, _editId), isNotNull);
    });

    testWidgets('TC-1190-R4-03 saving an edit discards the draft', (
      tester,
    ) async {
      await seedEdit(baseline: mcqFingerprint(_detail()));
      await open(tester, quizId: _quizId, detail: () async => _detail());

      await tester.ensureVisible(find.text('Save Changes'));
      await tester.tap(find.text('Save Changes'));
      await tester.pumpAndSettle();

      expect(repository.updated, 1);
      expect(store.read(7, FormDraftKind.mcq, _editId), isNull);
    });
  });
}
