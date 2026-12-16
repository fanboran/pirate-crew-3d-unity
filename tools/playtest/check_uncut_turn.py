"""Check a matched pair of synthetic, uncut L8 captures. No player logs or writes."""
import argparse
import csv
import math
import re
from pathlib import Path


def table(folder, name):
    with (folder / f"{name}.tsv").open(encoding="utf-8-sig", newline="") as source:
        return list(csv.DictReader(source, delimiter="\t"))


def fields(row):
    return dict(re.findall(r"(\w+)=([^\s]+)", row["detail"]))


def one(rows, label):
    if len(rows) != 1:
        raise ValueError(f"expected one {label}; got {len(rows)}")
    return rows[0]


def report_motion(rows):
    """Compare same-rate samples only; the trace rounds world coordinates to 1 cm."""
    cameras = [tuple(float(v) for v in row["camera_xyz"].split(",")) for row in rows]
    steps = [math.dist(a, b) for a, b in zip(cameras, cameras[1:])]
    changes = [abs(a - b) for a, b in zip(steps, steps[1:])]
    centers = [tuple(map(float, row["center_px_and_depth"].split(",")[:2])) for row in rows]
    if len(centers) > 1:
        x, y = zip(*centers)
        peak = max(math.dist(a, b) for a, b in zip(centers, centers[1:]))
        print(f"  victim projection x={min(x):.0f}..{max(x):.0f}px, y={min(y):.0f}..{max(y):.0f}px,"
              f" max step={peak:.1f}px/frame (includes the actual knockback)")
    if changes:
        print(f"  camera travel max={max(steps):.2f}m/frame, "
              f"max change={max(changes):.2f}m/frame; steps changing by >1m: "
              f"{sum(d > 1 for d in changes)}/{len(changes)} (not a smoothness verdict)")


def inspect(folder, remote, errors, require_exit_id=False):
    label = "click" if remote else "natural"

    def check(ok, why):
        if not ok:
            errors.append(f"{label}: {why}")

    timeline = table(folder, "timeline")
    proj = table(folder, "projection")
    hints = table(folder, "hud")

    def events(name, **criteria):
        return [r for r in timeline if r["event"] == name
                and fields(r).items() >= criteria.items()]

    def hud(start, stop):
        return [r["visible_hud_text"] for r in hints if start <= int(r["frame"]) < stop]

    def samples(unit, start, stop):
        rows = [r for r in proj if r["unit"] == unit and start <= int(r["frame"]) < stop]
        check([int(r["frame"]) for r in rows] == list(range(start, stop)),
              f"unit={unit} projection incomplete or duplicated in [{start},{stop})")
        return rows

    first = one(events("first_frame"), "capture header")
    mode = "one_remote_click" if remote else "no_remote_click"
    check(fields(first).get("mode") == mode and fields(first)["level"] == "8",
          "wrong capture mode or map")
    check("1280x720" in first["detail"] and fields(first).get("fps") == "24",
          "motion comparisons require native 1280x720 at 24 fps")
    end = one(events("complete"), "completion")
    frames = int(fields(end)["frames"])
    check(timeline[-1] == end and int(end["frame"]) + 1 == frames and
          len(events("clock_complete")) == 1 and len(events("Tail")) == 1,
          "timeline incomplete, no clock check or no real return to red")
    check([p.name for p in sorted(folder.glob("*.png"))] ==
          [f"{f:05}.png" for f in range(frames)], "missing or additional raw frames")

    launch = one(events("red_launch", item="Banana"), "player launch")
    red = one(events("receipt", team="0", item="Banana", end="InFlight"), "player receipt")
    throws = events("receipt", token=fields(red)["token"], unit=fields(launch)["unit"],
                    team="0", item="Banana")
    result = one([r for r in throws if r != red], "matching player result")
    rf, ef = int(red["frame"]), int(result["frame"])
    status = fields(result)
    check(any("左键引爆" in s for s in hud(rf, ef)), "no player control hint in flight")
    check(len(events("remote_press_queued")) == len(events("remote_update_elapsed")) == int(remote),
          "unexpected click count")
    if remote:
        pressed = one(events("remote_press_queued"), "remote click")
        check(rf < int(pressed["frame"]) < ef and status["end"] in ("Burst", "BurstAirborne")
              and any(int(r["frame"]) == ef for r in events("impact", item="Banana")),
              "the extra click did not produce the reported burst")
    ai = one(events("ai_preparing"), "AI preparation")
    ready = int(ai["frame"])
    result_hud = hud(ef, ready)
    expected = {"Water": "道具落水", "OutOfBounds": "离界"}.get(status["end"], "")
    if int(status["removed"]):
        expected = f"-{status['removed']} HP"
    check(ef < ready and any("香蕉" in s and "左键引爆" not in s and "正在结算" not in s
                              and expected in s for s in result_hud), "missing or wrong player result")
    check(any("准备行动" in s for s in hud(ready, ready + 5)), "AI cue text missing")
    blue = one(events("receipt", team="1", end="InFlight"), "AI projectile")
    actor = fields(blue)["unit"]
    shot = int(blue["frame"])
    check(actor == fields(ai)["unit"], "announced AI actor changed")
    seen = samples(actor, ready, shot + 1)
    check(shot - ready >= 6 and len(seen) >= 7 and
          all(r["center_in_frame"] == "True" for r in seen[-7:]),
          f"AI actor {actor} must be visible at release and for six frames before it")
    print(f"{label}: {frames} frames, player={status['end']} -{status['removed']} HP,"
          f" AI actor={actor} cue=f{ready} launch=f{shot}")

    tracked = 0
    for out in events("exit", team="0"):
        x = fields(out)
        if "airborne_from" not in x:
            continue
        victim = x["unit"]
        start, stop = int(x["airborne_from"]), int(out["frame"])
        hits = [r for r in events("receipt", token=fields(blue)["token"], victim=victim)
                if start >= shot and int(r["frame"]) == start]
        if not hits:
            continue  # Never assign causal ownership by time alone.
        hp = fields(one(hits, "causal receipt"))["removed"]
        if int(hp):
            check(any(f"红方 #{x['seat']} -{hp} HP" in s for s in hud(start, stop)),
                  f"missing hit identity or amount for unit={victim}")
        tracked += 1
        airborne = samples(victim, start, stop)
        report_motion(airborne)
        if require_exit_id:
            reason = {"Water": "落水", "OutOfBounds": "出界"}.get(x["cause"])
            if reason:
                marker = f"Value=红#{x['seat']} {reason}"
                check(any(marker in s and f"余血损失 {x['remaining_hp']}" in s
                          for s in hud(stop, frames)), f"missing identified exit receipt '{marker}'")
        lost = [int(r["frame"]) for r in airborne if r["center_in_frame"] != "True"]
        print(f"{label}: victim={victim} f{start}..{stop}, center clipped={len(lost)}/"
              f"{len(airborne)}, exit point visible={x['point_in_frame']}")
        check(stop > start and not lost and x["point_in_frame"] == "True",
              f"lost {victim} during knockback; first clipped frame={lost[0] if lost else 'exit'}")
        check(any(f"余血损失 {x['remaining_hp']}" in s for s in hud(stop, frames)),
              f"no remaining-HP notice for unit={victim}")
    return fields(launch), tracked


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("natural", type=Path)
    parser.add_argument("click", type=Path)
    parser.add_argument("--require-exit-id", action="store_true",
                        help="require the post-review numbered exit card on new footage")
    args = parser.parse_args()
    errors = []
    a, first = inspect(args.natural, False, errors, args.require_exit_id)
    b, second = inspect(args.click, True, errors, args.require_exit_id)
    for key in ("item", "unit", "screen", "actual_aim", "predicted", "origin",
                "speed", "velocity", "direction"):
        if a[key] != b[key]:
            errors.append(f"different release {key}: {a[key]} vs {b[key]}")
    if not (first + second):
        errors.append("no attributable tracked exit in this pair; camera result unproven")
    for error in errors:
        print("FAIL:", error)
    if not errors:
        print("PASS: equal launch, controls, result, AI cue, tracked exit and return."
              " Check actual pixels and readability separately.")
    return int(bool(errors))


if __name__ == "__main__":
    raise SystemExit(main())
