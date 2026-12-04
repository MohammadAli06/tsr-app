import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/network/api_client.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../models/student_claim.dart';
import '../providers/student_claim_provider.dart';

/// What a member is told for a link that cannot be used, by the state the
/// server reports (on opening, or when accepting).
const _messages = <String, String>{
  'expired': 'This link has expired. Ask for a new one.',
  'used': 'This link has already been used.',
  'cancelled': 'This link was cancelled. Ask for a new one.',
  'refused': 'This link cannot be used with this account. Ask for a new one.',
  'not_found': 'We could not find this link. It may be wrong.',
  'waiting': 'You already accepted this link. A super admin will finish it.',
};

const _fallbackMessage = 'This link cannot be used. Ask for a new one.';
const _linkedMessage = 'Done. The records are now on your account.';
const _waitingMessage = 'Thank you. A super admin will finish this for you.';

/// The state a refused accept reports: the body's `code`, else from the status.
String _refusalState(ApiException e) {
  final code = e.body?['code'];
  if (code is String && _messages.containsKey(code)) return code;
  return switch (e.statusCode) {
    404 => 'not_found',
    409 => 'refused',
    410 => 'expired',
    _ => '',
  };
}

/// A claim link (#1136): shows whose records it moves to you and accepts. A
/// signed-out person signs in first and returns here.
class ClaimScreen extends ConsumerStatefulWidget {
  const ClaimScreen({super.key, required this.code});

  final String code;

  @override
  ConsumerState<ClaimScreen> createState() => _ClaimScreenState();
}

class _ClaimScreenState extends ConsumerState<ClaimScreen> {
  bool _accepting = false;

  /// What replaces the Accept button once accepting ended: a state from
  /// [_messages], or the finished message.
  String? _result;

  Future<void> _accept() async {
    if (_accepting) return;
    setState(() => _accepting = true);
    try {
      final outcome = await ref
          .read(studentClaimRepositoryProvider)
          .accept(widget.code);
      if (!mounted) return;
      setState(() {
        _accepting = false;
        _result = outcome == ClaimOutcome.linked
            ? 'linked'
            : 'accepted_waiting';
      });
    } catch (e) {
      if (!mounted) return;
      final state = e is ApiException ? _refusalState(e) : '';
      setState(() {
        _accepting = false;
        if (state.isNotEmpty) _result = state;
      });
      if (state.isEmpty) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(userMessage(e))));
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final preview = ref.watch(claimPreviewProvider(widget.code));

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Claim link')),
      body: preview.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (e, _) => _Message(
          userMessage(e),
          action: ElevatedButton(
            onPressed: () => ref.invalidate(claimPreviewProvider(widget.code)),
            child: const Text('Try again'),
          ),
        ),
        data: _body,
      ),
    );
  }

  Widget _body(ClaimPreview preview) {
    final result = _result;
    if (result == 'linked') {
      return _Message(
        _linkedMessage,
        action: OutlinedButton(
          onPressed: () => context.go(AppRoutes.home),
          child: const Text('Go to home'),
        ),
      );
    }
    if (result == 'accepted_waiting') return const _Message(_waitingMessage);
    if (result != null) return _Message(_messages[result] ?? _fallbackMessage);
    if (!preview.isValid) {
      return _Message(_messages[preview.state] ?? _fallbackMessage);
    }
    return _AcceptForm(
      preview: preview,
      accepting: _accepting,
      onAccept: _accept,
    );
  }
}

class _Message extends StatelessWidget {
  const _Message(this.text, {this.action});

  final String text;
  final Widget? action;

  @override
  Widget build(BuildContext context) => Center(
    child: Padding(
      padding: const EdgeInsets.all(AppTheme.spacing2XL),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            text,
            textAlign: TextAlign.center,
            style: Theme.of(context).textTheme.titleMedium,
          ),
          if (action != null) ...[
            const SizedBox(height: AppTheme.spacingLG),
            action!,
          ],
        ],
      ),
    ),
  );
}

class _AcceptForm extends StatelessWidget {
  const _AcceptForm({
    required this.preview,
    required this.accepting,
    required this.onAccept,
  });

  final ClaimPreview preview;
  final bool accepting;
  final VoidCallback onAccept;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    final name = (preview.extraName ?? '').trim();
    final who = name.isEmpty ? 'a student' : name;

    return ListView(
      padding: const EdgeInsets.all(AppTheme.spacingLG),
      children: [
        Text(
          'A class admin says $who is you. Accepting moves $who\'s class '
          'records to your account.',
          style: textTheme.titleMedium,
        ),
        if (preview.classes.isNotEmpty) ...[
          const SizedBox(height: AppTheme.spacingLG),
          Text('Classes', style: textTheme.titleSmall),
          const SizedBox(height: AppTheme.spacingSM),
          for (final c in preview.classes)
            Text('${c.code}: ${c.name}${c.current ? '' : ' (left)'}'),
        ],
        const SizedBox(height: AppTheme.spacing2XL),
        ElevatedButton(
          onPressed: accepting ? null : onAccept,
          child: accepting
              ? const SizedBox(
                  height: 20,
                  width: 20,
                  child: CircularProgressIndicator(strokeWidth: 2),
                )
              : const Text('Accept'),
        ),
      ],
    );
  }
}
