import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../features/home/providers/recent_actions_provider.dart';
import '../services/form_draft_store.dart';

/// The one store every form keeps its unfinished copy in.
final formDraftStoreProvider = Provider<FormDraftStore>(
  (ref) => FormDraftStore(),
);

/// Whose drafts these are: the signed-in member's token, or null for a guest or
/// when signed out (no draft is kept or shown without one).
final draftMemberProvider = Provider<int?>(
  (ref) => ref.watch(recentActionsMemberProvider),
);
