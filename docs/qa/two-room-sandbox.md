# 双房间改图副本

2026-12-15 从 `8cfcc20` 的 `Lvl_TwoRoom_Blockout` 在 UE 内复制出 `/Game/OFFAIR/Levels/Lvl_TwoRoom_Sandbox`，再从 `faa2bc9` 独立克隆为 `OFFAIR_Sandbox` 工程。实验工程的编辑器启动地图为 Sandbox，游戏默认和打包地图仍为原图。

只在 `OFFAIR_Sandbox/OFFAIR.uproject` 内改动。它与原工程的资产、脚本、插件和 Git 仓库独立。实验工程内部两张图仍共用蓝图、材质、网格和 C# 逻辑。现有生成脚本可能直接加载 Blockout。两个工程的关卡名相同，使用 MCP 写入前必须从编辑器加载日志核实工程绝对路径。

复制时核对两图的 1,397 个 Actor 相对路径和 143 项资产依赖一致，原图 SHA-256 未变。副本 Map Check 为 0 错误、0 警告，Windows 编辑器 PIE 使用 BP_RegionGameMode 启动并退出。未做完整通关、导航、打包或 macOS 验证。

隔离后核对 1,730 个受版本控制的文件（含子模块）均为独立文件，663 个 Content 文件内容一致。首次启动遇到 UAT 并发冲突，单独生成 RuntimeGlue 并完成托管编译后，首次窗口发生 D3D12 GPU 崩溃。重启后日志确认从实验目录加载地图与 Offair.Managed.dll，地图检查为 0 错误、0 警告，C# 热重载就绪。引擎初始化时另有两条 LogAutomationTest Condition failed，未定位原因。独立工程未复测 PIE 或长时间稳定性。
