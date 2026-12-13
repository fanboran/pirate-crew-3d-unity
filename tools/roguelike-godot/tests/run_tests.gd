extends SceneTree

# 自动化纯逻辑单元测试套件（在无头 Godot 下秒级校验全部肉鸽核心不变量）

var _passed := 0
var _failed := 0

func _init() -> void:
	print("=== 《跳棋乱斗》肉鸽核心规则自动化测试 ===")
	_test_wrap_around_coverage()
	_test_locked_frame_and_unit_swap_with_attachments()
	_test_three_ammo_modes_and_total_stock_destruction()
	_test_weapon_evolution_tree_and_rule_breakers()
	_test_revive_quota_medkit_and_permanent_death()
	_test_ballistics_height_difference_and_parity()
	print("RESULT: %d passed, %d failed" % [_passed, _failed])
	quit(0 if _failed == 0 else 1)

func _assert(cond: bool, msg: String) -> void:
	if cond:
		_passed += 1
		print("[PASS] " + msg)
	else:
		_failed += 1
		push_error("[FAIL] " + msg)

func _test_wrap_around_coverage() -> void:
	var run := RunState.new()
	run.start_new_run() # 4 units: 0,1,2,3
	# f_molotov_3 starts at index 2, width 3 -> should cover [2, 3, 0]
	var mol: Dictionary = run.frames[1]
	var cov := run.get_covered_indices(mol)
	_assert(cov == [2, 3, 0], "首尾循环覆盖框 [2,3,0] 拓扑正确: %s" % str(cov))
	_assert(run.slide_frame(int(mol["fid"]), 1), "自由框可向右循环滑动")
	_assert(run.get_covered_indices(mol) == [3, 0, 1], "右移 1 格后首尾循环为 [3,0,1]")

func _test_locked_frame_and_unit_swap_with_attachments() -> void:
	var run := RunState.new()
	run.start_new_run()
	# f_anchor_2_lock is locked at start=1 (covers slots 1,2)
	var locked_f: Dictionary = run.frames[5]
	_assert(locked_f["locked"], "焊死框锁定标志生效")
	_assert(not run.slide_frame(int(locked_f["fid"]), 1), "焊死框拒绝滑移")

	# Unit 0 carries att_armor; swap unit 0 and unit 1 -> att_armor MUST follow unit to slot 1!
	var uid0: int = run.units[0]["uid"]
	_assert(run.unit_has_attachment(0, "att_armor"), "换位前 0 号位携带铁甲护壳")
	run.swap_units(0, 1)
	_assert(run.units[1]["uid"] == uid0, "棋子成功换位至 1 号槽")
	_assert(run.unit_has_attachment(1, "att_armor") and not run.unit_has_attachment(0, "att_armor"), "单单位直挂物件随棋子移动，不留在原槽")
	_assert(run.get_covered_indices(locked_f) == [1, 2], "焊死框留在原槽位 [1,2]，自动罩住换进来的棋子")

func _test_three_ammo_modes_and_total_stock_destruction() -> void:
	var run := RunState.new()
	run.start_new_run()
	# 移除破规框以免干扰
	run.frames = [
		run.create_frame_instance("f_cherry_team", 0), # infinite
		run.create_frame_instance("f_molotov_3", 0),   # per_battle = 2
		run.create_frame_instance("f_battery_3", 0),   # total_stock = 8
	]
	run.frames[2]["ammo"] = 1 # 设成最后 1 节测试归零即毁

	var w_list := run.resolve_unit_weapons(0)
	var mol_w: Dictionary = w_list[1]
	var bat_w: Dictionary = w_list[2]

	# 1. 每把限量消耗 2 发至 0，但框依然永久存在，且过关后回满 2 发！
	run.consume_weapon_use(0, mol_w)
	run.consume_weapon_use(0, mol_w)
	_assert(int(run.frames[1]["ammo"]) == 0, "每把限量消耗至 0 仍保留框等待下关恢复")

	# 2. 总数限量消耗最后 1 发 → 当场销毁，绝不留空壳！
	var bat_fid: int = run.frames[2]["fid"]
	var res := run.consume_weapon_use(0, bat_w)
	_assert(res["destroyed"], "总数限量武器打完最后一发当场触发销毁")
	var still_exists := run.frames.any(func(f): return int(f["fid"]) == bat_fid)
	_assert(not still_exists, "总数限量归零后已从 frames 中彻底移除，不留 0 发空壳")

	# 3. 过关结算自动恢复每把限量满弹药
	run.settle_battle_victory([])
	_assert(int(run.frames[1]["ammo"]) == 2, "过关后每把限量武器自动回满至 2 发")

func _test_weapon_evolution_tree_and_rule_breakers() -> void:
	var run := RunState.new()
	run.start_new_run()
	# 初始 m_point_2 罩住 [3, 0]，所以 0 号棋子的樱桃炸弹应该被破规框改成 MODE_POINT！
	var w0 := run.resolve_unit_weapons(0)
	_assert(w0[0]["mode"] == GameData.MODE_POINT, "天眼选点破规框将罩住棋子的抛投武器改为【任意选点】")
	# 1 号棋子不在天眼选点框内，樱桃炸弹保持 MODE_THROW
	var w1 := run.resolve_unit_weapons(1)
	_assert(w1[0]["mode"] == GameData.MODE_THROW, "未被天眼选点框罩住的棋子保持原本抛投模组")

	# 点亮樱桃炸弹构筑树「定点空降」→ 1 号棋子也变为任意选点！
	run.toggle_evolution(int(run.frames[0]["fid"]), "cherry_point", true)
	var w1_after := run.resolve_unit_weapons(1)
	_assert(w1_after[0]["mode"] == GameData.MODE_POINT, "武器构筑树质变成功改写使用方式为【任意选点】")

func _test_revive_quota_medkit_and_permanent_death() -> void:
	var run := RunState.new()
	run.start_new_run()
	# 3号槽(index 3) 初始挂有急救备件；0号槽挂有铁甲护壳
	var uid_med: int = run.units[3]["uid"]
	var uid_0: int = run.units[0]["uid"]
	run.revive_left = 1

	# 两人同时阵亡：uid_med 由急救备件免费救活（急救备件销毁），uid_0 消耗最后 1 点复活额度
	var s1 := run.settle_battle_victory([uid_med, uid_0])
	_assert(int(s1["medkit_saved"]) == 1 and run.revive_left == 0, "急救备件免扣额度救活 1 人且消耗完最后 1 点额度")
	_assert(not run.unit_has_attachment(3, "att_medkit"), "急救备件触发后已销毁")
	_assert(run.units.size() == 4, "4 人均成功复活")

	# 额度已归零：uid_0 再次阵亡 → 永久减员，横排缩短至 3 人，其铁甲护壳一并销毁！
	var s2 := run.settle_battle_victory([uid_0])
	_assert(run.units.size() == 3, "复活额度归零后阵亡棋子永久减员，横排缩短至 3 人")
	_assert(s2["destroyed_attachments"].has("铁甲护壳"), "永久减员棋子身上的单体直挂物件随单位一并销毁")

func _test_ballistics_height_difference_and_parity() -> void:
	var islands := [Vector4(-10, 0, 8, 8), Vector4(10, 0, 8, 8)]
	var heights_high_to_low := [4.0, 0.8]
	var heights_low_to_high := [0.8, 4.0]
	var v_hi := Ballistics3D.solve_throw_velocity(Vector3(-10, 5.2, 0), Vector3(14, 0.8, 0), 16.0, 18.0)
	var v_lo := Ballistics3D.solve_throw_velocity(Vector3(-10, 2.0, 0), Vector3(14, 4.0, 0), 16.0, 18.0)
	var sim_hi := Ballistics3D.simulate_arc(Vector3(-10, 5.2, 0), v_hi, 18.0, islands, heights_high_to_low, 140)
	var sim_lo := Ballistics3D.simulate_arc(Vector3(-10, 2.0, 0), v_lo, 18.0, islands, heights_low_to_high, 140)
	_assert(sim_hi["end"].x > sim_lo["end"].x, "3D 弹道严格受起落点高度差影响：高打低水平射程(%.2f) > 低打高(%.2f)" % [sim_hi["end"].x, sim_lo["end"].x])
