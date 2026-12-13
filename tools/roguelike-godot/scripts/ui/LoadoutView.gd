class_name LoadoutView
extends VBoxContainer

# 固定等宽横排 3D 棋子编成盘 + 首尾循环覆盖框 + 单体物件直挂棋子本体
# 绝不做动态宽度：无论 3 名还是 6 名棋子，每槽恒定 SLOT_W = 166px、SLOT_GAP = 12px，居中排布！

signal open_tree_requested(frame: Dictionary)
signal start_battle_requested()

const SLOT_W := 166.0
const SLOT_GAP := 12.0
const TRACK_H := 32.0
const TRACK_GAP := 4.0
const STAGE_H := 196.0

var _run: RunState
var _sfx: SfxSynth
var _swap_idx: int = -1
var _inspect_idx: int = 0

var _board_center: CenterContainer
var _board_column: VBoxContainer
var _frames_area: Control
var _pawn_stage_wrap: Control
var _pawn_viewport: SubViewport
var _pawn_world: Node3D
var _pawn_cam: Camera3D
var _pawn_visuals: Array[PawnVisual3D] = []
var _units_overlay: Control
var _inspector_box: HBoxContainer
var _status_hint: Label

func setup(run: RunState, sfx: SfxSynth) -> void:
	_run = run
	_sfx = sfx
	add_theme_constant_override("separation", 8)
	size_flags_horizontal = Control.SIZE_EXPAND_FILL
	size_flags_vertical = Control.SIZE_EXPAND_FILL

	# 顶部操作提示与沙盒快捷验证区
	var head := HBoxContainer.new()
	head.add_theme_constant_override("separation", 10)
	add_child(head)

	var title_box := VBoxContainer.new()
	title_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(title_box)

	var h_lbl := Label.new()
	h_lbl.text = "小队横排编成（固定槽宽 · 首尾循环覆盖框 · 单体物件直挂棋子）"
	h_lbl.add_theme_color_override("font_color", UiTheme.C_INK)
	h_lbl.add_theme_font_size_override("font_size", 16)
	title_box.add_child(h_lbl)

	_status_hint = Label.new()
	_status_hint.text = "◀/▶ 循环滑动自由框；点两名棋子换位（单体物件随棋子走，焊死框留在原槽）；点「进化」试玩使用方式质变。"
	_status_hint.add_theme_color_override("font_color", UiTheme.C_MUTED)
	_status_hint.add_theme_font_size_override("font_size", 12)
	title_box.add_child(_status_hint)

	# 快捷工具条（方便策划直接测试 6 人扩编/新框/极限复活）
	var btn_add_u := Button.new()
	btn_add_u.text = "+1 棋子"
	UiTheme.style_button(btn_add_u)
	btn_add_u.pressed.connect(func():
		if _run.add_unit():
			if _sfx: _sfx.play("slide")
			refresh()
	)
	head.add_child(btn_add_u)

	var btn_add_att := Button.new()
	btn_add_att.text = "+单体物件"
	UiTheme.style_button(btn_add_att)
	btn_add_att.pressed.connect(func():
		var pool := GameData.get_unit_attachments()
		var pick: Dictionary = pool.pick_random()
		var target := clampi(_inspect_idx, 0, maxi(0, _run.units.size() - 1))
		if _run.attach_to_unit(target, _run.create_attachment_instance(pick["att_id"])):
			if _sfx: _sfx.play("click")
			refresh()
	)
	head.add_child(btn_add_att)

	var btn_go := Button.new()
	btn_go.text = "开战 >>"
	UiTheme.style_button(btn_go, UiTheme.C_RED, Color.WHITE)
	btn_go.pressed.connect(func(): start_battle_requested.emit())
	head.add_child(btn_go)

	# 中央主编成盘面（暖沙盘容器 + 居中固定宽度列）
	var board_panel := PanelContainer.new()
	board_panel.size_flags_vertical = Control.SIZE_EXPAND_FILL
	board_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL_DEEP, UiTheme.C_BORDER, 8, 2))
	add_child(board_panel)

	var board_scroll := ScrollContainer.new()
	board_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	board_scroll.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	board_panel.add_child(board_scroll)

	_board_center = CenterContainer.new()
	_board_center.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_board_center.size_flags_vertical = Control.SIZE_EXPAND_FILL
	board_scroll.add_child(_board_center)

	_board_column = VBoxContainer.new()
	_board_column.add_theme_constant_override("separation", 6)
	_board_center.add_child(_board_column)

	# 首尾循环标识条
	var wrap_bar := HBoxContainer.new()
	_board_column.add_child(wrap_bar)
	var wl := Label.new()
	wl.text = "↺ 队首 ←—— 首尾循环相连 ——→ 队尾 ↻"
	wl.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	wl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	wl.add_theme_color_override("font_color", Color("#75624a"))
	wl.add_theme_font_size_override("font_size", 11)
	wrap_bar.add_child(wl)

	# 多格/全队覆盖框精确坐标区（严守固定列宽）
	_frames_area = Control.new()
	_board_column.add_child(_frames_area)

	# 3D 实时渲染棋子排 + 固定槽位单体直挂叠加层
	_pawn_stage_wrap = Control.new()
	_pawn_stage_wrap.custom_minimum_size = Vector2(700, STAGE_H)
	_board_column.add_child(_pawn_stage_wrap)

	_build_3d_lineup_viewport()

	_units_overlay = Control.new()
	_units_overlay.set_anchors_preset(Control.PRESET_FULL_RECT)
	_pawn_stage_wrap.add_child(_units_overlay)

	# 底部选中棋子的实时生效武器与协同条
	var insp_panel := PanelContainer.new()
	insp_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL, UiTheme.C_BORDER, 6, 2))
	add_child(insp_panel)

	_inspector_box = HBoxContainer.new()
	_inspector_box.add_theme_constant_override("separation", 8)
	insp_panel.add_child(_inspector_box)

func _build_3d_lineup_viewport() -> void:
	var svc := SubViewportContainer.new()
	svc.set_anchors_preset(Control.PRESET_FULL_RECT)
	svc.stretch = true
	svc.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_pawn_stage_wrap.add_child(svc)

	_pawn_viewport = SubViewport.new()
	_pawn_viewport.own_world_3d = true
	_pawn_viewport.transparent_bg = true
	_pawn_viewport.msaa_3d = Viewport.MSAA_2X
	svc.add_child(_pawn_viewport)

	var env := WorldEnvironment.new()
	var e := Environment.new()
	e.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	e.ambient_light_color = Color("#fff5e6")
	e.ambient_light_energy = 0.85
	env.environment = e
	_pawn_viewport.add_child(env)

	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-42, 32, 0)
	sun.light_energy = 1.15
	sun.shadow_enabled = true
	_pawn_viewport.add_child(sun)

	_pawn_cam = Camera3D.new()
	_pawn_cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	_pawn_cam.look_at_from_position(Vector3(0.0, 2.25, 8.0), Vector3(0.0, 0.72, 0.0), Vector3.UP)
	_pawn_viewport.add_child(_pawn_cam)

	_pawn_world = Node3D.new()
	_pawn_viewport.add_child(_pawn_world)

func refresh() -> void:
	var count := _run.units.size()
	if count == 0:
		return
	_inspect_idx = clampi(_inspect_idx, 0, count - 1)

	# 严格固定总宽度：count * SLOT_W + (count - 1) * SLOT_GAP，永不动态拉宽拉扁！
	var total_w := count * SLOT_W + maxf(0, count - 1) * SLOT_GAP
	_board_column.custom_minimum_size = Vector2(total_w, 0)

	# 1. 重绘顶部多格/全队覆盖框轨道
	for c in _frames_area.get_children():
		c.queue_free()
	var track_count := _run.frames.size()
	_frames_area.custom_minimum_size = Vector2(total_w, maxf(TRACK_H, track_count * (TRACK_H + TRACK_GAP)))

	for row_idx in range(track_count):
		var frame: Dictionary = _run.frames[row_idx]
		var y := row_idx * (TRACK_H + TRACK_GAP)
		var covered := _run.get_covered_indices(frame)
		var segments := _split_contiguous(covered, count)
		var is_wrapped := segments.size() > 1

		# 发生首尾回绕时，永远把主标题与按钮放在较长的那一段上，绝不挤成一团！
		var primary_seg := 0
		if is_wrapped and int(segments[1]["len"]) >= int(segments[0]["len"]):
			primary_seg = 1

		for seg_i in range(segments.size()):
			var seg: Dictionary = segments[seg_i]
			var x0 := float(seg["start"]) * (SLOT_W + SLOT_GAP)
			var w := float(seg["len"]) * SLOT_W + float(seg["len"] - 1) * SLOT_GAP
			var wrap_side := "none"
			if is_wrapped:
				wrap_side = "left_part" if seg_i == 0 else "right_part"

			var pill := PanelContainer.new()
			pill.position = Vector2(x0, y)
			pill.size = Vector2(w, TRACK_H)
			var style := UiTheme.make_frame_pill_style(frame["color"], frame["locked"], wrap_side)
			style.content_margin_top = 3
			style.content_margin_bottom = 3
			pill.add_theme_stylebox_override("panel", style)
			_frames_area.add_child(pill)

			var hb := HBoxContainer.new()
			hb.add_theme_constant_override("separation", 5)
			pill.add_child(hb)

			if seg_i == primary_seg:
				if frame["locked"]:
					hb.add_child(UiTheme.make_icon_rect("ui_lock", 15))
				hb.add_child(UiTheme.make_icon_rect(frame["icon"], 16))

				var lbl := Label.new()
				lbl.text = frame["name"] + (" ↻" if is_wrapped else "")
				lbl.add_theme_color_override("font_color", Color.WHITE)
				lbl.add_theme_font_size_override("font_size", 12)
				lbl.clip_text = true
				lbl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
				hb.add_child(lbl)

				if frame["kind"] == "weapon":
					var ammo_lbl := Label.new()
					if frame["ammo_type"] == GameData.AMMO_INFINITE:
						ammo_lbl.text = "∞"
					elif frame["ammo_type"] == GameData.AMMO_PER_BATTLE:
						ammo_lbl.text = "每关%d" % int(frame["ammo"])
					else:
						ammo_lbl.text = "剩%d毁" % int(frame["ammo"])
					ammo_lbl.add_theme_color_override("font_color", Color("#fff2b2"))
					ammo_lbl.add_theme_font_size_override("font_size", 11)
					hb.add_child(ammo_lbl)

				if not frame["evolutions"].is_empty():
					var evo_lbl := Label.new()
					evo_lbl.text = "质变×%d" % frame["evolutions"].size()
					evo_lbl.add_theme_color_override("font_color", Color("#a8ff9e"))
					evo_lbl.add_theme_font_size_override("font_size", 11)
					hb.add_child(evo_lbl)

				if not frame["locked"] and frame["scope"] != "team" and int(frame["width"]) < count:
					var bl := Button.new()
					bl.text = "◀"
					bl.custom_minimum_size = Vector2(22, 20)
					UiTheme.style_button(bl, Color(0, 0, 0, 0.35), Color.WHITE)
					bl.pressed.connect(func():
						_run.slide_frame(int(frame["fid"]), -1)
						if _sfx: _sfx.play("slide")
						refresh()
					)
					var br := Button.new()
					br.text = "▶"
					br.custom_minimum_size = Vector2(22, 20)
					UiTheme.style_button(br, Color(0, 0, 0, 0.35), Color.WHITE)
					br.pressed.connect(func():
						_run.slide_frame(int(frame["fid"]), 1)
						if _sfx: _sfx.play("slide")
						refresh()
					)
					hb.add_child(bl)
					hb.add_child(br)

				if frame["kind"] == "weapon":
					var bt := Button.new()
					bt.text = "进化"
					bt.custom_minimum_size = Vector2(36, 20)
					UiTheme.style_button(bt, Color("#f2c144"), UiTheme.C_INK)
					bt.pressed.connect(func():
						if _sfx: _sfx.play("click")
						open_tree_requested.emit(frame)
					)
					hb.add_child(bt)
			else:
				hb.add_child(UiTheme.make_icon_rect(frame["icon"], 15))
				var wrap_lbl := Label.new()
				wrap_lbl.text = ("↺ " if seg_i == 0 else "↻ ") + frame["name"]
				wrap_lbl.add_theme_color_override("font_color", Color(1, 1, 1, 0.94))
				wrap_lbl.add_theme_font_size_override("font_size", 11)
				wrap_lbl.clip_text = true
				wrap_lbl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
				hb.add_child(wrap_lbl)

	# 2. 重绘 3D 固定间距棋子排与底座（与下方卡片 1:1 严格对齐！）
	_pawn_stage_wrap.custom_minimum_size = Vector2(total_w, STAGE_H)
	_rebuild_3d_pawns(count, total_w)

	# 3. 重绘固定宽度棋子槽位卡片 + 直接挂载在单位身上的单体物件！
	for c in _units_overlay.get_children():
		c.queue_free()

	for idx in range(count):
		var u: Dictionary = _run.units[idx]
		var x0 := float(idx) * (SLOT_W + SLOT_GAP)
		var slot_btn := PanelContainer.new()
		slot_btn.position = Vector2(x0, 0)
		slot_btn.size = Vector2(SLOT_W, STAGE_H)
		var is_swap := (_swap_idx == idx)
		var is_insp := (_inspect_idx == idx)
		var border_col := UiTheme.C_BLUE if is_swap else (UiTheme.C_RED if is_insp else UiTheme.C_BORDER)
		var bg_col := Color(0.95, 0.92, 0.85, 0.28) if not is_swap else Color(0.75, 0.88, 1.0, 0.36)
		slot_btn.add_theme_stylebox_override("panel", UiTheme.make_panel_style(bg_col, border_col, 8, 3 if (is_swap or is_insp) else 2))
		_units_overlay.add_child(slot_btn)

		var vb := VBoxContainer.new()
		vb.add_theme_constant_override("separation", 3)
		slot_btn.add_child(vb)

		var top_row := HBoxContainer.new()
		vb.add_child(top_row)
		var id_lbl := Label.new()
		id_lbl.text = "#%d %s" % [idx + 1, u["name"]]
		id_lbl.add_theme_color_override("font_color", UiTheme.C_INK)
		id_lbl.add_theme_font_size_override("font_size", 13)
		id_lbl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		top_row.add_child(id_lbl)

		var hp_lbl := Label.new()
		hp_lbl.text = "HP %d" % _run.get_unit_max_hp(idx)
		hp_lbl.add_theme_color_override("font_color", UiTheme.C_GREEN)
		hp_lbl.add_theme_font_size_override("font_size", 12)
		top_row.add_child(hp_lbl)

		# 中间留空让 3D 棋子清晰展示
		var spacer := Control.new()
		spacer.custom_minimum_size = Vector2(0, 82)
		spacer.mouse_filter = Control.MOUSE_FILTER_PASS
		vb.add_child(spacer)

		# 直接挂载在棋子本体上的「单单位物件槽」
		var att_bar := HBoxContainer.new()
		att_bar.alignment = BoxContainer.ALIGNMENT_CENTER
		att_bar.add_theme_constant_override("separation", 4)
		vb.add_child(att_bar)

		var atts: Array = u["attachments"]
		for slot_i in range(RunState.MAX_ATTACHMENTS_PER_UNIT):
			var chip := PanelContainer.new()
			chip.custom_minimum_size = Vector2(42, 32)
			if slot_i < atts.size():
				var a: Dictionary = atts[slot_i]
				chip.add_theme_stylebox_override("panel", UiTheme.make_panel_style(a["color"], UiTheme.C_BORDER, 4, 2))
				chip.tooltip_text = "[单体直挂] %s\n%s" % [a["name"], a["desc"]]
				var ch_hb := HBoxContainer.new()
				ch_hb.alignment = BoxContainer.ALIGNMENT_CENTER
				chip.add_child(ch_hb)
				ch_hb.add_child(UiTheme.make_icon_rect(a["icon"], 16))
				if a["ammo_type"] != GameData.AMMO_INFINITE:
					var al := Label.new()
					al.text = str(int(a["ammo"]))
					al.add_theme_color_override("font_color", Color.WHITE)
					al.add_theme_font_size_override("font_size", 10)
					ch_hb.add_child(al)
			else:
				chip.add_theme_stylebox_override("panel", UiTheme.make_panel_style(Color(0.85, 0.80, 0.72, 0.65), Color("#9e9280"), 4, 1))
				chip.tooltip_text = "空单体物件挂槽（换位时随棋子移动）"
			att_bar.add_child(chip)

		var swap_btn := Button.new()
		swap_btn.text = "取消换位" if is_swap else ("换到此位" if _swap_idx != -1 else "选中 / 换位")
		UiTheme.style_button(swap_btn, UiTheme.C_BLUE if is_swap else Color("#efe6d3"), Color.WHITE if is_swap else UiTheme.C_INK)
		var captured_idx := idx
		swap_btn.pressed.connect(func():
			_inspect_idx = captured_idx
			if _swap_idx == -1:
				_swap_idx = captured_idx
				if _sfx: _sfx.play("click")
			elif _swap_idx == captured_idx:
				_swap_idx = -1
				if _sfx: _sfx.play("click")
			else:
				_run.swap_units(_swap_idx, captured_idx)
				_swap_idx = -1
				if _sfx: _sfx.play("slide")
			refresh()
		)
		vb.add_child(swap_btn)

	_refresh_inspector()

func _rebuild_3d_pawns(count: int, total_w: float) -> void:
	for ch in _pawn_world.get_children():
		ch.queue_free()
	_pawn_visuals.clear()

	var unit_step_world := 2.15
	var px_per_world := (SLOT_W + SLOT_GAP) / unit_step_world
	_pawn_cam.size = STAGE_H / px_per_world
	_pawn_cam.look_at_from_position(Vector3(0.0, 2.25, 8.0), Vector3(0.0, 0.62, 0.0), Vector3.UP)

	var start_x := -0.5 * float(count - 1) * unit_step_world
	for i in range(count):
		var x_pos := start_x + float(i) * unit_step_world
		# 石质底座圆盘
		var ped := MeshInstance3D.new()
		var pmesh := CylinderMesh.new()
		pmesh.top_radius = 0.62
		pmesh.bottom_radius = 0.70
		pmesh.height = 0.16
		var pmat := StandardMaterial3D.new()
		pmat.albedo_color = Color("#b5a78e") if i != _inspect_idx else Color("#d9c293")
		pmat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON
		ped.mesh = pmesh
		ped.material_override = pmat
		ped.position = Vector3(x_pos, -0.08, 0.0)
		_pawn_world.add_child(ped)

		var pawn := PawnVisual3D.new()
		pawn.position = Vector3(x_pos, 0.0, 0.0)
		pawn.setup(UiTheme.C_RED, 0.92, false)
		pawn.set_selected(i == _inspect_idx or i == _swap_idx)
		pawn.set_attachments_visual(_run.units[i]["attachments"])
		_pawn_world.add_child(pawn)
		_pawn_visuals.append(pawn)

func _refresh_inspector() -> void:
	for c in _inspector_box.get_children():
		c.queue_free()
	if _run.units.is_empty():
		return
	var idx := clampi(_inspect_idx, 0, _run.units.size() - 1)
	var u: Dictionary = _run.units[idx]

	var head := Label.new()
	head.text = "槽#%d %s 实时武器：" % [idx + 1, u["name"]]
	head.add_theme_color_override("font_color", UiTheme.C_INK)
	head.add_theme_font_size_override("font_size", 13)
	_inspector_box.add_child(head)

	var resolved := _run.resolve_unit_weapons(idx)
	for rw in resolved:
		var chip := PanelContainer.new()
		chip.add_theme_stylebox_override("panel", UiTheme.make_panel_style(Color("#faf4e6"), UiTheme.C_BORDER, 5, 2))
		_inspector_box.add_child(chip)
		var hb := HBoxContainer.new()
		hb.add_theme_constant_override("separation", 4)
		chip.add_child(hb)
		hb.add_child(UiTheme.make_icon_rect(rw["icon"], 16))
		var mode_str := "选点" if rw["mode"] == GameData.MODE_POINT else ("放置" if rw["mode"] == GameData.MODE_PLACE else ("锁定" if rw["mode"] == GameData.MODE_VOODOO else ("巨浪" if rw["mode"] == GameData.MODE_WAVE else "抛投")))
		var ammo_str := "∞" if rw["free_ammo"] else ("每关%d" % int(rw["ammo"]) if rw["ammo_type"] == GameData.AMMO_PER_BATTLE else "剩%d" % int(rw["ammo"]))
		var tags := ""
		if not rw["active_tags"].is_empty():
			tags = " [" + ",".join(rw["active_tags"]) + "]"
		var l := Label.new()
		l.text = "%s(%s·%s)%s" % [rw["name"], mode_str, ammo_str, tags]
		l.add_theme_color_override("font_color", UiTheme.C_INK)
		l.add_theme_font_size_override("font_size", 12)
		hb.add_child(l)

func _split_contiguous(indices: Array[int], count: int) -> Array:
	var covered_map := {}
	for i in indices:
		covered_map[i] = true
	var segs: Array = []
	var cur := 0
	while cur < count:
		if not covered_map.has(cur):
			cur += 1
			continue
		var s := cur
		while cur < count and covered_map.has(cur):
			cur += 1
		segs.append({"start": s, "len": cur - s})
	return segs
