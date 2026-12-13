class_name UiTheme
extends RefCounted

# 像素斜面浮雕（Beveled Pixel）统一样式工厂，对齐本作 UI 设计语言

const C_DESK := Color("#dfd6c3")
const C_PANEL := Color("#f5efe2")
const C_PANEL_DEEP := Color("#e4dac4")
const C_INK := Color("#26201a")
const C_MUTED := Color("#665a4d")
const C_BORDER := Color("#362d24")
const C_RED := Color("#cf4336")
const C_BLUE := Color("#2e6eb0")
const C_GOLD := Color("#c78a22")
const C_GREEN := Color("#468742")

static func make_panel_style(bg: Color = C_PANEL, border: Color = C_BORDER, radius: int = 6, border_w: int = 2) -> StyleBoxFlat:
	var sb := StyleBoxFlat.new()
	sb.bg_color = bg
	sb.border_color = border
	sb.set_border_width_all(border_w)
	sb.set_corner_radius_all(radius)
	sb.shadow_color = Color(0.15, 0.12, 0.09, 0.35)
	sb.shadow_size = 0
	sb.shadow_offset = Vector2(0, 3)
	sb.content_margin_left = 10
	sb.content_margin_right = 10
	sb.content_margin_top = 8
	sb.content_margin_bottom = 8
	return sb

static func make_frame_pill_style(bg: Color, is_locked: bool, wrap_side: String = "none") -> StyleBoxFlat:
	var sb := StyleBoxFlat.new()
	sb.bg_color = bg
	sb.border_color = Color("#ffe08a") if is_locked else C_BORDER
	sb.set_border_width_all(3 if is_locked else 2)
	var r_left := 2 if wrap_side == "right_part" else 10
	var r_right := 2 if wrap_side == "left_part" else 10
	sb.corner_radius_top_left = r_left
	sb.corner_radius_bottom_left = r_left
	sb.corner_radius_top_right = r_right
	sb.corner_radius_bottom_right = r_right
	sb.shadow_color = Color(0.12, 0.10, 0.08, 0.4)
	sb.shadow_offset = Vector2(0, 2)
	sb.content_margin_left = 8
	sb.content_margin_right = 8
	sb.content_margin_top = 5
	sb.content_margin_bottom = 5
	return sb

static func style_button(btn: Button, bg: Color = Color("#f2ead7"), fg: Color = C_INK) -> void:
	btn.focus_mode = Control.FOCUS_NONE
	btn.add_theme_color_override("font_color", fg)
	btn.add_theme_color_override("font_hover_color", fg)
	btn.add_theme_color_override("font_pressed_color", fg)
	btn.add_theme_color_override("font_disabled_color", Color(fg.r, fg.g, fg.b, 0.45))
	var normal := make_panel_style(bg, C_BORDER, 5, 2)
	normal.content_margin_left = 10
	normal.content_margin_right = 10
	normal.content_margin_top = 5
	normal.content_margin_bottom = 5
	var hover := normal.duplicate()
	hover.bg_color = bg.lightened(0.08)
	var pressed := normal.duplicate()
	pressed.bg_color = bg.darkened(0.08)
	pressed.shadow_offset = Vector2(0, 0)
	var disabled := normal.duplicate()
	disabled.bg_color = bg.darkened(0.15)
	btn.add_theme_stylebox_override("normal", normal)
	btn.add_theme_stylebox_override("hover", hover)
	btn.add_theme_stylebox_override("pressed", pressed)
	btn.add_theme_stylebox_override("disabled", disabled)

static func make_icon_rect(icon_key: String, sz: int = 20) -> TextureRect:
	var tr := TextureRect.new()
	tr.texture = PixelIcons.get_icon(icon_key)
	tr.custom_minimum_size = Vector2(sz, sz)
	tr.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	tr.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	tr.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	return tr
