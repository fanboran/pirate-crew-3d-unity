class_name PixelIcons
extends RefCounted

# 程序化 16x16 像素图标生成器（带 1px 深色轮廓与高光，杜绝缺失字体方块/系统 Emoji）

static var _cache: Dictionary = {}

static func get_icon(key: String) -> ImageTexture:
	if _cache.has(key):
		return _cache[key]
	var tex := _build_icon(key)
	_cache[key] = tex
	return tex

static func _build_icon(key: String) -> ImageTexture:
	var grid := _get_pattern(key)
	var pal := _get_palette(key)
	var img := Image.create(16, 16, false, Image.FORMAT_RGBA8)
	img.fill(Color(0, 0, 0, 0))
	for y in range(mini(16, grid.size())):
		var row: String = grid[y]
		for x in range(mini(16, row.length())):
			var ch := row[x]
			if pal.has(ch):
				img.set_pixel(x, y, pal[ch])
	return ImageTexture.create_from_image(img)

static func _get_palette(key: String) -> Dictionary:
	var base := {
		"K": Color("#241e19"), # 深色像素描边
		"W": Color("#fffaf0"), # 高光白
		"G": Color("#7c8791"), # 金属灰
		"D": Color("#464d54"), # 暗金属
		"Y": Color("#f2c144"), # 金黄
		"O": Color("#e87a24"), # 火焰橙
		"R": Color("#d9483b"), # 战红
		"r": Color("#992820"), # 暗红
		"B": Color("#387bc4"), # 战术蓝
		"b": Color("#204d82"), # 暗蓝
		"C": Color("#5bc7e0"), # 冰青/水
		"T": Color("#4fa655"), # 翠绿
		"t": Color("#2d6b38"), # 深绿
		"M": Color("#a86b3c"), # 木/棕
		"m": Color("#6e4120"), # 暗木
		"P": Color("#925ca8"), # 秘法紫
		"p": Color("#5d3370"), # 暗紫
		"S": Color("#d4ccb8"), # 石/骨
	}
	if key == "battery":
		base["T"] = Color("#34b38e")
		base["t"] = Color("#1d6e56")
	return base

static func _get_pattern(key: String) -> Array:
	match key:
		"cherry":
			return [
				"................",
				"........KK......",
				".......KTTK.....",
				".......K.K......",
				"......K..K......",
				"....KKKK.KKKK...",
				"...KWWKK.KWWKK..",
				"..KWRRRKKWRRRK..",
				"..KRRRRKKRRRRK..",
				"..KRRRRKKRRRRK..",
				"..KRrrRKKRrrRK..",
				"...KrrK...KrrK..",
				"....KK.....KK...",
				"................",
				"................",
				"................",
			]
		"molotov":
			return [
				".......KK.......",
				"......KYYK......",
				"......KOOK......",
				".......KK.......",
				"......KSSK......",
				"......KSSK......",
				".....KWWSSK.....",
				"....KWOORSSK....",
				"....KOOOOOSK....",
				"....KOOORROK....",
				"....KRRRRRRK....",
				"....KRrrrrRK....",
				"....KrrrrrrK....",
				".....KKKKKK.....",
				"................",
				"................",
			]
		"barrel":
			return [
				"....KKKKKKKK....",
				"...KMMMMMMMMK...",
				"...KGGGGGGGGK...",
				"..KMMmMMMMmMMK..",
				"..KMMmMMMMmMMK..",
				"..KYYYYYYYYYYK..",
				"..KMMmRWWKmMMK..",
				"..KMMmRRRKmMMK..",
				"..KMMmMMMMmMMK..",
				"..KYYYYYYYYYYK..",
				"..KMMmMMMMmMMK..",
				"...KGGGGGGGGK...",
				"...KmmmmmmmmK...",
				"....KKKKKKKK....",
				"................",
				"................",
			]
		"anchor":
			return [
				"......KKKK......",
				".....KGGWGK.....",
				".....KGKKGK.....",
				"......KGGK......",
				"...KKKKKKKKKK...",
				"...KGGGGGGGGK...",
				"......KGGK......",
				"......KGGK......",
				"..KK..KGGK..KK..",
				".KGGK.KGGK.KGGK.",
				"..KGG.KGGK.GGK..",
				"...KGKKGGKKGK...",
				"....KGGGGGGK....",
				".....KDDDDK.....",
				"......KKKK......",
				"................",
			]
		"boulder":
			return [
				"................",
				".....KKKKKK.....",
				"...KKSSWSSSKK...",
				"..KSWWSSSSGGGK..",
				".KSSSSSGGGGGGGK.",
				".KSSSGGGGGDDDDK.",
				".KSGGGGGGDDDDDK.",
				".KGGGGGGDDDDDDK.",
				".KGGGGDDDDDDDDK.",
				"..KGGDDDDDDDDK..",
				"..KDDDDDDDDDDK..",
				"...KDDDDDDDDK...",
				"....KKKKKKKK....",
				"................",
				"................",
				"................",
			]
		"battery":
			return [
				"......KKKK......",
				".....KGGGGK.....",
				"...KKKKKKKKKK...",
				"...KTTTTTTTTK...",
				"...KTWTTTTTTK...",
				"...KTTYYTTTTK...",
				"...KTTYYTTTTK...",
				"...KTYYYYTTTK...",
				"...KTTTYYTTTK...",
				"...KTTYYTTTTK...",
				"...KttttttttK...",
				"...KGGGGGGGGK...",
				"...KKKKKKKKKK...",
				"................",
				"................",
				"................",
			]
		"voodoo":
			return [
				".....KKKKKK.....",
				"....KPPPPPPK....",
				"...KPWPKKWPPK...",
				"...KPPKPPKPPK...",
				"....KPPPPPPK....",
				"..KKKKKKKKKKKK..",
				".KPPPPpRRpPPPPK.",
				"..KKKppRRppKKK..",
				"....KppRRppK....",
				"....KppppppK....",
				"....KppKKppK....",
				"....KppKKppK....",
				"....KKK..KKK....",
				"................",
				"................",
				"................",
			]
		"dice":
			return [
				"................",
				"..KKKKKKKKKKKK..",
				".KWWWWWWWWWWWWK.",
				".KWKKWWWWWKKWWK.",
				".KWKKWWWWWKKWWK.",
				".KWWWWWWWWWWWWK.",
				".KWWWWWRRWWWWWK.",
				".KWWWWWRRWWWWWK.",
				".KWWWWWWWWWWWWK.",
				".KWKKWWWWWKKWWK.",
				".KWKKWWWWWKKWWK.",
				".KSSSSSSSSSSSSK.",
				"..KKKKKKKKKKKK..",
				"................",
				"................",
				"................",
			]
		"banana":
			return [
				"..........KK....",
				".........KmmK...",
				"........KYYK....",
				".......KWWYK....",
				"......KYYYYK....",
				".....KYYYYK.....",
				"....KYYYYK......",
				"...KYYYYK.......",
				"..KYYYYK........",
				"..KYYYK.........",
				"..KYYK..........",
				"..KOOYK.........",
				"...KOOYK........",
				"....KKKK........",
				"................",
				"................",
			]
		"mine":
			return [
				".......KK.......",
				"......KGGK......",
				"...KK.KGGK.KK...",
				"..KGGKDDDDKGGK..",
				"...KDDDDDDDDK...",
				".KKDDDRWWKDDDKK.",
				".KGDDDRRRKDDDGK.",
				".KKDDDDDDDDDDKK.",
				"...KDDDDDDDDK...",
				"..KGGKDDDDKGGK..",
				"...KK.KGGK.KK...",
				"......KGGK......",
				".......KK.......",
				"................",
				"................",
				"................",
			]
		"crate":
			return [
				"................",
				".KKKKKKKKKKKKKK.",
				".KMMMMMMMMMMMMK.",
				".KMMmMMMMMMmMMK.",
				".KMMMmMMMMmMMMK.",
				".KMMMMmMMmMMMMK.",
				".KMMMMMmmMMMMMK.",
				".KMMMMMmmMMMMMK.",
				".KMMMMmMMmMMMMK.",
				".KMMMmMMMMmMMMK.",
				".KMMmMMMMMMmMMK.",
				".KMMMMMMMMMMMMK.",
				".KKKKKKKKKKKKKK.",
				"................",
				"................",
				"................",
			]
		"wave":
			return [
				"................",
				"......KKKKKK....",
				"....KKWWCCCCKK..",
				"...KWWCCCCCCCWK.",
				"..KWCCCBBBBCCCK.",
				"..KCCCBBKKKCCCK.",
				"..KCCBBK...KKK..",
				"..KCCBBK........",
				".KCCCBBBK.......",
				".KCCBBBBBBKKKK..",
				".KBBBBBBBBBBBCK.",
				".KbbbbbbbbbbbbK.",
				"..KKKKKKKKKKKK..",
				"................",
				"................",
				"................",
			]
		"mod_point":
			return [
				".......KK.......",
				"......KRRK......",
				"....KKKRRKKK....",
				"...KBBKRRKBBK...",
				"..KBBK.KK.KBBK..",
				"..KBK..RR..KBK..",
				"KKKRRKRRRRKRRKKK",
				"KRRRRRRRRRRRRRRK",
				"KKKRRKRRRRKRRKKK",
				"..KBK..RR..KBK..",
				"..KBBK.KK.KBBK..",
				"...KBBKRRKBBK...",
				"....KKKRRKKK....",
				"......KRRK......",
				".......KK.......",
				"................",
			]
		"mod_infinite":
			return [
				"................",
				"................",
				"................",
				"..KKKK....KKKK..",
				".KYYYYK..KYYYYK.",
				"KYWKKYYKKYYKKWYK",
				"KYK..KYYYYK..KYK",
				"KYK...KYYK...KYK",
				"KYK..KYYYYK..KYK",
				"KYYKKYYKKYYKKYYK",
				".KYYYYK..KYYYYK.",
				"..KKKK....KKKK..",
				"................",
				"................",
				"................",
				"................",
			]
		"mod_split":
			return [
				"......KKKK......",
				".....KROORK.....",
				".....KOYYOK.....",
				"......KKKK......",
				"....KK....KK....",
				"...KYYK..KYYK...",
				"..KK..KKKK..KK..",
				".KRRK.KOOOK.KRRK",
				".KYYK.KYYYK.KYYK",
				"..KK...KK...KK..",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		"mod_echo":
			return [
				"....KKKKKKKK....",
				"..KKOOOOOOOOOK..",
				".KOOKKKKKKKKOOK.",
				".KOK..KKKK..KOK.",
				".KOK.KYYYYK.KOK.",
				".KOK.KYWWYK.KOK.",
				".KOK.KYWWYK.KOK.",
				".KOK.KYYYYK.KOK.",
				".KOK..KKKK..KOK.",
				".KOOKKKKKKKKOOK.",
				"..KKOOOOOOOOOK..",
				"....KKKKKKKK....",
				"................",
				"................",
				"................",
				"................",
			]
		"mod_bounce":
			return [
				"................",
				"..........KKKK..",
				".........KTTWTK.",
				".........KTTTTK.",
				"....KK....KKKK..",
				"...KYYK..K......",
				"..K...K.K.......",
				".K.....K........",
				"K...............",
				".KKKKKKKKKKKKKK.",
				".KSSSSSSSSSSSSK.",
				"..KKKKKKKKKKKK..",
				"................",
				"................",
				"................",
				"................",
			]
		"mod_martyr":
			return [
				"....KKKKKKKK....",
				"...KSSSSSSSSK...",
				"..KSWWSSSSSSSK..",
				"..KSKKSSSSKKSK..",
				"..KSKKSSSSKKSK..",
				"..KSSSSSSSSSSK..",
				"...KSSSKKSSSK...",
				"....KKK..KKK....",
				"...KOOYYYYOOK...",
				"..KRRROOOORRRK..",
				"...KKKKKKKKKK...",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		"mod_reload":
			return [
				".....KKKKKK.....",
				"...KKTTTTTTKK...",
				"..KTTWTTTTTTTK..",
				"..KTTK....KTTK..",
				".KTTK......KKK..",
				".KTTK.KYYYYK....",
				".KTTK.KYWWYK....",
				".KTTK..KKKK.....",
				"..KTTK....KTTK..",
				"..KTTTTTTTTTTK..",
				"...KKTTTTTTKK...",
				".....KKKKKK.....",
				"................",
				"................",
				"................",
				"................",
			]
		"mod_airdrop":
			return [
				"....KKKKKKKK....",
				"..KKWWWWWWWWKK..",
				".KWWWRRWWWRRWWK.",
				".KRRRRWWWWWRRRK.",
				"..KKKKKKKKKKKK..",
				"...K..K..K..K...",
				"....K.K..K.K....",
				".....KKKKKK.....",
				"....KMMMMMMK....",
				"....KMYYYYMK....",
				"....KMMMMMMK....",
				".....KKKKKK.....",
				"................",
				"................",
				"................",
				"................",
			]
		"att_armor":
			return [
				"..KKKKKKKKKKKK..",
				".KGGGGGGGGGGGGK.",
				".KGWGGWWWWGGDGK.",
				".KGGGGGGGGGGDGK.",
				".KGGGGGGGGGGDGK.",
				".KGGGDDDDDDGDGK.",
				"..KGGDDDDDDDGK..",
				"..KGGGDDDDGGGK..",
				"...KGGGGGGGGK...",
				"....KGGGGGGK....",
				".....KDDDDK.....",
				"......KKKK......",
				"................",
				"................",
				"................",
				"................",
			]
		"att_boots":
			return [
				".....KKKKKK.....",
				"....KBBBBBBK....",
				"....KBWBBBBK....",
				"....KBBBBBBK....",
				"....KBBBBBBK....",
				"...KBBBBBBBBKK..",
				"..KBBBBBBBBBBBK.",
				"..KBBBBBBBBBBBK.",
				"..KYYYYYYYYYYYK.",
				"...KYYYYYYYYYK..",
				"....KKKKKKKKK...",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		"att_scope":
			return [
				"................",
				".....KKKKKK.....",
				"...KKCCCCCCKK...",
				"..KCCWWCCCCCCK..",
				".KCCWCCRRCCCCCK.",
				".KCCCCRRRRCCCCK.",
				".KCCCCRRRRCCCCK.",
				".KCCCCCCRRCCCCK.",
				"..KCCCCCCCCCCK..",
				"...KKCCCCCCKK...",
				".....KKKKKK.....",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		"att_fuse":
			return [
				".........KKK....",
				"........KYYYK...",
				".......KOOK.....",
				"......K.........",
				"....KKKKKK......",
				"...KDDDDDDK.....",
				"..KDDWDDDDDK....",
				"..KDDDRRKKDK....",
				"..KDDDRRKKDK....",
				"..KDDDDDDDDK....",
				"...KDDDDDDK.....",
				"....KKKKKK......",
				"................",
				"................",
				"................",
				"................",
			]
		"att_medkit":
			return [
				".....KKKKKK.....",
				"....KWWWWWWK....",
				"..KKKKKKKKKKKK..",
				".KWWWWWRRWWWWWK.",
				".KWWWWWRRWWWWWK.",
				".KWWWRRRRRRWWWK.",
				".KWWWRRRRRRWWWK.",
				".KWWWWWRRWWWWWK.",
				".KWWWWWRRWWWWWK.",
				".KSSSSSSSSSSSSK.",
				"..KKKKKKKKKKKK..",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		"ui_lock":
			return [
				".....KKKKKK.....",
				"....KGGGGGGK....",
				"...KGGKKKKGGK...",
				"...KGGK..KGGK...",
				"..KKKKKKKKKKKK..",
				"..KYYYYYYYYYYK..",
				"..KYYWYYYYYYYK..",
				"..KYYYYKKYYYYK..",
				"..KYYYYKKYYYYK..",
				"..KYYYYKKYYYYK..",
				"..KOOOOOOOOOOK..",
				"..KKKKKKKKKKKK..",
				"................",
				"................",
				"................",
				"................",
			]
		"ui_heart":
			return [
				"................",
				"..KKKK....KKKK..",
				".KRRRRK..KRRRRK.",
				"KRWWRRRKKRRRRRRK",
				"KRWRRRRRRRRRRRRK",
				"KRRRRRRRRRRRRRRK",
				".KRRRRRRRRRRRRK.",
				"..KRRRRRRRRRRK..",
				"...KRRRRRRRRK...",
				"....KRRRRRRK....",
				".....KrrrrK.....",
				"......KrrK......",
				".......KK.......",
				"................",
				"................",
				"................",
			]
		"ui_tree":
			return [
				"......KKKK......",
				".....KTTTTK.....",
				"...KKTTTTTTKK...",
				"..KTTWTTTTTTTK..",
				"..KTTTTTTTTTTK..",
				"...KKttTTttKK...",
				".....KKMMKK.....",
				"......KMMK......",
				"......KMMK......",
				".....KMMMMK.....",
				"....KKKKKKKK....",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		"ui_pawn":
			return [
				".....KKKKKK.....",
				"....KRWWRRRK....",
				"....KRRRRRRK....",
				"....KRRRRRRK....",
				".....KrrrrK.....",
				"....KKKKKKKK....",
				"....KRRRRRRK....",
				"...KRRRRRRRRK...",
				"...KRRRRRRRRK...",
				"..KRRRRRRRRRRK..",
				"..KrrrrrrrrrrK..",
				"..KKKKKKKKKKKK..",
				"................",
				"................",
				"................",
				"................",
			]
		"ui_crown":
			return [
				"................",
				".KK....KK....KK.",
				".KYK..KYYK..KYK.",
				".KYYKKYYYYKKYYK.",
				".KYYYYWYYWYYYYK.",
				".KYYRYYBYYRYYYK.",
				".KYYYYYYYYYYYYK.",
				".KOOOOOOOOOOOOK.",
				"..KKKKKKKKKKKK..",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		"ui_workshop":
			return [
				"......KKKK......",
				"....KKGGGGKK....",
				"...KGGWGGGGGK...",
				"..KGGK.KK.KGGK..",
				"..KGGK....KGGK..",
				"..KGGK....KGGK..",
				"..KGGK.KK.KGGK..",
				"...KGGGGGGGGK...",
				"....KKDDDDKK....",
				"......KKKK......",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
		_:
			return [
				"....KKKKKKKK....",
				"..KKYYYYYYYYKK..",
				".KYYWYYYYYYYYYK.",
				".KYYYYYYYYYYYYK.",
				".KYYYYYYYYYYYYK.",
				"..KKYYYYYYYYKK..",
				"....KKKKKKKK....",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
				"................",
			]
