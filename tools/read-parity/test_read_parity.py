"""Tests of the comparison in read_parity.py, on invented documents. Run: uv run python tools/read-parity/test_read_parity.py"""
import unittest

import read_parity as rp

KEY = {"$.rows": (rp._by("score"), False)}
CUT = {"$.rows": (rp._by("score"), True)}


def rows(*pairs):
    return {"rows": [{"id": i, "score": s} for i, s in pairs]}


class DiffPaths(unittest.TestCase):
    def test_equal_documents_have_no_difference(self):
        self.assertEqual(rp.diff_paths({"a": [1, 2]}, {"a": [1, 2]}), [])

    def test_a_changed_value_is_named_by_its_path_only(self):
        self.assertEqual(rp.diff_paths({"a": {"b": "secret"}}, {"a": {"b": "other"}}), ["$.a.b"])

    def test_the_time_of_the_answer_is_ignored(self):
        self.assertEqual(rp.diff_paths({"issued_at": 1, "x": 1}, {"issued_at": 2, "x": 1}), [])

    def test_a_reordered_list_is_reported_as_order(self):
        self.assertEqual(rp.diff_paths(rows((1, 9), (2, 8)), rows((2, 8), (1, 9))), ["$.rows[] (order)"])

    def test_rows_that_tie_on_the_sort_key_may_come_in_any_order(self):
        self.assertEqual(rp.diff_paths(rows((1, 9), (2, 9), (3, 8)), rows((2, 9), (1, 9), (3, 8)), ties=KEY), [])

    def test_a_reorder_across_different_keys_is_still_a_difference(self):
        self.assertEqual(rp.diff_paths(rows((1, 9), (2, 8)), rows((2, 8), (1, 9)), ties=KEY), ["$.rows[] (order)"])

    def test_a_tied_row_with_another_value_is_still_a_difference(self):
        found = rp.diff_paths({"rows": [{"id": 1, "score": 9, "n": "a"}, {"id": 2, "score": 9, "n": "b"}]},
                              {"rows": [{"id": 2, "score": 9, "n": "b"}, {"id": 1, "score": 9, "n": "X"}]}, ties=KEY)
        self.assertIn("$.rows[].n", found)

    def test_a_limit_may_cut_the_last_tied_run_differently(self):
        self.assertEqual(rp.diff_paths(rows((1, 9), (2, 8), (3, 8)), rows((1, 9), (4, 8), (5, 8)), ties=CUT), [])

    def test_without_a_limit_the_last_run_must_hold_the_same_rows(self):
        self.assertNotEqual(rp.diff_paths(rows((1, 9), (2, 8), (3, 8)), rows((1, 9), (4, 8), (5, 8)), ties=KEY), [])

    def test_a_cut_run_with_another_key_is_still_a_difference(self):
        self.assertNotEqual(rp.diff_paths(rows((1, 9), (2, 8)), rows((1, 9), (4, 7)), ties=CUT), [])

    def test_the_class_number_key_reads_the_digits_after_the_level_prefix(self):
        self.assertEqual(rp._class_number({"gender": 1, "level": "SM", "class": "S-12"}), (1, "SM", 12))


class NewOnly(unittest.TestCase):
    def test_a_value_only_this_api_has_is_left_out_of_a_list(self):
        self.assertEqual(rp.diff_paths({"p": ["a"]}, {"p": ["a", "search-report:read:all"]}), [])
        self.assertEqual(rp.diff_paths({"p": [{"name": "a"}]}, {"p": [{"name": "a"}, {"name": "search-report:read:all"}]}), [])

    def test_another_extra_value_is_still_a_difference(self):
        self.assertEqual(rp.diff_paths({"p": ["a"]}, {"p": ["a", "b"]}), ["$.p[] (length)"])

    def test_the_class_number_reads_leading_digits_only(self):
        self.assertEqual(rp._class_number({"class": "SM1-2"})[2], 1)


class Compare(unittest.TestCase):
    def test_a_file_is_equal_when_status_and_content_type_agree(self):
        self.assertEqual(rp.compare((200, b"%PDF-a", "application/pdf"), (200, b"%PDF-bb", "application/pdf; x=1"), file=True)[0], "equal 200")

    def test_a_file_of_another_kind_is_a_difference(self):
        self.assertEqual(rp.compare((200, b"a", "application/pdf"), (200, b"a2", "text/html"), file=True)[0], "content type")

    def test_a_refusal_of_a_file_route_is_still_compared_as_json(self):
        self.assertEqual(rp.compare((403, b'{"detail":"a"}', "application/json"), (403, b'{"detail":"b"}', "application/json"), file=True)[0], "body")

    def test_names_equal_without_case_accents_and_trailing_spaces_tie(self):
        self.assertEqual(rp._name_key({"name": "\u00c5li "}), rp._name_key({"name": "ali"}))


class Paths(unittest.TestCase):
    def test_a_route_without_a_parameter_is_its_own_path(self):
        self.assertEqual(rp.concrete_paths("/me", 3, rows=None), ["/me"])

    def test_a_pair_that_belongs_together_is_filled_from_one_query(self):
        self.assertEqual(rp.parameter_sets("/classes/{class_id}/conduction/{session_id}"), [("class_id", "session_id")])

    def test_each_path_takes_the_next_value_and_values_are_escaped(self):
        paths = rp.concrete_paths("/me/permissions/{permission}", 2, rows=lambda sql: [["a:b"], ["c d"]])
        self.assertEqual(paths, ["/me/permissions/a%3Ab", "/me/permissions/c%20d"])

    def test_two_groups_are_zipped_and_the_shorter_one_decides(self):
        rows = lambda sql: [["1", "2"], ["3", "4"]] if "user_guardians" in sql else [["7"]]
        self.assertEqual(rp.concrete_paths("/members/{child_token}/parents/candidate/{parent_token}", 2, rows=rows),
                         ["/members/1/parents/candidate/2", "/members/3/parents/candidate/4"])

    def test_an_unknown_parameter_stops_the_run(self):
        with self.assertRaises(SystemExit):
            rp.parameter_sets("/things/{thing_id}")

    def test_every_catalog_route_has_a_source_or_a_reason(self):
        for template in rp.routes(rp.ROOT / "docs/specs/initial-build/operations.csv", None):
            if "{" in template and template not in rp.PARAM_SQL_FOR:
                rp.parameter_sets(template)


if __name__ == "__main__":
    unittest.main()
