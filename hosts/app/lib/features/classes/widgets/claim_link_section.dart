import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../claim/models/student_claim.dart';
import '../../claim/providers/student_claim_provider.dart';

/// The claim link part of Edit student for an extra student (#1136): share a
/// link the student can open to claim their own records, see where it stands,
/// and for a claim waiting on a super admin, start the Link with that member.
/// The caller shows it only to someone the app already lets link.
class ClaimLinkSection extends ConsumerStatefulWidget {
  final int extraToken;

  /// Opens the Link dialog with the waiting member's token filled in.
  final void Function(int memberToken) onLinkMember;

  const ClaimLinkSection({
    super.key,
    required this.extraToken,
    required this.onLinkMember,
  });

  @override
  ConsumerState<ClaimLinkSection> createState() => _ClaimLinkSectionState();
}

class _ClaimLinkSectionState extends ConsumerState<ClaimLinkSection> {
  bool _sharing = false;
  String? _error;

  Future<void> _share() async {
    if (_sharing) return;
    setState(() {
      _sharing = true;
      _error = null;
    });
    try {
      final link = await ref
          .read(studentClaimRepositoryProvider)
          .share(widget.extraToken);
      ref.invalidate(claimStateProvider(widget.extraToken));
      await ref.read(claimShareSheetProvider)(
        'Open this link in The Strong Rope app to claim your class '
        'records:\n${link.url}',
      );
    } catch (e) {
      if (mounted) setState(() => _error = userMessage(e));
    } finally {
      if (mounted) setState(() => _sharing = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(claimStateProvider(widget.extraToken));
    return state.when(
      loading: () => const Padding(
        padding: EdgeInsets.all(AppTheme.spacingSM),
        child: Center(child: CircularProgressIndicator()),
      ),
      error: (e, _) => Column(
        children: [
          Text(userMessage(e), textAlign: TextAlign.center),
          TextButton(
            onPressed: () =>
                ref.invalidate(claimStateProvider(widget.extraToken)),
            child: const Text('Try again'),
          ),
        ],
      ),
      data: _body,
    );
  }

  Widget _body(ClaimState claim) {
    final waitingToken = claim.claimedByToken;
    if (claim.state == ClaimLinkState.waiting && waitingToken != null) {
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'The member accepted the claim link, but a super admin must '
            'finish it. Member token: $waitingToken.',
          ),
          OutlinedButton(
            onPressed: () => widget.onLinkMember(waitingToken),
            child: const Text('Link this member'),
          ),
        ],
      );
    }

    final expires = claim.expiresAt;
    final note = switch (claim.state) {
      ClaimLinkState.valid when expires != null =>
        'Expires on ${_date(expires)}.',
      ClaimLinkState.expired => 'The last claim link expired unused.',
      _ => null,
    };
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (note != null) Text(note),
        if (_error != null)
          Text(
            _error!,
            key: const Key('claim-share-error'),
            style: TextStyle(color: AppTheme.errorRed),
          ),
        OutlinedButton(
          onPressed: _sharing ? null : _share,
          child: Text(
            note == null ? 'Share claim link' : 'Share a new claim link',
          ),
        ),
      ],
    );
  }

  static String _date(DateTime when) =>
      DateFormat('d MMM yyyy').format(when.toLocal());
}
