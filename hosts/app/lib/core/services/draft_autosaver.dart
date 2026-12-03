import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';

/// Saves a form's snapshot a short pause after the member changes something,
/// and at once on [flush] (leaving the screen, app to background).
///
/// Only a real change is written: the form calls [rebase] once it has its
/// starting state (loaded from the server, or restored from a draft), and
/// nothing is written until the snapshot differs from that. So opening a form,
/// or restoring a draft into it, never starts or ages a draft.
class DraftAutosaver {
  DraftAutosaver({
    required this.snapshot,
    required this.write,
    this.pause = const Duration(milliseconds: 800),
  });

  final Map<String, dynamic> Function() snapshot;
  final Future<void> Function(Map<String, dynamic> fields) write;
  final Duration pause;

  Timer? _timer;
  String? _last;
  bool _stopped = false;

  /// Takes the current snapshot as the state that needs no saving.
  void rebase() {
    _timer?.cancel();
    _timer = null;
    _last = jsonEncode(snapshot());
  }

  /// Something may have changed: write after [pause] unless it changes again.
  void markChanged() {
    if (_stopped || _last == null) return;
    _timer?.cancel();
    _timer = Timer(pause, flush);
  }

  /// Writes now if the snapshot differs from the last one saved or rebased.
  Future<void> flush() async {
    _timer?.cancel();
    _timer = null;
    final last = _last;
    if (_stopped || last == null) return;
    final fields = snapshot();
    final json = jsonEncode(fields);
    if (json == last) return;
    _last = json;
    try {
      await write(fields);
    } catch (e) {
      debugPrint('🟡 Failed to save a form draft: $e');
    }
  }

  /// Drops a pending write and refuses later ones (after submit or discard).
  void stop() {
    _stopped = true;
    _timer?.cancel();
    _timer = null;
  }
}
