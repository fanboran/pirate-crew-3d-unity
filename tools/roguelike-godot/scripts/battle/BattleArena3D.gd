class_name BattleArena3D
extends VBoxContainer

# 3D 等距大地图回合制战斗竞技场
# 严格遵守：每回合任选 1 名己方棋子，跳跃移动(默认1次，弹簧靴2次) + 使用武器1次；
# 预览与实弹共享 Ballistics3D 同一份积分器；敌方同步高速行动；总数限量归零当场销毁！

signal battle_won(dead_player_uids: Array)
signal battle_lost()
signal back_to_loadout_requested()

var _run: RunState
var _sfx: SfxSynth

var _turn_pill: Label
var _btn_jump: Button
var _btn_end: Button
var _btn_back: Button
var _weapon_bar: HBoxContainer
var _toast_lbl: Label
var _toast_timer: float = 0.0

var _viewport_container: SubViewportContainer
var _viewport: SubViewport
var _world: Node3D
var _arena_root: Node3D
var _entities_root: Node3D
var _fx_root: Node3D
var _preview_root: Node3D
var _overlay_2d: Control

var _cam_pivot: Node3D
var _cam: Camera3D
var _cam_yaw: float = 28.0
var _cam_yaw_target: float = 28.0
var _cam_pan: Vector3 = Vector3.ZERO
var _cam_zoom: float = 19.5
var _cam_zoom_target: float = 19.5
var _shake: float = 0.0
var _hitstop: float = 0.0

var _active: bool = false
var _turn: String = "player" # "player" | "resolving" | "enemy"
var _islands: Array = []
var _heights: Array = []
var _player_units: Array = []
var _enemy_units: Array = []
var _props: Array = []       # 常驻物：barrel / crate / mine
var _projectiles: Array = [] # 飞行弹体
var _effects: Array = []     # 爆炸/延迟回调/水波/火焰/浮动文字
var _waves: Array = []       # 潮汐巨浪墙

var _selected_uid: int = -1
var _action_mode: String = "weapon" # "jump" | "weapon"
var _selected_weapon_idx: int = 0
var _jumps_left: int = 1
var _arc_boost: float = 0.0
var _hover_world: Vector3 = Vector3.ZERO
var _hover_valid: bool = false
var _chain_combo: int = 0
var _water_mesh: MeshInstance3D
var _elapsed: float = 0.0

func setup(run: RunState, sfx: SfxSynth) -> void:
	_run = run
	_sfx = sfx
	add_theme_constant_override("separation", 8)
	size_flags_horizontal = Control.SIZE_EXPAND_FILL
	size_flags_vertical = Control.SIZE_EXPAND_FILL

	# 顶部战斗 HUD
	var hud_top := HBoxContainer.new()
	hud_top.add_theme_constant_override("separation", 8)
	add_child(hud_top)

	var pill_wrap := PanelContainer.new()
	pill_wrap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	pill_wrap.add_theme_stylebox_override("panel", UiTheme.make_panel_style(Color("#f7e3cf"), UiTheme.C_BORDER, 6, 2))
	hud_top.add_child(pill_wrap)
	_turn_pill = Label.new()
	_turn_pill.text = "红方回合 · 点击红棋子：跳跃 + 出手 | Q/E 旋转镜头 · WASD 平移 · 滚轮缩放"
	_turn_pill.add_theme_color_override("font_color", UiTheme.C_INK)
	_turn_pill.add_theme_font_size_override("font_size", 13)
	pill_wrap.add_child(_turn_pill)

	_btn_jump = Button.new()
	_btn_jump.text = "跳跃 (1/1)"
	UiTheme.style_button(_btn_jump)
	_btn_jump.pressed.connect(func():
		if _turn == "player" and _jumps_left > 0:
			_action_mode = "weapon" if _action_mode == "jump" else "jump"
			if _sfx: _sfx.play("click")
			_refresh_hud()
	)
	hud_top.add_child(_btn_jump)

	_btn_end = Button.new()
	_btn_end.text = "结束回合"
	UiTheme.style_button(_btn_end)
	_btn_end.pressed.connect(func():
		if _turn == "player":
			_start_enemy_turn()
	)
	hud_top.add_child(_btn_end)

	_btn_back = Button.new()
	_btn_back.text = "回编成盘"
	UiTheme.style_button(_btn_back, Color("#e8dac0"))
	_btn_back.pressed.connect(func():
		_active = false
		back_to_loadout_requested.emit()
	)
	hud_top.add_child(_btn_back)

	# 3D 视口舞台容器
	var stage_panel := PanelContainer.new()
	stage_panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	stage_panel.size_flags_vertical = Control.SIZE_EXPAND_FILL
	stage_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(Color("#241e19"), UiTheme.C_BORDER, 6, 3))
	add_child(stage_panel)

	var stage_inner := Control.new()
	stage_inner.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	stage_inner.size_flags_vertical = Control.SIZE_EXPAND_FILL
	stage_panel.add_child(stage_inner)

	_viewport_container = SubViewportContainer.new()
	_viewport_container.set_anchors_preset(Control.PRESET_FULL_RECT)
	_viewport_container.stretch = true
	_viewport_container.gui_input.connect(_on_stage_input)
	stage_inner.add_child(_viewport_container)

	_viewport = SubViewport.new()
	_viewport.own_world_3d = true
	_viewport.msaa_3d = Viewport.MSAA_2X
	_viewport_container.add_child(_viewport)

	_build_3d_scene_skeleton()

	# 2D 叠加层（用于棋子血条、名字、浮动伤害数字、提示横幅）
	_overlay_2d = Control.new()
	_overlay_2d.set_anchors_preset(Control.PRESET_FULL_RECT)
	_overlay_2d.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_overlay_2d.draw.connect(_draw_2d_overlay)
	stage_inner.add_child(_overlay_2d)

	_toast_lbl = Label.new()
	_toast_lbl.set_anchors_preset(Control.PRESET_CENTER_TOP)
	_toast_lbl.position = Vector2(-240, 12)
	_toast_lbl.custom_minimum_size = Vector2(480, 30)
	_toast_lbl.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_toast_lbl.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_toast_lbl.add_theme_color_override("font_color", Color("#fff9eb"))
	_toast_lbl.add_theme_font_size_override("font_size", 13)
	_toast_lbl.add_theme_stylebox_override("normal", UiTheme.make_panel_style(Color(0.14, 0.11, 0.09, 0.86), Color("#59493a"), 6, 2))
	_toast_lbl.visible = false
	stage_inner.add_child(_toast_lbl)

	# 底部武器栏（只展示当前选中红棋子可用的武器与实时生效的质变/破规标签）
	var bar_panel := PanelContainer.new()
	bar_panel.custom_minimum_size = Vector2(0, 68)
	bar_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL_DEEP, UiTheme.C_BORDER, 6, 2))
	add_child(bar_panel)

	var bar_scroll := ScrollContainer.new()
	bar_scroll.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	bar_panel.add_child(bar_scroll)

	_weapon_bar = HBoxContainer.new()
	_weapon_bar.add_theme_constant_override("separation", 8)
	bar_scroll.add_child(_weapon_bar)

func _build_3d_scene_skeleton() -> void:
	_world = Node3D.new()
	_viewport.add_child(_world)

	var env_node := WorldEnvironment.new()
	env_node.name = "Env"
	env_node.environment = Environment.new()
	_world.add_child(env_node)

	var sun := DirectionalLight3D.new()
	sun.name = "Sun"
	sun.rotation_degrees = Vector3(-48, 36, 0)
	sun.light_energy = 1.25
	sun.shadow_enabled = true
	sun.directional_shadow_max_distance = 75.0
	_world.add_child(sun)

	_cam_pivot = Node3D.new()
	_world.add_child(_cam_pivot)

	_cam = Camera3D.new()
	_cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	_cam.size = _cam_zoom
	_cam.near = 0.5
	_cam.far = 140.0
	_cam_pivot.add_child(_cam)
	_update_camera_transform()

	_arena_root = Node3D.new()
	_entities_root = Node3D.new()
	_fx_root = Node3D.new()
	_preview_root = Node3D.new()
	_world.add_child(_arena_root)
	_world.add_child(_entities_root)
	_world.add_child(_fx_root)
	_world.add_child(_preview_root)

func start_battle() -> void:
	_clear_children(_arena_root)
	_clear_children(_entities_root)
	_clear_children(_fx_root)
	_clear_children(_preview_root)

	_player_units.clear()
	_enemy_units.clear()
	_props.clear()
	_projectiles.clear()
	_effects.clear()
	_waves.clear()
	_chain_combo = 0
	_cam_yaw = 28.0
	_cam_yaw_target = 28.0
	_cam_pan = Vector3.ZERO
	_cam_zoom = 19.5
	_cam_zoom_target = 19.5

	var theme: Dictionary = GameData.get_themes()[_run.theme_id]
	_islands = theme["islands"]
	_heights = theme["heights"]

	# 环境与光照配色
	var env_node: WorldEnvironment = _world.get_node("Env")
	var e := env_node.environment
	e.background_mode = Environment.BG_COLOR
	e.background_color = theme["sky_color"]
	e.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	e.ambient_light_color = theme["fog_color"]
	e.ambient_light_energy = 0.72
	var sun: DirectionalLight3D = _world.get_node("Sun")
	sun.light_color = theme["sun_color"]

	# 海床（接住岛屿真实阴影） + 半透明海面
	var seabed := MeshInstance3D.new()
	var sb_mesh := PlaneMesh.new()
	sb_mesh.size = Vector2(96, 96)
	var sb_mat := StandardMaterial3D.new()
	sb_mat.albedo_color = theme["water_color"].darkened(0.35)
	sb_mat.roughness = 0.95
	seabed.mesh = sb_mesh
	seabed.material_override = sb_mat
	seabed.position = Vector3(0.0, -3.0, 0.0)
	_arena_root.add_child(seabed)

	_water_mesh = MeshInstance3D.new()
	var wm := PlaneMesh.new()
	wm.size = Vector2(96, 96)
	var wmat := StandardMaterial3D.new()
	wmat.albedo_color = Color(theme["water_color"].r, theme["water_color"].g, theme["water_color"].b, 0.76)
	wmat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	wmat.roughness = 0.25
	_water_mesh.mesh = wm
	_water_mesh.material_override = wmat
	_water_mesh.position = Vector3(0.0, Ballistics3D.WATER_Y, 0.0)
	_arena_root.add_child(_water_mesh)

	# 立体浮岛群（草坪/主题顶板 + 岩壁崖体 + 暗色轮廓底托）
	var top_mat := StandardMaterial3D.new()
	top_mat.albedo_color = theme["top_color"]
	top_mat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON
	top_mat.roughness = 0.85

	var side_mat := StandardMaterial3D.new()
	side_mat.albedo_color = theme["side_color"]
	side_mat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON
	side_mat.roughness = 0.92

	var trim_mat := StandardMaterial3D.new()
	trim_mat.albedo_color = theme["water_foam"]
	trim_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED

	for i in range(_islands.size()):
		var isl: Vector4 = _islands[i]
		var h: float = float(_heights[i])
		var cliff_h := h + 3.0

		var cliff := MeshInstance3D.new()
		var cm := BoxMesh.new()
		cm.size = Vector3(isl.z - 0.22, cliff_h, isl.w - 0.22)
		cliff.mesh = cm
		cliff.material_override = side_mat
		cliff.position = Vector3(isl.x, h - cliff_h * 0.5 - 0.22, isl.y)
		cliff.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
		_arena_root.add_child(cliff)

		var top := MeshInstance3D.new()
		var tm := BoxMesh.new()
		tm.size = Vector3(isl.z + 0.14, 0.34, isl.w + 0.14)
		top.mesh = tm
		top.material_override = top_mat
		top.position = Vector3(isl.x, h - 0.17, isl.y)
		top.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
		_arena_root.add_child(top)

		# 水面岸线白沫环（提升立体悬浮可读性）
		var foam := MeshInstance3D.new()
		var fm := BoxMesh.new()
		fm.size = Vector3(isl.z + 0.55, 0.04, isl.w + 0.55)
		foam.mesh = fm
		foam.material_override = trim_mat
		foam.position = Vector3(isl.x, 0.02, isl.y)
		foam.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		_arena_root.add_child(foam)

	# 生成己方红队（按大地图左前/左后多岛分布：前排搏杀、后排压阵）
	var left_indices := _pick_team_islands(true)
	for idx in range(_run.units.size()):
		var u_data: Dictionary = _run.units[idx]
		var isl_i: int = left_indices[idx % left_indices.size()]
		var isl: Vector4 = _islands[isl_i]
		var h: float = float(_heights[isl_i])
		var slot_in_isl := idx / left_indices.size()
		var ox := clampf((slot_in_isl - 0.5) * 2.1, -isl.z * 0.32, isl.z * 0.32)
		var oz := clampf(((idx % 2) - 0.5) * 2.2, -isl.w * 0.32, isl.w * 0.32)
		var pos := Vector3(isl.x + ox, h, isl.y + oz)
		var max_hp := _run.get_unit_max_hp(idx)
		var vis := PawnVisual3D.new()
		vis.position = pos
		vis.setup(UiTheme.C_RED, 1.0, false)
		vis.set_attachments_visual(u_data["attachments"])
		_entities_root.add_child(vis)
		_player_units.append({
			"uid": int(u_data["uid"]), "slot_idx": idx, "name": u_data["name"], "team": "player",
			"pos": pos, "vel": Vector3.ZERO, "hp": max_hp, "max_hp": max_hp,
			"alive": true, "grounded": true, "vis": vis, "is_boss": false,
			"heavy_armor": _run.unit_has_attachment(idx, "att_armor"), "voodoo_bomb": false,
		})

	# 生成敌方蓝队（随章节、关卡和精英/Boss 递增）
	var right_indices := _pick_team_islands(false)
	var enemy_count := 4 if _run.encounter_type == "boss" else (4 if _run.encounter_type == "elite" else mini(5, 2 + _run.stage + (_run.chapter - 1)))
	var base_ehp := 72 + _run.chapter * 14 + _run.stage * 8
	if _run.encounter_type == "elite": base_ehp += 22
	if _run.encounter_type == "boss": base_ehp += 30
	for i in range(enemy_count):
		var is_boss := (_run.encounter_type == "boss" and i == 0)
		var isl_i: int = right_indices[i % right_indices.size()]
		var isl: Vector4 = _islands[isl_i]
		var h: float = float(_heights[isl_i])
		var ox := clampf(((i / right_indices.size()) - 0.5) * 2.2, -isl.z * 0.32, isl.z * 0.32)
		var oz := clampf(((i % 2) - 0.5) * 2.4, -isl.w * 0.32, isl.w * 0.32)
		var pos := Vector3(isl.x + ox, h, isl.y + oz)
		var hp := base_ehp + (75 if is_boss else 0)
		var vis := PawnVisual3D.new()
		vis.position = pos
		vis.setup(Color("#1f4580") if is_boss else UiTheme.C_BLUE, 1.32 if is_boss else 1.0, is_boss)
		_entities_root.add_child(vis)
		_enemy_units.append({
			"uid": 9000 + i, "slot_idx": -1, "name": "BOSS" if is_boss else "蓝%d" % (i + 1), "team": "enemy",
			"pos": pos, "vel": Vector3.ZERO, "hp": hp, "max_hp": hp,
			"alive": true, "grounded": true, "vis": vis, "is_boss": is_boss,
			"heavy_armor": is_boss, "voodoo_bomb": false,
		})

	# 若全队有「军火空投」框，开局自动在敌方附近投放 2 个常驻炸药桶
	var has_airdrop := false
	for f in _run.frames:
		if f["mod_id"] == "barrel_drop":
			has_airdrop = true
			break
	if has_airdrop:
		for k in range(2):
			var ri: int = right_indices[k % right_indices.size()]
			var isl: Vector4 = _islands[ri]
			_spawn_prop("barrel", Vector3(isl.x + (k - 0.5) * 2.0, float(_heights[ri]), isl.y), 48, 4.2, 11.5)

	# 战场上默认点缀 1 个中立炸药桶提升首战物理连锁爽感
	var mid_i: int = mini(2, _islands.size() - 1)
	var mid_isl: Vector4 = _islands[mid_i]
	_spawn_prop("barrel", Vector3(mid_isl.x, float(_heights[mid_i]), mid_isl.y), 48, 4.2, 11.5)

	_active = true
	_turn = "player"
	_select_player_unit(_player_units[0]["uid"] if not _player_units.is_empty() else -1)
	_show_toast("点击红棋子：可先跳 1 次再出手 | Q/E 旋镜 · 滚轮缩放")

func _pick_team_islands(is_left: bool) -> Array[int]:
	var out: Array[int] = []
	for i in range(_islands.size()):
		var cx: float = _islands[i].x
		if is_left and cx < -2.0:
			out.append(i)
		elif not is_left and cx > 2.0:
			out.append(i)
	if out.is_empty():
		out.append(0 if is_left else _islands.size() - 1)
	return out

func _select_player_unit(uid: int) -> void:
	_selected_uid = uid
	_action_mode = "weapon"
	_selected_weapon_idx = 0
	var u := _get_selected_unit()
	if not u.is_empty():
		_jumps_left = _run.get_unit_jumps_per_turn(int(u["slot_idx"]))
	for pu in _player_units:
		pu["vis"].set_selected(pu["alive"] and int(pu["uid"]) == _selected_uid)
	_refresh_hud()

func _get_selected_unit() -> Dictionary:
	for u in _player_units:
		if u["alive"] and int(u["uid"]) == _selected_uid:
			return u
	return {}

func _get_current_resolved_weapons() -> Array:
	var u := _get_selected_unit()
	if u.is_empty():
		return []
	return _run.resolve_unit_weapons(int(u["slot_idx"]))

func _refresh_hud() -> void:
	if _turn == "player":
		_turn_pill.text = "红方回合 · 任选 1 名棋子跳跃 + 用武器 | Q/E 旋镜 · WASD 平移 · R 复位"
	elif _turn == "enemy":
		_turn_pill.text = "蓝方回合 · 敌方同步高速行动中..."
	else:
		_turn_pill.text = "物理与连锁结算中..."

	var u := _get_selected_unit()
	var max_j := _run.get_unit_jumps_per_turn(int(u["slot_idx"])) if not u.is_empty() else 1
	_btn_jump.text = "跳跃 (%d/%d)" % [_jumps_left, max_j]
	_btn_jump.disabled = (_turn != "player" or _jumps_left <= 0 or u.is_empty())
	UiTheme.style_button(_btn_jump, UiTheme.C_BLUE if _action_mode == "jump" else Color("#f2ead7"), Color.WHITE if _action_mode == "jump" else UiTheme.C_INK)
	_btn_end.disabled = (_turn != "player")

	for c in _weapon_bar.get_children():
		c.queue_free()
	if u.is_empty():
		return

	var list := _get_current_resolved_weapons()
	if list.is_empty():
		var l := Label.new()
		l.text = "该棋子当前无可用武器"
		l.add_theme_color_override("font_color", UiTheme.C_MUTED)
		_weapon_bar.add_child(l)
		return

	_selected_weapon_idx = clampi(_selected_weapon_idx, 0, list.size() - 1)
	for i in range(list.size()):
		var rw: Dictionary = list[i]
		var usable: bool = rw["free_ammo"] or int(rw["ammo"]) > 0
		var is_sel: bool = (_action_mode == "weapon" and i == _selected_weapon_idx)
		var btn := Button.new()
		btn.custom_minimum_size = Vector2(158, 48)
		btn.disabled = (not usable or _turn != "player")
		var mode_txt := "选点" if rw["mode"] == GameData.MODE_POINT else ("放置" if rw["mode"] == GameData.MODE_PLACE else ("锁定" if rw["mode"] == GameData.MODE_VOODOO else ("巨浪" if rw["mode"] == GameData.MODE_WAVE else "抛投")))
		var ammo_txt := "∞" if rw["free_ammo"] else ("每关%d" % int(rw["ammo"]) if rw["ammo_type"] == GameData.AMMO_PER_BATTLE else "剩%d毁" % int(rw["ammo"]))
		var tag_txt := ""
		if not rw["active_tags"].is_empty():
			tag_txt = "·" + rw["active_tags"][0]
		btn.text = "%s\n%s · %s%s" % [rw["name"], mode_txt, ammo_txt, tag_txt]
		btn.icon = PixelIcons.get_icon(rw["icon"])
		btn.add_theme_font_size_override("font_size", 11)
		UiTheme.style_button(btn, Color("#ffe39e") if is_sel else Color("#faf4e6"), UiTheme.C_INK)
		var cap_i := i
		btn.pressed.connect(func():
			_action_mode = "weapon"
			_selected_weapon_idx = cap_i
			if _sfx: _sfx.play("click")
			_refresh_hud()
		)
		_weapon_bar.add_child(btn)

func _show_toast(msg: String) -> void:
	_toast_lbl.text = msg
	_toast_lbl.visible = true
	_toast_timer = 2.4

# ---------------- 3D 输入、相机控制与战斗动作 ----------------
func _process(delta: float) -> void:
	if not _active:
		return
	_elapsed += delta
	if _toast_timer > 0.0:
		_toast_timer -= delta
		if _toast_timer <= 0.0:
			_toast_lbl.visible = false

	# 平滑防晕眩等距相机控制
	if Input.is_key_pressed(KEY_Q): _cam_yaw_target -= 72.0 * delta
	if Input.is_key_pressed(KEY_E): _cam_yaw_target += 72.0 * delta
	var pan_input := Vector2.ZERO
	if Input.is_key_pressed(KEY_W) or Input.is_key_pressed(KEY_UP): pan_input.y -= 1.0
	if Input.is_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN): pan_input.y += 1.0
	if Input.is_key_pressed(KEY_A) or Input.is_key_pressed(KEY_LEFT): pan_input.x -= 1.0
	if Input.is_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT): pan_input.x += 1.0
	if pan_input.length() > 0.01:
		var yaw_rad := deg_to_rad(_cam_yaw)
		var right := Vector3(cos(yaw_rad), 0.0, -sin(yaw_rad))
		var fwd := Vector3(-sin(yaw_rad), 0.0, -cos(yaw_rad))
		_cam_pan += (right * pan_input.x - fwd * pan_input.y).normalized() * 14.0 * delta
		_cam_pan.x = clampf(_cam_pan.x, -12.0, 12.0)
		_cam_pan.z = clampf(_cam_pan.z, -8.0, 8.0)
	if Input.is_key_pressed(KEY_R):
		_cam_yaw_target = 28.0
		_cam_pan = Vector3.ZERO
		_cam_zoom_target = 19.5

	_cam_yaw = lerpf(_cam_yaw, _cam_yaw_target, clampf(delta * 10.0, 0.0, 1.0))
	_cam_zoom = lerpf(_cam_zoom, _cam_zoom_target, clampf(delta * 10.0, 0.0, 1.0))
	_shake = maxf(0.0, _shake - delta * 2.8)
	_update_camera_transform()

	if _water_mesh:
		_water_mesh.position.y = Ballistics3D.WATER_Y + sin(_elapsed * 2.0) * 0.04

	if _hitstop > 0.0:
		_hitstop -= delta
		return

	_step_physics(minf(delta, 0.033))
	_rebuild_preview_3d()
	_overlay_2d.queue_redraw()

func _update_camera_transform() -> void:
	if _cam == null:
		return
	_cam.size = _cam_zoom
	var yaw_rad := deg_to_rad(_cam_yaw)
	var pitch_rad := deg_to_rad(30.0) # 与本项目等距 30° 俯角一致
	var dist := 34.0
	var horiz := cos(pitch_rad) * dist
	var offset := Vector3(sin(yaw_rad) * horiz, sin(pitch_rad) * dist, cos(yaw_rad) * horiz)
	var shake_off := Vector3((randf() - 0.5) * _shake, (randf() - 0.5) * _shake, 0.0) if _shake > 0.01 else Vector3.ZERO
	_cam.look_at_from_position(_cam_pan + offset + shake_off, _cam_pan + Vector3(0.0, 1.2, 0.0), Vector3.UP)

func _screen_to_world(screen_pos: Vector2) -> Dictionary:
	var vp_size := _viewport_container.size
	if vp_size.x <= 1.0 or vp_size.y <= 1.0:
		return {"valid": false, "pos": Vector3.ZERO}
	var ray_o := _cam.project_ray_origin(screen_pos)
	var ray_d := _cam.project_ray_normal(screen_pos)
	if absf(ray_d.y) < 0.001:
		return {"valid": false, "pos": Vector3.ZERO}
	# 优先检测各浮岛顶面（从高到低）
	var order := range(_islands.size())
	order.sort_custom(func(a, b): return float(_heights[a]) > float(_heights[b]))
	for i in order:
		var h: float = float(_heights[i])
		var t := (h - ray_o.y) / ray_d.y
		if t > 0.0:
			var hit := ray_o + ray_d * t
			var isl: Vector4 = _islands[i]
			if absf(hit.x - isl.x) <= isl.z * 0.5 and absf(hit.z - isl.y) <= isl.w * 0.5:
				return {"valid": true, "pos": hit, "on_island": true}
	# 其次落到海面 y = 0
	var tw := (Ballistics3D.WATER_Y - ray_o.y) / ray_d.y
	if tw > 0.0:
		return {"valid": true, "pos": ray_o + ray_d * tw, "on_island": false}
	return {"valid": false, "pos": Vector3.ZERO}

func _on_stage_input(event: InputEvent) -> void:
	if not _active:
		return
	if event is InputEventMouseMotion:
		var res := _screen_to_world(event.position)
		_hover_valid = res["valid"]
		_hover_world = res["pos"]
	elif event is InputEventMouseButton and event.pressed:
		if event.button_index == MOUSE_BUTTON_WHEEL_UP:
			_cam_zoom_target = clampf(_cam_zoom_target - 1.5, 13.0, 26.5)
		elif event.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			_cam_zoom_target = clampf(_cam_zoom_target + 1.5, 13.0, 26.5)
		elif event.button_index == MOUSE_BUTTON_LEFT and _turn == "player":
			_handle_left_click(event.position)

func _handle_left_click(screen_pos: Vector2) -> void:
	var res := _screen_to_world(screen_pos)
	if not res["valid"]:
		return
	var click_world: Vector3 = res["pos"]

	# 1. 点击另一名红方棋子可切换选中（本回合未跳跃过时）
	var u_sel := _get_selected_unit()
	var max_j := _run.get_unit_jumps_per_turn(int(u_sel["slot_idx"])) if not u_sel.is_empty() else 1
	if _jumps_left == max_j:
		for pu in _player_units:
			if pu["alive"] and _cam.unproject_position(pu["pos"] + Vector3(0, 0.8, 0)).distance_to(screen_pos) < 34.0:
				if int(pu["uid"]) != _selected_uid:
					_select_player_unit(int(pu["uid"]))
					if _sfx: _sfx.play("click")
					return

	if u_sel.is_empty():
		return

	# 2. 跳跃模式
	if _action_mode == "jump" and _jumps_left > 0:
		var vel := Ballistics3D.solve_throw_velocity(u_sel["pos"], click_world, 15.5, 22.0, 0.25)
		u_sel["vel"] = vel
		u_sel["grounded"] = false
		u_sel["vis"].trigger_jump_stretch()
		_jumps_left -= 1
		_action_mode = "weapon"
		if _sfx: _sfx.play("jump")
		_refresh_hud()
		return

	# 3. 使用武器
	var w_list := _get_current_resolved_weapons()
	if w_list.is_empty():
		return
	var rw: Dictionary = w_list[clampi(_selected_weapon_idx, 0, w_list.size() - 1)]
	if not rw["free_ammo"] and int(rw["ammo"]) <= 0:
		_show_toast("该武器本关弹药已用尽！")
		return

	var launched := _execute_weapon(u_sel, rw, click_world, screen_pos)
	if not launched:
		return

	# 结算弹药（含总数限量用完即销毁 & 邻居装填回弹！）
	var cons := _run.consume_weapon_use(int(u_sel["slot_idx"]), rw)
	if cons["destroyed"]:
		_show_toast("总数耗尽：【%s】已销毁！" % cons["destroyed_name"])
	elif cons["reloaded_left"]:
		_show_toast("邻居装填触发：左侧棋子每关弹药 +1！")

	_chain_combo = 0
	_turn = "resolving"
	_refresh_hud()

func _execute_weapon(actor: Dictionary, rw: Dictionary, target_world: Vector3, screen_pos: Vector2) -> bool:
	var mode: String = rw["mode"]
	var start_pos: Vector3 = actor["pos"] + Vector3(0.0, 1.35, 0.0)

	if mode == GameData.MODE_THROW:
		var shots := 1 + int(rw["extra_shots"])
		for s in range(shots):
			var spread := Vector3((s - 0.5 * (shots - 1)) * 1.4, 0.0, 0.0)
			var vel := Ballistics3D.solve_throw_velocity(start_pos, target_world + spread, float(rw["max_speed"]), float(rw["gravity"]), _arc_boost)
			_spawn_projectile(start_pos, vel, rw, int(actor["uid"]), false)
		if _sfx: _sfx.play("throw")
		return true

	elif mode == GameData.MODE_POINT:
		_drop_sky_strike(target_world, rw, int(actor["uid"]))
		for k in range(int(rw["extra_anchors"])):
			_drop_sky_strike(target_world + Vector3(-2.4 * (k + 1), 0.0, 0.0), rw, int(actor["uid"]))
			_drop_sky_strike(target_world + Vector3(2.4 * (k + 1), 0.0, 0.0), rw, int(actor["uid"]))
		if _sfx: _sfx.play("anchor")
		return true

	elif mode == GameData.MODE_PLACE:
		var dist := Vector2(target_world.x - actor["pos"].x, target_world.z - actor["pos"].z).length()
		if dist > float(rw.get("place_range", 7.5)):
			_show_toast("超出放置范围，请点在虚线圆环内的岛屿地面")
			return false
		var g := Ballistics3D.sample_ground(Vector2(target_world.x, target_world.z), _islands, _heights)
		if not g["hit"]:
			_show_toast("只能放置在岛屿地面上！")
			return false
		var prop_kind := "crate" if rw.get("is_crate", false) else "barrel"
		for c in range(int(rw["place_count"])):
			var p := Vector3(target_world.x + float(c) * 1.1, float(g["y"]), target_world.z)
			_spawn_prop(prop_kind, p, int(rw["damage"]), float(rw["radius"]), float(rw["knockback"]), rw.get("explosive_crate", false))
		if _sfx: _sfx.play("click")
		return true

	elif mode == GameData.MODE_VOODOO:
		var target_enemy := {}
		for en in _enemy_units:
			if en["alive"] and _cam.unproject_position(en["pos"] + Vector3(0, 0.8, 0)).distance_to(screen_pos) < 42.0:
				target_enemy = en
				break
		if target_enemy.is_empty():
			_show_toast("巫毒娃娃需要点击锁定一名敌方蓝棋子！")
			return false
		_apply_voodoo_launch(actor, target_enemy, rw)
		if int(rw["mirror_count"]) > 0:
			var nearest := _find_nearest_enemy(target_enemy["pos"], int(target_enemy["uid"]))
			if not nearest.is_empty():
				_apply_voodoo_launch(actor, nearest, rw)
		if _sfx: _sfx.play("zap")
		return true

	elif mode == GameData.MODE_WAVE:
		for w_i in range(int(rw["wave_count"])):
			_spawn_wave(float(w_i) * 0.55, rw)
		if _sfx: _sfx.play("splash")
		return true

	return false

func _apply_voodoo_launch(actor: Dictionary, target: Dictionary, rw: Dictionary) -> void:
	var dir := Vector3(target["pos"].x - actor["pos"].x, 0.0, target["pos"].z - actor["pos"].z)
	if dir.length() < 0.1: dir = Vector3.RIGHT
	dir = dir.normalized()
	target["vel"] = dir * 10.5 + Vector3(0.0, 12.5, 0.0)
	target["grounded"] = false
	target["voodoo_bomb"] = bool(rw["land_explode"])
	target["vis"].trigger_knockback_tumble()
	_spawn_float_text(target["pos"] + Vector3(0, 2.0, 0), "速度嫁接!", Color("#925ca8"))

func _drop_sky_strike(target_world: Vector3, rw: Dictionary, owner_uid: int) -> void:
	var start := Vector3(target_world.x, 15.0, target_world.z)
	_spawn_projectile(start, Vector3(0.0, -24.0, 0.0), rw, owner_uid, false)

func _spawn_projectile(pos: Vector3, vel: Vector3, rw: Dictionary, owner_uid: int, is_child: bool) -> void:
	var mi := MeshInstance3D.new()
	var sph := SphereMesh.new()
	sph.radius = 0.42 if rw.get("is_boulder", false) else 0.24
	sph.height = sph.radius * 2.0
	var mat := StandardMaterial3D.new()
	mat.albedo_color = rw["color"]
	mat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON
	mi.mesh = sph
	mi.material_override = mat
	mi.position = pos
	_fx_root.add_child(mi)
	_projectiles.append({
		"pos": pos, "vel": vel, "gravity": float(rw.get("gravity", 18.0)),
		"bounces_left": int(rw.get("bounces", 0)), "life": 0.0,
		"weapon": rw, "owner_uid": owner_uid, "is_child": is_child, "node": mi,
	})

func _spawn_prop(kind: String, pos: Vector3, dmg: int, rad: float, kb: float, explosive_crate: bool = false) -> void:
	var mi := MeshInstance3D.new()
	var mat := StandardMaterial3D.new()
	mat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON
	if kind == "barrel":
		var cyl := CylinderMesh.new()
		cyl.top_radius = 0.38
		cyl.bottom_radius = 0.42
		cyl.height = 0.96
		mat.albedo_color = Color("#b33d24")
		mi.mesh = cyl
		mi.position = pos + Vector3(0.0, 0.48, 0.0)
	elif kind == "crate":
		var box := BoxMesh.new()
		box.size = Vector3(0.95, 0.95, 0.95)
		mat.albedo_color = Color("#a86b3c")
		mi.mesh = box
		mi.position = pos + Vector3(0.0, 0.48, 0.0)
	else: # mine
		var cyl := CylinderMesh.new()
		cyl.top_radius = 0.34
		cyl.bottom_radius = 0.42
		cyl.height = 0.24
		mat.albedo_color = Color("#465461")
		mi.mesh = cyl
		mi.position = pos + Vector3(0.0, 0.12, 0.0)
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	_entities_root.add_child(mi)
	_props.append({
		"kind": kind, "pos": pos, "damage": dmg, "radius": rad, "knockback": kb,
		"explosive_crate": explosive_crate, "node": mi, "armed_time": 0.35,
	})

func _spawn_wave(delay: float, rw: Dictionary) -> void:
	var mi := MeshInstance3D.new()
	var box := BoxMesh.new()
	box.size = Vector3(1.6, 2.8, 22.0)
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(0.22, 0.62, 0.86, 0.72)
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mi.mesh = box
	mi.material_override = mat
	mi.position = Vector3(-18.0, 1.4, 0.0)
	mi.visible = false
	_fx_root.add_child(mi)
	_waves.append({"x": -18.0, "delay": delay, "weapon": rw, "hit_uids": {}, "node": mi})

# ---------------- 物理与结算主步进 ----------------
func _step_physics(dt: float) -> void:
	var any_moving := false
	var all_units := _player_units + _enemy_units

	# 1. 单位重力、落地、感应地雷、落水即死
	for u in all_units:
		if not u["alive"]:
			continue
		if not u["grounded"] or u["vel"].length() > 0.08:
			any_moving = true
			var prev_pos: Vector3 = u["pos"]
			u["vel"].y -= 22.0 * dt
			u["pos"] += u["vel"] * dt
			if u["vel"].y <= 0.0:
				var g := Ballistics3D.sample_ground(Vector2(u["pos"].x, u["pos"].z), _islands, _heights)
				if g["hit"] and prev_pos.y >= float(g["y"]) - 0.25 and u["pos"].y <= float(g["y"]):
					u["pos"].y = float(g["y"])
					u["vel"].y = 0.0
					u["vel"].x *= 0.35
					u["vel"].z *= 0.35
					if Vector2(u["vel"].x, u["vel"].z).length() < 0.4:
						u["vel"] = Vector3.ZERO
						u["grounded"] = true
					u["vis"].trigger_land_squash()
					if u["voodoo_bomb"]:
						u["voodoo_bomb"] = false
						_trigger_explosion(u["pos"] + Vector3(0, 0.6, 0), 3.0, 28, 8.0, Color("#7c4d85"))
				else:
					u["grounded"] = false
			u["vis"].position = u["pos"]

			# 感应地雷检测
			for pi in range(_props.size() - 1, -1, -1):
				var prop: Dictionary = _props[pi]
				if prop["kind"] == "mine" and float(prop["armed_time"]) <= 0.0:
					if u["pos"].distance_to(prop["pos"]) < 1.75:
						_detonate_prop(pi)

			# 落水/出界即死
			if u["pos"].y <= Ballistics3D.WATER_Y - 0.1 or absf(u["pos"].x) > 22.0 or absf(u["pos"].z) > 16.0:
				_kill_unit(u, true)

	# 地雷武装倒计时
	for prop in _props:
		if float(prop["armed_time"]) > 0.0:
			prop["armed_time"] = float(prop["armed_time"]) - dt

	# 2. 弹体步进（与 Ballistics3D 同源）
	for i in range(_projectiles.size() - 1, -1, -1):
		any_moving = true
		var pr: Dictionary = _projectiles[i]
		var prev_p: Vector3 = pr["pos"]
		pr["vel"].y -= float(pr["gravity"]) * dt
		pr["pos"] += pr["vel"] * dt
		pr["life"] = float(pr["life"]) + dt
		pr["node"].position = pr["pos"]

		var rw: Dictionary = pr["weapon"]
		# 巨石沿途撞飞敌人
		if rw.get("is_boulder", false):
			for u in all_units:
				if u["alive"] and int(u["uid"]) != int(pr["owner_uid"]):
					if u["pos"].distance_to(pr["pos"]) < 1.25:
						var push: Vector3 = Vector3(pr["vel"].x, 0.0, pr["vel"].z) * 0.75 + Vector3(0.0, 7.5, 0.0)
						_damage_unit(u, int(rw["damage"]), push)
						pr["vel"] *= 0.8

		var hit_unit := false
		if not rw.get("is_boulder", false) and float(pr["life"]) > 0.08:
			for u in all_units:
				if u["alive"] and (u["pos"] + Vector3(0, 0.7, 0)).distance_to(pr["pos"]) < 0.95:
					hit_unit = true
					break

		var g := Ballistics3D.sample_ground(Vector2(pr["pos"].x, pr["pos"].z), _islands, _heights)
		var hit_ground: bool = g["hit"] and ((prev_p.y >= float(g["y"]) - 0.2 and pr["pos"].y <= float(g["y"])) or pr["pos"].y < float(g["y"]) - 0.2)
		if hit_ground or hit_unit:
			if hit_ground and int(pr["bounces_left"]) > 0 and not hit_unit:
				pr["pos"].y = float(g["y"]) + 0.12
				pr["vel"].y = absf(pr["vel"].y) * 0.55
				pr["vel"].x *= 0.72
				pr["vel"].z *= 0.72
				pr["bounces_left"] = int(pr["bounces_left"]) - 1
				if rw.get("bounce_blast", false):
					_trigger_explosion(pr["pos"], 2.0, 14, 5.0, rw["color"])
			else:
				_resolve_projectile_impact(pr, false)
				pr["node"].queue_free()
				_projectiles.remove_at(i)
				continue

		if pr["pos"].y <= Ballistics3D.WATER_Y or absf(pr["pos"].x) > 24.0 or absf(pr["pos"].z) > 18.0:
			_resolve_projectile_impact(pr, true)
			pr["node"].queue_free()
			_projectiles.remove_at(i)

	# 3. 潮汐巨浪推进
	for wi in range(_waves.size() - 1, -1, -1):
		any_moving = true
		var wv: Dictionary = _waves[wi]
		if float(wv["delay"]) > 0.0:
			wv["delay"] = float(wv["delay"]) - dt
			continue
		wv["node"].visible = true
		wv["x"] = float(wv["x"]) + 18.0 * dt
		wv["node"].position.x = float(wv["x"])
		for en in _enemy_units:
			if en["alive"] and not wv["hit_uids"].has(en["uid"]) and absf(en["pos"].x - float(wv["x"])) < 1.3 and en["pos"].y < 3.0:
				wv["hit_uids"][en["uid"]] = true
				_damage_unit(en, int(wv["weapon"]["damage"]), Vector3(11.0, 7.5, 0.0))
		if float(wv["x"]) > 18.0:
			wv["node"].queue_free()
			_waves.remove_at(wi)

	# 4. 特效与延时事件更新
	var has_blocking := false
	for ei in range(_effects.size() - 1, -1, -1):
		var ef: Dictionary = _effects[ei]
		ef["t"] = float(ef["t"]) + dt
		var p := clampf(float(ef["t"]) / float(ef["dur"]), 0.0, 1.0)
		if ef.get("blocking", false):
			has_blocking = true
		if ef["type"] == "blast_sphere" and is_instance_valid(ef["node"]):
			var s := lerpf(0.25, float(ef["radius"]), sqrt(p))
			ef["node"].scale = Vector3.ONE * s
			ef["mat"].albedo_color.a = (1.0 - p) * 0.78
		elif ef["type"] == "chunk" and is_instance_valid(ef["node"]):
			ef["vel"].y -= 20.0 * dt
			ef["node"].position += ef["vel"] * dt
			ef["node"].rotation += Vector3(6, 8, 5) * dt
		if float(ef["t"]) >= float(ef["dur"]):
			if ef.has("on_done"):
				ef["on_done"].call()
			if ef.has("node") and is_instance_valid(ef["node"]):
				ef["node"].queue_free()
			_effects.remove_at(ei)

	# 5. 回合流转与胜负判定
	if _turn == "resolving" and not any_moving and _projectiles.is_empty() and _waves.is_empty() and not has_blocking:
		if not _check_battle_end():
			_start_enemy_turn()
	elif _turn == "enemy" and not any_moving and _projectiles.is_empty() and _waves.is_empty() and not has_blocking:
		if not _check_battle_end():
			_turn = "player"
			var u := _get_selected_unit()
			if u.is_empty():
				for pu in _player_units:
					if pu["alive"]:
						_select_player_unit(int(pu["uid"]))
						break
			else:
				_jumps_left = _run.get_unit_jumps_per_turn(int(u["slot_idx"]))
				_refresh_hud()

func _resolve_projectile_impact(pr: Dictionary, in_water: bool) -> void:
	var rw: Dictionary = pr["weapon"]
	var pos: Vector3 = pr["pos"]
	if in_water:
		if _sfx: _sfx.play("splash")
		_spawn_blast_fx(Vector3(pos.x, 0.1, pos.z), 1.6, Color("#9ce0f5"))
		if rw.get("shock_water", false):
			var bonus := int(rw.get("water_shock_bonus", 0))
			_trigger_explosion(Vector3(pos.x, 0.8, pos.z), 5.2 + (2.5 if bonus > 0 else 0.0), int(rw["damage"]) + 16 + bonus, 8.5, Color("#34c7a0"))
			_spawn_float_text(Vector3(pos.x, 1.8, pos.z), "落水短路雷击!", Color("#1f7a63"))
			if _sfx: _sfx.play("zap")
		return

	if rw.get("deploy_barrel", false):
		_spawn_prop("barrel", pos, int(rw["damage"]), float(rw["radius"]), float(rw["knockback"]))
		_spawn_float_text(pos + Vector3(0, 1.4, 0), "炸药桶部署!", Color("#9c4228"))
		return

	if rw.get("deploy_mine", false):
		_spawn_prop("mine", pos, int(rw["damage"]), float(rw["radius"]), float(rw["knockback"]))
		_spawn_float_text(pos + Vector3(0, 1.4, 0), "地雷武装!", Color("#465461"))
		return

	if rw.get("is_boulder", false) and not rw.get("explode_on_stop", false):
		_spawn_blast_fx(pos, 1.2, Color("#6e655c"))
		return

	var dmg := int(rw["damage"])
	if rw.get("is_dice", false):
		var roll := randi_range(1, 6)
		if roll == 1 and not rw.get("no_dud", false):
			_spawn_float_text(pos + Vector3(0, 1.5, 0), "掷出 1 · 哑弹!", Color("#7a6f62"))
			return
		elif roll == 6:
			dmg *= 2
			_spawn_float_text(pos + Vector3(0, 1.8, 0), "满面 6 · 暴击×2!", Color("#c78a22"))
			if rw.get("crit_anchor", false):
				_drop_sky_strike(pos, GameData.get_weapons()["anchor"], int(pr["owner_uid"]))
		else:
			dmg = int(round(float(dmg) * float(roll) / 4.0))
			_spawn_float_text(pos + Vector3(0, 1.5, 0), "掷出 %d!" % roll, Color("#c78a22"))

	_trigger_explosion(pos, float(rw["radius"]), dmg, float(rw["knockback"]), rw["color"])

	# 莫洛托夫两侧火焰蔓延
	var fseg := int(rw.get("fire_segments", 0))
	if fseg > 0:
		for s in range(1, fseg + 1):
			var side := 1.0 if s % 2 == 0 else -1.0
			var fpos := pos + Vector3(side * ceil(float(s) * 0.5) * 1.4, 0.2, 0.0)
			_spawn_blast_fx(fpos, 1.1, Color("#f07824"))
			_damage_area(fpos, 1.3, 10, 4.0)
	if int(rw.get("spawn_barrels", 0)) > 0:
		_spawn_prop("barrel", pos, 48, 4.2, 11.5)

	# 串联电弧
	if int(rw.get("chain_targets", 0)) > 0:
		var hits := 0
		for en in _enemy_units:
			if en["alive"] and en["pos"].distance_to(pos) < 7.5 and hits < int(rw["chain_targets"]):
				_damage_unit(en, 16, Vector3(0, 4.5, 0))
				_spawn_float_text(en["pos"] + Vector3(0, 1.9, 0), "串联电弧!", Color("#28826a"))
				hits += 1
		if hits > 0 and _sfx: _sfx.play("zap")

	# 随身布雷单体物件
	if rw.get("drop_mine_on_blast", false) and not pr["is_child"]:
		_spawn_prop("mine", pos, 32, 2.6, 8.0)

	# 分裂小弹（香蕉弹 / 构筑树 / 子母分裂框）
	var sc := int(rw.get("split_count", 0))
	if sc > 0 and not pr["is_child"]:
		for k in range(sc):
			var ang := (float(k) / float(sc)) * TAU
			var v := Vector3(cos(ang) * 6.5, 9.5, sin(ang) * 6.5)
			var child_w := rw.duplicate()
			child_w["damage"] = int(round(float(dmg) * 0.55))
			child_w["radius"] = 1.9
			child_w["split_count"] = 0
			child_w["echo_blast"] = false
			child_w["bounces"] = 1
			_spawn_projectile(pos + Vector3(0, 0.5, 0), v, child_w, int(pr["owner_uid"]), true)

	# 回响引信（延迟二次引爆）
	if rw.get("echo_blast", false) and not pr["is_child"]:
		_effects.append({
			"type": "delay", "t": 0.0, "dur": 0.42, "blocking": true,
			"on_done": func():
				_spawn_float_text(pos + Vector3(0, 1.8, 0), "回响二爆!", Color("#bf4b28"))
				_trigger_explosion(pos, float(rw["radius"]) + 0.6, int(round(float(dmg) * 0.85)), float(rw["knockback"]), Color("#e85d35"))
		})

func _trigger_explosion(cx: Vector3, radius: float, damage: int, knockback: float, color: Color) -> void:
	_shake = minf(0.85, _shake + 0.42)
	_hitstop = 0.035
	if _sfx:
		_sfx.play("chain" if _chain_combo > 0 else "boom", 1.0 + _chain_combo * 0.12)
	_spawn_blast_fx(cx, radius, color)
	_damage_area(cx, radius, damage, knockback)

	# 波及常驻物（炸药桶连锁殉爆 / 伪装炸箱 / 诱爆地雷）
	for pi in range(_props.size() - 1, -1, -1):
		var prop: Dictionary = _props[pi]
		if prop["pos"].distance_to(cx) <= radius + 0.8:
			if prop["kind"] == "barrel" or prop["kind"] == "mine" or prop.get("explosive_crate", false):
				_detonate_prop(pi)
			elif prop["kind"] == "crate":
				prop["node"].queue_free()
				_props.remove_at(pi)
				_spawn_float_text(prop["pos"] + Vector3(0, 1.2, 0), "木箱碎裂", Color("#a86b3c"))

func _detonate_prop(prop_idx: int) -> void:
	if prop_idx < 0 or prop_idx >= _props.size():
		return
	var prop: Dictionary = _props[prop_idx]
	_props.remove_at(prop_idx)
	if is_instance_valid(prop["node"]):
		prop["node"].queue_free()
	_chain_combo += 1
	_run.run_stats["chain_explosions"] += 1
	_effects.append({
		"type": "delay", "t": 0.0, "dur": 0.14, "blocking": true,
		"on_done": func():
			_spawn_float_text(prop["pos"] + Vector3(0, 1.8, 0), "连锁殉爆 ×%d!" % _chain_combo, Color("#d9483b"))
			_trigger_explosion(prop["pos"] + Vector3(0, 0.5, 0), float(prop["radius"]), int(prop["damage"]), float(prop["knockback"]), Color("#e85d35"))
	})

func _damage_area(cx: Vector3, radius: float, damage: int, knockback: float) -> void:
	for u in (_player_units + _enemy_units):
		if not u["alive"]:
			continue
		var u_pos: Vector3 = u["pos"]
		var dist: float = (u_pos + Vector3(0, 0.7, 0)).distance_to(cx)
		if dist <= radius:
			var falloff := maxf(0.32, 1.0 - dist / radius)
			var dmg := int(round(float(damage) * falloff))
			var dir: Vector3 = u["pos"] - cx
			dir.y = 0.0
			if dir.length() < 0.05: dir = Vector3.RIGHT
			dir = dir.normalized()
			var kb_mult := 0.45 if u.get("heavy_armor", false) else 1.0
			var push := dir * (knockback * falloff * kb_mult) + Vector3(0.0, (knockback * 0.65 * falloff + 4.8) * kb_mult, 0.0)
			_damage_unit(u, dmg, push)

func _damage_unit(u: Dictionary, dmg: int, push: Vector3) -> void:
	if not u["alive"]:
		return
	u["hp"] = int(u["hp"]) - dmg
	u["vel"] += push
	u["grounded"] = false
	u["vis"].trigger_knockback_tumble()
	_spawn_float_text(u["pos"] + Vector3(0, 2.0, 0), "-%d" % dmg, UiTheme.C_RED if u["team"] == "enemy" else UiTheme.C_BLUE)
	if int(u["hp"]) <= 0:
		_kill_unit(u, false)

func _kill_unit(u: Dictionary, drowned: bool) -> void:
	if not u["alive"]:
		return
	u["alive"] = false
	u["hp"] = 0
	u["vis"].visible = false
	if u["team"] == "enemy":
		_run.run_stats["enemies_killed"] += 1
	if drowned:
		if _sfx: _sfx.play("splash")
		_spawn_blast_fx(Vector3(u["pos"].x, 0.1, u["pos"].z), 1.8, Color("#9ce0f5"))
		_spawn_float_text(Vector3(u["pos"].x, 1.4, u["pos"].z), "落水阵亡!", Color("#245b7d"))
	else:
		_spawn_float_text(u["pos"] + Vector3(0, 1.8, 0), "阵亡!", UiTheme.C_INK)

	# 亡语自爆破规框检测
	if u["team"] == "player" and _run.unit_has_modifier(int(u["slot_idx"]), "death_bomb"):
		_trigger_explosion(Vector3(u["pos"].x, maxf(1.0, u["pos"].y), u["pos"].z), 4.0, 48, 10.0, Color("#4d443e"))

func _spawn_blast_fx(pos: Vector3, radius: float, color: Color) -> void:
	var mi := MeshInstance3D.new()
	var sph := SphereMesh.new()
	sph.radius = 1.0
	sph.height = 2.0
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(color.r, color.g, color.b, 0.8)
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mi.mesh = sph
	mi.material_override = mat
	mi.position = pos
	_fx_root.add_child(mi)
	_effects.append({"type": "blast_sphere", "node": mi, "mat": mat, "radius": radius, "t": 0.0, "dur": 0.34})

	# 像素火星碎块粒子
	for _k in range(7):
		var cmi := MeshInstance3D.new()
		var box := BoxMesh.new()
		box.size = Vector3.ONE * randf_range(0.16, 0.28)
		var cmat := StandardMaterial3D.new()
		cmat.albedo_color = color.lightened(0.25)
		cmat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		cmi.mesh = box
		cmi.material_override = cmat
		cmi.position = pos
		_fx_root.add_child(cmi)
		var vel := Vector3(randf_range(-5.5, 5.5), randf_range(4.5, 9.5), randf_range(-5.5, 5.5))
		_effects.append({"type": "chunk", "node": cmi, "vel": vel, "t": 0.0, "dur": 0.45})

func _spawn_float_text(world_pos: Vector3, txt: String, color: Color) -> void:
	_effects.append({"type": "text", "pos": world_pos, "text": txt, "color": color, "t": 0.0, "dur": 1.05})

func _find_nearest_enemy(origin: Vector3, exclude_uid: int) -> Dictionary:
	var best := {}
	var best_d := 999.0
	for en in _enemy_units:
		if en["alive"] and int(en["uid"]) != exclude_uid:
			var en_pos: Vector3 = en["pos"]
			var d: float = en_pos.distance_to(origin)
			if d < best_d:
				best_d = d
				best = en
	return best

# ---------------- 敌方同步高速行动 ----------------
func _start_enemy_turn() -> void:
	_turn = "enemy"
	_refresh_hud()
	var alive_en := _enemy_units.filter(func(e): return e["alive"])
	var alive_pl := _player_units.filter(func(p): return p["alive"])
	if alive_en.is_empty() or alive_pl.is_empty():
		return

	var volley_count := mini(alive_en.size(), 1 if _run.encounter_type == "normal" else 2)
	var w_cherry: Dictionary = GameData.get_weapons()["cherry"].duplicate(true)
	w_cherry["color"] = UiTheme.C_BLUE
	for i in range(volley_count):
		var en: Dictionary = alive_en[i]
		var target: Dictionary = alive_pl.pick_random()
		# 同步微跳调整
		en["vel"] = Vector3(randf_range(-1.2, 1.2), 5.5, randf_range(-1.2, 1.2))
		en["grounded"] = false
		en["vis"].trigger_jump_stretch()

		var err := Vector3(randf_range(-1.5, 1.5), 0.0, randf_range(-1.5, 1.5))
		var en_pos: Vector3 = en["pos"]
		var tgt_pos: Vector3 = target["pos"]
		var start: Vector3 = en_pos + Vector3(0.0, 1.35, 0.0)
		var vel := Ballistics3D.solve_throw_velocity(start, tgt_pos + err, 21.0, 18.0, 0.15)
		var ew: Dictionary = w_cherry.duplicate(true)
		ew["damage"] = 34 if en["is_boss"] else (20 + _run.chapter * 3)
		ew["radius"] = 2.6
		_spawn_projectile(start, vel, ew, int(en["uid"]), false)
	if _sfx: _sfx.play("throw", 0.85)

func _check_battle_end() -> bool:
	var alive_pl := _player_units.filter(func(p): return p["alive"])
	var alive_en := _enemy_units.filter(func(e): return e["alive"])
	if alive_pl.is_empty():
		_active = false
		battle_lost.emit()
		return true
	if alive_en.is_empty():
		_active = false
		if _sfx: _sfx.play("win")
		var dead_uids: Array = []
		for p in _player_units:
			if not p["alive"]:
				dead_uids.append(int(p["uid"]))
		battle_won.emit(dead_uids)
		return true
	return false

# ---------------- 3D 实时瞄准预览 & 2D 血条/飘字投影 ----------------
func _rebuild_preview_3d() -> void:
	_clear_children(_preview_root)
	if _turn != "player" or not _hover_valid:
		return
	var u := _get_selected_unit()
	if u.is_empty():
		return

	if _action_mode == "jump" and _jumps_left > 0:
		var vel := Ballistics3D.solve_throw_velocity(u["pos"], _hover_world, 15.5, 22.0, 0.25)
		var sim := Ballistics3D.simulate_arc(u["pos"], vel, 22.0, _islands, _heights, 75)
		_draw_arc_dots(sim["points"], UiTheme.C_BLUE, sim["end"], 0.7)
		return

	var w_list := _get_current_resolved_weapons()
	if w_list.is_empty():
		return
	var rw: Dictionary = w_list[clampi(_selected_weapon_idx, 0, w_list.size() - 1)]
	var mode: String = rw["mode"]
	if mode == GameData.MODE_THROW:
		var u_pos: Vector3 = u["pos"]
		var start: Vector3 = u_pos + Vector3(0.0, 1.35, 0.0)
		var vel := Ballistics3D.solve_throw_velocity(start, _hover_world, float(rw["max_speed"]), float(rw["gravity"]), _arc_boost)
		var sim := Ballistics3D.simulate_arc(start, vel, float(rw["gravity"]), _islands, _heights, 95)
		_draw_arc_dots(sim["points"], rw["color"], sim["end"], float(rw["radius"]))
	elif mode == GameData.MODE_POINT:
		_draw_ring_3d(_hover_world + Vector3(0, 0.08, 0), float(rw["radius"]), UiTheme.C_RED)
		var beam := MeshInstance3D.new()
		var cyl := CylinderMesh.new()
		cyl.top_radius = 0.06
		cyl.bottom_radius = 0.06
		cyl.height = 14.0
		var mat := StandardMaterial3D.new()
		mat.albedo_color = Color(0.95, 0.28, 0.22, 0.7)
		mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		beam.mesh = cyl
		beam.material_override = mat
		beam.position = _hover_world + Vector3(0.0, 7.0, 0.0)
		_preview_root.add_child(beam)
	elif mode == GameData.MODE_PLACE:
		_draw_ring_3d(u["pos"] + Vector3(0, 0.08, 0), float(rw.get("place_range", 7.5)), Color("#a86b3c"))
		_draw_ring_3d(_hover_world + Vector3(0, 0.08, 0), 0.7, Color("#ffe27a"))

func _draw_arc_dots(pts: Array, color: Color, end_pt: Vector3, ring_r: float) -> void:
	var mat := StandardMaterial3D.new()
	mat.albedo_color = color
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	var sph := SphereMesh.new()
	sph.radius = 0.13
	sph.height = 0.26
	for i in range(0, pts.size(), 3):
		var mi := MeshInstance3D.new()
		mi.mesh = sph
		mi.material_override = mat
		mi.position = pts[i]
		_preview_root.add_child(mi)
	_draw_ring_3d(end_pt + Vector3(0, 0.08, 0), ring_r, color)

func _draw_ring_3d(pos: Vector3, radius: float, color: Color) -> void:
	var mi := MeshInstance3D.new()
	var t := TorusMesh.new()
	t.inner_radius = maxf(0.1, radius - 0.12)
	t.outer_radius = radius
	t.rings = 24
	t.ring_segments = 6
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(color.r, color.g, color.b, 0.85)
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mi.mesh = t
	mi.material_override = mat
	mi.position = pos
	_preview_root.add_child(mi)

func _draw_2d_overlay() -> void:
	var font := ThemeDB.fallback_font
	for u in (_player_units + _enemy_units):
		if not u["alive"]:
			continue
		var sp := _cam.unproject_position(u["pos"] + Vector3(0, 2.05 if not u["is_boss"] else 2.65, 0))
		var is_sel: bool = (u["team"] == "player" and int(u["uid"]) == _selected_uid)
		# 32x6 像素风小血条（选中或受伤或敌方常显）
		if is_sel or u["team"] == "enemy" or int(u["hp"]) < int(u["max_hp"]):
			var bw := 42.0 if u["is_boss"] else 34.0
			var bh := 6.0
			var r := Rect2(sp.x - bw * 0.5, sp.y, bw, bh)
			_overlay_2d.draw_rect(r.grow(1.5), Color("#211b16"))
			_overlay_2d.draw_rect(r, Color("#594f44"))
			var ratio := clampf(float(u["hp"]) / maxf(1.0, float(u["max_hp"])), 0.0, 1.0)
			_overlay_2d.draw_rect(Rect2(r.position, Vector2(bw * ratio, bh)), UiTheme.C_RED if u["team"] == "player" else UiTheme.C_BLUE)
		_overlay_2d.draw_string(font, sp + Vector2(-14, -4), u["name"], HORIZONTAL_ALIGNMENT_LEFT, -1, 12, Color("#241e19"))

	for ef in _effects:
		if ef["type"] == "text":
			var p := clampf(float(ef["t"]) / float(ef["dur"]), 0.0, 1.0)
			var sp := _cam.unproject_position(ef["pos"]) + Vector2(-28, -p * 34.0)
			var col: Color = ef["color"]
			col.a = 1.0 - p * 0.8
			_overlay_2d.draw_string(font, sp + Vector2(1, 1), ef["text"], HORIZONTAL_ALIGNMENT_LEFT, -1, 14, Color(0.1, 0.08, 0.06, col.a))
			_overlay_2d.draw_string(font, sp, ef["text"], HORIZONTAL_ALIGNMENT_LEFT, -1, 14, col)

func _clear_children(n: Node) -> void:
	for c in n.get_children():
		c.queue_free()
