import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/core/providers/form_draft_provider.dart';
import 'package:the_strong_rope/core/services/form_draft_store.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/conduction_form_screen.dart';
import 'package:the_strong_rope/features/classes/screens/conduction_list_screen.dart';
import 'package:the_strong_rope/features/classes/services/conduction_queue_store.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';

import '../../support/memory_box.dart';

const _classId = 42;
const _addId = 'class:$_classId:new';

/// The server: accepts, or refuses with [failure]; says whether the date is
/// already taken.
class _Repository extends ClassesRepository {
  _Repository({this.failure});

  final ApiException? failure;
  var dateTaken = false;

  /// Thrown by the next calls to addConduction, one each, before [failure].
  final failures = <ApiException>[];
  final payloads = <Map<String, dynamic>>[];

  @override
  Future<ConductionSession> addConduction(
    int classId,
    Map<String, dynamic> payload,
  ) async {
    payloads.add(payload);
    if (failures.isNotEmpty) throw failures.removeAt(0);
    if (failure != null) throw failure!;
    return ConductionSession(
      id: 1,
      conductedOn: DateTime.parse(payload['conductedOn'] as String),
      conducted: false,
    );
  }

  @override
  Future<ConductionDateCheck> checkConductionDate(
    int classId,
    DateTime date,
  ) async => ConductionDateCheck(alreadyConducted: dateTaken);
}

class _MemoryQueue extends ConductionQueueStore {
  final _saved = <int, List<QueuedConduction>>{};

  @override
  List<QueuedConduction> read(int token) => _saved[token] ?? const [];

  @override
  Future<void> write(int token, List<QueuedConduction> items) async =>
      _saved[token] = items;
}

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

/// Everything a teacher can fill in, in the shape the draft keeps it.
const _fullDraft = <String, dynamic>{
  'conductedOn': '2026-10-18',
  'conducted': true,
  'duration': 90,
  'surahId': 2,
  'verse': 7,
  'reason': '',
  'subjects': {
    'arabic': {'on': true, 'topic': 'Verbs'},
    'aqaed': {'on': false, 'topic': ''},
    'ahkam': {'on': true, 'topic': 'Wudu'},
    'akhlaq': {'on': false, 'topic': ''},
    'other': {'on': true, 'topic': 'Dua'},
  },
  'students': [
    {'token': 1, 'present': true, 'recitation': 2},
    {'token': 2, 'present': false, 'recitation': 0},
  ],
  'extraStudents': [
    {'token': 99, 'name': 'Guest Student', 'present': true},
  ],
};

void main() {
  late MemoryBox box;
  late DateTime clock;
  late FormDraftStore store;
  late _Repository repo;
  Object? formError;
  ConductionListResponse? sessions;
  final opened = <ProviderContainer>[];
  GoRouter? routerUsed;

  setUp(() {
    box = MemoryBox();
    clock = DateTime(2026, 11, 29, 10);
    store = FormDraftStore(box, () => clock);
    repo = _Repository();
    formError = null;
    sessions = null;
  });

  /// The conduction queue keeps a retry timer, and the framework fails a test
  /// that ends with one pending: unmount and dispose inside the test body.
  void testForm(String name, Future<void> Function(WidgetTester) body) {
    testWidgets(name, (tester) async {
      try {
        await body(tester);
      } finally {
        await tester.pumpWidget(const SizedBox());
        for (final c in opened) {
          c.dispose();
        }
        opened.clear();
      }
    });
  }

  Future<void> seed(Map<String, dynamic> fields, {String id = _addId}) =>
      store.save(
        7,
        FormDraft(
          kind: FormDraftKind.cform,
          recordId: id,
          fields: fields,
          savedAt: clock,
        ),
      );

  Future<ProviderContainer> open(
    WidgetTester tester, {
    String at = "/form",
  }) async {
    tester.view.physicalSize = const Size(1080, 4000);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.reset);
    final container = ProviderContainer(
      overrides: [
        recentActionsMemberProvider.overrideWithValue(7),
        draftMemberProvider.overrideWithValue(7),
        formDraftStoreProvider.overrideWithValue(store),
        conductionQueueStoreProvider.overrideWithValue(_MemoryQueue()),
        classesRepositoryProvider.overrideWithValue(repo),
        isOfflineProvider.overrideWith(_Online.new),
        syllabusTopicsProvider(_classId).overrideWith((ref) async => const {}),
        conductionFormDataProvider(_classId).overrideWith((ref) async {
          if (formError != null) throw formError!;
          return ConductionFormData(
            classInfo: const ConductionClass(
              id: _classId,
              code: 'MK5',
              name: 'Miqdad 5',
              students: [
                ConductionStudent(token: 1, name: 'Aaliya'),
                ConductionStudent(token: 2, name: 'Batool'),
              ],
            ),
            nextSessionDate: DateTime(2026, 10, 20),
            holyQuran: const [
              HolyQuranSurah(id: 1, surah: 'Al-Fatiha', verses: 7),
              HolyQuranSurah(id: 2, surah: 'Al-Baqarah', verses: 286),
            ],
          );
        }),
        conductionSessionsProvider(_classId).overrideWith((ref) async {
          final loaded = sessions;
          if (loaded == null) throw const ApiException('offline', 0);
          return loaded;
        }),
      ],
    );
    opened.add(container);
    final router = routerUsed = GoRouter(
      initialLocation: at,
      routes: [
        GoRoute(
          path: '/',
          builder: (_, _) => const Scaffold(body: Text('Class page')),
        ),
        GoRoute(
          path: '/form',
          builder: (_, _) => const ConductionFormScreen(classId: _classId),
        ),
        GoRoute(
          path: '/classes/$_classId/conduction/add',
          builder: (_, _) => const ConductionFormScreen(classId: _classId),
        ),
        GoRoute(
          path: '/list',
          builder: (_, _) => const ConductionListScreen(classId: _classId),
        ),
      ],
    );
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();
    return container;
  }

  Future<void> leave(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox());
    await tester.pump();
  }

  Future<void> tapSave(WidgetTester tester) async {
    final save = find.text('Save Conduction');
    await tester.scrollUntilVisible(
      save,
      120,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.tap(save);
    await tester.pumpAndSettle();
  }

  testForm('TC-1190-R1-01 a typed reason is shown again after leaving', (
    tester,
  ) async {
    await open(tester);
    await tester.tap(find.text('Not Conducted'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextFormField).last, 'Eid holiday');
    await leave(tester);

    await open(tester);

    expect(find.text('Eid holiday'), findsOneWidget);
    expect(find.text('Restored your unfinished entry.'), findsOneWidget);
  });

  testForm(
    'TC-1190-R1-02 restores date, conducted, duration, surah, verse, every '
    'subject flag and topic, attendance and extra students',
    (tester) async {
      await seed(_fullDraft);

      await open(tester);
      await tapSave(tester);

      expect(repo.payloads, hasLength(1));
      final p = repo.payloads.single;
      expect(p['conductedOn'], '2026-10-18');
      expect(p['conducted'], isTrue);
      expect(p['duration'], 90);
      expect(p['quranRecitationSurah'], 2);
      expect(p['quranRecitationVerse'], 7);
      expect(p['arabicConducted'], isTrue);
      expect(p['arabicTopic'], 'Verbs');
      expect(p['aqaedConducted'], isFalse);
      expect(p['ahkamConducted'], isTrue);
      expect(p['ahkamTopic'], 'Wudu');
      expect(p['akhlaqConducted'], isFalse);
      expect(p['otherConducted'], isTrue);
      expect(p['otherTopic'], 'Dua');
      expect(p['students'], [
        {'token': 1, 'present': true, 'recitation': 2},
        {'token': 2, 'present': false, 'recitation': 0},
      ]);
      expect(p['extraStudents'], [
        {'token': 99, 'name': 'Guest Student', 'present': true},
      ]);
    },
  );

  testForm('TC-1190-R4-01 a successful save discards the draft', (
    tester,
  ) async {
    await seed(_fullDraft);
    await open(tester);

    await tapSave(tester);

    expect(repo.payloads, hasLength(1));
    expect(store.read(7, FormDraftKind.cform, _addId), isNull);
    expect(box.data, isEmpty);
  });

  testForm('TC-1190-R5-01 Start over discards the draft and resets', (
    tester,
  ) async {
    await seed(_fullDraft);
    await open(tester);

    await tester.tap(find.text('Start over'));
    await tester.pumpAndSettle();

    expect(find.text('Restored your unfinished entry.'), findsNothing);
    expect(store.read(7, FormDraftKind.cform, _addId), isNull);
    expect(find.text('Verbs'), findsNothing);
    await leave(tester);
    expect(box.data, isEmpty);
  });

  testForm('TC-1190-R8-04 unreadable draft opens an empty form', (
    tester,
  ) async {
    box.data['form_draft:7:cform:$_addId'] = 'not json at all';

    await open(tester);

    expect(find.byType(ConductionFormScreen), findsOneWidget);
    expect(find.text('Restored your unfinished entry.'), findsNothing);
  });

  testForm('TC-1190-R8-05 a draft that fails to apply opens an empty form', (
    tester,
  ) async {
    await seed({'conducted': 'yes please', 'subjects': 5});

    await open(tester);

    expect(find.byType(ConductionFormScreen), findsOneWidget);
    expect(find.text('Restored your unfinished entry.'), findsNothing);
    expect(store.read(7, FormDraftKind.cform, _addId), isNull);
  });

  testForm(
    'TC-1190-R10-05 opening makes no draft; restoring does not re-stamp',
    (tester) async {
      await open(tester);
      await leave(tester);
      expect(box.data, isEmpty);

      await seed(_fullDraft);
      clock = clock.add(const Duration(days: 3));
      await open(tester);
      await leave(tester);

      expect(
        store
            .read(7, FormDraftKind.cform, _addId)!
            .savedAt
            .isAtSameMomentAs(DateTime(2026, 11, 29, 10)),
        isTrue,
      );
    },
  );

  testForm('TC-1190-R6-05 a class the member cannot reach drops the draft', (
    tester,
  ) async {
    await seed(_fullDraft);
    formError = const ApiException('Class not found or not enrolled', 404);

    await open(tester);

    expect(store.read(7, FormDraftKind.cform, _addId), isNull);
  });

  testForm('TC-1190-R6-06 offline keeps the draft', (tester) async {
    await seed(_fullDraft);
    formError = const ApiException('offline', 0);

    await open(tester);

    expect(store.read(7, FormDraftKind.cform, _addId), isNotNull);
  });

  testForm(
    'TC-1190-R11-03 saved offline from a draft, then refused with a 409: '
    'the refused card shows the server message',
    (tester) async {
      repo.failures.addAll(const [
        ApiException('offline', 0),
        ApiException('A conduction record already exists for this date', 409),
      ]);
      await seed(_fullDraft);
      final container = await open(tester, at: "/");
      routerUsed!.push("/form");
      await tester.pumpAndSettle();

      await tapSave(tester);
      await container.read(conductionQueueProvider.notifier).replay();
      final router = routerUsed!;
      router.go('/list');
      await tester.pumpAndSettle();

      final queued = container.read(conductionQueueProvider).single;
      expect(queued.failed, isTrue);
      expect(find.textContaining('not sent'), findsOneWidget);
      expect(
        find.textContaining('already exists for this date'),
        findsOneWidget,
      );
      expect(find.text('Try again'), findsOneWidget);
      expect(find.text('Discard'), findsOneWidget);
    },
  );

  testForm('TC-1190-R3-02 the class list offers to continue a kept C-form', (
    tester,
  ) async {
    await seed(_fullDraft);
    await seed(_fullDraft, id: 'class:7:new');
    sessions = const ConductionListResponse();

    final container = await open(tester, at: '/list');

    expect(find.text('Unfinished C-form'), findsOneWidget);
    expect(container.read(conductionQueueProvider), isEmpty);
    await tester.tap(find.text('Continue'));
    await tester.pumpAndSettle();
    expect(find.text('Restored your unfinished entry.'), findsOneWidget);
  });

  testForm('TC-1190-R11-01 already submitted elsewhere: told, nothing sent, '
      'draft kept', (tester) async {
    await seed(_fullDraft);
    await open(tester);
    repo.dateTaken = true;

    await tapSave(tester);

    expect(repo.payloads, isEmpty);
    expect(find.textContaining('already submitted'), findsOneWidget);
    expect(store.read(7, FormDraftKind.cform, _addId), isNotNull);
  });

  testForm('TC-1190-R11-02 a 409 on the POST: told, nothing queued, draft '
      'kept', (tester) async {
    repo = _Repository(
      failure: const ApiException('A conduction record already exists', 409),
    );
    await seed(_fullDraft);
    final container = await open(tester);

    await tapSave(tester);

    expect(repo.payloads, hasLength(1));
    expect(find.textContaining('already submitted'), findsOneWidget);
    expect(container.read(conductionQueueProvider), isEmpty);
    expect(store.read(7, FormDraftKind.cform, _addId), isNotNull);
    expect(find.byType(ConductionFormScreen), findsOneWidget);
  });
}
