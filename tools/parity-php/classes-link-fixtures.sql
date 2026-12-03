/*
 * The classes EXTRA-STUDENT LINK fixtures for the PHP parity stack's MariaDB (issue 169, part 5): the same people and rows, in the same meaning, as db/synthetic/classes-link-fixtures.sql (read the header
 * there for the map of tokens, classes and scenarios). Loaded last by tools/classes-contract.sh before every run; a link removes the extra student and moves its rows, so it RESETS everything it owns: every
 * row of tokens 902600 to 902699 (the extra students are deleted and made again; the members and operators keep their accounts), classes 9811 to 9829, sessions 981101 to 981199, quizzes 982001 to 982009,
 * events 982101 to 982109, notifications 982451 to 982459, the class audit rows of those classes, the alias rows, the search outbox rows and the admin access rows the contract caused.
 * The coordinator 902613 is assigned class 9811 through a class_access row (the new API's rule is "gents classes of the city LkCity"); 902617 is assigned 9811 and 9813 (the new API's rules: gents of LkCity, ladies of LkOther).
 */
DELETE FROM student_claims WHERE extra_token BETWEEN 902600 AND 902699;
DELETE FROM outbound_messages WHERE channel = 'search' AND recipient BETWEEN 'person:902600' AND 'person:902699';
DELETE FROM admin_access_log WHERE token BETWEEN 902601 AND 902617 OR token = 902678;
DELETE FROM class_audit_log WHERE class_id BETWEEN 9811 AND 9829;
DELETE FROM token_aliases WHERE old_token BETWEEN 902600 AND 902699;
DELETE FROM user_notifications WHERE user_token BETWEEN 902600 AND 902699;
DELETE FROM notifications WHERE notification_id BETWEEN 982451 AND 982459;
DELETE FROM spot_quiz_responses WHERE token BETWEEN 902600 AND 902699 OR spot_quiz_id BETWEEN 982001 AND 982009;
DELETE FROM spot_quiz_submissions WHERE token BETWEEN 902600 AND 902699 OR spot_quiz_id BETWEEN 982001 AND 982009;
DELETE FROM spot_quiz_questions WHERE spot_quiz_id BETWEEN 982001 AND 982009;
DELETE FROM spot_quizzes WHERE id BETWEEN 982001 AND 982009;
DELETE FROM class_events_registration WHERE token BETWEEN 902600 AND 902699 OR class_event_id BETWEEN 982101 AND 982109;
DELETE FROM class_events WHERE id BETWEEN 982101 AND 982109;
DELETE FROM student_transfers WHERE token_no BETWEEN 902600 AND 902699 OR from_class_id BETWEEN 9811 AND 9829 OR to_class_id BETWEEN 9811 AND 9829;
DELETE FROM class_registrations WHERE token BETWEEN 902600 AND 902699;
DELETE FROM user_guardians WHERE child_token BETWEEN 902600 AND 902699;
DELETE FROM class_attendance WHERE token BETWEEN 902600 AND 902699 OR session_id BETWEEN 981101 AND 981199;
DELETE FROM class_sessions WHERE class_id BETWEEN 9811 AND 9829;
DELETE FROM class_students WHERE token_no BETWEEN 902600 AND 902699 OR class_id BETWEEN 9811 AND 9829;
DELETE FROM classes WHERE id BETWEEN 9811 AND 9829;
DELETE FROM class_access WHERE token IN (902613, 902617);

DELETE FROM users WHERE token BETWEEN 902641 AND 902669 OR token BETWEEN 902680 AND 902699;

INSERT INTO users (token, email, roleid, provider, createdon, name, gender, mobile, city, country)
SELECT v.token, v.email, 0, 'firebase', NOW(), CONCAT('Lk Member ', v.token),
  CASE WHEN v.token IN (902612, 902625, 902633, 902616) THEN '2' WHEN v.token = 902626 THEN NULL ELSE '1' END,
  CONCAT('+91000026', RIGHT(v.token, 4)),
  CASE WHEN v.token BETWEEN 902621 AND 902627 THEN 'Pune' ELSE NULL END,
  CASE WHEN v.token BETWEEN 902621 AND 902627 THEN 'India' ELSE NULL END
FROM (
  SELECT 902601 AS token, 'lk.902601@example.invalid' AS email UNION ALL SELECT 902602, 'lk.902602@example.invalid' UNION ALL SELECT 902603, 'lk.902603@example.invalid'
  UNION ALL SELECT 902604, 'lk.902604@example.invalid' UNION ALL SELECT 902605, 'lk.902605@example.invalid' UNION ALL SELECT 902606, 'lk.902606@example.invalid'
  UNION ALL SELECT 902607, 'lk.902607@example.invalid' UNION ALL SELECT 902608, 'lk.902608@example.invalid' UNION ALL SELECT 902609, 'lk.902609@example.invalid'
  UNION ALL SELECT 902610, 'lk.902610@example.invalid' UNION ALL SELECT 902611, 'lk.902611@example.invalid' UNION ALL SELECT 902612, 'lk.902612@example.invalid'
  UNION ALL SELECT 902613, 'lk.902613@example.invalid' UNION ALL SELECT 902614, 'lk.902614@example.invalid' UNION ALL SELECT 902615, 'lk.902615@example.invalid'
  UNION ALL SELECT 902616, 'lk.902616@example.invalid' UNION ALL SELECT 902617, 'lk.902617@example.invalid'
  UNION ALL SELECT 902621, 'lk.902621@example.invalid' UNION ALL SELECT 902622, 'lk.902622@example.invalid' UNION ALL SELECT 902623, 'lk.902623@example.invalid'
  UNION ALL SELECT 902624, 'lk.902624@example.invalid' UNION ALL SELECT 902625, 'lk.902625@example.invalid' UNION ALL SELECT 902626, 'lk.902626@example.invalid'
  UNION ALL SELECT 902627, 'lk.902627@example.invalid' UNION ALL SELECT 902627, 'lk.902627.b@example.invalid'
  UNION ALL SELECT 902631, 'lk.902631@example.invalid' UNION ALL SELECT 902632, 'lk.902632@example.invalid' UNION ALL SELECT 902633, 'lk.902633@example.invalid'
  UNION ALL SELECT 902670, 'lk.902670@example.invalid' UNION ALL SELECT 902671, 'lk.902671@example.invalid' UNION ALL SELECT 902672, 'lk.902672@example.invalid'
  UNION ALL SELECT 902673, 'lk.902673@example.invalid' UNION ALL SELECT 902674, 'lk.902674@example.invalid' UNION ALL SELECT 902675, 'lk.902675@example.invalid'
  UNION ALL SELECT 902676, 'lk.902676@example.invalid' UNION ALL SELECT 902677, 'lk.902677@example.invalid' UNION ALL SELECT 902678, 'lk.902678@example.invalid'
  UNION ALL SELECT 902679, 'lk.902679@example.invalid') v
WHERE NOT EXISTS (SELECT 1 FROM users u WHERE u.email = v.email);

UPDATE users SET createdon = '2025-01-15 10:00:00', name = CONCAT('Lk Member ', token), mobile = CONCAT('+91000026', RIGHT(token, 4)),
  gender = CASE WHEN token IN (902612, 902625, 902633, 902616, 902675) THEN '2' WHEN token IN (902626, 902674) THEN NULL ELSE '1' END,
  roleid = CASE WHEN token <= 902610 THEN 1 WHEN token = 902611 THEN 3 WHEN token = 902612 THEN 4 WHEN token IN (902613, 902617, 902678) THEN 5 ELSE 0 END,
  city = CASE WHEN token BETWEEN 902621 AND 902627 THEN 'Pune' ELSE NULL END,
  country = CASE WHEN token BETWEEN 902621 AND 902627 THEN 'India' ELSE NULL END
WHERE token BETWEEN 902601 AND 902639 OR token BETWEEN 902670 AND 902679;

-- The extra students: the stand-in email (their own token at thestrongrope.com: the synthetic-stack guard allows no blank one), no sign-in identity, never signed in; the exceptions are the ones the refusals need.
INSERT INTO users (token, email, roleid, createdon, name, gender, mobile, firebase_uid, lastlogin) VALUES
  (902641, '902641@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902641', '1', '', NULL, NULL), (902642, '902642@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902642', '1', '', NULL, NULL),
  (902643, '902643@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902643', '1', '', NULL, NULL), (902644, '902644@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902644', '2', '', NULL, NULL),
  (902645, '902645@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902645', '1', '', NULL, NULL), (902651, '902651@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902651', '1', '', NULL, NULL),
  (902652, '902652@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902652', '1', '', NULL, NULL), (902653, '902653@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902653', '1', '', NULL, NULL),
  (902654, '902654@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902654', '2', '', NULL, NULL), (902655, '902655@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902655', '1', '', NULL, NULL),
  (902656, '902656@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902656', '1', '', NULL, '2025-10-01 10:00:00'),
  (902657, 'lk.902657@example.invalid', 0, '2025-01-15 10:00:00', 'Lk Member 902657', '1', '', NULL, NULL),
  (902658, '902658@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902658', '1', '', 'lk-uid-902658', NULL), (902659, '902659@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902659', '1', '', NULL, NULL),
  (902661, '902661@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902661', '1', '', NULL, NULL), (902662, '902662@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902662', '1', '', NULL, NULL),
  (902663, '902663@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902663', '2', '', NULL, NULL), (902664, '902664@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902664', '1', '', NULL, NULL),
  (902665, '902665@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902665', NULL, '', NULL, NULL), (902666, '902666@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902666', '1', '', NULL, NULL),
  (902667, '902667@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902667', '2', '', NULL, NULL),
  (902681, '902681@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902681', '1', '', NULL, NULL), (902682, '902682@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902682', '1', '', NULL, NULL),
  (902683, '902683@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902683', '1', '', NULL, NULL), (902684, '902684@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902684', '1', '', NULL, NULL),
  (902685, '902685@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902685', '1', '', NULL, NULL), (902686, '902686@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902686', '1', '', NULL, NULL),
  (902687, '902687@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902687', '1', '', NULL, NULL), (902688, '902688@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902688', '1', '', NULL, NULL),
  (902689, '902689@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902689', '1', '', NULL, NULL), (902690, '902690@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902690', '1', '', NULL, NULL),
  (902692, '902692@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902692', '1', '', NULL, NULL), (902693, '902693@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902693', '1', '', NULL, NULL),
  (902694, '902694@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902694', '1', '', NULL, NULL), (902695, '902695@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902695', '1', '', NULL, NULL),
  (902696, '902696@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902696', '1', '', NULL, NULL), (902697, '902697@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902697', '2', '', NULL, NULL),
  (902698, '902698@thestrongrope.com', 0, '2025-01-15 10:00:00', 'Lk Member 902698', '1', '', NULL, NULL);

INSERT INTO class_access (class_id, token) VALUES (9811, 902613), (9811, 902617), (9813, 902617);

INSERT INTO classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (9811, 'LK-G-811', 1, 'lklnk9811', 'Lk Class One', 3, '2025-09-01', 902615, 1, 'Offline', 'LkCity', 'India', 'Lk Hall', 'A', 902601),
  (9812, 'LK-G-812', 1, 'lklnk9812', 'Lk Class Two', 3, '2025-09-01', 902615, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601),
  (9813, 'LK-L-813', 1, 'lklnk9813', 'Lk Ladies Class', 3, '2025-09-01', 902616, 2, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601),
  (9814, 'LK-G-814', 1, 'lklnk9814', 'Lk Closed Class', 3, '2025-09-01', 902615, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'I', 902601),
  (9815, 'LK-G-815', 1, 'lklnk9815', 'Lk Class Five', 3, '2025-09-01', 902615, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601),
  (9816, 'LK-G-816', 1, 'lklnk9816', 'Lk Taught By An Extra', 3, '2025-09-01', 902659, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601);

INSERT INTO class_students (id, class_id, token_no, joined_on, mcq_admin, removed_at, removed_reason, removed_by, status) VALUES
  (982501, 9811, 902641, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982502, 9814, 902641, '2025-08-01', 0, '2025-09-15 00:00:00', 'Lk left', 902601, 'I'),
  (982503, 9815, 902621, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982511, 9811, 902642, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982512, 9811, 902622, '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982513, 9812, 902642, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982514, 9815, 902622, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982515, 9815, 902622, '2025-09-02', 0, NULL, NULL, NULL, 'A'),
  (982521, 9811, 902643, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982522, 9811, 902623, '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982523, 9812, 902643, '2025-09-01', 0, '2025-10-01 00:00:00', 'Lk left', 902601, 'I'),
  (982531, 9813, 902644, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982541, 9813, 902645, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982542, 9812, 902645, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982551, 9811, 902651, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982552, 9814, 902651, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982553, 9812, 902651, '2025-09-01', 0, '2025-10-01 00:00:00', 'Lk left', 902601, 'I'),
  (982554, 9811, 902624, '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982555, 9812, 902624, '2025-09-10', 0, '2025-10-02 00:00:00', 'Lk left', 902601, 'I'),
  (982561, 9811, 902652, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982562, 9812, 902653, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982563, 9813, 902654, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982564, 9811, 902655, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982565, 9811, 902656, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982566, 9811, 902657, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982567, 9811, 902658, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982568, 9816, 902659, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982571, 9811, 902661, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982572, 9811, 902662, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982573, 9813, 902663, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982574, 9812, 902664, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982575, 9811, 902665, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982576, 9811, 902666, '2025-09-01', 0, '2025-10-01 00:00:00', 'Lk left', 902601, 'I'),
  (982577, 9811, 902667, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982578, 9811, 902681, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982579, 9812, 902681, '2025-09-01', 0, '2025-10-01 00:00:00', 'Lk left', 902601, 'I'),
  (982580, 9811, 902682, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982581, 9811, 902672, '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982582, 9811, 902683, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982583, 9811, 902684, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982584, 9812, 902684, '2025-09-01', 0, '2025-10-01 00:00:00', 'Lk left', 902601, 'I'),
  (982585, 9814, 902684, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982586, 9811, 902685, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982587, 9811, 902686, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982588, 9811, 902687, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982589, 9811, 902688, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982590, 9811, 902692, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982591, 9813, 902697, '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982592, 9811, 902694, '2025-09-01', 0, NULL, NULL, NULL, 'A');
UPDATE class_students SET created_at = CONCAT(joined_on, ' 08:00:00') WHERE class_id BETWEEN 9811 AND 9829;

INSERT INTO class_sessions (id, class_id, teacher, conducted_on, conducted, duration, created_by, created_at) VALUES
  (981101, 9811, 902615, '2025-10-06', 1, 45, 902615, '2025-10-06 12:00:00'),
  (981102, 9811, 902615, '2025-10-13', 1, 45, 902615, '2025-10-13 12:00:00'),
  (981103, 9812, 902615, '2025-10-07', 1, 45, 902615, '2025-10-07 12:00:00'),
  (981104, 9812, 902615, '2025-10-14', 1, 45, 902615, '2025-10-14 12:00:00'),
  (981106, 9813, 902616, '2025-10-08', 1, 45, 902616, '2025-10-08 12:00:00');

INSERT INTO class_attendance (id, session_id, token, name, extra_student, present, recitation) VALUES
  (982301, 981101, 902641, NULL, 0, 1, 2000),
  (982302, 981102, 902641, NULL, 0, 0, 0),
  (982303, 981103, 902641, 'Lk Name List One', 1, 1, 0),
  (982311, 981101, 902642, NULL, 0, 1, 1000),
  (982312, 981102, 902642, NULL, 0, 1, 0),
  (982313, 981101, 902622, NULL, 0, 0, 5000),
  (982314, 981103, 902622, NULL, 0, 1, 0),
  (982315, 981103, 902622, NULL, 0, 1, 100),
  (982317, 981104, 902622, 'Lk Name List Two', 1, 1, 0),
  (982318, 981104, 902642, NULL, 0, 1, 0),
  (982321, 981101, 902643, NULL, 0, 1, 0),
  (982322, 981102, 902643, NULL, 0, 0, 0),
  (982323, 981101, 902623, NULL, 0, 1, 3000),
  (982331, 981106, 902644, NULL, 0, 1, 500),
  (982341, 981106, 902645, NULL, 0, 1, 0),
  (982342, 981103, 902645, NULL, 0, 0, 0),
  (982351, 981101, 902651, NULL, 0, 1, 1000),
  (982352, 981101, 902624, NULL, 0, 0, 2000),
  (982353, 981102, 902651, NULL, 0, 1, 0),
  (982361, 981101, 902661, NULL, 0, 1, 0),
  (982362, 981101, 902662, NULL, 0, 1, 0),
  (982363, 981106, 902663, NULL, 0, 1, 0),
  (982364, 981103, 902664, NULL, 0, 1, 0);

INSERT INTO class_registrations (id, token, for_classid, status, created_at) VALUES
  (982601, 902641, 9815, 'Pending', '2025-09-20 10:00:00'),
  (982611, 902642, 9815, 'Pending', '2025-09-20 10:00:00'),
  (982612, 902622, 9815, 'Accepted', '2025-09-21 10:00:00'),
  (982613, 902642, 9816, 'Pending', '2025-09-22 10:00:00'),
  (982621, 902643, 9815, 'Pending', '2025-09-20 10:00:00'),
  (982622, 902623, 9815, 'Rejected', '2025-09-21 10:00:00'),
  (982631, 902651, 9815, 'Pending', '2025-09-20 10:00:00'),
  (982632, 902624, 9815, 'Pending', '2025-09-21 10:00:00');

INSERT INTO class_events (id, name, start_date, end_date, registration_start_date) VALUES
  (982101, 'Lk Event One', '2025-12-01 10:00:00', '2025-12-01 12:00:00', '2025-11-01 00:00:00'),
  (982102, 'Lk Event Two', '2025-12-08 10:00:00', '2025-12-08 12:00:00', '2025-11-01 00:00:00'),
  (982103, 'Lk Event Three', '2025-12-15 10:00:00', '2025-12-15 12:00:00', '2025-11-01 00:00:00');

INSERT INTO class_events_registration (id, class_event_id, class_id, token, status, completed, deleted_at) VALUES
  (982701, 982101, 9811, 902641, 'A', NULL, NULL),
  (982702, 982102, 9811, 902641, 'A', NULL, '2025-10-01 00:00:00'),
  (982711, 982101, 9811, 902642, 'A', 1, NULL),
  (982712, 982101, 9811, 902622, 'A', 0, NULL),
  (982713, 982103, 9811, 902642, 'A', NULL, '2025-10-01 00:00:00'),
  (982714, 982103, 9811, 902622, 'A', NULL, NULL),
  (982715, 982102, 9811, 902642, 'A', NULL, NULL),
  (982716, 982102, 9811, 902622, 'A', NULL, '2025-10-02 00:00:00'),
  (982721, 982101, 9811, 902643, 'A', 1, NULL),
  (982722, 982101, 9811, 902623, 'A', 0, NULL),
  (982731, 982101, 9811, 902651, 'A', 1, NULL),
  (982732, 982101, 9811, 902624, 'A', 0, NULL);

INSERT INTO spot_quizzes (id, code, language_id, level_id, name, class_id, restrict_to_class, published_at, published_by, created_by, created_at) VALUES
  (982001, 'LKQ982001', 1, 3, 'Lk quiz one', 9811, 1, '2025-10-10 10:00:00', 902615, 902615, '2025-10-10 09:00:00'),
  (982002, 'LKQ982002', 1, 3, 'Lk quiz two', 9811, 1, '2025-10-11 10:00:00', 902615, 902615, '2025-10-11 09:00:00');
INSERT INTO spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer) VALUES
  (982011, 982001, 0, 'Lk q1', 'a', 'b', 1), (982012, 982001, 0, 'Lk q2', 'a', 'b', 1),
  (982013, 982002, 0, 'Lk q3', 'a', 'b', 1), (982014, 982002, 0, 'Lk q4', 'a', 'b', 1);
INSERT INTO spot_quiz_submissions (id, spot_quiz_id, token, created_at) VALUES
  (982801, 982002, 902641, '2025-10-12 10:00:00'),
  (982811, 982001, 902642, '2025-10-12 10:00:00'),
  (982812, 982001, 902622, '2025-10-12 11:00:00'),
  (982821, 982001, 902643, '2025-10-12 10:00:00'),
  (982822, 982001, 902623, '2025-10-12 11:00:00'),
  (982831, 982001, 902651, '2025-10-12 10:00:00'),
  (982832, 982001, 902624, '2025-10-12 11:00:00');
INSERT INTO spot_quiz_responses (id, spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) VALUES
  (982901, 982002, 982013, 902641, 'a', 'a', 1), (982902, 982002, 982014, 902641, 'b', 'a', 0),
  (982911, 982001, 982011, 902642, 'a', 'a', 1), (982912, 982001, 982012, 902642, 'b', 'a', 0),
  (982913, 982001, 982011, 902622, 'a', 'a', 1), (982914, 982001, 982012, 902622, 'a', 'a', 1),
  (982921, 982001, 982011, 902643, 'a', 'a', 1), (982922, 982001, 982012, 902643, 'a', 'a', 1),
  (982923, 982001, 982011, 902623, 'b', 'a', 0), (982924, 982001, 982012, 902623, 'b', 'a', 0),
  (982931, 982001, 982011, 902651, 'a', 'a', 1), (982932, 982001, 982011, 902624, 'b', 'a', 0);

INSERT INTO student_transfers (id, token_no, from_class_id, to_class_id, type, reason, transferred_by, transferred_at) VALUES
  (982401, 902641, 9811, 9812, 'transfer', 'Lk move', 902601, '2025-10-01 10:00:00'),
  (982402, 902642, 9811, 9812, 'promotion', 'Lk promoted', 902601, '2025-10-01 10:00:00'),
  (982403, 902643, 9812, 9811, 'demotion', 'Lk demoted', 902601, '2025-10-01 10:00:00'),
  (982404, 902651, 9811, 9812, 'transfer', 'Lk move', 902601, '2025-10-01 10:00:00'),
  (982405, 902621, 9815, 9811, 'transfer', 'Lk member move', 902601, '2025-10-02 10:00:00');

INSERT INTO notifications (notification_id, title, body, target_audience_criteria, created_by) VALUES
  (982451, 'Lk notice one', 'Lk body', '{}', 902601), (982452, 'Lk notice two', 'Lk body', '{}', 902601);
INSERT INTO user_notifications (id, notification_id, user_token, is_read, created_at) VALUES
  (982461, 982451, 902641, 0, '2025-10-03 10:00:00'), (982462, 982452, 902641, 1, '2025-10-03 10:00:00'),
  (982463, 982451, 902621, 0, '2025-10-03 10:00:00'),
  (982464, 982451, 902642, 0, '2025-10-03 10:00:00'), (982465, 982451, 902622, 0, '2025-10-03 10:00:00');

INSERT INTO user_guardians (id, parent_token, child_token, relationship, status, source, created_by) VALUES
  (982571, NULL, 902652, NULL, 'invited', 'link', 1),
  (982572, NULL, 902689, NULL, 'invited', 'link', 1);

INSERT INTO token_aliases (old_token, member_token, linked_by) VALUES (902691, 902621, 902601);

-- The claims (issue 177). Oldest first, so the newest of an extra student has the highest id. Valid ones expire in three days, the expired ones a day ago (PHP's date() runs in UTC).
INSERT INTO student_claims (code, extra_token, created_by, status, expires_at, claimed_by_token) VALUES
  ('c1a10000000000000000000000000011', 902681, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000012', 902682, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000013', 902683, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000014', 902689, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000015', 902685, (SELECT id FROM users WHERE token = 902614), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000017', 902686, (SELECT id FROM users WHERE token = 902601), 'cancelled', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000018', 902686, (SELECT id FROM users WHERE token = 902601), 'used', UTC_TIMESTAMP() + INTERVAL 3 DAY, 902671),
  ('c1a10000000000000000000000000016', 902686, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() - INTERVAL 1 DAY, NULL),
  ('c1a10000000000000000000000000019', 902692, (SELECT id FROM users WHERE token = 902613), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000021', 902684, (SELECT id FROM users WHERE token = 902613), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000023', 902690, (SELECT id FROM users WHERE token = 902601), 'cancelled', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000024', 902690, (SELECT id FROM users WHERE token = 902601), 'used', UTC_TIMESTAMP() + INTERVAL 3 DAY, 902671),
  ('c1a10000000000000000000000000025', 902690, (SELECT id FROM users WHERE token = 902601), 'waiting', UTC_TIMESTAMP() + INTERVAL 3 DAY, 902676),
  ('c1a10000000000000000000000000026', 902690, (SELECT id FROM users WHERE token = 902601), 'waiting', UTC_TIMESTAMP() + INTERVAL 3 DAY, 902677),
  ('c1a10000000000000000000000000022', 902690, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() - INTERVAL 1 DAY, NULL),
  ('c1a10000000000000000000000000028', 902694, (SELECT id FROM users WHERE token = 902601), 'cancelled', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000027', 902694, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000029', 902695, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000030', 902695, (SELECT id FROM users WHERE token = 902601), 'used', UTC_TIMESTAMP() + INTERVAL 3 DAY, 902673),
  ('c1a10000000000000000000000000033', 902696, (SELECT id FROM users WHERE token = 902601), 'waiting', UTC_TIMESTAMP() + INTERVAL 3 DAY, 902677),
  ('c1a10000000000000000000000000031', 902687, (SELECT id FROM users WHERE token = 902601), 'valid', UTC_TIMESTAMP() + INTERVAL 3 DAY, NULL),
  ('c1a10000000000000000000000000032', 902688, (SELECT id FROM users WHERE token = 902601), 'waiting', UTC_TIMESTAMP() + INTERVAL 3 DAY, 902677);

-- classes_before_create replaces the link of every inserted class with a random string; an UPDATE keeps ours.
UPDATE classes SET link = CONCAT('lklnk', id) WHERE id BETWEEN 9811 AND 9829;
