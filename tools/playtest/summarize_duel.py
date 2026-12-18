"""Summarize one explicitly named LocalDuelTrace battle.tsv without other I/O."""
from __future__ import annotations

import argparse
import math
import re
from collections import Counter, defaultdict
from dataclasses import dataclass
from pathlib import Path

HEADER = "seq seconds turn event team unit hp x y z detail".split()
SIDES = {0: "红方", 1: "蓝方"}
MODES = {"human": "真人", "probe": "自动探针，非真人", "cpu": "电脑"}
OUTCOMES = {"Team0Win": "红方胜", "Team1Win": "蓝方胜", "Draw": "平局", "LevelFailed": "红方失败"}
REASONS = {"water": "落水", "boundary": "出界", "health": "HP归零", "unknown": "原因不明"}
MOTION = {"jump": "主动跳跃", "hit": "受伤伴随", "mixed": "跳跃与受伤均邻近，起因不明", "unknown": "位移起因不明"}
SIGNALS = set("begin turn action spend hit impact gull dye depart land out crate crate-moved crate-gone open receive result aborted".split())
MOVE_WINDOW = .26  # 记录的是物理时间；只给邻近观察，不等同命中归因。
WAIT_FLOOR = 6.0

Vec = tuple[float, float, float]


def maybe_int(s: str) -> int | None:
    try:
        return int(s)
    except (ValueError, TypeError):
        return None


def maybe_float(s: str) -> float | None:
    try:
        value = float(s)
        return value if math.isfinite(value) else None
    except (ValueError, TypeError):
        return None


def vec(s: str) -> Vec | None:
    parts = s.split(",")
    if len(parts) != 3:
        return None
    x, y, z = map(maybe_float, parts)
    return (x, y, z) if x is not None and y is not None and z is not None else None


def coord(p: Vec | None) -> str:
    return "(" + ", ".join(f"{x:g}" for x in p) + ")" if p is not None else "未记录坐标"


@dataclass(frozen=True)
class Row:
    seq: int
    seconds: float
    turn: int
    event: str
    team: int | None
    unit: int | None
    hp: int | None
    point: Vec | None
    detail: str

    @property
    def fields(self) -> dict[str, str]:
        return dict(re.findall(r"(?:^| )([A-Za-z]+)=([^ ]*)", self.detail))

    @property
    def action(self) -> str:
        return self.detail.split(" ", 1)[0]

    @property
    def who(self) -> str:
        side = SIDES.get(self.team, "队伍不明")
        return f"{side}棋子 {self.unit}" if self.unit is not None else side

    def cite(self) -> str:
        return f"第{self.turn}回合 {self.seconds:g}秒 #{self.seq}"


@dataclass
class Log:
    rows: list[Row]
    warnings: list[str]


def read_log(text: str) -> Log:
    lines = text.splitlines(keepends=True)
    if not lines or lines[0].lstrip("\ufeff").rstrip("\r\n").split("\t") != HEADER:
        raise ValueError("不是 LocalDuelTrace 的 battle.tsv（列名不匹配）")
    rows: list[Row] = []
    warnings: list[str] = []
    for i, line in enumerate(lines[1:], start=2):
        parts = line.rstrip("\r\n").split("\t")
        try:
            seq_s, seconds_s, turn_s, event, team, unit, hp, x, y, z, detail = parts
            seq, seconds, turn = int(seq_s), float(seconds_s), int(turn_s)
            if seq < 1 or turn < 0 or not math.isfinite(seconds) or seconds < 0 or not event:
                raise ValueError
            point = vec(",".join((x, y, z)))
            if point is None and (x, y, z) != ("-", "-", "-"):
                raise ValueError
            p = Row(seq, seconds, turn, event, maybe_int(team), maybe_int(unit), maybe_int(hp), point, detail)
        except ValueError:
            if i == len(lines) and not line.endswith(("\n", "\r")):
                warnings.append("末尾还有一行没有完整写入，已忽略。")
                break
            raise ValueError(f"第 {i} 行不是有效事件") from None
        if rows and (p.seq <= rows[-1].seq or p.seconds + .0001 < rows[-1].seconds or p.turn < rows[-1].turn):
            raise ValueError(f"第 {i} 行序号、时间或回合倒退；请只传一局原始日志")
        rows.append(p)
    skipped_seq = (rows[-1].seq - len(rows)) if rows else 0
    if skipped_seq > 0:
        warnings.append(f"有 {skipped_seq} 个事件序号缺失，统计仅基于现有行。")
    if len([r for r in rows if r.event == "begin"]) > 1:
        raise ValueError("有多个 begin；请只传一局原始日志")
    return Log(rows, warnings)


@dataclass(frozen=True)
class Leg:
    depart: Row | None
    end: Row
    origin: str
    recent_hit: Row | None
    jump: Row | None

    @property
    def start(self) -> Vec | None:
        dep = self.depart
        source = dep.fields.get("from", "") if dep else self.end.fields.get("from", "")
        return vec(source) or (dep.point if dep else None)


def motion_legs(rows: list[Row]) -> list[Leg]:
    actor_signals = defaultdict(list)
    for r in rows:
        if r.unit is not None and (r.event == "hit" or r.event == "action" and r.action == "ThrowSelf"):
            actor_signals[(r.turn, r.unit)].append(r)
    opened: dict[int, Row] = {}
    legs: list[Leg] = []
    for r in rows:
        if r.unit is None:
            continue
        if r.event == "depart":
            opened[r.unit] = r
        elif r.event in ("land", "out"):
            dep = opened.pop(r.unit, None)
            recent = [] if dep is None else [
                s for s in actor_signals[(dep.turn, dep.unit)]
                if abs(s.seconds - dep.seconds) <= MOVE_WINDOW
            ]
            hits = [s for s in recent if s.event == "hit" and (maybe_float(s.fields.get("damage")) or 0) > 0]
            jumps = [s for s in recent if s.event == "action" and s.seq < dep.seq]
            origin = "mixed" if hits and jumps else "hit" if hits else "jump" if jumps else "unknown"
            legs.append(Leg(dep, r, origin,
                            min(hits, key=lambda s: abs(s.seconds - dep.seconds)) if hits else None,
                            min(jumps, key=lambda s: abs(s.seconds - dep.seconds)) if jumps else None))
    return legs


def jump_then_use(rows: list[Row]) -> list[tuple[Row, Row]]:
    last_jump: dict[tuple[int, int, int], Row] = {}
    scored: set[tuple[int, int, int]] = set()
    pairs = []
    for a in rows:
        if a.event != "action" or a.team is None or a.unit is None:
            continue
        key = (a.turn, a.team, a.unit)
        if a.action == "ThrowSelf":
            last_jump[key] = a
        elif a.action == "UseWeapon" and key in last_jump and key not in scored:
            pairs.append((last_jump[key], a))
            scored.add(key)
    return pairs


def items(s: str) -> Counter[str]:
    return Counter(k for k in s.split(",") if k)


def stock(rows: list[Row]) -> str:
    finite: Counter[str] = Counter()
    unlimited: Counter[str] = Counter()
    for row in rows:
        for entry in items(row.fields.get("items", "")):
            k, sep, value = entry.partition(":")
            if sep and value == "inf":
                unlimited[k] += 1
            elif sep and (n := maybe_int(value)) is not None:
                finite[k] += n
    parts = [f"{k}×{n}" for k, n in sorted(finite.items())]
    parts.extend(f"{k}无限（{n}个棋子）" for k, n in sorted(unlimited.items()))
    return "、".join(parts) or "无库存快照"


def tally(c: Counter[str]) -> str:
    return "、".join(f"{k}×{v}" for k, v in sorted(c.items())) or "无记录"


def hp_stats(rows: list[Row]) -> dict[int | None, tuple[int, float, int, int]]:
    # 事件伤害是游戏给出的量；血量下降另从同棋子的上一份血量观察回读，限此次 hit 行。
    last: dict[int, int] = {}
    counts = defaultdict(lambda: [0, 0.0, 0, 0])
    for r in rows:
        remaining = maybe_int(r.fields.get("remaining")) if r.event == "hit" else r.hp
        remaining = r.hp if remaining is None else remaining
        if r.event == "hit":
            k = counts[r.team]
            k[0] += 1
            k[1] += maybe_float(r.fields.get("damage")) or 0
            if r.unit in last and remaining is not None and last[r.unit] >= remaining:
                k[2] += last[r.unit] - remaining
            else:
                k[3] += 1
        if r.unit is not None and remaining is not None:
            last[r.unit] = remaining
    return {team: tuple(v) for team, v in counts.items()}


def longest_gap(rows: list[Row], legs: list[Leg]) -> tuple[Row, Row, bool] | None:
    signals = [r for r in rows if r.event in SIGNALS]
    if len(signals) < 2:
        return None
    a, b = max(zip(signals, signals[1:]), key=lambda t: t[1].seconds - t[0].seconds)
    if b.seconds - a.seconds < WAIT_FLOOR:
        return None
    moving = any(l.depart and l.depart.seq <= a.seq and l.end.seq >= b.seq for l in legs)
    return a, b, moving


def terminal(rows: list[Row]) -> str:
    last = next((r for r in reversed(rows) if r.event in ("result", "aborted")), None)
    if last is None:
        return "没有结算或退出行：记录尚未封口或已不完整，原因不明"
    if last.event == "result":
        outcome = OUTCOMES.get(last.fields.get("outcome"), "胜负不明")
        score = last.fields.get("score")
        return f"比赛结算：{outcome}" + (f"；记录分数 {score}" if score is not None else "") + f"（{last.cite()}）"
    why = {"left-scene": "离开战斗场景", "quit": "进程退出", "write-error": "记录写入异常"}.get(last.detail, "中止原因不明")
    return f"未见比赛结算：{why}（{last.cite()}）；是否主动退出不明"


def witnesses(rows: list[Row], legs: list[Leg], pairs: list[tuple[Row, Row]],
              gap: tuple[Row, Row, bool] | None) -> list[str]:
    evidence = []
    low = [l for l in legs if l.end.event == "land" and l.end.fields.get("band") == "lower"]
    known_lands = low or [l for l in legs if l.end.event == "land" and l.origin in ("hit", "mixed")]
    if known_lands:
        leg = max(known_lands, key=lambda l: (l.origin == "hit", (l.start or (0, 0, 0))[1] - (l.end.point or (0, 0, 0))[1]))
        r = leg.end
        surface = r.detail.partition(" surface=")[2]
        suffix = f"；支撑物 {surface}" if surface and surface != "unresolved" else ""
        if leg.recent_hit:
            suffix += f"；同棋子邻近受击 #{leg.recent_hit.seq}，不能确定那次伤害造成了位移"
        landing = "站稳较低地面" if r.fields.get("band") == "lower" else "在落点站稳"
        evidence.append(f"{r.cite()} {r.who}从 {coord(leg.start)} 到 {coord(r.point)} {landing}"
                        f"；{MOTION[leg.origin]}{suffix}。")
    out = next((l for l in legs if l.end.event == "out" and l.end.fields.get("reason") in ("water", "boundary")), None)
    out = out or next((l for l in legs if l.end.event == "out"), None)
    if out:
        r = out.end
        route = f"；该段从 {coord(out.start)} 开始，{MOTION[out.origin]}" if out.start is not None else ""
        evidence.append(f"{r.cite()} {r.who}在 {coord(r.point)} {REASONS.get(r.fields.get('reason'), '出局原因不明')}{route}。")
    if pairs:
        j, a = pairs[0]
        paid = next((r.fields.get("item") for r in reversed(rows) if r.event == "spend" and r.unit == j.unit
                     and r.turn == j.turn and j.seq < r.seq < a.seq and a.seconds - r.seconds <= .12), None)
        evidence.append(f"{j.cite()} {j.who}在 {coord(j.point)} 主动跳，随后 {a.seconds:g}秒 #{a.seq}"
                        f" 在 {coord(a.point)} 使用{paid or '道具'}（同一棋子、同回合）。")
    if gap and not gap[2]:
        a, b, _ = gap
        evidence.append(f"{a.cite()} 至 {b.cite()} 相隔 {b.seconds - a.seconds:g} 秒未记活动事件；"
                        "未记录该段输入或菜单状态，不能断定卡住。")
    r = next((r for r in rows if r.event == "receive"), None)
    if r:
        evidence.append(f"{r.cite()} {r.who}在 {coord(r.point)} 实际领取 {tally(items(r.fields.get('items', '')))}。")
    if len(evidence) < 2:
        hit = next((r for r in rows if r.event == "hit"), None)
        if hit:
            evidence.append(f"{hit.cite()} {hit.who}在 {coord(hit.point)} 记了一次伤害"
                            f"（{hit.fields.get('damage', '数值不明')}），未记录来路。")
    if len(evidence) < 2:
        impact = next((r for r in rows if r.event == "impact" and vec(r.fields.get("at", ""))), None)
        if impact:
            evidence.append(f"{impact.cite()} {impact.fields.get('item', '道具')}在 "
                            f"{coord(vec(impact.fields.get('at', '')))} 被记录为效果点；不能连到具体受伤棋子。")
    return evidence[:4]


def summarize(log: Log) -> str:
    rows = log.rows
    meta = next((r.fields for r in rows if r.event == "begin"), {})
    lines = [
        "单局棋盘摘要",
        f"关卡：{meta.get('level', '不明')}；红方：{MODES.get(meta.get('red'), '不明')}；"
        f"蓝方：{MODES.get(meta.get('blue'), '不明')}。时间是局内物理秒，不是墙钟等待。",
        terminal(rows),
    ]
    pairs = jump_then_use(rows)
    hps = hp_stats(rows)
    for team in (0, 1):
        name = SIDES[team]
        own = [r for r in rows if r.team == team]
        turns = sum(r.event == "turn" and maybe_int(r.fields.get("side")) == team for r in rows)
        acts = Counter(r.action for r in own if r.event == "action")
        nseq = sum(j.team == team for j, _ in pairs)
        spent = Counter(r.fields.get("item", "不明道具") for r in own if r.event == "spend")
        loot: Counter[str] = Counter()
        for r in own:
            if r.event == "receive":
                loot.update(items(r.fields.get("items", "")))
        hit, damage, drop, unknown = hps.get(team, (0, 0., 0, 0))
        lines += [
            f"{name} {turns} 回合：跳 {acts['ThrowSelf']}、用道具 {acts['UseWeapon']}、结束指令 {acts['EndGo']}、"
            f"同棋同回合先跳后用 {nseq} 次。",
            f"  开局 {stock([r for r in own if r.event == 'spawn'])}；实际扣份 {tally(spent)}；"
            f"补给入库 {tally(loot)}；受伤 {hit} 次（事件量 {damage:g}，可核对 HP 降 {drop}"
            + (f"，{unknown} 次缺可靠前值" if unknown else "") + "）。",
        ]
    # 只报告显式业务事件。旧版本只有扣份记录，不能把缺少投下事件判为玩家放弃投递。
    gulls = Counter(r.fields.get("stage", "") for r in rows if r.event == "gull")
    if gulls:
        lines.append(f"投递鸥：投下 {gulls['released']}、实物着地 {gulls['landed']}、落空 {gulls['lost']}、"
                     f"带货飞离 {gulls['departed-with-cargo']}；着地不代表命中。")
    elif any(r.event == "spend" and r.fields.get("item") == "Seagull" for r in rows):
        lines.append("投递鸥：有扣份，未记投递阶段，无法判定是否投下。")
    dyes = [r for r in rows if r.event == "dye"]
    if dyes:
        direct = [r for r in dyes if r.unit is not None]
        painted = sum(vec(r.fields.get("paint", "")) is not None for r in dyes)
        lines.append(f"染色瓶：直中 {len(direct)}、真实留色 {painted}，可同时发生；直击伤害不与受伤事件重复计数。")
        for r in direct[:3]:
            lines.append(f"  {r.cite()} 直中{r.who}，当下扣血 {r.fields.get('direct', '不明')}。")
    elif any(r.event == "spend" and r.fields.get("item") == "RumBottle" for r in rows):
        lines.append("染色瓶：未记专用碰撞结果，不能从普通效果点推断直中或留色。")
    outs = Counter(r.fields.get("reason", "unknown") for r in rows if r.event == "out")
    rest = sum(outs.values()) - outs["water"] - outs["boundary"] - outs["health"]
    lines.append(f"淘汰：地形 {outs['water'] + outs['boundary']}（落水 {outs['water']}、出界 {outs['boundary']}）；"
                 f"HP 归零 {outs['health']}；原因不明 {rest}。")
    count = Counter(r.event for r in rows)
    lines.append(f"补给箱：出现 {count['crate']}、位移记录 {count['crate-moved']}、"
                 f"开启 {count['open']}、确认领取 {count['receive']}；道具效果坐标记录 {count['impact']} 条（无施害连线）。")
    legs = motion_legs(rows)
    lands = [l for l in legs if l.end.event == "land"]
    bands = Counter(l.end.fields.get("band", "unknown") for l in lands)
    origin = Counter(l.origin for l in legs if l.depart is not None)
    lines.append(f"落稳：下层接住 {bands['lower']}、同高 {bands['same-height']}、更高 {bands['higher']}；"
                 f"配对位移 {sum(origin.values())} 段（主动跳 {origin['jump']}、受伤伴随 {origin['hit']}、"
                 f"二者都邻近 {origin['mixed']}、原因不明 {origin['unknown']}）。道具效果点不能当作某次伤害的来源。")
    gap = longest_gap(rows, legs)
    if gap:
        a, b, moving = gap
        qualifier = "这段位移跨过整个间隔" if moving else "输入、暂停或停滞原因未记录"
        lines.append(f"最长无活动事件间隔 {b.seconds - a.seconds:g} 秒（{a.cite()}→{b.cite()}）；{qualifier}。")
    else:
        lines.append(f"没有两条记录之间达到 {WAIT_FLOOR:g} 秒的无活动间隔；文件之外的等待无法判断。")
    observed = witnesses(rows, legs, pairs, gap)
    lines.append("可复查观察：" if observed else "没有足够事件给出可复查观察。")
    lines.extend(f"- {s}" for s in observed)
    lines.extend(f"记录限制：{s}" for s in log.warnings)
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("file", type=Path, metavar="PATH/TO/battle.tsv", help="只读取这一个显式指定的本地文件")
    a = parser.parse_args(argv)
    if a.file.name.lower() != "battle.tsv":
        parser.error("请显式传入单个 battle.tsv 文件")
    try:
        log = read_log(a.file.read_text(encoding="utf-8-sig"))
    except (ValueError, OSError, UnicodeError) as e:
        parser.exit(2, f"无法读取这份 battle.tsv：{e}\n")
    print(summarize(log))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
