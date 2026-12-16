# 双房间改图副本

## Shift 切换奔跑

Sandbox 已取消长按前进自动加速，操作与可调参数见[移动说明](../engineering/first-person-motion.md)。Windows UE 5.8.3 托管构建通过。[移动专项](../../Tools/unreal/validate_body_motion.py) 41/41 通过，覆盖左右 Shift 单击、长按防重复、松开移动键后恢复奔跑、横移和后退、Tab 按住跨界、监控退出与死亡复位。按住 W 两次切换，实测速度为 460 → 660 → 460 cm/s。平视步行和奔跑时镜头相对高度峰谷差约 1.18 和 1.70 cm，奔跑时 FOV 采样约 95.41°，控制器朝向未改变。移除 Sandbox 的 Shift 调试绑定后，复测日志无调试翻页。

[渲染专项](../../Tools/unreal/validate_player_presentation.py) 14/14 通过，检查了奔跑时 SHIFT Walk 提示和第一人称手部。另用 Saved 下临时 .NET 测试对比关闭 RunKick 和 RunFootfall 的曲线。在 30、60、120 FPS 固定步长模拟中，新增镜头位移峰值约为起跑 0.53 cm、持续奔跑 0.19–0.32 cm、减速 0.50–0.51 cm。测试使用引擎按键注入，未做真人键鼠、耳机混音、完整通关、打包或 Mac 验证。原有 CS8604 警告和启动时两条 LogAutomationTest Condition failed 仍在。

## 空手近景手指修正

Windows UE 5.8.3，Sandbox 的 `validate_player_presentation.py` 离屏 PIE 通过 13 项。前进时采样 18 次，两手共 20 段指骨长度波动均小于 0.05 cm，平视时食指根部始终高于小指根部。检查了左右摆臂截图、停步恢复、死亡清理与复活模型。旧网格占用导致原位重导失败，改用独立的 SK_OA_StrideHands。C# 构建通过，仍有 RegionLoopDirector.cs 的 CS8604 和引擎启动时两条 LogAutomationTest Condition failed。未做真人手感、完整通关、打包或 Mac 验证。

## 2026-12-15 玩家模型和移动表现

使用用户提供的 model.fbx，绑定到 Sandbox 玩家实际使用的骨架。新增 3 个网格、1 个材质、1 张贴图和 6 段移动音效。见[角色表现和作者流程](../engineering/first-person-motion.md)。不改地图、模板或原工程。参考骨架导出需要有渲染的 UE，首次 NullRHI 导出触发 MeshObject 断言，随后用 RenderOffscreen 导出成功。首次中间 FBX 写入不兼容，改用引擎自带 Autodesk SDK。早期两个网格导入有平滑组提示，随后近景摆臂网格使用细分、平滑组及导入法线。旧网格在编辑器使用中未强制覆盖，通过组件显式指定服装材质。首次热重载的属性生成报错已修复。

Windows 托管编译、热重载与 MSVC 作者工具编译通过。保留原有 CS8604 警告。渲染 PIE 中 [validate_player_presentation.py](../../Tools/unreal/validate_player_presentation.py) 通过 11 项。检查了两套动画图、服装、近景网格、声音引用、手腕交替、松键及死亡恢复。初测平视时手腕在运动但网格不可见，扩大第一人称渲染范围后，人工检查正面、低头与跑步截图，确认贴图及左右手分别入镜。截图测试用临时机位、键盘注入及局部慢放。手指仍有近景弯曲偏硬的情况。

最终版 [validate_body_motion.py](../../Tools/unreal/validate_body_motion.py) 在 Windows NullRHI PIE 通过 28 项，包括受击时视点位移、瞄准朝向不变、恢复稳定、起跳落地、持卡重试、C1 进出及 GM C2 死亡恢复。未做真人操作与耳机混音评估、完整两条通关路径、不同画幅、性能对比、打包或 Mac 测试。引擎初始化两条既有 LogAutomationTest Condition failed 仍出现。未从空内容目录重跑全部作者流程。

## 2026-12-15 第一人称移动试调

[参数与扩展](../engineering/first-person-motion.md)。独立工程 Windows 托管构建成功，保留原有 CS8604 警告。编辑器首次增量编译漏掉新增文件，随后确认 C# 热重载完成。Windows NullRHI 离屏 PIE 的 [移动专项](../../Tools/unreal/validate_body_motion.py) 最终 26/26 通过。短移 460、持续前进 660 cm/s，跑动采样约 94.37°，停步后约 90°。覆盖横移、跳跃落地、红信首次复活、Tab、受控战斗取卡、C1 进出、持卡复活、奔跑中 GM 接入 C2 和远程死亡恢复。

采用引擎输入注入及固定站位，未做真人键鼠和画面舒适度评估，未走完整免战、谜题、B 和结尾路径，未测打包和 macOS。引擎初始化期间仍记录两条既有的 LogAutomationTest Condition failed。

## 工程隔离

2026-12-15 从 `8cfcc20` 的 `Lvl_TwoRoom_Blockout` 在 UE 内复制出 `/Game/OFFAIR/Levels/Lvl_TwoRoom_Sandbox`，再从 `faa2bc9` 独立克隆为 `OFFAIR_Sandbox` 工程。实验工程的编辑器启动地图为 Sandbox，游戏默认和打包地图仍为原图。

只在 `OFFAIR_Sandbox/OFFAIR.uproject` 内改动。它与原工程的资产、脚本、插件和 Git 仓库独立。实验工程内部两张图仍共用蓝图、材质、网格和 C# 逻辑。现有生成脚本可能直接加载 Blockout。两个工程的关卡名相同，使用 MCP 写入前必须从编辑器加载日志核实工程绝对路径。

复制时核对两图的 1,397 个 Actor 相对路径和 143 项资产依赖一致，原图 SHA-256 未变。副本 Map Check 为 0 错误、0 警告，Windows 编辑器 PIE 使用 BP_RegionGameMode 启动并退出。未做完整通关、导航、打包或 macOS 验证。

隔离后核对 1,730 个受版本控制的文件（含子模块）均为独立文件，663 个 Content 文件内容一致。首次启动遇到 UAT 并发冲突，单独生成 RuntimeGlue 并完成托管编译后，首次窗口发生 D3D12 GPU 崩溃。重启后日志确认从实验目录加载地图与 Offair.Managed.dll，地图检查为 0 错误、0 警告，C# 热重载就绪。引擎初始化时另有两条 LogAutomationTest Condition failed，未定位原因。独立工程未复测 PIE 或长时间稳定性。
