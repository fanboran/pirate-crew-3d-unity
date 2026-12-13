extends Control

# 《跳棋乱斗》肉鸽实机主控制器（统一编排顶栏状态、编成盘、3D 战斗、路线门、工坊与弹窗）
# 支持命令行参数 --capture-dir=<dir> 自动逐屏渲染并导出实机截图供视觉验收！

var _run: RunState
var _sfx: SfxSynth

var _stage_lbl: Label
var _revive_pips: HBoxContainer
var _revive_num: Label
var _btn_toggle: Button

var _loadout_view: LoadoutView
var _battle_view: BattleArena3D
var _reward_view: RewardView
var _modals: Modals

var _phase: String = "loadout"

func _ready() -> void:
	randomize()
	_run = RunState.new()
	_run.start_new_run()

	_sfx = SfxSynth.new()
	add_child(_sfx)

	_build_root_ui()
	_switch_phase("loadout")

	# 检查是否处于自动截屏验收模式
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--capture-dir="):
			var out_dir := arg.trim_prefix("--capture-dir=")
			_run_capture_sequence(out_dir)
			return

func _build_root_ui() -> void:
	var bg := ColorRect.new()
	bg.set_anchors_preset(Control.PRESET_FULL_RECT)
	bg.color = UiTheme.C_DESK
	add_child(bg)

	var margin := MarginContainer.new()
	margin.set_anchors_preset(Control.PRESET_FULL_RECT)
	margin.add_theme_constant_override("margin_left", 14)
	margin.add_theme_constant_override("margin_right", 14)
	margin.add_theme_constant_override("margin_top", 12)
	margin.add_theme_constant_override("margin_bottom", 12)
	add_child(margin)

	var root_vb := VBoxContainer.new()
	root_vb.add_theme_constant_override("separation", 10)
	margin.add_child(root_vb)

	# 顶部常驻状态栏
	var top_panel := PanelContainer.new()
	top_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL, UiTheme.C_BORDER, 8, 2))
	root_vb.add_child(top_panel)

	var top_hb := HBoxContainer.new()
	top_hb.add_theme_constant_override("separation", 14)
	top_panel.add_child(top_hb)

	top_hb.add_child(UiTheme.make_icon_rect("ui_pawn", 30))

	var brand_vb := VBoxContainer.new()
	brand_vb.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	top_hb.add_child(brand_vb)
	var b_title := Label.new()
	b_title.text = "跳棋乱斗 · 肉鸽核心玩法实机"
	b_title.add_theme_color_override("font_color", UiTheme.C_INK)
	b_title.add_theme_font_size_override("font_size", 16)
	brand_vb.add_child(b_title)

	_stage_lbl = Label.new()
	_stage_lbl.add_theme_color_override("font_color", UiTheme.C_MUTED)
	_stage_lbl.add_theme_font_size_override("font_size", 12)
	brand_vb.add_child(_stage_lbl)

	# 复活额度槽（清晰可数备件格）
	var rev_panel := PanelContainer.new()
	rev_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL_DEEP, UiTheme.C_BORDER, 6, 2))
	top_hb.add_child(rev_panel)
	var rev_hb := HBoxContainer.new()
	rev_hb.add_theme_constant_override("separation", 6)
	rev_panel.add_child(rev_hb)
	rev_hb.add_child(UiTheme.make_icon_rect("ui_heart", 18))
	var rev_t := Label.new()
	rev_t.text = "复活额度"
	rev_t.add_theme_color_override("font_color", UiTheme.C_MUTED)
	rev_t.add_theme_font_size_override("font_size", 12)
	rev_hb.add_child(rev_t)
	_revive_pips = HBoxContainer.new()
	_revive_pips.add_theme_constant_override("separation", 3)
	rev_hb.add_child(_revive_pips)
	_revive_num = Label.new()
	_revive_num.add_theme_color_override("font_color", UiTheme.C_INK)
	_revive_num.add_theme_font_size_override("font_size", 13)
	rev_hb.add_child(_revive_num)

	# 顶部操作钮
	_btn_toggle = Button.new()
	_btn_toggle.text = "进入战斗"
	UiTheme.style_button(_btn_toggle, UiTheme.C_RED, Color.WHITE)
	_btn_toggle.pressed.connect(func():
		if _phase == "loadout":
			_enter_battle()
		else:
			_switch_phase("loadout")
	)
	top_hb.add_child(_btn_toggle)

	var btn_codex := Button.new()
	btn_codex.text = "解锁池"
	UiTheme.style_button(btn_codex)
	btn_codex.pressed.connect(func(): _modals.open_codex(_run))
	top_hb.add_child(btn_codex)

	var btn_reset := Button.new()
	btn_reset.text = "重开一局"
	UiTheme.style_button(btn_reset, Color("#e8dac0"))
	btn_reset.pressed.connect(func():
		_run.start_new_run()
		_switch_phase("loadout")
	)
	top_hb.add_child(btn_reset)

	# 主内容容器
	var content_holder := Control.new()
	content_holder.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	content_holder.size_flags_vertical = Control.SIZE_EXPAND_FILL
	root_vb.add_child(content_holder)

	_loadout_view = LoadoutView.new()
	_loadout_view.set_anchors_preset(Control.PRESET_FULL_RECT)
	_loadout_view.setup(_run, _sfx)
	_loadout_view.open_tree_requested.connect(func(frame): _modals.open_weapon_tree(_run, frame, true))
	_loadout_view.start_battle_requested.connect(_enter_battle)
	content_holder.add_child(_loadout_view)

	_battle_view = BattleArena3D.new()
	_battle_view.set_anchors_preset(Control.PRESET_FULL_RECT)
	_battle_view.setup(_run, _sfx)
	_battle_view.battle_won.connect(_on_battle_won)
	_battle_view.battle_lost.connect(_on_battle_lost)
	_battle_view.back_to_loadout_requested.connect(func(): _switch_phase("loadout"))
	content_holder.add_child(_battle_view)

	_reward_view = RewardView.new()
	_reward_view.set_anchors_preset(Control.PRESET_FULL_RECT)
	_reward_view.setup(_run, _sfx)
	_reward_view.door_chosen.connect(_on_door_chosen)
	_reward_view.new_run_requested.connect(func():
		_run.start_new_run()
		_switch_phase("loadout")
	)
	_reward_view.header_refresh_requested.connect(_refresh_header)
	content_holder.add_child(_reward_view)

	_modals = Modals.new()
	_modals.setup(_sfx)
	_modals.evolution_changed.connect(func(): _loadout_view.refresh())
	add_child(_modals)

func _refresh_header() -> void:
	var th: Dictionary = GameData.get_themes()[_run.theme_id]
	var enc := " · BOSS战" if _run.encounter_type == "boss" else (" · 精英战" if _run.encounter_type == "elite" else (" · 整备工坊" if _run.encounter_type == "workshop" else ""))
	_stage_lbl.text = "第 %d 章 · 第 %d 关 · %s%s" % [_run.chapter, _run.stage, th["name"], enc]

	for c in _revive_pips.get_children():
		c.queue_free()
	for i in range(_run.max_revive):
		var pip := ColorRect.new()
		pip.custom_minimum_size = Vector2(9, 14)
		pip.color = (UiTheme.C_RED if _run.revive_left > 2 else Color("#8f241c")) if i < _run.revive_left else Color("#b5aa97")
		_revive_pips.add_child(pip)
	_revive_num.text = "%d/%d" % [_run.revive_left, _run.max_revive]

func _switch_phase(p: String) -> void:
	_phase = p
	_loadout_view.visible = (p == "loadout")
	_battle_view.visible = (p == "battle")
	_reward_view.visible = (p == "reward")
	_btn_toggle.visible = (p == "loadout" or p == "battle")
	_btn_toggle.text = "进入战斗" if p == "loadout" else "回编成盘"
	_refresh_header()
	if p == "loadout":
		_loadout_view.refresh()

func _enter_battle() -> void:
	if _run.units.is_empty():
		return
	_switch_phase("battle")
	_battle_view.start_battle()

func _on_battle_won(dead_uids: Array) -> void:
	var summary := _run.settle_battle_victory(dead_uids)
	_switch_phase("reward")
	_reward_view.show_victory_rewards(summary)

func _on_battle_lost() -> void:
	_switch_phase("reward")
	_reward_view.show_defeat()

func _on_door_chosen(door: Dictionary) -> void:
	_run.enter_door(door)
	if _run.encounter_type == "workshop":
		_switch_phase("reward")
		_reward_view.show_workshop()
	else:
		_switch_phase("loadout")

# 自动化视觉验收截图序列（仅在传 --capture-dir 时运行）
func _run_capture_sequence(out_dir: String) -> void:
	DirAccess.make_dir_recursive_absolute(out_dir)
	await _wait_frames(8)
	_save_shot(out_dir.path_join("01_loadout_4units.png"))

	# 测试点亮 1 个构筑树质变并扩编到 5 棋子（检验固定槽宽永不拉伸！）
	_run.add_unit()
	_run.toggle_evolution(int(_run.frames[0]["fid"]), "cherry_point", true)
	_loadout_view.refresh()
	await _wait_frames(8)
	_save_shot(out_dir.path_join("02_loadout_5units_fixed_width.png"))

	# 打开 3D 战斗大地图并触发一次预览 + 爆炸演出
	_enter_battle()
	await _wait_frames(8)
	_battle_view._hover_valid = true
	_battle_view._hover_world = _battle_view._enemy_units[0]["pos"]
	_battle_view._rebuild_preview_3d()
	await _wait_frames(5)
	_save_shot(out_dir.path_join("03_battle_3d_preview.png"))

	# 演示战后三选一与路线门界面
	var sum := _run.settle_battle_victory([_run.units[0]["uid"]])
	_switch_phase("reward")
	_reward_view.show_victory_rewards(sum)
	await _wait_frames(6)
	_save_shot(out_dir.path_join("04_reward_loot.png"))

	_reward_view._show_next_doors_or_victory()
	await _wait_frames(6)
	_save_shot(out_dir.path_join("05_route_doors.png"))

	print("CAPTURE_SEQUENCE_DONE:" + out_dir)
	get_tree().quit(0)

func _wait_frames(n: int) -> void:
	for _i in range(n):
		await get_tree().process_frame

func _save_shot(path: String) -> void:
	var img := get_viewport().get_texture().get_image()
	img.save_png(path)
