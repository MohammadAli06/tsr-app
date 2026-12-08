import 'package:flutter/material.dart';

typedef AttendanceJson = Map<String, dynamic>;

String markLabel(Object? mark) => switch (mark) {
  0 => 'In person',
  1 => 'Online',
  2 => 'Absent',
  _ => 'Unmarked',
};

class AttendanceReview extends StatefulWidget {
  const AttendanceReview({
    super.key,
    required this.rows,
    required this.names,
    required this.sessions,
  });
  final List<AttendanceJson> rows;
  final Map<int, String> names;
  final Map<int, String> sessions;
  @override
  State<AttendanceReview> createState() => _AttendanceReviewState();
}

class _AttendanceReviewState extends State<AttendanceReview> {
  final skipped = <int>{};
  @override
  Widget build(BuildContext context) {
    final flagged = widget.rows.where((r) => r['error'] != null).length;
    final changed = widget.rows
        .where((r) => r['error'] == null && (r['changes'] as List).isNotEmpty)
        .length;
    return Scaffold(
      appBar: AppBar(title: const Text('Review attendance')),
      body: Column(
        children: [
          ListTile(
            title: Text('$changed rows with changes'),
            subtitle: Text('$flagged rows need review'),
          ),
          Expanded(
            child: ListView.builder(
              itemCount: widget.rows.length,
              itemBuilder: (context, i) {
                final r = widget.rows[i];
                final row = r['row'] as int;
                final token = r['memberReference'] as int?;
                final title =
                    'Row $row · ${widget.names[token] ?? (token == null ? 'Unknown member' : 'Member $token')}';
                if (r['error'] != null) {
                  return CheckboxListTile(
                    title: Text(title),
                    subtitle: Text('${r['error']}\nSkip this row'),
                    value: skipped.contains(row),
                    onChanged: (v) => setState(() {
                      if (v == true) {
                        skipped.add(row);
                      } else {
                        skipped.remove(row);
                      }
                    }),
                  );
                }
                final changes = (r['changes'] as List).cast<AttendanceJson>();
                return ListTile(
                  title: Text(title),
                  subtitle: Text(
                    changes.isEmpty
                        ? 'No changes'
                        : changes
                              .map(
                                (c) =>
                                    '${widget.sessions[c['sessionId']] ?? 'Session'} (#${c['sessionId']}) · ${markLabel(c['previous'])} → ${markLabel(c['mark'])}',
                              )
                              .join('\n'),
                  ),
                );
              },
            ),
          ),
          SafeArea(
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: FilledButton(
                onPressed: skipped.length == flagged && changed > 0
                    ? () => Navigator.pop(context, skipped.toList())
                    : null,
                child: const Text('Confirm attendance'),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
