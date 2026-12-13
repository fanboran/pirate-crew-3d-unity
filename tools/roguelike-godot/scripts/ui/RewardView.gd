class_name RewardView
extends VBoxContainer

# 战后结算（复活额度/急救备件/永久减员）+ 战利品三选一（含消耗复活额度重骰 & 单体直挂指派）+ 路线门 + 整备工坊

signal door_chosen(door: Dictionary)
signal workshop_done()
signal new_run_requested()
signal header_refresh_requested()

var _run: RunState
var _sfx: SfxSynth

var _summary_lbl: Label
var _stage_title: Label
var _cards_row: HBoxContainer
var _action_row: HBoxContainer
var _pending_attachment_reward: Dictionary = {}

func setup(run: RunState, sfx: SfxSynth) -> void:
	_run = run
	_sfx = sfx
	add_theme_constant_override("separation", 12)
	size_flags_horizontal = Control.SIZE_EXPAND_FILL
	size_flags_vertical = Control.SIZE_EXPAND_FILL

	var sum_panel := PanelContainer.new()
	sum_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL_DEEP, UiTheme.C_BORDER, 8, 2))
	add_child(sum_panel)
	_summary_lbl = Label.new()
	_summary_lbl.add_theme_color_override("font_color", UiTheme.C_INK)
	_summary_lbl.add_theme_font_size_override("font_size", 14)
	_summary_lbl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	sum_panel.add_child(_summary_lbl)

	var head_row := HBoxContainer.new()
	add_child(head_row)
	_stage_title = Label.new()
	_stage_title.add_theme_color_override("font_color", UiTheme.C_INK)
	_stage_title.add_theme_font_size_override("font_size", 17)
	_stage_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head_row.add_child(_stage_title)

	_action_row = HBoxContainer.new()
	_action_row.add_theme_constant_override("separation", 8)
	head_row.add_child(_action_row)

	var cards_panel := PanelContainer.new()
	cards_panel.size_flags_vertical = Control.SIZE_EXPAND_FILL
	cards_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL, UiTheme.C_BORDER, 8, 2))
	add_child(cards_panel)

	var center := CenterContainer.new()
	center.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	center.size_flags_vertical = Control.SIZE_EXPAND_FILL
	cards_panel.add_child(center)

	_cards_row = HBoxContainer.new()
	_cards_row.add_theme_constant_override("separation", 16)
	center.add_child(_cards_row)

func show_victory_rewards(summary: Dictionary) -> void:
	_pending_attachment_reward.clear()
	var lines: Array[String] = []
	lines.append("本关胜利！存活棋子已回满血，所有「每把限量」武器已恢复满弹药。")
	var rev_line := "本关阵亡 %d 名 | 消耗复活额度 %d（剩余 %d/%d）" % [
		int(summary["dead_count"]), int(summary["revived_count"]) - int(summary["medkit_saved"]),
		_run.revive_left, _run.max_revive
	]
	if int(summary["medkit_saved"]) > 0:
		rev_line += " | 急救备件免费救回 %d 名（已销毁）" % int(summary["medkit_saved"])
	lines.append(rev_line)
	if not summary["perm_lost_names"].is_empty():
		lines.append("警告：复活额度耗尽，%s 永久减员！其直挂物件（%s）已一并销毁。" % [
			"、".join(summary["perm_lost_names"]),
			"、".join(summary["destroyed_attachments"]) if not summary["destroyed_attachments"].is_empty() else "无"
		])
	if not summary["new_unlocks"].is_empty():
		lines.append("局外永久解锁新内容：%s！" % "、".join(summary["new_unlocks"]))
	_summary_lbl.text = "\n".join(lines)
	_render_loot_cards()

func _render_loot_cards() -> void:
	_clear(_cards_row)
	_clear(_action_row)
	_stage_title.text = "战利品三选一"

	var reroll_btn := Button.new()
	reroll_btn.text = "已重骰" if _run.reroll_used else "花费 1 点复活额度重骰"
	reroll_btn.disabled = (_run.reroll_used or _run.revive_left <= 0)
	UiTheme.style_button(reroll_btn, Color("#e8c882"), UiTheme.C_INK)
	reroll_btn.pressed.connect(func():
		if _run.reroll_rewards():
			if _sfx: _sfx.play("slide")
			header_refresh_requested.emit()
			_render_loot_cards()
	)
	_action_row.add_child(reroll_btn)

	for rw in _run.current_rewards:
		var card := _make_card(rw["icon"], rw["title"], rw["tag"], rw["desc"], "选择此项", UiTheme.C_RED)
		var captured: Dictionary = rw
		card.get_meta("btn").pressed.connect(func():
			if _sfx: _sfx.play("click")
			if captured["type"] == "attachment":
				_pending_attachment_reward = captured
				_render_unit_mount_picker()
			else:
				_run.apply_reward(captured, 0)
				header_refresh_requested.emit()
				_show_next_doors_or_victory()
		)
		_cards_row.add_child(card)

func _render_unit_mount_picker() -> void:
	_clear(_cards_row)
	_clear(_action_row)
	_stage_title.text = "选择要挂载【%s】的棋子（直接挂在单位本体，换位随人移动）" % _pending_attachment_reward["title"]
	for i in range(_run.units.size()):
		var u: Dictionary = _run.units[i]
		var full: bool = u["attachments"].size() >= RunState.MAX_ATTACHMENTS_PER_UNIT
		var att_names: Array[String] = []
		for a in u["attachments"]:
			att_names.append(a["name"])
		var desc := "当前直挂：%s" % ("、".join(att_names) if not att_names.is_empty() else "空")
		var card := _make_card("ui_pawn", "槽#%d · %s" % [i + 1, u["name"]], "已挂 %d/%d" % [u["attachments"].size(), RunState.MAX_ATTACHMENTS_PER_UNIT], desc, "槽位已满" if full else "挂在此棋子", UiTheme.C_BLUE)
		var btn: Button = card.get_meta("btn")
		btn.disabled = full
		var cap_i := i
		btn.pressed.connect(func():
			_run.apply_reward(_pending_attachment_reward, cap_i)
			if _sfx: _sfx.play("slide")
			header_refresh_requested.emit()
			_show_next_doors_or_victory()
		)
		_cards_row.add_child(card)

func _show_next_doors_or_victory() -> void:
	if _run.current_doors.is_empty():
		show_run_complete()
		return
	_clear(_cards_row)
	_clear(_action_row)
	_stage_title.text = "选择下一关路线门（第 %d 章）" % int(_run.current_doors[0]["chapter"])
	var themes := GameData.get_themes()
	for d in _run.current_doors:
		var th: Dictionary = themes[d["theme_id"]]
		var tag := "第 %d-%d 关 · %s" % [int(d["chapter"]), int(d["stage"]), th["name"]]
		var col := UiTheme.C_RED if d["encounter"] == "boss" else (UiTheme.C_GOLD if d["encounter"] == "elite" else (UiTheme.C_GREEN if d["encounter"] == "workshop" else UiTheme.C_BLUE))
		var card := _make_card(d["icon"], d["title"], tag, d["desc"], "进入此门 >>", col)
		var cap_d: Dictionary = d
		card.get_meta("btn").pressed.connect(func():
			if _sfx: _sfx.play("click")
			door_chosen.emit(cap_d)
		)
		_cards_row.add_child(card)

func show_workshop() -> void:
	_clear(_cards_row)
	_clear(_action_row)
	_summary_lbl.text = "整备工坊（非战斗节点）—— 挑选一项深度整备服务，随后直接进入下一关路线门。"
	_stage_title.text = "工坊整备（四选一）"

	# 1. 撬开一个焊死框
	var locked_frames := _run.frames.filter(func(f): return f["locked"])
	var c1 := _make_card("ui_lock", "撬开焊死框", "解除锁定" if not locked_frames.is_empty() else "当前无焊死框",
		("将【%s】转为自由可滑动框！" % locked_frames[0]["name"]) if not locked_frames.is_empty() else "所有覆盖框均已可自由滑动",
		"执行解锁", UiTheme.C_GOLD)
	c1.get_meta("btn").disabled = locked_frames.is_empty()
	c1.get_meta("btn").pressed.connect(func():
		_run.unlock_frame(int(locked_frames[0]["fid"]))
		if _sfx: _sfx.play("unlock")
		_finish_workshop()
	)
	_cards_row.add_child(c1)

	# 2. 武器构筑树免费进化
	var evos := _run._get_available_evolutions()
	var c2 := _make_card("ui_tree", "武器构筑树进化", "质变强化" if not evos.is_empty() else "已全部进化",
		("点亮【%s → %s】：%s" % [evos[0]["weapon_name"], evos[0]["node"]["name"], evos[0]["node"]["desc"]]) if not evos.is_empty() else "当前武器树已满",
		"立刻进化", UiTheme.C_RED)
	c2.get_meta("btn").disabled = evos.is_empty()
	c2.get_meta("btn").pressed.connect(func():
		_run.toggle_evolution(int(evos[0]["fid"]), evos[0]["node"]["id"], true)
		if _sfx: _sfx.play("unlock")
		_finish_workshop()
	)
	_cards_row.add_child(c2)

	# 3. 复活额度 +3 & 总数弹药 +2
	var c3 := _make_card("ui_heart", "备件大修", "复活 +3 · 补弹 +2",
		"恢复 3 点复活额度，并为所有总数限量武器补充 +2 发。", "领取补给", UiTheme.C_GREEN)
	c3.get_meta("btn").pressed.connect(func():
		_run.apply_reward({"type": "supply"}, 0)
		if _sfx: _sfx.play("click")
		_finish_workshop()
	)
	_cards_row.add_child(c3)

	# 4. 扩编 +1 棋子
	var can_add := _run.units.size() < RunState.MAX_UNITS
	var c4 := _make_card("ui_pawn", "扩编增援", "当前 %d/%d 人" % [_run.units.size(), RunState.MAX_UNITS],
		"向横排新增 1 名固定槽位棋子，扩大覆盖框组合上限。", "增援 +1", UiTheme.C_BLUE)
	c4.get_meta("btn").disabled = not can_add
	c4.get_meta("btn").pressed.connect(func():
		_run.add_unit()
		if _sfx: _sfx.play("slide")
		_finish_workshop()
	)
	_cards_row.add_child(c4)

func _finish_workshop() -> void:
	header_refresh_requested.emit()
	_run.generate_next_doors()
	_show_next_doors_or_victory()

func show_run_complete() -> void:
	_clear(_cards_row)
	_clear(_action_row)
	_summary_lbl.text = "全 3 章通关！累计胜场：%d | 击杀：%d | 连锁殉爆：%d | 消耗复活：%d" % [
		_run.run_stats["battles_won"], _run.run_stats["enemies_killed"],
		_run.run_stats["chain_explosions"], _run.run_stats["revives_spent"]
	]
	_stage_title.text = "恭喜通关《跳棋乱斗》完整肉鸽流程！"
	var btn := Button.new()
	btn.text = "带着新解锁池开启下一局 >>"
	UiTheme.style_button(btn, UiTheme.C_RED, Color.WHITE)
	btn.pressed.connect(func(): new_run_requested.emit())
	_cards_row.add_child(btn)

func show_defeat() -> void:
	_clear(_cards_row)
	_clear(_action_row)
	_summary_lbl.text = "全队覆灭，止步于第 %d 章 第 %d 关。已触发的局外解锁已永久保存！" % [_run.chapter, _run.stage]
	_stage_title.text = "本局结束"
	var btn := Button.new()
	btn.text = "重开一局"
	UiTheme.style_button(btn, UiTheme.C_RED, Color.WHITE)
	btn.pressed.connect(func(): new_run_requested.emit())
	_cards_row.add_child(btn)

func _make_card(icon_key: String, title: String, tag: String, desc: String, btn_text: String, btn_col: Color) -> PanelContainer:
	var p := PanelContainer.new()
	p.custom_minimum_size = Vector2(265, 240)
	p.add_theme_stylebox_override("panel", UiTheme.make_panel_style(Color("#fcf7eb"), UiTheme.C_BORDER, 8, 2))
	var vb := VBoxContainer.new()
	vb.add_theme_constant_override("separation", 8)
	p.add_child(vb)

	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 8)
	vb.add_child(top)
	top.add_child(UiTheme.make_icon_rect(icon_key, 28))
	var t_lbl := Label.new()
	t_lbl.text = title
	t_lbl.add_theme_color_override("font_color", UiTheme.C_INK)
	t_lbl.add_theme_font_size_override("font_size", 15)
	t_lbl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t_lbl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	top.add_child(t_lbl)

	var tag_lbl := Label.new()
	tag_lbl.text = "[%s]" % tag
	tag_lbl.add_theme_color_override("font_color", btn_col)
	tag_lbl.add_theme_font_size_override("font_size", 12)
	vb.add_child(tag_lbl)

	var d_lbl := Label.new()
	d_lbl.text = desc
	d_lbl.add_theme_color_override("font_color", UiTheme.C_MUTED)
	d_lbl.add_theme_font_size_override("font_size", 12)
	d_lbl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	d_lbl.size_flags_vertical = Control.SIZE_EXPAND_FILL
	vb.add_child(d_lbl)

	var btn := Button.new()
	btn.text = btn_text
	UiTheme.style_button(btn, btn_col, Color.WHITE)
	vb.add_child(btn)
	p.set_meta("btn", btn)
	return p

func _clear(n: Node) -> void:
	for c in n.get_children():
		c.queue_free()
