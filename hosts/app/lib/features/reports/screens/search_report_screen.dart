import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_client.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../auth/providers/auth_provider.dart';

String _date(DateTime d) =>
    '${d.year}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// What readers search for in the Library, over a period: the most searched
/// queries and the searches that found nothing. The server holds every rule
/// (the permission, the 90-day limit); this screen only asks and shows.
/// [now] is the clock, so a test can fix the day.
class SearchReportScreen extends ConsumerStatefulWidget {
  const SearchReportScreen({super.key, this.now});

  final DateTime Function()? now;

  @override
  ConsumerState<SearchReportScreen> createState() => _SearchReportScreenState();
}

class _SearchReportScreenState extends ConsumerState<SearchReportScreen> {
  late final DateTime _today;
  late DateTime _from;
  late DateTime _to;
  late Future<Map<String, dynamic>> _report;

  @override
  void initState() {
    super.initState();
    final utc = (widget.now ?? DateTime.now)().toUtc();
    _today = DateTime(utc.year, utc.month, utc.day);
    _to = _today;
    _from = DateTime(_today.year, _today.month, _today.day - 29);
    _report = _load();
  }

  Future<Map<String, dynamic>> _load() => ref
      .read(apiClientProvider)
      .getSearchReport(from: _date(_from), to: _date(_to));

  Future<void> _pickDates() async {
    final range = await showDateRangePicker(
      context: context,
      firstDate: DateTime(2021, 11),
      lastDate: _today,
      initialDateRange: DateTimeRange(start: _from, end: _to),
    );
    if (range == null) return;
    setState(() {
      _from = range.start;
      _to = range.end;
      _report = _load();
    });
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Search report')),
      body: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: [
          OutlinedButton.icon(
            onPressed: _pickDates,
            icon: const Icon(Icons.date_range),
            label: Text('${_date(_from)} to ${_date(_to)}'),
          ),
          const SizedBox(height: 4),
          const Text('Days are counted in UTC'),
          const SizedBox(height: 12),
          FutureBuilder<Map<String, dynamic>>(
            future: _report,
            builder: (context, snapshot) {
              // A new period keeps the old answer in the snapshot until the
              // new one arrives: show neither the old lists nor an old error.
              final data = snapshot.data;
              final loading = snapshot.connectionState != ConnectionState.done;
              if (loading || (data == null && !snapshot.hasError)) {
                return const Padding(
                  padding: EdgeInsets.all(24),
                  child: Center(child: CircularProgressIndicator()),
                );
              }
              if (snapshot.hasError) return _error(snapshot.error!);
              return _body(data!);
            },
          ),
        ],
      ),
    );
  }

  Widget _error(Object error) {
    final message = error is ApiException
        ? error.message
        : 'The report could not be loaded.';
    return Text(message);
  }

  Widget _body(Map<String, dynamic> data) {
    final leftOut = data['left_out'] as int? ?? 0;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (leftOut > 0) ...[
          Text('$leftOut searches left out'),
          const SizedBox(height: 12),
        ],
        _section('Most searched', data['top'] as List<dynamic>),
        _section('Found nothing', data['no_results'] as List<dynamic>),
      ],
    );
  }

  /// One list; each row's count is its `searches` field (in the second list,
  /// the searches that found nothing).
  Widget _section(String title, List<dynamic> rows) {
    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 8),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
              child: Text(
                title,
                style: Theme.of(
                  context,
                ).textTheme.titleSmall?.copyWith(fontWeight: FontWeight.bold),
              ),
            ),
            if (rows.isEmpty)
              const Padding(
                padding: EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                child: Text('No searches in this period'),
              )
            else
              for (final row in rows.cast<Map<String, dynamic>>())
                ListTile(
                  dense: true,
                  title: Text(row['query'] as String),
                  subtitle: Text(row['surface'] as String),
                  trailing: Text('${row['searches']}'),
                ),
          ],
        ),
      ),
    );
  }
}
