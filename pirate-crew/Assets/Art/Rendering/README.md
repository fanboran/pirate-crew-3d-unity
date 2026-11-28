# Assets/Art/Rendering —— 渲染侧资产

| 资产 | 作用 | 现状 |
| --- | --- | --- |
| `BattleGlobalVolumeProfile.asset` | 战斗场景的 Global Volume 后处理栈 | 六个组件全部停用（`active: 0`），参数保留；现役 PostLine 链不依赖后处理栈（像素化与描边都在屏后链上完成） |

URP 的 Renderer / URPAsset 在 `Assets/Settings/URP/`，不在这里；渲染器特性的挂载与摘除脚本在
`Assets/Editor/`。

现役渲染口径见 [渲染管线.md](../../../../docs/技术/渲染/管线/渲染管线.md)。
