class_name GameData
extends RefCounted

# 《跳棋乱斗》肉鸽核心玩法真源数据（12 武器 + 构筑树质变 + 8 破规框 + 6 单体直挂 + 4 大地图岛群）

const MODE_THROW := "throw"   # 抛物线投掷（带真实高度差影响与轨迹预览）
const MODE_POINT := "point"   # 任意选点（天降/定点，无视地形遮挡）
const MODE_PLACE := "place"   # 放置常驻物（炸药桶/战术木箱）
const MODE_VOODOO := "voodoo" # 锁定敌方棋子直接抛飞
const MODE_WAVE := "wave"     # 全图推进巨浪

const AMMO_INFINITE := "infinite"       # 无限弹药（永久）
const AMMO_PER_BATTLE := "per_battle"   # 每把限量（永久框，过关自动回满）
const AMMO_TOTAL_STOCK := "total_stock" # 总数限量（跨关消耗，归零当场销毁）

static func get_weapons() -> Dictionary:
	return {
		"cherry": {
			"id": "cherry", "name": "樱桃炸弹", "icon": "cherry",
			"mode": MODE_THROW, "ammo_type": AMMO_INFINITE, "base_ammo": 999,
			"damage": 28, "radius": 2.9, "knockback": 7.5, "bounces": 0,
			"gravity": 18.0, "max_speed": 21.0, "color": Color("#d9483b"),
			"desc": "无限保底抛投弹，触地即爆",
			"tree": [
				{"id": "cherry_point", "name": "定点空降", "tag": "使用方式质变",
				 "desc": "改为【任意选点】天降引爆，无视掩体", "patch": {"mode": MODE_POINT, "radius_add": 0.5}},
				{"id": "cherry_split", "name": "三裂果核", "tag": "机制质变",
				 "desc": "引爆时分裂 3 颗弹跳小弹", "patch": {"split_add": 3}},
				{"id": "cherry_bounce", "name": "橡胶引信", "tag": "常数强化",
				 "desc": "弹跳 +2 次，每次弹跳触发小型冲击波", "patch": {"bounces_add": 2, "bounce_blast": true}},
			],
		},
		"molotov": {
			"id": "molotov", "name": "莫洛托夫", "icon": "molotov",
			"mode": MODE_THROW, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 22, "radius": 2.4, "knockback": 5.5, "bounces": 0,
			"gravity": 17.0, "max_speed": 21.5, "fire_segments": 4, "color": Color("#e87a24"),
			"desc": "每关 2 发：触地向两侧蔓延 4 段火焰",
			"tree": [
				{"id": "molotov_point", "name": "天火直降", "tag": "使用方式质变",
				 "desc": "改为【任意选点】降下火雨，火焰 +2 段", "patch": {"mode": MODE_POINT, "fire_add": 2}},
				{"id": "molotov_barrel", "name": "油雾凝桶", "tag": "机制质变",
				 "desc": "落点额外生成 1 个常驻炸药桶", "patch": {"spawn_barrels_add": 1}},
			],
		},
		"barrel": {
			"id": "barrel", "name": "炸药桶", "icon": "barrel",
			"mode": MODE_PLACE, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 48, "radius": 4.2, "knockback": 11.5, "place_range": 7.5, "place_count": 1,
			"gravity": 19.0, "max_speed": 18.0, "color": Color("#9c4228"),
			"desc": "每关 2 发：放置常驻桶，被任意爆炸波及即连环殉爆",
			"tree": [
				{"id": "barrel_double", "name": "双桶齐下", "tag": "常数强化",
				 "desc": "单次放置额外多放 +1 个炸药桶", "patch": {"place_count_add": 1}},
				{"id": "barrel_throw", "name": "滚桶抛投", "tag": "使用方式质变",
				 "desc": "改为【抛投】，落地转为常驻炸药桶", "patch": {"mode": MODE_THROW, "deploy_barrel": true}},
			],
		},
		"anchor": {
			"id": "anchor", "name": "重锚天降", "icon": "anchor",
			"mode": MODE_POINT, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 44, "radius": 2.2, "knockback": 6.5, "bounces": 0,
			"gravity": 26.0, "max_speed": 22.0, "color": Color("#425b78"),
			"desc": "每关 2 发：任意选点垂直砸落，无衰减固定直击",
			"tree": [
				{"id": "anchor_twin", "name": "双锚齐坠", "tag": "常数强化",
				 "desc": "选点左右两侧各额外坠落 1 枚重锚", "patch": {"extra_anchors_add": 1}},
				{"id": "anchor_shock", "name": "震地击飞", "tag": "机制质变",
				 "desc": "爆炸半径 +1.6m，击飞力大幅强化", "patch": {"radius_add": 1.6, "kb_add": 5.5}},
			],
		},
		"boulder": {
			"id": "boulder", "name": "碾压巨石", "icon": "boulder",
			"mode": MODE_THROW, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 38, "radius": 2.0, "knockback": 12.5, "bounces": 2,
			"gravity": 23.0, "max_speed": 20.0, "is_boulder": true, "color": Color("#6e655c"),
			"desc": "每关 2 发：重型滚石，沿途撞飞敌人并传递速度",
			"tree": [
				{"id": "boulder_point", "name": "陨石空投", "tag": "使用方式质变",
				 "desc": "改为【任意选点】高空砸下后滚落", "patch": {"mode": MODE_POINT, "bounces_add": 1}},
				{"id": "boulder_explode", "name": "晶石碎裂", "tag": "机制质变",
				 "desc": "停下时剧烈爆炸并引爆周围炸药桶", "patch": {"explode_on_stop": true, "radius_add": 1.8}},
			],
		},
		"battery": {
			"id": "battery", "name": "电池板", "icon": "battery",
			"mode": MODE_THROW, "ammo_type": AMMO_TOTAL_STOCK, "base_ammo": 8,
			"damage": 20, "radius": 2.3, "knockback": 5.8, "bounces": 1,
			"gravity": 16.5, "max_speed": 23.0, "shock_water": true, "color": Color("#2c8a72"),
			"desc": "总数 8 节（用完即毁）：落水短路触发大范围雷击",
			"tree": [
				{"id": "battery_chain", "name": "串联电弧", "tag": "机制质变",
				 "desc": "命中后向最近 2 名目标追加跳跃电弧", "patch": {"chain_add": 2}},
				{"id": "battery_water", "name": "强压电解", "tag": "常数强化",
				 "desc": "落水短路范围 +2.5m、雷击伤害 +16", "patch": {"water_shock_bonus": 16}},
			],
		},
		"voodoo": {
			"id": "voodoo", "name": "巫毒娃娃", "icon": "voodoo",
			"mode": MODE_VOODOO, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 16, "radius": 2.0, "knockback": 13.0, "bounces": 0,
			"gravity": 18.0, "max_speed": 20.0, "color": Color("#7c4d85"),
			"desc": "每关 2 发：点击锁定敌方棋子，直接斜向抛飞",
			"tree": [
				{"id": "voodoo_bomb", "name": "诅咒引爆", "tag": "机制质变",
				 "desc": "被抛飞目标落地时原地触发爆炸", "patch": {"land_explode": true}},
				{"id": "voodoo_mirror", "name": "镜像连坐", "tag": "常数强化",
				 "desc": "同时抛飞目标身旁最近的 1 名友军", "patch": {"mirror_count_add": 1}},
			],
		},
		"dice": {
			"id": "dice", "name": "赌徒骰组", "icon": "dice",
			"mode": MODE_THROW, "ammo_type": AMMO_TOTAL_STOCK, "base_ammo": 7,
			"damage": 32, "radius": 3.0, "knockback": 8.0, "bounces": 1,
			"gravity": 18.0, "max_speed": 21.5, "is_dice": true, "color": Color("#b88328"),
			"desc": "总数 7 颗（用完即毁）：满面暴击 ×2，掷 1 哑弹",
			"tree": [
				{"id": "dice_loaded", "name": "灌铅底面", "tag": "机制质变",
				 "desc": "不再掷出哑弹，高点额外降下 1 枚重锚", "patch": {"no_dud": true, "crit_anchor": true}},
				{"id": "dice_double", "name": "双骰连掷", "tag": "常数强化",
				 "desc": "单次出手同时投出 2 颗骰子", "patch": {"extra_shots_add": 1}},
			],
		},
		"banana": {
			"id": "banana", "name": "香蕉弹", "icon": "banana",
			"mode": MODE_THROW, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 24, "radius": 2.4, "knockback": 6.8, "bounces": 2,
			"gravity": 18.0, "max_speed": 21.5, "split_count": 3, "color": Color("#d6a829"),
			"desc": "每关 2 发：高弹跳 2 次后爆裂出 3 颗小香蕉",
			"tree": [
				{"id": "banana_point", "name": "精准空投", "tag": "使用方式质变",
				 "desc": "改为【任意选点】落下并分裂", "patch": {"mode": MODE_POINT}},
				{"id": "banana_five", "name": "五瓣香蕉", "tag": "常数强化",
				 "desc": "分裂数量额外 +2 颗", "patch": {"split_add": 2}},
			],
		},
		"mine": {
			"id": "mine", "name": "感应地雷", "icon": "mine",
			"mode": MODE_THROW, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 40, "radius": 3.0, "knockback": 9.5, "bounces": 0,
			"gravity": 19.0, "max_speed": 19.5, "deploy_mine": true, "color": Color("#4d5963"),
			"desc": "每关 2 发：落地转为常驻陷阱，敌人靠近即引爆",
			"tree": [
				{"id": "mine_pair", "name": "连环雷阵", "tag": "常数强化",
				 "desc": "单次投出 2 枚地雷", "patch": {"extra_shots_add": 1}},
				{"id": "mine_magnet", "name": "磁力牵引", "tag": "机制质变",
				 "desc": "爆炸半径 +1.2m 并先拉扯附近目标", "patch": {"radius_add": 1.2}},
			],
		},
		"crate": {
			"id": "crate", "name": "战术木箱", "icon": "crate",
			"mode": MODE_PLACE, "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2,
			"damage": 0, "radius": 2.4, "knockback": 4.0, "place_range": 7.5, "place_count": 1,
			"is_crate": true, "color": Color("#a86b3c"),
			"desc": "每关 2 发：放置常驻掩体挡弹道，可被炸碎",
			"tree": [
				{"id": "crate_trap", "name": "伪装炸箱", "tag": "机制质变",
				 "desc": "木箱被击碎时触发炸药桶级别殉爆", "patch": {"explosive_crate": true, "damage_add": 42}},
			],
		},
		"wave": {
			"id": "wave", "name": "潮汐巨浪", "icon": "wave",
			"mode": MODE_WAVE, "ammo_type": AMMO_TOTAL_STOCK, "base_ammo": 2,
			"damage": 26, "radius": 3.0, "knockback": 12.0, "bounces": 0,
			"gravity": 18.0, "max_speed": 20.0, "color": Color("#2f7fb8"),
			"desc": "总数 2 次（用完即毁）：全图横扫水墙，整体冲推敌人",
			"tree": [
				{"id": "wave_double", "name": "双重涌浪", "tag": "常数强化",
				 "desc": "连续推进 2 道巨浪", "patch": {"wave_count_add": 1}},
			],
		},
	}

# 覆盖框模板（仅包含多格覆盖框 span 与全队框 team；单单位物件走 ATTACHMENTS！）
static func get_frame_templates() -> Array:
	return [
		# —— 武器覆盖框 ——
		{"tpl_id": "f_cherry_team", "kind": "weapon", "weapon_id": "cherry", "name": "樱桃炸弹·全队",
		 "scope": "team", "width": 99, "locked": false, "color": Color("#c94336"), "unlocked": true},
		{"tpl_id": "f_molotov_3", "kind": "weapon", "weapon_id": "molotov", "name": "莫洛托夫·3格框",
		 "scope": "span", "width": 3, "locked": false, "color": Color("#d96f21"), "unlocked": true},
		{"tpl_id": "f_barrel_2", "kind": "weapon", "weapon_id": "barrel", "name": "炸药桶·2格框",
		 "scope": "span", "width": 2, "locked": false, "color": Color("#8f3b26"), "unlocked": true},
		{"tpl_id": "f_anchor_2_lock", "kind": "weapon", "weapon_id": "anchor", "name": "重锚天降·焊死2格",
		 "scope": "span", "width": 2, "locked": true, "color": Color("#3b5573"), "unlocked": true},
		{"tpl_id": "f_boulder_2", "kind": "weapon", "weapon_id": "boulder", "name": "碾压巨石·2格框",
		 "scope": "span", "width": 2, "locked": false, "color": Color("#696057"), "unlocked": true},
		{"tpl_id": "f_battery_3", "kind": "weapon", "weapon_id": "battery", "name": "电池板·3格消耗框",
		 "scope": "span", "width": 3, "locked": false, "color": Color("#28826a"), "unlocked": true},
		{"tpl_id": "f_voodoo_2", "kind": "weapon", "weapon_id": "voodoo", "name": "巫毒娃娃·2格框",
		 "scope": "span", "width": 2, "locked": false, "color": Color("#754680"), "unlocked": true},
		{"tpl_id": "f_banana_2", "kind": "weapon", "weapon_id": "banana", "name": "香蕉弹·2格框",
		 "scope": "span", "width": 2, "locked": false, "color": Color("#bf911f"), "unlocked": true},
		{"tpl_id": "f_mine_3", "kind": "weapon", "weapon_id": "mine", "name": "感应地雷·3格框",
		 "scope": "span", "width": 3, "locked": false, "color": Color("#465461"), "unlocked": true},
		{"tpl_id": "f_crate_2", "kind": "weapon", "weapon_id": "crate", "name": "战术木箱·2格框",
		 "scope": "span", "width": 2, "locked": false, "color": Color("#996134"), "unlocked": true},
		{"tpl_id": "f_dice_2_lock", "kind": "weapon", "weapon_id": "dice", "name": "赌徒骰组·焊死消耗",
		 "scope": "span", "width": 2, "locked": true, "color": Color("#ad7a23"), "unlocked": false,
		 "unlock_hint": "通过任意第 1 关解锁"},
		{"tpl_id": "f_wave_team", "kind": "weapon", "weapon_id": "wave", "name": "潮汐巨浪·全队消耗",
		 "scope": "team", "width": 99, "locked": false, "color": Color("#2870a6"), "unlocked": false,
		 "unlock_hint": "击败第 1 章 Boss 解锁"},

		# —— 破规/机制覆盖框 ——
		{"tpl_id": "m_point_2", "kind": "modifier", "mod_id": "force_point", "name": "天眼选点·2格",
		 "icon": "mod_point", "scope": "span", "width": 2, "locked": false, "color": Color("#2c6eb5"),
		 "desc": "罩住棋子的全部抛投武器改为【任意选点】", "unlocked": true},
		{"tpl_id": "m_infinite_2_lock", "kind": "modifier", "mod_id": "infinite_ammo", "name": "永动核心·焊死2格",
		 "icon": "mod_infinite", "scope": "span", "width": 2, "locked": true, "color": Color("#b58319"),
		 "desc": "罩住棋子出手不消耗弹药（焊死不可滑移）", "unlocked": true},
		{"tpl_id": "m_split_2", "kind": "modifier", "mod_id": "split_plus2", "name": "子母分裂·2格",
		 "icon": "mod_split", "scope": "span", "width": 2, "locked": false, "color": Color("#ab3c5d"),
		 "desc": "罩住棋子的爆破武器额外分裂 +2 颗小弹", "unlocked": true},
		{"tpl_id": "m_echo_2", "kind": "modifier", "mod_id": "echo_blast", "name": "回响引信·2格",
		 "icon": "mod_echo", "scope": "span", "width": 2, "locked": false, "color": Color("#bf4b28"),
		 "desc": "爆炸后延迟 0.4s 触发第 2 次引爆", "unlocked": true},
		{"tpl_id": "m_bounce_3", "kind": "modifier", "mod_id": "bounce_plus1", "name": "强力弹跳·3格",
		 "icon": "mod_bounce", "scope": "span", "width": 3, "locked": false, "color": Color("#3f8545"),
		 "desc": "抛投弹跳 +1 次，每次落地激起小冲击波", "unlocked": true},
		{"tpl_id": "m_reload_2_lock", "kind": "modifier", "mod_id": "neighbor_reload", "name": "邻居装填·焊死2格",
		 "icon": "mod_reload", "scope": "span", "width": 2, "locked": true, "color": Color("#357a68"),
		 "desc": "出手时为左侧紧邻棋子的每关限量武器回弹 +1", "unlocked": false,
		 "unlock_hint": "触发 1 次炸药桶连环殉爆解锁"},
		{"tpl_id": "m_martyr_3", "kind": "modifier", "mod_id": "death_bomb", "name": "亡语自爆·3格",
		 "icon": "mod_martyr", "scope": "span", "width": 3, "locked": false, "color": Color("#4d443e"),
		 "desc": "罩住棋子阵亡时在原地引爆一颗高伤炸弹", "unlocked": false,
		 "unlock_hint": "消耗过 1 次复活额度后解锁"},
		{"tpl_id": "m_airdrop_team", "kind": "modifier", "mod_id": "barrel_drop", "name": "军火空投·全队",
		 "icon": "mod_airdrop", "scope": "team", "width": 99, "locked": false, "color": Color("#547034"),
		 "desc": "每关开局自动在敌阵附近投放 2 个炸药桶", "unlocked": true},
	]

# 单单位直挂物件（直接挂载在棋子本体上，随棋子交换移动，永久减员时随棋子一并销毁！）
static func get_unit_attachments() -> Array:
	return [
		{"att_id": "att_armor", "name": "铁甲护壳", "icon": "att_armor", "kind": "passive",
		 "ammo_type": AMMO_INFINITE, "base_ammo": 999, "color": Color("#5e6d7a"),
		 "desc": "直挂棋子：最大生命 +40，受击退大幅降低", "unlocked": true},
		{"att_id": "att_boots", "name": "弹簧靴", "icon": "att_boots", "kind": "passive",
		 "ammo_type": AMMO_INFINITE, "base_ammo": 999, "color": Color("#2e6eb0"),
		 "desc": "直挂棋子：该棋子每回合可跳跃 2 次", "unlocked": true},
		{"att_id": "att_scope", "name": "狙击目镜", "icon": "att_scope", "kind": "passive",
		 "ammo_type": AMMO_INFINITE, "base_ammo": 999, "color": Color("#2c8aa6"),
		 "desc": "直挂棋子：投掷射程提升，所有武器伤害 +12", "unlocked": true},
		{"att_id": "att_fuse", "name": "随身布雷", "icon": "att_fuse", "kind": "passive",
		 "ammo_type": AMMO_INFINITE, "base_ammo": 999, "color": Color("#75483a"),
		 "desc": "直挂棋子：每次爆炸后在爆心留 1 枚感应地雷", "unlocked": true},
		{"att_id": "att_medkit", "name": "急救备件", "icon": "att_medkit", "kind": "consumable",
		 "ammo_type": AMMO_TOTAL_STOCK, "base_ammo": 1, "color": Color("#c94336"),
		 "desc": "直挂单次消耗：首次阵亡复活不扣额度，用完即毁", "unlocked": true},
		{"att_id": "att_personal_anchor", "name": "贴身重锚", "icon": "anchor", "kind": "weapon",
		 "weapon_id": "anchor", "ammo_type": AMMO_PER_BATTLE, "base_ammo": 2, "color": Color("#3b5573"),
		 "desc": "直挂专属武器：每关 2 发重锚天降，不占顶排轨道", "unlocked": true},
		{"att_id": "att_personal_dice", "name": "口袋幸运骰", "icon": "dice", "kind": "weapon",
		 "weapon_id": "dice", "ammo_type": AMMO_TOTAL_STOCK, "base_ammo": 4, "color": Color("#ad7a23"),
		 "desc": "直挂消耗武器：总数 4 颗赌徒骰，用完即毁", "unlocked": false,
		 "unlock_hint": "使用任意质变或破规框赢得 1 关解锁"},
	]

# 4 套大地图 3D 立体浮岛竞技场配置（XZ 约 32m x 20m，含高低错落与水域间隙）
static func get_themes() -> Dictionary:
	return {
		"cloud": {
			"id": "cloud", "name": "云端漫步", "icon": "wave",
			"sky_color": Color("#b8dcf2"), "fog_color": Color("#dceef8"),
			"water_color": Color("#2a6f94"), "water_foam": Color("#b5e6f7"),
			"top_color": Color("#6ca848"), "side_color": Color("#9c784e"), "sun_color": Color("#fff3d6"),
			"islands": [
				# [cx, cz, sx, sz, top_y]
				Vector4(-10.5, 2.0, 8.2, 7.6),  # 左前排大岛 (y=1.5)
				Vector4(-9.0, -6.0, 6.8, 5.8),  # 左后高台 (y=3.0)
				Vector4(-1.0, 0.5, 6.4, 7.2),   # 中央争夺岛 (y=2.2)
				Vector4(8.2, -3.5, 7.6, 6.8),   # 右前岛 (y=1.6)
				Vector4(10.2, 4.5, 7.2, 6.6),   # 右后制高点 (y=3.4)
			],
			"heights": [1.4, 3.0, 2.2, 1.6, 3.4],
		},
		"autumn": {
			"id": "autumn", "name": "暮秋樱庭", "icon": "cherry",
			"sky_color": Color("#f0cfb0"), "fog_color": Color("#fae6cf"),
			"water_color": Color("#3f6c82"), "water_foam": Color("#a6c5d1"),
			"top_color": Color("#c9623b"), "side_color": Color("#755849"), "sun_color": Color("#ffe2bd"),
			"islands": [
				Vector4(-11.0, -2.0, 7.8, 8.0),
				Vector4(-3.2, 4.2, 6.5, 5.6),
				Vector4(0.5, -4.5, 7.2, 6.4),
				Vector4(8.5, 2.5, 7.5, 7.2),
				Vector4(10.5, -5.5, 6.6, 5.8),
			],
			"heights": [2.2, 1.2, 3.2, 1.8, 3.5],
		},
		"glacier": {
			"id": "glacier", "name": "极光冰川", "icon": "anchor",
			"sky_color": Color("#b4d5eb"), "fog_color": Color("#d9eef7"),
			"water_color": Color("#245b7d"), "water_foam": Color("#8cd4ed"),
			"top_color": Color("#d6f0fa"), "side_color": Color("#638fae"), "sun_color": Color("#eaf7ff"),
			"islands": [
				Vector4(-11.2, 3.0, 7.2, 6.8),
				Vector4(-6.5, -5.2, 6.4, 6.0),
				Vector4(0.0, 0.2, 6.0, 6.8),
				Vector4(6.8, 4.8, 6.4, 6.0),
				Vector4(10.8, -2.5, 7.4, 7.2),
			],
			"heights": [1.5, 3.6, 2.4, 3.4, 1.8],
		},
		"sandsea": {
			"id": "sandsea", "name": "炽沙风蚀台", "icon": "molotov",
			"sky_color": Color("#f2d59e"), "fog_color": Color("#faeccd"),
			"water_color": Color("#388587"), "water_foam": Color("#8ed1cc"),
			"top_color": Color("#dba858"), "side_color": Color("#a36636"), "sun_color": Color("#fff0c7"),
			"islands": [
				Vector4(-10.5, 0.0, 8.4, 9.2),
				Vector4(0.0, -3.0, 7.6, 5.8),
				Vector4(0.0, 4.2, 7.6, 5.4),
				Vector4(10.5, 0.0, 8.6, 9.2),
			],
			"heights": [2.6, 1.3, 1.5, 2.8],
		},
	}

static func find_frame_template(tpl_id: String) -> Dictionary:
	for t in get_frame_templates():
		if t["tpl_id"] == tpl_id:
			return t
	return {}

static func find_attachment_template(att_id: String) -> Dictionary:
	for a in get_unit_attachments():
		if a["att_id"] == att_id:
			return a
	return {}
