class_name RunState
extends RefCounted

# 纯数据与规则引擎（可完全无头单元测试）
# 严格实现：
# 1. 固定槽位横排棋子 + 首尾循环多格覆盖框 + 全队框
# 2. 单单位物件直接挂载在棋子本体上（换位随人走、永死随人毁）
# 3. 弹药三态：无限 / 每把限量（每关恢复）/ 总数限量（用完即销毁，绝不留 0 发空壳）
# 4. 复活额度槽 + 重骰博弈 + 3章×4关路线门 + 整备工坊 + 局外解锁持久化

const META_SAVE_PATH := "user://checkers_brawl_rl_meta_v1.json"
const MAX_UNITS := 6
const MAX_ATTACHMENTS_PER_UNIT := 3

var chapter: int = 1
var stage: int = 1
var theme_id: String = "cloud"
var encounter_type: String = "normal" # "normal" | "elite" | "boss" | "workshop"
var max_revive: int = 10
var revive_left: int = 10

var next_uid: int = 1
var next_fid: int = 1
var next_aid: int = 1

# units: Array of { uid, name, max_hp, attachments: Array[att_inst] }
var units: Array = []
# frames: ONLY multi-slot ('span') & 'team' frames live on top tracks!
# { fid, tpl_id, kind, weapon_id, mod_id, name, icon, scope, width, start, locked, color,
#   ammo_type, max_ammo, ammo, desc, evolutions: Array[String] }
var frames: Array = []

var meta_unlocks: Dictionary = {}
var recent_unlocks: Array[String] = []
var current_rewards: Array = []
var current_doors: Array = []
var reroll_used: bool = false
var run_stats: Dictionary = {
	"battles_won": 0,
	"enemies_killed": 0,
	"chain_explosions": 0,
	"revives_spent": 0,
	"perm_losses": 0,
}

func _init() -> void:
	load_meta_unlocks()

func load_meta_unlocks() -> void:
	meta_unlocks.clear()
	for t in GameData.get_frame_templates():
		if t.get("unlocked", false):
			meta_unlocks[t["tpl_id"]] = true
	for a in GameData.get_unit_attachments():
		if a.get("unlocked", false):
			meta_unlocks[a["att_id"]] = true
	if FileAccess.file_exists(META_SAVE_PATH):
		var f := FileAccess.open(META_SAVE_PATH, FileAccess.READ)
		if f:
			var parsed = JSON.parse_string(f.get_as_text())
			if typeof(parsed) == TYPE_DICTIONARY:
				for k in parsed.keys():
					if parsed[k]:
						meta_unlocks[k] = true

func save_meta_unlocks() -> void:
	var f := FileAccess.open(META_SAVE_PATH, FileAccess.WRITE)
	if f:
		f.store_string(JSON.stringify(meta_unlocks))

func trigger_unlock(id: String) -> String:
	if meta_unlocks.get(id, false):
		return ""
	meta_unlocks[id] = true
	save_meta_unlocks()
	var t := GameData.find_frame_template(id)
	var disp := ""
	if not t.is_empty():
		disp = t["name"]
	else:
		var a := GameData.find_attachment_template(id)
		if not a.is_empty():
			disp = a["name"]
	if disp != "":
		recent_unlocks.append(disp)
	return disp

func start_new_run() -> void:
	chapter = 1
	stage = 1
	theme_id = "cloud"
	encounter_type = "normal"
	max_revive = 10
	revive_left = 10
	next_uid = 1
	next_fid = 1
	next_aid = 1
	recent_unlocks.clear()
	current_rewards.clear()
	current_doors.clear()
	reroll_used = false
	run_stats = {"battles_won": 0, "enemies_killed": 0, "chain_explosions": 0, "revives_spent": 0, "perm_losses": 0}

	units = [
		_make_unit(),
		_make_unit(),
		_make_unit(),
		_make_unit(),
	]

	# 开局演示单体直挂物件：1号装铁甲护壳（前排抗揍），3号装贴身重锚，4号装急救备件
	attach_to_unit(0, create_attachment_instance("att_armor"))
	attach_to_unit(2, create_attachment_instance("att_personal_anchor"))
	attach_to_unit(3, create_attachment_instance("att_medkit"))

	# 开局演示多格首尾循环覆盖框 + 焊死框 + 破规框 + 总数限量消耗框
	frames = [
		create_frame_instance("f_cherry_team", 0),
		create_frame_instance("f_molotov_3", 2),       # 首尾循环：[3号, 4号, 1号]
		create_frame_instance("f_barrel_2", 0),        # [1号, 2号]
		create_frame_instance("f_battery_3", 1),       # 总数限量 8 节（用完销毁）
		create_frame_instance("m_point_2", 3),         # 首尾循环破规框：[4号, 1号] 抛投变任意选点！
		create_frame_instance("f_anchor_2_lock", 1),   # 焊死 2 格框：[2号, 3号]
	]

func _make_unit() -> Dictionary:
	var uid := next_uid
	next_uid += 1
	return {
		"uid": uid,
		"name": "%d号" % uid,
		"base_hp": 100,
		"attachments": [],
	}

func add_unit() -> bool:
	if units.size() >= MAX_UNITS:
		return false
	units.append(_make_unit())
	return true

func create_frame_instance(tpl_id: String, start_slot: int = 0) -> Dictionary:
	var tpl := GameData.find_frame_template(tpl_id)
	assert(not tpl.is_empty(), "Unknown frame template: " + tpl_id)
	var fid := next_fid
	next_fid += 1
	var weapons := GameData.get_weapons()
	var w_id: String = tpl.get("weapon_id", "")
	var ammo_type := GameData.AMMO_INFINITE
	var max_ammo := 999
	var desc: String = tpl.get("desc", "")
	var icon: String = tpl.get("icon", "")
	if w_id != "":
		var w: Dictionary = weapons[w_id]
		ammo_type = w["ammo_type"]
		max_ammo = int(w["base_ammo"])
		desc = w["desc"]
		icon = w["icon"]
	var count := maxi(1, units.size())
	return {
		"fid": fid,
		"tpl_id": tpl_id,
		"kind": tpl["kind"],
		"weapon_id": w_id,
		"mod_id": tpl.get("mod_id", ""),
		"name": tpl["name"],
		"icon": icon,
		"scope": tpl["scope"],
		"width": int(tpl["width"]),
		"start": ((start_slot % count) + count) % count,
		"locked": bool(tpl.get("locked", false)),
		"color": tpl["color"],
		"ammo_type": ammo_type,
		"max_ammo": max_ammo,
		"ammo": max_ammo,
		"desc": desc,
		"evolutions": [],
	}

func create_attachment_instance(att_id: String) -> Dictionary:
	var tpl := GameData.find_attachment_template(att_id)
	assert(not tpl.is_empty(), "Unknown attachment: " + att_id)
	var aid := next_aid
	next_aid += 1
	return {
		"aid": aid,
		"att_id": att_id,
		"name": tpl["name"],
		"icon": tpl["icon"],
		"kind": tpl["kind"],
		"weapon_id": tpl.get("weapon_id", ""),
		"ammo_type": tpl["ammo_type"],
		"max_ammo": int(tpl["base_ammo"]),
		"ammo": int(tpl["base_ammo"]),
		"color": tpl["color"],
		"desc": tpl["desc"],
		"evolutions": [],
	}

func attach_to_unit(unit_idx: int, att_inst: Dictionary) -> bool:
	if unit_idx < 0 or unit_idx >= units.size():
		return false
	var atts: Array = units[unit_idx]["attachments"]
	if atts.size() >= MAX_ATTACHMENTS_PER_UNIT:
		return false
	atts.append(att_inst)
	return true

func get_unit_max_hp(unit_idx: int) -> int:
	if unit_idx < 0 or unit_idx >= units.size():
		return 100
	var hp: int = int(units[unit_idx]["base_hp"])
	for att in units[unit_idx]["attachments"]:
		if att["att_id"] == "att_armor":
			hp += 40
	return hp

func get_unit_jumps_per_turn(unit_idx: int) -> int:
	var jumps := 1
	if unit_idx >= 0 and unit_idx < units.size():
		for att in units[unit_idx]["attachments"]:
			if att["att_id"] == "att_boots":
				jumps += 1
	return jumps

func unit_has_attachment(unit_idx: int, att_id: String) -> bool:
	if unit_idx < 0 or unit_idx >= units.size():
		return false
	for att in units[unit_idx]["attachments"]:
		if att["att_id"] == att_id:
			return true
	return false

# ---------------- 首尾循环覆盖拓扑 ----------------
func get_covered_indices(frame: Dictionary) -> Array[int]:
	var count := units.size()
	var res: Array[int] = []
	if count <= 0:
		return res
	if frame["scope"] == "team" or int(frame["width"]) >= count:
		for i in range(count):
			res.append(i)
		return res
	var s := ((int(frame["start"]) % count) + count) % count
	for i in range(int(frame["width"])):
		res.append((s + i) % count)
	return res

func get_frames_covering(unit_idx: int) -> Array:
	var list: Array = []
	for f in frames:
		if get_covered_indices(f).has(unit_idx):
			list.append(f)
	return list

func slide_frame(fid: int, delta: int) -> bool:
	if units.size() <= 1:
		return false
	for f in frames:
		if int(f["fid"]) == fid:
			if f["locked"] or f["scope"] == "team" or int(f["width"]) >= units.size():
				return false
			var count := units.size()
			f["start"] = ((int(f["start"]) + delta) % count + count) % count
			return true
	return false

func unlock_frame(fid: int) -> bool:
	for f in frames:
		if int(f["fid"]) == fid and f["locked"]:
			f["locked"] = false
			return true
	return false

# 交换棋子位置：棋子带着自己的直挂单体物件一起动；顶排覆盖框保留在槽位上！
func swap_units(idx_a: int, idx_b: int) -> bool:
	if idx_a == idx_b or idx_a < 0 or idx_b < 0 or idx_a >= units.size() or idx_b >= units.size():
		return false
	var tmp = units[idx_a]
	units[idx_a] = units[idx_b]
	units[idx_b] = tmp
	return true

func unit_has_modifier(unit_idx: int, mod_id: String) -> bool:
	for f in get_frames_covering(unit_idx):
		if f["kind"] == "modifier" and f["mod_id"] == mod_id:
			return true
	return false

# 解析某名棋子当前拥有的全部可用武器（合并：棋子直挂武器物件 + 罩住它的武器框 + 武器构筑树 + 罩住它的破规框 + 直挂被动）
func resolve_unit_weapons(unit_idx: int) -> Array:
	var list: Array = []
	if unit_idx < 0 or unit_idx >= units.size():
		return list
	var weapons_db := GameData.get_weapons()
	var covering := get_frames_covering(unit_idx)
	var mods: Array = []
	for f in covering:
		if f["kind"] == "modifier":
			mods.append(f)

	# 1. 先收集罩住该棋子的武器覆盖框
	for f in covering:
		if f["kind"] == "weapon":
			list.append(_build_resolved_weapon(weapons_db[f["weapon_id"]], f, "frame", unit_idx, mods))
	# 2. 再收集直接挂载在棋子本体上的单单位武器物件
	for att in units[unit_idx]["attachments"]:
		if att["kind"] == "weapon" and att.get("weapon_id", "") != "":
			list.append(_build_resolved_weapon(weapons_db[att["weapon_id"]], att, "attachment", unit_idx, mods))
	return list

func _build_resolved_weapon(base: Dictionary, source: Dictionary, source_type: String, unit_idx: int, mods: Array) -> Dictionary:
	var w := base.duplicate(true)
	w["source_type"] = source_type
	w["source_id"] = int(source["fid"]) if source_type == "frame" else int(source["aid"])
	w["source_name"] = source["name"]
	w["ammo_type"] = source["ammo_type"]
	w["ammo"] = int(source["ammo"])
	w["max_ammo"] = int(source["max_ammo"])
	w["free_ammo"] = (source["ammo_type"] == GameData.AMMO_INFINITE)
	w["active_tags"] = []
	w["split_count"] = int(w.get("split_count", 0))
	w["extra_anchors"] = int(w.get("extra_anchors", 0))
	w["extra_shots"] = int(w.get("extra_shots", 0))
	w["spawn_barrels"] = int(w.get("spawn_barrels", 0))
	w["chain_targets"] = int(w.get("chain_targets", 0))
	w["mirror_count"] = int(w.get("mirror_count", 0))
	w["wave_count"] = int(w.get("wave_count", 1))
	w["fire_segments"] = int(w.get("fire_segments", 0))
	w["place_count"] = int(w.get("place_count", 1))
	w["echo_blast"] = false
	w["bounce_blast"] = false
	w["deploy_barrel"] = false
	w["explode_on_stop"] = false
	w["land_explode"] = false
	w["no_dud"] = false
	w["crit_anchor"] = false
	w["explosive_crate"] = false
	w["water_shock_bonus"] = 0
	w["drop_mine_on_blast"] = false

	# 1. 应用武器构筑树分支
	var evos: Array = source.get("evolutions", [])
	for evo_id in evos:
		for node in base.get("tree", []):
			if node["id"] == evo_id:
				w["active_tags"].append(node["name"])
				var patch: Dictionary = node.get("patch", {})
				if patch.has("mode"): w["mode"] = patch["mode"]
				if patch.has("radius_add"): w["radius"] = float(w["radius"]) + float(patch["radius_add"])
				if patch.has("kb_add"): w["knockback"] = float(w["knockback"]) + float(patch["kb_add"])
				if patch.has("damage_add"): w["damage"] = int(w["damage"]) + int(patch["damage_add"])
				if patch.has("split_add"): w["split_count"] += int(patch["split_add"])
				if patch.has("bounces_add"): w["bounces"] = int(w["bounces"]) + int(patch["bounces_add"])
				if patch.has("bounce_blast"): w["bounce_blast"] = true
				if patch.has("fire_add"): w["fire_segments"] += int(patch["fire_add"])
				if patch.has("spawn_barrels_add"): w["spawn_barrels"] += int(patch["spawn_barrels_add"])
				if patch.has("place_count_add"): w["place_count"] += int(patch["place_count_add"])
				if patch.has("deploy_barrel"): w["deploy_barrel"] = true
				if patch.has("extra_anchors_add"): w["extra_anchors"] += int(patch["extra_anchors_add"])
				if patch.has("explode_on_stop"): w["explode_on_stop"] = true
				if patch.has("chain_add"): w["chain_targets"] += int(patch["chain_add"])
				if patch.has("water_shock_bonus"): w["water_shock_bonus"] += int(patch["water_shock_bonus"])
				if patch.has("land_explode"): w["land_explode"] = true
				if patch.has("mirror_count_add"): w["mirror_count"] += int(patch["mirror_count_add"])
				if patch.has("no_dud"): w["no_dud"] = true
				if patch.has("crit_anchor"): w["crit_anchor"] = true
				if patch.has("extra_shots_add"): w["extra_shots"] += int(patch["extra_shots_add"])
				if patch.has("explosive_crate"): w["explosive_crate"] = true
				if patch.has("wave_count_add"): w["wave_count"] += int(patch["wave_count_add"])

	# 2. 应用罩住该棋子的多格破规框
	for m in mods:
		match m["mod_id"]:
			"force_point":
				if w["mode"] == GameData.MODE_THROW:
					w["mode"] = GameData.MODE_POINT
					w["active_tags"].append("天眼选点")
			"infinite_ammo":
				w["free_ammo"] = true
				w["active_tags"].append("永动免耗")
			"split_plus2":
				w["split_count"] += 2
				w["active_tags"].append("分裂+2")
			"echo_blast":
				w["echo_blast"] = true
				w["active_tags"].append("回响×2")
			"bounce_plus1":
				if w["mode"] == GameData.MODE_THROW:
					w["bounces"] = int(w["bounces"]) + 1
					w["bounce_blast"] = true
					w["active_tags"].append("弹跳+1")

	# 3. 应用直接挂载在棋子本体上的被动单体物件
	if unit_has_attachment(unit_idx, "att_scope"):
		w["max_speed"] = float(w.get("max_speed", 20.0)) + 4.5
		if int(w["damage"]) > 0:
			w["damage"] = int(w["damage"]) + 12
		w["active_tags"].append("目镜+12")
	if unit_has_attachment(unit_idx, "att_fuse"):
		w["drop_mine_on_blast"] = true
		w["active_tags"].append("留雷")

	return w

# 消耗弹药：严格区分「无限」「每把限量（保留等待下关恢复）」「总数限量（归零立即销毁！）」
# 返回 { consumed: bool, destroyed: bool, destroyed_name: String, reloaded_left: bool }
func consume_weapon_use(unit_idx: int, resolved_weapon: Dictionary) -> Dictionary:
	var result := {"consumed": false, "destroyed": false, "destroyed_name": "", "reloaded_left": false}

	# 邻居装填破规框：为左侧紧邻棋子的每把限量武器回弹 +1
	if unit_has_modifier(unit_idx, "neighbor_reload") and units.size() > 1:
		var left_idx := (unit_idx - 1 + units.size()) % units.size()
		for lf in get_frames_covering(left_idx):
			if lf["kind"] == "weapon" and lf["ammo_type"] == GameData.AMMO_PER_BATTLE and int(lf["ammo"]) < int(lf["max_ammo"]):
				lf["ammo"] = int(lf["ammo"]) + 1
				result["reloaded_left"] = true
				break

	if resolved_weapon.get("free_ammo", false):
		return result

	var src_type: String = resolved_weapon["source_type"]
	var src_id: int = int(resolved_weapon["source_id"])

	if src_type == "frame":
		for i in range(frames.size()):
			if int(frames[i]["fid"]) == src_id:
				var f: Dictionary = frames[i]
				if int(f["ammo"]) <= 0:
					return result
				f["ammo"] = int(f["ammo"]) - 1
				result["consumed"] = true
				# 总数限量归零 → 当场销毁，绝不留空壳！
				if f["ammo_type"] == GameData.AMMO_TOTAL_STOCK and int(f["ammo"]) <= 0:
					result["destroyed"] = true
					result["destroyed_name"] = f["name"]
					frames.remove_at(i)
				return result
	elif src_type == "attachment" and unit_idx >= 0 and unit_idx < units.size():
		var atts: Array = units[unit_idx]["attachments"]
		for i in range(atts.size()):
			if int(atts[i]["aid"]) == src_id:
				var a: Dictionary = atts[i]
				if int(a["ammo"]) <= 0:
					return result
				a["ammo"] = int(a["ammo"]) - 1
				result["consumed"] = true
				if a["ammo_type"] == GameData.AMMO_TOTAL_STOCK and int(a["ammo"]) <= 0:
					result["destroyed"] = true
					result["destroyed_name"] = a["name"]
					atts.remove_at(i)
				return result
	return result

func toggle_evolution(fid: int, evo_id: String, force_add: bool = false) -> bool:
	for f in frames:
		if int(f["fid"]) == fid and f["kind"] == "weapon":
			var evos: Array = f["evolutions"]
			if evos.has(evo_id):
				if force_add:
					return false
				evos.erase(evo_id)
				return true
			evos.append(evo_id)
			return true
	return false

# ---------------- 战后结算：回满血 + 恢复每把限量弹药 + 复活额度消耗 / 永久减员 ----------------
func settle_battle_victory(dead_uids: Array) -> Dictionary:
	run_stats["battles_won"] += 1
	reroll_used = false
	var summary := {
		"dead_count": dead_uids.size(),
		"revived_count": 0,
		"medkit_saved": 0,
		"perm_lost_names": [],
		"destroyed_attachments": [],
		"new_unlocks": [],
	}

	# 1. 恢复全部「每把限量」武器弹药（总数限量保持余量不变！）
	for f in frames:
		if f["ammo_type"] == GameData.AMMO_PER_BATTLE:
			f["ammo"] = int(f["max_ammo"])
	for u in units:
		for att in u["attachments"]:
			if att["ammo_type"] == GameData.AMMO_PER_BATTLE:
				att["ammo"] = int(att["max_ammo"])

	# 2. 结算阵亡棋子：急救备件免扣额度（触发后销毁）；否则扣复活额度；额度归零则永久减员并连带销毁其直挂单体物件！
	var perm_lost_uids: Array = []
	for duid in dead_uids:
		var u_idx := _find_unit_index_by_uid(int(duid))
		if u_idx == -1:
			continue
		var u: Dictionary = units[u_idx]
		# 检查是否挂载了单次消耗「急救备件」
		var med_idx := -1
		for ai in range(u["attachments"].size()):
			if u["attachments"][ai]["att_id"] == "att_medkit":
				med_idx = ai
				break
		if med_idx != -1:
			u["attachments"].remove_at(med_idx) # 用完即毁！
			summary["medkit_saved"] += 1
			summary["revived_count"] += 1
		elif revive_left > 0:
			revive_left -= 1
			run_stats["revives_spent"] += 1
			summary["revived_count"] += 1
		else:
			perm_lost_uids.append(int(duid))
			summary["perm_lost_names"].append(u["name"])
			for att in u["attachments"]:
				summary["destroyed_attachments"].append(att["name"])

	# 移除永久减员棋子，重算所有覆盖框起点
	if not perm_lost_uids.is_empty():
		run_stats["perm_losses"] += perm_lost_uids.size()
		var kept: Array = []
		for u in units:
			if not perm_lost_uids.has(int(u["uid"])):
				kept.append(u)
		units = kept
		if units.size() > 0:
			for f in frames:
				f["start"] = int(f["start"]) % units.size()

	# 3. 局外里程碑解锁检测
	var u1 := trigger_unlock("f_dice_2_lock")
	if u1 != "": summary["new_unlocks"].append(u1)
	if run_stats["revives_spent"] > 0:
		var u2 := trigger_unlock("m_martyr_3")
		if u2 != "": summary["new_unlocks"].append(u2)
	if run_stats["chain_explosions"] > 0:
		var u3 := trigger_unlock("m_reload_2_lock")
		if u3 != "": summary["new_unlocks"].append(u3)
	if encounter_type == "boss":
		var u4 := trigger_unlock("f_wave_team")
		if u4 != "": summary["new_unlocks"].append(u4)
	# 若本局使用了构筑树质变或破规框
	var has_rulebreak := false
	for f in frames:
		if f["kind"] == "modifier" or not f["evolutions"].is_empty():
			has_rulebreak = true
			break
	if has_rulebreak:
		var u5 := trigger_unlock("att_personal_dice")
		if u5 != "": summary["new_unlocks"].append(u5)

	generate_rewards()
	generate_next_doors()
	return summary

func _find_unit_index_by_uid(uid: int) -> int:
	for i in range(units.size()):
		if int(units[i]["uid"]) == uid:
			return i
	return -1

# ---------------- 战利品三选一 + 复活额度重骰 + 路线门 ----------------
func generate_rewards() -> void:
	current_rewards.clear()
	var unlocked_frames: Array = []
	for t in GameData.get_frame_templates():
		if meta_unlocks.get(t["tpl_id"], false) and t["tpl_id"] != "f_cherry_team":
			unlocked_frames.append(t)
	var unlocked_atts: Array = []
	for a in GameData.get_unit_attachments():
		if meta_unlocks.get(a["att_id"], false):
			unlocked_atts.append(a)

	# 卡片 1：新武器框或破规覆盖框
	var pool_w := unlocked_frames.filter(func(t): return t["kind"] == "weapon")
	var pool_m := unlocked_frames.filter(func(t): return t["kind"] == "modifier")
	var pick_frame: Dictionary = (pool_m if (encounter_type == "elite" and not pool_m.is_empty()) else pool_w).pick_random()
	current_rewards.append({
		"type": "frame",
		"tpl_id": pick_frame["tpl_id"],
		"title": pick_frame["name"],
		"icon": pick_frame.get("icon", GameData.get_weapons()[pick_frame["weapon_id"]]["icon"] if pick_frame.has("weapon_id") else "mod_point"),
		"tag": ("全队框" if pick_frame["scope"] == "team" else "%d格覆盖框" % int(pick_frame["width"])) + (" · 焊死" if pick_frame.get("locked", false) else " · 可滑移"),
		"desc": pick_frame.get("desc", GameData.get_weapons()[pick_frame["weapon_id"]]["desc"] if pick_frame.has("weapon_id") else ""),
	})

	# 卡片 2：单单位直挂物件 OR 武器构筑树进化
	var evolvable := _get_available_evolutions()
	if not evolvable.is_empty() and (encounter_type == "elite" or encounter_type == "boss" or randf() < 0.55):
		var evo: Dictionary = evolvable.pick_random()
		current_rewards.append({
			"type": "evolution",
			"fid": evo["fid"],
			"evo_id": evo["node"]["id"],
			"title": "进化：%s → %s" % [evo["weapon_name"], evo["node"]["name"]],
			"icon": "ui_tree",
			"tag": evo["node"]["tag"],
			"desc": evo["node"]["desc"],
		})
	else:
		var att: Dictionary = unlocked_atts.pick_random()
		current_rewards.append({
			"type": "attachment",
			"att_id": att["att_id"],
			"title": "单体直挂：%s" % att["name"],
			"icon": att["icon"],
			"tag": "挂于指定棋子本体",
			"desc": att["desc"],
		})

	# 卡片 3：战术补给 / 破规框 / 小队扩编
	if units.size() < MAX_UNITS and randf() < 0.45:
		current_rewards.append({
			"type": "recruit",
			"title": "小队增援 + 备件",
			"icon": "ui_pawn",
			"tag": "+1 横排棋子 · 复活+2",
			"desc": "新增 1 名固定槽位棋子，并恢复 2 点复活额度。",
		})
	elif not pool_m.is_empty() and randf() < 0.55:
		var pm: Dictionary = pool_m.pick_random()
		current_rewards.append({
			"type": "frame",
			"tpl_id": pm["tpl_id"],
			"title": pm["name"],
			"icon": pm["icon"],
			"tag": ("全队破规" if pm["scope"] == "team" else "%d格破规框" % int(pm["width"])) + (" · 焊死" if pm.get("locked", false) else ""),
			"desc": pm["desc"],
		})
	else:
		current_rewards.append({
			"type": "supply",
			"title": "军备整补",
			"icon": "ui_heart",
			"tag": "复活 +3 · 总数弹药 +2",
			"desc": "恢复 3 点复活额度，并为全部总数限量武器补充 +2 发。",
		})

func reroll_rewards() -> bool:
	if reroll_used or revive_left <= 0:
		return false
	revive_left -= 1
	run_stats["revives_spent"] += 1
	reroll_used = true
	generate_rewards()
	return true

func apply_reward(reward: Dictionary, target_unit_idx: int = 0) -> void:
	match reward["type"]:
		"frame":
			frames.append(create_frame_instance(reward["tpl_id"], 0))
		"evolution":
			toggle_evolution(int(reward["fid"]), reward["evo_id"], true)
		"attachment":
			var inst := create_attachment_instance(reward["att_id"])
			if not attach_to_unit(target_unit_idx, inst):
				# 若指定槽满，找第一个有空位的棋子
				for i in range(units.size()):
					if attach_to_unit(i, inst):
						break
		"recruit":
			add_unit()
			revive_left = mini(max_revive, revive_left + 2)
		"supply":
			revive_left = mini(max_revive, revive_left + 3)
			for f in frames:
				if f["ammo_type"] == GameData.AMMO_TOTAL_STOCK:
					f["ammo"] = int(f["ammo"]) + 2
			for u in units:
				for a in u["attachments"]:
					if a["ammo_type"] == GameData.AMMO_TOTAL_STOCK:
						a["ammo"] = int(a["ammo"]) + 2

func _get_available_evolutions() -> Array:
	var res: Array = []
	var wdb := GameData.get_weapons()
	for f in frames:
		if f["kind"] == "weapon":
			var w: Dictionary = wdb[f["weapon_id"]]
			for node in w.get("tree", []):
				if not f["evolutions"].has(node["id"]):
					res.append({"fid": f["fid"], "weapon_name": w["name"], "node": node})
	return res

func generate_next_doors() -> void:
	current_doors.clear()
	var theme_keys := GameData.get_themes().keys()
	var next_stage := stage + 1
	var next_chapter := chapter
	if next_stage > 4:
		next_chapter += 1
		next_stage = 1

	if next_chapter > 3:
		# 3 大章全部通关！
		return

	if next_stage == 4:
		var th: String = theme_keys[(next_chapter - 1) % theme_keys.size()]
		current_doors.append({
			"chapter": next_chapter, "stage": 4, "theme_id": th,
			"encounter": "boss", "title": "章末 Boss 战",
			"icon": "ui_crown", "desc": "高协同敌方 Boss 编成，通关解锁强力构筑池",
		})
		return

	var th1: String = theme_keys.pick_random()
	var th2: String = theme_keys.pick_random()
	var th3: String = theme_keys.pick_random()
	current_doors.append({
		"chapter": next_chapter, "stage": next_stage, "theme_id": th1,
		"encounter": "normal", "title": "常规遭遇 · 武器/单体补给",
		"icon": "cherry", "desc": "标准敌方小队，稳妥扩充武器与单体直挂",
	})
	current_doors.append({
		"chapter": next_chapter, "stage": next_stage, "theme_id": th2,
		"encounter": "elite", "title": "精英强敌 · 必出破规/进化",
		"icon": "ui_crown", "desc": "高压敌群，战利品必含破规框与武器构筑树进化",
	})
	if next_stage == 2 or next_stage == 3:
		current_doors.append({
			"chapter": next_chapter, "stage": next_stage, "theme_id": th3,
			"encounter": "workshop", "title": "整备工坊（非战斗）",
			"icon": "ui_workshop", "desc": "免战整备：撬开焊死框 / 免费进化 / 大额补给 / 增援",
		})

func enter_door(door: Dictionary) -> void:
	chapter = int(door["chapter"])
	stage = int(door["stage"])
	theme_id = door["theme_id"]
	encounter_type = door["encounter"]
