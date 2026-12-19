#!/usr/bin/env python3
"""Ingest all 90 Nano Banana 3 AI-generated pixel-art icons into Unity assets.

Usage:
    python3 tools/ui/build_ui_icons.py --sheets-dir <dir-containing-generated-sheets>

All 90 icons come exclusively from Nano Banana 3 sheets (zero code-drawn icons).
Existing Unity .meta GUIDs and spriteIDs are preserved verbatim.
"""
import argparse
from pathlib import Path
from PIL import Image
import icon_pipeline as pipe

REPO = Path(__file__).resolve().parents[2]
UNITY = REPO / "checkers-brawl"
RES_UI = UNITY / "Assets/Resources/UI"
RES_ICONS = RES_UI / "Icons"
OP_ICONS = UNITY / "Assets/Art/Sprites/UI/OperationIcons"


def find_sheet(sheets_dir: Path, prefix: str) -> Path:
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


def build_all(sheets_dir: Path) -> int:
    total = 0

    # 1. Pilot gameplay anchor sheet (2x2 = 4 icons: Bomb, Coins, Armor Shield, Spring Boots)
    total += ingest_grid(
        find_sheet(sheets_dir, "pilot_gameplay_icons"),
        2, 2,
        [
            (0, 0, [(RES_UI / "wpn_cannonball.png", 20)]),
            (0, 1, [(RES_UI / "wpn_piecesofeight.png", 20)]),
            (1, 0, [(RES_ICONS / "att_armor_shell.png", 20)]),
            (1, 1, [(RES_ICONS / "att_spring_boots.png", 20)]),
        ],
    )

    # 2. Pilot UI anchor sheet (2x2 = 4 icons: Battle, Settings, Jump, End Turn)
    total += ingest_grid(
        find_sheet(sheets_dir, "pilot_ui_icons"),
        2, 2,
        [
            (0, 0, [(RES_ICONS / "ui_battle.png", 12)]),
            (0, 1, [(RES_ICONS / "ui_settings.png", 12)]),
            (1, 0, [(RES_ICONS / "cmd_jump.png", 14)]),
            (1, 1, [(RES_ICONS / "cmd_end_turn.png", 14)]),
        ],
    )

    # 3. Sheet 4x4 Dice & Gear (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_dice_gear"),
        4, 4,
        [
            (0, 0, [(RES_ICONS / "die_d4.png", 20)]),
            (0, 1, [(RES_ICONS / "die_d6.png", 20)]),
            (0, 2, [(RES_ICONS / "die_d8.png", 20)]),
            (0, 3, [(RES_ICONS / "die_d10.png", 20)]),
            (1, 0, [(RES_ICONS / "die_d12.png", 20)]),
            (1, 1, [(RES_ICONS / "die_d20.png", 20)]),
            (1, 2, [(RES_ICONS / "die_percentile.png", 20)]),
            (1, 3, [(RES_ICONS / "rl_gambler_dice.png", 20), (RES_ICONS / "rl_gambler_dice_12.png", 12)]),
            (2, 0, [(RES_ICONS / "rl_double_roll_12.png", 12)]),
            (2, 1, [(RES_ICONS / "rl_loaded_dice_12.png", 12)]),
            (2, 2, [(RES_ICONS / "att_first_aid_kit.png", 20)]),
            (2, 3, [(RES_ICONS / "att_sniper_scope.png", 20)]),
            (3, 0, [(RES_ICONS / "att_blast_fuse.png", 20)]),
            (3, 1, [(RES_ICONS / "att_personal_anchor.png", 20)]),
            (3, 2, [(RES_ICONS / "rl_battery_panel.png", 20)]),
            (3, 3, [(RES_ICONS / "ui_trophy.png", 12)]),
        ],
    )

    # 4. Sheet 4x4 Weapons + Boss Crown (all 15 remaining weapons unified + crown/boss node)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_weapons_16"),
        4, 4,
        [
            (0, 0, [(RES_UI / "wpn_cherrybomb.png", 20)]),
            (0, 1, [(RES_UI / "wpn_dynamite.png", 20)]),
            (0, 2, [(RES_UI / "wpn_boulder.png", 20)]),
            (0, 3, [(RES_UI / "wpn_banana.png", 20)]),
            (1, 0, [(RES_UI / "wpn_mine.png", 20)]),
            (1, 1, [(RES_UI / "wpn_parachutebomb.png", 20)]),
            (1, 2, [(RES_UI / "wpn_rumbottle.png", 20)]),
            (1, 3, [(RES_UI / "wpn_gunpowderbarrel.png", 20)]),
            (2, 0, [(RES_UI / "wpn_woodencrate.png", 20)]),
            (2, 1, [(RES_UI / "wpn_anchor.png", 20)]),
            (2, 2, [(RES_UI / "wpn_seagull.png", 20)]),
            (2, 3, [(RES_UI / "wpn_tidalwave.png", 20)]),
            (3, 0, [(RES_UI / "wpn_voodoodoll.png", 20)]),
            (3, 1, [(RES_UI / "wpn_cannon.png", 20)]),
            (3, 2, [(RES_UI / "wpn_sweepingflame.png", 20)]),
            (3, 3, [(RES_ICONS / "ui_node_boss.png", 12), (RES_ICONS / "ui_crown.png", 12)]),
        ],
    )

    # 5. Sheet 4x4 Battle Operation Readouts & Command Icons (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_ops_cmds"),
        4, 4,
        [
            (0, 0, [(OP_ICONS / "op_power.png", 12)]),
            (0, 1, [(OP_ICONS / "op_distance.png", 12)]),
            (0, 2, [(OP_ICONS / "op_angle.png", 12)]),
            (0, 3, [(OP_ICONS / "op_height.png", 12)]),
            (1, 0, [(OP_ICONS / "op_yaw.png", 12)]),
            (1, 1, [(OP_ICONS / "op_status_ok.png", 12)]),
            (1, 2, [(OP_ICONS / "op_status_blocked.png", 12)]),
            (1, 3, [(OP_ICONS / "op_status_clamped.png", 12)]),
            (2, 0, [(OP_ICONS / "op_status_water.png", 12)]),
            (2, 1, [(RES_ICONS / "cmd_center.png", 14)]),
            (2, 2, [(RES_ICONS / "cmd_overview.png", 14)]),
            (2, 3, [(RES_ICONS / "cmd_confirm.png", 12)]),
            (3, 0, [(RES_ICONS / "cmd_cancel.png", 12)]),
            (3, 1, [(RES_ICONS / "cmd_prev.png", 10)]),
            (3, 2, [(RES_ICONS / "cmd_next.png", 10)]),
            (3, 3, [(RES_ICONS / "ui_back.png", 12)]),
        ],
    )

    # 6. Sheet 4x4 Menu, Navigation, Crew & Route Icons (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_ui_menus"),
        4, 4,
        [
            (0, 0, [(RES_ICONS / "ui_quit.png", 12)]),
            (0, 1, [(RES_ICONS / "ui_resume.png", 12)]),
            (0, 2, [(RES_ICONS / "ui_restart.png", 12)]),
            (0, 3, [(RES_ICONS / "ui_reset.png", 12)]),
            (1, 0, [(RES_ICONS / "ui_save.png", 12)]),
            (1, 1, [(RES_ICONS / "ui_debug.png", 12)]),
            (1, 2, [(RES_ICONS / "ui_scene.png", 12)]),
            (1, 3, [(RES_ICONS / "ui_crew.png", 12)]),
            (2, 0, [(RES_ICONS / "ui_duel.png", 12)]),
            (2, 1, [(RES_ICONS / "ui_free_battle.png", 12)]),
            (2, 2, [(RES_ICONS / "ui_workshop.png", 12)]),
            (2, 3, [(RES_ICONS / "ui_resupply.png", 12)]),
            (3, 0, [(RES_ICONS / "ui_node_normal.png", 12)]),
            (3, 1, [(RES_ICONS / "ui_node_elite.png", 12)]),
            (3, 2, [(RES_ICONS / "ui_lock.png", 12)]),
            (3, 3, [(RES_ICONS / "ui_discard.png", 12)]),
        ],
    )

    # 7. Sheet 4x4 Settings & Dedicated 12x12 Attachment Row Icons (16 icons)
    total += ingest_grid(
        find_sheet(sheets_dir, "sheet_4x4_ui_settings"),
        4, 4,
        [
            (0, 0, [(RES_ICONS / "ui_audio.png", 12)]),
            (0, 1, [(RES_ICONS / "ui_sfx.png", 12)]),
            (0, 2, [(RES_ICONS / "ui_music.png", 12)]),
            (0, 3, [(RES_ICONS / "ui_ambient.png", 12)]),
            (1, 0, [(RES_ICONS / "ui_video.png", 12)]),
            (1, 1, [(RES_ICONS / "ui_window.png", 12)]),
            (1, 2, [(RES_ICONS / "ui_pixel_scale.png", 12)]),
            (1, 3, [(RES_ICONS / "ui_resolution.png", 12)]),
            (2, 0, [(RES_ICONS / "ui_aim.png", 12)]),
            (2, 1, [(RES_ICONS / "ui_check.png", 12)]),
            (2, 2, [(RES_ICONS / "att_armor_shell_12.png", 12)]),
            (2, 3, [(RES_ICONS / "att_spring_boots_12.png", 12)]),
            (3, 0, [(RES_ICONS / "att_first_aid_kit_12.png", 12)]),
            (3, 1, [(RES_ICONS / "att_sniper_scope_12.png", 12)]),
            (3, 2, [(RES_ICONS / "att_blast_fuse_12.png", 12)]),
            (3, 3, [(RES_ICONS / "att_personal_anchor_12.png", 12)]),
        ],
    )

    return total


def main() -> None:
    parser = argparse.ArgumentParser(description="Ingest AI pixel-art icon sheets into Unity.")
    parser.add_argument("--sheets-dir", type=Path, required=True, help="Directory with generated sheets")
    args = parser.parse_args()
    count = build_all(args.sheets_dir)
    print(f"Successfully ingested {count} AI pixel-art icons with GUID-preserving Unity Sprite .meta files.")


if __name__ == "__main__":
    main()
