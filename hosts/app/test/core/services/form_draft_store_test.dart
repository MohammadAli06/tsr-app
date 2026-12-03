import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/services/form_draft_store.dart';

import '../../support/memory_box.dart';

void main() {
  late MemoryBox box;
  late DateTime clock;
  late FormDraftStore store;

  FormDraft draft({String recordId = 'class:1:new', String? baseline}) =>
      FormDraft(
        kind: FormDraftKind.cform,
        recordId: recordId,
        fields: const {'topic': 'Wudu', 'n': 2},
        baseline: baseline,
        savedAt: DateTime.utc(2000),
      );

  setUp(() {
    box = MemoryBox();
    clock = DateTime.utc(2026, 11, 29, 10);
    store = FormDraftStore(box, () => clock);
  });

  test('saves and reads back a draft, stamping the time of the save', () async {
    await store.save(7, draft(baseline: 'b1'));

    final read = store.read(7, FormDraftKind.cform, 'class:1:new')!;
    expect(read.fields, {'topic': 'Wudu', 'n': 2});
    expect(read.baseline, 'b1');
    expect(read.savedAt, clock);
  });

  test('keeps each member and each kind apart', () async {
    await store.save(7, draft());

    expect(store.read(8, FormDraftKind.cform, 'class:1:new'), isNull);
    expect(store.read(7, FormDraftKind.mcq, 'class:1:new'), isNull);
  });

  test('TC-1190-R8-01 unreadable draft gives null, deletes it, no throw', () {
    box.data['form_draft:7:cform:class:1:new'] = '{not json';

    expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNull);
    expect(box.data, isEmpty);
  });

  test('TC-1190-R8-01 a draft with a missing field is unreadable', () {
    box.data['form_draft:7:cform:class:1:new'] = '{"kind":"cform"}';

    expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNull);
    expect(box.data, isEmpty);
  });

  test(
    'TC-1190-R10-01 drops a draft after 7 days, keeps it at 6d 23h',
    () async {
      await store.save(7, draft());

      clock = clock.add(const Duration(days: 6, hours: 23));
      expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNotNull);

      clock = clock.add(const Duration(hours: 1, seconds: 1));
      expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNull);
      expect(box.data, isEmpty);
    },
  );

  test(
    'TC-1190-R10-02 sweepExpired removes old drafts of every member',
    () async {
      await store.save(7, draft());
      clock = clock.add(const Duration(days: 8));
      await store.save(8, draft(recordId: 'class:2:new'));

      await store.sweepExpired();

      expect(store.read(8, FormDraftKind.cform, 'class:2:new'), isNotNull);
      expect(box.data.length, 1);
    },
  );

  test(
    'list returns a kind\'s live drafts, optionally by record prefix',
    () async {
      await store.save(7, draft());
      await store.save(7, draft(recordId: 'class:2:new'));
      await store.save(7, draft(recordId: 'quiz:4'));

      expect(store.list(7, FormDraftKind.cform).length, 3);
      expect(
        store.list(7, FormDraftKind.cform, recordPrefix: 'class:1:'),
        hasLength(1),
      );
    },
  );

  test(
    'a box that cannot be opened gives no drafts and does not throw',
    () async {
      final unopened = FormDraftStore();

      expect(unopened.read(7, FormDraftKind.cform, 'class:1:new'), isNull);
      expect(unopened.list(7, FormDraftKind.cform), isEmpty);
      await unopened.save(7, draft());
      await unopened.discard(7, FormDraftKind.cform, 'class:1:new');
      await unopened.sweepExpired();
    },
  );

  test('a corrupt draft is reported by type and kind, never by content', () {
    final logged = <String>[];
    final original = debugPrint;
    debugPrint = (String? message, {int? wrapWidth}) =>
        logged.add(message ?? '');
    addTearDown(() => debugPrint = original);
    box.data['form_draft:7:cform:class:1:new'] = '{"reason":"s3cret-text';

    expect(store.read(7, FormDraftKind.cform, 'class:1:new'), isNull);

    final text = logged.join('\n');
    expect(text, contains('FormatException'));
    expect(text, contains('cform'));
    expect(text, isNot(contains('s3cret')));
  });

  test(
    'updateBaseline changes the baseline and leaves the saved time',
    () async {
      await store.save(7, draft(baseline: 'old'));
      final stamped = clock;
      clock = clock.add(const Duration(days: 3));

      await store.updateBaseline(7, FormDraftKind.cform, 'class:1:new', 'new');

      final read = store.read(7, FormDraftKind.cform, 'class:1:new')!;
      expect(read.baseline, 'new');
      expect(read.savedAt, stamped);
      expect(read.fields, {'topic': 'Wudu', 'n': 2});
    },
  );

  test('discard removes one draft', () async {
    await store.save(7, draft());
    await store.discard(7, FormDraftKind.cform, 'class:1:new');

    expect(box.data, isEmpty);
  });

  test('clearAll removes every member\'s drafts, leaves other keys', () async {
    await store.save(7, draft());
    await store.save(8, draft());
    box.data['theme'] = 'dark';

    await store.clearAll();

    expect(box.data, {'theme': 'dark'});
  });
}
