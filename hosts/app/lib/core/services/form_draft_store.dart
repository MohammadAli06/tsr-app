import 'dart:async';
import 'dart:convert';

import 'package:firebase_crashlytics/firebase_crashlytics.dart';
import 'package:flutter/foundation.dart';
import 'package:hive_ce/hive.dart';

import '../constants/app_constants.dart';

/// The forms that keep an unfinished copy. A new form adds a constant here.
abstract final class FormDraftKind {
  static const cform = 'cform';
  static const mcq = 'mcq';
}

/// What a member had typed into one form, kept on this device (#1190).
///
/// [fields] is a JSON-encodable snapshot owned by the form. [baseline] is a
/// fingerprint of the server copy an edit started from (null for a new record).
class FormDraft {
  const FormDraft({
    required this.kind,
    required this.recordId,
    required this.fields,
    required this.savedAt,
    this.baseline,
  });

  final String kind;

  /// Names the record within the kind, for example `class:12:new`.
  final String recordId;
  final Map<String, dynamic> fields;
  final String? baseline;
  final DateTime savedAt;

  FormDraft copyWith({DateTime? savedAt, String? baseline}) => FormDraft(
    kind: kind,
    recordId: recordId,
    fields: fields,
    baseline: baseline ?? this.baseline,
    savedAt: savedAt ?? this.savedAt,
  );

  Map<String, dynamic> toJson() => {
    'kind': kind,
    'recordId': recordId,
    'fields': fields,
    'baseline': baseline,
    'savedAt': savedAt.toUtc().toIso8601String(),
  };

  /// Throws when [json] is not a draft; the store treats that as unreadable.
  factory FormDraft.fromJson(Map<String, dynamic> json) => FormDraft(
    kind: json['kind'] as String,
    recordId: json['recordId'] as String,
    fields: Map<String, dynamic>.from(json['fields'] as Map),
    baseline: json['baseline'] as String?,
    savedAt: DateTime.parse(json['savedAt'] as String),
  );
}

/// Reports a draft that could not be read. Never throws: telemetry must not be
/// the reason a form fails to open, and Firebase may not exist in a test.
///
/// Only the error's type and the form kind are reported: a decode error's
/// message can quote the stored text, which is what the member typed.
void reportUnreadableDraft(
  Object error,
  StackTrace stack, {
  String reason = 'Unreadable form draft',
  String kind = 'unknown',
}) {
  final summary = '$reason: ${error.runtimeType} (kind: $kind)';
  debugPrint('🟡 $summary');
  try {
    FirebaseCrashlytics.instance.recordError(
      summary,
      stack,
      reason: reason,
      fatal: false,
    );
  } catch (e) {
    debugPrint('Failed to report an unreadable draft to Crashlytics: $e');
  }
}

/// Keeps each member's unfinished forms in the settings box under
/// `form_draft:<token>:<kind>:<recordId>`, as JSON strings. A draft older than
/// [maxAge] is treated as gone and deleted when met. Sign-out runs [clearAll].
///
/// A draft is a convenience: nothing here throws into a form.
class FormDraftStore {
  FormDraftStore([Box? box, DateTime Function()? now])
    : _box = box,
      _now = now ?? DateTime.now;

  static const maxAge = Duration(days: 7);
  static const _prefix = 'form_draft:';

  /// Bumped whenever a draft is saved or removed, so a list showing the
  /// unfinished forms knows to look again.
  static final ValueNotifier<int> changes = ValueNotifier<int>(0);

  final Box? _box;
  final DateTime Function() _now;

  Box get _settings => _box ?? Hive.box(AppConstants.settingsBoxKey);

  String _key(int token, String kind, String recordId) =>
      '$_prefix$token:$kind:$recordId';

  /// The live draft, or null when absent, unreadable or older than [maxAge].
  /// An unreadable or expired one is deleted.
  FormDraft? read(int token, String kind, String recordId) =>
      _load(_key(token, kind, recordId));

  /// Live drafts of [kind] for [token], newest first; [recordPrefix] narrows by
  /// record id.
  List<FormDraft> list(int token, String kind, {String? recordPrefix}) {
    final start = '$_prefix$token:$kind:';
    final drafts = <FormDraft>[];
    final Iterable<dynamic> keys;
    try {
      keys = _settings.keys.where((k) => '$k'.startsWith(start)).toList();
    } catch (e) {
      debugPrint('🟡 Cannot list form drafts: $e');
      return drafts;
    }
    for (final key in keys) {
      final draft = _load('$key');
      if (draft == null) continue;
      if (recordPrefix != null && !draft.recordId.startsWith(recordPrefix)) {
        continue;
      }
      drafts.add(draft);
    }
    drafts.sort((a, b) => b.savedAt.compareTo(a.savedAt));
    return drafts;
  }

  /// Stores [draft], stamping it with the time of this call.
  Future<void> save(int token, FormDraft draft) async {
    try {
      final stamped = draft.copyWith(savedAt: _now());
      await _settings.put(
        _key(token, draft.kind, draft.recordId),
        jsonEncode(stamped.toJson()),
      );
      changes.value++;
    } catch (e, s) {
      reportUnreadableDraft(
        e,
        s,
        reason: 'Form draft not saved',
        kind: draft.kind,
      );
    }
  }

  /// Changes only the baseline of a kept draft. Unlike [save] it does not move
  /// the saved time: this is not an edit, so the 7 days keep running.
  Future<void> updateBaseline(
    int token,
    String kind,
    String recordId,
    String baseline,
  ) async {
    final draft = read(token, kind, recordId);
    if (draft == null) return;
    try {
      await _settings.put(
        _key(token, kind, recordId),
        jsonEncode(draft.copyWith(baseline: baseline).toJson()),
      );
    } catch (e, s) {
      reportUnreadableDraft(
        e,
        s,
        reason: 'Form draft baseline not updated',
        kind: kind,
      );
    }
  }

  Future<void> discard(int token, String kind, String recordId) async {
    try {
      await _settings.delete(_key(token, kind, recordId));
      changes.value++;
    } catch (e) {
      debugPrint('🟡 Failed to discard a form draft: $e');
    }
  }

  /// Deletes every expired draft of every member (run at app start).
  Future<void> sweepExpired() async {
    try {
      final keys = _settings.keys.where((k) => '$k'.startsWith(_prefix));
      for (final key in keys.toList()) {
        _load('$key');
      }
    } catch (e) {
      debugPrint('🟡 Failed to sweep form drafts: $e');
    }
  }

  /// Deletes every member's drafts.
  Future<void> clearAll() async {
    final box = _settings;
    final keys = box.keys.where((k) => '$k'.startsWith(_prefix)).toList();
    await box.deleteAll(keys);
    changes.value++;
  }

  FormDraft? _load(String key) {
    final Object? stored;
    try {
      stored = _settings.get(key);
    } catch (e) {
      // The box cannot be opened (not an unreadable draft): none to offer.
      debugPrint('🟡 Cannot read form drafts: $e');
      return null;
    }
    if (stored == null) return null;
    try {
      final draft = FormDraft.fromJson(
        jsonDecode(stored as String) as Map<String, dynamic>,
      );
      if (_now().difference(draft.savedAt) <= maxAge) return draft;
    } catch (e, s) {
      // The key is `form_draft:<token>:<kind>:<record>`; only the kind is named.
      final parts = key.split(':');
      reportUnreadableDraft(
        e,
        s,
        kind: parts.length > 2 ? parts[2] : 'unknown',
      );
    }
    unawaited(_settings.delete(key));
    return null;
  }
}
