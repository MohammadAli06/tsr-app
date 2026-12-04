import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:share_plus/share_plus.dart';

import '../models/student_claim.dart';
import '../repositories/student_claim_repository.dart';

final studentClaimRepositoryProvider = Provider<StudentClaimRepository>(
  (ref) => StudentClaimRepository(),
);

/// What the claim [code] says. No automatic retry: a failure shows at once,
/// with Try again, instead of after Riverpod's default 40 seconds.
final claimPreviewProvider = FutureProvider.autoDispose
    .family<ClaimPreview, String>(
      (ref, code) => ref.read(studentClaimRepositoryProvider).inspect(code),
      retry: (retryCount, error) => null,
    );

/// Where the newest claim for the extra student at [token] stands.
final claimStateProvider = FutureProvider.autoDispose.family<ClaimState, int>(
  (ref, token) => ref.read(studentClaimRepositoryProvider).state(token),
  retry: (retryCount, error) => null,
);

/// Opens the system share sheet with [text]. A provider so a test can see what
/// would be shared without a share sheet.
final claimShareSheetProvider = Provider<Future<void> Function(String text)>(
  (ref) =>
      (text) => SharePlus.instance.share(ShareParams(text: text)),
);
