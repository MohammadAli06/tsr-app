-- Data load, domain classes: one transaction. Row refusals are counted by staging.load_table, never raised.
begin;
select staging.load_table('classes', 'class_levels', 'classes.class_levels');
select staging.load_table('classes', 'class_events', 'classes.class_events');
select staging.load_table('classes', 'class_events_registration', 'classes.class_events_registration');
select staging.load_table('classes', 'tags', 'classes.tags');
select staging.load_table('classes', 'topics', 'classes.topics');
select staging.load_table('classes', 'teachers', 'classes.teachers');
select staging.load_table('classes', 'teachers_history', 'classes.teachers_history');
select staging.load_table('classes', 'classes', 'classes.classes');
select staging.load_table('classes', 'class_schedules', 'classes.class_schedules');
select staging.load_table('classes', 'class_schedule_topics', 'classes.class_schedule_topics');
select staging.load_table('classes', 'class_sessions', 'classes.class_sessions');
select staging.load_table('classes', 'class_attendance', 'classes.class_attendance');
select staging.load_table('classes', 'class_students', 'classes.class_students');
select staging.load_table('classes', 'class_tags', 'classes.class_tags');
select staging.load_table('classes', 'class_audit_log', 'classes.class_audit_log');
select staging.load_table('classes', 'guides', 'classes.guides');
select staging.load_table('classes', 'student_transfers', 'classes.student_transfers');
select staging.load_table('classes', 'syllabus', 'classes.syllabus');
-- student_claims: three time columns, all UTC, so --source-tz UTC reads them right. No column is converted differently.
--   expires_at: PHP's own clock. web/models/studentclaims.php:48 (date('Y-m-d H:i:s', time() + ...)) and the comparisons at :187, :234 and
--     studentlink.php:282 use date(), and PHP runs with date.timezone = UTC (webapp-php.ini:23, .docker/webapp-php-prod.ini:31). The +5:30
--     shift is get_current_time() only (web/functions.php:697), which this code never calls. A non-UTC --source-tz would misread this column.
--   created_at, updated_at: the database's clock. PHP never writes them (insert at studentclaims.php:58 omits them; the updates at studentclaims.php:55 and :184 and studentlink.php:279 and
--     :290 set no updated_at), so the column default current_timestamp() and ON UPDATE fill them; the PDO connection sets no session
--     time_zone (web/functions.php:559-560), so that is the server's zone, UTC in production (owner, 5 Dec 2026).
select staging.load_table('classes', 'student_claims', 'classes.student_claims');
commit;
