# 音频素材与接入

运行时只播放已经导入的正式实录或原创片段。没有素材时，游戏可以正常运行；缺哪个槽位，哪个槽位不出声。编辑器、`ArtGate` 与宣发录制都不应把空目录判为需要填充的故障，不生成或跨项目同步旧占位音频。

## 正式录音怎么接

1. 核对片段的来源与用途，只把确认用于本项目的成品放进 `Assets/Resources/CheckersBrawlAudio/`。Unity 使用常规音频导入；这一步不会修改录音原件。不要从历史版本或其他项目批量回填。
2. 文件名取 `SfxCatalog.AssetFileName`：例如 `SfxExplosion.wav`（战斗）、`AmbientBedPad.wav`（环境）、`MusicVictoryJingle.wav`（音乐）。保留现有 slot 和前缀；若有变奏，按 `AudioClipLookup` 的登记加 `_2`、`_3`、`_4`。只提供一个或只提供可用的变奏也能播，无需补齐占位片。
3. 点声源选单声道，环境底床素材检查循环接缝；UI 与结算乐句走 2D。素材进入对应实战事件或明确的 UI 播放口，使用现有总音量、音效、环境音、音乐总线与爆炸闪避。音量及空间参数见 `SfxCatalog`、`VolumeMixer`、`AudioDynamics`，事件入口见 `AudioService` 和 `AudioEventMapper`。

录屏只录画面或显式选定独立音轨时，不需要将该音轨塞进游戏的 Resources。验证有声版本须用正式片段走实际 Unity 入口；无素材的空项目只核对静默降级，不能算实录验收通过。
