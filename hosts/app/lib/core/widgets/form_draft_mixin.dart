import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../providers/form_draft_provider.dart';
import '../services/draft_autosaver.dart';
import '../services/form_draft_store.dart';
import '../theme/app_theme.dart';

/// Gives a form screen an unfinished copy that survives leaving the screen and
/// closing the app (#1190).
///
/// The screen supplies [draftKind], [draftRecordId] and [draftSnapshot], calls
/// [initDrafts] from `initState`, and [draftReady] once its fields hold their
/// starting values (loaded, then restored from [loadDraft] when one exists).
/// After that every change is saved after a short pause, on leaving the screen
/// and when the app goes to the background. A restore is not a change.
mixin FormDraftMixin<T extends ConsumerStatefulWidget> on ConsumerState<T> {
  String get draftKind;
  String get draftRecordId;

  /// JSON-encodable copy of everything the member can have typed.
  Map<String, dynamic> draftSnapshot();

  /// Fingerprint of the server copy the form started from, null for new records.
  String? draftBaseline;

  /// True while the fields show a restored draft (drives the banner).
  bool draftRestored = false;

  FormDraftStore? _store;
  int? _token;
  DraftAutosaver? _autosaver;
  AppLifecycleListener? _lifecycle;

  void initDrafts() {
    _token = ref.read(draftMemberProvider);
    if (_token == null) return;
    _store = ref.read(formDraftStoreProvider);
    final container = ProviderScope.containerOf(context, listen: false);
    _autosaver = DraftAutosaver(
      snapshot: draftSnapshot,
      write: (fields) async {
        if (!_stillSignedIn(container)) return;
        await _store!.save(
          _token!,
          FormDraft(
            kind: draftKind,
            recordId: draftRecordId,
            fields: fields,
            baseline: draftBaseline,
            savedAt: DateTime.now(),
          ),
        );
      },
    );
    _lifecycle = AppLifecycleListener(
      onPause: () => unawaited(_autosaver!.flush()),
    );
  }

  /// An open form can outlive sign-out (the tabs stay mounted), and its last
  /// write may land after the sign-out wipe. A draft is written only while the
  /// member it is keyed to is still the one signed in.
  bool _stillSignedIn(ProviderContainer container) {
    try {
      return container.read(draftMemberProvider) == _token;
    } catch (e) {
      debugPrint('🟡 Draft not written, sign-in state unreadable: $e');
      return false;
    }
  }

  /// The kept draft for this record, or null (none, expired, unreadable).
  FormDraft? loadDraft() =>
      _token == null ? null : _store!.read(_token!, draftKind, draftRecordId);

  /// The fields now hold their starting state: changes from here are edits.
  void draftReady() => _autosaver?.rebase();

  /// A form-level change that is not a setState (a typed character).
  void draftTouched() => _autosaver?.markChanged();

  /// Removes the kept copy and carries on saving later edits ("Start over").
  Future<void> discardDraft() async {
    draftRestored = false;
    _autosaver?.rebase();
    if (_token != null) {
      await _store!.discard(_token!, draftKind, draftRecordId);
    }
  }

  /// The member chose to keep the draft against a newer server copy: record
  /// [draftBaseline] on it without counting that as an edit.
  Future<void> keepDraftAgainstCurrentBaseline() async {
    _autosaver?.rebase();
    final baseline = draftBaseline;
    if (_token == null || baseline == null) return;
    await _store!.updateBaseline(_token!, draftKind, draftRecordId, baseline);
  }

  /// The form was submitted: remove the kept copy and save nothing more.
  Future<void> finishDraft() async {
    _autosaver?.stop();
    if (_token != null) {
      await _store!.discard(_token!, draftKind, draftRecordId);
    }
  }

  @override
  void setState(VoidCallback fn) {
    super.setState(fn);
    _autosaver?.markChanged();
  }

  @override
  void dispose() {
    _lifecycle?.dispose();
    unawaited(_autosaver?.flush());
    super.dispose();
  }
}

/// "Restored your unfinished entry. Start over" shown above a restored form.
class DraftRestoredBanner extends StatelessWidget {
  const DraftRestoredBanner({super.key, required this.onStartOver});

  final VoidCallback onStartOver;

  @override
  Widget build(BuildContext context) {
    return Container(
      margin: const EdgeInsets.only(bottom: 16),
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 4),
      decoration: BoxDecoration(
        color: AppTheme.warningOrange.withValues(alpha: 0.12),
        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
      ),
      child: Row(
        children: [
          const Expanded(child: Text('Restored your unfinished entry.')),
          TextButton(onPressed: onStartOver, child: const Text('Start over')),
        ],
      ),
    );
  }
}
