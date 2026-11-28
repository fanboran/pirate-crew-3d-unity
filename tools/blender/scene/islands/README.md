# tools/blender/scene/islands —— 旧「云场翻译」脚本

> **`translate_cloudfield.py` 做什么**：把 C# 低模生成器 `CloudFieldGeometry` 的 11 朵环形云场几何
> 逐行翻译成 Blender 无头脚本（确定性整数哈希逐位复刻），导出 FBX。
>
> **现状：不要跑**。脚本的产物路径就是**现役第 1 关的 `pirate-crew/Assets/Art/Models/SceneKit/CloudWalk.fbx`**，
> 跑了会直接覆盖现役场景件。第 1 关现在的布局真源是
> `tools/blender/scene/cloudsea/cloudsea_common.py` 的 `PLATFORMS`（7 座云台），
> 重建走 `tools/blender/scene/cloudsea/assemble_cloudsea.py`。本脚本没有现行消费者，只作沿革保留。

## 原用法（仅供查证，不要在生产工作区执行）

```bash
"F:/SteamLibrary/steamapps/common/Blender/blender.exe" -b --factory-startup \
    -P tools/blender/scene/islands/translate_cloudfield.py -- --samples 48
#   --no-render / --samples N / --res N
```

产物（若执行）：`Assets/Art/Models/SceneKit/CloudWalk.fbx`（2 节点 WarmWhite / PaleGold）与
`docs/images/level-islands/cloud_field-{top,front34,side}` 预览。

## 坐标口径

C# 几何在 Unity 世界系（云场中心 = 原点）；映射 Unity(x,y,z) → Blender(x,−z,y)
（与 `style_tokens.export_fbx` + `bakeAxisConversion` 链一致，面绕序原样保留）。
