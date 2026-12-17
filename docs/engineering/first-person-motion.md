# Sandbox 第一人称移动试调

## 独立测试场 Lvl_3C_Test

在 **OFFAIR_Sandbox** 的 Content Browser 打开 `/Game/OFFAIR/Levels/Lvl_3C_Test`，以 Player Start 开始 Play。地图自带 `BP_3C_Mode` 和 `BP_3C_Pawn`，不会更换双房间默认角色。没有修改编辑器、独立游戏或打包的默认地图。

| 站点 | 体验 |
|---|---|
| 左侧蓝色通道 | Ctrl 切换蹲伏。低顶阻止站起，移出后才可恢复站姿。绕到训练无人机背面，蹲下看向青色背灯，出现提示后按 F。 |
| 正中障碍 | 对正矮栏或高台，出现提示时按 Space 翻越或攀上。无提示时正常跳跃。 |
| 右侧跑道 | 按住左或右 Shift 向前奔跑，松开后恢复步行。奔跑中保持 Shift 并按 Ctrl 滑行，结束时保持蹲伏。 |
| SIGNAL KEY | E 同时拾取耳机和信号钥匙。瞄准左上方青色机位按 Q，转动鼠标将中心对准琥珀色面板，按 E 抬起闸门，Q 回到本体。 |
| 后场 | 通过闸门后在标有 SIMULATOR 的展台按 E 拾取 HUSH 消音手枪，自动切到 3 号位。起始弹量为零，地面有两份补给，各按 E 领取一次，每份 3 发。可回收道具只有一份，投出后需在停留位置回收。 |
| 任意位置 | Tab 显示按键表。Backspace 完整重置测试场，清除装备与本轮状态，无需重开 PIE。 |

此图运行时的 `LabProfile` 和 `LabSneakSpeed` 设定步行、奔跑、蹲行上限为 420、740、260 cm/s。蹲姿过渡 0.15 秒，滑行约 0.58 秒。奔跑在 0.17 秒内提高速度上限，视野由 95° 逐渐拓宽至 103.5°。落脚震动和身体重心的侧移随步相变化，只移动本体视点，不修改瞄准朝向。场景不含宿舍、对白或正式剧情。

### 第一人称动作

- [手臂姿态](../../Script/OFFAIR/MotionLabPresentation.cs) 按步相、速度与姿态混合手腕轨迹和手指弯曲。步行放松，蹲行收小幅度，奔跑屈臂交替前摆。[骨骼求解](../../Script/OFFAIR/RegionBodyMotion.cs) 只在测试场将本地姿态网格肩线对齐至眼下约 23.5 cm，避免蹲下时肩膀仍留在站立高度。镜头来源和世界模型不跟随这层修正。
- 蹲伏暗角跟随 0.15 秒的蹲姿过渡。测试场初始化时在内存生成一张 128 × 128 的透明度纹理，四周渐暗，中心透明。[HUD](../../Script/OFFAIR/MotionLabTools.cs) 在绘制文字和准星前叠加一次。低顶挡住起身时保留暗角，接入监控时隐藏，返回后按身体姿态显示。死亡和重置沿用蹲姿权重归零。
- 空手奔跑时，左右手指随奔跑权重逐渐握拳，减速时放松。手腕朝向跟随当帧肘到腕的方向，拳头略向内收。手里有道具时，该手优先使用对应的握持姿势。左手信号钥匙和右手训练道具分别挂在本地姿态网格的 `hand_l` 和 `hand_r` 上，首次解算后将相对掌心的位置和朝向换算到手骨空间。随后由手骨带动道具，抬手、聚焦和呼吸位移只施加到手腕。左手拇指三节在手掌坐标系中分别定位，末节按 `SK_OA_StrideHands` 的 `thumb_03_l` 局部 +X 轴弯向设备面板，保持指尖向下。
- [HUSH 右手动作](../../Script/OFFAIR/MotionLabPistol.cs) 使用独立的 `hand_r` 挂点。右腕和肘部随移动姿态过渡，右键聚焦时收向画面中线。左手沿用空手时的蹲行、握拳与摆动。拾取 HUSH 和地面补给不会触发左手伸手动作。左键每按下一次消耗一发，空弹不消耗。右手播放 0.19 秒的独立反馈，切换、收起、接入监控、复位时清零。监控和动作占用期间也跟踪左键状态，避免按住时在恢复控制后重复触发。复位后恢复展台和补给，清空本轮装备与弹量。
- [HUSH 生成脚本](../../Tools/unreal/build_motion_lab_pistol.py) 仅写入 `/Game/OFFAIR/MotionLab/` 下的 `SM_LabHush` 和 `S_LabHush` 两项资产，重用网格保存函数。展台与第一人称共用前者，后者为 0.24 秒的低音量电子音效。训练无人机没有听觉警戒逻辑。测试图仍未加入打包列表，未来打包该图要显式包含上述两项动态加载资产。
- 平持飞刀时，第一人称右肩基准随镜头俯仰。准备时左臂也随视角抬起，肘部偏向外侧，掌骨方向按当帧前臂方向解算。右拇指末节按 `thumb_03_r` 的局部 −X 轴定位。手骨挂点保持固定，第一人称姿势与世界模型分开计算。
- [飞刀准备和投掷动作](../../Script/OFFAIR/MotionLabThrow.cs) 在右键按住时让右手撤到画外、左手伸到左下前景，站定时场景水平视野从 95° 收到 82°。仅松开右键会恢复平持。直接左键有一次短后撤，充分准备后左键会更早出手。两种动作都在右手挥入后松手，手指张开，手臂向左下随动再收回。
- 动作时间按游戏帧推进。左键到离手间隔由准备权重在 0.15 至 0.10 秒间插值，跨过离手时刻只触发一次。该帧用当前本体视角生成飞行，剩余帧时长交给飞行更新。出手前切换装备、接管监控、翻越、滑行或进入击倒会取消动作，飞刀仍可用。离手后打断收手不影响场景飞行。回收、死亡和完整重置会清空动作进度，无延迟回调。
- 腕部和手指姿势由本帧动作权重生成，无额外计时器。接管监控、死亡和重开时清空装备显示及举手进度。已绑定的局部偏移随本地网格复用，不保存到下一次会话。
- [可回收飞刀](../../Script/OFFAIR/MotionLabFlight.cs) 按 2 选中，左键投出。准星提供轨迹参考点，出手后沿低弧线快速飞行，实际命中由飞行中逐段检查的第一个接触面决定。刀尖停在接触点，闸门移动时跟随，训练靶离线时留暗色外壳。仍需靠近、对准并按 E 取回。飞行中不能取回或重复投出，切换装备和视角不撤销飞行。
- 飞行轨迹和拖尾只属于本轮。命中时隐藏拖尾，回收、死亡或 Backspace 重置时解除附着、移除临时外壳、清空飞行状态。只有完全没有命中并飞出场地的情况才会将拾取物放回出手处，仍需 E。命中太高时有可能无法靠近回收。
- [网格生成脚本](../../Tools/unreal/build_motion_lab_token.py) 只生成 `/Game/OFFAIR/MotionLab/SM_LabSignalBlade`。手持和场景实例共用一个网格，运行时替换关卡里 `LabDisc` 的占位方块。脚本只需在修改网格时单独运行。若将测试场加入打包，需把此动态加载资产列入 Cook。无碰撞布景的补充检测限于标有 `OA_3C_AUTHORED` 的较大、轴对齐静态方块，其他交互不受影响。
- [翻越与攀上](../../Script/OFFAIR/MotionLab.cs) 分别用 0.72 和 0.86 秒。双手先后伸出、撑压、向外收回，镜头以连续弧线跟随。胶囊体按带碰撞扫描的分段路径移动，仅支持沿测试道正反方向跨越已登记的障碍。动作中重置会解除移动限制并退出飞行模式。
- [蹲伏击倒](../../Script/OFFAIR/MotionLabTools.cs) 需要落地、实际蹲伏、无遮挡且在 160 cm 内。无人机镜头朝局部 −X，背灯在局部 +X，按无人机当前朝向判断背后约左右各 49°。动作持续 0.84 秒，双手向背板伸出，接触时背灯熄灭、机身下沉，收手后才记为离线。动作期间屏蔽移动、转向、重复交互和设备切换，结束、目标失效、死亡或完整复位会解除限制。无人机还在时恢复原变换和灯光，离线状态由原有隐藏与碰撞标记维护。过程逐帧驱动，没有跨尝试计时器。

以上是第一人称程序化动作，手掌位置由视点与动作进度估算，未制作固定在场景表面的手掌接触约束或人形敌人配对动画。

**作用域与复位**　[MotionLab.cs](../../Script/OFFAIR/MotionLab.cs) 仅在导演实例显式启用 MotionLab 时执行，引用由关卡作者脚本绑定。复用 Sandbox 内的基础导演、角色、HUD、移动和材质，未复制整套框架。正常双房间地图该开关默认关闭。死亡复位时只携带已拾取的耳机与钥匙，清空计数、飞行状态、交互、动作、监控和镜头反馈，恢复登记的可变对象。旧 AttemptId 的死亡请求失效。无跨会话存档。

**重建与验证**　先按 [UnrealSharp 接入](unrealsharp.md) 完成 managed-build。需要重制时才在 UE 里运行 [build_motion_lab.py](../../Tools/unreal/build_motion_lab.py)，它只重建测试图的 OA_3C_AUTHORED 标记层，重新配置两张专用子蓝图。手工布景保持独立标签。运行 [validate_motion_lab.py](../../Tools/unreal/validate_motion_lab.py) 的报告在 Saved/LabPIE/puzzle-result.json，截图需要有渲染的 PIE。

## 双房间现有手感

这版用于比较近距离站位和长距离跑动。只在独立实验工程生效，使用同一 RegionLoopDirector 的两张图都会应用。保留模板的移动输入、跳跃、空气控制、碰撞和鼠标转向。Sandbox 的 DefaultInput.ini 解除左右 Shift 的调试翻页绑定。

## 如何体验

在双房间地图按 Play。按住 W 会一直步行。点按左或右 Shift 开启奔跑，松开 Shift 仍会跑，再按一次切回步行。HUD 显示下一次操作，步行时显示 SHIFT Sprint，开启后显示 SHIFT Walk。长按不会连续切换。

步行上限 460 cm/s。开启奔跑后，向前或斜前移动达到步速的 45% 时开始提速，速度上限用 0.22 秒升到 660 cm/s。横移和后退使用步速。停步不取消选择，站定时切换没有震动。空中不从步行起跑。打开记录、进入监控、GM、锁定演出或死亡时清除选择和镜头反馈。退出时仍按住 Shift 需松开后再按。

## 调参与扩展

- [FirstPersonMotion.cs](../../Script/OFFAIR/FirstPersonMotion.cs) 不依赖 UE。Step 接收本体局部速度、离地状态及当前是否请求奔跑，输出 BodyFrame。测试场按住任一 Shift 即请求奔跑，松开最后一个 Shift 时减速。双房间保留点按切换。MotionProfile 中 RunRamp 控制提速时间，RunKick 控制起跑和减速时短暂的前后、上下位移，RunFootfall 控制跑步时每次脚落地的附加震动。步相跟随水平速度，落地吸收量来自本次腾空的最大下落速度。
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
