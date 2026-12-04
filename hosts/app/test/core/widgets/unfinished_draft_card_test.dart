import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/providers/form_draft_provider.dart';
import 'package:the_strong_rope/core/services/form_draft_store.dart';
import 'package:the_strong_rope/core/widgets/unfinished_draft_card.dart';

import '../../support/memory_box.dart';

void main() {
  late FormDraftStore store;
  FormDraft? continued;

  setUp(() async {
    store = FormDraftStore(MemoryBox());
    continued = null;
    await store.save(
      7,
      FormDraft(
        kind: FormDraftKind.cform,
        recordId: 'class:1:new',
        fields: const {'a': 1},
        savedAt: DateTime.now(),
      ),
    );
    await store.save(
      7,
      FormDraft(
        kind: FormDraftKind.cform,
        recordId: 'class:2:new',
        fields: const {'a': 1},
        savedAt: DateTime.now(),
      ),
    );
  });

  Future<void> pump(WidgetTester tester, DraftAccess access) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          formDraftStoreProvider.overrideWithValue(store),
          draftMemberProvider.overrideWithValue(7),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: UnfinishedDraftCards(
              kind: FormDraftKind.cform,
              recordPrefix: 'class:1:',
              access: access,
              describe: (_) => 'Unfinished C-form',
              onContinue: (d) => continued = d,
            ),
          ),
        ),
      ),
    );
    await tester.pump();
  }

  testWidgets('TC-1190-R3-01 offers to continue a kept draft of this class', (
    tester,
  ) async {
    await pump(tester, DraftAccess.granted);

    expect(find.text('Unfinished C-form'), findsOneWidget);
    await tester.tap(find.text('Continue'));
    expect(continued?.recordId, 'class:1:new');
  });

  testWidgets('TC-1190-R5-01 Discard removes the draft and the card', (
    tester,
  ) async {
    await pump(tester, DraftAccess.granted);

    await tester.tap(find.text('Discard'));
    await tester.pump();

    expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNull);
    expect(find.text('Unfinished C-form'), findsNothing);
    expect(store.read(7, FormDraftKind.cform, 'class:2:new'), isNotNull);
  });

  testWidgets(
    'TC-1190-R6-01 a refused class shows nothing and drops its draft',
    (tester) async {
      await pump(tester, DraftAccess.refused);

      expect(find.text('Unfinished C-form'), findsNothing);
      expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNull);
    },
  );

  testWidgets(
    'TC-1190-R6-02 access not known shows nothing and keeps the draft',
    (tester) async {
      await pump(tester, DraftAccess.unknown);

      expect(find.text('Unfinished C-form'), findsNothing);
      expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNotNull);
    },
  );
}
