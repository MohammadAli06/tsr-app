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

    def test_a_list_of_texts_under_a_rule_that_ties_them_all_may_come_in_any_order(self):
        any_order = {"$.items[].options": (lambda row: 0, False)}
        self.assertEqual(rp.diff_paths({"items": [{"options": ["a", "b", "c"]}]}, {"items": [{"options": ["c", "a", "b"]}]}, ties=any_order), [])
        self.assertEqual(rp.diff_paths({"items": [{"options": ["a", "b"]}]}, {"items": [{"options": ["a", "x"]}]}, ties=any_order), ["$.items[].options[]"])

    def test_a_key_the_data_load_trims_is_compared_without_trailing_spaces_only(self):
        keys = {"$.quizzes[].code"}
        self.assertEqual(rp.diff_paths({"quizzes": [{"code": "A1 ", "name": "n "}]}, {"quizzes": [{"code": "A1", "name": "n"}]}, trimmed=keys), ["$.quizzes[].name"])
        self.assertEqual(rp.diff_paths({"quizzes": [{"code": " A1"}]}, {"quizzes": [{"code": "A1"}]}, trimmed=keys), ["$.quizzes[].code"])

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


def workbook(rows) -> bytes:
    import io

    import openpyxl
    book = openpyxl.Workbook()
    for row in rows:
        book.active.append(row)
    out = io.BytesIO()
    book.save(out)
    return out.getvalue()


XLSX = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"


class Compare(unittest.TestCase):
    def test_a_pdf_is_equal_when_status_and_content_type_agree(self):
        self.assertEqual(rp.compare((200, b"%PDF-a", "application/pdf"), (200, b"%PDF-bb", "application/pdf; x=1"))[0], "equal 200")

    def test_a_file_of_another_kind_is_a_difference(self):
        self.assertEqual(rp.compare((200, b"a", "application/pdf"), (200, b"a2", "text/html"))[0], "content type")

    def test_a_refusal_of_a_file_route_is_compared_as_json(self):
        self.assertEqual(rp.compare((403, b'{"detail":"a"}', "application/json"), (403, b'{"detail":"b"}', "application/json"))[0], "body")

    def test_workbooks_with_the_same_cells_are_equal(self):
        self.assertEqual(rp.compare((200, workbook([["a", 1], ["b", 2]]), XLSX), (200, workbook([["a", 1], ["b", 2, None]]), XLSX))[0], "equal 200")

    def test_a_changed_cell_is_named_by_its_sheet_only(self):
        self.assertEqual(rp.compare((200, workbook([["a", 1]]), XLSX), (200, workbook([["a", 2]]), XLSX)), ("workbook", ["sheet 1 (cells)"]))

    def test_reordered_rows_and_missing_rows_are_told_apart(self):
        self.assertEqual(rp.workbook_diff(workbook([["a"], ["b"]]), workbook([["b"], ["a"]])), ["sheet 1 (order of rows)"])
        self.assertEqual(rp.workbook_diff(workbook([["a"], ["b"]]), workbook([["a"]])), ["sheet 1 (number of rows)"])

    def test_a_whole_number_is_one_value_however_it_is_written_but_text_is_not_a_number(self):
        self.assertEqual(rp.workbook_diff(workbook([["a", 2.0]]), workbook([["a", 2]])), [])
        self.assertEqual(rp.workbook_diff(workbook([["a", "2"]]), workbook([["a", 2]])), ["sheet 1 (cells)"])
        self.assertEqual(rp.workbook_diff(workbook([["a", 2.5]]), workbook([["a", 2]])), ["sheet 1 (cells)"])

    def test_any_order_ignores_the_order_and_the_serial_number_only(self):
        php = workbook([["Sr. No.", "Name"], [1, "a"], [2, "b"]])
        self.assertEqual(rp.workbook_diff(php, workbook([["Sr. No.", "Name"], [1, "b"], [2, "a"]]), any_order=True), [])
        self.assertEqual(rp.workbook_diff(php, workbook([["Sr. No.", "Name"], [1, "b"], [2, "a"]])), ["sheet 1 (cells)"])
        self.assertEqual(rp.workbook_diff(php, workbook([["Sr. No.", "Name"], [1, "b"], [2, "X"]]), any_order=True), ["sheet 1 (cells)"])
        self.assertEqual(rp.workbook_diff(php, workbook([["Sr. No.", "Name"], [1, "a"]]), any_order=True), ["sheet 1 (number of rows)"])

    def test_a_csv_file_is_compared_by_its_cells(self):
        csv = lambda text: (200, text.encode(), "text/csv; charset=utf-8")
        self.assertEqual(rp.compare(csv("a,b\n1,x \n"), csv("a,b\n1,x\n")), ("csv", ["csv (cells)"]))
        self.assertEqual(rp.compare(csv("a,b\n1,x\n2,y\n"), csv("a,b\n2,y\n1,x\n")), ("csv", ["csv (order of rows)"]))
        self.assertEqual(rp.compare(csv("a,b\n1,x\n2,y\n"), csv("a,b\n2,y\n1,x\n"), any_order=True)[0], "equal 200")
        self.assertEqual(rp.compare(csv("a\r\n\"1\"\r\n"), csv("a\n1\n"))[0], "equal 200")

    def test_a_trimmed_column_ignores_trailing_spaces_in_that_column_only(self):
        csv = lambda text: (200, text.encode(), "text/csv")
        self.assertEqual(rp.compare(csv("Code,Name\nA ,x\n"), csv("Code,Name\nA,x\n"), trimmed={"Code"})[0], "equal 200")
        self.assertEqual(rp.compare(csv("Code,Name\nA,x \n"), csv("Code,Name\nA,x\n"), trimmed={"Code"})[0], "csv")

    def test_topic_columns_that_differ_by_a_trailing_space_are_added_together(self):
        csv = lambda text: (200, text.encode(), "text/csv")
        one = csv("Name,Mixed Score,Mixed Max\na,5,9\n")
        two = csv("Name,Mixed Score,Mixed Max,Mixed  Score,Mixed  Max\na,2,4,3,5\n")
        self.assertEqual(rp.compare(one, two, merged=True)[0], "equal 200")
        self.assertEqual(rp.compare(one, two)[0], "csv")
        self.assertEqual(rp.compare(one, csv("Name,Mixed Score,Mixed Max,Mixed  Score,Mixed  Max\na,2,4,3,6\n"), merged=True)[0], "csv")

    def test_a_fatal_error_of_php_is_named_as_php_failing(self):
        php = (200, b"<br />\n<b>Fatal error</b>:  Allowed memory size", "application/json")
        self.assertEqual(rp.compare(php, (200, b"%PDF-1", "application/pdf")), (rp.PHP_FAILS, []))

    def test_every_any_order_file_and_query_exception_is_a_catalog_route(self):
        known = set(rp.routes(rp.ROOT / "docs/specs/initial-build/operations.csv", None))
        self.assertEqual((set(rp.FILE_ANY_ORDER) | set(rp.NOT_COMPARED_QUERY) | set(rp.TRIMMED_COLUMNS) | rp.MERGED_TOPIC_COLUMNS) - known, set())

    def test_names_equal_without_case_accents_and_trailing_spaces_tie(self):
        self.assertEqual(rp._name_key({"name": "\u00c5li "}), rp._name_key({"name": "ali"}))

    def test_a_no_break_space_in_a_name_ties_with_a_space(self):
        self.assertEqual(rp._name_key({"name": "Ali\u00a0Raza"}), rp._name_key({"name": "ali raza"}))


class Queries(unittest.TestCase):
    def test_required_parameters_are_always_sent_with_each_value(self):
        strings, unknown = rp.query_variants([("format", True)], {})
        self.assertEqual((strings, unknown), (["format=xlsx", "format=pdf"], []))

    def test_each_optional_parameter_alone_then_all_together(self):
        strings, _ = rp.query_variants([("gender", False), ("months", False)], {})
        self.assertEqual(strings, ["gender=1", "gender=2", "months=3", "months=12", "gender=1&months=3"])

    def test_a_pair_is_sent_together_and_only_when_both_are_asked(self):
        self.assertEqual(rp.query_variants([("from", False), ("to", False)], {})[0][0], "from=09-2026&to=11-2026")
        self.assertEqual(rp.query_variants([("from", False)], {}), ([], ["from"]))

    def test_a_value_of_the_copy_is_escaped_and_an_unknown_name_is_reported(self):
        self.assertEqual(rp.query_variants([("q", False), ("kinds", False)], {"q": "a b"}), (["q=a+b"], ["kinds"]))

    def test_the_spec_is_read_in_both_forms(self):
        import tempfile
        with tempfile.NamedTemporaryFile("w", suffix=".yaml") as f:
            f.write("paths:\n  /a/{id}:\n    get:\n      parameters:\n        - {name: id, in: path}\n        - {name: format, in: query, required: true}\n"
                    "        - name: q\n          in: query\n    post:\n      parameters:\n        - {name: x, in: query}\n")
            f.flush()
            self.assertEqual(rp.query_parameters([f.name]), {"/a/{id}": [("format", True), ("q", False)]})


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

    def test_a_callers_paths_come_from_rows_related_to_the_caller(self):
        asked = []
        rows = lambda sql: asked.append(sql) or [["11"], ["12"]]
        self.assertEqual(rp.concrete_paths("/classes/{class_id}/students", 2, rows=rows, caller=901), ["/classes/11/students", "/classes/12/students"])
        self.assertIn("901", asked[0])
        self.assertNotIn(":token", asked[0])

    def test_a_route_with_no_source_related_to_the_caller_has_no_such_path(self):
        self.assertEqual(rp.concrete_paths("/guides/{level_id}", 2, rows=lambda sql: [["1"]], caller=901), [])
        self.assertEqual(rp.concrete_paths("/me", 2, rows=None, caller=901), [])
        self.assertEqual(rp.concrete_paths("/mcq/by-code/{code}", 2, rows=None, caller=901), [])

    def test_a_permission_of_the_caller_is_one_the_caller_holds(self):
        held = lambda: (200, b'{"permissions": ["a:b:self", "c:d:own", "e:f:all"]}', "application/json")
        self.assertEqual(rp.own_paths("/me/permissions/{permission}", 901, 2, held, rows=None), ["/me/permissions/a%3Ab", "/me/permissions/c%3Ad"])
        self.assertEqual(rp.own_paths("/me/permissions/{permission}", 901, 2, lambda: (503, b"", ""), rows=None), [])

    def test_an_action_held_in_two_scopes_is_one_path(self):
        held = lambda: (200, b'{"permissions": ["a:b:self", "a:b:all", "c:d:own"]}', "application/json")
        self.assertEqual(rp.own_paths("/me/permissions/{permission}", 901, 2, held, rows=None), ["/me/permissions/a%3Ab", "/me/permissions/c%3Ad"])

    def test_every_source_related_to_the_caller_fills_a_known_group(self):
        self.assertLessEqual(set(rp.CALLER_SQL), set(rp.PARAM_SQL))

    def test_an_unknown_parameter_stops_the_run(self):
        with self.assertRaises(SystemExit):
            rp.parameter_sets("/things/{thing_id}")

    def test_every_catalog_route_has_a_source_or_a_reason(self):
        for template in rp.routes(rp.ROOT / "docs/specs/initial-build/operations.csv", None):
            if "{" in template and template not in rp.PARAM_SQL_FOR:
                rp.parameter_sets(template)


class PostBodies(unittest.TestCase):
    def test_every_post_route_gets_real_lookups_and_refused_bodies(self):
        bodies = rp.post_bodies({"level": "4", "city": "Town", "country": "Land", "tag": "Tag"})
        self.assertEqual(set(bodies), {"/geo/cities", "/geo/postal", "/admin/class-access/preview"})
        for sent in bodies.values():
            self.assertIn({}, sent)
            self.assertGreaterEqual(len(sent), 10)
        self.assertEqual(bodies["/admin/class-access/preview"][0], {"gender": 1, "conditions": [{"field": "level", "value": 4}]})

    def test_a_missing_level_is_sent_as_zero(self):
        self.assertEqual(rp.post_bodies({})["/admin/class-access/preview"][0]["conditions"][0]["value"], 0)


class SampleMembers(unittest.TestCase):
    def test_an_irregular_group_adds_members_not_yet_in_the_sample(self):
        def rows(sql):
            return [["1", "a@x.invalid"], ["0", "b@x.invalid"]] if "roleid, email" in sql else [["a@x.invalid"], ["c@x.invalid"], ["d@x.invalid"]]

        members = rp.sample_members(3, 1, rows)
        self.assertEqual(members[:2], [("role 1", "a@x.invalid"), ("role 0", "b@x.invalid")])
        self.assertEqual(members[2], (next(iter(rp.IRREGULAR)), "c@x.invalid"))
        self.assertEqual(len({email for _, email in members}), len(members))

    def test_no_group_is_sampled_unless_asked(self):
        self.assertEqual(rp.sample_members(3, 0, lambda sql: [["5", "a@x.invalid"]]), [("role 5", "a@x.invalid")])


if __name__ == "__main__":
    unittest.main()
