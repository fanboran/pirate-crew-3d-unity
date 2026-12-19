#!/usr/bin/env python3
"""Ingest all 90 Nano Banana 3 AI-generated pixel-art icons into Unity assets.

Usage:
    # Default: read archived 1024x1024 source sheets from tools/ui/sheets/
    python3 tools/ui/build_ui_icons.py

    # Resample 12px UI icons to 16px (or any other size tier) in one command:
    python3 tools/ui/build_ui_icons.py --size-12 16

All 90 icons come exclusively from Nano Banana 3 sheets (zero code-drawn icons).
Existing Unity .meta GUIDs and spriteIDs are preserved verbatim.
"""
import argparse
from pathlib import Path
from PIL import Image
import icon_pipeline as pipe

REPO = Path(__file__).resolve().parents[2]
DEFAULT_SHEETS_DIR = Path(__file__).resolve().parent / "sheets"
UNITY = REPO / "checkers-brawl"
RES_UI = UNITY / "Assets/Resources/UI"
RES_ICONS = RES_UI / "Icons"
OP_ICONS = UNITY / "Assets/Art/Sprites/UI/OperationIcons"


def find_sheet(sheets_dir: Path, prefix: str) -> Path:
    exact = sheets_dir / f"{prefix}.jpg"
    if exact.exists():
        return exact
    exact_png = sheets_dir / f"{prefix}.png"
    if exact_png.exists():
        return exact_png
    matches = sorted(sheets_dir.glob(f"{prefix}*.jpg")) + sorted(sheets_dir.glob(f"{prefix}*.png"))
    if not matches:
        raise FileNotFoundError(f"Missing generated sheet matching '{prefix}*' in {sheets_dir}")
    return matches[-1]


def ingest_grid(
    sheet_path: Path,
    rows: int,
    cols: int,
    mapping: list[tuple[int, int, list[tuple[Path, int]]]],
) -> int:
    sheet = Image.open(sheet_path).convert("RGBA")
    written = 0
    for r, c, outputs in mapping:
        cell = pipe.crop_grid_cell(sheet, rows, cols, r, c)
        for out_path, size in outputs:
            sp = pipe.extract_pixel_sprite(cell, size)
            pipe.save_icon(sp, out_path, size)
            written += 1
    return written


def build_all(sheets_dir: Path, s20: int = 20, s14: int = 14, s12: int = 12, s10: int = 10) -> int:
    total = 0

    # 1. Pilot gameplay anchor sheet (2x2 = 4 icons: Bomb, Coins, Armor Shield, Spring Boots)
    total += ingest_grid(
        find_sheet(sheets_dir, "pilot_gameplay_icons"),
        2, 2,
        [
            (0, 0, [(RES_UI / "wpn_cannonball.png", s20)]),
            (0, 1, [(RES_UI / "wpn_piecesofeight.png", s20)]),
            (1, 0, [(RES_ICONS / "att_armor_shell.png", s20)]),
            (1, 1, [(RES_ICONS / "att_spring_boots.png", s20)]),
        ],
    )

    # 2. Pilot UI anchor sheet (2x2 = 4 icons: Battle, Settings, Jump, End Turn)
    total += ingest_grid(
        find_sheet(sheets_dir, "pilot_ui_icons"),
        2, 2,
        [
            (0, 0, [(RES_ICONS / "ui_battle.png", s12)]),
            (0, 1, [(RES_ICONS / "ui_settings.png", s12)]),
            (1, 0, [(RES_ICONS / "cmd_jump.png", s14)]),
            (1, 1, [(RES_ICONS / "cmd_end_turn.png", s14)]),
        ],
    )

    # 3. Sheet 4x4 Dice & Gear (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_dice_gear"),
        4, 4,
        [
            (0, 0, [(RES_ICONS / "die_d4.png", s20)]),
            (0, 1, [(RES_ICONS / "die_d6.png", s20)]),
            (0, 2, [(RES_ICONS / "die_d8.png", s20)]),
            (0, 3, [(RES_ICONS / "die_d10.png", s20)]),
            (1, 0, [(RES_ICONS / "die_d12.png", s20)]),
            (1, 1, [(RES_ICONS / "die_d20.png", s20)]),
            (1, 2, [(RES_ICONS / "die_percentile.png", s20)]),
            (1, 3, [(RES_ICONS / "rl_gambler_dice.png", s20), (RES_ICONS / "rl_gambler_dice_12.png", s12)]),
            (2, 0, [(RES_ICONS / "rl_double_roll_12.png", s12)]),
            (2, 1, [(RES_ICONS / "rl_loaded_dice_12.png", s12)]),
            (2, 2, [(RES_ICONS / "att_first_aid_kit.png", s20)]),
            (2, 3, [(RES_ICONS / "att_sniper_scope.png", s20)]),
            (3, 0, [(RES_ICONS / "att_blast_fuse.png", s20)]),
            (3, 1, [(RES_ICONS / "att_personal_anchor.png", s20)]),
            (3, 2, [(RES_ICONS / "rl_battery_panel.png", s20)]),
            (3, 3, [(RES_ICONS / "ui_trophy.png", s12)]),
        ],
    )

    # 4. Sheet 4x4 Weapons + Boss Crown (all 15 remaining weapons unified + crown/boss node)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_weapons_16"),
        4, 4,
        [
            (0, 0, [(RES_UI / "wpn_cherrybomb.png", s20)]),
            (0, 1, [(RES_UI / "wpn_dynamite.png", s20)]),
            (0, 2, [(RES_UI / "wpn_boulder.png", s20)]),
            (0, 3, [(RES_UI / "wpn_banana.png", s20)]),
            (1, 0, [(RES_UI / "wpn_mine.png", s20)]),
            (1, 1, [(RES_UI / "wpn_parachutebomb.png", s20)]),
            (1, 2, [(RES_UI / "wpn_rumbottle.png", s20)]),
            (1, 3, [(RES_UI / "wpn_gunpowderbarrel.png", s20)]),
            (2, 0, [(RES_UI / "wpn_woodencrate.png", s20)]),
            (2, 1, [(RES_UI / "wpn_anchor.png", s20)]),
            (2, 2, [(RES_UI / "wpn_seagull.png", s20)]),
            (2, 3, [(RES_UI / "wpn_tidalwave.png", s20)]),
            (3, 0, [(RES_UI / "wpn_voodoodoll.png", s20)]),
            (3, 1, [(RES_UI / "wpn_cannon.png", s20)]),
            (3, 2, [(RES_UI / "wpn_sweepingflame.png", s20)]),
            (3, 3, [(RES_ICONS / "ui_node_boss.png", s12), (RES_ICONS / "ui_crown.png", s12)]),
        ],
    )

    # 5. Sheet 4x4 Battle Operation Readouts & Command Icons (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_ops_cmds"),
        4, 4,
        [
            (0, 0, [(OP_ICONS / "op_power.png", s12)]),
            (0, 1, [(OP_ICONS / "op_distance.png", s12)]),
            (0, 2, [(OP_ICONS / "op_angle.png", s12)]),
            (0, 3, [(OP_ICONS / "op_height.png", s12)]),
            (1, 0, [(OP_ICONS / "op_yaw.png", s12)]),
            (1, 1, [(OP_ICONS / "op_status_ok.png", s12)]),
            (1, 2, [(OP_ICONS / "op_status_blocked.png", s12)]),
            (1, 3, [(OP_ICONS / "op_status_clamped.png", s12)]),
            (2, 0, [(OP_ICONS / "op_status_water.png", s12)]),
            (2, 1, [(RES_ICONS / "cmd_center.png", s14)]),
            (2, 2, [(RES_ICONS / "cmd_overview.png", s14)]),
            (2, 3, [(RES_ICONS / "cmd_confirm.png", s12)]),
            (3, 0, [(RES_ICONS / "cmd_cancel.png", s12)]),
            (3, 1, [(RES_ICONS / "cmd_prev.png", s10)]),
            (3, 2, [(RES_ICONS / "cmd_next.png", s10)]),
            (3, 3, [(RES_ICONS / "ui_back.png", s12)]),
        ],
    )

    # 6. Sheet 4x4 Menu, Navigation, Crew & Route Icons (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_ui_menus"),
        4, 4,
        [
            (0, 0, [(RES_ICONS / "ui_quit.png", s12)]),
            (0, 1, [(RES_ICONS / "ui_resume.png", s12)]),
            (0, 2, [(RES_ICONS / "ui_restart.png", s12)]),
            (0, 3, [(RES_ICONS / "ui_reset.png", s12)]),
            (1, 0, [(RES_ICONS / "ui_save.png", s12)]),
            (1, 1, [(RES_ICONS / "ui_debug.png", s12)]),
            (1, 2, [(RES_ICONS / "ui_scene.png", s12)]),
            (1, 3, [(RES_ICONS / "ui_crew.png", s12)]),
            (2, 0, [(RES_ICONS / "ui_duel.png", s12)]),
            (2, 1, [(RES_ICONS / "ui_free_battle.png", s12)]),
            (2, 2, [(RES_ICONS / "ui_workshop.png", s12)]),
            (2, 3, [(RES_ICONS / "ui_resupply.png", s12)]),
            (3, 0, [(RES_ICONS / "ui_node_normal.png", s12)]),
            (3, 1, [(RES_ICONS / "ui_node_elite.png", s12)]),
            (3, 2, [(RES_ICONS / "ui_lock.png", s12)]),
            (3, 3, [(RES_ICONS / "ui_discard.png", s12)]),
        ],
    )

    # 7. Sheet 4x4 Settings & Dedicated 12x12 Attachment Row Icons (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_ui_settings"),
        4, 4,
        [
            (0, 0, [(RES_ICONS / "ui_audio.png", s12)]),
            (0, 1, [(RES_ICONS / "ui_sfx.png", s12)]),
            (0, 2, [(RES_ICONS / "ui_music.png", s12)]),
            (0, 3, [(RES_ICONS / "ui_ambient.png", s12)]),
            (1, 0, [(RES_ICONS / "ui_video.png", s12)]),
            (1, 1, [(RES_ICONS / "ui_window.png", s12)]),
            (1, 2, [(RES_ICONS / "ui_pixel_scale.png", s12)]),
            (1, 3, [(RES_ICONS / "ui_resolution.png", s12)]),
            (2, 0, [(RES_ICONS / "ui_aim.png", s12)]),
            (2, 1, [(RES_ICONS / "ui_check.png", s12)]),
            (2, 2, [(RES_ICONS / "att_armor_shell_12.png", s12)]),
            (2, 3, [(RES_ICONS / "att_spring_boots_12.png", s12)]),
            (3, 0, [(RES_ICONS / "att_first_aid_kit_12.png", s12)]),
            (3, 1, [(RES_ICONS / "att_sniper_scope_12.png", s12)]),
            (3, 2, [(RES_ICONS / "att_blast_fuse_12.png", s12)]),
            (3, 3, [(RES_ICONS / "att_personal_anchor_12.png", s12)]),
        ],
    )

    return total


def main() -> None:
    parser = argparse.ArgumentParser(description="Ingest AI pixel-art icon sheets into Unity.")
    parser.add_argument(
        "--sheets-dir",
        type=Path,
        default=DEFAULT_SHEETS_DIR,
        help="Directory with original 1024x1024 generated sheets (default: tools/ui/sheets/)",
    )
    parser.add_argument("--size-20", type=int, default=20, help="Target px for 20px tier (weapons/dice/20px gear)")
    parser.add_argument("--size-14", type=int, default=14, help="Target px for 14px tier (battle action/camera buttons)")
    parser.add_argument("--size-12", type=int, default=12, help="Target px for 12px tier (menus/settings/ops/row icons)")
    parser.add_argument("--size-10", type=int, default=10, help="Target px for 10px tier (rack pager arrows)")
    args = parser.parse_args()
    count = build_all(args.sheets_dir, args.size_20, args.size_14, args.size_12, args.size_10)
    print(f"Successfully ingested {count} AI pixel-art icons from {args.sheets_dir} "
          f"(tiers: {args.size_20}/{args.size_14}/{args.size_12}/{args.size_10}px).")


if __name__ == "__main__":
    main()
