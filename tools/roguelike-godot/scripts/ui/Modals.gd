class_name Modals
extends Control

# 武器构筑树质变弹窗 & 局外解锁图鉴弹窗

signal evolution_changed()

var _overlay: ColorRect
var _panel: PanelContainer
var _title_lbl: Label
var _body_box: VBoxContainer
var _sfx: SfxSynth

func setup(sfx: SfxSynth) -> void:
	_sfx = sfx
	visible = false
	set_anchors_preset(Control.PRESET_FULL_RECT)
	mouse_filter = Control.MOUSE_FILTER_STOP

	_overlay = ColorRect.new()
	_overlay.set_anchors_preset(Control.PRESET_FULL_RECT)
	_overlay.color = Color(0.11, 0.09, 0.07, 0.62)
	add_child(_overlay)

	var center := CenterContainer.new()
	center.set_anchors_preset(Control.PRESET_FULL_RECT)
	add_child(center)

	_panel = PanelContainer.new()
	_panel.custom_minimum_size = Vector2(640, 0)
	_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(UiTheme.C_PANEL, UiTheme.C_BORDER, 8, 3))
	center.add_child(_panel)

	var vbox := VBoxContainer.new()
	vbox.add_theme_constant_override("separation", 10)
	_panel.add_child(vbox)

	var head := HBoxContainer.new()
	vbox.add_child(head)
	_title_lbl = Label.new()
	_title_lbl.add_theme_color_override("font_color", UiTheme.C_INK)
	_title_lbl.add_theme_font_size_override("font_size", 18)
	_title_lbl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(_title_lbl)

	var close_btn := Button.new()
	close_btn.text = "关闭"
	UiTheme.style_button(close_btn, Color("#e8dac0"))
	close_btn.pressed.connect(close_modal)
	head.add_child(close_btn)

	var scroll := ScrollContainer.new()
	scroll.custom_minimum_size = Vector2(610, 380)
	vbox.add_child(scroll)

	_body_box = VBoxContainer.new()
	_body_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_body_box.add_theme_constant_override("separation", 8)
	scroll.add_child(_body_box)

func close_modal() -> void:
	visible = false
	if _sfx:
		_sfx.play("click")

func open_weapon_tree(run: RunState, frame: Dictionary, allow_free_toggle: bool = true) -> void:
	for c in _body_box.get_children():
		c.queue_free()
	var wdb := GameData.get_weapons()
	var w: Dictionary = wdb[frame["weapon_id"]]
	_title_lbl.text = "%s · 构筑树质变分支" % w["name"]

	var hint := Label.new()
	hint.text = "基础形态：%s（点击分支可预览/切换使用方式级质变与常数强化）" % w["desc"]
	hint.add_theme_color_override("font_color", UiTheme.C_MUTED)
	hint.add_theme_font_size_override("font_size", 13)
	hint.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_body_box.add_child(hint)

	for node in w.get("tree", []):
		var owned: bool = frame["evolutions"].has(node["id"])
		var row_panel := PanelContainer.new()
		var bg := Color("#dff0d8") if owned else Color("#faf5e8")
		row_panel.add_theme_stylebox_override("panel", UiTheme.make_panel_style(bg, UiTheme.C_BORDER, 6, 2))
		_body_box.add_child(row_panel)

		var hbox := HBoxContainer.new()
		hbox.add_theme_constant_override("separation", 10)
		row_panel.add_child(hbox)
		hbox.add_child(UiTheme.make_icon_rect("ui_tree", 24))

		var info := VBoxContainer.new()
		info.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		hbox.add_child(info)

		var name_lbl := Label.new()
		name_lbl.text = "%s  [%s]" % [node["name"], node["tag"]]
		name_lbl.add_theme_color_override("font_color", UiTheme.C_INK)
		name_lbl.add_theme_font_size_override("font_size", 15)
		info.add_child(name_lbl)

		var desc_lbl := Label.new()
		desc_lbl.text = node["desc"]
		desc_lbl.add_theme_color_override("font_color", UiTheme.C_MUTED)
		desc_lbl.add_theme_font_size_override("font_size", 13)
		info.add_child(desc_lbl)

		if allow_free_toggle:
			var act := Button.new()
			act.text = "已激活(取消)" if owned else "激活分支"
			UiTheme.style_button(act, Color("#e4dac4") if owned else UiTheme.C_RED, UiTheme.C_INK if owned else Color.WHITE)
			act.pressed.connect(func():
				run.toggle_evolution(int(frame["fid"]), node["id"], false)
				if _sfx: _sfx.play("slide")
				evolution_changed.emit()
				open_weapon_tree(run, frame, allow_free_toggle)
			)
			hbox.add_child(act)
		else:
			var status := Label.new()
			status.text = "已掌握" if owned else "未点亮"
			status.add_theme_color_override("font_color", UiTheme.C_GREEN if owned else UiTheme.C_MUTED)
			hbox.add_child(status)

	visible = true

func open_codex(run: RunState) -> void:
	for c in _body_box.get_children():
		c.queue_free()
	_title_lbl.text = "局外永久解锁池（武器框 / 破规框 / 单体直挂）"

	var h1 := Label.new()
	h1.text = "一、多格与全队覆盖框"
	h1.add_theme_color_override("font_color", UiTheme.C_INK)
	h1.add_theme_font_size_override("font_size", 15)
	_body_box.add_child(h1)

	var wdb := GameData.get_weapons()
	for t in GameData.get_frame_templates():
		var unlocked: bool = run.meta_unlocks.get(t["tpl_id"], false)
		var icon_key: String = t.get("icon", wdb[t["weapon_id"]]["icon"] if t.has("weapon_id") else "mod_point")
		var desc: String = t.get("desc", wdb[t["weapon_id"]]["desc"] if t.has("weapon_id") else "")
		_add_codex_row(unlocked, icon_key, t["name"], desc, t.get("unlock_hint", "推进闯关解锁"))

	var h2 := Label.new()
	h2.text = "二、单单位直挂物件（挂于棋子本体）"
	h2.add_theme_color_override("font_color", UiTheme.C_INK)
	h2.add_theme_font_size_override("font_size", 15)
	_body_box.add_child(h2)

	for a in GameData.get_unit_attachments():
		var unlocked: bool = run.meta_unlocks.get(a["att_id"], false)
		_add_codex_row(unlocked, a["icon"], a["name"], a["desc"], a.get("unlock_hint", "推进闯关解锁"))

	visible = true

func _add_codex_row(unlocked: bool, icon_key: String, title: String, desc: String, hint: String) -> void:
	var p := PanelContainer.new()
	p.add_theme_stylebox_override("panel", UiTheme.make_panel_style(Color("#faf5e8") if unlocked else Color("#ddd4c2"), UiTheme.C_BORDER, 5, 2))
	_body_box.add_child(p)
	var hb := HBoxContainer.new()
	hb.add_theme_constant_override("separation", 10)
	p.add_child(hb)
	hb.add_child(UiTheme.make_icon_rect(icon_key if unlocked else "ui_lock", 22))

	var vb := VBoxContainer.new()
	vb.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	hb.add_child(vb)
	var l1 := Label.new()
	l1.text = title
	l1.add_theme_color_override("font_color", UiTheme.C_INK if unlocked else UiTheme.C_MUTED)
	l1.add_theme_font_size_override("font_size", 14)
	vb.add_child(l1)
	var l2 := Label.new()
	l2.text = desc if unlocked else ("未解锁条件：" + hint)
	l2.add_theme_color_override("font_color", UiTheme.C_MUTED)
	l2.add_theme_font_size_override("font_size", 12)
	vb.add_child(l2)

	var st := Label.new()
	st.text = "已解锁" if unlocked else "锁定"
	st.add_theme_color_override("font_color", UiTheme.C_GREEN if unlocked else UiTheme.C_MUTED)
	st.add_theme_font_size_override("font_size", 13)
	hb.add_child(st)
