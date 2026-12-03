/*
 * What each linked member holds after the link contract, for the new API's database (issue 169, LINK-Q1). tools/classes-contract.sh prints it after the Hurl run into build/<side>/link-holdings.txt;
 * tools/parity-php/classes-link-holdings.sql prints the same lines for PHP, so the two files can be diffed. One line per row: the pair, the kind, the row id and the fields that matter (never a time that a run stamps).
 * The pairs are the ones extra-student-link.hurl links: 902641 to 902621, 902642 to 902622, 902643 to 902623, 902644 to 902625, 902645 to 902626, and the three of section 13 (issue 170): 902661 to 902631, 902662 to 902632, 902663 to 902633, and three of the claim link (issue 177): 902681 to 902671 (an accept), 902687 to 902679 and 902688 to 902670 (section 14). The twelfth block prints each claim of the extra students 902670 to 902698 (the sharer as a token: user ids differ by side).
 */
CREATE TEMP TABLE link_pairs (extra_token int, member_token int);
INSERT INTO link_pairs VALUES (902641, 902621), (902642, 902622), (902643, 902623), (902644, 902625), (902645, 902626), (902661, 902631), (902662, 902632), (902663, 902633), (902681, 902671), (902687, 902679), (902688, 902670);

SELECT line FROM (
  SELECT p.extra_token AS ord1, 1 AS ord2, s.id AS ord3,
    'pair ' || p.extra_token || '->' || p.member_token || ' class_student id=' || s.id || ' class=' || s.class_id || ' status=' || s.status || ' joined=' || s.joined_on || ' removed=' || (s.removed_at IS NOT NULL) AS line
  FROM link_pairs p JOIN classes.class_students s ON s.token_no = p.member_token
  UNION ALL
  SELECT p.extra_token, 2, a.id, 'pair ' || p.extra_token || '->' || p.member_token || ' attendance id=' || a.id || ' session=' || a.session_id || ' present=' || a.present || ' recitation=' || a.recitation
  FROM link_pairs p JOIN classes.class_attendance a ON a.token = p.member_token AND a.extra_student = 0
  UNION ALL
  SELECT p.extra_token, 3, a.id, 'pair ' || p.extra_token || '->' || p.member_token || ' name-list attendance (old number) id=' || a.id || ' session=' || a.session_id || ' name=' || a.name
  FROM link_pairs p JOIN classes.class_attendance a ON a.token = p.extra_token AND a.extra_student = 1
  UNION ALL
  SELECT p.extra_token, 4, r.id, 'pair ' || p.extra_token || '->' || p.member_token || ' registration id=' || r.id || ' class=' || r.for_classid || ' status=' || r.status
  FROM link_pairs p JOIN membership.class_registrations r ON r.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 5, e.id, 'pair ' || p.extra_token || '->' || p.member_token || ' event_registration id=' || e.id || ' event=' || e.class_event_id || ' completed=' || coalesce(e.completed::text, 'null') || ' deleted=' || (e.deleted_at IS NOT NULL)
  FROM link_pairs p JOIN classes.class_events_registration e ON e.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 6, q.id, 'pair ' || p.extra_token || '->' || p.member_token || ' quiz_submission id=' || q.id || ' quiz=' || q.spot_quiz_id
  FROM link_pairs p JOIN assessment.spot_quiz_submissions q ON q.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 7, q.id, 'pair ' || p.extra_token || '->' || p.member_token || ' quiz_answer id=' || q.id || ' quiz=' || q.spot_quiz_id || ' question=' || q.spot_quiz_question_id || ' correct=' || q.is_correct
  FROM link_pairs p JOIN assessment.spot_quiz_responses q ON q.token = p.member_token
  UNION ALL
  SELECT p.extra_token, 8, t.id, 'pair ' || p.extra_token || '->' || p.member_token || ' transfer id=' || t.id || ' from=' || t.from_class_id || ' to=' || t.to_class_id || ' type=' || t.type
  FROM link_pairs p JOIN classes.student_transfers t ON t.token_no = p.member_token
  UNION ALL
  SELECT p.extra_token, 9, 0, 'pair ' || p.extra_token || '->' || p.member_token || ' accounts of the old number=' || (SELECT count(*) FROM identity.users u WHERE u.token = p.extra_token)
    || ' accounts of the member=' || (SELECT count(*) FROM identity.users u WHERE u.token = p.member_token)
    || ' inbox of the old number=' || (SELECT count(*) FROM notifications.user_notifications n WHERE n.user_token = p.extra_token)
    || ' inbox of the member=' || (SELECT count(*) FROM notifications.user_notifications n WHERE n.user_token = p.member_token)
  FROM link_pairs p
  UNION ALL
  SELECT p.extra_token, 10, 0, 'pair ' || p.extra_token || '->' || p.member_token || ' alias old=' || a.old_token || ' member=' || a.member_token || ' linked_by=' || a.linked_by
  FROM link_pairs p JOIN identity.token_aliases a ON a.old_token = p.extra_token
  UNION ALL
  SELECT p.extra_token, 11, l.id, 'pair ' || p.extra_token || '->' || p.member_token || ' audit class=' || l.class_id || ' action=' || l.action || ' details=' || l.details || ' by=' || l.performed_by
  FROM link_pairs p JOIN classes.class_audit_log l ON l.details::text LIKE '%"fromToken":' || p.extra_token || ',%'
  UNION ALL
  SELECT c.extra_token, 12, 0, 'claim code=' || c.code::text || ' extra=' || c.extra_token || ' status=' || c.status::text || ' claimed_by=' || coalesce(c.claimed_by_token::text, 'null')
    || ' by=' || coalesce((SELECT u.token::text FROM identity.users u WHERE u.id = c.created_by), 'null')
  FROM classes.student_claims c WHERE c.extra_token BETWEEN 902670 AND 902698
) x ORDER BY ord1, ord2, ord3, line;
