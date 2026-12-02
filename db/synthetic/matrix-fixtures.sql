/*
 * The MATRIX lane fixtures (the Student Matrix, issue 176) for the new API's database: the same members, classes, enrolments, sessions, attendance and quizzes as tools/parity-php/matrix-fixtures.sql.
 * Loaded by tools/contract-matrix.sh through psql (it uses \gset); resets every row it owns by token, class id and row id. Synthetic only.
 * Lane block: tokens 929001 to 929099 (emails mx.<token>@example.invalid; a second account of one number is mx.<token>b@example.invalid), classes 99101 to 99129, other row ids 9790000 to 9799999, codes MX-*, cities Mxville and Mxother.
 * Every date is T less n days, T being today in IST asked of the database (now() at time zone 'Asia/Kolkata'). T-3m, T-6m, T-12m use the database's month arithmetic. Every row is at least 2 days from a period boundary.
 * Every published_at is an explicit wall time, 10:00 on its day. Levels are the base data: 1 SALMAN, 2 ABUZAR, 3 MIQDAD.
 *
 * Callers: 929001 super admin (role 1)  929002 gents admin (3)  929003 ladies admin (4)  929004 coordinator mx_coord (5; one access rule per gender with the condition city Mxville: classes 99101 99102 99104 99107)  929005 coordinator with no class mx_empty (5)  929006 plain member mx_plain.
 * Classes: 99101 MX-G-2 gents ABUZAR Mxville teacher 929011; 99107 MX-G-10 gents ABUZAR Mxville teacher 929011; 99102 MX-G-1 gents SALMAN Mxville teacher 929012 (held by TWO accounts, Mx Teacher One and Mx Teacher Two);
 *   99104 MX-L-1 ladies ABUZAR Mxville no teacher; 99106 MX-G-6 gents ABUZAR Mxother teacher 929099 (no account); 99103 MX-G-3 gents MIQDAD Mxother teacher 929023; 99105 MX-G-5 gents ABUZAR Mxother CLOSED teacher 929024.
 * Members: 929021 Mx Alpha (99101, 99102, joined before T-12m)  929022 mx beta (99101, joined T-120)  929023 Mx Gamma (99101: three memberships, joined null, joined T-50, removed)  929024 Mx Delta (99101, status I)
 *   929025 (99101, removed only)  929026 Mx Twin A and Mx Twin B (two accounts, 99101)  929027 (99101, no account)  929028 "=1+1 Mx Formula" (99107)  929029 Mx Lady (99104)  929030 (99105 and 99103 only)  929031 Mx Far (99106).
 * Sessions of 99101 filed by 929011: held T-10, T-20, T-40, T-200, T-12m-20; not held T-15; held but deleted T-25. Attendance: Alpha present T-10 and T-20, absent T-40; beta present T-10 and a name-list row (extra_student 1) present T-20; Gamma present T-40.
 * Quizzes of 99101: Q1 T-5 (3 questions), Q2 T-30 (2), Q3 T-8 (2, deactivated), Q4 T-12m-20 (2). Alpha answers all of Q1 (2 right) and one of Q2 (wrong); Gamma answers Q3 only. 99107: Q5 T-9 with no questions.
 * Teaching by 929021: held T-11 in 99106; held T-12 and not held T-13 in 99105; held T-14 in 99103; deleted T-16 in 99105; held T-5m+10 in 99105. 929023 leads 99103 (no session); 929024 leads only the closed 99105.
 *
 * Expected for mx_coord (12 months; the 3 month figure after "/"):
 *   Alpha MX-G-2     attendance 50 / 67   mcqAttempted 100   mcqScore 40   teaches "ABUZAR, MIQDAD"   conduction 80 / 75
 *   beta MX-G-2      67                   0                  0             null                      null
 *   Gamma MX-G-2     33                   0                  0             "MIQDAD"                  null
 *   Delta MX-G-2     0                    0                  0             null                      null
 *   929028 MX-G-10   null                 0                  null          null                      null
 *   929029 MX-L-1    null                 null               null          null                      null
 */
select (now() at time zone 'Asia/Kolkata')::date as t \gset
select (:'t'::date - interval '12 months')::date as f12 \gset

INSERT INTO identity.users (token, email)
SELECT v.token, v.email FROM (VALUES
  (929001, 'mx.929001@example.invalid'), (929002, 'mx.929002@example.invalid'), (929003, 'mx.929003@example.invalid'), (929004, 'mx.929004@example.invalid'), (929005, 'mx.929005@example.invalid'), (929006, 'mx.929006@example.invalid'),
  (929011, 'mx.929011@example.invalid'), (929012, 'mx.929012@example.invalid'), (929012, 'mx.929012b@example.invalid'),
  (929021, 'mx.929021@example.invalid'), (929022, 'mx.929022@example.invalid'), (929023, 'mx.929023@example.invalid'), (929024, 'mx.929024@example.invalid'), (929025, 'mx.929025@example.invalid'),
  (929026, 'mx.929026@example.invalid'), (929026, 'mx.929026b@example.invalid'), (929028, 'mx.929028@example.invalid'), (929029, 'mx.929029@example.invalid'), (929030, 'mx.929030@example.invalid'), (929031, 'mx.929031@example.invalid')
) AS v (token, email)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.email = v.email);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile)
SELECT u.id, v.name, CASE WHEN u.token IN (929003, 929029) THEN '2' ELSE '1' END,
       CASE WHEN u.email LIKE '%b@%' THEN '+91000094' ELSE '+91000093' END || right(u.token::text, 4)
FROM (VALUES
  ('mx.929001@example.invalid', 'Mx Super'), ('mx.929002@example.invalid', 'Mx Gents Admin'), ('mx.929003@example.invalid', 'Mx Ladies Admin'), ('mx.929004@example.invalid', 'Mx Coordinator'),
  ('mx.929005@example.invalid', 'Mx Empty Coordinator'), ('mx.929006@example.invalid', 'Mx Plain'), ('mx.929011@example.invalid', 'Mx Teacher Eleven'),
  ('mx.929012@example.invalid', 'Mx Teacher One'), ('mx.929012b@example.invalid', 'Mx Teacher Two'), ('mx.929021@example.invalid', 'Mx Alpha'), ('mx.929022@example.invalid', 'mx beta'),
  ('mx.929023@example.invalid', 'Mx Gamma'), ('mx.929024@example.invalid', 'Mx Delta'), ('mx.929025@example.invalid', 'Mx Removed'), ('mx.929026@example.invalid', 'Mx Twin A'),
  ('mx.929026b@example.invalid', 'Mx Twin B'), ('mx.929028@example.invalid', '=1+1 Mx Formula'), ('mx.929029@example.invalid', 'Mx Lady'), ('mx.929030@example.invalid', 'Mx Two Classes'),
  ('mx.929031@example.invalid', 'Mx Far')
) AS v (email, name) JOIN identity.users u ON u.email = v.email
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile;

DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 929001 AND 929099);
INSERT INTO access.user_roles (user_id, roleid)
SELECT u.id, v.roleid FROM (VALUES (929001, 1), (929002, 3), (929003, 4), (929004, 5), (929005, 5)) AS v (token, roleid) JOIN identity.users u ON u.token = v.token;

DELETE FROM access.user_permissions WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 929001 AND 929099);
DELETE FROM access.class_access_rule_conditions WHERE rule_id BETWEEN 9790001 AND 9790009;
DELETE FROM access.class_access_rules WHERE id BETWEEN 9790001 AND 9790009;
INSERT INTO access.class_access_rules (id, token, gender, note, created_at) VALUES
  (9790001, 929004, 1, 'Mx gents Mxville', now()), (9790002, 929004, 2, 'Mx ladies Mxville', now());
INSERT INTO access.class_access_rule_conditions (rule_id, field, negate, value) VALUES
  (9790001, 'city', false, 'Mxville'), (9790002, 'city', false, 'Mxville');

DELETE FROM assessment.spot_quiz_responses WHERE spot_quiz_id BETWEEN 9790101 AND 9790199;
DELETE FROM assessment.spot_quiz_questions WHERE spot_quiz_id BETWEEN 9790101 AND 9790199;
DELETE FROM assessment.spot_quizzes WHERE id BETWEEN 9790101 AND 9790199 OR class_id BETWEEN 99101 AND 99129;
DELETE FROM classes.class_attendance WHERE session_id BETWEEN 9790601 AND 9790699;
DELETE FROM classes.class_sessions WHERE id BETWEEN 9790601 AND 9790699 OR class_id BETWEEN 99101 AND 99129;
DELETE FROM classes.class_schedules WHERE class_id BETWEEN 99101 AND 99129;
DELETE FROM classes.class_students WHERE class_id BETWEEN 99101 AND 99129;
DELETE FROM classes.classes WHERE id BETWEEN 99101 AND 99129;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (99101, 'MX-G-2', 71, 'mxlnk99101', 'Mx Class G2', 2, DATE '2019-01-07', 929011, 1, 'Offline', 'Mxville', 'India', 'Mx Hall', 'A', 900315),
  (99107, 'MX-G-10', 71, 'mxlnk99107', 'Mx Class G10', 2, DATE '2019-01-07', 929011, 1, 'Offline', 'Mxville', 'India', 'Mx Hall', 'A', 900315),
  (99102, 'MX-G-1', 71, 'mxlnk99102', 'Mx Class G1', 1, DATE '2019-01-07', 929012, 1, 'Offline', 'Mxville', 'India', 'Mx Hall', 'A', 900315),
  (99104, 'MX-L-1', 71, 'mxlnk99104', 'Mx Ladies Class', 2, DATE '2019-01-07', NULL, 2, 'Offline', 'Mxville', 'India', 'Mx Hall', 'A', 900315),
  (99106, 'MX-G-6', 71, 'mxlnk99106', 'Mx Class G6', 2, DATE '2019-01-07', 929099, 1, 'Offline', 'Mxother', 'India', 'Mx Hall', 'A', 900315),
  (99103, 'MX-G-3', 71, 'mxlnk99103', 'Mx Class G3', 3, DATE '2019-01-07', 929023, 1, 'Offline', 'Mxother', 'India', 'Mx Hall', 'A', 900315),
  (99105, 'MX-G-5', 71, 'mxlnk99105', 'Mx Closed Class', 2, DATE '2019-01-07', 929024, 1, 'Offline', 'Mxother', 'India', 'Mx Hall', 'I', 900315);

INSERT INTO classes.class_students (id, class_id, token_no, joined_on, mcq_admin, removed_at, removed_reason, removed_by, status) VALUES
  (9790501, 99101, 929021, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790502, 99102, 929021, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790503, 99101, 929022, :'t'::date - 120, 0, NULL, NULL, NULL, 'A'),
  (9790504, 99101, 929023, NULL, 0, NULL, NULL, NULL, 'A'),
  (9790505, 99101, 929023, :'t'::date - 50, 0, NULL, NULL, NULL, 'A'),
  (9790506, 99101, 929023, :'t'::date - 300, 0, (:'t'::date - 100)::timestamptz, 'Mx left', 900315, 'I'),
  (9790507, 99101, 929024, :'f12'::date - 30, 0, NULL, NULL, NULL, 'I'),
  (9790508, 99101, 929025, :'t'::date - 200, 0, (:'t'::date - 100)::timestamptz, 'Mx left', 900315, 'I'),
  (9790509, 99101, 929026, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790510, 99101, 929027, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790511, 99107, 929028, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790512, 99104, 929029, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790513, 99105, 929030, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790514, 99103, 929030, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A'),
  (9790515, 99106, 929031, :'f12'::date - 30, 0, NULL, NULL, NULL, 'A');

INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted, non_conduction_reason, duration, attendance, created_by, created_at, deleted_at) VALUES
  (9790601, 99101, 929011, :'t'::date - 10, 1, NULL, 45, NULL, 929011, now(), NULL),
  (9790602, 99101, 929011, :'t'::date - 20, 1, NULL, 45, NULL, 929011, now(), NULL),
  (9790603, 99101, 929011, :'t'::date - 40, 1, NULL, 45, NULL, 929011, now(), NULL),
  (9790604, 99101, 929011, :'t'::date - 200, 1, NULL, 45, NULL, 929011, now(), NULL),
  (9790605, 99101, 929011, :'f12'::date - 20, 1, NULL, 45, NULL, 929011, now(), NULL),
  (9790606, 99101, 929011, :'t'::date - 15, 0, 'Mx reason', NULL, NULL, 929011, now(), NULL),
  (9790607, 99101, 929011, :'t'::date - 25, 1, NULL, 45, NULL, 929011, now(), now()),
  (9790611, 99106, 929021, :'t'::date - 11, 1, NULL, 45, NULL, 929021, now(), NULL),
  (9790612, 99105, 929021, :'t'::date - 12, 1, NULL, 45, NULL, 929021, now(), NULL),
  (9790613, 99105, 929021, :'t'::date - 13, 0, 'Mx reason', NULL, NULL, 929021, now(), NULL),
  (9790614, 99103, 929021, :'t'::date - 14, 1, NULL, 45, NULL, 929021, now(), NULL),
  (9790615, 99105, 929021, :'t'::date - 16, 1, NULL, 45, NULL, 929021, now(), now()),
  (9790616, 99105, 929021, (:'t'::date - interval '5 months')::date + 10, 1, NULL, 45, NULL, 929021, now(), NULL);

INSERT INTO classes.class_attendance (id, session_id, token, name, extra_student, present, recitation) VALUES
  (9790701, 9790601, 929021, NULL, 0, 1, 0), (9790702, 9790601, 929022, NULL, 0, 1, 0),
  (9790703, 9790602, 929021, NULL, 0, 1, 0), (9790704, 9790602, 929022, 'Mx Name List', 1, 1, 0),
  (9790705, 9790603, 929021, NULL, 0, 0, 0), (9790706, 9790603, 929023, NULL, 0, 1, 0);

INSERT INTO assessment.spot_quizzes (id, code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, topic, published_at, published_by, deactivated_at, created_by, created_at) VALUES
  (9790101, 'MXQ9790101', NULL, 71, 2, 'Mx quiz 1', 99101, 1, 'Mx Topic 1', ((:'t'::date - 5) + time '10:00') AT TIME ZONE 'UTC', 929011, NULL, 929011, now()),
  (9790102, 'MXQ9790102', NULL, 71, 2, 'Mx quiz 2', 99101, 1, 'Mx Topic 2', ((:'t'::date - 30) + time '10:00') AT TIME ZONE 'UTC', 929011, NULL, 929011, now()),
  (9790103, 'MXQ9790103', NULL, 71, 2, 'Mx quiz 3', 99101, 1, 'Mx Topic 3', ((:'t'::date - 8) + time '10:00') AT TIME ZONE 'UTC', 929011, ((:'t'::date - 7) + time '10:00') AT TIME ZONE 'UTC', 929011, now()),
  (9790104, 'MXQ9790104', NULL, 71, 2, 'Mx quiz 4', 99101, 1, 'Mx Topic 4', ((:'f12'::date - 20) + time '10:00') AT TIME ZONE 'UTC', 929011, NULL, 929011, now()),
  (9790105, 'MXQ9790105', NULL, 71, 2, 'Mx quiz 5', 99107, 1, 'Mx Topic 5', ((:'t'::date - 9) + time '10:00') AT TIME ZONE 'UTC', 929011, NULL, 929011, now());

INSERT INTO assessment.spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer) VALUES
  (9790201, 9790101, false, 'Mx q1', 'a', 'b', 1), (9790202, 9790101, false, 'Mx q2', 'a', 'b', 1), (9790203, 9790101, false, 'Mx q3', 'a', 'b', 1),
  (9790204, 9790102, false, 'Mx q4', 'a', 'b', 1), (9790205, 9790102, false, 'Mx q5', 'a', 'b', 1),
  (9790206, 9790103, false, 'Mx q6', 'a', 'b', 1), (9790207, 9790103, false, 'Mx q7', 'a', 'b', 1),
  (9790208, 9790104, false, 'Mx q8', 'a', 'b', 1), (9790209, 9790104, false, 'Mx q9', 'a', 'b', 1);

INSERT INTO assessment.spot_quiz_responses (id, spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) VALUES
  (9790301, 9790101, 9790201, 929021, 'a', 'a', 1), (9790302, 9790101, 9790202, 929021, 'a', 'a', 1), (9790303, 9790101, 9790203, 929021, 'b', 'a', 0),
  (9790304, 9790102, 9790204, 929021, 'b', 'a', 0),
  (9790305, 9790103, 9790206, 929023, 'a', 'a', 1), (9790306, 9790103, 9790207, 929023, 'a', 'a', 1);
