class_name PawnVisual3D
extends Node3D

# 统一 3D 棋子表现（球形头 + 圆台身 + 卡通暗色描边壳 + 软体挤压拉伸 + 被炸倒爬起 + 附件标识）

var body_root: Node3D
var head_mesh: MeshInstance3D
var torso_mesh: MeshInstance3D
var crown_mesh: MeshInstance3D
var select_ring: MeshInstance3D
var attach_root: Node3D

var _base_color: Color = Color("#cf4336")
var _squash_vec: Vector3 = Vector3.ONE
var _squash_vel: Vector3 = Vector3.ZERO
var _tumble_angle: float = 0.0
var _tumble_vel: float = 0.0
var _idle_phase: float = 0.0
var _highlight: bool = false

func setup(team_color: Color, pawn_scale: float = 1.0, is_boss: bool = false) -> void:
	_base_color = team_color
	_idle_phase = randf() * TAU
	scale = Vector3.ONE * pawn_scale

	body_root = Node3D.new()
	add_child(body_root)

	var mat := StandardMaterial3D.new()
	mat.albedo_color = team_color
	mat.roughness = 0.72
	mat.specular_mode = BaseMaterial3D.SPECULAR_TOON
	mat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON

	var outline_mat := StandardMaterial3D.new()
	outline_mat.albedo_color = Color("#211b16")
	outline_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	outline_mat.cull_mode = BaseMaterial3D.CULL_FRONT

	# 1. 圆台身（上窄下宽经典棋子造型）
	var cyl := CylinderMesh.new()
	cyl.top_radius = 0.23
	cyl.bottom_radius = 0.42
	cyl.height = 0.92
	cyl.radial_segments = 14

	torso_mesh = MeshInstance3D.new()
	torso_mesh.mesh = cyl
	torso_mesh.material_override = mat
	torso_mesh.position = Vector3(0.0, 0.46, 0.0)
	torso_mesh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	body_root.add_child(torso_mesh)

	var torso_out := MeshInstance3D.new()
	torso_out.mesh = cyl
	torso_out.material_override = outline_mat
	torso_out.scale = Vector3(1.11, 1.05, 1.11)
	torso_out.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	torso_mesh.add_child(torso_out)

	# 2. 球形头
	var sph := SphereMesh.new()
	sph.radius = 0.35
	sph.height = 0.70
	sph.radial_segments = 14
	sph.rings = 8

	head_mesh = MeshInstance3D.new()
	head_mesh.mesh = sph
	head_mesh.material_override = mat
	head_mesh.position = Vector3(0.0, 1.22, 0.0)
	head_mesh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	body_root.add_child(head_mesh)

	var head_out := MeshInstance3D.new()
	head_out.mesh = sph
	head_out.material_override = outline_mat
	head_out.scale = Vector3.ONE * 1.10
	head_out.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	head_mesh.add_child(head_out)

	# 3. 落地阴影圆盘
	var sh_cyl := CylinderMesh.new()
	sh_cyl.top_radius = 0.46
	sh_cyl.bottom_radius = 0.46
	sh_cyl.height = 0.02
	var sh_mat := StandardMaterial3D.new()
	sh_mat.albedo_color = Color(0.12, 0.10, 0.08, 0.35)
	sh_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	sh_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	var sh := MeshInstance3D.new()
	sh.mesh = sh_cyl
	sh.material_override = sh_mat
	sh.position = Vector3(0.0, 0.02, 0.0)
	sh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(sh)

	# 4. 选中脚底光环
	var ring_mesh := TorusMesh.new()
	ring_mesh.inner_radius = 0.50
	ring_mesh.outer_radius = 0.62
	ring_mesh.rings = 16
	ring_mesh.ring_segments = 6
	var ring_mat := StandardMaterial3D.new()
	ring_mat.albedo_color = Color("#ffe27a")
	ring_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	select_ring = MeshInstance3D.new()
	select_ring.mesh = ring_mesh
	select_ring.material_override = ring_mat
	select_ring.position = Vector3(0.0, 0.06, 0.0)
	select_ring.visible = false
	add_child(select_ring)

	# 5. Boss 金色王冠（简洁几何锚点变种）
	if is_boss:
		var cr := CylinderMesh.new()
		cr.top_radius = 0.34
		cr.bottom_radius = 0.24
		cr.height = 0.24
		cr.radial_segments = 6
		var cr_mat := StandardMaterial3D.new()
		cr_mat.albedo_color = Color("#f2c144")
		cr_mat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON
		crown_mesh = MeshInstance3D.new()
		crown_mesh.mesh = cr
		crown_mesh.material_override = cr_mat
		crown_mesh.position = Vector3(0.0, 1.66, 0.0)
		body_root.add_child(crown_mesh)

	# 6. 单体直挂物件 3D 挂点（挂载在棋子身侧的小徽章方块）
	attach_root = Node3D.new()
	attach_root.position = Vector3(0.0, 0.55, 0.0)
	body_root.add_child(attach_root)

func set_attachments_visual(attachments: Array) -> void:
	if attach_root == null:
		return
	for ch in attach_root.get_children():
		ch.queue_free()
	var count := attachments.size()
	for i in range(count):
		var att: Dictionary = attachments[i]
		var box := BoxMesh.new()
		box.size = Vector3(0.24, 0.24, 0.24)
		var mat := StandardMaterial3D.new()
		mat.albedo_color = att.get("color", Color("#f2c144"))
		mat.diffuse_mode = BaseMaterial3D.DIFFUSE_TOON
		var mi := MeshInstance3D.new()
		mi.mesh = box
		mi.material_override = mat
		var angle := (float(i) / maxf(1.0, float(count))) * TAU + 0.5
		mi.position = Vector3(cos(angle) * 0.54, 0.08 + i * 0.14, sin(angle) * 0.54)
		attach_root.add_child(mi)

func set_selected(sel: bool) -> void:
	_highlight = sel
	if select_ring:
		select_ring.visible = sel

func trigger_jump_stretch() -> void:
	_squash_vec = Vector3(0.76, 1.38, 0.76)

func trigger_land_squash() -> void:
	_squash_vec = Vector3(1.32, 0.68, 1.32)

func trigger_knockback_tumble() -> void:
	_tumble_angle = 1.25
	_tumble_vel = -2.2
	_squash_vec = Vector3(1.24, 0.76, 1.24)

func _process(delta: float) -> void:
	if body_root == null:
		return
	_idle_phase += delta * 3.0
	# 弹簧阻尼恢复软体挤压拉伸
	var k := 160.0
	var d := 14.0
	var acc := (Vector3.ONE - _squash_vec) * k - _squash_vel * d
	_squash_vel += acc * delta
	_squash_vec += _squash_vel * delta

	# 被炸倒 → 一个猛子弹性爬起
	if absf(_tumble_angle) > 0.01 or absf(_tumble_vel) > 0.01:
		var t_acc := -_tumble_angle * 48.0 - _tumble_vel * 7.5
		_tumble_vel += t_acc * delta
		_tumble_angle += _tumble_vel * delta
	else:
		_tumble_angle = 0.0

	var breathe := 1.0 + sin(_idle_phase) * 0.025
	body_root.scale = Vector3(_squash_vec.x, _squash_vec.y * breathe, _squash_vec.z)
	body_root.rotation.z = _tumble_angle
	if select_ring and select_ring.visible:
		select_ring.rotation.y += delta * 2.2
	if attach_root:
		attach_root.rotation.y += delta * 1.4
