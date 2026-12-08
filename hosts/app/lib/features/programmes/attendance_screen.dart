import 'package:dio/dio.dart';
import 'package:file_selector/file_selector.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/network/api_client.dart';
import '../../core/permissions/capabilities.dart';
import '../../core/utils/share_bytes.dart';
import 'attendance_review.dart';

List<AttendanceJson> _items(Object? value) =>
    (value as List).cast<AttendanceJson>();

class AttendanceScreen extends ConsumerStatefulWidget {
  const AttendanceScreen({super.key});
  @override
  ConsumerState<AttendanceScreen> createState() => _AttendanceScreenState();
}

class _AttendanceScreenState extends ConsumerState<AttendanceScreen> {
  final api = ApiClient();
  int gender = 1;
  int? programme, roster;
  List<AttendanceJson> programmes = [],
      rosters = [],
      members = [],
      sessions = [];
  bool busy = false;
  String? error;
  String get root => '/admin/programmes/$gender';
  String get path => '$root/rosters/$roster';

  @override
  void initState() {
    super.initState();
    if (!ref
        .read(capabilitiesProvider)
        .can('programme-attendance:record', classGender: 1)) {
      gender = 2;
    }
    WidgetsBinding.instance.addPostFrameCallback((_) => run(load));
  }

  Future<void> run(Future<void> Function() action) async {
    if (!mounted || busy) return;
    setState(() {
      busy = true;
      error = null;
    });
    try {
      await action();
    } catch (e) {
      if (mounted) setState(() => error = e.toString());
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  Future<void> load() async {
    final data = await api.get<AttendanceJson>(root);
    programmes = _items(data['programmes']);
    rosters = _items(data['rosters']);
    if (!programmes.any((p) => p['id'] == programme)) {
      programme = programmes.firstOrNull?['id'] as int?;
    }
    await selectRoster();
  }

  List<AttendanceJson> get available =>
      rosters.where((r) => r['programmeId'] == programme).toList();
  Future<void> selectRoster() async {
    if (!available.any((r) => r['id'] == roster)) {
      roster = available.firstOrNull?['id'] as int?;
    }
    members = [];
    sessions = [];
    if (roster != null) {
      final data = await api.get<AttendanceJson>(path);
      members = _items(data['members']);
      sessions = _items(data['sessions']);
    }
  }

  Future<String?> ask(String title, String label) async {
    String value = '';
    return showDialog<String>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(title),
        content: TextField(
          autofocus: true,
          maxLength: 120,
          decoration: InputDecoration(labelText: label),
          onChanged: (v) => value = v.trim(),
          onSubmitted: (v) => Navigator.pop(ctx, v.trim()),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, value),
            child: const Text('Continue'),
          ),
        ],
      ),
    );
  }

  Future<void> create(bool isRoster) async {
    final name = await ask(isRoster ? 'New roster' : 'New programme', 'Name');
    if (name == null || name.isEmpty) return;
    final result = await api.post<AttendanceJson>(
      isRoster ? '$root/$programme/rosters' : root,
      data: {'name': name},
    );
    if (isRoster) {
      roster = result['id'] as int;
    } else {
      programme = result['id'] as int;
      roster = null;
    }
    await load();
  }

  Future<void> updateMembers(Set<int> tokens) async {
    await api.put<void>(
      '$path/members',
      data: {
        'tokens': tokens.toList(),
        'previous': members.map((m) => m['token']).toList(),
      },
    );
    await selectRoster();
  }

  Future<void> addMember() async {
    final q = await ask(
      'Find a member',
      'Name or token (at least 2 characters)',
    );
    if (q == null || q.length < 2) return;
    final result = _items(
      await api.get<List<dynamic>>('$root/members', queryParameters: {'q': q}),
    );
    if (!mounted) return;
    final current = members.map((m) => m['token'] as int).toSet();
    final token = await showDialog<int>(
      context: context,
      builder: (ctx) => SimpleDialog(
        title: const Text('Select a member'),
        children: [
          if (result.isEmpty)
            const Padding(
              padding: EdgeInsets.all(16),
              child: Text('No matching members'),
            ),
          for (final m in result)
            ListTile(
              enabled: !current.contains(m['token']),
              title: Text(m['name'] as String),
              subtitle: Text('Member ${m['token']} · ${m['classNumber']}'),
              onTap: () => Navigator.pop(ctx, m['token']),
            ),
        ],
      ),
    );
    if (token != null) await updateMembers({...current, token});
  }

  Future<void> schedule() async {
    final now = DateTime.now();
    final day = await showDatePicker(
      context: context,
      initialDate: now,
      firstDate: DateTime(2000),
      lastDate: DateTime(now.year + 5),
    );
    if (day == null) return;
    await api.post<void>(
      '$path/sessions',
      data: {'date': day.toIso8601String().substring(0, 10)},
    );
    await selectRoster();
  }

  Future<void> download() async {
    final bytes = await api.get<List<int>>(
      '$path/workbook',
      options: Options(responseType: ResponseType.bytes),
    );
    await shareBytes(bytes, 'attendance-$roster.xlsx');
  }

  Future<void> upload() async {
    final file = await openFile(
      acceptedTypeGroups: [
        const XTypeGroup(
          label: 'Excel workbook',
          extensions: ['xlsx'],
          uniformTypeIdentifiers: ['org.openxmlformats.spreadsheetml.sheet'],
          mimeTypes: [
            'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
          ],
        ),
      ],
    );
    if (file == null) return;
    if (await file.length() > 4 * 1024 * 1024) {
      throw const FormatException('Choose an XLSX workbook under 4 MiB.');
    }
    final preview = await api.post<AttendanceJson>(
      '$path/preview',
      data: await file.readAsBytes(),
      options: Options(
        contentType:
            'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
      ),
    );
    if (!mounted) return;
    final skipped = await Navigator.push<List<int>>(
      context,
      MaterialPageRoute(
        builder: (_) => AttendanceReview(
          rows: _items(preview['rows']),
          names: {
            for (final m in members) m['token'] as int: m['name'] as String,
          },
          sessions: {
            for (final s in sessions) s['id'] as int: s['date'] as String,
          },
        ),
      ),
    );
    if (skipped == null) return;
    final saved = await api.post<AttendanceJson>(
      '$path/confirm',
      data: {'previewId': preview['id'], 'skipped': skipped},
    );
    if (mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            '${saved['saved']} marks saved · ${saved['skipped']} rows skipped',
          ),
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final access = ref.watch(capabilitiesProvider);
    return Scaffold(
      appBar: AppBar(title: const Text('Programme attendance')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (busy) const LinearProgressIndicator(),
            if (error != null)
              ListTile(
                title: Text(error!),
                trailing: TextButton(
                  onPressed: busy ? null : () => run(load),
                  child: const Text('Reload'),
                ),
              ),
            Wrap(
              spacing: 8,
              children: [
                for (final g in [1, 2])
                  if (access.can('programme-attendance:record', classGender: g))
                    ChoiceChip(
                      label: Text(g == 1 ? 'Gents' : 'Ladies'),
                      selected: gender == g,
                      onSelected: busy
                          ? null
                          : (_) => run(() async {
                              gender = g;
                              programme = null;
                              roster = null;
                              programmes = [];
                              rosters = [];
                              members = [];
                              sessions = [];
                              await load();
                            }),
                    ),
              ],
            ),
            dropdown(
              'Programme',
              programmes,
              programme,
              (id) => run(() async {
                programme = id;
                roster = null;
                await selectRoster();
              }),
            ),
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton.icon(
                onPressed: busy ? null : () => run(() => create(false)),
                icon: const Icon(Icons.add),
                label: const Text('New programme'),
              ),
            ),
            if (programme != null) ...[
              dropdown(
                'Roster',
                available,
                roster,
                (id) => run(() async {
                  roster = id;
                  await selectRoster();
                }),
              ),
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton.icon(
                  onPressed: busy ? null : () => run(() => create(true)),
                  icon: const Icon(Icons.group_add_outlined),
                  label: const Text('New roster'),
                ),
              ),
            ],
            if (roster != null) ...[
              const Divider(),
              ExpansionTile(
                title: Text('Roster members (${members.length})'),
                initiallyExpanded: members.isEmpty,
                children: [
                  for (final m in members)
                    ListTile(
                      title: Text(m['name'] as String),
                      subtitle: Text('Member ${m['token']}'),
                      onTap: () => openAttendanceHistory(
                        context,
                        gender,
                        m['token'] as int,
                        m['name'] as String,
                      ),
                      trailing: IconButton(
                        tooltip: 'Remove from future sessions',
                        icon: const Icon(Icons.person_remove_outlined),
                        onPressed: busy
                            ? null
                            : () => run(
                                () => updateMembers(
                                  members
                                      .where((v) => v['token'] != m['token'])
                                      .map((v) => v['token'] as int)
                                      .toSet(),
                                ),
                              ),
                      ),
                    ),
                  TextButton.icon(
                    onPressed: busy ? null : () => run(addMember),
                    icon: const Icon(Icons.person_add_alt),
                    label: const Text('Add member'),
                  ),
                ],
              ),
              ExpansionTile(
                title: Text('Sessions (${sessions.length})'),
                initiallyExpanded: sessions.isEmpty,
                children: [
                  for (final s in sessions)
                    ListTile(
                      title: Text(s['date'] as String),
                      subtitle: Text('Session #${s['id']}'),
                    ),
                  TextButton.icon(
                    onPressed: busy || members.isEmpty
                        ? null
                        : () => run(schedule),
                    icon: const Icon(Icons.event),
                    label: const Text('Add session'),
                  ),
                ],
              ),
              if (sessions.isNotEmpty) ...[
                const SizedBox(height: 16),
                OutlinedButton.icon(
                  onPressed: busy ? null : () => run(download),
                  icon: const Icon(Icons.download),
                  label: const Text('Download attendance sheet'),
                ),
                FilledButton.icon(
                  onPressed: busy ? null : () => run(upload),
                  icon: const Icon(Icons.upload_file),
                  label: const Text('Upload and review'),
                ),
              ],
            ],
          ],
        ),
      ),
    );
  }

  Widget dropdown(
    String label,
    List<AttendanceJson> choices,
    int? id,
    ValueChanged<int?> change,
  ) => InputDecorator(
    decoration: InputDecoration(labelText: label),
    child: DropdownButtonHideUnderline(
      child: DropdownButton<int>(
        isExpanded: true,
        value: choices.any((v) => v['id'] == id) ? id : null,
        hint: Text('Choose a ${label.toLowerCase()}'),
        items: [
          for (final v in choices)
            DropdownMenuItem(
              value: v['id'] as int,
              child: Text(v['name'] as String),
            ),
        ],
        onChanged: busy ? null : change,
      ),
    ),
  );
}

Future<void> openAttendanceHistory(
  BuildContext context,
  int gender,
  int token,
  String name,
) async {
  final history = ApiClient().get<List<dynamic>>(
    '/admin/programmes/$gender/members/$token/history',
  );
  await Navigator.push<void>(
    context,
    MaterialPageRoute(
      builder: (_) => Scaffold(
        appBar: AppBar(title: Text('$name · Attendance')),
        body: FutureBuilder<List<dynamic>>(
          future: history,
          builder: (context, snapshot) {
            if (snapshot.hasError) {
              return Center(child: Text(snapshot.error.toString()));
            }
            if (!snapshot.hasData) {
              return const Center(child: CircularProgressIndicator());
            }
            final rows = _items(snapshot.data);
            if (rows.isEmpty) {
              return const Center(
                child: Text('No programme attendance recorded.'),
              );
            }
            return ListView(
              children: [
                for (final r in rows)
                  ListTile(
                    title: Text(r['programme'] as String),
                    subtitle: Text('${r['roster']} · ${r['date']}'),
                    trailing: Text(markLabel(r['mark'])),
                  ),
              ],
            );
          },
        ),
      ),
    ),
  );
}
