/*
 * The classes EXTRA-STUDENT LINK fixtures for the new API's database (issue 169, part 5): the people and records the link contract files change or read.
 * tools/parity-php/classes-link-fixtures.sql holds the same rows, in the same meaning, for the PHP parity stack. Loaded last by tools/classes-contract.sh before every run; a link removes the extra
 * student and moves its rows, so it RESETS everything it owns: every row of tokens 902600 to 902699 (the extra students and their accounts are deleted and made again; the members and operators keep their
 * accounts), classes 9811 to 9829, sessions 981101 to 981199, quizzes 982001 to 982009, events 982101 to 982109, notifications 982451 to 982459, the class audit rows of those classes, the alias rows, the
 * outbox events and the admin access rows the contract caused. Synthetic only: emails lk.<token>@example.invalid (the extra students: their own token at thestrongrope.com), mobiles +91000026xxxx. Row ids 98xxxx.
 * The link limits one operator to 30 previews and links an hour, so the files spread their calls over ten super admins (about ten each).
 *
 *   902601 to 902610  super admins (role 1)        902611 gents admin (role 3)    902612 ladies admin (role 4)    902613 coordinator (role 5, assigned class 9811)    902614 a member with no link permission
 *                     902617 a coordinator of both genders (role 5, assigned classes 9811 gents and 9813 ladies)
 *   902615 teacher of the gents classes            902616 teacher of the ladies class 9813
 *   classes: 9811 gents, city LkCity   9812 gents   9813 ladies   9814 gents, CLOSED   9815 gents   9816 gents (taught by the extra student 902659)
 *   members (real): 902621 holds nothing that clashes (class 9815, a transfer, one notification)   902622 and 902623 and 902624 clash with an extra student in every kind   902625 ladies   902626 no gender
 *                   902627 two accounts hold the number   902631 902632 902633 targets of the reach cases
 *   extra students that are LINKED (the holdings comparison): 902641 to 902621 (no clash, every kind moves)   902642 to 902622 (a clash of each kind, kept: membership member, attendance extra, registration member,
 *                   event extra, quiz member)   902643 to 902623 (the other choice for each)   902644 ladies, to the ladies member 902625   902645 in a ladies and a gents class, to the member without a gender 902626
 *   extra students that are NOT linked: 902651 (clashes of each kind with 902624: the preview's shape)   902652 holds a guardian link (blocker)   902653 gents class, for the ladies member   902654 ladies class,
 *                   for a gents member   902655 a plain extra student (as the member asked for)   902656 has signed in   902657 has a real email   902658 has a sign-in identity   902659 teaches class 9816
 *   the reach cases (issue 170): 902661 and 902662 gents in 9811 (both linked), 902663 ladies in 9813 (linked), 902664 gents in 9812, 902665 no gender in 9811, 902666 gents with only a REMOVED row in 9811,
 *                   902667 ladies with a current row in the gents class 9811
 *   902691 is a retired number: an alias to the member 902621
 *
 * The claim link (issue 177; docs/specs/claim-link/plan.md, "Fixtures"). Members 902670 to 902679 keep their accounts (they sign in at the Auth emulator); the extra students 902680 to 902699 are made again every run.
 *   members (gents unless said): 902671 cl_m1 accepts C11   902672 cl_m2 holds a row in 9811 (clashes with 902682)   902673 cl_m3 the refused and spent accepts   902674 cl_nog no gender   902675 cl_lady gender 2
 *                   902676 cl_m6 the opener   902677 holds the waiting claims C26, C32 and C33 (no sign-in)   902678 cl_coord0 role 5 with no class rule   902679 and 902670 are linked to by section 14 (no sign-in)
 *   extra students and claims (sharer 902601 unless said; code c1a1 + 26 zeros + the number): 902681 C11   902682 C12   902683 C13   902689 C14 (a guardian link: a blocker)   902685 C15 (sharer 902614, no link permission)
 *                   902686 C17 cancelled, C18 used, C16 expired   902692 C19 (sharer 902613)   902684 C21 (sharer 902613)   902690 C23 cancelled, C24 used, C25 waiting, C26 waiting, C22 expired
 *                   902693 none   902694 C28 cancelled, C27 valid   902695 C29 valid, C30 used   902696 C33 waiting   902697 ladies, none   902698 none   902687 C31   902688 C32 waiting (section 14)
 *   C20 is a code no row holds.
 */
DELETE FROM platform.outbox WHERE event_type = 'classes.student_linked' AND (payload->>'fromToken')::int BETWEEN 902600 AND 902699;
DELETE FROM platform.outbox WHERE event_type IN ('classes.student_claim_shared', 'classes.student_claim_waiting') AND (payload->>'extraToken')::int BETWEEN 902600 AND 902699;
DELETE FROM classes.student_claims WHERE extra_token BETWEEN 902600 AND 902699;
DELETE FROM platform.admin_access_log WHERE token BETWEEN 902601 AND 902617 OR token = 902678;
DELETE FROM classes.class_audit_log WHERE class_id BETWEEN 9811 AND 9829;
DELETE FROM identity.token_aliases WHERE old_token BETWEEN 902600 AND 902699;
DELETE FROM notifications.user_notifications WHERE user_token BETWEEN 902600 AND 902699;
DELETE FROM notifications.notifications WHERE notification_id BETWEEN 982451 AND 982459;
DELETE FROM assessment.spot_quiz_responses WHERE token BETWEEN 902600 AND 902699 OR spot_quiz_id BETWEEN 982001 AND 982009;
DELETE FROM assessment.spot_quiz_submissions WHERE token BETWEEN 902600 AND 902699 OR spot_quiz_id BETWEEN 982001 AND 982009;
DELETE FROM assessment.spot_quiz_questions WHERE spot_quiz_id BETWEEN 982001 AND 982009;
DELETE FROM assessment.spot_quizzes WHERE id BETWEEN 982001 AND 982009;
DELETE FROM classes.class_events_registration WHERE token BETWEEN 902600 AND 902699 OR class_event_id BETWEEN 982101 AND 982109;
DELETE FROM classes.class_events WHERE id BETWEEN 982101 AND 982109;
DELETE FROM classes.student_transfers WHERE token_no BETWEEN 902600 AND 902699 OR from_class_id BETWEEN 9811 AND 9829 OR to_class_id BETWEEN 9811 AND 9829;
DELETE FROM membership.class_registrations WHERE token BETWEEN 902600 AND 902699;
DELETE FROM membership.user_guardians WHERE child_token BETWEEN 902600 AND 902699;
DELETE FROM classes.class_attendance WHERE token BETWEEN 902600 AND 902699 OR session_id BETWEEN 981101 AND 981199;
DELETE FROM classes.class_sessions WHERE class_id BETWEEN 9811 AND 9829;
DELETE FROM classes.class_students WHERE token_no BETWEEN 902600 AND 902699 OR class_id BETWEEN 9811 AND 9829;
DELETE FROM classes.classes WHERE id BETWEEN 9811 AND 9829;
DELETE FROM access.class_access_rule_conditions WHERE rule_id IN (982051, 982052, 982053);
DELETE FROM access.class_access_rules WHERE id IN (982051, 982052, 982053);

DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 902641 AND 902669 OR token BETWEEN 902680 AND 902699);
DELETE FROM membership.member_profiles WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 902641 AND 902669 OR token BETWEEN 902680 AND 902699);
DELETE FROM identity.users WHERE token BETWEEN 902641 AND 902669 OR token BETWEEN 902680 AND 902699;

INSERT INTO identity.users (token, email)
SELECT v.token, v.email FROM (VALUES
  (902601, 'lk.902601@example.invalid'), (902602, 'lk.902602@example.invalid'), (902603, 'lk.902603@example.invalid'), (902604, 'lk.902604@example.invalid'), (902605, 'lk.902605@example.invalid'),
  (902606, 'lk.902606@example.invalid'), (902607, 'lk.902607@example.invalid'), (902608, 'lk.902608@example.invalid'), (902609, 'lk.902609@example.invalid'), (902610, 'lk.902610@example.invalid'),
  (902611, 'lk.902611@example.invalid'), (902612, 'lk.902612@example.invalid'), (902613, 'lk.902613@example.invalid'), (902614, 'lk.902614@example.invalid'), (902615, 'lk.902615@example.invalid'),
  (902616, 'lk.902616@example.invalid'), (902617, 'lk.902617@example.invalid'),
  (902621, 'lk.902621@example.invalid'), (902622, 'lk.902622@example.invalid'), (902623, 'lk.902623@example.invalid'), (902624, 'lk.902624@example.invalid'), (902625, 'lk.902625@example.invalid'),
  (902626, 'lk.902626@example.invalid'), (902627, 'lk.902627@example.invalid'), (902627, 'lk.902627.b@example.invalid'),
  (902631, 'lk.902631@example.invalid'), (902632, 'lk.902632@example.invalid'), (902633, 'lk.902633@example.invalid'),
  (902670, 'lk.902670@example.invalid'), (902671, 'lk.902671@example.invalid'), (902672, 'lk.902672@example.invalid'), (902673, 'lk.902673@example.invalid'), (902674, 'lk.902674@example.invalid'),
  (902675, 'lk.902675@example.invalid'), (902676, 'lk.902676@example.invalid'), (902677, 'lk.902677@example.invalid'), (902678, 'lk.902678@example.invalid'), (902679, 'lk.902679@example.invalid')
) AS v (token, email)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.email = v.email);

-- The extra students: the stand-in email (their own token at thestrongrope.com: the synthetic-stack guard allows no blank one), no sign-in identity, never signed in; the exceptions are the ones the refusals need.
INSERT INTO identity.users (token, email, firebase_uid, lastlogin) VALUES
  (902641, '902641@thestrongrope.com', NULL, NULL), (902642, '902642@thestrongrope.com', NULL, NULL), (902643, '902643@thestrongrope.com', NULL, NULL), (902644, '902644@thestrongrope.com', NULL, NULL), (902645, '902645@thestrongrope.com', NULL, NULL),
  (902651, '902651@thestrongrope.com', NULL, NULL), (902652, '902652@thestrongrope.com', NULL, NULL), (902653, '902653@thestrongrope.com', NULL, NULL), (902654, '902654@thestrongrope.com', NULL, NULL), (902655, '902655@thestrongrope.com', NULL, NULL),
  (902656, '902656@thestrongrope.com', NULL, TIMESTAMPTZ '2025-10-01 10:00:00+00'), (902657, 'lk.902657@example.invalid', NULL, NULL), (902658, '902658@thestrongrope.com', 'lk-uid-902658', NULL), (902659, '902659@thestrongrope.com', NULL, NULL),
  (902661, '902661@thestrongrope.com', NULL, NULL), (902662, '902662@thestrongrope.com', NULL, NULL), (902663, '902663@thestrongrope.com', NULL, NULL), (902664, '902664@thestrongrope.com', NULL, NULL),
  (902665, '902665@thestrongrope.com', NULL, NULL), (902666, '902666@thestrongrope.com', NULL, NULL), (902667, '902667@thestrongrope.com', NULL, NULL),
  (902681, '902681@thestrongrope.com', NULL, NULL), (902682, '902682@thestrongrope.com', NULL, NULL), (902683, '902683@thestrongrope.com', NULL, NULL), (902684, '902684@thestrongrope.com', NULL, NULL), (902685, '902685@thestrongrope.com', NULL, NULL), (902686, '902686@thestrongrope.com', NULL, NULL), (902687, '902687@thestrongrope.com', NULL, NULL), (902688, '902688@thestrongrope.com', NULL, NULL), (902689, '902689@thestrongrope.com', NULL, NULL), (902690, '902690@thestrongrope.com', NULL, NULL), (902692, '902692@thestrongrope.com', NULL, NULL), (902693, '902693@thestrongrope.com', NULL, NULL), (902694, '902694@thestrongrope.com', NULL, NULL), (902695, '902695@thestrongrope.com', NULL, NULL), (902696, '902696@thestrongrope.com', NULL, NULL), (902697, '902697@thestrongrope.com', NULL, NULL), (902698, '902698@thestrongrope.com', NULL, NULL);

UPDATE identity.users SET createdon = TIMESTAMPTZ '2025-01-15 10:00:00+00' WHERE token BETWEEN 902601 AND 902699;

INSERT INTO membership.member_profiles (user_id, name, gender, mobile, city, country)
SELECT u.id, 'Lk Member ' || u.token,
  CASE WHEN u.token IN (902612, 902625, 902633, 902616, 902644, 902654, 902663, 902667, 902675, 902697) THEN '2' WHEN u.token IN (902626, 902665, 902674) THEN NULL ELSE '1' END,
  CASE WHEN u.token >= 902641 AND u.token NOT BETWEEN 902670 AND 902679 THEN '' ELSE '+91000026' || right(u.token::text, 4) END,
  CASE WHEN u.token BETWEEN 902621 AND 902627 THEN 'Pune' ELSE NULL END,
  CASE WHEN u.token BETWEEN 902621 AND 902627 THEN 'India' ELSE NULL END
FROM identity.users u WHERE u.token BETWEEN 902601 AND 902699
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile, city = excluded.city, country = excluded.country;

DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 902601 AND 902617 OR token = 902678);
INSERT INTO access.user_roles (user_id, roleid)
SELECT u.id, CASE WHEN u.token <= 902610 THEN 1 WHEN u.token = 902611 THEN 3 WHEN u.token = 902612 THEN 4 ELSE 5 END
FROM identity.users u WHERE u.token BETWEEN 902601 AND 902613 OR u.token IN (902617, 902678);

INSERT INTO access.class_access_rules (id, token, gender, note, created_at) VALUES (982051, 902613, 1, 'Lk gents classes of LkCity', now());
INSERT INTO access.class_access_rule_conditions (rule_id, field, negate, value) VALUES (982051, 'city', false, 'LkCity');
INSERT INTO access.class_access_rules (id, token, gender, note, created_at) VALUES
  (982052, 902617, 1, 'Lk coord2 gents of LkCity', now()), (982053, 902617, 2, 'Lk coord2 ladies of LkOther', now());
INSERT INTO access.class_access_rule_conditions (rule_id, field, negate, value) VALUES (982052, 'city', false, 'LkCity'), (982053, 'city', false, 'LkOther');

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (9811, 'LK-G-811', 1, 'lklnk9811', 'Lk Class One', 3, DATE '2025-09-01', 902615, 1, 'Offline', 'LkCity', 'India', 'Lk Hall', 'A', 902601),
  (9812, 'LK-G-812', 1, 'lklnk9812', 'Lk Class Two', 3, DATE '2025-09-01', 902615, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601),
  (9813, 'LK-L-813', 1, 'lklnk9813', 'Lk Ladies Class', 3, DATE '2025-09-01', 902616, 2, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601),
  (9814, 'LK-G-814', 1, 'lklnk9814', 'Lk Closed Class', 3, DATE '2025-09-01', 902615, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'I', 902601),
  (9815, 'LK-G-815', 1, 'lklnk9815', 'Lk Class Five', 3, DATE '2025-09-01', 902615, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601),
  (9816, 'LK-G-816', 1, 'lklnk9816', 'Lk Taught By An Extra', 3, DATE '2025-09-01', 902659, 1, 'Offline', 'LkOther', 'India', 'Lk Hall', 'A', 902601);

INSERT INTO classes.class_students (id, class_id, token_no, joined_on, mcq_admin, removed_at, removed_reason, removed_by, status) VALUES
  (982501, 9811, 902641, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982502, 9814, 902641, DATE '2025-08-01', 0, TIMESTAMPTZ '2025-09-15 00:00:00+00', 'Lk left', 902601, 'I'),
  (982503, 9815, 902621, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982511, 9811, 902642, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982512, 9811, 902622, DATE '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982513, 9812, 902642, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982514, 9815, 902622, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982515, 9815, 902622, DATE '2025-09-02', 0, NULL, NULL, NULL, 'A'),
  (982521, 9811, 902643, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982522, 9811, 902623, DATE '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982523, 9812, 902643, DATE '2025-09-01', 0, TIMESTAMPTZ '2025-10-01 00:00:00+00', 'Lk left', 902601, 'I'),
  (982531, 9813, 902644, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982541, 9813, 902645, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982542, 9812, 902645, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982551, 9811, 902651, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982552, 9814, 902651, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982553, 9812, 902651, DATE '2025-09-01', 0, TIMESTAMPTZ '2025-10-01 00:00:00+00', 'Lk left', 902601, 'I'),
  (982554, 9811, 902624, DATE '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982555, 9812, 902624, DATE '2025-09-10', 0, TIMESTAMPTZ '2025-10-02 00:00:00+00', 'Lk left', 902601, 'I'),
  (982561, 9811, 902652, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982562, 9812, 902653, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982563, 9813, 902654, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982564, 9811, 902655, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982565, 9811, 902656, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982566, 9811, 902657, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982567, 9811, 902658, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982568, 9816, 902659, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982571, 9811, 902661, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982572, 9811, 902662, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982573, 9813, 902663, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982574, 9812, 902664, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982575, 9811, 902665, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982576, 9811, 902666, DATE '2025-09-01', 0, TIMESTAMPTZ '2025-10-01 00:00:00+00', 'Lk left', 902601, 'I'),
  (982577, 9811, 902667, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982578, 9811, 902681, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982579, 9812, 902681, DATE '2025-09-01', 0, TIMESTAMPTZ '2025-10-01 00:00:00+00', 'Lk left', 902601, 'I'),
  (982580, 9811, 902682, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982581, 9811, 902672, DATE '2025-09-10', 0, NULL, NULL, NULL, 'A'),
  (982582, 9811, 902683, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982583, 9811, 902684, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982584, 9812, 902684, DATE '2025-09-01', 0, TIMESTAMPTZ '2025-10-01 00:00:00+00', 'Lk left', 902601, 'I'),
  (982585, 9814, 902684, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982586, 9811, 902685, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982587, 9811, 902686, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982588, 9811, 902687, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982589, 9811, 902688, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982590, 9811, 902692, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982591, 9813, 902697, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A'),
  (982592, 9811, 902694, DATE '2025-09-01', 0, NULL, NULL, NULL, 'A');
UPDATE classes.class_students SET created_at = joined_on + TIME '08:00' AT TIME ZONE 'UTC' WHERE class_id BETWEEN 9811 AND 9829;

INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted, duration, created_by, created_at) VALUES
  (981101, 9811, 902615, DATE '2025-10-06', 1, 45, 902615, TIMESTAMPTZ '2025-10-06 12:00:00+00'),
  (981102, 9811, 902615, DATE '2025-10-13', 1, 45, 902615, TIMESTAMPTZ '2025-10-13 12:00:00+00'),
  (981103, 9812, 902615, DATE '2025-10-07', 1, 45, 902615, TIMESTAMPTZ '2025-10-07 12:00:00+00'),
  (981104, 9812, 902615, DATE '2025-10-14', 1, 45, 902615, TIMESTAMPTZ '2025-10-14 12:00:00+00'),
  (981106, 9813, 902616, DATE '2025-10-08', 1, 45, 902616, TIMESTAMPTZ '2025-10-08 12:00:00+00');

INSERT INTO classes.class_attendance (id, session_id, token, name, extra_student, present, recitation) VALUES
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

INSERT INTO membership.class_registrations (id, token, for_classid, status, created_at) VALUES
  (982601, 902641, 9815, 'Pending', TIMESTAMPTZ '2025-09-20 10:00:00+00'),
  (982611, 902642, 9815, 'Pending', TIMESTAMPTZ '2025-09-20 10:00:00+00'),
  (982612, 902622, 9815, 'Accepted', TIMESTAMPTZ '2025-09-21 10:00:00+00'),
  (982613, 902642, 9816, 'Pending', TIMESTAMPTZ '2025-09-22 10:00:00+00'),
  (982621, 902643, 9815, 'Pending', TIMESTAMPTZ '2025-09-20 10:00:00+00'),
  (982622, 902623, 9815, 'Rejected', TIMESTAMPTZ '2025-09-21 10:00:00+00'),
  (982631, 902651, 9815, 'Pending', TIMESTAMPTZ '2025-09-20 10:00:00+00'),
  (982632, 902624, 9815, 'Pending', TIMESTAMPTZ '2025-09-21 10:00:00+00');

INSERT INTO classes.class_events (id, name, start_date, end_date, registration_start_date) VALUES
  (982101, 'Lk Event One', TIMESTAMPTZ '2025-12-01 10:00:00+00', TIMESTAMPTZ '2025-12-01 12:00:00+00', TIMESTAMPTZ '2025-11-01 00:00:00+00'),
  (982102, 'Lk Event Two', TIMESTAMPTZ '2025-12-08 10:00:00+00', TIMESTAMPTZ '2025-12-08 12:00:00+00', TIMESTAMPTZ '2025-11-01 00:00:00+00'),
  (982103, 'Lk Event Three', TIMESTAMPTZ '2025-12-15 10:00:00+00', TIMESTAMPTZ '2025-12-15 12:00:00+00', TIMESTAMPTZ '2025-11-01 00:00:00+00');

INSERT INTO classes.class_events_registration (id, class_event_id, class_id, token, status, completed, deleted_at) VALUES
  (982701, 982101, 9811, 902641, 'A', NULL, NULL),
  (982702, 982102, 9811, 902641, 'A', NULL, TIMESTAMPTZ '2025-10-01 00:00:00+00'),
  (982711, 982101, 9811, 902642, 'A', 1, NULL),
  (982712, 982101, 9811, 902622, 'A', 0, NULL),
  (982713, 982103, 9811, 902642, 'A', NULL, TIMESTAMPTZ '2025-10-01 00:00:00+00'),
  (982714, 982103, 9811, 902622, 'A', NULL, NULL),
  (982715, 982102, 9811, 902642, 'A', NULL, NULL),
  (982716, 982102, 9811, 902622, 'A', NULL, TIMESTAMPTZ '2025-10-02 00:00:00+00'),
  (982721, 982101, 9811, 902643, 'A', 1, NULL),
  (982722, 982101, 9811, 902623, 'A', 0, NULL),
  (982731, 982101, 9811, 902651, 'A', 1, NULL),
  (982732, 982101, 9811, 902624, 'A', 0, NULL);

INSERT INTO assessment.spot_quizzes (id, code, language_id, level_id, name, class_id, restrict_to_class, published_at, published_by, created_by, created_at) VALUES
  (982001, 'LKQ982001', 1, 3, 'Lk quiz one', 9811, 1, TIMESTAMPTZ '2025-10-10 10:00:00+00', 902615, 902615, TIMESTAMPTZ '2025-10-10 09:00:00+00'),
  (982002, 'LKQ982002', 1, 3, 'Lk quiz two', 9811, 1, TIMESTAMPTZ '2025-10-11 10:00:00+00', 902615, 902615, TIMESTAMPTZ '2025-10-11 09:00:00+00');
INSERT INTO assessment.spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer) VALUES
  (982011, 982001, FALSE, 'Lk q1', 'a', 'b', 1), (982012, 982001, FALSE, 'Lk q2', 'a', 'b', 1),
  (982013, 982002, FALSE, 'Lk q3', 'a', 'b', 1), (982014, 982002, FALSE, 'Lk q4', 'a', 'b', 1);
INSERT INTO assessment.spot_quiz_submissions (id, spot_quiz_id, token, created_at) VALUES
  (982801, 982002, 902641, TIMESTAMPTZ '2025-10-12 10:00:00+00'),
  (982811, 982001, 902642, TIMESTAMPTZ '2025-10-12 10:00:00+00'),
  (982812, 982001, 902622, TIMESTAMPTZ '2025-10-12 11:00:00+00'),
  (982821, 982001, 902643, TIMESTAMPTZ '2025-10-12 10:00:00+00'),
  (982822, 982001, 902623, TIMESTAMPTZ '2025-10-12 11:00:00+00'),
  (982831, 982001, 902651, TIMESTAMPTZ '2025-10-12 10:00:00+00'),
  (982832, 982001, 902624, TIMESTAMPTZ '2025-10-12 11:00:00+00');
INSERT INTO assessment.spot_quiz_responses (id, spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) VALUES
  (982901, 982002, 982013, 902641, 'a', 'a', 1), (982902, 982002, 982014, 902641, 'b', 'a', 0),
  (982911, 982001, 982011, 902642, 'a', 'a', 1), (982912, 982001, 982012, 902642, 'b', 'a', 0),
  (982913, 982001, 982011, 902622, 'a', 'a', 1), (982914, 982001, 982012, 902622, 'a', 'a', 1),
  (982921, 982001, 982011, 902643, 'a', 'a', 1), (982922, 982001, 982012, 902643, 'a', 'a', 1),
  (982923, 982001, 982011, 902623, 'b', 'a', 0), (982924, 982001, 982012, 902623, 'b', 'a', 0),
  (982931, 982001, 982011, 902651, 'a', 'a', 1), (982932, 982001, 982011, 902624, 'b', 'a', 0);

INSERT INTO classes.student_transfers (id, token_no, from_class_id, to_class_id, type, reason, transferred_by, transferred_at) VALUES
  (982401, 902641, 9811, 9812, 'transfer', 'Lk move', 902601, TIMESTAMPTZ '2025-10-01 10:00:00+00'),
  (982402, 902642, 9811, 9812, 'promotion', 'Lk promoted', 902601, TIMESTAMPTZ '2025-10-01 10:00:00+00'),
  (982403, 902643, 9812, 9811, 'demotion', 'Lk demoted', 902601, TIMESTAMPTZ '2025-10-01 10:00:00+00'),
  (982404, 902651, 9811, 9812, 'transfer', 'Lk move', 902601, TIMESTAMPTZ '2025-10-01 10:00:00+00'),
  (982405, 902621, 9815, 9811, 'transfer', 'Lk member move', 902601, TIMESTAMPTZ '2025-10-02 10:00:00+00');

INSERT INTO notifications.notifications (notification_id, title, body, target_audience_criteria, created_by) VALUES
  (982451, 'Lk notice one', 'Lk body', '{}', 902601), (982452, 'Lk notice two', 'Lk body', '{}', 902601);
INSERT INTO notifications.user_notifications (id, notification_id, user_token, is_read, created_at) VALUES
  (982461, 982451, 902641, 0, TIMESTAMPTZ '2025-10-03 10:00:00+00'), (982462, 982452, 902641, 1, TIMESTAMPTZ '2025-10-03 10:00:00+00'),
  (982463, 982451, 902621, 0, TIMESTAMPTZ '2025-10-03 10:00:00+00'),
  (982464, 982451, 902642, 0, TIMESTAMPTZ '2025-10-03 10:00:00+00'), (982465, 982451, 902622, 0, TIMESTAMPTZ '2025-10-03 10:00:00+00');

INSERT INTO membership.user_guardians (id, parent_token, child_token, relationship, status, source, created_by) VALUES
  (982571, NULL, 902652, NULL, 'invited', 'link', 1),
  (982572, NULL, 902689, NULL, 'invited', 'link', 1);

INSERT INTO identity.token_aliases (old_token, member_token, linked_by) VALUES (902691, 902621, 902601);

-- The claims (issue 177). Oldest first, so the newest of an extra student is the last row inserted. Valid ones expire in three days, the expired ones a day ago.
INSERT INTO classes.student_claims (code, extra_token, created_by, status, expires_at, claimed_by_token)
SELECT v.code, v.extra, (SELECT id FROM identity.users WHERE token = v.sharer), v.status, date_trunc('second', now()) + v.span, v.claimed_by
FROM (VALUES
  ('c1a10000000000000000000000000011', 902681, 902601, 'valid', INTERVAL '3 days', NULL::int),
  ('c1a10000000000000000000000000012', 902682, 902601, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000013', 902683, 902601, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000014', 902689, 902601, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000015', 902685, 902614, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000017', 902686, 902601, 'cancelled', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000018', 902686, 902601, 'used', INTERVAL '3 days', 902671),
  ('c1a10000000000000000000000000016', 902686, 902601, 'valid', INTERVAL '-1 day', NULL),
  ('c1a10000000000000000000000000019', 902692, 902613, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000021', 902684, 902613, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000023', 902690, 902601, 'cancelled', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000024', 902690, 902601, 'used', INTERVAL '3 days', 902671),
  ('c1a10000000000000000000000000025', 902690, 902601, 'waiting', INTERVAL '3 days', 902676),
  ('c1a10000000000000000000000000026', 902690, 902601, 'waiting', INTERVAL '3 days', 902677),
  ('c1a10000000000000000000000000022', 902690, 902601, 'valid', INTERVAL '-1 day', NULL),
  ('c1a10000000000000000000000000028', 902694, 902601, 'cancelled', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000027', 902694, 902601, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000029', 902695, 902601, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000030', 902695, 902601, 'used', INTERVAL '3 days', 902673),
  ('c1a10000000000000000000000000033', 902696, 902601, 'waiting', INTERVAL '3 days', 902677),
  ('c1a10000000000000000000000000031', 902687, 902601, 'valid', INTERVAL '3 days', NULL),
  ('c1a10000000000000000000000000032', 902688, 902601, 'waiting', INTERVAL '3 days', 902677)
) AS v (code, extra, sharer, status, span, claimed_by);

SELECT setval(pg_get_serial_sequence('classes.class_students', 'id'), greatest((SELECT max(id) FROM classes.class_students), 982999));
SELECT setval(pg_get_serial_sequence('classes.class_sessions', 'id'), greatest((SELECT max(id) FROM classes.class_sessions), 1));
SELECT setval(pg_get_serial_sequence('classes.class_attendance', 'id'), greatest((SELECT max(id) FROM classes.class_attendance), 982999));
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));
SELECT setval(pg_get_serial_sequence('classes.class_events', 'id'), greatest((SELECT max(id) FROM classes.class_events), 1));
SELECT setval(pg_get_serial_sequence('classes.class_events_registration', 'id'), greatest((SELECT max(id) FROM classes.class_events_registration), 1));
SELECT setval(pg_get_serial_sequence('classes.student_transfers', 'id'), greatest((SELECT max(id) FROM classes.student_transfers), 1));
SELECT setval(pg_get_serial_sequence('membership.class_registrations', 'id'), greatest((SELECT max(id) FROM membership.class_registrations), 982999));
SELECT setval(pg_get_serial_sequence('membership.user_guardians', 'id'), greatest((SELECT max(id) FROM membership.user_guardians), 1));
SELECT setval(pg_get_serial_sequence('assessment.spot_quizzes', 'id'), greatest((SELECT max(id) FROM assessment.spot_quizzes), 1));
SELECT setval(pg_get_serial_sequence('assessment.spot_quiz_questions', 'id'), greatest((SELECT max(id) FROM assessment.spot_quiz_questions), 1));
SELECT setval(pg_get_serial_sequence('assessment.spot_quiz_submissions', 'id'), greatest((SELECT max(id) FROM assessment.spot_quiz_submissions), 1));
SELECT setval(pg_get_serial_sequence('assessment.spot_quiz_responses', 'id'), greatest((SELECT max(id) FROM assessment.spot_quiz_responses), 1));
SELECT setval(pg_get_serial_sequence('notifications.notifications', 'notification_id'), greatest((SELECT max(notification_id) FROM notifications.notifications), 1));
SELECT setval(pg_get_serial_sequence('notifications.user_notifications', 'id'), greatest((SELECT max(id) FROM notifications.user_notifications), 1));
