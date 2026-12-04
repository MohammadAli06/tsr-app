import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/services/draft_autosaver.dart';

const _pause = Duration(milliseconds: 20);
const _longer = Duration(milliseconds: 80);

void main() {
  late Map<String, dynamic> state;
  late List<Map<String, dynamic>> written;
  late DraftAutosaver saver;

  setUp(() {
    state = {'a': 1};
    written = [];
    saver = DraftAutosaver(
      snapshot: () => Map.of(state),
      write: (fields) async => written.add(fields),
      pause: _pause,
    );
  });

  test(
    'writes once, after the pause, when the member changed something',
    () async {
      saver.rebase();
      state['a'] = 2;
      saver.markChanged();
      saver.markChanged();
      expect(written, isEmpty);

      await Future<void>.delayed(_longer);

      expect(written, [
        {'a': 2},
      ]);
    },
  );

  test('TC-1190-R10-03 restoring is not an edit: nothing is written', () async {
    state['a'] = 5; // the restored draft
    saver.rebase();
    saver.markChanged();
    await Future<void>.delayed(_longer);
    await saver.flush();

    expect(written, isEmpty);
  });

  test('nothing is written before the form is ready', () async {
    state['a'] = 2;
    saver.markChanged();
    await saver.flush();

    expect(written, isEmpty);
  });

  test('flush writes at once, for leaving the screen', () async {
    saver.rebase();
    state['a'] = 3;
    await saver.flush();

    expect(written, [
      {'a': 3},
    ]);
  });

  test('stop drops a pending write and blocks later ones', () async {
    saver.rebase();
    state['a'] = 3;
    saver.markChanged();
    saver.stop();
    await saver.flush();
    await Future<void>.delayed(_longer);

    expect(written, isEmpty);
  });

  test('a failing write is not thrown into the screen', () async {
    final failing = DraftAutosaver(
      snapshot: () => Map.of(state),
      write: (_) async => throw StateError('disk full'),
    )..rebase();
    state['a'] = 9;

    await failing.flush();
  });
}
