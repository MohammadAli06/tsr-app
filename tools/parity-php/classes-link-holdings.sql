/*
 * What each linked member holds after the link contract, for the PHP parity stack's MariaDB (issue 169, LINK-Q1): the same lines, in the same format, as db/synthetic/classes-link-holdings.sql (read the header there).
 */
CREATE TEMPORARY TABLE link_pairs (extra_token int, member_token int);
INSERT INTO link_pairs VALUES (902641, 902621), (902642, 902622), (902643, 902623), (902644, 902625), (902645, 902626), (902661, 902631), (902662, 902632), (902663, 902633), (902681, 902671), (902687, 902679), (902688, 902670);

SELECT line FROM (
  SELECT p.extra_token AS ord1, 1 AS ord2, s.id AS ord3,
    CONCAT('pair ', p.extra_token, '->', p.member_token, ' class_student id=', s.id, ' class=', s.class_id, ' status=', s.status, ' joined=', s.joined_on, ' removed=', IF(s.removed_at IS NOT NULL, 'true', 'false')) AS line
  FROM link_pairs p JOIN class_students s ON s.token_no = p.member_token
  UNION ALL
  SELECT p.extra_token, 2, a.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' attendance id=', a.id, ' session=', a.session_id, ' present=', a.present, ' recitation=', a.recitation)
  FROM link_pairs p JOIN class_attendance a ON a.token = p.member_token AND a.extra_student = 0
  UNION ALL
  SELECT p.extra_token, 3, a.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' name-list attendance (old number) id=', a.id, ' session=', a.session_id, ' name=', a.name)
  FROM link_pairs p JOIN class_attendance a ON a.token = p.extra_token AND a.extra_student = 1
  UNION ALL
  SELECT p.extra_token, 4, r.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' registration id=', r.id, ' class=', r.for_classid, ' status=', r.status)
  FROM link_pairs p JOIN class_registrations r ON r.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 5, e.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' event_registration id=', e.id, ' event=', e.class_event_id, ' completed=', IFNULL(e.completed, 'null'), ' deleted=', IF(e.deleted_at IS NOT NULL, 'true', 'false'))
  FROM link_pairs p JOIN class_events_registration e ON e.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 6, q.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' quiz_submission id=', q.id, ' quiz=', q.spot_quiz_id)
  FROM link_pairs p JOIN spot_quiz_submissions q ON q.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 7, q.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' quiz_answer id=', q.id, ' quiz=', q.spot_quiz_id, ' question=', q.spot_quiz_question_id, ' correct=', q.is_correct)
  FROM link_pairs p JOIN spot_quiz_responses q ON q.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 8, t.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' transfer id=', t.id, ' from=', t.from_class_id, ' to=', t.to_class_id, ' type=', t.type)
  FROM link_pairs p JOIN student_transfers t ON t.token_no = p.member_token
  UNION ALL
  SELECT p.extra_token, 9, 0, CONCAT('pair ', p.extra_token, '->', p.member_token, ' accounts of the old number=', (SELECT count(*) FROM users u WHERE u.token = p.extra_token),
    ' accounts of the member=', (SELECT count(*) FROM users u WHERE u.token = p.member_token),
    ' inbox of the old number=', (SELECT count(*) FROM user_notifications n WHERE n.user_token = p.extra_token),
    ' inbox of the member=', (SELECT count(*) FROM user_notifications n WHERE n.user_token = p.member_token))
  FROM link_pairs p
  UNION ALL
  SELECT p.extra_token, 10, 0, CONCAT('pair ', p.extra_token, '->', p.member_token, ' alias old=', a.old_token, ' member=', a.member_token, ' linked_by=', a.linked_by)
  FROM link_pairs p JOIN token_aliases a ON a.old_token = p.extra_token
  UNION ALL
  SELECT p.extra_token, 11, l.id, CONCAT('pair ', p.extra_token, '->', p.member_token, ' audit class=', l.class_id, ' action=', l.action, ' details=', l.details, ' by=', l.performed_by)
  FROM link_pairs p JOIN class_audit_log l ON l.details LIKE CONCAT('%"fromToken":', p.extra_token, ',%')
  UNION ALL
  SELECT c.extra_token, 12, 0, CONCAT('claim code=', c.code, ' extra=', c.extra_token, ' status=', c.status, ' claimed_by=', IFNULL(CAST(c.claimed_by_token AS CHAR), 'null'),
    ' by=', IFNULL((SELECT CAST(u.token AS CHAR) FROM users u WHERE u.id = c.created_by), 'null'))
  FROM student_claims c WHERE c.extra_token BETWEEN 902670 AND 902698
) x ORDER BY ord1, ord2, ord3, line;
