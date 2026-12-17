"""Offline QA: all logs, reports, and fake process receipts below are synthetic."""
import json
import os
import struct
import subprocess
import tempfile
import unittest
from datetime import timedelta
from pathlib import Path
from unittest.mock import Mock, patch

import release_seven_map as seven

SHA = "a" * 40
GUID = "b" * 32
KEY = "check-offline-l7"
HEADER = "seq\tseconds\tturn\tevent\tteam\tunit\thp\tx\ty\tz\tdetail"


def utc(time):
    return time.isoformat().replace("+00:00", "Z")


class ReleaseProbeTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.temp = Path(temp.name).resolve()
        self.report = self.temp / "new build" / "build-report.json"
        self.exe = self.report.parent / "win64" / "CheckersBrawl.exe"
        clock = seven.now()
        dos = bytearray(64)
        dos[:2] = b"MZ"
        struct.pack_into("<I", dos, 60, 64)
        for path in seven.package_files(self.exe):
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(bytes(dos) + bytes.fromhex("504500006486"))
            when = (clock - timedelta(seconds=5)).timestamp()
            os.utime(path, (when, when))
        self.cutoff = utc(clock - timedelta(minutes=1))
        self.data = dict(schema=1, generatedAtUtc=utc(clock), version="0.6.0", flavor="Release",
                         target="win64", sceneSet="demo", appId="com.boranfan.checkersbrawl3d",
                         scenes=seven.SCENES, result="Succeeded", totalErrors=0, forbiddenPackedAssets=[],
                         errorMessages=[], gitCommit=SHA, commitSource="git",
                         executablePath=str(self.exe), outputPath=str(self.exe.parent))
        self.save_report()
        self.pkg = self.checked()
        self.duels = self.temp / "QA杜绝混用" / "Duels"
        self.log = self.temp / "pc3d-demo-check98-l7.log"

    def checked(self, expected=SHA):
        return seven.validate_package(str(self.report), str(self.exe), expected, self.cutoff)

    def save_report(self, **changes):
        self.report.write_text(json.dumps(self.data | changes), encoding="utf-8")

    def fixture(self, *, level=7, key=KEY, outcome="LevelFailed", red="probe", renderer="Microsoft Basic Render Driver",
                include=("shot", "cpu", "result"), folder_key=None):
        folder = self.duels / f"match-{folder_key or key}-{GUID}"
        folder.mkdir(parents=True, exist_ok=True)
        path = folder / "battle.tsv"
        trace = [HEADER,
                 "1\t0\t0\tbegin\t-\t-\t-\t-\t-\t-\t"
                 f"id={key} level={level} version=0.6.0 build={GUID} utc={utc(seven.now())} red={red} blue=cpu"]
        if "shot" in include:
            trace += [f"{len(trace)}\t0.88\t1\tspend\t0\t0\t100\t24\t1\t12\titem=Cannonball remaining=9"]
            trace += [f"{len(trace)}\t0.88\t1\taction\t0\t0\t100\t24\t1\t12\tUseWeapon velocity=0,0,0"]
        if "cpu" in include:
            trace += [f"{len(trace)}\t4\t2\taction\t1\t1\t100\t52\t1\t40\tThrowSelf velocity=0,0,0"]
        if "result" in include:
            trace += [f"{len(trace)}\t16.92\t8\tresult\t-\t-\t-\t-\t-\t-\toutcome={outcome} score=70 blueAI=True"]
        if "abort" in include:
            trace += [f"{len(trace)}\t17\t8\taborted\t-\t-\t-\t-\t-\t-\tquit"]
        path.write_text("\n".join(trace) + "\n", encoding="utf-8")
        steps = seven.expected_steps(level)
        lines = [
            f"Mono path[0] = '{self.exe.parent / 'CheckersBrawl_Data' / 'Managed'}'",
            "Forcing GfxDevice: Direct3D 11",
            "Version:  Direct3D 11.0 [level 11.1]",
            f"Renderer: {renderer}",
            f"[LocalDuelMenu] start target={level} output={folder}",
            *steps[:5], "[LocalDuel] settlement active=True titleBound=True", *steps[5:]
        ]
        self.log.write_text("\n".join(lines) + "\n", encoding="utf-8")
        return path

    def inspect(self, **kwargs):
        return seven.inspect(self.log, pkg=self.pkg, duels=self.duels, key=KEY, level=7, **kwargs)

    def change_log(self, source, target):
        self.log.write_text(self.log.read_text(encoding="utf-8").replace(source, target), encoding="utf-8")

    def test_known_release_and_exact_player_flags(self):
        argv = seven.command(self.pkg, 7, KEY, self.log)
        self.assertEqual(argv, [str(self.exe), "-batchmode", "-force-d3d11", "-force-driver-type-warp",
                                "-screen-width", "1280", "-screen-height", "720", "-duelProbe", "-duelFromMenu",
                                "-bootBattle", "7", "-duelRecord", KEY, "-logFile", str(self.log)])
        plan = seven.new_plan(self.pkg, self.temp, GUID)
        self.assertEqual([r["level"] for r in plan["rows"]], [1, 5, 6, 7, 8, 9, 11])
        self.assertEqual(len({r["key"] for r in plan["rows"]}), 7)
        self.assertTrue(all(seven.KEY.fullmatch(r["key"]) for r in plan["rows"]))
        self.assertEqual(sum(line.startswith("| L") for line in seven.markdown(plan).splitlines()), 7)

    def test_no_start_for_old_qa_unknown_wrong_or_missing_packages(self):
        for mutation in (
            {"commitSource": "unknown"}, {"gitCommit": "a" * 39},
            {"flavor": "QA"}, {"sceneSet": "qa"}, {"forbiddenPackedAssets": ["test"]},
            {"generatedAtUtc": self.cutoff}, {"outputPath": str(self.temp)}, {"executablePath": False},
            {"totalErrors": True}, {"errorMessages": ["pack failed"]},
        ):
            with self.subTest(mutation=mutation):
                self.save_report(**mutation)
                with self.assertRaises(ValueError):
                    self.checked()
        self.save_report()
        with self.assertRaises(ValueError):
            self.checked("c" * 40)
        missing = self.exe.with_name("missing.exe")
        with self.assertRaises(FileNotFoundError):
            seven.validate_package(str(self.report), str(missing), SHA, self.cutoff)
        stale = (seven.now() - timedelta(days=1)).timestamp()
        os.utime(self.exe, (stale, stale))
        with self.assertRaisesRegex(ValueError, "时间窗口"):
            self.checked()

    def test_four_clicks_real_actions_and_loss_is_distinct_from_probe_failure(self):
        path = self.fixture()
        copy = self.temp / "verified.tsv"
        ev = self.inspect(snapshot=copy)
        self.assertEqual(ev.issues, [])
        self.assertEqual(ev.failures, [])
        self.assertEqual(ev.outcome, "LevelFailed")
        self.assertEqual(ev.game_seconds, 16.92)
        self.assertEqual((ev.red_shot_seq, ev.cpu_action_seq, len(ev.ordered_clicks)), (3, 4, 4))
        self.assertEqual(copy.read_text(encoding="utf-8"), path.read_text(encoding="utf-8"))
        self.assertEqual(seven.probe_status(ev, 0), "通过")
        self.assertEqual(seven.probe_status(ev, None), "流程证据齐，退出未知")
        self.assertEqual(seven.probe_status(ev, 42), "失败")
        self.assertEqual(seven.probe_status(ev, 0, "探针超时终止"), "中断")

    def test_false_positive_click_or_missing_field_or_wrong_order_never_passes(self):
        for source, change in (
            ("[LocalDuelMenu] clicked list.Back\n", ""),
            ("[LocalDuelMenu] clicked list.FreeBattle7", "[LocalDuelMenu] clicked list.FreeBattle6"),
            ("[LocalDuelMenu] clicked main.BattleButton", "[LocalDuelMenu] clicked main.BattleButton\n" * 2),
            ("[LocalDuelMenu] success=true target=7 history=0", "[LocalDuelMenu] success=true target=7"),
            ("[LocalDuel] settlement active=True titleBound=True", "[LocalDuel] settlement active=True"),
        ):
            self.fixture()
            self.change_log(source, change)
            self.assertEqual(seven.probe_status(self.inspect(), 0), "缺证")

    def test_natural_result_missing_action_missing_aborted_and_explicit_failure(self):
        self.fixture(include=("shot", "result"))
        self.assertIn("缺红方出手后的蓝方有效行动", self.inspect().issues)
        self.fixture(include=("shot", "cpu", "abort"))
        self.assertEqual(seven.probe_status(self.inspect(), 0), "中断")
        self.fixture()
        self.change_log("success=True result=True", "success=False result=False")
        self.assertEqual(seven.probe_status(self.inspect(), 0), "失败")
        self.change_log("[LocalDuelMenu] clicked list.Back", "[LocalDuelMenu] failure=cannot click list.Back")
        self.assertTrue(any("cannot click" in f for f in self.inspect().failures))

    def test_untrusted_qa_paths_not_opened_and_human_or_wrong_build_never_saved(self):
        wrong = self.fixture(folder_key="check-other-run")
        with patch.object(seven, "bounded", wraps=seven.bounded) as reader:
            ev = self.inspect()
            self.assertIsNone(ev.trace)
            self.assertNotIn(wrong, [call.args[0] for call in reader.call_args_list])
        self.fixture()
        self.change_log(str(self.exe.parent), str(self.temp / "other-release"))
        with patch.object(seven, "bounded", wraps=seven.bounded) as reader:
            self.assertIsNone(self.inspect().trace)
            self.assertEqual(reader.call_count, 1)
        self.fixture(red="human")
        dest = self.temp / "bad.tsv"
        self.assertIsNone(self.inspect(snapshot=dest).trace)
        self.assertFalse(dest.exists())
        with self.assertRaises(ValueError):
            seven.historic_log(str(self.temp / "Player.log"), 7, self.temp)

    def test_renderer_identity_timeout_and_no_hidden_guesses(self):
        self.fixture(renderer="Intel(R) UHD Graphics")
        self.assertEqual(seven.probe_status(self.inspect(), 0), "流程完成，图形条件不符")
        self.assertEqual(seven.probe_status(self.inspect(), -1073741510), "中断")
        self.log.unlink()
        self.assertEqual(seven.probe_status(self.inspect(), 0), "缺证")

    def test_serial_worker_reports_each_map_without_starting_exe(self):
        out = self.temp / "run"
        out.mkdir()
        plan = seven.new_plan(self.pkg, out, GUID)
        seven.publish(out, plan)
        calls = []

        def fake_popen(argv, **kwargs):
            self.assertEqual(len(calls), len({r for r in calls}))
            level = int(argv[argv.index("-bootBattle") + 1])
            self.assertEqual(level, list(seven.MAPS)[len(calls)])
            self.assertEqual(kwargs["cwd"], str(self.exe.parent))
            self.assertFalse(kwargs.get("shell", False))
            self.assertEqual(argv[0], str(self.exe))
            self.log = Path(argv[argv.index("-logFile") + 1])
            self.fixture(level=level, key=argv[argv.index("-duelRecord") + 1])
            calls.append(level)
            proc = Mock()
            proc.wait.return_value = 0
            if level == 7:
                proc.wait.side_effect = [subprocess.TimeoutExpired(argv, seven.MAP_TIMEOUT), 1]
            return proc

        with patch.object(seven, "hidden_startup", return_value=None), \
                patch.object(seven.subprocess, "Popen", side_effect=fake_popen):
            self.assertEqual(seven.worker(self.pkg, out, GUID, self.duels), 1)
        self.assertEqual(calls, list(seven.MAPS))
        final = json.loads((out / "summary.json").read_text(encoding="utf-8"))
        self.assertTrue(final["finished_utc"])
        self.assertEqual([r["status"] for r in final["rows"]], ["通过"] * 3 + ["中断"] + ["通过"] * 3)
        self.assertTrue(all(Path(r["trace_copy"]).exists() for r in final["rows"]))
        self.assertTrue(all(r["wall_seconds"] >= 0 for r in final["rows"]))

    @unittest.skipUnless(os.name == "nt", "Windows CLI only")
    def test_dry_run_neither_launches_nor_creates_run_dir(self):
        with patch.object(seven.subprocess, "Popen", side_effect=AssertionError("forbidden")):
            with patch("tempfile.gettempdir", return_value=str(self.temp)), patch("builtins.print"):
                self.assertEqual(seven.main(["run", "--dry-run", "--report", str(self.report), "--exe", str(self.exe),
                                             "--expect-commit", SHA, "--built-after", self.cutoff]), 0)
        self.assertEqual(list(self.temp.iterdir()), [self.report.parent])
