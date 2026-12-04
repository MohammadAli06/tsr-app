import 'package:hive_ce/hive.dart';

/// A Hive box in memory: real Hive does file I/O, which never completes under
/// the widget tester's fake clock. Only what the draft store calls is built.
class MemoryBox implements Box {
  final Map<dynamic, dynamic> data = {};

  @override
  dynamic get(dynamic key, {dynamic defaultValue}) =>
      data.containsKey(key) ? data[key] : defaultValue;

  @override
  Future<void> put(dynamic key, dynamic value) async => data[key] = value;

  @override
  Future<void> delete(dynamic key) async => data.remove(key);

  @override
  Future<int> deleteAll(Iterable<dynamic> keys) async {
    keys.toList().forEach(data.remove);
    return keys.length;
  }

  @override
  Iterable<dynamic> get keys => data.keys.toList();

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
