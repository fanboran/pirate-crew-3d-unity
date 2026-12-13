class_name Ballistics3D
extends RefCounted

# 3D 弹道统一真源（预览轨迹与实弹飞行消费同一套半隐式欧拉积分与地形采样）

const STEP_DT := 0.025
const WATER_Y := 0.0

# 由起点、目标点和仰角/最大初速自然解出 3D 投掷初速（严格受高度差影响：高打低更远、低打高更近）
static func solve_throw_velocity(start: Vector3, target: Vector3, max_speed: float, gravity: float, arc_boost: float = 0.0) -> Vector3:
	var delta := target - start
	var horiz := Vector3(delta.x, 0.0, delta.z)
	var dist := horiz.length()
	if dist < 0.05:
		return Vector3(0.0, max_speed * 0.65, 0.0)
	var dir := horiz / dist
	# 根据水平距离 + 仰角微调估算理想飞行时间，然后用物理上限裁剪总速度
	var base_time := clampf(dist / (max_speed * 0.72) + arc_boost * 0.28, 0.32, 2.35)
	var vx := dist / base_time
	var vy := (delta.y + 0.5 * gravity * base_time * base_time) / base_time
	var vel := dir * vx + Vector3(0.0, vy, 0.0)
	if vel.length() > max_speed:
		# 超出物理初速上限时按自然射程截断（高打低飞更远，低打高自然够不到）
		vel = vel.normalized() * max_speed
	return vel

# 查询 XZ 点是否在某座浮岛上；返回 {hit: bool, y: float, island_idx: int}
static func sample_ground(pos_xz: Vector2, islands: Array, heights: Array) -> Dictionary:
	for i in range(islands.size()):
		var isl: Vector4 = islands[i] # x=cx, y=cz, z=sx, w=sz
		var half_x := isl.z * 0.5
		var half_z := isl.w * 0.5
		if absf(pos_xz.x - isl.x) <= half_x and absf(pos_xz.y - isl.y) <= half_z:
			return {"hit": true, "y": float(heights[i]), "island_idx": i}
	return {"hit": false, "y": WATER_Y, "island_idx": -1}

# 与实弹完全同源的 3D 轨迹积分（供预览虚线和 AI 评估直接调用）
static func simulate_arc(start: Vector3, init_vel: Vector3, gravity: float, islands: Array, heights: Array, max_steps: int = 120) -> Dictionary:
	var pts: Array[Vector3] = [start]
	var p := start
	var v := init_vel
	var hit_water := false
	var hit_ground := false
	for _i in range(max_steps):
		var prev_p := p
		v.y -= gravity * STEP_DT
		p += v * STEP_DT
		pts.append(p)
		var g := sample_ground(Vector2(p.x, p.z), islands, heights)
		if g["hit"] and prev_p.y >= float(g["y"]) - 0.15 and p.y <= float(g["y"]):
			p.y = float(g["y"])
			pts[pts.size() - 1] = p
			hit_ground = true
			break
		if g["hit"] and p.y < float(g["y"]) - 0.15 and p.y > WATER_Y:
			# 撞到岛屿侧壁
			hit_ground = true
			break
		if p.y <= WATER_Y:
			p.y = WATER_Y
			pts[pts.size() - 1] = p
			hit_water = true
			break
	return {"points": pts, "end": p, "hit_ground": hit_ground, "hit_water": hit_water}
