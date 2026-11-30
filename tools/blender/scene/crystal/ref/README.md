# 参考金锭（build 输入，不入 Unity 资产库）

`GoldIngot.fbx` 来自参照工程 **SL0ANE/SloanePixelartRenderPipeline** 的
`Assets/Models/GoldIngot/GoldIngot.fbx`（Blockbench 4.10.4 导出，ASCII FBX）。

- 用途：`../crystal_kit.py` 的 `load_ingot()` 直接解析该文件的 `Vertices` /
  `PolygonVertexIndex` 两段数组重建网格（Blender 5.3 的 FBX 导入器不支持 ASCII FBX）。
  金锭与铁锭是**同一网格换材质**（与参照工程 `Scenes/006 Gold.unity` 里金/银锭的做法一致）。
- 许可：MIT（Copyright (c) 2024 Sloane），全文见 `LICENSE-Sloane-MIT.txt`。
