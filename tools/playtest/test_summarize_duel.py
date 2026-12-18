import contextlib
import io
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import summarize_duel as report


def make(*events):
    """每条: (秒,回合,事件,队伍,棋子,血,坐标,详情)。"""
    rows = ["\t".join(report.HEADER)]
    for i, (time, turn, name, team, unit, hp, point, detail) in enumerate(events, 1):
        point = point or ("-", "-", "-")
        rows.append("\t".join(map(str, (i, time, turn, name, team, unit, hp, *point, detail))))
    return "\n".join(rows) + "\n"


def event(t, turn, name, detail="", team="-", unit="-", hp="-", at=None):
    return (t, turn, name, team, unit, hp, at, detail)


class SingleBattleSummaryTests(unittest.TestCase):
    def test_action_effects_are_not_inferred_from_spending_or_missing_frames(self):
        staged = [
            event(0, 0, "begin", "level=8 red=probe blue=cpu"),
            event(1, 1, "spend", "item=Seagull remaining=0", 0, 1, 100),
            event(2, 3, "spend", "item=RumBottle remaining=0", 0, 0, 100),
        ]
        old = report.summarize(report.read_log(make(*staged)))
        self.assertIn("无法判定是否投下", old)
        self.assertIn("不能从普通效果点推断", old)
        self.assertNotIn("带货飞离", old)

        staged.extend([
            event(3, 3, "gull", "stage=released at=1,5,3", 0, 1, 100),
            event(4, 3, "gull", "stage=landed at=1,0,3", 0, 1, 100),
            event(5, 4, "gull", "stage=departed-with-cargo at=5,2,1", 1, 3, 100),
            event(6, 5, "hit", "damage=7 remaining=93", 1, 3, 93),
            event(6, 5, "dye", "contact=Obstacle at=1,1,2 direct=7 paint=1,0,2", 1, 3, 93),
            event(7, 6, "dye", "contact=Floor at=1,0,1 direct=0 paint=1,0,1"),
            event(8, 7, "dye", "contact=Water at=1,0,1 direct=0 paint=-"),
        ])
        current = report.summarize(report.read_log(make(*staged)))
        for phrase in ("投下 1、实物着地 1、落空 0、带货飞离 1", "直中 1、真实留色 2", "当下扣血 7", "受伤 1 次（事件量 7"):
            self.assertIn(phrase, current)


    def test_probe_inventory_same_unit_action_order_and_natural_result(self):
        rows = [
            event(0, 0, "begin", "id=probe-key level=7 version=0.1 build=private red=probe blue=cpu"),
            event(0, 0, "spawn", "items=WoodenCrate:1,Cannonball:inf", 0, 2, 90, (4, 5, 8)),
            event(0, 1, "turn", "side=0 count=1"),
            event(1.2, 1, "action", "ThrowSelf velocity=1,2,3", 0, 2, 90, (4, 5, 8)),
            event(1.24, 1, "depart", "from=4,5,8 velocity=1,2,3", 0, 2, 90, (4.1, 5.2, 8.1)),
            event(2, 1, "land", "from=4,5,8 move=1,0,2 peak=7 band=same-height surface=Deck", 0, 2, 90, (5, 5, 10)),
            event(2.04, 1, "open", "items=Mine,Mine", 0, 2, 90, (5, 5, 10)),
            event(2.4, 1, "receive", "items=Mine,Mine inventory=Mine:2", 0, 2, 90, (5, 5, 10)),
            event(3.2, 1, "spend", "item=Mine remaining=1", 0, 2, 90, (5, 5, 10)),
            event(3.2, 1, "action", "UseWeapon velocity=0,0,0", 0, 2, 90, (5, 5, 10)),
            event(4.5, 2, "turn", "side=1 count=1"),
            event(5.2, 2, "result", "outcome=Team0Win score=2 blueAI=True"),
        ]
        log = report.read_log(make(*rows))
        parsed = report.summarize(log)
        for phrase in ("红方：自动探针，非真人", "蓝方：电脑", "比赛结算：红方胜", "分数 2",
                       "先跳后用 1 次", "扣份 Mine×1", "入库 Mine×2", "使用Mine", "Cannonball无限"):
            self.assertIn(phrase, parsed)
        self.assertNotIn("probe-key", parsed)
        self.assertEqual(report.motion_legs(log.rows)[0].origin, "jump")
        self.assertEqual(len(report.jump_then_use(log.rows)), 1)

    def test_higher_contact_and_deaths_do_not_prove_which_weapon_caused_loss(self):
        rows = [
            event(0, 0, "begin", "level=1 red=human blue=cpu"),
            event(0, 0, "spawn", "items=Cannonball:1", 1, 7, 30, (10, 8, 12)),
            event(0, 0, "spawn", "items=Cannonball:1", 0, 2, 8, (7, 8, 9)),
            event(.1, 1, "turn", "side=0 count=1"),
            event(.5, 1, "impact", "item=Banana at=10,8,11"),
            event(.52, 1, "hit", "damage=10 remaining=20", 1, 7, 20, (10, 8, 12)),
            event(.56, 1, "depart", "from=10,8,12 velocity=0,1,5", 1, 7, 20, (10, 8.2, 12.3)),
            event(1.5, 1, "land", "from=10,8,12 move=3,-2,1 peak=9 band=lower surface=low bank", 1, 7, 20, (13, 6, 13)),
            event(1.9, 1, "out", "reason=water from=13,6,13 move=3,-7,1 peak=6 band=lower", 1, 7, 20, (16, -1, 14)),
            event(2, 1, "hit", "damage=30 remaining=0", 0, 2, 0, (7, 8, 9)),
            event(2, 1, "out", "reason=health", 0, 2, 0, (7, 8, 9)),
            event(2.1, 1, "aborted", "left-scene"),
        ]
        log = report.read_log(make(*rows))
        self.assertEqual(report.motion_legs(log.rows)[0].origin, "hit")
        parsed = report.summarize(log)
        self.assertIn("红方：真人", parsed)
        self.assertIn("落水 1、出界 0）；HP 归零 1", parsed)
        self.assertIn("事件量 30，可核对 HP 降 8", parsed)
        self.assertIn("(10, 8, 12) 到 (13, 6, 13) 站稳较低地面", parsed)
        self.assertIn("支撑物 low bank", parsed)
        self.assertIn("不能确定那次伤害造成了位移", parsed)
        self.assertNotIn("Banana 造成", parsed)
        self.assertIn("是否主动退出不明", parsed)

    def test_later_jump_does_not_explain_previous_depart_and_gap_is_not_a_hang(self):
        source = make(
            event(0, 0, "begin", "level=9 red=human blue=cpu"),
            event(1, 1, "turn", "side=1 count=1"),
            event(2, 1, "depart", "from=5,8,9 velocity=0,1,5", 1, 7, 30, (5, 8, 9)),
            event(2.04, 1, "action", "ThrowSelf velocity=0,3,2", 1, 7, 30, (5, 8, 9)),
            event(11, 1, "land", "from=5,8,9 move=0,0,1 peak=9 band=same-height", 1, 7, 30, (5, 8, 10)),
        )
        log = report.read_log(source + "6\t11.9")
        self.assertTrue(log.warnings)
        self.assertEqual(report.motion_legs(log.rows)[0].origin, "unknown")
        summary = report.summarize(log)
        self.assertIn("这段位移跨过整个间隔", summary)
        self.assertIn("记录尚未封口", summary)
        self.assertNotIn("主动退出", summary)

    def test_no_weapon_if_different_chess_piece_no_unknown_to_water_guess(self):
        log = report.read_log(make(
            event(0, 0, "begin", "level=1 red=human blue=cpu"),
            event(1, 1, "turn", "side=0 count=1"),
            event(1.1, 1, "action", "ThrowSelf", 0, 3),
            event(1.12, 1, "action", "UseWeapon", 0, 8),
            event(1.16, 1, "out", "reason=unknown", 0, 8),
            event(3, 1, "aborted", "quit"),
        ))
        self.assertEqual(report.jump_then_use(log.rows), [])
        summary = report.summarize(log)
        self.assertIn("原因不明 1", summary)
        self.assertIn("地形 0", summary)
        self.assertIn("进程退出", summary)

    def test_hit_during_a_genuine_jump_is_not_attributed_to_either(self):
        log = report.read_log(make(
            event(0, 0, "begin", "level=5 red=human blue=cpu"),
            event(0, 1, "turn", "side=0 count=1"),
            event(1, 1, "action", "ThrowSelf velocity=0,5,3", 0, 1, 90, (7, 8, 9)),
            event(1.04, 1, "hit", "damage=5 remaining=85", 0, 1, 85, (7, 8.3, 9.2)),
            event(1.08, 1, "depart", "from=7,8,9 velocity=0,5,3", 0, 1, 85, (7, 8.5, 9.4)),
            event(2, 1, "land", "from=7,8,9 move=1,-1,2 peak=9 band=lower", 0, 1, 85, (8, 7, 11)),
        ))
        self.assertEqual(report.motion_legs(log.rows)[0].origin, "mixed")
        self.assertIn("跳跃与受伤均邻近，起因不明", report.summarize(log))

    def test_cli_reads_only_the_one_explicit_battle_file(self):
        with tempfile.TemporaryDirectory() as d:
            target = Path(d) / "battle.tsv"
            output = io.StringIO()
            with patch.object(Path, "read_text", autospec=True,
                              return_value=make(event(0, 0, "begin", "level=5 red=human blue=cpu"))) as read:
                with contextlib.redirect_stdout(output):
                    self.assertEqual(report.main([str(target)]), 0)
                read.assert_called_once_with(target, encoding="utf-8-sig")
            self.assertIn("关卡：5", output.getvalue())
