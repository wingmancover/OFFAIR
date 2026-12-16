# 双房间改图副本

2026-12-15 从 `8cfcc20` 的 `Lvl_TwoRoom_Blockout` 在 UE 内复制出 `/Game/OFFAIR/Levels/Lvl_TwoRoom_Sandbox`，用于大幅调整布局。启动、游戏默认和打包地图仍为原图。重新启动后请手动打开 Sandbox 再编辑。

副本独立保存关卡内 Actor 的位置、摆放和实例属性。蓝图、材质、网格、C# 逻辑仍共享。需要改资产本身时先复制并仅在副本重绑。现有生成脚本可能直接加载原图，运行前须核对目标和写入范围。

复制时核对两图的 1,397 个 Actor 相对路径和 143 项资产依赖一致，原图 SHA-256 未变。副本 Map Check 为 0 错误、0 警告，Windows 编辑器 PIE 使用 BP_RegionGameMode 启动并退出。未做完整通关、导航、打包或 macOS 验证。
