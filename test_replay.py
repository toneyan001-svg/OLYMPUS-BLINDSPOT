import unittest
from replay import replay, sample, utc


class ReplayTests(unittest.TestCase):
    def test_demo(self):
        self.assertIn("#1 -> #2", replay(sample()))

    def test_cutoff(self):
        result = replay(sample(), utc("2026-01-01T03:45:00Z"))
        self.assertIn("#1 -> #2", result)
        self.assertNotIn("Financial", result)

    def test_unordered_and_offsets(self):
        rows = sample()[:2]
        rows[0]["time"] = "2026-01-01T07:41:00+04:00"
        self.assertIn("#2 -> #1", replay(rows[::-1]))

    def test_no_false_links(self):
        for key, value in [("host", "PC-07"), ("source", ""), ("account", "other"),
                           ("time", "2026-01-01T04:00:00Z")]:
            rows = sample()
            rows[1][key] = value
            self.assertNotIn("Possible unauthorized", replay(rows))

    def test_invalid(self):
        with self.assertRaises(ValueError):
            replay([{}])
        with self.assertRaises(ValueError):
            utc("2026-01-01T00:00:00")
