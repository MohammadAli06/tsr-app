import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/student_claim.dart';

/// The four calls behind a claim link (#1136). A refusal is an
/// [ApiException]: its status and `body['code']` say which.
class StudentClaimRepository {
  final ApiClient _apiClient;

  StudentClaimRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  /// What the link says, before the member accepts. Changes nothing.
  Future<ClaimPreview> inspect(String code) async {
    final json = await _apiClient.get<Map<String, dynamic>>(
      AppConstants.claimEndpoint(Uri.encodeComponent(code)),
    );
    return ClaimPreview.fromJson(json);
  }

  /// Accept the link. Throws [ApiException] for expired, used, cancelled,
  /// refused, not registered and not found.
  Future<ClaimOutcome> accept(String code) async {
    final json = await _apiClient.post<Map<String, dynamic>>(
      AppConstants.claimAcceptEndpoint(Uri.encodeComponent(code)),
    );
    switch (json['state']) {
      case 'linked':
        return ClaimOutcome.linked;
      case 'waiting':
        return ClaimOutcome.waiting;
      default:
        throw const ApiException('Unexpected answer to the claim link', 500);
    }
  }

  /// Make a new claim link for the extra student, cancelling any earlier one.
  Future<ClaimShare> share(int extraToken) async {
    final json = await _apiClient.post<Map<String, dynamic>>(
      AppConstants.adminExtraStudentClaimLinkEndpoint(extraToken),
    );
    return ClaimShare.fromJson(json);
  }

  /// The newest claim for the extra student, as Edit student shows it.
  Future<ClaimState> state(int extraToken) async {
    final json = await _apiClient.get<Map<String, dynamic>>(
      AppConstants.adminExtraStudentClaimLinkEndpoint(extraToken),
    );
    return ClaimState.fromJson(json);
  }
}
