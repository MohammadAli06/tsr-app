import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../network/api_client.dart';
import '../providers/form_draft_provider.dart';
import '../services/form_draft_store.dart';
import '../theme/app_theme.dart';

/// What the screen showing the cards knows about the member's access.
enum DraftAccess {
  /// The class or set loaded: its drafts may be offered.
  granted,

  /// The server said 403 or 404: its drafts are discarded, never shown.
  refused,

  /// Not known (loading, offline): hide the drafts but keep them.
  unknown,
}

/// The access a failed or successful load proves.
DraftAccess draftAccessFor({required bool loaded, Object? error}) {
  if (loaded) return DraftAccess.granted;
  if (error is ApiException && isAccessRefused(error)) {
    return DraftAccess.refused;
  }
  return DraftAccess.unknown;
}

/// True when the server refused or does not know the record (403, 404).
bool isAccessRefused(Object error) =>
    error is ApiException &&
    (error.statusCode == 403 || error.statusCode == 404);

/// "Unfinished ... Continue / Discard" cards for the drafts of one kind whose
/// record id starts with [recordPrefix] (#1190). Shown only once [access] says
/// the member can reach the class or set.
class UnfinishedDraftCards extends ConsumerStatefulWidget {
  const UnfinishedDraftCards({
    super.key,
    required this.kind,
    required this.recordPrefix,
    required this.access,
    required this.describe,
    required this.onContinue,
  });

  final String kind;
  final String recordPrefix;
  final DraftAccess access;
  final String Function(FormDraft draft) describe;
  final void Function(FormDraft draft) onContinue;

  @override
  ConsumerState<UnfinishedDraftCards> createState() =>
      _UnfinishedDraftCardsState();
}

class _UnfinishedDraftCardsState extends ConsumerState<UnfinishedDraftCards> {
  List<FormDraft> _drafts = const [];

  @override
  void initState() {
    super.initState();
    FormDraftStore.changes.addListener(_changed);
    _load();
  }

  @override
  void dispose() {
    FormDraftStore.changes.removeListener(_changed);
    super.dispose();
  }

  void _changed() {
    if (mounted) _load();
  }

  @override
  void didUpdateWidget(UnfinishedDraftCards old) {
    super.didUpdateWidget(old);
    if (old.access != widget.access) _load();
  }

  Future<void> _load() async {
    final token = ref.read(draftMemberProvider);
    if (token == null || widget.access == DraftAccess.unknown) {
      _drafts = const [];
      return;
    }
    final store = ref.read(formDraftStoreProvider);
    final found = store.list(
      token,
      widget.kind,
      recordPrefix: widget.recordPrefix,
    );
    if (widget.access == DraftAccess.refused) {
      for (final d in found) {
        await store.discard(token, d.kind, d.recordId);
      }
      if (mounted) setState(() => _drafts = const []);
      return;
    }
    setState(() => _drafts = found);
  }

  Future<void> _discard(FormDraft draft) async {
    final token = ref.read(draftMemberProvider);
    if (token == null) return;
    await ref
        .read(formDraftStoreProvider)
        .discard(token, draft.kind, draft.recordId);
    if (mounted) _load();
  }

  @override
  Widget build(BuildContext context) {
    if (_drafts.isEmpty) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 16, 16, 0),
      child: Column(
        children: [
          for (final draft in _drafts)
            Card(
              key: ValueKey('draft:${draft.recordId}'),
              margin: const EdgeInsets.only(bottom: 8),
              child: Padding(
                padding: const EdgeInsets.all(12),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        const Icon(
                          Icons.edit_note_rounded,
                          color: AppTheme.warningOrange,
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: Text(
                            widget.describe(draft),
                            style: const TextStyle(fontWeight: FontWeight.w600),
                          ),
                        ),
                      ],
                    ),
                    Text(
                      'Last changed ${DateFormat('d MMM, h:mm a').format(draft.savedAt.toLocal())}',
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                    Align(
                      alignment: Alignment.centerRight,
                      child: Wrap(
                        children: [
                          TextButton(
                            onPressed: () => _discard(draft),
                            child: const Text('Discard'),
                          ),
                          TextButton(
                            onPressed: () => widget.onContinue(draft),
                            child: const Text('Continue'),
                          ),
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
        ],
      ),
    );
  }
}
