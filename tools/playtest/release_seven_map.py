"""Run the release menu probe on exactly seven maps, or inspect one authorized QA log."""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import re
import struct
import stat
import subprocess
import sys
import time
import uuid
from dataclasses import dataclass, field
from datetime import datetime, timedelta, timezone
from pathlib import Path

from summarize_duel import OUTCOMES, read_log

MAPS = {
    1: "云端漫步", 5: "熔日天炉", 6: "极夜星仪", 7: "零号交换机",
    8: "千嶂飞练", 9: "飞轮总装厂", 11: "鸣沙悬日",
}
SCENES = ["Bootstrapper", "MainMenu", "Battle", "CrewManagement", "LevelSelect"]
COMMIT = re.compile(r"[0-9a-f]{40}")
KEY = re.compile(r"check-[A-Za-z0-9_-]{2,56}")
GUID = re.compile(r"[0-9a-fA-F]{32}")
VERSION = re.compile(r"[0-9]+\.[0-9]+\.[0-9]+(?:[-+][A-Za-z0-9.+-]+)?")
STAMP = re.compile(r"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z")
START = re.compile(r"\[LocalDuelMenu\] start target=(\d+) output=(.+)")
MONO = re.compile(r"Mono path\[0\] = '(.+)'")
PROBE = re.compile(r"\[LocalDuel\] probe success=(True|False) result=(True|False) humanAction=(True|False) cpu=(True|False)")
DIAG = re.compile(r"Exception:|D3D11.*(?:failed|0x887a)|Crash!!!|已停止记录|无法记录本局", re.I)
INTERRUPTED_CODES = {130, -1073741510, 0xC000013A}
MAX_LOG_BYTES = 16 * 1024 * 1024
# Native menu watchdogs together can consume >160s on a slow GPU. Never wait indefinitely.
MAP_TIMEOUT = 245
WINDOWLESS = getattr(subprocess, "CREATE_NO_WINDOW", 0)
BACKGROUND = WINDOWLESS | getattr(subprocess, "CREATE_NEW_PROCESS_GROUP", 0)
DISCLAIM = ("红方仅发一枚炮弹，随后跳过回合；不作为难度、通关率、实玩体验或硬件帧率证据。"
            "WARP 条件另列，以日志中实际渲染器为准。")


def now() -> datetime:
    return datetime.now(timezone.utc)


def stamp(value: str) -> datetime:
    if not isinstance(value, str) or not STAMP.fullmatch(value):
        raise ValueError("日期必须为 UTC ISO 格式，例如 2026-12-17T05:00:00Z")
    return datetime.fromisoformat(value)


def safe_absolute(value: str | Path, *, must_exist: bool = True) -> Path:
    """Do not follow symlinks, junctions, device/UNC paths, or ambiguous path components."""
    if not isinstance(value, (str, Path)):
        raise ValueError("无效路径字段")
    p = Path(value)
    if (not p.is_absolute() or p.drive.startswith("\\") or ".." in p.parts
            or any(":" in part or part.endswith((".", " ")) for part in p.parts[1:])):
        raise ValueError("需提供无重定向的本机绝对路径")
    for component in (*reversed(p.parents), p):
        try:
            info = component.lstat()
        except FileNotFoundError:
            if must_exist:
                raise
            continue
        if (stat.S_ISLNK(info.st_mode) or
                getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT):
            raise ValueError(f"不读取或启动重定向路径：{component}")
    return p


def bounded(path: Path, limit: int = MAX_LOG_BYTES) -> str:
    with path.open("rb") as f:
        data = f.read(limit + 1)
    if len(data) > limit:
        raise ValueError(f"文件超过 {limit} 字节：{path.name}")
    return data.decode("utf-8-sig")


@dataclass(frozen=True)
class Package:
    report: Path
    exe: Path
    commit: str
    version: str
    generated: datetime


def validate_package(report_value: str, exe_value: str, expected: str,
                     built_after: str | None = None) -> Package:
    """Explicit approval of one fresh, in-place win64 Release demo checkout, not a search."""
    if not COMMIT.fullmatch(expected):
        raise ValueError("必须明确提供预期的 40 位提交 SHA，不自猜 HEAD 或接受短哈希")
    report = safe_absolute(report_value)
    exe = safe_absolute(exe_value)
    if report.name != "build-report.json" or exe != report.parent / "win64" / "CheckersBrawl.exe":
        raise ValueError("仅接受同一构建根下的 build-report.json 与 win64/CheckersBrawl.exe")
    data = json.loads(bounded(report, 1024 * 1024))
    if not isinstance(data, dict):
        raise ValueError("无效的构建报告")
    required = {"schema": 1, "flavor": "Release", "target": "win64", "sceneSet": "demo",
                "appId": "com.boranfan.checkersbrawl3d", "result": "Succeeded",
                "totalErrors": 0, "scenes": SCENES, "forbiddenPackedAssets": [], "errorMessages": [],
                "gitCommit": expected}
    for name, value in required.items():
        if type(data.get(name)) is not type(value) or data[name] != value:
            raise ValueError(f"构建报告 {name} 不符（需要已成功、无禁入资产的正式 Win64 Demo Release）")
    if data.get("commitSource") not in ("git", "cli"):
        raise ValueError("构建报告的提交来源未知")
    version = data.get("version")
    if not isinstance(version, str) or not VERSION.fullmatch(version):
        raise ValueError("构建报告缺有效 version")
    if safe_absolute(data.get("executablePath", "")) != exe or safe_absolute(data.get("outputPath", "")) != exe.parent:
        raise ValueError("报告与确认过的 EXE 路径不一致")
    generated = stamp(data.get("generatedAtUtc"))
    if generated > now() + timedelta(minutes=2):
        raise ValueError("构建报告时间在未来，请核系统时钟")
    evidence_files = package_files(exe)
    if built_after is not None:
        cutoff = stamp(built_after)
        if generated <= cutoff:
            raise ValueError("报告早于本次出包下限，不启动旧包")
    for p in evidence_files:
        safe_absolute(p)
        if not p.is_file() or p.stat().st_size == 0:
            raise ValueError(f"构建缺少正式 Windows Player 文件：{p.name}")
        # Run guard: a newly issued report must not be paired with older/replaced binaries.
        if built_after is not None:
            mtime = datetime.fromtimestamp(p.stat().st_mtime, timezone.utc)
            if mtime < cutoff or mtime > generated + timedelta(seconds=2):
                raise ValueError(f"{p.name} 与本次构建时间窗口不一致")
    with exe.open("rb") as f:
        dos = f.read(64)
        if len(dos) != 64 or dos[:2] != b"MZ":
            raise ValueError("游戏不是 Windows PE")
        pe_offset, = struct.unpack_from("<I", dos, 60)
        if not 64 <= pe_offset <= 1024 * 1024:
            raise ValueError("Windows PE 头无效")
        f.seek(pe_offset)
        if f.read(6) != bytes.fromhex("504500006486"):
            raise ValueError("游戏不是 AMD64 Windows PE")
    return Package(report, exe, expected, version, generated)


def package_files(exe: Path) -> tuple[Path, ...]:
    data = exe.parent / "CheckersBrawl_Data"
    return (exe, exe.parent / "UnityPlayer.dll", data / "globalgamemanagers",
            data / "Managed" / "CheckersBrawl.Core.dll")


def fingerprint(pkg: Package) -> dict[str, str]:
    evidence = {}
    for p in (pkg.report, *package_files(pkg.exe)):
        safe_absolute(p)
        with p.open("rb") as f:
            evidence[str(p.relative_to(pkg.report.parent))] = hashlib.file_digest(f, "sha256").hexdigest()
    return evidence


def local_duels() -> Path:
    # Do not fall back to persistentDataPath or enumerate old or user records.
    path = os.environ.get("LOCALAPPDATA")
    if not path:
        raise ValueError("LOCALAPPDATA 缺失；不会搜索其他记录目录")
    return safe_absolute(Path(path) / "CheckersBrawl" / "Duels", must_exist=False)


def historic_log(value: str, level: int, temp: Path) -> Path:
    path = safe_absolute(value, must_exist=False)
    original = path.parent == temp and re.fullmatch(
        r"pc3d-[A-Za-z0-9_-]*check[A-Za-z0-9_-]*-l" + str(level) + r"\.log", path.name)
    archived = (path.parent.parent == temp and re.fullmatch(r"pc3d-release-seven-[0-9a-f]{32}", path.parent.name)
                and path.name == f"L{level:02}.player.log")
    if not (original or archived):
        raise ValueError("仅接收显式本机 TEMP 下本图 check 探针日志；不打开普通 Player.log")
    return path


def trace_path(advertised: str, key: str, duels: Path) -> Path:
    p = Path(advertised)
    if p.parent != duels or not re.fullmatch(r"match-" + re.escape(key) + r"-[0-9a-f]{32}", p.name):
        raise ValueError("日志路径不是本次唯一 check 键对应的随机 QA 目录")
    return safe_absolute(p / "battle.tsv")


@dataclass
class Evidence:
    issues: list[str] = field(default_factory=list)
    failures: list[str] = field(default_factory=list)
    diagnostics: list[str] = field(default_factory=list)
    ordered_clicks: list[str] = field(default_factory=list)
    trace: str | None = None
    build_guid: str | None = None
    renderer: str | None = None
    d3d11: bool = False
    warp: bool = False
    red_shot_seq: int | None = None
    red_impact_seq: int | None = None
    cpu_action_seq: int | None = None
    outcome: str | None = None
    score: int | None = None
    game_seconds: float | None = None
    interrupted: bool = False


def expected_steps(level: int) -> list[str]:
    return [
        "[LocalDuelMenu] verified start menu/history=0",
        "[LocalDuelMenu] clicked main.BattleButton",
        "[LocalDuelMenu] verified level list/history=1",
        f"[LocalDuelMenu] clicked list.FreeBattle{level}",
        "[LocalDuelMenu] verified battle from highlighted row/history=2",
        "[LocalDuel] probe success=True result=True humanAction=True cpu=True",
        "[LocalDuelMenu] verified first shot, CPU and match result",
        "[LocalDuelMenu] clicked battle.SettlementBackButton",
        "[LocalDuelMenu] verified settlement returned to level list/history=1",
        "[LocalDuelMenu] clicked list.Back",
        "[LocalDuelMenu] verified level list returned to main menu/history=0",
        f"[LocalDuelMenu] success=true target={level} history=0",
    ]


def parse_trace(raw: str, ev: Evidence, *, level: int, key: str, version: str,
                started: datetime | None) -> bool:
    """Returns True only if this file is safe to retain as QA evidence; flow may still fail."""
    trace = read_log(raw)
    rows = trace.rows
    if not rows or rows[0].event != "begin" or rows[0].seq != 1:
        raise ValueError("战斗记录无首行 begin")
    begin = rows[0].fields
    if any(begin.get(n) != v for n, v in {"id": key, "level": str(level), "version": version,
                                         "red": "probe", "blue": "cpu"}.items()):
        raise ValueError("战斗记录的键、地图、版本或探针身份不符；不留副本")
    if not GUID.fullmatch(begin.get("build", "")):
        raise ValueError("战斗记录缺有效 build GUID")
    trace_time = stamp(begin.get("utc"))
    if started is not None and not started - timedelta(seconds=2) <= trace_time <= now() + timedelta(seconds=2):
        raise ValueError("战斗记录时间不属于本次启动")
    ev.build_guid = begin["build"]
    ev.issues.extend(trace.warnings)
    if not raw.endswith(("\n", "\r")):
        ev.issues.append("战斗记录末行未完整写入")
    resolved = [r for r in rows if r.event == "result"]
    aborted = [r for r in rows if r.event == "aborted"]
    if aborted:
        ev.interrupted = True
        ev.issues.append("TSV 明确中止：" + aborted[0].detail[:100])
    if len(resolved) != 1 or resolved[0] is not rows[-1]:
        ev.issues.append("战斗记录缺唯一且在末尾的自然结算 result")
    elif resolved[0].fields.get("blueAI") != "True" or resolved[0].fields.get("outcome") not in OUTCOMES:
        ev.issues.append("自然结算缺有效 outcome 或 blueAI=True")
    else:
        result = resolved[0]
        score = result.fields.get("score", "")
        if not re.fullmatch(r"-?\d+", score):
            ev.issues.append("自然结算缺有效 score")
        else:
            ev.outcome = result.fields["outcome"]
            ev.score = int(score)
            ev.game_seconds = result.seconds

    reds = [r for r in rows if r.event == "action" and r.team == 0 and r.action == "UseWeapon"]
    blues = [r for r in rows if r.event == "action" and r.team == 1 and r.action in ("UseWeapon", "ThrowSelf")]
    if reds:
        first = reds[0]
        spent = any(r.event == "spend" and r.fields.get("item") == "Cannonball"
                    and r.seq < first.seq and (r.team, r.unit, r.turn) == (0, first.unit, first.turn)
                    for r in rows)
        if spent and first.unit is not None and first.turn > 0:
            ev.red_shot_seq = first.seq
            ev.red_impact_seq = next((r.seq for r in rows if r.event == "impact" and r.fields.get("item") == "Cannonball"
                                      and r.turn == first.turn and r.seq > first.seq), None)
        if len(reds) != 1 or any(
                r.event == "action" and r.team == 0 and r.seq > first.seq and r.action != "EndGo" for r in rows):
            ev.issues.append("红方不符合首投一次后只让回合的探针契约")
    if ev.red_shot_seq is None:
        ev.issues.append("缺红方首投证据（同棋同回合 Cannonball spend → UseWeapon）")
    if blues and blues[0].unit is not None and blues[0].turn > 0 and (
            ev.red_shot_seq is None or blues[0].seq > ev.red_shot_seq):
        ev.cpu_action_seq = blues[0].seq
    else:
        ev.issues.append("缺红方出手后的蓝方有效行动")
    return True


def inspect(log_path: Path, *, pkg: Package, duels: Path, level: int, key: str,
            started: datetime | None = None, snapshot: Path | None = None) -> Evidence:
    ev = Evidence()
    try:
        log = bounded(safe_absolute(log_path))
    except (OSError, ValueError) as exc:
        ev.issues.append(f"无可读的本次 Player 日志：{exc}")
        return ev
    lines = [line.strip() for line in log.splitlines()]
    ev.renderer = next((line.removeprefix("Renderer:").strip() for line in lines if line.startswith("Renderer:")), None)
    ev.d3d11 = "Forcing GfxDevice: Direct3D 11" in lines and any(
        line.startswith("Version:") and "Direct3D 11" in line for line in lines)
    ev.warp = ev.d3d11 and re.search(r"\bWARP\b|Microsoft Basic Render Driver", ev.renderer or "", re.I) is not None
    ev.diagnostics = list(dict.fromkeys(x[:200] for x in lines if DIAG.search(x)))[:8]
    for line in lines:
        if line.startswith(("Crash!!!", "Unhandled Exception:", "Fatal error:")):
            ev.failures.append(line[:250])
        if line.startswith("[LocalDuelMenu] failure="):
            ev.failures.append(line.removeprefix("[LocalDuelMenu] failure=")[:250])
        probe = PROBE.fullmatch(line)
        if probe and "False" in probe.groups():
            ev.failures.append(line)
    steps = expected_steps(level)
    clicks = [line for line in lines if line.startswith("[LocalDuelMenu] clicked ")]
    expected_clicks = [step for step in steps if step.startswith("[LocalDuelMenu] clicked ")]
    ev.ordered_clicks = [s.split()[-1] for s in clicks]
    if clicks != expected_clicks:
        ev.issues.append("四次菜单点击不完整或次序不符")
    cursor = -1
    for step in steps:
        if lines.count(step) != 1:
            ev.issues.append("缺失或重复： " + step.split("] ", 1)[1])
        else:
            index = lines.index(step)
            if index <= cursor:
                ev.issues.append("次序异常： " + step.split("] ", 1)[1])
            cursor = max(index, cursor)
    settlement = "[LocalDuel] settlement active=True titleBound=True"
    if settlement not in lines:
        ev.issues.append("缺结算面板 active/titleBound 回执")
    else:
        battle = steps[4]
        exit_click = steps[7]
        if ((battle in lines and lines.index(settlement) <= lines.index(battle)) or
                (exit_click in lines and lines.index(settlement) >= lines.index(exit_click))):
            ev.issues.append("结算面板回执在战斗区间之外")
    if any("settlement active=False" in line or "titleBound=False" in line for line in lines
           if line.startswith("[LocalDuel] settlement ")):
        ev.failures.append("结算面板未激活或标题未绑定")

    origins = [found[1] for line in lines if (found := MONO.fullmatch(line))]
    expected_origin = pkg.exe.parent / "CheckersBrawl_Data" / "Managed"
    if len(origins) != 1 or Path(origins[0]) != expected_origin:
        ev.issues.append("Player 日志中的 Managed 路径不匹配显式指定的包；不会跟进 TSV")
        return ev
    starts = [(i, m.group(1), m.group(2)) for i, line in enumerate(lines) if (m := START.fullmatch(line))]
    if len(starts) != 1 or starts[0][1] != str(level):
        ev.issues.append("缺本图唯一 [LocalDuelMenu] start/随机 QA 路径")
        return ev
    if steps[0] in lines and starts[0][0] >= lines.index(steps[0]):
        ev.issues.append("菜单 start 不在首个菜单确认之前")
    try:
        source = trace_path(starts[0][2], key, duels)
        raw = bounded(source)
        if parse_trace(raw, ev, level=level, key=key, version=pkg.version, started=started):
            ev.trace = str(source)
            if snapshot is not None:
                with snapshot.open("x", encoding="utf-8", newline="") as dst:
                    dst.write(raw)
    except (OSError, ValueError) as exc:
        ev.issues.append(f"战斗记录无法验证：{exc}")
    return ev


def command(pkg: Package, level: int, key: str, log: Path) -> list[str]:
    return [str(pkg.exe), "-batchmode", "-force-d3d11", "-force-driver-type-warp",
            "-screen-width", "1280", "-screen-height", "720", "-duelProbe", "-duelFromMenu",
            "-bootBattle", str(level), "-duelRecord", key, "-logFile", str(log)]



def new_plan(pkg: Package, root: Path, token: str) -> dict:
    rows = []
    for level, name in MAPS.items():
        key = f"check-{token}-l{level}"
        rows.append(dict(level=level, name=name, key=key, status="待运行", outcome=None,
                         process_exit=None, wall_seconds=None, started_utc=None, finished_utc=None,
                         log=str(root / f"L{level:02}.player.log"),
                         trace_copy=None, expected_command=command(pkg, level, key, root / f"L{level:02}.player.log"),
                         evidence=None, note=None))
    return {"schema": 1, "run_id": token, "created_utc": now().isoformat(), "finished_utc": None,
            "worker_pid": None, "release": {"report": str(pkg.report), "exe": str(pkg.exe),
                                          "version": pkg.version, "commit": pkg.commit,
                                          "generated_utc": pkg.generated.isoformat()},
            "sha256": fingerprint(pkg), "rows": rows, "note": DISCLAIM}


def cell(value: object) -> str:
    return str(value if value is not None else "—").replace("|", r"\|").replace("\n", " ").replace("\r", " ")


def describe(row: dict, version: str, commit: str) -> list[object]:
    ev = row["evidence"] or {}
    facts = [row["status"]]
    if ev.get("ordered_clicks"):
        facts.append(f"菜单点击 {len(ev['ordered_clicks'])}/4")
    if ev.get("red_shot_seq") is not None:
        facts.append("红首投 #" + str(ev["red_shot_seq"]))
    if ev.get("cpu_action_seq") is not None:
        facts.append("蓝行动 #" + str(ev["cpu_action_seq"]))
    if ev.get("outcome"):
        facts.append(f"{OUTCOMES[ev['outcome']]} {ev['game_seconds']:g} 局内秒（{ev['outcome']}）")
    anomalies = ([row["note"]] if row["note"] else []) + ev.get("failures", []) + ev.get("issues", [])
    if ev:
        anomalies.extend(ev.get("diagnostics", []))
        anomalies.append("D3D11 WARP" if ev.get("warp") else "WARP 未证实：" + (ev.get("renderer") or "无渲染器回执"))
    paths = [p for p in (row["log"], row["trace_copy"] or ev.get("trace")) if p]
    return [f"L{row['level']} {row['name']}", f"{version} / {commit[:12]}", "；".join(facts),
            row["process_exit"], f"{row['wall_seconds']:.2f}s" if row["wall_seconds"] is not None else None,
            "；".join(anomalies) or None, "；".join(paths) or None]


def markdown(plan: dict) -> str:
    release = plan["release"]
    title = "# Win64 Release 七图菜单探针"
    state = ("已收尾" if plan["finished_utc"] else
             "尚未收尾（只认可已写明最终状态的行；若进程中断，未收尾行不是通过）")
    rows = [describe(row, release["version"], release["commit"]) for row in plan["rows"]]
    return "\n".join([title, "", f"{state}。{plan['note']}",
                      "同目录留存构建报告副本、每图原始 Player 日志和通过身份校验的 QA TSV。", "",
                      "| 地图 | 版本 | 实际发生 | 退出码 | 墙钟时长 | 异常及图形条件 | 证据路径 |",
                      "|---|---|---|---|---|---|---|",
                      *("| " + " | ".join(map(cell, row)) + " |" for row in rows), ""])


def atomic_text(path: Path, content: str) -> None:
    tmp = path.with_name(path.name + ".tmp")
    tmp.write_text(content, encoding="utf-8")
    # On Windows a reader may hold the summary open briefly with no delete sharing.
    for attempt in range(8):
        try:
            os.replace(tmp, path)
            return
        except PermissionError:
            if attempt == 7:
                raise
            time.sleep(.07)


def publish(root: Path, plan: dict) -> None:
    atomic_text(root / "summary.json", json.dumps(plan, ensure_ascii=False, indent=2) + "\n")
    atomic_text(root / "summary.md", markdown(plan))


def hidden_startup() -> subprocess.STARTUPINFO:
    start = subprocess.STARTUPINFO()
    start.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    start.wShowWindow = subprocess.SW_HIDE
    return start


def probe_status(ev: Evidence, code: int | None, note: str | None = None) -> str:
    if ev.interrupted or code in INTERRUPTED_CODES or note in ("探针超时终止", "操作中断"):
        return "中断"
    if ev.failures or code not in (0, None) or note == "Player 无法启动":
        return "失败"
    if ev.issues:
        return "缺证"
    if code is None:
        return "流程证据齐，退出未知"
    return "通过" if ev.warp else "流程完成，图形条件不符"


def run_map(pkg: Package, row: dict, root: Path, duels: Path) -> None:
    import dataclasses

    level, key = row["level"], row["key"]
    log_path = root / f"L{level:02}.player.log"
    snapshot = root / f"L{level:02}.battle.tsv"
    argv = command(pkg, level, key, log_path)
    if argv != row["expected_command"] or not KEY.fullmatch(key) or log_path.exists() or snapshot.exists():
        raise ValueError("运行计划不一致或已有本图证据；拒绝重复启动")
    started = stamp(row["started_utc"])
    clock = time.monotonic()
    proc = None
    interrupt = False
    try:
        proc = subprocess.Popen(argv, cwd=str(pkg.exe.parent), stdin=subprocess.DEVNULL,
                                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                startupinfo=hidden_startup(), creationflags=WINDOWLESS)
        row["process_exit"] = proc.wait(timeout=MAP_TIMEOUT)
    except subprocess.TimeoutExpired:
        row["note"] = "探针超时终止"
        proc.kill()
        row["process_exit"] = proc.wait()
    except KeyboardInterrupt:
        row["note"] = "操作中断"
        interrupt = True
        if proc is not None:
            if proc.poll() is None:
                proc.kill()
            row["process_exit"] = proc.wait()
    except OSError as exc:
        row["note"] = "Player 无法启动"
        row["launch_error"] = str(exc)
    row["wall_seconds"] = time.monotonic() - clock
    ev = inspect(log_path, pkg=pkg, duels=duels, level=level, key=key, started=started, snapshot=snapshot)
    row["evidence"] = dataclasses.asdict(ev)
    if snapshot.is_file():
        row["trace_copy"] = str(snapshot)
    row["outcome"] = ev.outcome
    row["status"] = probe_status(ev, row["process_exit"], row["note"])
    row["finished_utc"] = now().isoformat().replace("+00:00", "Z")
    if interrupt:
        raise KeyboardInterrupt


def worker(pkg: Package, root: Path, token: str, duels: Path) -> int:
    plan = json.loads(bounded(safe_absolute(root / "summary.json")))
    expected = new_plan(pkg, root, token)
    if (plan["run_id"] != token or plan["worker_pid"] is not None or
            any(plan[k] != expected[k] for k in ("release", "sha256", "rows"))):
        raise ValueError("初始计划已改变或包被替换；不启动")
    plan["worker_pid"] = os.getpid()
    seen_build = None
    active = None
    try:
        for row in plan["rows"]:
            if fingerprint(pkg) != plan["sha256"]:
                raise ValueError("报告或正式 Player 关键文件已改变，拒绝继续混跑")
            active = row
            row["status"] = "运行中／未收尾"
            row["started_utc"] = now().isoformat().replace("+00:00", "Z")
            publish(root, plan)
            run_map(pkg, row, root, duels)
            evidence = row["evidence"]
            guid = evidence["build_guid"]
            if guid and seen_build is not None and seen_build != guid:
                raise ValueError("同一批次出现不同 Unity build GUID，拒绝继续混跑")
            seen_build = seen_build or guid
            if fingerprint(pkg) != plan["sha256"]:
                raise ValueError("本图运行时包文件已改变，当前结果不可用于验收")
            active = None
            publish(root, plan)
    except (OSError, ValueError, KeyboardInterrupt) as exc:
        reason = "操作中断" if isinstance(exc, KeyboardInterrupt) else str(exc)
        if active is not None:
            active["status"] = "中断"
            active["note"] = reason
        for row in plan["rows"]:
            if row["status"] == "待运行":
                row["status"] = "未运行"
                row["note"] = reason
    plan["finished_utc"] = now().isoformat()
    publish(root, plan)
    return 0 if all(row["status"] == "通过" for row in plan["rows"]) else 1


def note_worker_start_failure(token: str, reason: str, temp: Path) -> None:
    """If preflight fails in the child, the already published table must not look pending."""
    if not GUID.fullmatch(token):
        return
    root = safe_absolute(temp / f"pc3d-release-seven-{token}")
    plan = json.loads(bounded(safe_absolute(root / "summary.json")))
    if plan["run_id"] != token or plan["worker_pid"] is not None or plan["finished_utc"] is not None:
        return
    for row in plan["rows"]:
        row["status"], row["note"] = "未运行", reason
    plan["finished_utc"] = now().isoformat()
    publish(root, plan)


def arguments() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description=__doc__)
    modes = p.add_subparsers(dest="mode", required=True)
    for name in ("run", "inspect"):
        sub = modes.add_parser(name)
        sub.add_argument("--report", required=True, help="absolute build-report.json path")
        sub.add_argument("--exe", required=True, help="explicitly confirmed absolute win64/CheckersBrawl.exe")
        sub.add_argument("--expect-commit", required=True, help="full commit SHA from this build request")
        if name == "run":
            sub.add_argument("--built-after", required=True, help="take now in UTC before starting the requested build")
            how = sub.add_mutually_exclusive_group()
            how.add_argument("--dry-run", action="store_true", help="validate only, never launch or write")
            how.add_argument("--foreground", action="store_true", help="wait for all maps and return overall exit code")
            how.add_argument("--_worker", help=argparse.SUPPRESS)
        else:
            sub.add_argument("--log", required=True, help="one explicitly authorized Player log; does not launch")
            sub.add_argument("--level", type=int, choices=MAPS, required=True)
            sub.add_argument("--key", required=True, help="the known check-... key used by that QA launch")
            sub.add_argument("--exit-code", type=int, help="only supply a reliable separately captured process code")
            sub.add_argument("--wall-seconds", type=float, help="only supply independently recorded wall time")
    return p


def main(argv: list[str] | None = None) -> int:
    import dataclasses
    import tempfile

    args = arguments().parse_args(argv)
    try:
        if os.name != "nt":
            raise ValueError("本入口只用于 Windows Player；单元测试可跨平台")
        pkg = validate_package(args.report, args.exe, args.expect_commit, getattr(args, "built_after", None))
        if args.mode == "inspect":
            if not KEY.fullmatch(args.key) or (args.wall_seconds is not None and
                    (not math.isfinite(args.wall_seconds) or args.wall_seconds < 0)):
                raise ValueError("检查需要明确的 check- 键、有效墙钟时长")
            log_path = historic_log(args.log, args.level, safe_absolute(tempfile.gettempdir()))
            ev = inspect(log_path, pkg=pkg, duels=local_duels(), level=args.level, key=args.key)
            row = dict(level=args.level, name=MAPS[args.level], status=probe_status(ev, args.exit_code),
                       process_exit=args.exit_code, wall_seconds=args.wall_seconds, log=str(log_path),
                       trace_copy=None, evidence=dataclasses.asdict(ev), note="历史只读；不补猜退出码或墙钟时长")
            print("\n".join(["| 地图 | 版本 | 实际发生 | 退出码 | 墙钟时长 | 异常及图形条件 | 证据路径 |",
                             "|---|---|---|---|---|---|---|",
                             "| " + " | ".join(map(cell, describe(row, pkg.version, pkg.commit))) + " |",
                             "", DISCLAIM]))
            return int(bool(ev.issues or ev.failures or ev.interrupted or args.exit_code not in (None, 0)))

        if args._worker is not None and not GUID.fullmatch(args._worker):
            raise ValueError("无效运行令牌")
        # New run-only directory. No globbing, log discovery, file deletion or shared output.
        token = args._worker or uuid.uuid4().hex
        temp = safe_absolute(tempfile.gettempdir())
        root = safe_absolute(temp / f"pc3d-release-seven-{token}", must_exist=False)
        if args._worker is not None:
            return worker(pkg, root, token, local_duels())
        plan = new_plan(pkg, root, token)
        if args.dry_run:
            print(markdown(plan))
            print("\n".join(subprocess.list2cmdline(row["expected_command"]) for row in plan["rows"]))
            return 0
        duels = local_duels()
        root.mkdir(exist_ok=False, mode=0o700)
        report_copy = pkg.report.read_bytes()
        if hashlib.sha256(report_copy).hexdigest() != plan["sha256"][pkg.report.name]:
            raise ValueError("构建报告已变更")
        with (root / "release.build-report.json").open("xb") as dst:
            dst.write(report_copy)
        publish(root, plan)
        print(f"七图证据：{root / 'summary.md'}", flush=True)
        if args.foreground:
            return worker(pkg, root, token, duels)
        child = [sys.executable, str(Path(__file__).resolve()), "run", "--report", str(pkg.report),
                 "--exe", str(pkg.exe), "--expect-commit", pkg.commit, "--built-after", args.built_after,
                 "--_worker", token]
        try:
            with (root / "supervisor.log").open("xb") as out:
                proc = subprocess.Popen(child, cwd=str(root), stdin=subprocess.DEVNULL, stdout=out, stderr=out,
                                        startupinfo=hidden_startup(), creationflags=BACKGROUND)
            print(f"后台 PID {proc.pid}；汇总会在每张图退出后刷新。", flush=True)
        except OSError as exc:
            for row in plan["rows"]:
                row["status"], row["note"] = "未运行", f"后台无法启动：{exc}"
            plan["finished_utc"] = now().isoformat()
            publish(root, plan)
            return 2
        return 0
    except (OSError, ValueError, KeyError) as exc:
        print(f"拒绝或无法执行：{exc}", file=sys.stderr)
        if getattr(args, "_worker", None):
            try:
                note_worker_start_failure(args._worker, str(exc), safe_absolute(tempfile.gettempdir()))
            except (OSError, ValueError, KeyError):
                pass  # The original cause remains in supervisor.log.
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
