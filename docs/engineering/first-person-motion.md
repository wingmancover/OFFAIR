# Sandbox 第一人称移动试调

这版用于比较近距离站位和长距离跑动。只在独立实验工程生效，使用同一 RegionLoopDirector 的两张图都会应用。保留模板的移动输入、跳跃、空气控制、碰撞和鼠标转向，不占用 Shift。以下均为可调整的试验值。

## 如何体验

在 Sandbox 按 Play，沿 A 前方直线按 W 一秒后松手，再用 A/D 横移、空格跳跃。尝试走近红信时小步调整，注意停步后视野是否稳定。持卡复活后尝试在进入 C1 前跑动，确认 Q 返回仍能准确找到之前看的目标。

短移上限 460 cm/s。实际前向速度超过 345 cm/s 且前进分量足够时，保持 0.32 秒后开始提速，再用 0.48 秒平滑升到 660 cm/s。横移、倒退、被墙挡停会退出提速；空中暂停计时。起步加速度 2350，行走制动减速度 1800，单位 cm/s²。

## 调参与扩展

- [FirstPersonMotion.cs](../../Script/OFFAIR/FirstPersonMotion.cs) 不依赖 UE。MotionProfile 集中定义速度、步幅、镜头幅度和落地权重。Step 接收本体局部速度和离地状态，输出 BodyFrame。步相跟随水平速度，落地吸收量来自本次腾空的最大下落速度。
- [RegionBodyMotion.cs](../../Script/OFFAIR/RegionBodyMotion.cs) 负责 UE 接入。在 Traversal 中覆盖参数，例如 `new(MotionScale: 0)` 可关闭位移和视野变化，保留移动曲线。只去掉视野变化可用 `new(ExtraFov: 0)`。默认最大增量为 5°。不写控制器旋转或监控相机。
- 新增姿态时由一个入口选择移动参数，在 BodyFrame 汇总反馈，避免多个模块同时覆盖速度或镜头。下蹲、翻越等需要碰撞处理的能力应由角色移动层负责；姿态改变基础眼高前先释放本层，恢复后重新采集基准。
- [RegionLoopDirector.cs](../../Script/OFFAIR/RegionLoopDirector.cs) 在输入处理后更新本体。锁输入时立即释放镜头，GM、非本体视角和演出期间暂停。释放时归还原始速度、加速、制动、眼位和 FOV，清空步相、惯性、提速和落地历史。没有独立计时器、异步回调或跨循环保存的数据。

## 验证

[validate_body_motion.py](../../Tools/unreal/validate_body_motion.py) 使用 Sandbox 地图和现有 PIE 测试夹具。结果写入 `Saved/BodyMotion/puzzle-result.json`。以当前运行的报告为准，不能用编辑器退出码代替断言。
