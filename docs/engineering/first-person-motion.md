# Sandbox 第一人称移动试调

这版用于比较近距离站位和长距离跑动。只在独立实验工程生效，使用同一 RegionLoopDirector 的两张图都会应用。保留模板的移动输入、跳跃、空气控制、碰撞和鼠标转向。Sandbox 的 DefaultInput.ini 解除左右 Shift 的调试翻页绑定。

## 如何体验

在 Sandbox 按 Play。按住 W 会一直步行。点按左或右 Shift 开启奔跑，松开 Shift 仍会跑，再按一次切回步行。HUD 显示下一次操作，步行时显示 SHIFT Sprint，开启后显示 SHIFT Walk。长按不会连续切换。

步行上限 460 cm/s。开启奔跑后，向前或斜前移动达到步速的 45% 时开始提速，速度上限用 0.22 秒升到 660 cm/s。横移和后退使用步速。停步不取消选择，站定时切换没有震动。空中不从步行起跑。打开记录、进入监控、GM、锁定演出或死亡时清除选择和镜头反馈。退出时仍按住 Shift 需松开后再按。

## 调参与扩展

- [FirstPersonMotion.cs](../../Script/OFFAIR/FirstPersonMotion.cs) 不依赖 UE。Step 接收本体局部速度、离地状态及本帧切换事件，输出 BodyFrame。MotionProfile 中 RunRamp 控制提速时间，RunKick 控制起跑和减速时短暂的前后、上下位移，RunFootfall 控制跑步时每次脚落地的附加震动。步相跟随水平速度，落地吸收量来自本次腾空的最大下落速度。
- [RegionBodyMotion.cs](../../Script/OFFAIR/RegionBodyMotion.cs) 负责 UE 接入。在 Traversal 中覆盖参数，例如 `new(MotionScale: 0)` 可关闭位移和视野变化，保留移动曲线。只去掉视野变化可用 `new(ExtraFov: 0)`。默认最大增量为 5.5°。不写控制器旋转或监控相机。
- 新增姿态时由一个入口选择移动参数，在 BodyFrame 汇总反馈，避免多个模块同时覆盖速度或镜头。下蹲、翻越等需要碰撞处理的能力应由角色移动层负责；姿态改变基础眼高前先释放本层，恢复后重新采集基准。
- [RegionLoopDirector.cs](../../Script/OFFAIR/RegionLoopDirector.cs) 在输入处理后更新本体。锁输入时立即释放镜头，GM、非本体视角和演出期间暂停。释放时归还原始速度、加速、制动、眼位和 FOV，清空步相、惯性、提速和落地历史。没有独立计时器、异步回调或跨循环保存的数据。

## 验证

[validate_body_motion.py](../../Tools/unreal/validate_body_motion.py) 使用 Sandbox 地图和现有 PIE 测试夹具。结果写入 `Saved/BodyMotion/puzzle-result.json`。以当前运行的报告为准，不能用编辑器退出码代替断言。

## 角色表现

仅在独立工程运行时替换玩家两个组件的网格，沿用原骨架与动画蓝图。编辑器中模板默认模型不变。全身使用 `SK_OA_Player`，本体使用去除头颈面的 `SK_OA_View`，空手摆臂近景使用细分的 `SK_OA_StrideHands`。第一人称网格的 BoundsScale 扩大到 3，避免手臂伸到参考姿势包围盒之外后被错误剔除，不修改胶囊体。游戏内过场的专用道具手套仍独立。新网格、衣料、鞋底和落地音效位于已有 Cook 目录 `Content/OFFAIR/Region/Recall/Player/`。

空手移动时，本地姿态组件复制动画图的骨骼姿态，通过肩肘两段求解和腕部朝向叠加摆臂。原相机保持挂在源网格头骨上，手部动作不反向带动相机。停步、装备切换、读信、GM、远程控制、死亡和演出时恢复源网格。姿态组件随玩家存续、无碰撞，不注册为关卡临时物。音效引用保留到会话结束；单次短音自然衰减，不启用循环、定时器或跨尝试回调。

步相每半周期产生一次脚步事件，移动中的衣料、起跳和落地分别触发，落地力度取自下落速度。MotionProfile 的 ArmScale 和 ShakeScale 可分别设为零以停用摆臂、短震动；MotionScale 仍控制镜头位移和视野。震动不修改输入朝向。

### 作者流程

已提交运行资产，正常使用不需要转换工具。仅重制时在无其他编辑器占用这些包的工作副本中执行。以下工具针对本次提供的单网格、内嵌 JPG、Mixamo T 姿势 FBX 和 UE 5.8 模板，不是任意骨架转换器。

1. 在有渲染的 Sandbox 编辑器运行 [export_player_reference.py](../../Tools/unreal/export_player_reference.py)，在 PIE 读取实际玩家并导出 `Saved/AvatarBuild/Reference.fbx`。不要用 NullRHI 导出。
2. 使用带 bpy 4.3.0 与 NumPy 1.26.4 的 Python 3.11 运行 [bind_player.py](../../Tools/unreal/bind_player.py)，最后一个参数是用户提供的 FBX。工具仅在 Saved 下写入源文件副本、贴图和蒙皮中间数据。原始 FBX 不入库。
3. 用 MSVC x64 的 /MD、/EHsc、/std:c++17、/DFBXSDK_SHARED 编译 [write_player_fbx.cpp](../../Tools/unreal/write_player_fbx.cpp)，头文件和 libfbxsdk.lib 使用 UE 安装目录下的 FBX SDK 2020.2，DLL 取自 Engine/Binaries/Win64。在 Saved/AvatarBuild 分别以 SK_OA_Player、SK_OA_View、SK_OA_StrideHands 为参数运行。
   仅重做空手近景时，在 FBX 路径前加 `--stride-only` 运行绑定脚本，再只转换 `SK_OA_StrideHands`。每指前两段按目标骨节的方向和长度绑定，指尖延续第二段方向。旧 `SK_OA_Stride` 保留作加载失败时的回退。摆臂时用食指与小指的相对位置约束腕部旋转，起停按移动权重混合指姿。每帧从动画重新取姿，不跨死亡保留。
4. 通过 UE 运行 [build_player_presentation.py](../../Tools/unreal/build_player_presentation.py) 导入准备好的文件并生成六段原创 PCM 音效。跳过同名资产。更换来源时先在独立路径验证，不要直接覆盖已加载包。
5. [validate_player_presentation.py](../../Tools/unreal/validate_player_presentation.py) 在有渲染的 PIE 临时调整相机并截图，不保存地图。检查 `Saved/PlayerPreview/` 下的 JSON 与截图。
