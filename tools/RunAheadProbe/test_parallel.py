"""ROM-free checks for parallel publication and selection accounting."""
import unittest

from summarize import check_lanes, check_recovery, overlap, windows


def lane(built, adopted=-1, start=0, finish=0):
    return dict(Built=built, Adopted=adopted, FirstStart=start, FirstFinish=finish,
                Restores=built-int(adopted >= 0), WorkerBytes=0)


class ParallelChecks(unittest.TestCase):
    def setUp(self):
        # Rank 1 finished first. Rank 0 arrived after the owner sampled input.
        self.row = dict(Plan=[0, 16, 1, 17], BuiltMask=3, ReadyMask=2,
                        Built=2, Available=1, Restores=1, WorkerBytes=0,
                        Lanes=[lane(1, -1, 10, 30), lane(1, 1, 12, 21)])

    def test_out_of_order(self):
        self.assertEqual((2, 3), check_lanes(self.row, 2, 1))
        self.assertEqual(2, overlap(self.row))

    def test_late_adoption_is_not_a_ready_picture(self):
        self.row.update(ReadyMask=0, Available=0)
        self.assertEqual((0, 3), check_lanes(self.row, 2, 1))

    def test_touching_intervals_do_not_overlap(self):
        self.row["Lanes"][1].update(FirstStart=30, FirstFinish=40)
        self.assertEqual(1, overlap(self.row))

    def test_bad_publication_or_repair(self):
        for change in (dict(ReadyMask=4), dict(BuiltMask=6), dict(Restores=0),
                       dict(Available=2), dict(WorkerBytes=1)):
            with self.subTest(change=change), self.assertRaises(ValueError):
                check_lanes(self.row | change, 2, 1)

    def test_cross_worker_adoption(self):
        self.row["Lanes"][0] = lane(1, 1, 10, 30)
        with self.assertRaises(ValueError):
            check_lanes(self.row, 2, 1)

    def test_confirmed_spans_only(self):
        # Ignore the initial partial release. Learn a four-field press.
        trace = [0]*8 + [1]*4 + [0]*10 + [1]*7
        allowed = list(windows(trace, 1))
        self.assertTrue(all(allowed[:22]))
        self.assertEqual(allowed[22:], [False, True, True, True, True, True, False])
        self.assertTrue(all(windows(trace, 16)))

    def test_bounded_replay(self):
        item = dict(Built=1, Adopted=-1, Restores=1, RestoreBytes=42, WorkerBytes=42,
                    CheckpointIndex=16, Checkpoint={"Allocated": 0}, Replayed=3)
        row = dict(Index=20, Plan=[0], Lanes=[item])
        check_recovery(row, 2, "Windowed")
        for bad in (dict(Index=21), dict(Plan=[0, 1, 16]),
                    dict(Lanes=[item | dict(Replayed=2)])):
            with self.assertRaises(ValueError):
                check_recovery(row | bad, 2, "Windowed")
        with self.assertRaises(ValueError):
            check_recovery(row, 2, "Adaptive")
        with self.assertRaises(ValueError):
            check_recovery(row, 2, "Windowed", [17, None])


if __name__ == "__main__":
    unittest.main()
