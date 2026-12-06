-- Data load, domain assessment: one transaction. Row refusals are counted by staging.load_table, never raised.
begin;
select staging.load_table('assessment', 'quiz_campaigns', 'assessment.quiz_campaigns');
select staging.load_table('assessment', 'standard_mcqs', 'assessment.standard_mcqs');
select staging.load_table('assessment', 'standard_mcq_questions', 'assessment.standard_mcq_questions');
select staging.load_table('assessment', 'spot_quizzes', 'assessment.spot_quizzes');
select staging.load_table('assessment', 'spot_quiz_questions', 'assessment.spot_quiz_questions');
select staging.load_table('assessment', 'spot_quiz_responses', 'assessment.spot_quiz_responses');
select staging.load_table('assessment', 'spot_quiz_submissions', 'assessment.spot_quiz_submissions');
select staging.load_table('assessment', 'quiz_registrations', 'assessment.quiz_registrations');
select staging.load_table('assessment', 'quiz_responses', 'assessment.quiz_responses');

-- MariaDB compares text ignoring trailing spaces (its collations are PAD SPACE), so PHP joins a class's copy to its standard MCQ
-- whether or not either code ends with a space, and counts a question under its standard MCQ likewise. PostgreSQL does not, so
-- the three code columns lose their trailing spaces here.
-- Measured on the real data, 5 Dec 2026: three rows, and the MCQ adherence count then equals PHP's. 6 Dec 2026: five questions;
-- without them one standard MCQ was missing from a class's list (GET /classes/{class_id}/mcq/standard).
with trimmed as (update assessment.standard_mcqs set code = rtrim(code::text) where code::text <> rtrim(code::text) returning 1)
select staging.add_detail('assessment.standard_mcqs', 'trailing_spaces_removed', 'code', (select count(*) from trimmed));
with trimmed as (update assessment.spot_quizzes set mcq_code = rtrim(mcq_code::text) where mcq_code::text <> rtrim(mcq_code::text) returning 1)
select staging.add_detail('assessment.spot_quizzes', 'trailing_spaces_removed', 'mcq_code', (select count(*) from trimmed));
with trimmed as (update assessment.standard_mcq_questions set mcq_code = rtrim(mcq_code::text) where mcq_code::text <> rtrim(mcq_code::text) returning 1)
select staging.add_detail('assessment.standard_mcq_questions', 'trailing_spaces_removed', 'mcq_code', (select count(*) from trimmed));
commit;
