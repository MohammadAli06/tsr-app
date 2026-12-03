import '../../../core/utils/api_datetime.dart';

/// A class the extra student is or was in, as a claim shows it.
class ClaimClass {
  final String code;
  final String name;
  final bool current;

  const ClaimClass({
    required this.code,
    required this.name,
    required this.current,
  });

  factory ClaimClass.fromJson(Map<String, dynamic> json) => ClaimClass(
    code: json['code'] as String? ?? '',
    name: json['name'] as String? ?? '',
    current: json['current'] == true,
  );
}

/// What a claim link says before it is accepted: `GET /claims/{code}`.
/// [state] is `valid`, `expired`, `used`, `cancelled`, `waiting`, `refused` or
/// `not_found`. [extraName] and [classes] come with `valid` only.
class ClaimPreview {
  final String state;
  final String? extraName;
  final List<ClaimClass> classes;

  const ClaimPreview({
    required this.state,
    this.extraName,
    this.classes = const [],
  });

  bool get isValid => state == 'valid';

  factory ClaimPreview.fromJson(Map<String, dynamic> json) {
    final extra = json['extra'];
    final extraMap = extra is Map<String, dynamic> ? extra : null;
    return ClaimPreview(
      state: json['state'] as String? ?? 'not_found',
      extraName: extraMap?['name'] as String?,
      classes: [
        for (final c in extraMap?['classes'] as List<dynamic>? ?? const [])
          ClaimClass.fromJson(c as Map<String, dynamic>),
      ],
    );
  }
}

/// How accepting ended without a refusal: the records moved, or a super admin
/// will finish it (`POST /claims/{code}/accept`).
enum ClaimOutcome { linked, waiting }

/// A claim link just made for an extra student:
/// `POST /admin/extra-students/{token}/claim-link`.
class ClaimShare {
  final String code;
  final String url;
  final DateTime expiresAt;

  const ClaimShare({
    required this.code,
    required this.url,
    required this.expiresAt,
  });

  factory ClaimShare.fromJson(Map<String, dynamic> json) => ClaimShare(
    code: json['code'] as String? ?? '',
    url: json['url'] as String? ?? '',
    expiresAt:
        parseApiDateTime(json['expiresAt'] as String?) ??
        (throw const FormatException('A claim link needs an expiry')),
  );
}

/// Where the newest claim for an extra student stands, for Edit student.
enum ClaimLinkState { none, valid, expired, waiting }

/// `GET /admin/extra-students/{token}/claim-link`. [claimedByToken] is the
/// member who accepted and waits for a super admin, `waiting` only.
class ClaimState {
  final ClaimLinkState state;
  final DateTime? expiresAt;
  final int? claimedByToken;

  const ClaimState({required this.state, this.expiresAt, this.claimedByToken});

  factory ClaimState.fromJson(Map<String, dynamic> json) {
    return ClaimState(
      state: ClaimLinkState.values.firstWhere(
        (s) => s.name == json['state'],
        orElse: () => ClaimLinkState.none,
      ),
      expiresAt: parseApiDateTime(json['expiresAt'] as String?),
      claimedByToken: json['claimedByToken'] as int?,
    );
  }
}
