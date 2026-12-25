# 双房间改图副本

## 2026-12-24 · 左键连点与对拳后右小腿上挑

- 修改仅在隔离工程。普通拳连点时，松手与重按落在同一帧或相邻两帧，都先结束前一次输入，再独立计时。保留完美闪避的反击判定和原有蓄力时间。原版在同帧测试中从 `CHARGING` 进入 `CHARGED` 后误出 `HEAVY`，修改后两组各 15 次短按都只出普通拳。另在 30 Hz 下各连点 32 次，再验证单击与主动长按，8 项通过。
- 右腿由[对拳动作](../../Script/OFFAIR/MotionLabClash.cs)驱动。第一人称起脚时临时恢复真实深度，命中由右踝向膝盖方向 26% 处承担。[世界模型](../../Script/OFFAIR/MotionLabWorldBody.cs)左脚支撑，髋部前送。收腿、动作取消、重试清理镜头比例和接触点。没有修改地图、动作文件或共享骨架。
- 60 Hz 无渲染 [闪避与近战](../../Tools/unreal/validate_lab_slip.py) 232 项、[五人擂台](../../Tools/unreal/validate_melee_arena.py) 84 项通过。固定站位下小腿最后一段上升约 35.8 cm，水平移动约 2.5 cm。接触和定格时第一人称前脚掌骨骼分别超过对方两髋中点约 22.5 和 23.1 cm。这里测量骨骼位置，未测逐三角形碰撞。
- Windows UE 5.8.3 托管编译成功，首次热更新缺少 `InputCore` 引用，修复后已确认编辑器重新加载这三个 C# 文件。两组同时渲染时超过 360 秒限制，改为逐组离屏运行。60 Hz [拳击与受击](../../Tools/unreal/validate_lab_reactions.py) 138 项、闪避与近战 232 项通过。半血直接处决的定时检查固定使用站立连拳，避免随机抽到时长和状态不同的动作。正常游戏的选择规则未变。
- 五人擂台另录 960×540、30 fps 视角，核对起脚、接触、停顿、腾空与捂裆倒地。接触到定格期间，世界模型小腿采样点相对目标偏差最大约 2.3 cm，稳定后约 0.4 cm。只测固定站位。前后两版各 95 帧，回放在本地 `Saved/OFFAIR-shin-impact.html`，不提交录制文件。
- 原有 `RegionLoopDirector.cs` 第 825 行 CS8604 和启动时两条 `LogAutomationTest: Error: Condition failed` 仍存在。使用模拟按键和固定测试站位，未用实体鼠标复测，未验证 macOS、打包或完整双房间。

## 2026-12-24 · 红光调至 15%，对拳后上挑命中定格

- 红光概率在隔离场从上一版 30% 调为 15%（最早为 8%），仍按符合条件的主动逼近抽取。五人擂台固定 60 Hz 无渲染 PIE，五轮各 45 秒，关闭伤害，玩家原地不操作，未指定招式。胸前红灯依次亮起 0、2、3、1、3 次，10 项检查通过。短样本仅记录实际出招次数，不能用来推算每拳概率。
- 旧动画文件被占用。用 [UE 作者脚本](../../Tools/unreal/build_lab_clash_lift.py)生成独立的 `AS_LabClashSnap`，保留旧文件、原红光起手和共享骨架。第 88 帧脚背接触，第 92 帧守卫上身前折、双臂外甩，配合伸直右腿停顿约 118 毫秒。观察了 960×540、30 fps 的五人擂台回放，核对起脚、接触、停顿和捂裆。
- Windows UE 5.8.3 托管编译和热重载成功。60 Hz 离屏 [闪避与近战](../../Tools/unreal/validate_lab_slip.py) 229 项通过，含远距离追入、墙边、重试、倒地和释放输入。最后一段右脚上升约 37.7 cm，水平位移约 1.1 cm。还原第一人称显示深度后，脚掌骨骼距设定接触点约 1.4 cm，符合鞋面偏移，定格中保持稳定。测量针对骨骼和预设接触点，不代表逐三角形碰撞精度。关闭渲染的 [五人擂台](../../Tools/unreal/validate_melee_arena.py) 84 项通过。
- 原有 `RegionLoopDirector.cs` 第 825 行 CS8604 和启动时两条 `LogAutomationTest: Error: Condition failed` 仍存在。本轮用测试输入，未手动试玩或验证 macOS、打包及完整双房间。

## 2026-12-24 · 对拳上挑与守卫腾空捂裆

- Windows UE 5.8.3 隔离工程托管构建和编辑器热重载成功。用[独立脚本](../../Tools/unreal/build_lab_clash_lift.py)生成 `AS_LabClashLift`，比对原动画第 36、60、88 帧的拳、骨盆、头与脚部位置。原红光出招动画、地图和共享骨架未改动。
- 固定 60 Hz 离屏 PIE 的[闪避与近战](../../Tools/unreal/validate_lab_slip.py)通过 227 项，[五人擂台](../../Tools/unreal/validate_melee_arena.py)通过 84 项。测试通过设定站位、出招及处决种类，注入游戏输入，覆盖墙边、远距跟进、踢中时重试、物理接管、操作归还和锁定转移。另在关闭渲染的 PIE 运行[反击接近](../../Tools/unreal/validate_lab_counter_entry.py)，通过 49 项。
- 取样时，第一人称右脚掌最后一段上升 34.8 cm，水平移动 2.1 cm，命中点在双膝之间。腾空阶段守卫骨盆上升 19.3 cm，较低的脚踝也抬高了 27.3 cm。检查落地前后的双手位置和侧倒，并查看五人擂台 960×540 回放的关键帧。回放由 95 张截图组成，30 帧每秒，无声。
- 首次关闭渲染时，骨骼采样停在原位。测试中途改刷新策略会重置动画播放。尝试每轮重置都更改该项时，独立测试进程有一次以 0xC0000005 退出，原因未确认。最终只在需要骨骼取样的对拳与过肩摔测试开始前设置，关闭渲染后连续两轮各通过 227 项。
- 仍有既有的 `RegionLoopDirector.cs` 第 825 行 CS8604 警告和 UE 启动时的两条 `LogAutomationTest: Error: Condition failed`。未手动试玩，未回归完整双房间，未验证打包及 macOS。

## 2026-12-24 · 红光主动逼近选招率

- Windows 托管构建、编辑器热重载完成。UE 5.8.3 五人擂台在关闭渲染的 PIE 以固定 60 Hz 测试，两版各 5 轮，每轮 45 秒。玩家起始位置 (360,0)，测试期间关闭伤害，保持不操作，守卫自主选招。统计每名守卫胸前红灯从熄灭到亮起的次数，同一时刻最多一盏亮起。
- 原 8% 依次为 0、1、1、1、0 次，改为 30% 后为 5、0、3、2、4 次。两版各 10 项脚本检查通过。这是短样本，交锋节奏受站位和补位影响，仍可能整轮未出红光。未验证实际键鼠、打包或 macOS。


## 2026-12-24 · 对拳后低位起脚

- Windows UE 5.8.3 隔离工程托管构建、热重载成功。[闪避与近战测试](../../Tools/unreal/validate_lab_slip.py)在固定 60 Hz 离屏 PIE 通过 221 项。新增下看镜头中的足部轨迹和膝盖遮挡检查。以 960×540 画幅计算，右脚掌在起脚、中途、接触的纵坐标分别约为 454、427、344 像素。最后一段上升约 32.3 cm，水平移动约 2.0 cm。对拳、命中停顿、折腰、重试和控制归还也通过。
- 五人擂台固定站位指定对拳，改前、改后各取 74 帧，检查鞋尖从对手两腿间上挑及收腿。新版录制脚本 6 项检查通过。记录来自引擎输入事件，未实测实体键鼠、第三人称阴影、打包或 macOS。既有 CS8604 及离屏启动时两条 `LogAutomationTest: Error: Condition failed` 仍存在。


## 2026-12-24 · 四种正面处决、红眼、右脚上挑和架防节奏

Windows UE 5.8.3 隔离工程，托管编译和编辑器热重载完成。按固定 60 Hz 离屏 PIE 检查，使用受控站位与引擎输入事件。下列 7 组最终共通过 779 项，不累计重复运行。没有重建或保存地图。

- [处决](../../Tools/unreal/validate_lab_finishes.py) 276 项。逐招检查后，将临时测试项 `LabFinishDrill` 设回 0，分别以红光、白光对四个 48 血目标完美闪避。红光实测顺序为过肩摔、对拳、寸拳、站立连拳，白光为过肩摔、对拳、站立连拳、寸拳。这是两次抽样，不代表固定顺序。另测围绳挡住过肩摔时能改用其他招式。站立第十一拳后右摆拳越过中线，命中停顿结束即进入物理模拟。空场首组取髋部比初始高度低 25 cm 时的水平距离约 416 cm，靠绳组在 0.88 秒时约 65 cm。没有设定或保证旋转圈数。
- [闪避和架防](../../Tools/unreal/validate_lab_slip.py) 219 项。双眼亮度峰值与正面完美闪避窗口开启落在同一次采样，命中时归零，白光无红眼。眩晕按 E 和红光完美闪避都测试了对拳。对拳后约 0.90 秒右脚接触，取最后一段右脚掌位移，上升约 15.5 cm，水平约 2.6 cm。另测收腿、折腰、输入归还和中途重试。普通和精英守卫各抽样 12 次，均有不同举臂时机。架防后九次连续轻击无穿透，重击可破防。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 84 项、[三人协同](../../Tools/unreal/validate_lab_squad.py) 91 项。核对红光出招互斥、原目标处决和锁定转移。一次较早的擂台运行在观察时段内没有采到侧翼动作，复跑通过。
- 关闭渲染验证[跨步处决](../../Tools/unreal/validate_lab_counter_entry.py) 49 项、[吸附](../../Tools/unreal/validate_lab_punch_assist.py) 42 项、[背后攻击](../../Tools/unreal/validate_lab_rear.py) 18 项。背后实战用例先前会因随机架防或换人错过出招，改为将侧翼置于补位范围外并等待实际出招动画后连续三次通过。
- 未验证实体键鼠、打包与 macOS。仍有既有 `RegionLoopDirector.cs` 的 CS8604 和每个离屏进程启动时的两条 `LogAutomationTest: Error: Condition failed`，以上统计仅指脚本检查。编辑器曾停留在开发期间的编译错误提示，修复后已确认后续热重载成功，编辑器里未保存的地图保持原状。

## 2026-12-24 · 对拳、站立连拳收尾与蓄力松手

仅改隔离工程。Windows UE 5.8.3 托管编译成功。以下为本轮独立 PIE 测试，使用固定 60 Hz、受控站位和引擎输入事件，共 762 项。没有执行地图生成。

- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 84 项、[闪避](../../Tools/unreal/validate_lab_slip.py) 216 项。红光完美闪避自动对拳，确认右拳相抵、扣腕、膝击、肘击、目标切换和中途重试。普通红光命中仍扣 28 血。检查 `red-hurt.png`，左下角显示 72 HP，保留伤害方向和红边，下方中央没有文字和读条。
- [处决](../../Tools/unreal/validate_lab_finishes.py) 211 项。站立十一拳之后，右摆拳扫过脸侧并越过中线，左手压低避让。最后一拳只结算一次。第一组擂台实测物理交接后，肩线转过约半圈，髋部向前移动 362 cm、向左移动 170 cm 后落地。地面十一拳仍接扫踢，另测寸拳、背后处决和重试。
- [蓄力及受击](../../Tools/unreal/validate_lab_reactions.py) 135 项。按住约 0.20 秒松开不造成伤害，下一次轻点只出一拳。约 0.55 秒取消后逐帧确认回到拳架。蓄满释放和白光反击均检查命中与回响。
- 关闭渲染进行[背后出招](../../Tools/unreal/validate_lab_rear.py) 18 项、[跨步处决](../../Tools/unreal/validate_lab_counter_entry.py) 49 项与[近战吸附](../../Tools/unreal/validate_lab_punch_assist.py) 42 项检查。
- [混音](../../Tools/unreal/validate_lab_foley.py) 7 项。用 `-LabSlapSoundOnly` 单独导入 [SoundMaster13 的 Slap](https://soundbible.com/1948-Slap.html)，保持原动画。空音频后端录音静音，改用 `-AudioMixer -DeterministicAudio` 并仅对该测试进程允许后台混音。主声和两次回响分别在取样第 10、16、20 帧触发，无叠加重拳或机械音。对齐混音和源文件前 3700 个采样，相关系数约 0.98，所录片段无削波。没有用这段短录音判断完整尾音或实际扬声器听感。

未验证实体键鼠、打包及 macOS。编译仍有 `RegionLoopDirector.cs:823` 的既有 CS8604 警告，离屏引擎启动时仍有两条既有 `LogAutomationTest: Error: Condition failed`，与以上脚本返回结果分开记录。

## 2026-12-24 · 恢复玩家受伤和生命显示

仅限隔离工程。两个测试场每次启动均开启伤害。同步[擂台](../../Tools/unreal/build_melee_arena.py)及[3C 测试场](../../Tools/unreal/build_motion_lab.py)生成脚本，未重建地图。沿用普通攻击 18 点和重击 28 点伤害。左下角显示玩家血条与 HP。音频和混音未动。

- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 84 项。实测锁定时被连续击中，检查从满血到低血、死亡后满血回到起点、旧守卫失效、重新生成五人、锁定与输入恢复。发现一次致命击退使复活点偏移约 18 cm，重置时清除待执行的击退后复测出生点水平偏差小于 1 cm。另有随机编队在 23 秒内未完成五人轮换或侧翼逼近的情况，最终复测两项均通过，编队逻辑未改。
- [三人测试场](../../Tools/unreal/validate_lab_squad.py) 91 项。验证 100 → 82、耗尽后回满、上一轮伤害及死亡请求失效、坠落死亡、两次红光命中后剩 44 HP。自动测试长时间观察编队、倒地与眩晕恢复时临时关闭伤害，避免静止的测试角色被击杀导致更换整组敌人。实战伤害检查均开启伤害。
- [监控和便携设备](../../Tools/unreal/validate_lab_pocket.py) 67 项。检查连接时死亡回到本体、清理已部署设备和出手前死亡取消投掷。

Windows 托管构建通过。擂台和三人测试使用离屏渲染，设备测试使用无渲染模式。模拟输入与受控站位，未做真人键鼠、macOS、打包或原双房间通关验证。构建保留既有 CS8604 警告，各次启动仍有两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-24 · 眩晕临时血量、正面处决和近战反馈

仅修改隔离工程 Motion Lab 的运行时代码、测试和说明。以[近战规则](../engineering/first-person-motion.md)为准。本条取代旧记录中的眩晕临时 25 血、正面对拳和扣腕顶肘、机械蓄力声及常驻重击提示。

- [受击](../../Tools/unreal/validate_lab_reactions.py) 132 项、[跨步](../../Tools/unreal/validate_lab_counter_entry.py) 49 项。首次 10 血及以下进入 8 秒站立眩晕，换成独立的 50 血。实测补拳 50 → 36 → 18 → 0，或一次 E 处决。未击倒时恢复到 25，之后补拳至 0 不再眩晕。蓄力掌击和闪避反击用原掌声，检查主声与两次回响的播放组件，音量系数依次为 2、0.38、0.16。
- [处决轮换](../../Tools/unreal/validate_lab_finishes.py) 206 项、[闪避](../../Tools/unreal/validate_lab_slip.py) 217 项、[背后来招](../../Tools/unreal/validate_lab_rear.py) 18 项。正面仅日字冲拳、过肩摔接地面连拳和原有收尾、寸拳。红光完美闪避仍自动处决，背后 F 潜行暗杀独立。覆盖摔投落地、墙边、目标失效与重开。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 79 项、[三人对练](../../Tools/unreal/validate_lab_squad.py) 88 项、[近战吸附](../../Tools/unreal/validate_lab_punch_assist.py) 42 项、[沙袋](../../Tools/unreal/validate_lab_dummy.py) 52 项。擂台入场保留主动架防的随机性，单独检查首拳伤害时固定对手出招。截图复核入场、架防、蓄满、来招、眩晕和处决。交战中无蓄力环、常规出拳和 Ctrl 提示，保留方向、盾牌、小鸟和关键交互键。

Windows 托管构建通过，9 组 PIE 共 883 项通过。跨步、背后来招、吸附和沙袋使用无渲染模式。过肩摔骨骼与画面内横甩换人用无渲染模式未通过，改用离屏渲染后均通过。五人擂台曾有一次远距离 E 未启动，单独复测无渲染及离屏渲染均通过，尚未定位该次原因。使用模拟输入与空音频输出，未实机听音或真人键鼠验收。未测 macOS、打包和主工程通关。保留既有 CS8604 构建警告及每次启动的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-24 · 蓄力移速与视角灵敏度线性变化

仅隔离场。本条取代下方记录中途降至 105 cm/s 和 55% 灵敏度的两段变化。按住前 0.10 秒留给点按，之后 0.50 秒与[蓄力动作及提示](../engineering/first-person-motion.md)共用进度。松手后的 20% 灵敏度、近战吸附、白光抗打断和红光打断不变。

- [移动与视角](../../Tools/unreal/validate_lab_sprint.py) 119 项。固定 60 帧，持续后退时逐帧检查 30 个蓄力采样。行走上限从 420 线性降至 80 cm/s，蹲行上限从 260 降至 80 cm/s。半蓄时分别为 250、170 cm/s，实际速度比上限变化晚一帧。持续小幅鼠标输入时，横纵灵敏度在半蓄和蓄满分别测得原来的 67.5% 和 35%。另检查甩动限速、出掌、取消、恢复和重试。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 52 项、[受击](../../Tools/unreal/validate_lab_reactions.py) 124 项、[吸附](../../Tools/unreal/validate_lab_punch_assist.py) 42 项和[世界模型](../../Tools/unreal/validate_lab_world.py) 46 项。

Windows 托管构建通过，五组 PIE 共 383 项通过。移动和世界模型用无渲染模式，其余离屏渲染。引擎模拟按键和鼠标输入，未做真人键鼠、打包、macOS 或主工程通关验证。构建仍有既存 CS8604 警告，各次启动仍有两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-24 · 蓄力步速、转向、右手外展和白光抗打断

仅隔离场。[掌击规则](../engineering/first-person-motion.md)更新了下方同日记录中白光打断掌击的部分。保留 0.60 秒蓄力、32 点伤害、原近战吸附、红光可打断掌击以及擂台无敌。未改主工程、地图、蓝图或素材。

- [移动与视角](../../Tools/unreal/validate_lab_sprint.py) 117 项。模拟后退、斜向、横移、蹲行、Shift 和鼠标双轴。蓄力中段与满蓄分别为 105 和 80 cm/s，视角灵敏度依次为 55%、35%、20%。满蓄快速转向由约 40°/秒渐增至 100°/秒，停手无多余转动。检查了闪避、挥空、续跑和重试。模拟释放移动键时遇到一帧左键未按下，增加蓄力期间的松手确认后复测通过。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 52 项。对照蓄满、接触、横扫与接拳截图。右掌向外展开并转出手背，命中和挥空收招期间左腕均低于镜头 22 cm 以上，收招后可回到拳架或接左刺拳。擂台右上角的操作说明会叠在举起的右手上。
- [受击](../../Tools/unreal/validate_lab_reactions.py) 124 项。白光在蓄力、蓄满和已出手未接触时打中，玩家均剩 82 血，掌击使守卫剩 68 血。连续承受白光拳及白光重踢时玩家剩 54 血，仍可打出一次掌击。红光在上述三个时机均可打断，玩家剩 72 血，松开不补拳。掌击抢先打中仍无法截停红光。命中反馈按局部停顿后短窗口采样。
- [吸附](../../Tools/unreal/validate_lab_punch_assist.py) 42 项。268 cm 有辅助跨步，269 cm 无辅助，蓄力期间不拉近，多目标按松手方向选人。[闪避与近战](../../Tools/unreal/validate_lab_slip.py) 216 项，[世界模型](../../Tools/unreal/validate_lab_world.py) 46 项。

Windows 托管构建成功，60 帧 PIE 六组合计 597 项通过。最后细分白光重踢后复跑受击和移动组。移动与世界模型组无渲染，其余离屏渲染。使用引擎模拟按键、固定位置和指定来招，未做真人键鼠、打包、macOS 或双房间通关回归。仍有既存 CS8604 警告和每次引擎启动两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-24 · 掌击可被打断、收招与轻重拳衔接

仅隔离场。本次[近战规则](../engineering/first-person-motion.md)取代下方旧版掌击霸体、0.80 秒蓄力、掌击打断红光和固定收招。保留 32 点伤害、破防、原吸附、擂台无敌和白光闪避反击。没有改动地图、蓝图、音效或主工程。

- [受击与掌击](../../Tools/unreal/validate_lab_reactions.py) 124 项。蓄力改为 0.60 秒。可受伤场中，普通拳和红光分别在蓄力、满蓄及出手未接触三种时机命中。玩家剩 82 或 72 血，守卫仍为 100，继续按住或松开均无额外攻击。抢先打中红光时，守卫剩 68 血，红光继续打中玩家并造成硬直。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 49 项。以进入出掌状态为起点，普通命中含停顿约 0.70 秒收完，挥空约 0.88 秒。命中后立即点按，约 0.35 秒后开始左刺拳，约 0.47 秒后再次打中。轻拳收招可接按住蓄力。挥空连点不缓存补拳。核对蓄力回弹采样与接拳截图。
- [近战和闪避](../../Tools/unreal/validate_lab_slip.py) 216 项。普通及精英架防均可被破，提前点按接一记左刺拳，守卫血量依次为 68、36、22。[吸附与近身](../../Tools/unreal/validate_lab_punch_assist.py) 40 项、[世界模型](../../Tools/unreal/validate_lab_world.py) 46 项。

Windows 托管构建成功，固定 60 帧 PIE 五组共 475 项通过。世界模型采用无渲染模式，其余为离屏渲染。使用模拟输入、指定站位和来招，未做真人键鼠、打包、macOS 或双房间通关回归。一次独立沙袋进程在引擎启动时触发 InheritedContext 断言，重启后运行。原定时取样错过缩短后的蓄力回弹，改为连续取样后重测通过。仍有既存的 CS8604 警告及每次启动两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-24 · 转身续跑、八秒眩晕和蓄力扇掌

仅隔离工程。测试场与擂台使用同一套近战逻辑，擂台保留无敌。用 [动作生成脚本](../../Tools/unreal/build_lab_reactions.py) 的 `-LabCombatPoses` 在引擎中生成 `AS_LabReactDizzySway` 和 `AS_LabReactSlapStep`，保留旧动画，未改地图、蓝图、声音或主工程。[操作和重置规则](../engineering/first-person-motion.md)已同步。

- [移动](../../Tools/unreal/validate_lab_sprint.py) 96 项、[世界模型](../../Tools/unreal/validate_lab_world.py) 46 项。按住 W 连续三次瞬间转向 180°，速度最低降至 17 cm/s，跑步标记和 740 cm/s 上限持续保留，随后自行回到 740 cm/s。另连续 17 帧清零实际速度，松开方向键后才取消。检查横移、闪避和下蹲。
- [受击与掌击](../../Tools/unreal/validate_lab_reactions.py) 120 项。双脚位置偏差小于 2 cm，动画循环内头部横向总摆幅约 40 cm。眩晕中补一拳，7.78 秒时剩 11 血且仍有 E，计入命中停顿后 8.05 秒恢复到 25 血。另测临时血量耗尽、恢复后直接死亡和重开。
- 在可受伤的 3C 测试场，分别在蓄力、蓄满、松手未命中三个时机承受普通拳和红光重拳。玩家剩 82 或 72 血，未被击飞或中断，掌击打实一次，守卫从 100 血降到 68。检查主动闪避和重开能取消蓄力。无遮挡正面命中时，守卫向画面左侧挪 16 cm，后退 18 cm。对照命中及收手截图，确认右掌贴脸，挥过中线后下落，能看见敌人甩头。
- [近战与闪避](../../Tools/unreal/validate_lab_slip.py) 216 项、[处决入口](../../Tools/unreal/validate_lab_counter_entry.py) 48 项、[多人守卫](../../Tools/unreal/validate_lab_squad.py) 88 项、[沙袋](../../Tools/unreal/validate_lab_dummy.py) 41 项。覆盖架防、完美闪避反击、眩晕最后一秒处决提示、恢复和切换目标后的独立计时。

Windows 托管构建通过，以上七组共 655 项通过。最后一次修改仅下调挥掌后的手臂轨迹，受击与掌击、多人守卫及沙袋在此后运行。PIE 固定 60 帧，使用模拟按键、受控来招和脚本视角。移动、世界模型和处决入口使用无渲染模式，其余开启离屏渲染。保留已有的 `RegionLoopDirector.cs:823` 可空引用警告和引擎启动时两条 `LogAutomationTest: Error: Condition failed`。未验证人工键鼠手感、打包、macOS 或原双房间全流程。

## 2026-12-24 · 连续架防、重击破防与扇掌

仅隔离场，替代下方记录中的固定 1.35 秒架防、E 破防和架防中侧闪反击。见[近战操作](../engineering/first-person-motion.md)。未改地图、蓝图、共享资产或双房间主工程。E 的正面近战提示和实际处决共用眩晕检查。

- [近战](../../Tools/unreal/validate_lab_slip.py) 216 项。普通和精英守卫正面两拳后剩 68 血。点 E 无效，连续九次轻拳不扣血、不还击。等待 0.51 秒再蓄力 0.84 秒，松手后破防至 36 血，下一拳至 22 血。另测停手让守卫恢复进攻、红光对拳和过肩摔。
- [处决入口](../../Tools/unreal/validate_lab_counter_entry.py) 48 项。前两拳使用固定演练，后两拳开启自主决策。20 血架防目标在 94 和 112 cm 处都只提示左键，按 E 不会受伤、处决或锁住玩家。真正眩晕时仍可跨步处决。
- [受击与掌击](../../Tools/unreal/validate_lab_reactions.py) 99 项和[沙袋](../../Tools/unreal/validate_lab_dummy.py) 41 项。按镜头局部坐标采样，蓄力右腕从右侧 17.02 cm 到左侧 10.46 cm，白光闪避反击从右侧 18.04 cm 到左侧 10.29 cm。检查蓄满、击中和横扫截图。关闭渲染时受击方向和过肩摔骨骼采样未通过，开启渲染后对应两套测试全部通过。
- 额外临时验证使用模拟按键。每类守卫观察 25 次接近决策，普通主动架防 6 次，精英 4 次，样本仅验证能主动举臂。两类各快速点击 32 次，持续格挡至停手。五人擂台锁定一人，主攻从 0 换至 1、2、3，原目标仍保持架防，E 和连续轻拳无效，蓄满掌击后从 68 血降至 36 血。
- [三人对练](../../Tools/unreal/validate_lab_squad.py) 88 项。旧检查在击中次数和换人次数达标后可能提前结束，已改为同时等待队形展开，观察上限由 20 秒改为 30 秒，距离标准不变。处决测试按首次眩晕的 25 点临时血量停拳，另查 E 提示、处决和自动转锁。关闭渲染时横甩选敌未通过，离屏渲染复测通过。

Windows 托管编译通过，沿用 RegionLoopDirector.cs 的 CS8604 警告。使用固定 60 FPS 的 PIE 模拟输入和受控站位。处决入口和临时验证关闭渲染，近战、受击和沙袋使用离屏渲染。启动日志各有既有的两条 LogAutomationTest 条件错误。未实测物理键鼠、其他帧率、打包版或 macOS。

## 2026-12-24 · 侧向续跑、斜向闪避与架防时间

适用隔离场，替代上一条记录中斜走降至步速的规则。[当前操作](../engineering/first-person-motion.md)沿用点按 Shift 起跑和 Ctrl 闪避。共享移动配置中的横移续跑开关默认关闭，仅 LabProfile 开启。未改地图、输入配置或双房间参数。

- [跑步与斜闪](../../Tools/unreal/validate_lab_sprint.py) 90 项。原版同帧 WA、WD、SA、SD 已能斜移，但斜向输入会取消奔跑。改后四组斜闪同时按或第二个方向晚两帧都通过，水平两轴绝对位移各约 88–89 cm，总长约 126 cm。左右换键测试改在出生区空地进行，避开冲刺跑道的跨栏。D 切回 W 连查 19 帧，速度上限始终 740 cm/s，实际速度最低约 611 cm/s，随后恢复至 740。后退恢复步行，重新向前需要再点 Shift。
- [移动与世界模型](../../Tools/unreal/validate_lab_world.py) 46 项。覆盖站起加速、蹲伏禁闪、闪避后续跑、停步后重新起跑、身体姿势和重开。
- [闪避及近战](../../Tools/unreal/validate_lab_slip.py) 211 项。普通敌人连续挡拳后仍架防，停手后能恢复进攻。普通和精英敌人各测一次，出现破防提示后等待 0.51 秒，再按住左键 0.84 秒，松开后重击破防并扣 32 血。验证了 E 破防、精英侧闪和完美闪避。

Windows 托管编译通过，沿用既有 CS8604 警告。以上为固定 60 FPS 模拟按键，近战在离屏 PIE 运行，跑步和世界模型在关闭渲染的 PIE 复跑。启动日志仍有既有两条 LogAutomationTest 条件错误。未实测物理键盘、手柄、最终斜闪画面、其他帧率、打包版和 macOS。未中断正在运行的用户对局。

## 2026-12-24 · 站立眩晕、蓄力掌击与点按奔跑

仅改隔离场，未改地图或双房间玩法。详见[操作与重置规则](../engineering/first-person-motion.md)。Windows UE 5.8 离屏 PIE 使用固定站位、模拟按键及 60 FPS 游戏时钟。下列记录取各组本次最后一次通过的结果，随机选招可使个别检查数浮动。

- [移动与世界模型](../../Tools/unreal/validate_lab_world.py) 46 项，[跑步](../../Tools/unreal/validate_lab_sprint.py) 50 项。点按左右 Shift 起跑，连按不取消，闪避后单按住 W 续跑，停步或斜走降到步速后须重新起跑。蹲伏禁闪，起跑站起，低顶仍受碰撞限制。
- [拳击与眩晕](../../Tools/unreal/validate_lab_reactions.py) 99 项，[沙袋](../../Tools/unreal/validate_lab_dummy.py) 41 项，[近战吸附](../../Tools/unreal/validate_lab_punch_assist.py) 40 项。初测某次摆拳的肩关节超过镜头约 1.1 cm。限制前伸后检查命中时的肩、腕、手指和握拳方向。检查蓄力半秒不足、回收再举掌、松手命中一次，红光已亮时蓄满的掌击打断，普通拳保留来招。[音效](../../Tools/unreal/validate_lab_foley.py) 7 项，单独输出至 Saved/LabSlapMixPIE。提前蓄力后进场，核实挥手声与一次掌击音。
- [闪避与战斗](../../Tools/unreal/validate_lab_slip.py) 207 项，[处决入场](../../Tools/unreal/validate_lab_counter_entry.py) 48 项。空中出普通刺拳。首次触发眩晕后有 25 临时血，击中一拳降到 11，再补拳可以直接击杀。另测一次 E 跨步处决、未击杀恢复至 25、再次打至零直接倒地。
- [多人补位](../../Tools/unreal/validate_lab_squad.py) 88 项，切换目标后原守卫保持站立摇晃、让位，恢复后可以重新补位。[处决轮换](../../Tools/unreal/validate_lab_finishes.py) 206 项，两个白光招式退出轮换，保留过肩摔的收尾扫踢、红光对拳和背后处决。眩晕小鸟和蓄满手势另核对了截图。

托管构建成功，编辑器日志记录热重载成功。仍有 RegionLoopDirector.cs 第 823 行已有的 CS8604 警告和启动时两条 LogAutomationTest 条件错误，未发现其他测试错误。未实测实体键鼠、所有镜头角度、完整双房间、打包版本或 macOS。

## 2026-12-24 · 低血量抓取一次处决与掌击横扫

在隔离场连续打中四拳，守卫剩 20 血并举手架防。修改前在 112 cm 处点按一次 E，提示为破防，玩家接膝击，守卫剩 1 血，需要再按一次 E。[修改后](../engineering/first-person-motion.md)原本会触发首次失衡的正面抓取直接走处决。仍要求近战、正对架防和在抓取距离内。既有失衡跨步、恢复起身和红光规则不变，没有新增跨局状态。

Windows 托管构建和编辑器热重载成功。以下为固定 60 FPS、受控站位和模拟按键的离屏 PIE 记录。

- [处决和跨步](../../Tools/unreal/validate_lab_counter_entry.py) 45 项。20 血架防时，112 cm 站立连拳和 94 cm 过肩摔都只需一次 E，进入处决时仍为 20 血，收招后为 0，已进入物理倒地并恢复输入。保留 6 血远处准心判定、遮挡中断、重试和 25 血恢复验证。
- [近战](../../Tools/unreal/validate_lab_slip.py) 215 项。高血量正面抓取仍接膝击或肘击，扣 20 血。6 血时一次 E 可完成站立处决或过肩摔。
- [掌击受击](../../Tools/unreal/validate_lab_reactions.py) 95 项。同一组起手与横扫采样，按右腕相对镜头的横向坐标计算行程。蓄力掌击从约 17.1 cm 增至 23.2 cm，白光反击从约 17.4 cm 增至 24.3 cm。命中时手腕位置与原有伤害保持不变。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 39 项、[全身](../../Tools/unreal/validate_lab_world.py) 39 项。全身测试因并行运行时显存紧张而中止，单独重跑通过。已查看蓄力、命中、横扫及影子截图，保留左拳放低、右手颤动和单次接触。

构建仍有 RegionLoopDirector.cs 的 CS8604 警告，离屏启动仍有两条 LogAutomationTest Condition failed。未验证真人键鼠手感、打包和 macOS。未修改地图或共享资产。

## 2026-12-24 · 高举蓄力、掌击吸附和清脆掌声

[隔离场右手掌击](../engineering/first-person-motion.md)蓄力时右掌抬高，左拳放低。手腕颤动取自动作时钟，松开时衰减。自由视角在松手瞬间选取当时对准的守卫，命中前不换目标。中断、换装备、重新开始等沿用已有的拳击和吸附重置流程。命中只播一次短音，受击动作按原硬直时长播放，未增加跨局状态。

Windows 托管构建和编辑器热重载通过。[专用资源生成](../../Tools/unreal/build_lab_reactions.py)只运行 `-LabSlapOnly`。按动画长度的 26% 采样，守卫头部向画面左侧偏移约 43 cm，原右摆拳约 34 cm。根骨保持原位，两脚落地。以下为固定 60 FPS、指定站位及模拟输入的离屏 PIE。

- [受击](../../Tools/unreal/validate_lab_reactions.py) 95 项。初次松手后左拳回升过快，调整延迟后通过原有连续性检查。普通掌击与白光反击分别一次扣 32 和 40 血，两者均只播一个掌声。命中红光起手不打断。
- [吸附](../../Tools/unreal/validate_lab_punch_assist.py) 40 项。262 cm 处偏离 32°，蓄力原地，松开后向前跨 105 cm、转向 17° 后命中。275 cm 或偏离 41° 时没有吸附。五人场蓄力中换向，只打到松手时的目标，剩 68 血。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 39 项、[全身](../../Tools/unreal/validate_lab_world.py) 39 项。蓄满后采样 20 帧，右腕上下跨度约 0.75 cm，左拳放低保持稳定，镜头高度变化约 0.016 cm。检查了第一人称和影子画面。左手持设备仍为右手重拳。
- [混音](../../Tools/unreal/validate_lab_foley.py) 6 项。首次用 `-AudioMixerNull` 录到静音。改用 `-AudioMixer -DeterministicAudio` 并仅对测试进程允许后台声音，重录后听到刺拳和一记清脆掌击。第二次命中与掌击源文件对齐后波形相关系数约 0.99。未叠加重拳或机械声。

构建仍有 RegionLoopDirector.cs 的 CS8604 警告，离屏启动仍有两条 LogAutomationTest Condition failed。这次未验证真人键鼠手感、打包或 macOS。未修改地图、共享资产或正式双房间。

## 2026-12-24 · 右手扇巴掌

[蓄力重击和白光反击](../engineering/first-person-motion.md)改为左拳护脸、右手张掌横扇。右肩先回收再前送，掌心接触脸侧后扫过中线。右手单独带出拳风，直接命中时守卫头部顺势侧偏。保持原有伤害、破防、红光处决和设备占手规则。动作共用原有出拳时钟，蓄力、中断、反击失效和重试沿用原清理路径，不保留跨局状态。

Windows 托管构建与编辑器热重载通过。下列验证使用隔离副本的离屏 PIE、固定 60 FPS、受控站位和模拟按键。

- [受击](../../Tools/unreal/validate_lab_reactions.py) 90 项、[沙袋](../../Tools/unreal/validate_lab_dummy.py) 38 项。采样掌心方向、手指伸展、左拳握持和右腕越过中线，复看蓄满、接触和挥过脸侧的截图。刺拳后长按保持 86 血，松开后降至 54 血，收势不追加伤害。
- [全身与设备](../../Tools/unreal/validate_lab_world.py) 39 项。蓄力时双腕与影子对齐，转身出掌时右手位移大于左拳。左手持设备时仍打右重拳。
- [反击接近](../../Tools/unreal/validate_lab_counter_entry.py) 41 项、[身后反击](../../Tools/unreal/validate_lab_rear.py) 18 项。侧后方来招时转向实际出招者，白光反击命中一次扣 40 血。复看反击命中和收势截图。
- [闪避与破防](../../Tools/unreal/validate_lab_slip.py) 215 项、[三人交战](../../Tools/unreal/validate_lab_squad.py) 88 项。白光机会需要新按下左键，反击只命中原出招者。蓄力重击仍能破开普通和精英守卫的架防，随后可以接左刺拳。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 79 项。自由视角和锁定时均只掌击原出招者，红光自动对拳仍可触发。首轮在掌击后的独立处决检查中，从 355 cm 处对准 8 血跪地者按 E 后未跨步。未改站位、脚本或判定，单独重跑时第 1 帧开始跨步，第 13 帧开始处决。首次失败原因待查。

构建仍有 RegionLoopDirector.cs 既有的 CS8604 警告，离屏启动仍有两条 LogAutomationTest Condition failed。未验证真人鼠标手感、其他帧率、打包或 macOS。未改二进制地图、共享资产及正式双房间工程。

## 2026-12-24 · 长按左键主动双峰贯耳

[主动版](../engineering/first-person-motion.md)使用原有重击的蓄力、吸附、伤害和破防判定，与白光完美闪避反击共用双掌动作。长按时记录双手是否可用，松手后按原拳路或双掌出击。蓄力、手势和两侧拳风随动作结束、中断或重试清理，不跨循环保留。

Windows 托管构建通过。以下在隔离副本的 `Lvl_Melee_Arena` 和 `Lvl_3C_Test` 以固定 60 FPS 离屏 PIE 验证，使用控制站位、指定招式和引擎模拟输入。

- [受击](../../Tools/unreal/validate_lab_reactions.py) 88 项。刺拳后继续长按，双手展开时剩 86 血，松开后两掌同时向内，守卫降至 54 血，回收不追加伤害。提前松手出轻拳，重开及闪避取消蓄力。白光反击仍每次 40 点。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 38 项。检查长按不自动命中，复看起手、蓄满、合掌三张实机截图。双掌落在头部两侧，右手避开角落操作提示，左右拳风分别跟手。
- [全身与设备](../../Tools/unreal/validate_lab_world.py) 39 项。影子双腕跟随起手，松手带动躯干和两臂，左手持骇入器时仍用右手重拳。
- [吸附](../../Tools/unreal/validate_lab_punch_assist.py) 33 项。蓄满保持原地，松手只跨一步。旧用例仍要求红光完美闪避停在等待反击，按现有规则改为验证 86 血出招者自动进入对拳、倒地并恢复玩家控制。
- [闪避与破防](../../Tools/unreal/validate_lab_slip.py) 216 项。普通守卫和精英守卫均在长按阶段保持架防，松手命中后进入恢复，接左刺拳有效。闪避期间按住左键不会自动消耗反击机会。

原有 RegionLoopDirector.cs 的 CS8604 警告及离屏启动的两条 LogAutomationTest Condition failed 仍在。未验证真人鼠标手感、其他帧率、打包或 macOS。未改关卡、共享资产或正式双房间工程。

## 2026-12-24 · 红光必杀与白光双峰贯耳

这轮[近战规则](../engineering/first-person-motion.md)更新了白光闪避后的判定和提示。红光完美闪避继续在任何血量下自动进入拳锋对撞。以下为 Windows 离屏 PIE 分批回归，使用固定起点、部分指定招式和模拟按键，未改地图、共享资产或正式双房间。

- [跨步与反击](../../Tools/unreal/validate_lab_counter_entry.py) 41 项和[身后来拳](../../Tools/unreal/validate_lab_rear.py) 18 项。白光超过半血进入 20% 速度的子弹时间，左键反击命中真实出招者。背后满血红光在自由视角和锁着另一人时都自动处决。检查双手外展、前送、同时贴近头侧及先后撤回的实机帧。
- [受击与恢复](../../Tools/unreal/validate_lab_reactions.py) 83 项。连续两次双峰贯耳使 100 血降到 60 再到 20，每次只结算一击。刺拳接跳砸打到正好 50 血，白光完美闪避立即跨步处决。包括首次失衡、起身后普通击杀和重试。
- [闪避与输入](../../Tools/unreal/validate_lab_slip.py) 216 项。普通闪避不奖励反击，白光反击窗口约 0.65 秒现实时间，检查超时、按住左键、误按 E、移动解锁、遮挡和重开。满血红光后撤自动接对拳。
- [处决轮换](../../Tools/unreal/validate_lab_finishes.py) 219 项。在 48 血时白光、红光均不等待输入，覆盖处决动作、路径受阻与中断。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 79 项及[多人交战](../../Tools/unreal/validate_lab_squad.py) 88 项。邻近敌人起手时，从 355 cm 外对 8 血跪地者按 E，跨步到位接处决，其余目标不受伤。检查锁定转移、主攻补位、侧后来拳和重试。

托管编译通过。RegionLoopDirector.cs 既有 CS8604 警告仍在。未做真人键鼠手感、声音试听、打包或 macOS 验证。

## 2026-12-24 · 侧后方反击、红光自动处决和按键图标

本轮[操作与判定](../engineering/first-person-motion.md)取代下方红光需要按 E、侧后方和正面共享时限以及青绿色反击提示的描述。只改隔离测试场代码，地图、共享资产和正式双房间均未修改。

Windows 托管编译通过，RegionLoopDirector.cs 原有 CS8604 警告仍在。按各项改动分批回归，背后来拳、跨步与擂台三组覆盖血条避让和轮盘图标。以下为 60 FPS 离屏 PIE 结果，使用模拟键鼠、受控站位和指定出招。图片为 960 × 540 实机截图。

- [五人场背后来拳](../../Tools/unreal/validate_lab_rear.py) 18 项。在前方有人或已锁前方目标时，从背后出招，覆盖单按 Ctrl、向前及左右闪、临近接触才闪和提前点击。白光常速重击使出招者从 100 降至 50，红光无需按键，只有来拳者倒地。另有一轮正常分工下的身后预警。
- [侧向、背后及跨步](../../Tools/unreal/validate_lab_counter_entry.py) 41 项。检查自由视角及锁定旁人时的红光处决、旁人血量、输入恢复、远距离瞄准、Tab 键位表与两页轮盘。处决释放移动权时立即核验，避免把下一个敌人的攻击硬直误算为处决未归还输入。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 79 项。无锁定及锁定下红光自动进对拳，结束释放操作。第一次跑随机对战，23 秒内没有出现满足距离条件的双人压近。保留原验收条件，重跑时通过。
- [闪避](../../Tools/unreal/validate_lab_slip.py) 222 项、[处决轮换](../../Tools/unreal/validate_lab_finishes.py) 219 项、[受击反应](../../Tools/unreal/validate_lab_reactions.py) 76 项、[小队与锁定](../../Tools/unreal/validate_lab_squad.py) 88 项。保留白光低血慢动作 E 处决、常速重击、普通闪避和失衡起身后的规则。
- [摄像头](../../Tools/unreal/validate_lab_pocket.py) 67 项。首次有一次遮挡后按住 E 的组合检查失败，补记受击、镜头、移动和遮挡物位置后原条件重跑通过。两项偶发失败均未确认根因。[设置](../../Tools/unreal/validate_lab_settings.py) 28 项。检查入场、来招、反击、处决、键位表、轮盘、设备交互和设置截图。未验证真人连续操作、其他帧率、打包或 macOS。

## 2026-12-23 · 完美闪避直接处决与远距离瞄准

本轮更新[近战交互](../engineering/first-person-motion.md)，取代上一轮的慢动作左键重击、E 补拳再处决和 3.2 米范围。Windows 托管编译通过。以下为固定 60 FPS 离屏 PIE 的模拟按键检查，使用受控站位和出招。

- [受击和反击](../../Tools/unreal/validate_lab_reactions.py) 75 项。在 60 血的慢动作窗口连点两次左键，敌人始终 60 血，按 E 直接进处决。处决致命帧才击倒。
- [处决轮换](../../Tools/unreal/validate_lab_finishes.py) 219 项。48 血时 E 跨步直接进入白光处决或红光对拳，到位前后均为 48 血。检查过肩摔、接触点、落地空间、打断重开及输入恢复。
- [全方向闪避和跨步](../../Tools/unreal/validate_lab_counter_entry.py) 38 项。复核常速完美闪避的青绿闪光截图、侧后方反击归属、起身后不再触发子弹时间。3.9 米处瞄准头部和膝盖附近均有 E 提示，轻微偏开后短暂保留，继续偏开则取消。3.95 米仅按一帧 E，在约 1.06 米处进入处决。4.25 米、准心明显偏离或有遮挡均无法隔空处决。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 102 项。准心对准 3.55 米外的 1 血失衡目标，站在近侧的活跃守卫未抢走 E，仅目标倒下。检查处决后的锁定转移。
- [闪避与对拳](../../Tools/unreal/validate_lab_slip.py) 225 项，[三人对练](../../Tools/unreal/validate_lab_squad.py) 88 项，覆盖普通闪避、常速完美闪避、慢动作时拒绝左键、锁定、重开和失衡恢复。

保留已有 CS8604 警告及引擎启动时的 Condition failed 日志。未做真人键鼠手感和声音试听，未测正式双房间流程、打包或 macOS。本次未改地图或二进制资产。

## 2026-12-23 · 完美闪避分流和跨步处决

[近战规则](../engineering/first-person-motion.md)在隔离测试场验证。沿用 50 点反击和 10 血处决门槛，按反击能否让目标失衡预判子弹时间。Windows 托管编译成功，离屏 PIE 固定 60 FPS，使用受控站位和模拟按键。

- [侧后方与跨步](../../Tools/unreal/validate_lab_counter_entry.py) 30 项。左右各 90° 和正后方均可完美闪避。锁定前方或自由观察时，身后红光来拳都能触发常速重击。反击后实际出招者剩 50 血，旁人仍有 100 血。起身过的 25 血守卫不会再触发慢动作，重击可直接击倒。
- 在 295 cm 对准 6 血跪地守卫，按 E 后采样间距约 241 cm，到 106 cm 才开始处决。345 cm、瞄偏、挡门和途中出现遮挡均未造成隔空伤害。跨步中重开恢复输入。
- [受击与恢复](../../Tools/unreal/validate_lab_reactions.py) 73 项，60 血可触发慢动作，单独点左键后恰好剩 10 血。[闪避](../../Tools/unreal/validate_lab_slip.py) 222 项，[处决](../../Tools/unreal/validate_lab_finishes.py) 219 项。48 血按一次 E 先重击到 1 血，再衔接原白光或红光处决，核对动作、输入释放和重开。
- [三人](../../Tools/unreal/validate_lab_squad.py) 88 项，[五人擂台](../../Tools/unreal/validate_melee_arena.py) 101 项，覆盖锁定转移、常速反击与多人交战。

引擎初始化前仍有既有 Condition failed 日志，编译保留原有 CS8604 警告。未测真人键鼠手感、正式双房间全流程、打包或 macOS。无地图及资产改动。

## 2026-12-23 · 正面近战处决与一次恢复

[隔离场规则](../engineering/first-person-motion.md)只调整正面近战。Windows 托管构建成功。以下 PIE 测试使用 60 FPS 固定步长、受控站位和模拟按键。

- [受击与恢复](../../Tools/unreal/validate_lab_reactions.py) 73 项。普通闪避反击后剩 60 血，完美闪避重击打到恰好 10 血，可按 E 处决。另一轮四拳剩 20 血，补拳至 6 血跪地。追加两拳没有致死或重置倒计时。起身后 25 → 11 → 0，不再跪地。
- [闪避与反击](../../Tools/unreal/validate_lab_slip.py) 221 项。满血无法用完美闪避加 E 秒杀，左键反击后剩 50 血。48 血吃重击留 1 血，红光对拳和白光连拳仍需按 E。核对了起身后重新进攻、潜行击倒和满血爆头。
- [处决动画](../../Tools/unreal/validate_lab_finishes.py) 219 项。用三次实际出拳将守卫打至 48 血，再通过完美闪避反击进入处决范围。覆盖过肩摔、站立处决、背后暗杀、场地阻挡和中途重开。
- [三人交战](../../Tools/unreal/validate_lab_squad.py) 88 项。切换目标后，跪地者让出队形位置，恢复至 25 血后重新补位。[五人擂台](../../Tools/unreal/validate_melee_arena.py) 101 项，覆盖自由视角与锁定时的反击目标、处决后转锁。

带画面复测确认跪地和起身姿态，未采用关闭渲染时的静止骨骼读数。引擎初始化前仍有既有的 Condition failed 日志。编译仍有 RegionLoopDirector.cs 既有的 CS8604 警告。未做真人键鼠手感、正式双房间全流程、打包或 macOS 验证。地图、动画资产和正式工程未改。

## 2026-12-23 · 红光直拳吸附与闪避节奏

[隔离测试场](../engineering/first-person-motion.md) 将红光直拳的起手和送拳对齐实战普通刺拳首拍，保留原有 28 点伤害、受击硬直和抗打断。Windows 托管编译及离屏 PIE 测试通过，使用 60 FPS 固定步长、受控站位与模拟输入。

- [出拳吸附](../../Tools/unreal/validate_lab_punch_assist.py) 31 项。五人擂台将起手对手放在 264 cm 处，固定起始站位时，命中帧实测玩家前移 68 cm、水平修正 9°，双方仍距 189.91 cm，敌人剩 86 血且红光仍亮。双方自由踏步时，从首次采到亮灯至亮满约 0.367 秒，至闪避结算约 0.533 秒，打中后仍能完美闪避并获得 E 处决。
- [受击](../../Tools/unreal/validate_lab_reactions.py) 66 项。预先蓄力再进距离，敌人被重拳打至 68 血，红光仍使玩家降至 72 血。[闪避反击](../../Tools/unreal/validate_lab_slip.py) 207 项，提前闪避后刺拳无法取消红光。跳砸样本在红光接触时玩家高度约 177 cm，已高于原 145 cm 上限，该次红光落空。[五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项，含锁定与自由视角的闪避处决、切换目标。滚轮挥空站位移至 275 cm，避开新的红光吸附范围。
- 已打开的编辑器最初使用旧选人和视线检查接口，重新读取文件后热重载成功。仍有原有的 CS8604 警告和加载前 Condition failed 日志。没有改地图、动作资产或正式工程。未进行真人键鼠手感评估、正式双房间全流程、打包或 macOS 测试。

## 2026-12-23 · 真人近战受击声

[Motion Lab](../engineering/first-person-motion.md) 去掉受击关节声、低血量失衡的循环故障声和处决的金属外壳声。入场与侧后方提示用短促破风声。没有改地图、共享资源、伤害、敌人动作或全局音量。

- 上一版 2.88 秒四连拳原始录音与导出试听的逐采样比对显示，试听整体提高了 5.34 dB。当前只提高四类打实的主命中音。回听本次单人训练的 48 kHz 双声道 Ring.wav，四拳后有落脚声，未听到持续电机声。录音长 2.176 秒，最高采样峰值 −3.97 dBFS，未削波。交付的 WAV 直接复制自引擎输出。两次录音的时长和招式不同，不据此推算单招增益。
- Windows 托管编译及离屏 PIE 通过。[声音回听](../../Tools/unreal/validate_lab_foley.py) 6 项，覆盖挥空、连拳、后退、伤害和蓄力，并监测旧电机与外壳声。四拳后剩余 20 血，刺拳接蓄力后剩余 54 血。[闪避反击](../../Tools/unreal/validate_lab_slip.py) 205 项、[五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项。后两组检查玩法，未逐招听验。
- 仍有原有的关卡加载前 Condition failed 日志。使用固定站位和模拟输入，未在玩家设备上真人键鼠对听、跑正式双房间全流程、打包或测试 macOS。

## 2026-12-23 · 拳声随接触和后退动作变化

隔离工程 [Motion Lab](../engineering/first-person-motion.md) 导入 21 段独立声音。沿用原出拳、吸附和伤害，未修改地图或项目配置。Windows 托管编译通过，以下为离屏 PIE 固定站位和模拟输入。

- [声音回听](../../Tools/unreal/validate_lab_foley.py) 5 项。使用 -AudioMixer -DeterministicAudio -UseFixedTimeStep -FPS=60，独立进程临时允许后台混音。测试只计新出现的声音组件，避免重试时重复计入已播完的短音。先挥空，重置后在单人训练中打四连拳，最后一次记录为左刺拳、右摆拳、左勾拳和右手胸口重击，随后监测到后退落脚，敌人还剩 20 血。另以先刺拳再蓄力的站位避免敌人抢攻，确认只响一次重拳、没有后退脚步，敌人还剩 54 血。回听了这次 2.88 秒的 Ring.wav 四连拳引擎混音，离屏录音间隔不用于评判真人输入延迟。
- [普攻受击](../../Tools/unreal/validate_lab_reactions.py) 67 项、[闪避反击](../../Tools/unreal/validate_lab_slip.py) 206 项、[出拳吸附](../../Tools/unreal/validate_lab_punch_assist.py) 26 项。吸附测试改查现用的七组声音，每组三段。共 304 项通过。
- 仍有原有的 CS8604 警告和加载关卡前的 Condition failed 日志。未做真人键鼠测试、逐招听验全部处决、双房间全流程、打包或 macOS 测试。

## 2026-12-23 · 近战命中声修订

[Motion Lab](../engineering/first-person-motion.md) 的六个命中音改用独立的 `S_LabPak*`，保留旧格挡、破风、受伤声音。初次尝试原位重导入时打开的编辑器占用了旧资产，另起进程仍读到旧时长。改用新资产后通过 Windows 托管编译和离屏擂台检查。未改动地图、吸附、伤害和拳速。

- 临时回听脚本在全新 PIE 进程验证六个新音和原格挡音时长，另检查模拟鼠标连拳和蓄力拳实际触发的声音，共 8 项通过。录下游戏混音并回听，可听到破风和命中。离线混音录音只有约 1.9 秒，未以此判断真人操作的出拳间隔。未做真人键鼠、打包或 macOS 测试。

## 2026-12-23 · 港式拳声和出拳吸附

隔离工程 [Motion Lab](../engineering/first-person-motion.md) 新增七段独立拳击拟音和地面短步。旧声音保留供受伤等动作使用。没有改地图、共享骨架或正式工程。Windows 托管编译通过，使用渲染开启的离屏 PIE、受控站位和模拟输入。

- [出拳吸附](../../Tools/unreal/validate_lab_punch_assist.py) 26 项。沙袋最初会挡住自己的可见性检测，改用每个目标独立的忽略列表。以水平间距 231 cm、偏角 21° 轻击，实测分四帧前移 68 cm，水平转向 9°。距 110 cm 时打实且不前移。检查蓄力、后退、转身、越界、隔墙、重试和近战五人换锁。普通对手实测一拳后剩 86 血。
- [擂台](../../Tools/unreal/validate_melee_arena.py) 81 项。原滚轮测试把对手固定在 220 cm，出拳后进入红光重击范围，受击硬直干扰接下来的反向滚轮。把测试中的挥空间距改为 255 cm，仍在中键锁定范围。另在吸附测试中固定起手站位，验证近身出拳过程中滚轮不能抢走原目标，接触后再换人。保留原来的受击和换锁规则。
- [闪避反击](../../Tools/unreal/validate_lab_slip.py) 206 项、[普攻](../../Tools/unreal/validate_lab_reactions.py) 66 项和[沙袋](../../Tools/unreal/validate_lab_dummy.py) 37 项。额外做了 1 项临时混音检查，记录到四连击和蓄力重拳先后触发 JabA、HookA、HookB、HeavyA、HeavyB。初次离屏录制因后台静音没有波形，在独立进程中临时开启后台离线混音后，回听到破风和命中声。未改变用户音量和工程设置。
- 仍有原有的 RegionLoopDirector.cs 空引用警告 CS8604 和 UE 加载关卡前的两条 Condition failed。未做真人键鼠手感测试、正式双房间全流程、打包或 macOS 验证。

## 2026-12-23 · 拳风和七段机器人受击

只改隔离工程的 [Motion Lab](../engineering/first-person-motion.md)。保留旧片段，用 UE [重新生成受击动画](../../Tools/unreal/build_lab_reactions.py)（`-LabBoxOnly`），不改地图、共享骨架、音频或正式打包配置。首轮发现收尾右重直拳的受击片段在进度 85% 时右脚比准备姿势低约 2.7 cm，延长贴地时间。最终七段在 11%、26%、42%、67%、85% 的根骨和双脚高度采样通过，另检查头部方向和恢复帧。

- Windows 托管构建通过，开启渲染的离屏 PIE 通过 [普攻](../../Tools/unreal/validate_lab_reactions.py) 66 项、[固定沙袋](../../Tools/unreal/validate_lab_dummy.py) 37 项、[五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项和[闪避与反击](../../Tools/unreal/validate_lab_slip.py) 205 项。两轮普攻抽样中右摆使头部侧移约 39.8 cm，右直使头部后移约 36 cm，左勾使头部后移约 35.5 cm，右重直使头部后移约 52 cm，均相对备战姿势、扣除角色位移。拳风用截图检查，固定延迟曾拍到下一记缓存刺拳，改为等待站架后复查。挥空时可见拳风，回到 READY 后无残留。
- 另在擂台控制站位、模拟左键，检查三组连拳共 6 项。216 帧覆盖右勾接左摆、右直接左勾、右摆接左刺。每组从 0 计第 15、25、36、50 帧分别剩 86、68、48、20 血，收尾空地击退均为 60 cm。抽看手部气流、敌人的头肩和收拳。演示用项目内既有拳声另行对齐画面。
- 仍有 `RegionLoopDirector.cs` 的原有 CS8604 和 UE 在关卡加载前的两条 `Condition failed`，同样出现在早先日志中。没有真人键鼠盲测、正式双房间全流程、打包或 macOS 验证。

## 2026-12-23 · 拳击前送、随机组合和分方向受击

隔离工程保留左手在前的站架、出拳节奏、伤害与距离。只在 [Motion Lab](../engineering/first-person-motion.md) 使用新动作。[作者脚本](../../Tools/unreal/build_lab_reactions.py) 传 `-LabBoxOnly`，通过 UE 生成七段独立的 AS_LabReactBox 动画。校验了关键帧头部偏移、回到备战、支撑脚与根骨。没有保存地图，未修改共享骨架、模板动画、音频或正式打包配置。

- [普攻反馈](../../Tools/unreal/validate_lab_reactions.py) 66 项。首轮发现勾拳拳面偏斜，调正前臂和拳面，同时把两侧勾拳和摆拳落点往内收。保留原腕肘对齐与拳面角度阈值。开启渲染后实测左刺、右摆、左勾、右重直的视点最大前送约 8.2、11.9、12.8、18.9 cm，角色根部偏移小于 1 cm。相对备战姿势，右摆受击后头部侧偏 27.8 cm，左勾受击后侧偏 17.4 cm，末拳后头部相对身体向后约 39 cm。另检查命中停顿、挥空、快速连点与蓄力。
- [固定沙袋](../../Tools/unreal/validate_lab_dummy.py) 37 项。三套共十二拳，检查左右手、勾拳上行、摆拳向内、护腕方向、六种中段选项和固定站位。五人擂台另在三个固定站位通过左键录取 216 帧。按顺序抽到右勾接左摆、右摆接左刺、右直接左勾。三套均在第 15、25、36、50 帧（从 0 计）命中，守卫依次剩 86、68、48、20 点血，最后一击在空地击退 60 cm。动作演示的音效以已有音频按画面另行同步。
- [左手设备](../../Tools/unreal/validate_lab_abilities.py) 69 项、[身体和影子](../../Tools/unreal/validate_lab_world.py) 37 项。[闪避和跳击](../../Tools/unreal/validate_lab_slip.py) 206 项、[处决和围绳](../../Tools/unreal/validate_lab_finishes.py) 183 项、[三人遭遇](../../Tools/unreal/validate_lab_squad.py) 86 项、[五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项。八组离屏 PIE 合计 765 项通过。另一次关闭渲染的试跑里头部位置没有随播放进度变化，方向、跪地和过肩摔检查失败，三人切换目标也未通过。上述数字采用开启渲染的复测结果，未改判定阈值。

Windows UE 5.8.3、.NET SDK 10.0.403，托管编译与编辑器热重载成功。以上为固定 60 Hz 脚本输入，未验证人工键鼠、打包和 macOS。编译仍有原有 CS8604，各离屏进程在引擎初始化前仍记录两条 LogAutomationTest Condition failed。

## 2026-12-23 · 拳击站架和四拳普攻

本次只改隔离测试场[拳击动作和反馈](../engineering/first-person-motion.md)，保留原伤害、距离、输入和处决。没有保存地图、修改共享资产或引入跨局状态。

- [普通攻击和受击](../../Tools/unreal/validate_lab_reactions.py) 57 项。备战时左腕比右腕前伸 8 cm。挥空、打实连点都是左刺拳、右直拳、左平勾、右重直拳。四次打实后守卫依次剩 86、68、48、20 点血，末拳在空旷地面击退 60 cm。检查两腕对齐、另一手护脸、弧线、命中停顿、蓄力衔接、红光和重开。初次量下沉时已松开左键，漏掉了起手。改到按键前取基准，实测末拳视点下沉约 4.8 cm，打实时相对基准前移约 10 cm。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 27 项和[影子与身体](../../Tools/unreal/validate_lab_world.py) 37 项。两轮连招检查出手顺序、闪光与沙袋固定，另检查世界模型左刺拳和切换视角。五人擂台单独固定对手和站位，以脚本连点四次录取 91 帧第一人称画面，逐次核对出拳与掉血对应的画面。
- [闪避和跳击](../../Tools/unreal/validate_lab_slip.py) 206 项、[处决与围绳击退](../../Tools/unreal/validate_lab_finishes.py) 183 项、[左手设备](../../Tools/unreal/validate_lab_abilities.py) 69 项、[三人遭遇](../../Tools/unreal/validate_lab_squad.py) 86 项、[五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项。八组共 746 项通过。回归后将两处脚本的旧拳名同步到注释与检查名称，校验过输入、时序及断言条件未变。

Windows UE 5.8.3，.NET SDK 10.0.403。托管编译与编辑器热重载成功。上述验证为固定 60 Hz 离屏 PIE，未做人工键鼠、打包或 macOS 验证。编译仍有原有的 CS8604，离屏启动阶段仍记录两条 LogAutomationTest Condition failed。

## 2026-12-23 · 拍手直冲、横切、托掌和沉身短拳

改动限隔离版的[四段普攻](../engineering/first-person-motion.md)。没有保存地图、改共享骨架或调整攻击距离和伤害。拍拨只驱动手部动作，重开清掉取样、连招与命中停顿。

- [普攻与受击](../../Tools/unreal/validate_lab_reactions.py) 56 项。快速连点命中与挥空都依次打出右直拳、左横切、右托掌、左短拳。四次打实后守卫依次剩 86、68、48、20 点血。固定近距离下，横切接触后左腕继续向右约 5.0 cm，托掌接触后右腕继续上升约 3.9 cm，末击右手中指末节与左手中指根部横向间距约 9.7 cm。检查了局部停顿、击退和重开。
- [沙袋](../../Tools/unreal/validate_lab_dummy.py) 27 项。两轮连招逐次核对手势状态、闪光和受击后站位。另在五人擂台固定站位，以四次左键输入采集 91 帧第一人称画面，复看双掌换位和守卫反应。
- [闪避和跳击](../../Tools/unreal/validate_lab_slip.py) 206 项、[处决](../../Tools/unreal/validate_lab_finishes.py) 183 项、[影子和身体](../../Tools/unreal/validate_lab_world.py) 37 项、[左手设备](../../Tools/unreal/validate_lab_abilities.py) 69 项、[三人遭遇](../../Tools/unreal/validate_lab_squad.py) 86 项、[五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项。
- 三人换锁首轮在第四招后与目标相距 198 cm，原地连击落空。改用 W 跟进后第五、六击打实，击倒自动换锁通过。只改测试输入，保留原有命中、物理倒地与换锁条件。五人开局首轮 23 秒内没有观测到侧翼与主攻同时靠近，最接近时第二名仍有 252 cm。保持脚本和阈值单独重跑通过，原因尚未确定，未改队形逻辑。

Windows UE 5.8.3、.NET SDK 10.0.403，托管编译与编辑器热重载成功。以上为固定 60 Hz 离屏 PIE 脚本测试，不代表实体键鼠手感，未验证打包或 macOS。编译仍有原有的 CS8604，离屏进程在启动阶段仍记录两条 LogAutomationTest Condition failed。

## 2026-12-23 · 入场线外的机器人沙袋

仅在隔离五人擂台运行时生成，使用原有机器人模型、固定备战姿势和接触特效。没有保存地图、改共享骨架或更新依赖。

- [沙袋专项](../../Tools/unreal/validate_lab_dummy.py) 19 项。出生后用 D 向右走到约 1.31 m 间距，受控转向。超距和背向挥空均未触发命中闪光。两轮四拳再接蓄力重拳，9 次均有命中闪光，截图计数为 9。逐次核对机器人位置及头、双手、胸、右脚骨骼，漂移小于 0.1 cm。E 和中键不触发处决或锁定。五名守卫仍在原位。越线移除沙袋并开战，两次重开都只生成一只沙袋。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项、[三人遭遇](../../Tools/unreal/validate_lab_squad.py) 86 项、[普攻与受击](../../Tools/unreal/validate_lab_reactions.py) 53 项。人数检查按沙袋标签区分靶子和守卫。

Windows UE 5.8.3、.NET SDK 10.0.403，托管编译与热重载成功。以上为固定 60 Hz 离屏 PIE 脚本结果，未测试实体键鼠、打包或 macOS。编译仍有既有的 CS8604，离屏启动仍有两条既有的 LogAutomationTest Condition failed。

## 2026-12-23 · 中线三拳与沉身短拳

本节更新下方四段普攻的动作与节奏。只调整隔离场的 MotionLab 逻辑，沿用现有角色、动画与声音。没有修改地图、共享骨架、正式双房间或依赖。单击出一拳，沿用原有抢断、连续命中伤害和低血处决条件。

- [受击与起手](../../Tools/unreal/validate_lab_reactions.py) 53 项。来拳时左掌外拨，打空和红光时不拨。测试关闭无敌，迎着红光出拳后守卫剩 86 血，玩家仍被击中并剩 72 血。连续打实四次，守卫依次剩 86、68、48、20 血。逐拳核对手腕与前臂、拳面朝向、另一手护位、第三拳后双臂打开和第四拳低于前三拳的落点。开阔地退步 60 cm。以 60 Hz 采样，局部停顿约 50、50、50、100 毫秒，与设计值相差不到一帧。
- [闪避与近战](../../Tools/unreal/validate_lab_slip.py) 205 项、[处决与围绳](../../Tools/unreal/validate_lab_finishes.py) 183 项、[三人遭遇](../../Tools/unreal/validate_lab_squad.py) 86 项、[全身模型与监控](../../Tools/unreal/validate_lab_world.py) 37 项。复测普通守卫架防、精英侧闪、处决、退步被围绳或同伴挡住、重开和监控退出。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项。首次并行测试中，从最左上滚一格后锁到了右侧相邻守卫（18.0°），未到最右（36.5°）。保持相同脚本、阈值和锁定代码，单独重跑两次均通过，包括出拳收招后切换。原因未确认，保留为待观察项。六组最后一次共通过 645 项。

Windows UE 5.8.3、.NET SDK 10.0.403，托管编译与热重载成功。离屏 PIE 使用固定 60 Hz、受控站位与引擎输入事件。另在擂台以 30 Hz 采集连续 91 帧，图像留在本机 `Saved/LabCenterPlayback/`，回放声音按命中帧从工程音效重混。未验证实体键鼠、实时混音、打包和 macOS。编译仍有 RegionLoopDirector.cs 第 823 行的既有 CS8604，离屏进程在引擎初始化前仍有两条既有 LogAutomationTest Condition failed。测试计数只覆盖场景脚本的检查。

## 2026-12-23 · 四段普攻与守卫退步

在隔离 3C 测试场与五人擂台调整普攻。保留前掌起手、原按键和近身处决条件。镜头前送不增加攻击距离。使用 `-LabComboOnly` 在引擎内生成两段受击动画和两段机械撞击声，加载时校验声音时长。未更改地图、共享骨架、正式双房间和依赖。

Windows UE 5.8.3，.NET SDK 10.0.403 托管编译成功。离屏 PIE 用固定 60 Hz、引擎输入事件与受控站位验证。六组回归共 637 项通过。

- [普攻与受击](../../Tools/unreal/validate_lab_reactions.py) 45 项。右直拳、左勾腹、右上勾、左掌推胸打实后依次剩 86、68、48、20 血。上勾拳命中后、收拳前，右腕相对镜头再升约 9.9 cm。按 60 Hz 取样，四拍接触停顿分别约 50、67、83、117 毫秒，均在各自目标值约一帧内。另测空挥、连点、蓄力、局部停顿、跟进和重开。
- [闪避与近战](../../Tools/unreal/validate_lab_slip.py) 205 项。初测沿用旧的固定等待，漏看末掌后的延迟起拳与精英侧闪。改为按收拳状态及侧闪开始逐帧检查。复测普通守卫停攻后放下防御，精英闪开末掌后还击，玩家可抢断，红光蓄力抗打断。覆盖低血重新起身、摄像头、手枪、搬运与放下。
- [处决与围绳](../../Tools/unreal/validate_lab_finishes.py) 183 项。普攻专项在开阔地退步 60 cm，本项贴近东侧围绳时从 X 1150 停在约 1159.1 cm。退步约 20 cm 时重开，五名守卫回到初始位置，无剩余位移。复测低血处决、摔投、扫踢、拳锋对撞及中途重开。
- [三人遭遇](../../Tools/unreal/validate_lab_squad.py) 86 项。后方守卫也在接近，按两人最近间距验证。受击者退约 6.2 cm，最近间距约 93.3 cm。[五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项，复测编队、锁定、切换、清场与重开。[全身模型与监控](../../Tools/unreal/validate_lab_world.py) 37 项。
- 另在擂台以 30 Hz 抽取 79 帧第一人称回放，复查手型、头部起落和末掌退步。对比页和试听保存在本机 `Saved/LabStrikePlayback/`，未加入版本库。试听按接触帧混合原始音效，未实听引擎最终混音。未实测实体键鼠、其他运行帧率、打包或 macOS。编译仍有 RegionLoopDirector.cs 第 823 行既有 CS8604，离屏引擎初始化前仍记录两条既有 LogAutomationTest Condition failed，以上计数仅指各场景脚本检查。

## 2026-12-23 · 前掌问路、后手护心与扫踢蓄力

隔离分支按用户提供的姿势照片调整前后手关系。Windows UE 5.8.3，固定 .NET SDK 10.0.403，托管编译成功。离屏 PIE 以每秒 60 帧运行，使用受控站位和引擎按键事件。共通过以下 259 项检查。

- [普攻与受击](../../Tools/unreal/validate_lab_reactions.py)通过 42 项。左腕靠前 10.5 cm，掌心向上分量约 0.45。右手中指末节在镜头中线左侧约 2.3 cm、下方约 6.8 cm。连续攻击最初误把反背拳的伸展和回到问手时的最大前伸量比较。改为在出拳手伸得最远的同一帧测量双腕，保留 5 cm 的领先要求，复测空挥和命中。
- [处决](../../Tools/unreal/validate_lab_finishes.py)通过 180 项。白光摔投及两次低血摔投均在最后 0.1 秒让镜头随身体移动约 16.94 cm，前一个 0.1 秒约 3.80 cm。右腿屈膝角从约 57° 到命中时约 20°，三次均在命中约 0.133 秒后交给物理模拟。核对右腿关节平面、地面十一拳、脚背位置、击飞和中途重开。
- [全身模型与监控](../../Tools/unreal/validate_lab_world.py)通过 37 项。在近战擂台另以每秒 30 帧采样，对照前后两版第一人称起手和扫踢。未逐帧复核第三人称扫踢，未实测实体键鼠、音效听感、其他运行帧率、打包或 macOS。构建仍有既有 CS8604 警告，离屏启动仍记录两条既有的 LogAutomationTest Condition failed。

## 2026-12-23 · 咏春起手与处决扫踢关节

隔离工程使用 Windows UE 5.8.3 和项目固定的 .NET SDK 10.0.403。托管构建成功。离屏 PIE 以每秒 60 帧运行，站位和敌人招式受控，通过引擎按键事件触发。前后手布局参考[咏春护手说明](https://wingchunbrisbane.com.au/wing-chun-notes/master-tses-wing-chun-notes-15/)，间距按本项目第一人称镜头调整。

- [普攻与受击](../../Tools/unreal/validate_lab_reactions.py)通过 40 项。警戒姿势下左腕比右腕靠前约 9 cm、抬高约 9 cm。核对手指展开、两手不遮挡准心、连击、蓄力和重开。
- [处决](../../Tools/unreal/validate_lab_finishes.py)通过 174 项。白光闪避接摔投和两次低血摔投分别采样 34、35、35 次。对比膝关节弯曲面的法线和右腿三段的侧轴，核对鞋尖方向、屈膝与踝角，复查十一拳、头侧命中、击飞和重开。复看擂台起手接普攻及扫踢的第一人称逐帧回放。
- [全身模型与监控](../../Tools/unreal/validate_lab_world.py)通过 37 项。未单独逐帧验收第三人称扫踢，未实测实体键鼠、其他帧率、打包或 macOS。构建保留既有 CS8604 警告，离屏启动仍有两条既有的 LogAutomationTest Condition failed。

## 2026-12-23 · 普攻节奏、扫踢与两套双人动作

在隔离分支用 Windows UE 5.8.3 和 .NET SDK 10.0.403 构建托管代码。离屏 PIE 以每秒 60 帧运行，使用受控站位和引擎按键事件。动作节奏参考 [《师父》的双人动捕和实机示范](https://www.youtube.com/watch?v=6gskZdJ8rF8&t=110s)及[武术指导的编排说明](https://www.benjamincolussi.com/sifu-the-game)。本次只在引擎内生成两段隔离场守卫动画，未保存地图或修改共享骨架。

- [连击与受击](../../Tools/unreal/validate_lab_reactions.py)通过 37 项。检查第一拍开掌下压和右直拳、左勾腹、右反背拳越中线、左掌上推时右手回护。快速连点打实四击后对方剩 20 点生命，打空时保持满血。
- [处决](../../Tools/unreal/validate_lab_finishes.py)通过 168 项。验证白光闪避与两次低血摔投、地面十一拳后脚背命中才结算、右膝位于接触点外侧、重开不残留击飞。核对顶肘和双掌各自的动画、扣腕位置、肘尖顶胸及双掌同时到达时掌根的水平和垂直间距。复看四段第一人称实机采样。
- [闪避和近战](../../Tools/unreal/validate_lab_slip.py)通过 205 项，[全身模型与监控](../../Tools/unreal/validate_lab_world.py)通过 37 项。重开会清除连击和处决进度，没有新增需要跨重开保留的状态。
- 构建仍有 RegionLoopDirector.cs 第 823 行的 CS8604 警告，离屏启动仍有两条既有的 LogAutomationTest Condition failed。未实测实体键鼠手感、音效、其他帧率、打包、macOS 或正式双房间全流程。

## 2026-12-23 · 寸拳对胸、扫踢收尾与武术连招

在 Windows UE 5.8.3 的隔离场构建托管代码，使用每秒 60 帧的离屏 PIE、指定站位与引擎按键事件。未改关卡文件。场地和对手动作受控。

- [擂台处决](../../Tools/unreal/validate_lab_finishes.py)通过 165 项。第 18、27、35 帧的手刀与两肩、胸椎算出的胸甲法线偏差均小于 3°，腕和四指仍沿小臂伸直。复测贴胸、握拳、送肩和击飞。
- 复查白光闪避处决和连续两次低血摔投，落地后左右交替十一拳，最后一拳结束守卫仍有血，脚背接触头侧才停机，随后向左前方离地。检查起脚前重开、围绳前跳过摔投、站立冲拳、红光对拳、背后处决、顶肘和双掌的命中位置与操作恢复。
- [普通连击](../../Tools/unreal/validate_lab_reactions.py)通过 36 项，含快速点按、反背拳横向轨迹、炮拳护手、蓄力及重生。[近战与闪避](../../Tools/unreal/validate_lab_slip.py)通过 206 项，[影子和监控](../../Tools/unreal/validate_lab_world.py)通过 37 项。
- 既有 CS8604 警告以及离屏启动的两条 LogAutomationTest Condition failed 仍出现。未验证实体键鼠手感、声音主观效果、其他帧率、打包、macOS 或正式关卡全流程。

## 2026-12-23 · 寸拳手腕对齐与身体前送

Windows UE 5.8.3 托管构建与热重载成功。在隔离场按每秒 60 帧运行离屏 PIE。[处决专项](../../Tools/unreal/validate_lab_finishes.py)通过 125 项，[全身模型与监控回看](../../Tools/unreal/validate_lab_world.py)通过 37 项。使用受控站位和按键事件。

- 在第 18、27、35 帧比较右小臂与腕至中指指根、四指近节和中节的方向，夹角均小于 1°。复查手刀与命中截图，仍在触胸 0.45 秒后原位握拳。开阔站位击飞 711 cm，围绳旁 50 cm。
- 围绳旁从定势末段至命中逐帧采样，沿攻击方向镜头前送 29.4 cm，髋部 10.6 cm，右肩 26.2 cm。两脚沿该方向的净位移绝对值均不超过 2.28 cm，玩家碰撞体净位移 0.0 cm。姿势取自当前处决时间轴，结束或重开不保留前冲。
- 构建原有 CS8604 警告及离屏启动时的 LogAutomationTest Condition failed 仍在。未验真人手感、其他帧率、打包、macOS 或正式双房间全流程。

## 2026-12-23 · 手刀起势后直接寸拳

隔离擂台的[拍手寸拳](../../Script/OFFAIR/MotionLabFinishes.cs)改为右手侧立、指尖抵胸，从当前位置握拳前送。保留命中停顿、击飞力度和围绳处理。Windows UE 5.8.3 离屏 PIE 的[处决专项](../../Tools/unreal/validate_lab_finishes.py)通过 121 项。测试使用固定站位、指定来招和按键事件，每秒 60 帧。

- 在源动画第 18、27、35 帧检查手指向前伸展、食指高于小指、指端对准胸甲和守卫保持满血。定势实测约 0.45 秒，从发力到击中约 0.08 秒。围绳旁逐帧取样，手腕相对镜头的前向距离由 43.0 增至 56.6 cm。第 41 帧确认握拳、胸口投影与伤害。开阔站位和东侧围绳旁，髋部向前最大位移分别为 711 和 81 cm。
- 在手刀定势和命中停顿时分别重开，五人及输入恢复。复测其他处决和连续摔投。初次调姿热重载遇到局部变量重名，修复后托管构建与热重载成功。既有 CS8604 和离屏启动时两条 LogAutomationTest Condition failed 仍在。未验真人手感、听感、其他帧率、打包、macOS 或正式双房间全流程。

## 2026-12-23 · 寸拳贴胸发力与击飞

只调整隔离场[拍手寸拳](../../Script/OFFAIR/MotionLabFinishes.cs)，复用 InchStrike 配合动画。操作、处决顺序、其他击倒和地图保持原样。[处决专项](../../Tools/unreal/validate_lab_finishes.py)在 Windows UE 5.8.3 离屏 PIE 中通过 103 项。测试使用固定站位、指定来招和按键事件，按每秒 60 帧采样。

- 蓄力与命中时都检查拳面与胸口投影。拳头在镜头前的深度从 31.6 cm 增至 60.7 cm，命中后继续向前伸。加快后震时曾过早读取关节位置，改为完整采样末帧后交给物理模拟。原有胸口和头部位移阈值保留。
- 初测机器人直立平移。调整上身与小腿受力后，检查双脚离地、胸口领先脚部。以命中时髋部为起点，开阔站位记录的最大前向位移 711 cm，髋部最高上升 47 cm。东侧围绳旁前向位移 81 cm。两处采样髋部均留在场内。以上为实测样本，实际距离受碰撞和站位影响。
- 复测命中时重开、输入和镜头归还、其他处决及连续摔投。托管构建与热重载成功。原有 CS8604 警告和离屏启动时两条 LogAutomationTest Condition failed 仍在。未测真人手感、全部场景碰撞、打包、macOS 或正式双房间全流程。

## 2026-12-23 · 过肩摔入身与寸拳后震

仅调整隔离场的两段处决。用 UE 单独生成[摔投](../../Content/OFFAIR/MotionLab/AS_LabShoulderPivot.uasset)和[寸拳](../../Content/OFFAIR/MotionLab/AS_LabFinishInchStrike.uasset)。旧动画、地图和共享骨架均保留。接触时序见[近战动作说明](../engineering/first-person-motion.md)。

- [处决专项](../../Tools/unreal/validate_lab_finishes.py) 96 项通过。五人擂台使用固定站位和指定来招，发送 UE 按键事件。按两种视场角比较抓腕与托肘的画面位置，检查过肩、落地和十一拳交替。白光轮换和连续两次低血摔均通过。截图复查发现守卫前臂被挡、支撑掌朝向镜头和前臂被裁，调整了肘腕路径与玩家手臂角度。
- 寸拳在第 41 帧命中，检查生命值归零、物理尚未接管，随后胸口和头部后移。另测围绳挡住摔投时改用寸拳，命中停顿中重开后五人正常、输入恢复，无残留倒地。
- [闪避和处决](../../Tools/unreal/validate_lab_slip.py) 206 项通过，检查髋和双脚从镜头后方越肩，到身前落地，以及输入恢复和搬运。该套运行于前臂角度微调前，调整后复跑处决专项。[擂台](../../Tools/unreal/validate_melee_arena.py) 81 项通过，覆盖五人交战、锁定、处决和重开。前两轮开场 23 秒内第二近的守卫分别最近到 239 和 247 cm，未满足 225 cm 的双人压近检查，在处决前中止。侧翼压近受走位、换位和随机休整时间影响。未改队形或验收条件，第三轮约 3.62 秒首次满足条件，累计 88 帧符合，原样复测通过。
- Windows x64、UE 5.8.3，托管构建和编辑器热重载成功。中途有一次局部变量重名导致热重载失败，已修正。原有 CS8604 和每次离屏启动的两条 LogAutomationTest Condition failed 仍在。未验真人手感、听感、全部视角的穿插、打包、macOS 或正式双房间全流程。

## 2026-12-23 · 功夫处决与过肩摔接地面连拳

本节更新上一版的轮换规则，详见[近战动作说明](../engineering/first-person-motion.md)。仅涉及隔离测试场。编辑器占用旧动画时 UE 拒绝保存旧路径，改为新建四个独立资源，保留旧文件。未改二进制地图、通用骨架、共享输入和正式双房间。

- [配合动画](../../Tools/unreal/build_lab_finishes.py)在 UE 中生成 ShortPunch、FrontKick、Chop、Knee，验证起始姿态、接触时根骨和双脚位置及头部位移。首次截图发现寸拳低于画面下沿，收紧 16∶9 可见性检查后又发现正蹬提膝过低。调整了取景、膝盖轨迹、扣肩手腕与手指。
- [同局处决](../../Tools/unreal/validate_lab_finishes.py) 85 项通过。在五人擂台固定站位和来招，发送 UE 交互按键，验证白光四种动作、重复红光仍为完整对拳、背后两种动作、重试清理、仅目标停机和镜头归还。比对动画采样、接触关节投影和截图。白光摔投及两次连续低血摔投均检出翻身过肩、落地后左右交替十一拳。靠东侧围绳无法安全落地时改为拍手寸拳。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 81 项通过，覆盖未锁定和锁定反击、击倒后转锁、背后清场和重开。初次连续清场有一次未出现背后提示，日志未区分蹲姿和腾空。脚本改用首次蹲稳的高度布置后续站位，逐次检查实际蹲姿、落地和背后提示，保留原 F 键与停机检查。复测在第三次换位后记录到角色仍在下落，落地时提示恢复。未放宽玩法判定。[闪避与处决](../../Tools/unreal/validate_lab_slip.py) 206 项通过，覆盖进身、受阻、连拳、低血起身和搬运。
- Windows x64、UE 5.8.3、.NET SDK 10.0.403。托管构建与编辑器热重载成功。仍有原有的 RegionLoopDirector.cs 第 823 行 CS8604 和离屏测试启动时的两条 LogAutomationTest Condition failed。未验证真人手感、实际听感、所有角度的穿插、打包、macOS 和正式双房间全流程。

## 2026-12-22 · 近战处决轮换

仅在隔离 3C 场和五人擂台启用。[动作说明](../engineering/first-person-motion.md)记录了动作顺序及重置规则。未改正式双房间、二进制地图、通用骨架、共享输入或 Cook 配置。

- 用 [UE 作者脚本](../../Tools/unreal/build_lab_finishes.py)新建四段机器人动画。首次压缩时三段动作的结束时间落在 30 Hz 的半帧处，独立生成进程退出。将本次失败输出留在 Saved 备份后，以偶数帧间隔重新生成。四段都通过起始接触姿势、根骨、支撑脚、头部位移检查，并在新的 PIE 进程加载。
- [同局处决](../../Tools/unreal/validate_lab_finishes.py) 50/50。固定站位和来招，通过 UE 输入依次触发三次白光和两次红光反击，比对机器人头部与双手的实际位置和动画采样，检查玩家接触关节在视野内，确认只击倒指定守卫并归还控制。另测背后 F 轮换、末击前重开、重试后首套动作及低血近身先过肩摔再接站立上勾拳。查看命中帧后调整了手腕方向、横肘和镜头高度。
- [闪避与处决](../../Tools/unreal/validate_lab_slip.py) 205/205。复测普通闪避反击、完美闪避、前进受阻、连拳、过肩摔、低血起身和搬运。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 77/77。复测入场、锁定与未锁定时两类反击、击倒后转锁、背后清场与滚轮循环。
- Windows x64、UE 5.8.3、.NET SDK 10.0.403 托管构建和编辑器热重载成功。已有 CS8604 警告和离屏启动时两条 LogAutomationTest Condition failed 仍在。未做真人长时间试玩、手动听感、全部站位的穿插检查、打包、macOS 或正式双房间全流程测试。

## 2026-12-22 · 滚轮双向循环

本节取代下方旧版的滚轮边界规则。仅涉及隔离测试场的[近战锁定](../engineering/first-person-motion.md)，未改地图、共用输入映射或正式双房间。

- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 77/77。固定站位下连续上滚，镜头水平角依次为 0° → −18.5° → −36.5° → 36.5° → 18.5° → 0°。反向五格也回到起点。覆盖快速连滚、出拳暂存、转向中反拨、画面外无遮挡目标、超距跳过、双人交替、仅剩一人和重试。
- [三人场](../../Tools/unreal/validate_lab_squad.py) 84/84。首次测试向下滚动后停在左侧。逐帧记录确认原先按住模拟滚轮 0.08 秒会连续产生五次按下事件。改为每格只发送一帧，保留原方向和角度断言。可选横甩在边界仍保持原锁定。
- Windows x64、UE 5.8.3、.NET SDK 10.0.403 托管构建与热重载成功。沿用 UE 输入事件，未另测实体滚轮、打包、macOS 或双房间流程。构建仍有原有 CS8604，两个离屏进程启动时各有两条既有 LogAutomationTest Condition failed。

## 2026-12-22 · 锁定时滚轮换人

仅改隔离工程的[第一人称测试场](../engineering/first-person-motion.md)。未改地图、共享输入映射、守卫行为或正式双房间。Windows x64、UE 5.8.3、.NET SDK 10.0.403 托管构建与编辑器热重载成功。

- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 67/67。固定五个不同距离的站位，先向左切两次，到达边界后保持锁定，再快速下滚两格返回中央。确认出拳起手期间不改目标、转向途中可反拨、视野外且无遮挡的目标不会被滚轮选中，转向途中重试可以恢复自由视角。初版在自动转锁时也给屏幕内目标加权，白光处决后出现转到一半丢锁。改回原有威胁排序后，白光与红光处决后的转锁都通过。
- [三人场](../../Tools/unreal/validate_lab_squad.py) 84/84。默认快速横甩不换人，滚轮上下换人，开启横甩后覆盖移动阈值、连拳、跨 ±180° 和中键解锁。一次并行复测时，原有主攻补位检查在 0.53 秒处记录到 218 cm 未缩短。单独复跑为 218 → 211 cm，未调整断言或 AI，偶发原因未确定。
- [设置](../../Tools/unreal/validate_lab_settings.py) 28/28。检查旧四行设置、开关默认值、保存、取消、新会话重载、滑条、监控与手枪瞄准倍率。测试结束恢复本机原有设置。检查了设置和擂台入口截图。
- 另在临时可见 PIE 窗口固定五个守卫站位，用 Windows 桌面自动化发送中键、下滚一格、上滚一格、中键。镜头水平角从 0° 经多个中间帧变到 18.5° 再回到 0°，最后解除锁定。未做实体鼠标不同 DPI、长时间手感、打包、macOS 或双房间全流程测试。构建仍有原有 CS8604，离屏进程初始化仍有两条 LogAutomationTest Condition failed。

## 2026-12-22 · 锁定横拨阈值和镜头过渡

本轮只改隔离场的[换人手势与镜头控制](../engineering/first-person-motion.md)，未改地图、共享资产和自由视角灵敏度。

- [三人场](../../Tools/unreal/validate_lab_squad.py) 80/80。轻推、偏纵向移动和持续慢移均保留中心目标。明确横拨换到右侧，跨过 ±180° 时沿短弧转向。约 40.4° 的转向经过 11 帧，单帧转角从约 1° 增至 5.6°，再减至约 0.6°。另查远侧切换、途中反拨、连拳中暂存输入、持续同向只换一位，以及该侧没有目标时保留当前锁定。
- 离屏输入复现了中键持续按下时多次切换。修复后，转向途中按下中键，实测停在相对起点 18.14°。持续按住、松开再等 0.2 秒，镜头方向保持不变，转向输入已释放。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 56/56。白光和红光处决后锁定转向下一名存活守卫，均记录到连续的中间帧。自由视角下完成同样处决，未自行开启锁定。

Windows x64，UE 5.8.3，.NET SDK 10.0.403。托管构建通过，固定 60 FPS 离屏 PIE 两组共 136 项通过。测试通过 UE 键鼠事件和受控站位完成，未测实体鼠标及不同 DPI 的手感、打包、macOS 或正式双房间全流程。原有 CS8604 警告及两次进程启动时各两条 `LogAutomationTest: Error: Condition failed` 仍在，未检出其他错误。

## 2026-12-22 · 双人对峙、击倒后转锁与快速连拳

本轮只修改[隔离场近战与锁定](../engineering/first-person-motion.md)，未改地图、骨架和默认配置。

- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 54/54。固定站位的 401 次采样中，112 次有两人同时接近，第三近的守卫最小距离 312 cm。第二近的守卫最小距离 205 cm。五人都轮到过主攻。白光日字冲拳和红光拳锋对撞分别在已锁定和自由视角下验证。原先锁定时处决后仅转锁存活对手，中键一次可取消。自由视角下不自动开启。
- [三人场](../../Tools/unreal/validate_lab_squad.py) 72/72。短拨选中距玩家 366 cm 的侧翼，立即反拨回中间。持续同向只进一位，出拳时可预先拨动，没有下一个目标时保持原锁定。连续出拳至首名对手倒地，确认只有原目标进入物理倒地状态，转锁对象还剩 100 血，移动可控。三名守卫的红光起手仍依次出现。
- [四段拳](../../Tools/unreal/validate_lab_reactions.py) 33/33。每五帧中按住四帧、松一帧，挥空与打实都依次打出右直拳、左勾腹、右短摆和左上挑。通过第一人称腕骨实测左右交替，四次命中后守卫剩余 82、60、42、20 血。按住蓄力、单次缓存、重开清理、击倒最后一人恢复自由视角均通过。
- [闪避与处决](../../Tools/unreal/validate_lab_slip.py) 206/206。检查锁定侧闪、贴近原目标、两种处决、过肩摔、输入释放及重开。
- [左手设备](../../Tools/unreal/validate_lab_abilities.py) 69/69。左手持摄像头或扫描时仍只出右拳。

Windows x64，UE 5.8.3，.NET SDK 10.0.403。托管构建通过，五组固定 60 FPS 离屏 PIE 共 434 项通过。使用引擎键鼠事件与受控站位，未测实体鼠标灵敏度、打包、macOS 或原版双房间全流程。原有 CS8604 警告与各进程启动时两条 `LogAutomationTest: Error: Condition failed` 仍在，未检出其他错误。

## 2026-12-22 · 快速进身、四段拳、擂台轮换与切换锁定

[操作与调校](../engineering/first-person-motion.md)仅涉及隔离场。原版双房间、关卡文件、共享骨架和默认地图未改。

- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 33/33。越线后约 0.28 秒时主攻已走 55 cm，其余四人仍在原位。随后五人都轮到主攻。本轮定点观察中，第二近的守卫距离最小为 250 cm，实际间距会随玩家走位和场地变化。
- 擂台里完美闪避后先转向旁人再点 E。白光与红光各记录到 8 帧 `STEP IN`，约 0.13 秒。镜头偏角从约 32° 收到 0°，逐帧水平距离变化最多 25 cm。分别在距原出招者 102 和 114 cm 处接日字冲拳和拳锋对撞。
- [闪避回归](../../Tools/unreal/validate_lab_slip.py) 205/205。检查近距离前闪、锁定侧闪、远距离后撤接对拳、进身时恢复正常速度、遮挡取消和中途重开。普通闪避仍可左键反击。完美闪避需重新点按 E。
- [三人锁定与轮换](../../Tools/unreal/validate_lab_squad.py) 60/60。中键锁定正面守卫。小幅移动与纵向移动均未换人，右拨锁到右侧，持续向左移动一次回到中间，停顿再左拨切到左侧。锁定期间自由转向受限，再按中键恢复。
- [拳击与失衡](../../Tools/unreal/validate_lab_reactions.py) 31/31。四段接触时手腕在镜头前约 35.8、34.0、35.3、35.3 cm。回看 `Saved/LabReactionsPIE/beat-1.png`、`beat-2.png` 和 `beat-4.png`。检查连击、击倒和重试。
- [攻击距离](../../Tools/unreal/validate_lab_reach.py) 51/51。轻拳和蓄力拳均可命中 184 cm 目标，轻拳在 189 cm 打空。抢断普通起手在 196 cm 命中，207 cm 打空。

Windows x64，UE 5.8.3，.NET SDK 10.0.403。托管构建通过。五组固定 60 FPS 离屏 PIE 共 380 项通过，使用引擎输入事件和受控站位。原有 CS8604 警告和每次启动的两条 `LogAutomationTest: Error: Condition failed` 仍在，未检出其他错误。未测实体键鼠手感、打包、macOS 和原版双房间全流程。

## 2026-12-22 · 完美闪避 E 处决与限时跪地

[隔离场操作与调校说明](../engineering/first-person-motion.md)已更新。未改地图、二进制资产、默认关卡或原版双房间工程。

- [闪避回归](../../Tools/unreal/validate_lab_slip.py) 205/205。普通闪避后左键反击造成 40 点伤害。完美闪避后提前按住 E、左键、超时、遮挡均不能触发处决。验证了前闪原地连拳、锁定侧闪、后撤后立即对拳、红光对拳后的扣腕与肘击，以及中途重开。远距离红光用例中按 E 直接贴到 114 cm，没有回步状态。
- 固定站位四拳后剩余 20 血。守卫跪稳约 3 秒后关闭常规 E 处决，再用约 0.5 秒起身。检查完整起身和衔接的 33 个采样，头部高度从约 104 cm 回到 152 cm，最大相邻变化约 3.7 cm，锁定镜头同步上移。守卫保持 20 血，随后一拳将可受伤玩家从 100 打到 82。可查看 `Saved/LabSlipPIE/kneel.png` 和 `stood-up.png`。
- [三人场](../../Tools/unreal/validate_lab_squad.py) 52/52。切换准心目标后，原出招者仍是完美闪避处决对象。另将侧方守卫打至 20 血，再转向其他守卫。该守卫独立起身、重新补入侧翼，保留血量且无低血处决提示。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 30/30。白光、红光完美闪避后先转向旁人并点左键，仍保留机会。E 生效后从 PERFECT 直接进入 TAKEDOWN 或 CLASH，水平间距分别约 102 和 114 cm，只有原出招者倒地，动作结束后恢复控制。
- [拳击与失衡](../../Tools/unreal/validate_lab_reactions.py) 30/30。验证跪地补拳、直接击倒、复活、蓄力中断及重试。

Windows x64，UE 5.8.3，.NET SDK 10.0.403。托管构建通过。使用固定 60 FPS 离屏 PIE、引擎输入事件和受控站位。原有 CS8604 警告及各进程启动阶段两条 `LogAutomationTest: Error: Condition failed` 仍在。未做实体键鼠手感、打包、macOS 或正式双房间全流程验收。

## 2026-12-22 · 闪避反击分流、方向预警和近战距离

[隔离场操作与调校说明](../engineering/first-person-motion.md)更新了白光与红光处决、来向和时机读法、各类攻击距离。未改地图、二进制资产或正式双房间工程。

- [闪避回归](../../Tools/unreal/validate_lab_slip.py) 197/197。两种白色演练分别核对左右交替的 11 拳、双手入镜和末拳一次结算。红光对拳检查第一人称双拳投影，接触 0.30 秒时仍相抵，从接触至肘击约 1.43 秒。覆盖前闪、侧闪、近墙、远距离回步、普通闪避反击 40 点、失效、动作中重开、低血 E 处决及输入恢复。
- [距离与预警](../../Tools/unreal/validate_lab_reach.py) 49/49。固定站位轻拳 169 cm 命中、176 cm 挥空，蓄力拳 169 cm 命中，阻挡有效。普通来招前摇中额外核对 184 cm 抢断与 194 cm 挥空。敌人从 215 cm 与 258 cm 起手的普通拳和红光拳都能踏步命中。起手后再改变玩家位置，164 cm 命中，177 cm 未命中。查看 `Saved/LabReachPIE/` 的 `tell-*`、`timing-*` 和 `hurt-*`，核对前、侧、后方预警、单箭头至双箭头和受击后的方向弧。
- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 24/24。默认队伍测试入场、轮换、无敌与清场。指定两类来招，按 Ctrl 后重新点左键，只有原出招者倒地。复测从正面绕到正在蓄力的守卫身后，暗杀提示恢复。查看 `Saved/MeleeArenaPIE/` 的 `white-tell.png`、`red-tell.png`、`white-chain.png`、`clash-6.png`、`clash-press.png` 及 `behind-red.png`。
- [原三人场](../../Tools/unreal/validate_lab_squad.py) 47/47。验证侧方目标接白光连拳、队伍补位、背后来招、复活和重置。

Windows x64、UE 5.8.3、.NET SDK 10.0.403。托管构建成功，编辑器已重新载入程序集。使用 60 FPS 固定步长、离屏渲染和引擎按键事件。原有 CS8604 警告与引擎启动前两条 `LogAutomationTest: Error: Condition failed` 仍在。本轮未做实体键鼠与音效听感验收、性能评估、完整双房间、打包或 macOS 验证。

## 2026-12-22 · 白色与红色来招预警、蓄力直拳和拳锋对撞

仅改隔离测试场的近战代码。[操作和动作说明](../engineering/first-person-motion.md)包含方向、时机和取消条件。复用已有动画，地图和二进制资产未改动。

- [五人擂台](../../Tools/unreal/validate_melee_arena.py) 20/20。先测默认编队与补位，再在同一 PIE 会话指定训练 2、6。白弧和红弧均可接 Ctrl 完美闪避、左键对拳。每次只有原出招者倒地，恢复正常时间与转向、移动。查看 `Saved/MeleeArenaPIE/` 的 `white-tell.png`、`red-tell.png`、`clash-6.png`。
- [距离与接触](../../Tools/unreal/validate_lab_reach.py) 35/35。核对正面、左右和背后预警与命中后的方向弧。红光右直拳第 36、60 帧的接触骨骼位置一致。用门限制退路时，击退前间距 84.4 cm，取第 34.8 帧，拳峰距原玩家位置沿出拳轴约 25 cm，扣血一次。提前后撤到范围外可避开攻击。
- [闪避与反击](../../Tools/unreal/validate_lab_slip.py) 187/187。演练 2、14、6 均检查双方右拳在第一人称视野内的投影对齐。普通闪避后还击造成 40 点伤害，完美闪避后需要新一次点击。检查了前闪、锁定侧闪、贴墙、超时、对撞中重开、低血 E 摔投与背后处决。可查看 `Saved/LabSlipPIE/fist-contact-6.png`。
- [三人场](../../Tools/unreal/validate_lab_squad.py) 47/47。覆盖主攻交接、背后起手、反击对象、复活和重置。补位测试在守卫观察期间出拳，避免随机进入有抗打断效果的红光。红光承伤后仍出拳的行为在闪避测试中单独检查。

Windows x64、UE 5.8.3、.NET SDK 10.0.403。托管构建通过，原有 CS8604 警告仍在。使用 60 FPS 固定步长、有渲染的离屏 PIE 和引擎输入事件。每轮引擎初始化前仍有两条既有的 `LogAutomationTest: Error: Condition failed`。未覆盖实体键鼠手感、双房间全流程、打包及 macOS。

## 2026-12-22 · 五人近战擂台

隔离工程新增 [Lvl_Melee_Arena](../../Content/OFFAIR/Levels/Lvl_Melee_Arena.umap)。[使用与重置说明](../engineering/first-person-motion.md)记录入场、编队和重新开局方式。保留原三人场、双房间地图和配置。

- Windows x64，UE 5.8.3。托管编译通过，仍有 RegionLoopDirector.cs 第 823 行的 CS8604 警告。独立重跑[生成脚本](../../Tools/unreal/build_melee_arena.py)写入 686 个场景对象，0 错误、0 警告。当前交互式编辑器也已打开新地图并启动 PIE，实看五名守卫在前方待命。
- [擂台离屏 PIE](../../Tools/unreal/validate_melee_arena.py) 16/16。以 UE 按键事件从出生点按 W 入场，越线时已进入追击，侦察值为 0。0.28 秒后五人均移动。测试者停步后，五个槽位均曾主攻，采样中最小间距约 93 cm，连续受击仍为 100 HP。移至线外仍在交战。
- 受控站位下按左键轻拳，目标剩 82 HP。蹲姿绕背 F 击倒主攻者后队友补位。倒地者保留超过 5.7 秒。对其余四人逐个设置测试站位，用 F 验证清场与编队释放。按 Backspace 销毁旧队伍，五人重新在起始点待命。查看 `Saved/MeleeArenaPIE/` 下的 `entry.png`、`first-exchange.png`、`formation.png` 和 `ring-clear.png`，核对开场、头顶血条错位及清场提示。
- [原三人场回归](../../Tools/unreal/validate_lab_squad.py) 47/47。两组离屏进程在引擎初始化前各出现两条 `LogAutomationTest: Error: Condition failed`，本次改动前的编辑器启动日志也有相同记录。地图检查通过，未见本次玩法的托管异常。未做全程人工一对五通关、双房间全流程、打包或 macOS 验证。

## 2026-12-22 · 拳距、刺拳与红光重砸

仅改隔离工程 `Lvl_3C_Test` 所用的近战代码和专用动画。保留原有伤害、闪避、三人分工、默认无敌和近身处决要求。地图、蓝图、共享骨架及旧动作均未改。见[攻击与生成说明](../engineering/first-person-motion.md)。

- [距离与动作专项](../../Tools/unreal/validate_lab_reach.py) 30/30。单人可扣血模式下，玩家在 142 cm 轻拳、蓄力拳均命中，153 cm 普通轻拳挥空，142 cm 隔门无伤害。以 158 cm 起步抢断无光，守卫剩 82。守卫分别从 185 cm、225 cm 踏入，第一击间距约 118 cm，红光起手后退到范围外不受伤。
- [刺拳](../../Tools/unreal/build_lab_flows.py)检查自动组合和五套训练动作。站立目标左右直拳接触帧，拳峰分别比肘部前伸约 28、29 cm。[重砸](../../Tools/unreal/build_lab_hammer.py)两种轨迹逐帧检查前臂骨段，距头盔参考点最小约 16.9 cm。这是骨骼参考距离，不能据此保证所有表面和视角都无穿插。
- 82 cm 起手，空场退让到约 112 cm。临时将闸门置于守卫背后，受限时实际间距 84.4 cm，短程下砸的右拳峰与玩家轴线纵向间隔约 23.6 cm，生命从 100 降至 72。检查了 `Saved/LabReachPIE` 中的 `wall-release.png`、`attack-6-82-53.png` 和 `attack-2-112-32.png`。闸门在测试结束后恢复。
- 临时离屏检查让守卫自动选招，分别捕捉站立和蹲下时的左刺拳。接近命中时拳峰高度为 164.5 和 111.7 cm，比肘部靠前 27.8 和 33.5 cm。对照 `Saved/LabJabLookPIE/standing-impact.png` 和 `crouched-impact.png` 检查画面。此项只记录观测结果，未固定随机招式。
- 增补低位动作前，[三人协作](../../Tools/unreal/validate_lab_squad.py) 47/47，[闪避与近战](../../Tools/unreal/validate_lab_slip.py) 183/183。三组结果在 `Saved/LabReachPIE`、`Saved/LabSquadPIE`、`Saved/LabSlipPIE` 的 `puzzle-result.json`。

Windows x64、UE 5.8.3、.NET SDK 10.0.403，托管构建成功。60 FPS 固定步长离屏 PIE，使用引擎按键事件。原有 CS8604 警告及每次引擎启动的两条 `LogAutomationTest: Error: Condition failed` 仍在，另有 VSM 队列警告。未覆盖物理键鼠、打包、macOS 或双房间全流程。

## 2026-12-22 · 主攻、侧翼和外围补位

测试范围为隔离工程 `Lvl_3C_Test` 的[三人分工](../../Script/OFFAIR/MotionLabFormation.cs)、移动与出招调度。见[操作说明](../engineering/first-person-motion.md)。保留默认主角无敌，未改地图或蓝图。

- [三人测试](../../Tools/unreal/validate_lab_squad.py) 47/47。开放场地采样中，主攻、侧翼、外围分别距玩家 1.83、2.58、4.36 m。主攻按出生序号 2 → 0 → 1 → 2 交接。连续记录到 7 次受击，生命维持 100，未发生重开。此顺序和距离是本次记录，实际取决于站位、遮挡和招式。
- 受控近身站位下，主攻受拳后 0 → 1 接替，原侧翼从 2.07 m 推进到 1.36 m，原主攻从 1.12 m 退到 1.56 m。手枪击倒主攻后，另两人依次接管主攻和侧翼。再击倒一人，最后一人只占主攻。重开清除分工。固定重击演练无红光重叠，完美闪避处决仍对应实际出招者。
- 靠墙转向 108° 后，正面的侧翼接手，随后 3.2 秒内最小守卫间距约 1.24 m。背后攻击测试自站位开始约 1.83 秒受击，含发现和起手时间。检查了 `Saved/LabSquadPIE` 中的 `formation.png`、`wall-turn.png`、`blind-warning.png`，背后提示位于来拳侧。
- 单人可扣血回归中，[巡逻与视线](../../Tools/unreal/validate_lab_patrol.py) 48/48，[拳击与受击](../../Tools/unreal/validate_lab_reactions.py) 30/30。三组结果在 `Saved/LabSquadPIE`、`Saved/LabPatrolPIE`、`Saved/LabReactionsPIE` 的 `puzzle-result.json`。

Windows x64、UE 5.8.3、.NET SDK 10.0.403。托管构建成功，原有 CS8604 警告仍在。使用 60 FPS 固定步长、有渲染的离屏 PIE 和引擎按键事件。日志仍有引擎启动阶段的两条 `LogAutomationTest: Error: Condition failed` 和阴影队列溢出警告。未做实体键鼠试玩、音效听感、完整双房间、打包或 macOS 验证。

## 2026-12-22 · 三人对练与主角无敌

隔离工程 `Lvl_3C_Test` 默认生成一名精英和两名普通守卫，主角无敌。见[多人逻辑](../../Script/OFFAIR/MotionLabSquad.cs)与[操作说明](../engineering/first-person-motion.md)。未修改地图、蓝图、共享资产、依赖和正式双房间流程。

- [三人对练](../../Tools/unreal/validate_lab_squad.py) 32/32。默认三人均发现并接近主角，实测最小间距约 93 cm。记录到连续 7 次受击，生命始终为 100，死亡数和本轮编号未变。另行注入 250 点伤害、直接请求死亡、模拟跌出场地，均未重开本轮。
- 固定站位和重击演练中，三名守卫依次蓄力，红光没有重叠。侧面完美闪避后，左键仅处决出招者。检查独立血量、锁定与解锁、侧方潜行击倒、单独复活、摄像头接入、手枪依次命中两名守卫，以及 Backspace 后场内仍只有三名新守卫。截图见 `Saved/LabSquadPIE/detect.png`、`pursuit.png`、`surrounded.png`。
- 单人回归在 PIE 中开启 `LabSoloDrill` 和 `LabDamageEnabled` 后重开。[拳击](../../Tools/unreal/validate_lab_reactions.py) 30/30，[近战与射击](../../Tools/unreal/validate_lab_slip.py) 183/183。结果分别见 `Saved/LabSquadPIE`、`Saved/LabReactionsPIE`、`Saved/LabSlipPIE` 下的 `puzzle-result.json`。

Windows x64、UE 5.8.3、.NET SDK 10.0.403。托管构建通过，保留原有 CS8604 警告。三组有渲染离屏 PIE 使用 60 FPS 固定步长、受控站位和引擎按键事件。启动日志仍有两条 `LogAutomationTest: Error: Condition failed`，三人场景出现 VSM 队列溢出警告。未做实体键鼠试玩、全套单人专项、正式双房间全流程、打包或 macOS 验证。

## 2026-12-22 · 蓄力破防与两种守卫

本次局限在隔离工程 `Lvl_3C_Test` 的运行时逻辑。地图、蓝图和骨架资产未改。测试场沿用一名守卫，默认精英，`LabStandardGuard` 启用普通行为。配置、按键和重置范围见[操作说明](../engineering/first-person-motion.md#近战攻防)。

- [拳击](../../Tools/unreal/validate_lab_reactions.py) 30/30。四段点按后守卫剩 82、60、42、20。按住 0.20 秒时尚未命中，松开结算一次普通拳。蓄满松手打中红光重砸，守卫剩 68，玩家仍被砸到剩 72。首拳后第二击改蓄力，左腕松手后首个采样相对蓄满位置的最大单轴位移为 1.2 cm，守卫由 82 降至 50。闪避、重试、守卫复活均取消未释放的蓄力，旧输入没有命中新守卫。
- [战斗](../../Tools/unreal/validate_lab_slip.py) 183/183。普通守卫连续挡住三次正面普通拳，停手后出招。精英在看见追拳后侧移约 24.3 cm 并还击，下一记刺拳可打断还击。两种守卫均可用蓄力重拳破防，能继续接右直拳。覆盖 E 抓取、普通闪避反击、完美闪避处决、跳砸、潜行、手枪和搬运。防守决策带随机性，实际检查项数随提前侧闪而变化。
- [影子与监控](../../Tools/unreal/validate_lab_world.py) 37/37。检查收拳和释放时世界模型的手腕、头部与脚步，以及黑入和返回。截图见 `Saved/LabWorldPIE/shadow-wind.png`、`shadow-drive.png`，破防截图见 `Saved/LabSlipPIE/heavy-break-standard.png` 和 `heavy-break-elite.png`。
- Windows x64，UE 5.8.3，锁定 SDK 10.0.403，托管编译通过。离屏 PIE 采用固定 60 帧、受控站位与引擎按键事件，报告在 `Saved/Lab{Reactions,Slip,World}PIE/puzzle-result.json`。编译仍有既有 CS8604，启动时每个进程仍记录两条既有 `LogAutomationTest: Error: Condition failed`。未做实体键鼠试玩、混音试听、完整双房间流程回归、打包及 macOS 验证。

## 2026-12-22 · 四段拳、受击停顿和机械失衡

改动限于隔离工程中启用 MotionLab 的 `Lvl_3C_Test`。本节更新此前的拳伤、破防、跳砸和收尾数值。未重存地图，未改双房间或共享骨架。详见[操作说明](../engineering/first-person-motion.md)与[命中处理](../../Script/OFFAIR/MotionLabContact.cs)。

- 通过 UE [生成脚本](../../Tools/unreal/build_lab_reactions.py)烘焙七段受击和失衡动画、五个机械反馈声音。检查根骨、支撑脚和头部位移。左右受击在动画 0.45 秒时头部相对待势横移约 −13.5 和 14.2 cm，重击后仰约 39 cm，跳砸时下沉约 36 cm。五个 WAV 均为 48 kHz 单声道，时长 230–910 毫秒，单文件采样峰值 27400/32767。未试听最终游戏混音。
- [四段拳测试](../../Tools/unreal/validate_lab_reactions.py) 18/18。正面四击后守卫血量依次为 82、60、42、20。按 60 帧采样，动画游标在轻拳和重拳命中后分别约 50 和 67 毫秒发生变化，期间世界速度保持 1。第二拳的左腕比首拳的右腕低 8.7 cm。检查单次缓存、长按不连打、停手重起、失衡锁定和重试。低姿态补拳后头部高度在 103–122 cm 间回弹，血量从 20 降至 2，下一拳归零并恢复自由视角。抓帧见 `Saved/LabReactionsPIE/beat-1.png` 至 `beat-4.png` 及 `fault.png`。
- [战斗回归](../../Tools/unreal/validate_lab_slip.py) 167/167，覆盖抢断无光、红光继续出手、跳砸、架防与破防、普通闪避反击、完美闪避与低血处决、潜行、HUSH 和搬运。守卫是否提前侧闪会改变脚本实际检查数。[影子与监控](../../Tools/unreal/validate_lab_world.py) 35/35。[手臂测试](../../Tools/unreal/validate_lab_arms.py)与四段拳测试同时运行时，首次快速转头采样报告 87.057 cm、180° 的异常。保持测试条件和判定阈值不变，改成单独运行后 78/78，站立转头最大偏差 0.339 cm、0.52°，蹲下 0.126 cm、0.19°。未确定第一次异常原因。
- Windows x64、UE 5.8.3，托管编译通过。离屏 PIE 使用固定 60 帧、受控站位和引擎按键事件，报告分别在 `Saved/Lab{Reactions,Slip,World,Arms}PIE/puzzle-result.json`。未用实体键鼠完整试玩，未测试打包版和 macOS。编译仍有既有 CS8604，离屏进程启动时仍有两条既有的 `LogAutomationTest: Error: Condition failed`。

## 2026-12-22 · 跳砸、抢断与守卫架防

改动限于隔离工程的 `Lvl_3C_Test`，未重存地图或改动共享资产。操作见[第一人称移动试调](../engineering/first-person-motion.md)。

- [守卫决策](../../Script/OFFAIR/MotionLabDuel.cs)把连续正面命中后的架防概率改为 0%、20%、50%、100%，停手 0.56 秒后放下防守。实测两种距离首击都能继续追打，两次分别在第四击和第三击后架防，均可用 E 接肘击或膝击。未做长期概率分布抽样。
- [近战测试](../../Tools/unreal/validate_lab_slip.py)覆盖 16 组无光起手、第二击前踢、踏步逼近和侧闪后的快速还击。守卫红光重砸受刺拳和跳砸后仍能命中玩家，生命值从 100 降到 72。
- 空中点左键，守卫生命值由 100 降到 74。镜头坐标下右腕从右侧 15.7 cm 抬起，命中时前伸至 31.9 cm，向左下带过至左侧 6.2 cm。检查了收拳后落地前重复点击、下一跳重新出拳、下落出拳、闸门遮挡和空中重试。三张抓帧在 `Saved/LabSlipPIE/air-{windup,hit,through}.png`。
- Windows x64、UE 5.8.3，托管编译通过。离屏 PIE 固定 60 帧，使用受控站位和引擎按键事件。近战 168/168，[移动](../../Tools/unreal/validate_lab_sprint.py) 48/48，[影子与监控](../../Tools/unreal/validate_lab_world.py) 35/35。报告在 `Saved/Lab{Slip,Sprint,World}PIE/puzzle-result.json`。未验证实体键鼠、实际音效听感、打包版和 macOS。保留已有编译警告 CS8604，每个离屏进程启动时仍有两条既有的 `LogAutomationTest: Error: Condition failed`。

## 2026-12-22 · 肩后向前摔、方向闪避和跳跃手臂

仅用于隔离工程 `Lvl_3C_Test`。下文较早的处决选择和闪避表现以本节及[操作说明](../engineering/first-person-motion.md)为准。使用 UE [生成脚本](../../Tools/unreal/build_lab_shoulder_throw.py)单独生成[向前摔动画](../../Content/OFFAIR/MotionLab/AS_LabForwardCast.uasset)。未改地图、共享骨架、旧动画或双房间流程。

- 无光、红光来招均可在完美闪避后重新点左键，优先过肩摔接地面日字冲拳。空手正对血量不超过 25 的守卫，双方间距小于 104 cm 时，E 处决也优先摔投。较远或空间不足时保留站立连拳。普通闪避后左键仍扣 36，守卫最低留 1 点血。
- [近战测试](../../Tools/unreal/validate_lab_slip.py)在前闪处决中沿原交战方向采样。上肩时守卫髋部位于镜头后方 40 cm，双脚在后方 87 和 88 cm。翻过后髋部落在镜头前方 150 cm。八个采样点中镜头水平偏转最大 24.3°。另在 PIE 中临时把闸门移到落点，确认切换为站立处决，结束后恢复控制，并在测试内还原闸门。
- 侧闪和后撤时视野从 95° 扩至 105°，前闪扩至 107°，随后复位。检查了锁定下侧闪回步、超时、持续按住、处决中重试、背后 F、爆头和搬运。重试清理闪避镜头、连拳时钟与输入限制。
- [移动测试](../../Tools/unreal/validate_lab_sprint.py)检查起跳时左手前探、下落双手分开、落地缓冲和空中重试。[手臂专项](../../Tools/unreal/validate_lab_arms.py)按现有拳击和 HUSH 装备测试，保留对换弹、冲刺跳、转身和低头的旋转上限检查。持枪跳跃时右手掌朝向最大偏差为 0°，收势后再检查双臂。[世界模型测试](../../Tools/unreal/validate_lab_world.py)覆盖影子、监控进出、设备失效与死亡恢复。
- Windows x64、UE 5.8.3，托管编译通过。离屏 PIE 使用固定 60 帧、受控站位、指定来招及引擎按键事件。近战 137/137，移动 48/48，手臂 78/78，世界模型 35/35。四组报告在 `Saved/Lab{Slip,Sprint,Arms,World}PIE/puzzle-result.json`。未验证实体键鼠手感、全部地形、打包版和 macOS。编译仍有既有 CS8604，离屏进程启动时仍出现两条既有的 `LogAutomationTest: Error: Condition failed`。

## 2026-12-22 · 仅完美闪避可接左键处决

本节取代下方普通闪避也能处决的规则。仅调整隔离测试场 `Lvl_3C_Test` 的[反击选择](../../Script/OFFAIR/MotionLabFight.cs)与提示，未改地图、蓝图、共享资产或依赖。见[操作与判定](../engineering/first-person-motion.md)。

- 按来招接触时的时机确定反击类型。普通闪避接左键重拳，完美闪避接左键处决。回步和慢动作结束不改变判定，反击结束、取消、超时或重试清除标记。
- Windows x64、UE 5.8.3 托管编译通过。[闪避测试](../../Tools/unreal/validate_lab_slip.py)离屏 PIE 在固定 60 帧下通过 120/120 项，使用引擎按键事件、固定站位和指定来招。报告在 `Saved/LabSlipPIE/puzzle-result.json`。
- 普通前闪、后撤和后撤躲红光重砸时均显示 `[LMB] Counter`。三次反击均从 100 扣至 64，玩家未受伤，游戏保持原速。完美闪避触发两成速度，满血守卫可被站立连拳或过肩摔接地面连拳处决。另验证提前按住、机会过期、侧闪回步、重试、普通拳击至 16 血后 E 处决、满血背后 F 暗杀及手枪爆头。
- 没有中断已打开的试玩，未验证原窗口热更新、实体键鼠手感、打包版及 macOS。仍有此前记录的 CS8604 编译警告和两条引擎启动时的 `LogAutomationTest: Error: Condition failed`。

## 2026-12-22 · 前闪与左键处决

本节取代下方关于 W 禁止闪避、闪避后左键只做伤害反击的规则。仅修改隔离工程 `Lvl_3C_Test`，地图和共享资产保持原样。详见[近战与操作说明](../engineering/first-person-motion.md)。

- 拳头状态下 W + Ctrl 向前，WASD 组合可斜闪，单按 Ctrl 仍后撤。起步降低重心、左手前探、速度线向外扩散。方向只在按键时采样，重置时清零。冷却、碰撞扫掠及地面检查沿用原规则。
- 本轮采用成功闪开一次来招即可处决的规则。普通和完美闪避均给 0.44 秒游戏时间，出现 `[LMB] Finish` 后重新点左键，满血也能处决。完美闪避仍有子弹时间，点击后恢复原速。空闪、提前按住或过期均无处决。原有低血量 E 处决和背后 F 暗杀保留。
- 贴身用固定躯干高度判断朝向，避免受对方出拳姿势影响而退回起点。侧闪和后撤距离较远时先回步，再核实距离和遮挡。无光接站立日字冲拳，红光优先过肩摔接地面连拳，空间不足用站立动作。末拳才让守卫停机。失去目标、死亡、切换装备和重试会取消机会并清理输入、镜头与计时。

Windows x64、UE 5.8.3 托管编译及编辑器热更新通过。离屏 PIE 采用固定 60 帧、引擎按键事件、受控站位与指定来招。结果见 `Saved/Lab<专项名>PIE/puzzle-result.json`。

| 专项 | 通过数 | 核对内容 |
|---|---:|---|
| [Slip](../../Tools/unreal/validate_lab_slip.py) | 113 | 开阔地前闪约 125.8 cm，贴身前闪按左键后位移不足 0.1 cm。检查满血处决、过早前闪、提前按住、超时、锁定侧闪、重试、E 处决和 F 暗杀。地面连拳在末拳一次从 100 降为 0。 |
| [Sprint](../../Tools/unreal/validate_lab_sprint.py) | 43 | 冲刺转前闪后继续按住 W 和 Shift 恢复到 740 cm/s。C 滑行和蹲伏保持原行为。 |
| [World](../../Tools/unreal/validate_lab_world.py) | 35 | 原有第三人称动作、影子、装备显隐、监控回看与重试回归。 |

抽看 `Saved/LabSlipPIE` 的 `dodge-W`、`forward-finish` 和 `mat-chain`。未验证实体键鼠手感、所有墙角与坡面、打包版或 macOS。已有的 CS8604 与引擎启动时两条 `LogAutomationTest: Error: Condition failed` 仍在。

## 2026-12-22 · 无光抢断、低频红光和完美闪避

只改隔离测试场 `Lvl_3C_Test`。本节取代先前的 Alt 闪避、Ctrl 蹲伏和短慢动作设定。[操作与时序](../engineering/first-person-motion.md)已同步。没有重存地图或修改共享资产。

- 拳头状态按左右 Ctrl 闪避，按 C 切换蹲伏，正前方冲刺中按 C 滑行。按住 W 时不能闪避。已有地图的低通道标牌在游戏开始时改为 C，生成脚本也使用 C。
- 无光来招起手期间抢先打中会中断后续连招。主动逼近时有 8% 的机会选择红光双手重砸，同一轮交锋里不会连续选择重砸。双手上举时胸前和准心两侧渐亮，普通拳能扣血，无法中断下砸。蓄力结束或取消时清掉声光。
- 普通闪避增加镜头滞后、视野变化和边缘速度线。最后 0.16 秒成功闪开会降到两成速度，伴随暖色画面和心跳。按左键反击、超时、中断或重试会恢复速度和画面。

Windows x64、UE 5.8.3 托管编译和编辑器热更新通过。另在当前编辑器的游戏视口发送系统键鼠输入，确认左键出拳、C 蹲伏、蹲姿左 Ctrl 后撤、速度线和 C 标牌。结束试玩后编辑器仍打开。

离屏 PIE 使用固定 60 帧、受控站位和引擎按键事件，报告在 `Saved/Lab<专项名>PIE/puzzle-result.json`。

| 专项 | 通过数 | 核对内容 |
|---|---:|---|
| [Slip](../../Tools/unreal/validate_lab_slip.py) | 103 | 左右 Ctrl、Alt 停用、C 切换、无光连招抢断、红光蓄力与命中、反击、处决、重试、HUSH 和搬运。 |
| [Sprint](../../Tools/unreal/validate_lab_sprint.py) | 42 | 冲刺时 Ctrl 不下蹲，C 滑行后保持蹲伏，再按 C 站起。 |
| [Patrol](../../Tools/unreal/validate_lab_patrol.py) | 48 | 蹲行察觉、搜索、死亡复位、行进中背后处决。 |
| [World](../../Tools/unreal/validate_lab_world.py) | 35 | 闪避、影子、监控回看、死亡退出和重开。 |
| [Ability](../../Tools/unreal/validate_lab_abilities.py) | 69 | 闪避时隐藏手持设备，结束后恢复握持，以及轮盘、投掷、接入、回收。 |

按角色开始位移的时刻计，提前约 0.183 秒闪避可反击且保持原速。完美闪避无输入时，以 0.2 倍速持续 0.17 秒游戏时间，折合约 0.85 秒现实时间，结束后暗角恢复原值。抽看 `Saved/LabSlipPIE` 下的 `red-early`、`red-release`、`dodge-A` 和 `perfect-dodge` 截图。

8% 为选招参数，未统计长期实战频率。未验证真人操作手感、实际听感、打包版或 macOS。仍有原先的 CS8604 警告和启动阶段两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-21 · 低位摆臂与日字冲拳

本次只调隔离工程 `Lvl_3C_Test`，本节取代上一节的 110 cm 闪避和早期红光格挡触发条件。未改地图、共享骨架、动画资产和本体工程。

- 拳击时按 Alt，左右闪用同侧单手低扫，后撤用左手前探。另一只手向下收，左手设备暂时隐藏。设计距离改为 125 cm，用时 0.215 秒，冷却 0.68 秒。锁定后仍按起步方向移动。
- 正面对准 25 血及以下的守卫，近身按 E，左右手快速交替十拳，停一拍再补重拳。前十拳只作演出，重拳结算停机。背后蹲伏按 F 仍是扣肩击头。
- 闪过双手下砸后重新按左键，有空间时过肩摔接地面连拳。总伤害仍为 36，至少留 1 血。两套连拳都按当前动作进度触发，重试会取消未打出的拳并归还视角和移动。详见[手感说明](../engineering/first-person-motion.md)。

Windows x64、UE 5.8.3 托管编译和编辑器热更新通过。离屏 PIE 使用固定 60 帧、指定站位、训练招式和引擎按键事件。各报告位于 `Saved/Lab<专项名>PIE/puzzle-result.json`。

| 专项 | 通过数 | 实测 |
|---|---:|---|
| [Slip](../../Tools/unreal/validate_lab_slip.py) | 91 | A、D、S 含起步约 125.8 cm，无方向后撤 125 cm，墙前停在约 33 cm。核对低位手腕、手指展开、中键锁定、回步反击和 F 潜行。两套连拳各测得 11 次交替前伸，首拳至第十拳约 0.82 秒，间隔约 0.22 秒再出重拳。核对双拳入画、伤害、输入恢复和中途重试。 |
| [Ability](../../Tools/unreal/validate_lab_abilities.py) | 69 | 闪避期间两个视角都收起便携摄像头，结束后双视角五指恢复贴合。另查轮盘、投掷、接入、回收及 HUSH。 |
| [World](../../Tools/unreal/validate_lab_world.py) | 35 | 世界模型闪避与刺拳、影子、设备显隐、监控回看、死亡和重试。 |

抽看 `Saved/LabSlipPIE` 下的 `dodge-A/D/S`、`front-finish`、`front-return` 和 `mat-chain` 截图。未验证实体键鼠手感、不同帧率、实际听感、打包版或 macOS。仍有旧的 CS8604 警告和引擎初始化前两条 `LogAutomationTest: Error: Condition failed`，此前未改动的专项日志也有这两条信息。

## 2026-12-21 · 拳击与方向闪避

隔离工程 `Lvl_3C_Test` 的近战只保留拳击。开局和重试均选 1 拳头，2 不再绑定武器，3 保留 HUSH。Tab 轮盘左拳右枪，右键切换能力页。刺刀资源仍在磁盘，运行时不再创建手持或投影模型。下方涉及持刀、投刀和原地闪身的旧记录仅供历史回查。

- 空手点按 Alt，A / D 左右闪、S 后撤、斜后可用，不按方向时后撤。W 禁止闪避，Shift 仍只管奔跑。无需锁定。移动设计值 110 cm / 0.215 秒，冷却 0.68 秒。按住不连发。
- 对手挥拳前闪开，只有原站位处在攻击范围且移动达到 12 cm 才可触发短反击窗口。窗口内新按左键沿原路回步，再判定拳距、视线与方向。没有反击输入时保留闪避后的站位。
- 每次位移按世界方向分段检查地面与胶囊碰撞。撞墙停下，移动限制独立清理。冷却不随切枪刷新，死亡、Backspace 后清零。完整规则见[手感说明](../engineering/first-person-motion.md)。

Windows x64、UE 5.8.3 托管编译通过，仍有 `RegionLoopDirector.cs` 原有 CS8604 警告。编辑器首次自动重载发生在分批写入期间，一度缺少旧模型引用，全部保存后已成功重载。离屏 PIE 采用引擎输入事件和指定站位。报告保存在 `Saved/Lab<专项名>PIE/puzzle-result.json`。

| 专项 | 通过数 | 核对内容 |
|---|---:|---|
| [Slip](../../Tools/unreal/validate_lab_slip.py) | 76 | 初始拳头、禁用 2、左右与后撤实际位移、墙面、W、按住和冷却、重置、中键锁定下侧闪与回击、三类来招、破防、处决、爆头和搬运 |
| [Sprint](../../Tools/unreal/validate_lab_sprint.py) | 38 | 八方向速度、Shift 松开和原地按键 |
| [World](../../Tools/unreal/validate_lab_world.py) | 35 | 第一人称和世界模型无刀，闪避和刺拳影子、监控回看、死亡及重试 |
| [Ability](../../Tools/unreal/validate_lab_abilities.py) | 67 | 能力轮盘、左手握持、出拳、切枪与射击。静止握姿和轮盘切换在起点通道测，避开巡逻干扰 |
| [Pocket](../../Tools/unreal/validate_lab_pocket.py) | 67 | 摄像头投放、瞄准接入、断开与回收 |

未做实体键鼠手感评审、非平地关卡验证、双房间主线通关、打包或 macOS 测试。旧版持刀依赖的其他脚本不计入此次结果。

## 2026-12-21 · 简化测试场近战，移除投刀和背部核心

仅限隔离工程的 `Lvl_3C_Test`。操作与参数见[测试场说明](../engineering/first-person-motion.md)。旧记录中的红蓝光、格挡、拆芯、投刀及其专项用例属于此前版本。地图、角色网格和动画资产未重建。

1. 1 选拳，2 选刺刀，3 选 HUSH。持刀时右键配合左键只挥刀。守卫架防时 E 破防，贴身接肘击、稍远接膝击。连续追打会给守卫侧闪还击的机会。Alt 短闪，避开接触后再按左键反击。
2. 守卫剩余 25 点或更低可 E 处决。潜行仍能绕背按 F。HUSH 爆头可从满血击倒，打背部按身体伤害结算。近战不投掷，Q 仍投放便携摄像头。
3. 连点测试曾复现守卫刚侧闪就立即出拳，原因是旧架防的结束条件沿用到新动作。现在进入侧闪后从下一帧起按独立时钟推进。玩家追击挥空时有短暂收招，仍能闪避。

Windows x64、UE 5.8.3、锁定版本 UnrealSharp。托管编译通过，保留 `RegionLoopDirector.cs` 原有的 CS8604 警告。以下为离屏 PIE 结果，报告位于各目录的 `puzzle-result.json`。

| 专项 | 通过数 | 实测范围 | 本地目录 |
|---|---:|---|---|
| [近战和射击](../../Tools/unreal/validate_lab_slip.py) | 54 | 轮盘选拳刀、禁投刀、声响调查、长按 Alt、三种来招、短慢动作和重置、硬锁、两种抓取、追打挥空、正背处决、重生、开闸拾枪、背部伤害、满血爆头、搬运和放下 | `Saved/LabSlipPIE` |
| [巡逻](../../Tools/unreal/validate_lab_patrol.py) | 48 | 往返、视野、距离与蹲姿、遮挡、调查、搜索、重新发现、追击伤害、死亡清理、移动中绕背 | `Saved/LabPatrolPIE` |
| [便携镜头](../../Tools/unreal/validate_lab_pocket.py) | 67 | 投放、附着、瞄准接入、正常退出和回收等 | `Saved/LabPocketPIE` |

通过引擎输入事件、指定站位和训练招式验证，含自动选招与部分截图检查。引擎初始化前有两条历史日志中也出现的 `LogAutomationTest: Error: Condition failed`，未计入上述用例。未做实体键鼠手感评审、全套历史脚本、主线通关、打包或 macOS 验证。

## 2026-12-21 · 过肩摔与日字冲拳视角修正

- 仅修改隔离场的红光反击。新[过肩摔](../../Content/OFFAIR/MotionLab/AS_LabShoulderThrow.uasset)从原重锤接触帧开始，转肩、屈膝和落背按[独立脚本](../../Tools/unreal/build_lab_shoulder_throw.py)制作。原动画、骨架与地图未改动。[手臂显示范围](../../Script/OFFAIR/RegionBodyMotion.cs)跟随镜头的新增条件只在 Motion Lab 红光反击期间生效。格挡窗口、连打时刻、伤害和处决规则不变。
- Windows UE 5.8.3 构建成功。60 Hz 离屏 PIE 的[重锤专项](../../Tools/unreal/validate_lab_hammer.py)通过 58 项。距离 112 cm，空手自由视角与持刀锁定分别记录 72 帧。连打至重拳收尾，两侧中指掌指关节投影均在画面内，水平方向间隔最小约为半屏宽的 32%。最大水平转角约 21.25°。另检查了第一人称回放，确认收拳与蓄力时双拳仍可见。数值检查针对骨骼投影，不能覆盖所有镜头、手指穿插或可见性问题。
- 同版[蓝光对拳](../../Tools/unreal/validate_lab_clash.py)通过 53 项，[单守卫与锁定](../../Tools/unreal/validate_lab_focus.py)通过 186 项，三组合计 297 项。仍有既有 CS8604 和每次引擎启动的两条 `LogAutomationTest: Error: Condition failed`。本轮未手动试玩，未验证完整双房间、打包和 macOS。

## 2026-12-21 · 红光双手重锤与过肩摔

- 本节更新早期红光反击说明。只改隔离测试场 `Lvl_3C_Test` 的自动守卫。在 [重锤动作](../../Script/OFFAIR/MotionLabHammer.cs) 中，Alt 精准格挡后新按左键接过肩摔，十次日字冲拳后重击收尾。持刀与空手同招。训练编号保留原动作。只新增[独立动画](../../Content/OFFAIR/MotionLab/AS_LabRedHammer.uasset)，未改地图、共享骨架或旧动画。
- Windows UE 5.8.3 托管构建成功。[生成脚本](../../Tools/unreal/build_lab_hammer.py)检查双手距离、指节交叉、接触与仰卧接缝。[重锤专项](../../Tools/unreal/validate_lab_hammer.py)以 112 cm 受控距离、强制红光权重、60 Hz 离屏 PIE 输入事件通过 47 项。实测追击开始后第 1.200–2.017 秒十次各扣 3 点，第 2.233 秒扣 10 点。满血守卫剩 60 点并起身。以五次普通刀击降至 20 点后反击，留 1 点，连打中按 E 不会跳过收尾，结束后新按 E 可翻身拆核。另查了超时、长按破防、投刀、重试、死亡、守卫消失以及镜头和输入恢复。检查了合掌、举起、架挡、转肩、翻摔与打击截图。
- 同版 60 Hz [单守卫与锁定](../../Tools/unreal/validate_lab_focus.py)通过 186 项、[蓝光对拳](../../Tools/unreal/validate_lab_clash.py)通过 53 项、[攻防节奏](../../Tools/unreal/validate_lab_rhythm.py)通过 45 项。40 Hz [防守压力](../../Tools/unreal/validate_lab_defence.py)通过 50 项、[站立处决](../../Tools/unreal/validate_lab_pin.py)通过 65 项。含重锤共 446 项。构建仍报 `RegionLoopDirector.cs` 第 812 行 CS8604，六组 UE 启动日志各有两条既有的 `LogAutomationTest: Error: Condition failed`。未做手动试玩、狭窄地形专项、完整双房间、打包或 macOS 验证。

## 2026-12-21 · 蓝光右拳对拳与暂时收刀

- 本节更新下方 12 月 20 日的对拳记录。仅在 `Lvl_3C_Test` 自动单守卫的蓝光对拳中，玩家以右拳迎击机器人右拳。点第二次左键后，左手接腕，右拳收回，右膝和右肘依次追击。持刀时第一人称和投影用的世界模型同步隐藏刀，收招恢复。手里的刀不消耗，投出的刀仍留在场内。未修改地图、骨架或原有动画资产。
- Windows UE 5.8.3 托管构建成功。[对拳专项](../../Tools/unreal/validate_lab_clash.py)在 60 Hz、112 cm 受控起始距离下通过 53 项检查。以双方右手中指掌指关节为基准，空手和持刀时拳面投影误差均为 0.27 cm，前臂与拳面朝向的点积约为 0.995。核对了接触、拉腕、膝撞、肘击和收招截图。验证装备在超时、转身、落空及重试后正确恢复，提前按 E 不会跳过右肘收尾，收招后按 E 仍可持刀处决。
- 同一版本 60 Hz 离屏 PIE 的[单守卫回归](../../Tools/unreal/validate_lab_focus.py)通过 186 项，[攻防节奏](../../Tools/unreal/validate_lab_rhythm.py)通过 45 项，含上述对拳专项共 284 项。验证了硬锁定、格挡、红光与无光反击、剩 1 点时放弃追击后的处决提示。编译仍有 `RegionLoopDirector.cs` 第 812 行 CS8604 警告，三组启动日志各有两条既有的 `LogAutomationTest: Error: Condition failed`。使用脚本输入和受控站位，未做人手试玩、完整双房间、打包或 macOS 验证。

## 2026-12-20 · 蓝光对拳与手动追击

- 这条记录更新自动单守卫的蓝光动作。仅在隔离场 `Lvl_3C_Test` 使用[独立右直拳与受击动画](../../Content/OFFAIR/MotionLab/AS_LabBlueClash.uasset)。[生成脚本](../../Tools/unreal/build_lab_clash.py)验证接触拼接和首尾待机时的手脚、头部与骨盆误差均小于 1 cm。训练套路、红光、无光继续使用各自的动画。本次未保存地图、共享骨架或正式双房间资产。
- [对拳专项](../../Tools/unreal/validate_lab_clash.py)在 PIE 内固定初始距离 112 cm，指定守卫出蓝光。检查漏防扣 20，提前出手和 0.68 秒出手均可对拳，按住左键只触发一次，超时双方分开。持刀和空手分别复核左拳接触、抓腕、提膝与收尾截图。两种追击的生命变化均为 100 → 72 → 64 → 56 → 32。转身脱离不结算后续伤害，拉开距离打空不触发慢动作，对拳和膝撞时 Backspace 可清除慢动作和未完成攻击。
- 第二次指定蓝光时守卫由 32 降到 4 点，拉腕后剩 1 点。提前按 E 未跳过膝撞和刀柄收尾。守卫站立失衡后再次按 E 才进入持刀处决。[节奏测试](../../Tools/unreal/validate_lab_rhythm.py)另覆盖蓝光打到 1 点后放弃追击，限制弹开距离后仍可手动处决。
- Windows UE 5.8.3 托管编译成功。离屏 PIE 固定 60 Hz 通过对拳 36、单守卫 186、攻防节奏 45、预警 20，固定 40 Hz 通过单挑 107、防守 50，共 444 项检查。沿用受控站位、权重与脚本输入。编译仍有 `RegionLoopDirector.cs` 第 812 行 CS8604 警告，每次启动仍有两条 `LogAutomationTest: Error: Condition failed`，原因未查明。未做人手试玩、听感、完整双房间、打包或 macOS 验证。

## 2026-12-20 · 无光攻击起手与后退避让

- 仅调整 `Lvl_3C_Test` 自动单守卫。单发与三连首拳共用 0.60 秒左刺拳，右直拳从 0.32 秒调至 0.50 秒，左摆拳从 0.55 秒调至 0.66 秒。放慢蓄力，保留最后 0.16 秒的出拳速度。原无光动作被打开的编辑器占用，改用[独立动画](../../Content/OFFAIR/MotionLab/AS_LabFlowProbe_Straight_LeftHook.uasset)，保留旧包。用[作者脚本](../../Tools/unreal/build_lab_flows.py)的 `-LabPlainOnly` 生成，检查各拳蓄力、接触、接招和拨开动作的衔接。地图、共享骨架与正式双房间未改。
- [单守卫测试](../../Tools/unreal/validate_lab_focus.py)在 60 Hz 下记录三拳起手，并检查持续格挡全程无伤。另从约 112 cm 的受控站位开始，测试单发刺拳及先挡前拳后松开格挡的两次接招。每次在目标拳起手约 0.27 秒后用 S 后退，判定时与守卫间距分别为 203.5、162.7、236.5 cm，均超过 132 cm。玩家保持 100 生命，守卫打空后收招。前两拳 0.06 秒化解、末拳 0.12 秒招架与单发 0.06 秒招架规则不变。
- Windows UE 5.8.3 托管编译成功。离屏 PIE 通过单守卫 186、单挑 107、节奏 45、红蓝预警 20、连招 341，共 699 项检查。既有的 `RegionLoopDirector.cs` 第 812 行 CS8604 警告和每次启动两条 `LogAutomationTest: Error: Condition failed` 仍在，原因未查明。验证使用固定帧率和脚本输入，未做人手试玩、听感、双房间全流程、打包或 macOS 验证。

## 2026-12-20 · 无光三连拳的化解和末击招架

- 本节替代下方“无光每拳都开启反击”的旧记录。仅改隔离测试场的单守卫交锋。用 [UE 作者脚本](../../Tools/unreal/build_lab_flows.py)的 `-LabPlainOnly` 选项新增一条[独立动画](../../Content/OFFAIR/MotionLab/AS_LabFlowJab_Straight_LeftHook.uasset)。检查了三拳接触、两次接招、三段拨开或回弹的接合位置。未保存地图、共享骨架和原训练动作。
- [单守卫实测](../../Tools/unreal/validate_lab_focus.py)在 60 Hz 下逐拳比较提前按与临近命中按。前两拳各 0.06 秒内化解，保持原速，第三拳 0.12 秒内招架，开启 0.8 秒反击。挡住前两拳后直接招架末拳通过。持刀用 Alt、空手用右键都能连续化解再招架，点一次左键完成左左右反击，满血守卫剩 60。单发刺拳维持 0.06 秒招架。高压红光在组合结束后出招。
- 反应动作由当次命中和当前帧驱动，接招、收招或目标失效退出。玩家的拨开、音效和轻微镜头回弹复用受击流程，不写入存档。重试、死亡或退出清除攻防状态，防守压力和排招按[测试场规则](../engineering/first-person-motion.md)重置。
- [单挑](../../Tools/unreal/validate_lab_duel.py)在 40 Hz 下先挡单拳，再挡组合首拳、化解第二拳，继续按住防御。第三拳造成 3.8 cm 后退，符合压力 2 → 1 → 2 的预期。采用受控站位与 UE 输入事件，验证了原速化解、动作时间和实际位移。
- Windows UE 5.8.3 托管编译成功。离屏 PIE 分阶段通过单守卫 164、单挑 107、节奏 45、防守 50、拳击 78、原训练连招 341、红蓝预警 20，共 805 项。最后一次编译仅同步操作面板文字，随后重跑单挑。编译仍有 `RegionLoopDirector.cs` 第 812 行 CS8604 警告。每次引擎启动的两条 `LogAutomationTest: Error: Condition failed` 仍在，原因未查明。未做人手试玩、音响听感、正式双房间回归、打包或 macOS 验证。

## 2026-12-20 · 无光三连拳、单次完美格挡与三段反击

- 本节更新下方旧记录中的锁定、防御输入、选招和反击。仅适用于隔离的 `Lvl_3C_Test`，沿用现有动画。没有保存地图、改动共享资产或重建关卡。详见[第一人称操作说明](../engineering/first-person-motion.md)。
- [单守卫专项](../../Tools/unreal/validate_lab_focus.py)在 60 Hz 固定步长下通过 141 项检查。中键锁定后注入水平和垂直鼠标移动，视角继续跟踪守卫，移动输入可用。重击破防时保留跟踪和受击倾斜，白点跟随胸口。中键取消后恢复转向。用左右 Alt 防御，空手也可使用右键，F 保留给背后暗杀。
- 无光三连为左、右、左。分别在每拳前提前按和临近接触按，六个样本均符合预期。前两拳的完美格挡窗口各 60 毫秒，第三拳 120 毫秒，单发 60 毫秒。逐拳测的是引擎采样后的结果，脚本发键到状态变化还包含输入分发和帧边界。两次普通格挡后第三拳仍会打出。整套普通格挡后确认下一招为红光。
- 无光完美格挡、蓝光主动打断、红光完美格挡后，实测慢动作分别持续约 0.80、1.20、1.60 秒。红光窗口为 0.22 秒。三种情况下都用一次新左键输入触发两次左刺拳，持刀接右反斩，空手接右上勾拳。满血守卫受击后实测 92、84、60，蓝光破招先降至 72，再降至 64、56、32。持续按住不重复。重试、死亡和目标失效清除待结算动作、锁定及临时慢动作。
- Windows UE 5.8.3 托管编译成功。离屏 PIE 使用受控站位和 UE 输入事件。调整高压排招后通过单守卫 141 项、完整格斗 486 项、红蓝蓄力 20 项、防守 50 项、节奏 45 项、单挑 101 项。调整排招前通过训练连招 341 项、拳击 78 项、血量 73 项、接触 60 项、正面处决 65 项和世界替身 35 项。分阶段共 1495 项，每组只计一次。最后单独修改了 H 的按键采样，沿用 Alt 使用的按下检测。40 Hz 和 60 Hz 下均复测红蓝蓄力 20 项，关闭和恢复文字、无文字红光完美格挡和蓝光打断均通过。
- 编译有原有的 `RegionLoopDirector.cs` 第 812 行 CS8604 警告。引擎每次启动出现两条 `LogAutomationTest: Error: Condition failed`，单独记录，未定位原因。专项脚本的结果文件与日志分开核对。没有真人键鼠手感测试、正式双房间回归、打包或 macOS 验证。

## 2026-12-20 · 单守卫固定招式、准心两侧预警和中键锁定

- 本轮覆盖下方历史记录中的自动选招、完美格挡窗口、预警位置与跟随方式。仅改隔离测试场逻辑，沿用现有动画，不改地图、共享资产及双房间。详见[操作和规则](../engineering/first-person-motion.md)。
- 自动对战固定为无光刺拳、蓝光反背拳和红光下砸重拳。普通选招的红光基础概率试设 20%，蓝光 22%。连续五招未出红光时下一招红光。两次离屏零压力对战分别在第六招、第五招出现红光。短样本仅证明能够触发。普通挡住无光和蓝光各一次后，测试将权重改成只选无光并松开格挡，下一招仍为红光，按时重新格挡可进入反击。
- [单挑专项](../../Tools/unreal/validate_lab_focus.py)以引擎按键事件、受控站位和视角验证。持刀 F、空手右键均在快速转正后弹开无光刺拳，保持满血及正常时间倍率。无光窗口为最后 0.20 秒，红光为最后 0.16 秒。进入交战未自动转向。中键锁定后左右位移能跟随，再按一次后视角保持自由。掩体切断后未重锁，重试未继承目标。
- 复查本机 `Saved/LabFocusPIE/` 中的 `manual-lock.png`、`red-side.png`、`blue-side.png`。锁定标记在准心上下，居中来招提示左右对称，偏左或偏右 36° 时仅对应侧可见。检查 `Saved/LabWindupPIE/` 中隐藏来招文字的起手和释放帧。最后修正了偏侧预警另一边残留的白线。
- Windows UE 5.8.3 托管编译通过。十组带渲染离屏 PIE 共 1,303 项检查通过，含重复步骤。最终预警绘制调整后运行单挑 47 项、[蓄力](../../Tools/unreal/validate_lab_windups.py) 20 项、[红蓝攻防](../../Tools/unreal/validate_lab_punches.py) 78 项、[血量与处决](../../Tools/unreal/validate_lab_vitality.py) 73 项。此前同轮通过[对峙](../../Tools/unreal/validate_lab_duel.py) 101 项、[连打](../../Tools/unreal/validate_lab_rhythm.py) 49 项、[接触](../../Tools/unreal/validate_lab_contact.py) 60 项、[压力](../../Tools/unreal/validate_lab_defence.py) 50 项、[训练套路](../../Tools/unreal/validate_lab_chains.py) 341 项、[格斗](../../Tools/unreal/validate_lab_fight.py) 484 项。
- 仍有原有的 `RegionLoopDirector.cs:812` CS8604 警告及每次启动时两条 `LogAutomationTest: Error: Condition failed`。未验证真人物理键鼠手感、打包、macOS 和原双房间全流程。

## 2026-12-20 · 守卫红蓝蓄力与无来招文字练习

- 仅隔离工程 `Lvl_3C_Test`。按 H 隐藏或恢复来招文字。蓝光收肩聚光，看到蓝色即可按左键，按住格挡也可免伤。红光压低重心、拉回出招侧，白芯横芒与短爆鸣出现时新按格挡。没有调整无光节奏、守卫选招、连续命中后的防守与后退规则。详见[近战说明](../engineering/first-person-motion.md)。
- [烘焙脚本](../../Tools/unreal/build_lab_windups.py)检查 17 招各两种蓄力姿势，骨盆与四肢接入、接触的位置差均小于 1 cm。测试中蓝光刺拳与红光重拳从蓄力段开始至最低点，骨盆分别下降约 2.9 cm 和 10.8 cm。沿用原连招的命中姿势和收势。
- 60 FPS 下自脚本首次观测到光源起计，蓝光约 0.583 秒至峰、0.733 秒接触，红光约 0.733 秒至峰、0.883 秒接触。与配置的 0.75 和 0.90 秒相差约一帧。光源强度连续采样无回落。红光达峰与完美格挡提示同帧。隐藏来招文字后按峰值自动输入 F 可完美格挡，蓝光中途输入左键可破招并停掉充能音。验证音频组件正在播放，离屏运行未试听混音。
- 画面检查包括两种起手、蓄力和释放，及红色高踢。截图见本机 `Saved/LabWindupPIE/` 下的 `blue-*`、`red-*`、`heel-*` 和 `Saved/LabPunchPIE/windup-blue.png`。近身预警沿出招侧向画面内收，文字与临时提示分行。
- Windows UE 5.8.3 托管编译通过。带渲染离屏 PIE，受控站位和引擎输入，七组共 1,134 项检查通过，含重复步骤。60 FPS [蓄力与无文字](../../Tools/unreal/validate_lab_windups.py) 20 项、[默认对峙](../../Tools/unreal/validate_lab_duel.py) 101 项。40 FPS [格斗](../../Tools/unreal/validate_lab_fight.py) 484 项、[红蓝光](../../Tools/unreal/validate_lab_punches.py) 78 项、[防守压力](../../Tools/unreal/validate_lab_defence.py) 50 项、[接触](../../Tools/unreal/validate_lab_contact.py) 60 项、[连招](../../Tools/unreal/validate_lab_chains.py) 341 项。默认对峙和格斗在末次调低起手亮度前完成，最后调整文字位置后重跑了蓄力与红蓝光两组。
- 仍有原有 CS8604 编译警告及每次启动时两条 `LogAutomationTest: Error: Condition failed`。未验证真人键鼠反应、打包、macOS 和原双房间全流程。未改地图和共享资产。

## 2026-12-20 · 正面两次命中后持续防守，停手后撤步

- 仅隔离工程 `Lvl_3C_Test` 的自动守卫。此条取代下方旧版接招还击的记录。第二次普通正面命中仍有伤害，之后守卫持续挡住追打，停手约 0.90 秒撤防并尝试拉开距离。详见[近战说明](../engineering/first-person-motion.md)。
- 在 112 cm 处正面起手，刀每隔 0.14、0.475、0.57、0.82 秒点按，拳每隔 0.14、0.34、0.57、0.82 秒点按。每轮持续 4.5 秒，八轮均仅前两击扣血。守卫分别剩 68 和 76 点生命，玩家始终满血。撤防时立刻原地再打，八次均挥空，测得间距 154.0–156.7 cm。另测玩家挥空后不防守，守卫上步命中，玩家剩 80 点。
- 追击测试用受控站位模拟跟步，趁守卫撤防后起手时挥刀，打断成功，守卫从 68 降至 52 点。绕背也可命中。初测将测试闸门放进守卫的碰撞范围，无法观察到侧移。改按闸门实测半宽摆放，墙面距守卫中心 50 cm，守卫撤防后横移 46 cm 并重新出拳。墙角若封住各方向，就无法靠撤步拉开距离。
- 同场先后完美格挡快刺拳、上挑拳和勾拳，随后引出蓝光并打断，剩 1 点可处决。跟到近处时第二次回击换成反背拳接肘击，挡下两击后引出红光。接招截图见本机 `Saved/LabContactPIE/brace.png` 与 `caught.png`。
- Windows UE 5.8.3 托管编译通过。带渲染离屏 PIE，受控站位和引擎输入，共 336 项检查通过，含重复过程检查。60 FPS [节奏与变招](../../Tools/unreal/validate_lab_rhythm.py) 52 项、[默认对峙](../../Tools/unreal/validate_lab_duel.py) 101 项。40 FPS [接触判定](../../Tools/unreal/validate_lab_contact.py) 60 项、[防守压力](../../Tools/unreal/validate_lab_defence.py) 50 项、[血量与处决](../../Tools/unreal/validate_lab_vitality.py) 73 项。
- 仍有原有 CS8604 编译警告及各次启动的两条 `LogAutomationTest: Error: Condition failed`。未验证真人键鼠手感、全封闭墙角、打包、macOS 和双房间全流程。未改地图、共享蓝图或动画资产。

## 2026-12-20 · 守卫应对连续攻击与蓝光间隔

- 限隔离工程 `Lvl_3C_Test` 的自动守卫。复用接招、架防和现有连段。正面连击遇到盾牌会回弹，无法重置首记还击。守卫按距离和上次还击换招。蓝光至少隔三记到达判定帧的无光攻击，接招还击的第一记保持无光。规则、计时与复位见[近战说明](../engineering/first-person-motion.md)。
- 改前在 112 cm 正面起步，脚本重复发送鼠标左键按下和松开。刀间隔 0.14、0.475、0.57 秒，拳间隔 0.14、0.34、0.57 秒。六次都能在玩家满血时将守卫打到 1 点。改后沿用相同站位与节奏，六次均在接住第二击后还手，玩家剩 80 点，持刀时守卫剩 84 点，空手时剩 88 点。另测 0.82 秒间隔，第二击可造成伤害，第三次有效命中前守卫已还手。
- 同一场交锋中先后弹开快刺拳、上挑拳与勾拳，再故意挥空，引出蓝光并用左键打断。贴近到 98 cm 时第二次还击改为反背拳接肘击，两击都被挡下后虚晃接红光。
- Windows UE 5.8.3 带渲染离屏 PIE，受控站位及引擎输入，共 576 项通过，含重复过程检查。60 FPS [节奏与变招](../../Tools/unreal/validate_lab_rhythm.py) 31 项、[默认对峙](../../Tools/unreal/validate_lab_duel.py) 97 项。40 FPS [接触判定](../../Tools/unreal/validate_lab_contact.py) 57 项、[连招](../../Tools/unreal/validate_lab_chains.py) 341 项、[防守压力](../../Tools/unreal/validate_lab_defence.py) 50 项。最后为还击段数加动画长度上限后重跑节奏与变招。
- 托管编译通过。保留原有 CS8604 警告和每次编辑器启动的两条 `LogAutomationTest: Error: Condition failed`。未验证真人体验、打包、macOS 或双房间全流程。未修改地图、共享蓝图或动画资产。

## 2026-12-20 · 防守压力触发红光与剩 1 点直接处决

- 仅隔离工程 `Lvl_3C_Test`。自动守卫面对持续防守，实际被挡两击后收势、虚晃，再接红光重拳。无光和蓝光普通格挡共用压力，完美格挡不增加。压力在红光判定帧减 2，不随预警提前扣除。具体范围和复位见[近战说明](../engineering/first-person-motion.md)。
- [默认对峙](../../Tools/unreal/validate_lab_duel.py)中，持续举臂的两次测试均在第二次有效格挡后才出现虚招。固定训练连段另测混挡与减压。一次蓝光接两次无光，格挡退距约为 1.2、3.8、6.4 cm。随后让红光挥空、完美格挡、被破防，下一次普通格挡分别退约 3.8、3.6、1.6 cm。破防时还会因放下手臂而自然减压，玩家剩 70 点生命。
- [血量与处决](../../Tools/unreal/validate_lab_vitality.py)使用实际攻击削血。持刀和空手打到 4 点时 E 无效，1 点时重新按 E 可处决。提前按住、超距和隔墙都不能触发。最初从 210 cm 处点按，松键后提示重现，原检查没有排除守卫在按键期间追近。改在守卫已出拳时点按，松键后实测仍相距 260 cm。截图 `Saved/LabVitalityPIE/direct-blade.png` 和 `direct-fists.png` 可见 1 点时处决及来招同时提示。仰摔后保留翻身拔芯，起身结束后重新允许直接处决。
- Windows UE 5.8.3 带渲染离屏 PIE，使用受控站位及引擎输入事件。共 1,142 项通过，含重复过程检查。60 FPS 默认对峙 97 项。40 FPS 血量与处决 73 项、[格斗与处决](../../Tools/unreal/validate_lab_fight.py) 484 项、[防守与破防](../../Tools/unreal/validate_lab_defence.py) 50 项、[守卫与核心](../../Tools/unreal/validate_lab_sentry.py) 97 项、[连招](../../Tools/unreal/validate_lab_chains.py) 341 项。
- 托管编译及编辑器热重载成功。仍有原有 CS8604 警告，每次启动仍有两条 `LogAutomationTest: Error: Condition failed`。未验证真人手感、打包、macOS 及双房间完整流程。无地图或蓝图改动。

## 2026-12-20 · 蓝光攻防、红光破防与受伤方向

- 仅 `Lvl_3C_Test`。蓝光取消方框，在近战范围面向守卫新按左键打断，或持续格挡免伤。红光保留完美格挡，失手扣 30、击退、破防约 0.52 秒。受伤时红边、血点及方向箭头先后淡出，30 HP 及以下保留低血脉动。规则及清理见[近战说明](../engineering/first-person-motion.md)。下方蓝框瞄准规则为历史记录。
- Windows UE 5.8.3 带渲染离屏 PIE 共 612 项通过，含重复过程检查。40 FPS 下[攻防预警](../../Tools/unreal/validate_lab_punches.py) 78 项、[距离与抢攻](../../Tools/unreal/validate_lab_contact.py) 55 项、[连招](../../Tools/unreal/validate_lab_chains.py) 341 项、[压力与受伤](../../Tools/unreal/validate_lab_defence.py) 41 项。60 FPS 下[默认对峙](../../Tools/unreal/validate_lab_duel.py) 97 项。各组分步执行，调整背后箭头与文字间距后重跑压力与受伤。
- 蓝光偏转约 27° 仍可主动打断，转身或被墙隔开无效。空手按住右键接连挡蓝光两次，血量 100，退后约 1.2、3.8 cm。提前架防吃到红光重拳，在平地测得后退约 52 cm，约 0.525 秒后恢复移动。侧后方受伤用受控站位及一次测试伤害准备低血条件。截图核对右侧、转身后、淡出、重试及成功格挡。实机预览 `Saved/LabInjuryShow/Offair-Injury.gif` 为固定招式、脚本输入和受控转向，未录音。
- 托管构建和热重载成功，仍有原有 CS8604 警告和编辑器启动时两条 `LogAutomationTest: Error: Condition failed`。未验证真人操作手感、音效听感、打包、macOS 或双房间完整流程。无地图或蓝图改动。

## 2026-12-20 · 无光弹开、蓝框破招与红光完美格挡

- 仅 `Lvl_3C_Test`。无光按住格挡可免伤，临近接触新按可弹开。蓝框瞄准后点左键破招，红光只认最后 0.16 秒的新格挡，进入慢动作后要另按左键。守卫在破招或反击命中前已经剩 25 点或更低，才可再按 E。潜行暗杀与背部核心仍可直接停机。按键及重置见[近战说明](../engineering/first-person-motion.md)。
- [压力与关节](../../Tools/unreal/validate_lab_defence.py) 36 项。连续格挡三次，玩家胶囊后退约 1.2、3.8、6.4 cm，侧倾约 4.15°、4.65°、5.15°，手腕受压幅度增加。第四、第五次均后退 9 cm，侧倾约 5.64°。第三次后短暂松手再弹开下一拳，此后再挡约退 3.5 cm。脱离后放下手臂 2.5 秒再挡约退 1.2 cm。测量来自受控站位、角色位置、相机和手腕骨骼，不读取隐藏压力值。
- 录像检查发现高分辨率截图与游戏视口的坐标不同，显示改用当前画布投影。开发期测试还发现临近接触时肩关节一帧内移出准心，已增加上一帧瞄准点的重投影。覆盖约 0.60 秒后才按下的蓝框攻击、转开、遮挡、肩胸腹膝破招、膝盖画外回退至胸部、低血后新按 E、重试清理。瞄准由测试脚本控制相机，输入走引擎按键事件。遮挡使用 PIE 内临时移位的门，随后复原。
- Windows UE 5.8.3 带渲染离屏 PIE，本轮 9 组共 1,297 项通过，含重复过程检查。60 FPS [默认对峙](../../Tools/unreal/validate_lab_duel.py) 97 项。其余使用 40 FPS，除压力测试外有[守卫和核心](../../Tools/unreal/validate_lab_sentry.py) 97 项、[攻防预警](../../Tools/unreal/validate_lab_punches.py) 77 项、[连招](../../Tools/unreal/validate_lab_chains.py) 341 项、[时机与距离](../../Tools/unreal/validate_lab_contact.py) 55 项、[血量与处决](../../Tools/unreal/validate_lab_vitality.py) 45 项、[拔芯](../../Tools/unreal/validate_lab_pin.py) 65 项、[近战流程](../../Tools/unreal/validate_lab_fight.py) 484 项。不同组在本轮分步执行，临界点击修复后重跑压力与攻防预警。
- 锁定 SDK 托管构建和编辑器热重载成功。仍有既有 CS8604 及启动时两条 `LogAutomationTest: Error: Condition failed`。本机 `Saved/LabDefenceShow/Offair-Defence.gif` 是三段指定招式的无声预览，录制于临界点击修正前。未验证真人键鼠手感、听感、手柄、打包、macOS 或本体双房间。没有修改本体、二进制地图、蓝图或插件。下方早期规则仅作历史记录。

## 2026-12-20 · 3C 近战打断、接刀与头顶血条

- 仅沙盒 `Lvl_3C_Test`。无光、红光可以提前用普通拳刀打断，最后 0.16 秒可能换血。蓝光保留出招，普通拳刀仍能削血。守卫挡住正面追击会让攻击手回弹，再尝试蓝光还击。血条与盾牌跟随守卫。背后 F 暗杀、核心一击停机和正面低血反击再按 E 的条件保留。规则与重置见[近战说明](../engineering/first-person-motion.md)。
- [接触测试](../../Tools/unreal/validate_lab_contact.py) 55 项通过。第一人称空手备战时双腕比主动格挡低约 7.6 cm，离开后放下。固定 161 和 200 cm 起手，守卫进至约 112 cm 才命中，提前后撤都能避开。拳刀各测提前命中、晚出手、蓝光换血。正面连砍被接住后守卫剩 84 点，绕背第二刀命中后剩 68 点。守卫失去视线会走向最后所见位置，背后测试为该步留出了距离。
- Windows UE 5.8.3 带渲染离屏 PIE。60 FPS [默认 AI](../../Tools/unreal/validate_lab_duel.py) 101 项。40 FPS 除接触测试外，[连招](../../Tools/unreal/validate_lab_chains.py) 341 项、[守卫与核心](../../Tools/unreal/validate_lab_sentry.py) 97 项、[预警与破防](../../Tools/unreal/validate_lab_punches.py) 70 项、[低血反击](../../Tools/unreal/validate_lab_vitality.py) 45 项、[跪姿拔芯](../../Tools/unreal/validate_lab_pin.py) 65 项、[格斗与处决](../../Tools/unreal/validate_lab_fight.py) 486 项。八组共 1,260 项通过，含重复过程检查。低血测试改用可打断的无光训练招削血，再切蓝光反击。巡逻背射一次未通过，改为等待新一轮到站并在开镜后重新瞄准移动核心，保留真实开火、耗弹和停机判定。
- 本机 `Saved/LabContactShow/Offair-Contact.gif` 是 UE 输入事件、固定站位的无声实机预览，前两段用默认 AI，最后一段指定踏步重拳。锁定 SDK 托管构建和编辑器最终热重载成功。仍有既有 CS8604 警告及启动时两条 `LogAutomationTest: Error: Condition failed`。未验证真人键鼠手感、音效听感、手柄、打包、macOS 或双房间全流程。未改本体仓库、地图、蓝图、骨架或插件。以下为历史记录。

## 2026-12-20 · 3C 守卫血条与低血处决

- 只调整沙盒 `Lvl_3C_Test` 的守卫。维持背后蹲伏暗杀和枪、飞刀命中核心的一击停机。正面近战先把 100 点血量削到 25 或以下，再反击命中，3.2 秒内对准新按 E 处决。数值供试玩调整。无光防住即可，蓝光在最后 0.16 秒新按，红光提前架防至少 0.18 秒后在最后 0.16 秒松开。详见[操作与伤害](../engineering/first-person-motion.md)。
- [血量专项](../../Tools/unreal/validate_lab_vitality.py)使用训练组合和实际 UE 输入事件，不直接写血量。45 项通过，包括 36 点反击至 10 点仍不能处决、下次反击可处决、提前按住 E 无效、普通近战最低 1 点、错失窗口、刀与上勾拳处决、重生、死亡清理。交锋中顶部血条显示刻线与掉血尾迹，低血和已可处决分别显示 `LAND A COUNTER` 与 `EXPOSED`。
- Windows UE 5.8.3 带渲染离屏 PIE。另有 40 FPS [守卫与核心](../../Tools/unreal/validate_lab_sentry.py) 97 项、[红蓝预警与伤害](../../Tools/unreal/validate_lab_punches.py) 70 项、[跪姿拔芯](../../Tools/unreal/validate_lab_pin.py) 65 项、[连招](../../Tools/unreal/validate_lab_chains.py) 340 项、[格斗与处决](../../Tools/unreal/validate_lab_fight.py) 487 项以及 60 FPS [默认 AI](../../Tools/unreal/validate_lab_duel.py) 99 项通过。格斗与处决在最后一次 HUD 调整前验证。七组共 1,203 项，含重复的过程检查。
- 已修复空手双键重叠时松开单键误判卸力、预警线条与辉光坐标不一致。实机录制无光格挡、红光卸力反击从 100 降到 66、蓝光低血反击后新按 E。使用固定站位和训练组合，预览在本机 `Saved/LabVitalityShow`。守卫专项改为限时检查失去头部后实际接近及攻击，允许先试探。目标销毁检查改查场内原对象路径，避免再次传递已被回收的 UE 对象。
- 首次编译报告 CS9248，已将只读属性声明移到导演的 UClass 声明处。锁定 SDK 托管构建和已打开编辑器的 C# 热重载成功。仍有已有的 CS8604 警告及每轮启动时两条 `LogAutomationTest: Error: Condition failed`。未验证真人键鼠手感、声音听感、手柄、打包、macOS 或双房间全流程。未改地图、蓝图、插件或本体仓库。以下各节为此前版本记录。

## 2026-12-20 · 3C 测试场格挡与守卫决策

- 在隔离副本的 `Lvl_3C_Test` 中，Shift 只负责正前方奔跑，移除了闪避位移、手势、速度线、冷却及反击入口。持刀按 F，刀离手后也可用右键。蓝光和红光都能在接触前最后 0.16 秒完美格挡。提前举臂能挡住蓝光和普通招，红光会损失 8 点生命并眩晕 0.35 秒。普通招不触发慢动作。详见[操作和伤害表](../engineering/first-person-motion.md)。
- 用 UE 读取现有地图，导演启用了 MotionLab，训练编号和三项权重全为零。单个守卫按视线、距离、已显现的玩家动作选招。首次接敌先对峙，近身可抬臂挡住连续挥砍或刺拳，随后还手。持续架防会招来虚招和重击，守卫会抓住换弹和挥空的机会。失去视线或玩家离开岗哨半径时搜索后回巡。保留固定训练编号供逐招测试。没有写入地图、蓝图、共享骨架或双房间本体。
- 新增[步法与防御烘焙脚本](../../Tools/unreal/build_lab_duel.py)及 8 个沙盒动画。每段一秒，逐帧采样时最低脚部骨点约 0.75 cm，检查的四肢关节最大相邻帧转角约 8.4°。固定 40 和 60 FPS 带渲染离屏 PIE 的[自动决策](../../Tools/unreal/validate_lab_duel.py)各通过 97 项。覆盖试探后撤、贴墙重新出招、虚招不产生伤害、追击换弹、截住二次挥砍和刺拳、反击、视线中断、离岗及重置。
- 同轮 40 FPS [巡逻](../../Tools/unreal/validate_lab_patrol.py) 48 项、[连招](../../Tools/unreal/validate_lab_chains.py) 340 项、[红蓝预警与伤害](../../Tools/unreal/validate_lab_punches.py) 63 项、[格斗和处决](../../Tools/unreal/validate_lab_fight.py) 407 项、[奔跑](../../Tools/unreal/validate_lab_sprint.py) 38 项、[双手装备](../../Tools/unreal/validate_lab_abilities.py) 68 项和[世界模型](../../Tools/unreal/validate_lab_world.py) 35 项通过。世界模型首次测量时守卫已贴近，五个骨点同时偏移约 32–35 cm。隐藏守卫会中断近战动作，最终只在该测试实例把守卫移出场地，新增玩家位置和生命检查，保留原有骨骼误差上限。未覆盖交战中接入监控时的位移。
- Windows UE 5.8.3 托管构建成功，仍有 `RegionLoopDirector.cs` 第 811 行既有 CS8604 警告和每轮启动时两条 `LogAutomationTest` 条件报错。使用 UE 输入事件和受控站位，未验证真人键鼠、手柄、打包、macOS 或原双房间全流程。未做群体包围或跨楼层寻路。
- 首次预览脚本要求近距离还击必须单独显示一帧 `Reply`。贴身时可在同一帧直接出招，改查实际蓝光还击和完美格挡。复看还发现正对踏步重拳时会误报需要转向，已将该提示改为按实际视向判断。修正提示后复录两段交锋并核查预警画面。预览、报告和日志保存在本机 Saved 下，不随提交分发。

## 2026-12-20 · 守卫出招预警与连招混合

- 仅在沙盒 `Lvl_3C_Test` 的守卫运行。原有九招和八个新编动作混成 [17 组训练套路](../engineering/first-person-motion.md)。一号起手有两版。仅新增沙盒动画序列，不写地图、蓝图或共享骨架。打空、脱离、反击、死亡和重试沿用原有中断与重置规则。
- 初次烘焙的段长在 UE 压缩时落到半帧，离屏命令进程退出。改用每段恰好 60 帧的时间轴重新烘焙，修正踢腿护手翻转。UE 从磁盘复读 18 个序列，覆盖 49 次出招及 31 处衔接，按连招实际播放段采样，足部骨点最低约 0.46 cm。横勾拳在首次运行时晚于判定一帧，现提前一帧提交接触姿势，上限 30 毫秒。
- Windows 托管构建成功，保留 `RegionLoopDirector.cs` 第 810 行既有 CS8604。带渲染的离屏 [连招测试](../../Tools/unreal/validate_lab_chains.py) 在 40、60 FPS 各通过 339 项，覆盖亮光早于蓄力、出招关节位置、接招间隔、普通防御、完美格挡、闪避、遮挡与重试。两档帧率各测 29 次续招，上一击接触至下一次预警间隔合计落在 0.133–0.184 秒。40 FPS 巡逻 48 项、预警 86 项通过。
- [格斗回归](../../Tools/unreal/validate_lab_fight.py) 首次在第二次预警出现时测得上一击格挡回弹仍有 −0.1°。新预警与旧格挡有重叠，改为同时检查预警出现时仍在格挡，以及预警后 0.17 秒、第二次发力前镜头已回正。复测读数为 0°，全套 405 项通过。各轮保留两条既有 `LogAutomationTest` 启动条件报错。
- 临时录制 10、11、12 号组合，先蓝后红，玩家持续按 F。第一人称含界面录制 3 项通过，隐藏界面录制和按相同播放位置采样的侧视回放共 6 项通过。侧视用于观察骨骼衔接。预览不随工程提交。检查使用引擎输入、固定站位与受控招式，未验证真人键鼠手感、打包版、macOS 或原双房间全流程。

## 2026-12-19 · 守卫太极动捕

- 沙盒 `Lvl_3C_Test` 使用[守卫组合表及动捕来源](../engineering/first-person-motion.md)。仅守卫四段手法、支撑脚校正后的高踢、选招和预警反馈改变，不写地图和共享骨架。启动后直接进入近战，默认第一套从 7–9 选择。训练编号只改测试实例。
- Windows 托管构建成功，保留 `RegionLoopDirector.cs` 第 810 行既有 CS8604 警告。两帧率的有渲染离屏 [连招 PIE](../../Tools/unreal/validate_lab_chains.py) 各通过 134 项（40、60 FPS）。检查默认起手、手脚挂点、实机手腕位置、双掌仅一次破防、左闪避开红色鞭拳、蓝光挑拳反击、打断、掩体、死亡及重试。五段新动画逐帧共 305 帧，脚部采样骨骼最低约 0.27 cm，太极四段相邻帧最大肢体转角约 21.7°。
- 40 FPS 无渲染 PIE 巡逻 48 项、预警 86 项通过。无渲染格斗在处决肩部位移断言失败。带渲染时肩部位移约 18.7 cm，两次均过 7 cm 阈值。第一次带渲染格斗在连续打空后等下一次出拳超时，同配置复跑 406 项全部通过，未证实超时根因。各轮启动有既有两条 `LogAutomationTest` 条件报错。
- 测试用引擎输入命令、固定站位和受控出招。切换侧视镜头的临时录制未能保持格挡，不能当作第一人称验收。后续在本体视角下录制受控蓝光、持续按 F 的组合 7 和 8，并分开采样四段独立资产，临时预览检查 8 项通过。未验证真人键鼠手感、打包版、macOS 或原双房间完整流程。

## 2026-12-19 · 守卫连招与交击反馈

- 隔离测试场 `Lvl_3C_Test`，仅改守卫攻击、反馈与测试。Windows UE 5.8 离屏 PIE，固定 40 和 60 FPS 的连招各通过 75 项，40 FPS 巡逻 48 项、出拳 86 项、格斗 405 项通过。脚本控制站位和输入，不代表真人对打或音量验收。
- 守卫五条动画共检查 305 帧。高踢收势时支撑脚尖最低可低于地面约 3.7 cm，需继续调足部接触。未验证 macOS、打包版及原双房间全流程。

## 2026-12-19 · 守卫出拳预警与反击

- 只改独立沙盒的 [3C 近战](../engineering/first-person-motion.md#近战槽的持刀和拳击动作)。默认每拳独立抽取，无光、蓝光、红光权重为 2∶1∶1。普通拳格挡免伤且无反击，蓝光对应完美格挡，红光对应完美闪避。满血 100，硬挡红拳后剩 92 并眩晕 0.35 秒，直接挨红拳后剩 70。
- Windows UE 5.8.3 托管构建和热重载成功。[出拳专项](../../Tools/unreal/validate_lab_punches.py)固定 40 和 60 fps 离屏 PIE 各 86/86。用受控站位和单色权重逐项验证，不统计随机分布。覆盖左右手预警挂点、第二拳换色、无光及蓝光闪避不触发反击、破防、眩晕结束、死亡重置、W 组合键、提前离开、遮挡、转身、超时和目标失效。检查了拳头光效、破防血条和闪避反击截图。修复 60 fps 下侧闪回身的自动转向被当作鼠标脱离的问题后，左、右、后闪都能接上勾拳或持刀反击。
- 固定 40 fps [格斗回归](../../Tools/unreal/validate_lab_fight.py) 406/406，闪避回归（历史脚本 `validate_lab_dash.py`） 141/141。前者在 PIE 中固定蓝光，按本机水平灵敏度换算大幅转身输入，保留 55° 门槛，实测约 66°。两套回归在最后一次红光回身修正前执行，修正后重跑出拳专项。未改玩家灵敏度、二进制地图或共享资产。
- 使用引擎键鼠事件，未验实体键鼠、手柄、打包、macOS 或双房间全流程。既有 CS8604 警告和启动时两条 `LogAutomationTest` 条件错误仍在。

## 2026-12-19 · 按住 W 禁止发动闪避

- [起步闪避](../engineering/first-person-motion.md#起步闪避)以 W 键本身为准，取代下方允许斜前闪避的规则。正前方仍可奔跑，斜前方保持步行。W 与 S 对消也会取消本次 Shift 的闪避机会。此限制只管起步，不中断已经发动的闪避。
- Windows UE 5.8.3 托管构建通过。闪避专项（历史脚本 `validate_lab_dash.py`）固定 40 和 60 fps 离屏 PIE 各 141/141，覆盖 W、WA、WD、WS、WSA、WSD、WAD、WSAD，检查松开 W 不补闪、重新按 Shift 可用和其余五方向正常闪避。使用引擎键盘事件及受控站位，未测物理键盘、手柄、打包、macOS 或双房间流程。既有 CS8604 警告和启动时两条 `LogAutomationTest` 条件错误仍在。

## 2026-12-19 · 正前直跑、单手侧闪与速度线

- 本轮替换下方的正前闪避和双手侧甩，限沙盒 `Lvl_3C_Test`。按住 W + Shift 直接加速奔跑，正前输入不消耗闪避冷却。其余七个方向点按或长按 Shift 都只闪一次。左闪只用左手，右闪只用右手，斜向按左右分，后闪保留双臂交叉。速度线只在闪避位移时绘制，详见[起步闪避](../engineering/first-person-motion.md#起步闪避)。
- Windows UE 5.8.3 托管编译通过。固定 40 和 60 fps 离屏 PIE 闪避专项（历史脚本 `validate_lab_dash.py`）各 146/146。正前跑动达到 740 cm/s，持刀与摩擦参数正常。按住 Shift 转向无误闪，松开再按可立即侧闪。保留冷却、镜头滞后、墙体阻挡、格挡和重置检查。复核了速度线和单手动作截图，见本机 `Saved/LabDashPIE/` 下的 `blade-left.png`、`blade-right.png` 和 `blade-S.png`。
- [影子与监控](../../Tools/unreal/validate_lab_world.py)实时限帧 40 fps 34/34，检查左闪时世界模型收低右手，以及正前方起跑保留武器。[完整 3C 回归](../../Tools/unreal/validate_motion_lab.py)固定 40 fps 273/273。使用受控站位和引擎键鼠事件，未实测物理键鼠、手柄、macOS、打包或双房间通关。既有编译警告 CS8604 和启动期两条 `LogAutomationTest` 条件错误仍在。

## 2026-12-19 · 双手闪避和手持物显隐

- 本轮替换上一版闪避保留握姿的表现，限沙盒 `Lvl_3C_Test`。前闪左掌前推，后闪双臂交叉，侧向和斜向双手反甩。0.24 秒位移结束后，手臂继续收势到约 0.40 秒。可用的攻击、格挡和其他用手动作优先，详见[起步闪避](../engineering/first-person-motion.md#起步闪避)。
- Windows UE 5.8.3 托管构建成功。闪避专项（历史脚本 `validate_lab_dash.py`）固定 40 和 60 fps 各 142/142。检查八向位移、镜头回正、持刀和空手手势、双视图显隐、收势恢复握刀、F 中途格挡、死亡、重开和设置。40 fps 后闪采样左腕在右腕上方 8.1 cm，两腕各越过中线 8.8 cm。截图保存在本机 `Saved/LabDashPIE/`。
- [能力与双手](../../Tools/unreal/validate_lab_abilities.py)固定 40 fps 和实时限帧 40 fps 各 68/68。双持闪避使用起跑道作为站位，分别检查携带摄像头与飞刀、摄像头与 HUSH 的可见性、弹药、持刀状态和五指接触。最初在设备区采到步行，换用起跑道后确认两次都进入闪避。实时检查曾在截图后仍读到轮盘锁定，改为与武器轮盘相同，截图完成后等待 0.10 秒再松开 Tab，避免截图耗时影响连续两帧的松键采样。保留松键后的原检查时间和断言。[影子与监控](../../Tools/unreal/validate_lab_world.py)实时限帧 40 fps 33/33。
- [完整 3C 回归](../../Tools/unreal/validate_motion_lab.py)固定 40 fps 273/273。以上均为受控站位及引擎键鼠事件，未实测物理键鼠、手柄、macOS、打包或双房间通关。既有 CS8604 警告和启动期两条 `LogAutomationTest` 条件错误仍在。

## 2026-12-19 · 反向镜头滞后、闪避冷却与正前方奔跑

- 本轮覆盖下方初版的八向接跑规则。沙盒 `Lvl_3C_Test` 仍能八向闪避，只有持续按住 W + Shift 并保持正前方输入才能奔跑。两次闪避起步至少间隔 1 秒，速度读数下方显示恢复进度。详见[起步闪避](../engineering/first-person-motion.md#起步闪避)。
- Windows UE 5.8.3 托管构建成功。固定 40 和 60 fps 离屏 PIE 闪避专项（历史脚本 `validate_lab_dash.py`） 各 118/118。每个方向均检查视角相对位移和回正，轻按闪避的八向距离分别为 225.28 和 223.25 cm。起步约 0.1 秒时，镜头沿位移反向落后约 14–15 cm，控制朝向不变。检查了前伸、后收、侧向和斜后甩手的腕部位置、双手高低差、持刀和空手画面。
- 正向长按达到 740 cm/s，其余方向回到 420 cm/s。验证了正向跑动中转向与恢复、冷却中反复按键和按住跨过冷却、侧闪后蹲伏、贴墙阻挡、重开、死亡和设置界面。冷却期间的按键不会在结束时补闪，重开和死亡清除冷却。
- 固定 40 fps [完整 3C 回归](../../Tools/unreal/validate_motion_lab.py) 273/273。[影子与监控](../../Tools/unreal/validate_lab_world.py) 33/33。翻越按游戏时间采样，攀爬时在右手贴墙完成后检查双手，原贴合标准不变。测试采用受控位置与引擎键鼠事件，未实测物理键鼠、手柄、双房间通关、打包或 macOS。仍有既有 CS8604 警告与编辑器启动期两条 `LogAutomationTest` 条件错误。完整回归启动时另记录到引擎 DataflowNodes 模块 `FDataflowToolNodeSnapshot::Date` 未正确初始化，未改引擎。

## 2026-12-19 · 测试场修复与 Shift 起步闪避

- 使用 UE 在当前沙盒 `Lvl_3C_Test` 补回带阻挡碰撞的 `Lab_Hall_Deck`，开启导演的 `MotionLab`，还原继电器、信号钥匙、飞刀、手枪解锁、弹药、无人机和攀越障碍七组引用。沿用原有场景和 [测试场生成脚本](../../Tools/unreal/build_motion_lab.py) 的配置。只修复此地图，未重建关卡或更换双房间默认地图。
- Windows UE 5.8.3 托管构建成功。从磁盘重新加载后，闪避专项（历史脚本 `validate_lab_dash.py`） 在固定 40 和 60 fps 分别通过 67/67 项。原地按住 Shift 再给方向、轻按松开、斜向、侧移及后退接跑、侧滑、转头、贴墙、蹲伏、跳跃、死亡、重开和设置中断均已检查。平地轻按的八向位移在每档帧率内一致，分别为 225.28 cm 和 223.25 cm。检查了空手前探、后撤、侧闪以及持刀左右闪避的截图，见本机 `Saved/LabDashPIE/`。
- 以 40 fps 上限和正常游戏时钟运行[完整 3C](../../Tools/unreal/validate_motion_lab.py) 273/273 项。两次起步的位移会碰到原跑道跳跃栏，连续起跑与滑行的测试改在相邻净空直道执行，保留原判定。[影子与监控](../../Tools/unreal/validate_lab_world.py) 33/33 项。前闪采样时，世界模型左腕和第一人称左腕的世界坐标差为 0.00 cm。高分辨率截图曾引入 0.4 秒长帧，格挡与挥刀改为在截图结束后单独计时。
- 采用受控站位与引擎键鼠事件，未实测实体键鼠、手柄、双房间通关、打包或 macOS。仍有既有 CS8604 警告和编辑器启动时两条 `LogAutomationTest` 条件错误。

## 2026-12-18 · 3C 人形守卫巡逻与发现

- 只在独立沙盒 `Lvl_3C_Test` 的人形守卫生效。沿测试场左侧通道往返，发现条充满后追击。玩家绕开视线后，守卫调查最后所见位置、左右搜索，再返回巡逻路线。现有五台无人机、原工程和地图文件不变。规则和本轮调参见[巡逻与感知](../../Script/OFFAIR/MotionLabPatrol.cs)。
- Windows UE 5.8.3 托管构建通过。40 fps 离屏 PIE [巡逻](../../Tools/unreal/validate_lab_patrol.py) 48/48，覆盖往返、视野内外、身后、距离、蹲姿、闸门遮挡、失去视野、搜索与回线、搜索时再发现、巡逻中暗杀、出拳条件、重开、死亡和重生。正前方暴露 0.35 秒后，8.6 m 站立约 17%，2.9 m 站立约 51%，2.9 m 蹲姿约 26%。截图保存在 `Saved/LabPatrolPIE/`，包括巡逻、警觉、追击、搜索与遮挡。
- [守卫](../../Tools/unreal/validate_lab_sentry.py) 97/97，[格斗](../../Tools/unreal/validate_lab_fight.py) 405/405，[眩晕处决](../../Tools/unreal/validate_lab_pin.py) 40/40，[搬运](../../Tools/unreal/validate_lab_carry.py) 100/100。旧测试改为重开后采集起始点，射击背部等到巡逻停步，近战按固定对练起点或守卫当前位置测量。正面连射在受击停顿内完成，避免低头奔跑时头部挡住胸口。格斗大幅转向输入沿用本机 65% 水平灵敏度换算，未改玩家设置。
- 受控站位与引擎输入，未覆盖实体键鼠自然通关、复杂地形寻路、双房间、打包和 macOS。仍有既有 CS8604 警告和编辑器启动期两条 `LogAutomationTest` 条件错误。

## 2026-12-18 · 眩晕压跪拔芯与便携镜头瞄准

- 仅在独立沙盒 `Lvl_3C_Test` 测试。普通眩晕后正面 E 抓左肩转身，背面 E 控双肩压跪，两种起手都接三次拔芯动作。前两次受阻，第三次拆除。Backspace 改为松开后才接收下一次重置。旧记录里背对便携摄像头也能接入的规则已取消。
- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [站立眩晕处决](../../Tools/unreal/validate_lab_pin.py) 40/40，正面用刺拳触发硬直后按 E，另一组用刀击触发硬直后将玩家移到背面按 E。两人相距 112 cm，机器人跪地时玩家视点约 168 cm。核心相对底座依次拉开约 10.5、14.6、44.8 cm，头两次复位。覆盖左右肩、双手握点、拔出前再按 E、丢弃、重开、死亡和目标销毁。截图在 `Saved/LabPinPIE/`。
- [便携镜头](../../Tools/unreal/validate_lab_pocket.py) 67/67，覆盖背对、准星偏离机身 3°、松键前移开、遮挡、超距、近距回收、固定镜头切换和目标丢失。[轮盘和双手](../../Tools/unreal/validate_lab_abilities.py) 60/60。[格斗](../../Tools/unreal/validate_lab_fight.py) 405/405，按本机 65% 水平灵敏度将大幅转向的测试输入从 115 换算为 115 / 0.65，转向约 66°。保留玩家设置和原断言。格斗回归后微调背面左肘，复跑处决和便携镜头专项。
- 使用引擎输入与受控站位，未做实体键鼠、逐顶点穿插、打包、macOS 和双房间回归。既有 CS8604 警告与启动期两条 `LogAutomationTest` 条件错误仍在。

## 2026-12-18 · 便携摄像头左手握姿

- 能力轮盘指向摄像头时预览握姿，松开 Tab 确认。单独调整手持模型和五指，未改飞行与贴附尺寸、投掷键位或右手攻击。
- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [能力和双手](../../Tools/unreal/validate_lab_abilities.py) 60/60，[摄像头](../../Tools/unreal/validate_lab_pocket.py) 64/64。实机截图见 `Saved/LabAbilityPIE/` 下的 `ability-equip.png`、`pocket-blade.png`、`grip-down.png`、`grip-up.png` 和 `pocket-hush.png`。
- 按末节骨轴估算指腹中心，测量它到圆形外壳轮廓的距离。轮盘预览、装备、俯视 68°、仰视 65°、挥刀、开枪、出拳、出手前和回收后的采样均为 0.633 至 0.831 cm，第一人称与全身骨架在记录精度内一致。数据只反映骨骼与外壳位置，未逐顶点检测蒙皮穿插。使用引擎输入和固定站位，未做实体键鼠、打包、macOS 或双房间回归。既有编译警告 CS8604 和启动期两条 `LogAutomationTest` 条件错误仍在。

## 2026-12-18 · 单台摄像头、能力轮盘与左右手

- 在 `Lvl_3C_Test` 拾取信号钥匙后按 Q 投出唯一一台摄像头。旧版重新投掷替换的行为已移除。29 米内短按 E 接入，Q 退出。回收须在 2.2 米内对准摄像头并长按 E 约 0.55 秒。长按 Tab 后右键在武器和能力页之间切换，能力页左侧手持摄像头，右侧收起。
- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [摄像头专项](../../Tools/unreal/validate_lab_pocket.py) 64/64，覆盖重复投掷、背对设备接入、超距拒绝、拾取优先、直接对准后短按、移开视线取消回收、近距回收后再投、镜头或支撑物失效、死亡和重开。闸门抬起后仅在测试实例中还原高度以复测近距回收。
- [能力和双手专项](../../Tools/unreal/validate_lab_abilities.py) 40 fps 50/50，覆盖右键点按和持续按住、切回武器页、保留两手原选择、换弹后恢复、手持摄像头时开枪、连续挥刀和右刺拳、骇入器旁出拳、左手投掷中右手开枪，以及部署后从轮盘重复选择。截图在 `Saved/LabAbilityPIE/` 和 `Saved/LabPocketPIE/recover.png`。
- [完整 3C](../../Tools/unreal/validate_motion_lab.py) 60 fps 273/273，[世界模型](../../Tools/unreal/validate_lab_world.py) 40 fps 32/32。使用引擎按键、鼠标输入和受控站位。未做实体键鼠、打包、macOS 或原双房间回归。既有 CS8604 警告和两条启动期 `LogAutomationTest` 条件错误仍在。

## 2026-12-18 · 便携摄像头与 E 接入

- 仅限独立测试场。拾取耳机和信号钥匙后按 Q 投掷。对准固定或便携镜头单按 E 接入，鼠标观察，Q 返回。一次部署一台，重新出手替换旧设备。便携镜头只观察，固定镜头仍需对准面板再按 E 开闸。未重存地图。
- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [便携摄像头专项](../../Tools/unreal/validate_lab_pocket.py) 50/50，覆盖墙面、地面、顶梁、升降闸门、固定镜头上的贴附，双镜头选择、遮挡、按住不重复投放、鼠标控制、目标或支撑物失效、死亡和飞行中重试。截图见 `Saved/LabPocketPIE/near.png` 和 `overhead.png`。
- [完整 3C](../../Tools/unreal/validate_motion_lab.py) 60 fps 273/273，[世界模型](../../Tools/unreal/validate_lab_world.py) 40 fps 32/32。首次以 40 fps 跑完整 3C 时跨栏高度单帧取样为 182 cm，低于断言的 188 cm。另跑 40 fps [跨栏和攀爬专项](../../Tools/unreal/validate_lab_ledge.py) 44/44。未改跨栏逻辑或放宽高度断言。
- 使用受控站位和引擎按键、鼠标输入。未做实体键鼠、打包、macOS 或原双房间回归。保留原有编译警告 CS8604 和引擎启动时的两条 `LogAutomationTest` 条件错误。

## 2026-12-18 · 双肩横扛守卫

- 仅限 3C 沙盒。按参考姿势将守卫横放肩背，左手握腕，右臂托腿。用[独立动画](../../Content/OFFAIR/MotionLab/AS_LabFiremanCarry.uasset)和[双臂定位](../../Script/OFFAIR/MotionLabCarry.cs)处理抬起、肩扛与放下。保留原动画、按键和复活规则，地图未修改。
- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [搬运专项](../../Tools/unreal/validate_lab_carry.py) 100/100，[世界模型](../../Tools/unreal/validate_lab_world.py) 32/32。连续转头 33 帧、步行 46 帧，另测蹲行、抬头、低头、再次抬起、手枪恢复、重试、死亡及目标失效。按第一人称渲染比例换算后，两套骨架在双肘、腕及中指根部的最大位置差小于 0.09 cm。稳定肩扛采样的腕部最大弯折约为左 12.9°、右 22.4°。
- 受控站位和引擎输入，测试中临时切换外部镜头检查承重姿势并恢复视角。截图见 `Saved/LabCarryPIE/` 下的 `carry-front.png`、`carry-wrist.png`、`carry-knee.png` 和 `look-down.png`。接触面按护甲形状近似，未逐帧检测所有穿插。未用实体键鼠、打包版或 macOS 复测。既有启动日志的两条 `LogAutomationTest` 条件错误和编译时的 CS8604 仍在。

## 2026-12-18 · 搬运时左手扶住守卫上臂

- 仅涉及 3C 沙盒。[托扶动作](../../Script/OFFAIR/MotionLabCarry.cs)改为在当帧搬运姿态完成后计算左手与上臂的接触。使用现有骨骼和动画。未改搬运按键、复活规则或地图。
- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [搬运专项](../../Tools/unreal/validate_lab_carry.py) 82/82，[世界模型](../../Tools/unreal/validate_lab_world.py) 32/32。连续转头 33 帧、步行 46 帧，另测平视、仰视、俯视、蹲姿、二次抬起和收起手枪。按第一人称渲染比例换算后，两套骨架在左手腕及中指根部的最大位置差约 0.112 cm。掌心中点到守卫上臂骨轴约 8.02 cm。截图见 `Saved/LabCarryPIE/shoulder-contact.png`。
- 采用受控站位与引擎输入，检查骨骼位置和画面。外壳按当前模型近似，未逐顶点检测穿插，未用实体键鼠或打包版本复测。启动前既有的两条 `LogAutomationTest` 条件错误和编译时 `RegionLoopDirector.cs` 的 CS8604 仍在。

## 2026-12-17 · 肩扛已停机的机器人

- 仅限 `Lvl_3C_Test` 的人形守卫。对准近处的残骸长按 E 约 0.65 秒，读条结束后自动扛到左肩。松开后可以步行、转身或蹲行，点 E 在前方放下。收刀沿用短按，活着的守卫仍按原有规则处理。详见[搬运状态与复活计时](../engineering/first-person-motion.md)。
- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [搬运专项](../../Tools/unreal/validate_lab_carry.py) 72/72，覆盖瞄偏、遮挡、站立与蹲姿抬起、原按键持续按住、转向和移动、重复搬运、飞刀回收、手枪收起与恢复、目标失效、死亡、重试和复活。检查了起抬和中段的脚部高度及平视、俯视截图。脚部为两帧采样，未逐帧验证所有倒地姿态。
- 同轮[守卫](../../Tools/unreal/validate_lab_sentry.py) 92/92、[世界模型](../../Tools/unreal/validate_lab_world.py) 32/32、[格斗](../../Tools/unreal/validate_lab_fight.py) 405/405。格斗沿用本机水平灵敏度折算鼠标量。回归过程中调整了搬运起手间距、短按拾取与按键说明，最终版复跑搬运专项。各组均为引擎输入及受控站位，未用实体键鼠验收，未测打包、macOS 或正式双房间流程。
- 编译保留 `RegionLoopDirector.cs` 的 CS8604，编辑器初始化前仍记录两条既有的 `LogAutomationTest: Error: Condition failed`。未改地图、共享模型、打包清单或原工程。

## 2026-12-17 · 拔芯时稳住支撑腿，双手交替撬动

- 仅改 3C 沙盒的地面处决（旧版 `MotionLabGroundExtraction.cs`）。保留短弧线击倒和翻身，复用原机器人动作。踩实后固定机位和视场角，取消前两次拔芯的镜头冲量。左手、右手先后撬起外壳并受阻回弹，第三次双手扯断连线，起身查看后丢弃。取消时复位面板朝向、位置和连线。
- Windows UE 5.8.3 托管编译通过，40 fps 离屏 PIE [格斗回归](../../Tools/unreal/validate_lab_fight.py) 406/406，40 张截图。按已有水平灵敏度折算鼠标量，未改设置。右侧反击时前两次面板与底座的中心距离分别约 10.47 和 14.63 cm，均回弹归位。按 960 像素画宽折算，采样时主拉手分别移动约 65 和 89 像素，右脚前掌与脚踝均小于 3 像素。第三次拔离后两手位移均超过 130 像素。另以 288 帧连续录制核对动作，7.2 秒无声预览在本机 `Saved/LabPull/OFFAIR-Uppercut-Extraction.webp`。
- 使用引擎按键事件与受控站位，骨点测量不保证每帧蒙皮都无穿插。未复测真人操作、主观音效、打包、macOS 与双房间本体。保留既有 CS8604 和两条引擎启动时的 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 上勾拳短弧线击倒与三次拔芯

- 仅改独立沙盒 `Lvl_3C_Test` 的运行时代码与[机器人动作](../../Content/OFFAIR/MotionLab/AS_LabUppercutRoll.uasset)。[作者脚本](../../Tools/unreal/build_lab_ground_roll.py)由 UE 单独烘焙动画。无地图、共用骨架或原工程修改。
- Windows UE 5.8.3 托管编译通过。固定 40 fps 离屏 PIE，受控站位和引擎输入。按本机已有的水平灵敏度折算大幅转身鼠标量，未改玩家配置。[格斗](../../Tools/unreal/validate_lab_fight.py) 400/400，含左右上勾拳、击飞、仰面等待、俯身翻转、踩背、两次受阻、第三次拔芯、查看与丢弃、超时起身、近身避让、提前点按、转开取消、目标失效、死亡与复活。普通近战压倒与持刀反击仍走各自动作。
- 抽查左右上勾拳的根节点均后移 28 cm。右侧反击中，前两次面板中心离开底座约 2.28 和 2.98 cm，回弹后误差小于 0.1 cm，第三次拔出后采样距离约 24.63 cm。起身避让时双方中心距 73.39 cm，碰撞半径和 70.00 cm。画面见本机 `Saved/LabFightPIE/` 下的 `stun-right.png`、`turn-right.png`、`pin-right.png` 和 `inspect-right.png`。
- [机器人](../../Tools/unreal/validate_lab_sentry.py) 92/92，[影子和监控](../../Tools/unreal/validate_lab_world.py) 32/32。骨点采样和第一人称截图未覆盖每帧蒙皮接触或外部视角的整套处决。未做真人键鼠、主观听感、打包、macOS 或原型双房间回归。保留既有 `RegionLoopDirector.cs:804` CS8604 与两条启动期 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 矮栏直接跨过，高台保留双手支撑

- 仅改沙盒 `Lvl_3C_Test`。正中 98 cm 矮栏按 Space 直接跨过，手中装备保持，取消扶栏、镜头下探和撑手声。153 cm 高台仍按原动作攀上。复用胶囊扫描、起跳条件、落点和时长。
- Windows UE 5.8.3 托管编译通过。固定 40 fps 离屏 PIE [跨栏与攀爬专项](../../Tools/unreal/validate_lab_ledge.py) 44/44。[完整 3C](../../Tools/unreal/validate_motion_lab.py) 273/273。用引擎按键和受控站位验证持刀、投刀后空手、持枪、远近起跳、反向跨栏、高台撑压和中途重开。五次跨栏中第一人称和全身的手部采样骨点均高于栏顶 35 cm 以上，脚踝与前脚掌按鞋底厚度估算的最小净空为 7.06 cm。对照图在本机 `Saved/LabLedgePIE/`。
- 骨点抽样未覆盖所有视角和皮肤网格，未做真人键鼠、打包、macOS 或本体回归。保留已有的 `RegionLoopDirector.cs:804` CS8604 和两条启动阶段的 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 攀爬与翻越的墙沿接触

仅改沙盒 `Lvl_3C_Test`。原先手跟随镜头，胶囊提前升高时手仍悬在障碍物上方。[墙沿姿态](../../Script/OFFAIR/MotionLabLedge.cs)按测试场障碍的碰撞边缘与上饰面固定支点，调整接近与撑起时的视点。保留原碰撞路径、按键、动作时长及落点。

- Windows UE 5.8.3 托管编译通过。40 fps 离屏 PIE [贴手专项](../../Tools/unreal/validate_lab_ledge.py) 24/24，[完整 3C](../../Tools/unreal/validate_motion_lab.py) 273/273。使用受控站位与视角、引擎 Space 和 Backspace 输入。高台正反面、矮栏、近处斜向、远处斜向、动作中重开共六组。检查两套骨骼的腕、指根和指尖相对上沿的坐标。撑压阶段每组取 5 至 7 帧，视角变化时腕部漂移均低于 0.5 cm。
- 抽查本机 `Saved/LabLedgePIE/` 的六个站位截图。骨点检查无法排除全部皮肤网格穿插。未验证任意旋转或移动的障碍、真人键鼠、打包、macOS 或本体流程。沿用既有 `RegionLoopDirector.cs:804` CS8604 和启动时两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 3C 影子与监控回看

仅改独立沙盒 `Lvl_3C_Test` 的运行时表现。测试环境为 Windows UE 5.8.3 离屏 PIE、固定 40 fps、受控站位和引擎键鼠输入。

- [影子与监控](../../Tools/unreal/validate_lab_world.py) 32/32 项通过。冲刺时四肢均有摆动。固定站位下蹲后头部降低 57.18 cm，双脚高度变化均为 0.09 cm。接入并转动监控后，两侧手腕相对接入前的位移均为 0.01 cm。覆盖俯仰、持刀格挡转挥砍、蹲姿接入、转动镜头、继电器、持枪回看、投刀后回看、目标失效、死亡与重开。截图保存在本机 `Saved/LabWorldPIE/`，近景临时改用 30° 视场角，正常玩法视场角保持原值。
- 托管编译通过。[完整 3C](../../Tools/unreal/validate_motion_lab.py) 273/273，[手臂](../../Tools/unreal/validate_lab_arms.py) 83/83，[守卫](../../Tools/unreal/validate_lab_sentry.py) 92/92，[近战](../../Tools/unreal/validate_lab_fight.py) 376/376。近战大幅转向按本机水平灵敏度换算输入幅度。
- 影子通过截图抽查和骨点测量确认。未逐帧检查所有动作组合、近墙穿插或处决接触，未做真人键鼠、打包、macOS 或原工程流程回归。沿用原有 `RegionLoopDirector.cs:804` CS8604 和启动时的两条 `LogAutomationTest: Error: Condition failed`，未改依赖、地图或共享资产。

## 2026-12-17 · 背后暗杀的脚底接触

沙盒 `Lvl_3C_Test`。背后 F 处决中，原来用固定镜头深度摆脚，机器人前倾时脚底没有跟随。背甲取样（旧版 `MotionLabRearExtraction.cs`）和右腿解算（旧版 `MotionLabRiposte.cs`）现在对齐脚跟与前脚掌。其余抓肩、扯芯、踉跄、查看和丢弃时序沿用上一版。

- Windows UE 5.8.3 托管编译通过。[守卫专项](../../Tools/unreal/validate_lab_sentry.py) 92/92。在摆正、旋转 90°、蓄力和重置前，用第一人称缩放与视场角换算骨点后再向背部做碰撞检测。脚踝、前掌分别按 6.8、3.2 cm 鞋底厚度估算，抽测间距均在 2 cm 容差内。正常结束和重置后脚部比例恢复。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 376/376，含持刀反击的踩膝。受控站位和引擎输入，格斗测试按本机水平灵敏度换算转向。
- 30 fps 离屏 PIE 录制 6/6，处决仍为 135 帧。抽看落脚、前倾、蹬离、收脚和两步踉跄，预览 `Saved/LabBootSeat/OFFAIR-Braced-Kick.webp` 仅留本机。测试测量的是骨点与碰撞面，未验证所有站位的鞋底网格穿插、人工键鼠、打包、macOS 或本体流程。保留原有 `RegionLoopDirector.cs:804` CS8604 和编辑器启动时两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 蹲伏背后蹬开拆芯

仅沙盒 `Lvl_3C_Test`。Ctrl 蹲伏绕背，对准守卫按 F。检查背后拆芯（旧版 `MotionLabRearExtraction.cs`）的左手压左肩、右手扣把手、脚抵背、蹬开和断线，守卫先右后左踉跄倒地，再低头查看旧核心并向右后丢弃。时间与重置见[第一人称说明](../engineering/first-person-motion.md)。新增 [AS_LabStagger](../../Content/OFFAIR/MotionLab/AS_LabStagger.uasset)，未改地图、共享骨架或本体工程。

- Windows UE 5.8.3 托管编译和单独生成踉跄动画通过。[守卫专项](../../Tools/unreal/validate_lab_sentry.py) 86/86，通过固定站位、引擎输入与中途死亡检查两次落脚、旋转 90° 后的推出方向、底座留在背部、视线指向拆下的核心、后抛、输入与装备恢复、重建和复活。
- [格斗专项](../../Tools/unreal/validate_lab_fight.py) 376/376，含持刀完美格挡和正面硬直拆芯。仅测试输入按本机 50% 水平灵敏度换算大幅转向。两组启动脚本先到等待上限，随后 UE 正常退出，以上计数取自当次最终报告。[手臂专项](../../Tools/unreal/validate_lab_arms.py) 83/83。
- 另录制 30 fps 离屏 PIE，6/6。抽看关键帧，并核对 135 帧处决中两脚先后落在起点前约 61、111 cm，查看时镜头俯角约 35°，丢出后核心越过玩家身后。无声预览 `Saved/LabBackFinal/OFFAIR-Back-Removal.webp` 共 195 帧、6.5 秒，仅留本机。
- 手指、靴底与外壳接触是视觉近似。未测所有角度和靠墙穿插、人工键鼠、声音听感、打包、macOS 或本体流程。仍有原有的 `RegionLoopDirector.cs:804` CS8604 和编辑器启动时的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 持刀反击的左手扣肩

沙盒 `Lvl_3C_Test` 中，旧版的掌心投影能对准左肩，但第一人称网格的深度缩放为 0.4，指节仍在肩甲前。现在按第一人称渲染深度校正抓肩姿势（旧版 `MotionLabRiposte.cs`），在[左臂解算](../../Script/OFFAIR/RegionBodyMotion.cs)中分开控制拇指、其余四指和肘部。保留左肩受力、踩膝、站姿、右手刺入和拔刀时序。未改地图或共享资产。

- Windows 离屏 PIE 用已有受控站位和引擎输入，按本机水平灵敏度换算测试转向。[格斗测试](../../Tools/unreal/validate_lab_fight.py)通过 377 项，[手臂测试](../../Tools/unreal/validate_lab_arms.py)通过 83 项。除投影外，检查回拉、推转、转身结束、跪稳、刺入和两次拧刀时的指节深度。回拉时拇指末节骨点比中指末节骨点靠近镜头约 8.5 cm，跪稳时约 9.3 cm。核对完成、重试、目标失效和中途死亡后左手回到普通距离。
- 30 fps 录制通过 6 项检查，抽看接触和松手关键帧。无声预览 `Saved/LabGripContact/OFFAIR-Left-Grip.webp` 共 195 帧、6.5 秒，仅留本机。指节深度与投影均为近似检查，未测试所有站位的穿插、人工键鼠手感、打包版、macOS 和本体流程。
- 托管编译通过。仍有原有 `RegionLoopDirector.cs:804` CS8604 和编辑器启动时的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 持刀反击抓左肩，站立刺入核心

仅限沙盒 `Lvl_3C_Test`。按[第一人称说明](../engineering/first-person-motion.md)正面完美格挡后持刀反击。迎面时左手伸向画面右侧的机器人左肩，握紧后往回拉，先带动上身，再推转到背面。踩膝后继续压住同一左肩，站姿蓄力、刺入、拧两下，拔出后松手。上版大幅推镜和变焦容易让人觉得主角跟着下蹲，这次在踩膝前完成向前迈步，之后以俯视跟随，去掉下沉和变焦。新增[左肩受力动画](../../Content/OFFAIR/MotionLab/AS_LabLeftShoulderTurn.uasset)，用[作者脚本](../../Tools/unreal/build_lab_knee_buckle.py)传 `-LabShoulderOnly` 生成。未改原跪姿、共享骨架、地图和命中规则。

- Windows 离屏 PIE 用受控站位、引擎注入按键和鼠标输入。按本机水平灵敏度换算测试用的大幅转向，未改玩家设置。[格斗回归](../../Tools/unreal/validate_lab_fight.py)最终 368 项通过，32 张截图。机器人整体拉近 26 cm，左肩相对躯干原点向前约 18.7 cm，左腕前伸距离从 42 cm 收到约 25.6 cm。核对转身前后、跪地及刺入时的左肩投影，以及左手指节与刀尖交点的间距。跪稳、刺入和两次拧刀关键帧眼高约 168.2 cm、视野角 91°。刀轴转角相对刺入姿态约 +36.4° 和 −36.4°，两次局部刺入深度均为 8.8 cm。覆盖拔刀断电、目标丢失、死亡、重试及恢复控制。
- [手臂专项](../../Tools/unreal/validate_lab_arms.py)最终 83 项通过。另录 30 fps 第一人称演出，6 项检查通过，抽看抓肩、回拉、推转、跪地、刺入、两次拧刀和松手关键帧。无声预览 `Saved/LabShoulderCapture/OFFAIR-Shoulder-Riposte.webp` 共 195 帧、6.5 秒，仅留本机。
- 托管编译和动画生成通过。仍有既有 `RegionLoopDirector.cs:804` CS8604 和离屏编辑器启动时的 `LogAutomationTest: Error: Condition failed`。手掌接触按屏幕投影检查。未人工验证实际键鼠手感、声音、所有站位、打包版、macOS 或原双房间流程。

## 2026-12-17 · 站立反击、拉肩转身与两次拧刀

仅改独立沙盒的 3C 反击（旧版 `MotionLabRiposte.cs`）、第一人称持刀和相关测试。左手抓肩后先拉再推，机器人跪下后主角保持站立，俯视刺入、两次反向拧刀、拔出，随后机器人断电瘫倒。[作者脚本](../../Tools/unreal/build_motion_lab_token.py) 以 `-LabEmbeddedOnly` 单独生成 [M_LabEmbeddedBlade](../../Content/OFFAIR/MotionLab/M_LabEmbeddedBlade.uasset)。遮掉穿入部分，破口附在本轮守卫上。按[第一人称说明](../engineering/first-person-motion.md)复现。未改地图、原网格、共享骨架和投掷碰撞。

- Windows 离屏 PIE 以受控站位和引擎注入键鼠运行[格斗测试](../../Tools/unreal/validate_lab_fight.py)，按本机灵敏度调整测试用的大幅转身输入。最终 359 项通过，31 张截图。守卫被拉近约 22 cm，再向前推约 28 cm。跪稳及两次拧刀时眼高约 167 cm。相对刺入姿态的刀轴转角分别约 +32.6°、−32.3°。两次局部深度均为 8.8 cm，交点停在破口，拔刀时清零。覆盖拧刀期间死亡、目标丢失、重试、正常放权及原材质恢复。
- 30 fps 录制 6 项通过。逐帧核对抓肩、前臂、刺入和抽离的关键帧。本机无声预览 `Saved/LabTwistCapture/OFFAIR-Twist-Riposte.webp` 共 180 帧、6 秒，未提交录制文件。
- 初次录制遇到加载停顿。中间版强引用了以角色组件为外部对象的动态材质，引起离屏和交互编辑器在结束 PIE 时崩溃。现仅预加载基础材质，动态实例随组件释放。修复后两次离屏进程均正常退出，返回 0。交互编辑器重启时自动编译遇到 AutomationTool 占用，日志随后确认已加载编译产物并正常结束 PIE。
- 托管编译通过，仍有原有 `RegionLoopDirector.cs:804` CS8604，离屏进程启动时仍各有两条既有 `LogAutomationTest: Error: Condition failed`。未人工验证实际键鼠手感、声音、所有站位的手指接触、打包版、macOS 及原双房间流程。

## 2026-12-17 · 近战单槽、出拳取消格挡和持刀踩膝反击

改动只在独立沙盒 `Lvl_3C_Test`。1、2 同选近战，3 选 HUSH。轮盘仅有近战、手枪两区。开局、死亡和完整重试恢复持刀。刀实际离手后近战改为拳击，按 E 回收后恢复持刀，持枪回收保留手枪。出拳或挥刀会结束格挡，F 和拳击右键需全部松开再按。拳击反击仍用上勾拳打出硬直，再按 E 拆芯。操作见[第一人称说明](../engineering/first-person-motion.md)。

持刀反击（旧版 `MotionLabRiposte.cs`） 由完美格挡期间新按左键触发。机器人正面出拳后，玩家左手带它转身，右脚踩右膝窝。右膝先屈，双膝着地，左手压肩，右手正握刺入背部核心。插刀期间守卫仍跪着，拔刀后核心熄灭，守卫从跪姿瘫倒，进入原有复活计时。脚和刀尖用第一人称骨骼与投影定位，伤害按动作时序结算。新增[跪姿动画](../../Content/OFFAIR/MotionLab/AS_LabKneeBuckle.uasset)与[独立生成脚本](../../Tools/unreal/build_lab_knee_buckle.py)，复用原有骨架、声音、刀和核心。未修改共享骨架、地图和原工程。

Windows 离屏 PIE 由引擎注入键鼠，带受控站位和死亡夹具。混合连击测试初版在投刀过程中遭击退，现移出攻击范围投刀，再回到近身位置。格挡恢复检查改为在重新按住期间读取。为保持本机 50% 水平灵敏度，格斗入口只放大测试用的大幅转身鼠标输入。未改玩家设置。

- 本轮在最终替换反击动画前运行[综合](../../Tools/unreal/validate_motion_lab.py) 273 项通过，含默认近战、离手、回收、死亡、轮盘和 HUSH 切换。[手臂](../../Tools/unreal/validate_lab_arms.py) 83 项通过，含仰俯、蹲姿、跳跃及换弹。[守卫](../../Tools/unreal/validate_lab_sentry.py) 80 项通过，含潜行、弹开、插刀、伤害和复活。
- 最终[格斗](../../Tools/unreal/validate_lab_fight.py) 350 项通过。检查 F、右键和双键格挡时出拳解除防御，持刀反击无需 E，转身前的双拳与镜头距离，右脚与膝窝的投影，两膝落地先后，正握刀尖与核心对位，拔刀熄灯，失力倒地，障碍阻挡，死亡重试和目标丢失。
- 30 fps 实机录制 5 项通过。右膝降到 19.6 cm 时左膝仍在 31.9 cm，稳定跪姿两膝约 10 cm。早期录制发现镜头穿入来拳，调整为先收拳再推近，重录抽帧检查。150 帧无声预览保存在本机 `Saved/LabKneeCapture/OFFAIR-Knee-Riposte.webp`，不随 Git 提交。
- 托管编译成功，保留 `RegionLoopDirector.cs:804` 既有 CS8604。各离屏进程在 PIE 前仍各有两条既有 `LogAutomationTest: Error: Condition failed`。未实测物理键鼠手感、各站位的接触穿插、扬声器听感、打包版、macOS 或正式双房间流程。

## 2026-12-17 · M9 风格刺刀、五指握持与格挡取消

仅修改独立沙盒 `Lvl_3C_Test` 运行时、[飞刀生成脚本](../../Tools/unreal/build_motion_lab_token.py)、专项和说明。原工程、地图、共享骨架、手枪及输入配置未改动。编辑器占用旧刀时原路径保存失败，改为新增 `SM_LabBayonet` 与 `M_LabBayonet`，保留旧资产。新网格由 UE 生成，5,684 个三角面、一个材质槽，刀尖轴心和世界半长不变。静态检查确认几何各边按位置配对，仅六处表面印记留有开放轮廓。

[右手握持](../../Script/OFFAIR/RegionBodyMotion.cs) 单独对齐持刀前臂与中指掌骨，按新刀柄位置调节拇指和四指。原先中指、无名指第二关节沿刃口方向距离刀柄中心线 4.61、4.89 cm，修改后为 2.45、2.43 cm，末节弯曲减小。[格挡输入](../../Script/OFFAIR/MotionLabFight.cs) 从出刀起忽略本次按住的 F，直到连续两帧松开。死亡和重试时随按键采样器复位，不影响空手格挡。

Windows UE 5.8.3 托管构建通过。以下使用 40 帧固定时间步、离屏 PIE、引擎按键和受控站位。

- [格斗专项](../../Tools/unreal/validate_lab_fight.py) 230/230。F 举臂后点左键，挥刀时左腕下降至镜头下方 23 cm，持续按住 F 收刀回到站立。机器人下一拳将玩家击退，距离从 112 增至 145.1 cm。松开再按 F 恢复格挡。普通格挡、完美格挡、上挑反击和 E 处决通过。沿用本机 50% 水平灵敏度换算模拟转身输入。
- [机器人专项](../../Tools/unreal/validate_lab_sentry.py) 80/80，覆盖护甲弹开、插入背部核心、倒地跟随、拾取与复活。
- [3C 综合](../../Tools/unreal/validate_motion_lab.py) 263/263。站立、跑动和蹲下的前臂与中指掌骨夹角均为 0.0°，刃口方向与镜头前向点积为 0.895。五指位置、瞄准、飞行、换装、HUSH、翻越与监控通过。一轮并行测试时翻越已达到 X 1179，采样仍处于 VAULT，移动尚未解锁。保留原断言单独重跑，测得 STAND 且输入已恢复。
- 另以 30 帧时间步采集按住 F 连斩两次、收刀后保持非格挡状态和重新格挡，检查 4/4。实机预览 `Saved/LabBladeGuard/Grip-Guard.webp` 共 118 帧，不入库。

保留既有 `RegionLoopDirector.cs:804` 的 CS8604 和引擎启动阶段的两条 `LogAutomationTest: Error: Condition failed`。未做真人键鼠手感验收、全动画逐帧穿模检查、macOS、打包或原双房间全流程回归。

## 2026-12-17 · 右手持刀与交替斜劈

独立沙盒 `Lvl_3C_Test` 依据第一人称示范调整[右手持刀](../../Script/OFFAIR/MotionLabPresentation.cs)、斜劈与回位（旧版 `MotionLabCut.cs`）和左手避让。按现有攻击节奏压缩示范动作，普通刀击仍在 0.175 秒判定、0.425 秒收招。没有新增跨重试状态。原工程、地图、蓝图、武器资产、共享骨架和配置未改动。

Windows UE 5.8.3 托管构建通过。以下均为离屏 PIE、引擎输入和受控站位。

- [格斗专项](../../Tools/unreal/validate_lab_fight.py) 固定 40 帧时间步，222/222。第一刀从右上到左下，第二刀从左上到右下。右手腕分别下落 33.45 和 29.82 cm。初测固定两个时刻采样漏掉第二刀抬臂峰值，改为逐帧取最高点和随后的最低点，保留位移阈值。仍按本机 50% 水平灵敏度换算模拟转身输入。
- [3C 综合](../../Tools/unreal/validate_motion_lab.py) 固定 40 帧时间步，261/261。按 16∶9 投影，站立刀尖位于画面宽度 65.1%、高度 38.5%，右腕与前臂夹角 11.44°。检查跑动、蹲下、扫描时的持握，以及准备投掷、回位、飞行、回收、换装和死亡重试。
- 另以 30 帧时间步采集 118 帧，抽帧对照常态、连续两刀和格挡反击，验证两个方向、完美格挡后上挑和帧数共 3/3。动图保存在本机 `Saved/LabSlashCapture/Diagonal-Cuts.webp`，不入库。

保留既有 `RegionLoopDirector.cs:804` 的 CS8604 警告和引擎启动阶段两条 `LogAutomationTest: Error: Condition failed`。未做真人键鼠手感验收、打包、macOS 或原双房间全流程回归。

## 2026-12-17 · 持刀与空手共用近战

独立沙盒 `Lvl_3C_Test` 采用[同一套近战状态](../../Script/OFFAIR/MotionLabFight.cs)处理格挡、反击、命中和处决。右键加左键投掷。左键单击保留给左右挥砍（旧版 `MotionLabCut.cs`）或空手刺拳。挥刀和手枪共用沙盒手臂解算的掌心朝向，只有手枪使用扳机指姿势。未改原工程、地图、蓝图、网格、共享骨架或配置。

Windows UE 5.8.3 托管构建成功，仍有既有 `RegionLoopDirector.cs:804` 的 CS8604 警告。下列专项使用离屏 PIE、固定 40 帧时间步、引擎输入和受控站位。

- [格斗专项](../../Tools/unreal/validate_lab_fight.py) 221/221。覆盖左右刀尖横移、长按不连发、挥刀中收刀、三刀硬直、两刀一拳混打、持刀和空手用 F 普通与完美格挡、空手右键、反击按 E 处决与恢复握刀、反弹途中切拳和持续瞄准不误挡。保留本机 50% 水平灵敏度，沿用按增益换算模拟转身位移的测试入口。初测投掷后右键误格挡，改为检测连续两帧松开后复测通过。另有一轮在左侧格挡时未采到播放中的格挡音效，侧倾为 −4.57°。保留原音效断言复跑，左右均检测到音效，侧倾分别为 −4.57° 和 4.57°。
- [3C 综合](../../Tools/unreal/validate_motion_lab.py) 261/261。覆盖快速和充分准备后投掷、持续瞄准不自动格挡、已投出时禁用飞刀槽、E 回收后恢复握持、换装、死亡重置、HUSH、监控、无人机和移动。
- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 80/80。包含蹲伏背后 F 处决优先于持刀格挡、投掷击中装甲弹开、背部插芯、复活及回收。
- 报告在 `Saved/LabFightPIE`、`Saved/LabPIE`、`Saved/LabSentryPIE`。各进程在进入关卡前均有两条既有的 `LogAutomationTest: Error: Condition failed`，上面只统计专项断言。另以固定 30 帧时间步录制 118 帧实机预览，保存在 `Saved/LabMeleeCapture/Knife-Melee.webp`。未验证真人操作手感、实际听感、打包版或 macOS。

## 2026-12-17 · 飞刀反弹、核心命中与刺拳处决

仅改独立沙盒 `Lvl_3C_Test` 的运行逻辑和专项验证。未写入原工程、地图、蓝图、网格或配置。[飞刀](../../Script/OFFAIR/MotionLabFlight.cs)与[手枪](../../Script/OFFAIR/MotionLabDamage.cs)共用后方首个阻挡部件判定。飞刀打中护甲时保留同一把刀，弹开后不再造成伤害。普通拳沿用三次有效命中的进度，最后一拳触发[硬直和 E 处决](../../Script/OFFAIR/MotionLabPin.cs)。

Windows UE 5.8.3 托管构建成功，保留 `RegionLoopDirector.cs:804` 的既有 CS8604 警告。离屏 PIE 使用固定 40 帧时间步，测试注入引擎输入并控制站位。

- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 80/80。瞄准背板投影从正面投掷、打头、打后腰均触发侧向翻滚。头部保留，三盏灯全亮。胸口和头部反弹落地后可按 E 回收。回弹途中插入挡板，刀落在挡板近侧。重试取消空中翻滚。从后方命中时验证刀直接挂在核心面板上，随倒地保持局部位置，倒地和复活后均能回收。另覆盖 F 处决、断头追击、手枪与复位。
- [格斗专项](../../Tools/unreal/validate_lab_fight.py) 185/185。第三拳后守卫仍存活，按 E 后先压倒再拆芯，停机约 5 秒复活。硬直中继续出拳不会击杀或刷新计时，超时后可再次打出硬直。左右上勾拳、遮挡、落地、转身取消和死亡仍通过。此轮在最终调整飞刀侧向速度和碰墙下落前运行。沿用本机 50% 水平灵敏度，验证入口等比放大模拟转身的鼠标位移。
- [3C 综合](../../Tools/unreal/validate_motion_lab.py) 258/258。覆盖平射下坠、闸门随动、装饰墙、无人机命中、唯一飞刀回收、空中重置、换装、摄像头和手枪。三组报告分别在 `Saved/LabSentryPIE`、`Saved/LabFightPIE`、`Saved/LabPIE`。各进程启动时均有两条既有的 `LogAutomationTest: Error: Condition failed`，均在进入关卡前。上述计数只统计专项脚本的检查结果。
- 另用固定 30 帧时间步采集正面弹开和背面插芯，共 132 帧，预览在 `Saved/LabBladeCapture/Ricochet.webp`。跟拍只用于录制。未做真人键鼠手感、音效听感、打包版或 macOS 验证。

## 2026-12-17 · 上勾拳硬直与 E 压倒处决

独立沙盒 `Lvl_3C_Test` 的[上勾拳](../../Script/OFFAIR/MotionLabFight.cs)命中后，守卫进入 3.2 秒硬直。新按 E 可接[抓肩、翻身压倒和拔芯](../../Script/OFFAIR/MotionLabPin.cs)。抽离核心复用[潜行处决](../../Script/OFFAIR/MotionLabSentry.cs)的部件、线缆、火花和倒地复活流程。硬直期间停用格斗镜头跟随。仅在该动作中让[第一人称手臂](../../Script/OFFAIR/RegionBodyMotion.cs)的位置跟随镜头，避免俯身时双手被裁掉。原工程、地图、共享模型、蓝图和配置未改。

- Windows UE 5.8.3 托管构建成功。固定 40 帧时间步下，[格斗专项](../../Tools/unreal/validate_lab_fight.py) 179/179 项通过。左右反击均可正面站立按 E，先验证守卫头部低于背板且尚未停机，再检查核心离座、控制归还和复活。两侧处决结束时控制器水平与俯仰角相对按键前偏差均为 0°。覆盖提前按住、落地接续、转身取消、距离、挡板、超时恢复出拳、目标丢失与处决中死亡。
- 同一时间步下，[守卫专项](../../Tools/unreal/validate_lab_sentry.py) 64/64 项通过，覆盖原 F 潜行处决、断头追击、背部弱点、三枪与飞刀回收。报告在 `Saved/LabFightPIE` 和 `Saved/LabSentryPIE`。
- 可变帧率首轮有一次普通左刺拳收招采样为 0.358 秒，超出 0.34 秒上限。未改普通刺拳或放宽断言，复跑格斗专项 180/180 项通过，左右收招分别 0.293 秒和 0.307 秒。因随机起手不同，复跑多检查了一次提前挡住首拳，报告在 `Saved/LabPinRealtime`。
- 实机预览在 `Saved/LabPinCapture/Counter-Pin.webp`，30 fps、129 帧、4.3 秒。复查压倒、抓握及拔芯帧。测试采用受控站位和引擎输入，格斗测试按本机 50% 水平灵敏度折算大幅转向的鼠标输入，未改玩家设置。未做真人键鼠手感、最终混音、全套 3C、打包或 macOS 验证。原有 CS8604 与引擎启动时两条 `LogAutomationTest: Error: Condition failed` 仍在。

## 2026-12-17 · 机器人头部、背部核心与撕取处决

仅在独立 3C 测试场修改[分区受击和追击](../../Script/OFFAIR/MotionLabDamage.cs)、[处决与复活](../../Script/OFFAIR/MotionLabSentry.cs)，并更新手枪入口、飞刀附着和训练场表现。原工程、地图、共享模型和配置未动。规则和操作见[第一人称说明](../engineering/first-person-motion.md)。

- Windows UE 5.8.3 托管构建成功。[守卫专项](../../Tools/unreal/validate_lab_sentry.py) 64/64 项通过。背面直接命中和转身后的核心均一枪停机。正面瞄准背板位置要三枪。单次击落头壳后能近身出拳，原头顶附近的空位没有碰撞。头部与身体混打、头部后连击颈部传感器两条路径均逐枪核对余弹、亮灯数与倒地状态。
- 首次测试对移动中的传感器使用过时的瞄准点，后两枪未熄灯。改为触发输入前持续跟随传感器，未扩大命中范围。处决检查覆盖方向、遮挡、原模块脱离、抛出后隐藏、拔出后死亡、目标失效、返还控制、复活与飞刀回收。
- [格斗专项](../../Tools/unreal/validate_lab_fight.py) 159/159 项通过，包括三拳、左右反击、格挡与重新生成。使用本机 `Saved/LabArmAfter/fight.py` 根据 50% 水平灵敏度等比调整大幅转身的模拟鼠标输入，未写入玩家设置。此轮格斗验证在最后微调处决右手位置之前完成。
- 结果位于本机 `Saved/LabSentryPIE`、`Saved/LabFightPIE`。另以 30 fps 离屏录制 `Saved/LabCoreCapture/Core-Extraction.webp` 与 `Headless-Chase.webp`，分别 70 帧与 84 帧。使用受控站位和引擎输入，未用实体键鼠试玩或试听混音，未跑全套 3C、打包及 macOS。原有 CS8604 和每次启动时的两条 `LogAutomationTest: Error: Condition failed` 仍在。

## 2026-12-17 · 移动和跳跃换弹的双手衔接

仅调整独立沙盒的 [HUSH 换弹动作](../../Script/OFFAIR/MotionLabReload.cs) 和 [送匣时的左前臂](../../Script/OFFAIR/RegionBodyMotion.cs)。退匣时枪身最大侧倾由约 57° 减至 34°，抬枪与转腕错开，左手从摆臂过渡到送匣再回位。换弹时长、退匣和装入时点、弹药结算及移动规则未改。原工程、地图、骨架资产和玩家设置未改。

- Windows UE 5.8.3 托管构建成功。相同测试输入覆盖站立、前行、横移、持续冲刺、起跳、落地和换弹收尾起跳。对比本机 `Saved/LabFlowBefore` 和 `Saved/LabFlowFinal`。持续冲刺换弹时，右腕相对前臂的最大偏转由 18.12° 降至 11.43°。按下 R 后 0.65 至 0.96 秒内，左腕最大偏转由 52.28° 降至 10.84°。右手相对视角的转角变化峰值由每 25 ms 约 8.19° 降至 5.10°。
- [手臂专项](../../Tools/unreal/validate_lab_arms.py) 81/81 项通过，新增送匣阶段左腕角度和持续冲刺收尾起跳检查。[完整 3C 回归](../../Tools/unreal/validate_motion_lab.py) 258/258 项通过。离屏 PIE 另录制 68 帧 30 fps 的冲刺跳换弹画面，已核对空中退匣和落地送匣，预览在本机 `Saved/LabFlowCapture/HUSH-Sprint-Jump.webp`。
- 使用受控站位和引擎按键，未用实体键鼠试玩，未验证打包或 macOS。仍有原有 CS8604 和引擎启动时的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · HUSH 换弹时的右腕扭转

独立沙盒只调整 [HUSH 握持姿态](../../Script/OFFAIR/RegionBodyMotion.cs) 和相应验证。前臂承担大部分沿肘腕轴的旋转。枪械、左手、弹匣轨迹及换弹时间沿用原有逻辑。原工程、地图、共享骨架和玩家设置未改。

- Windows UE 5.8.3 托管构建成功。对比本机 `Saved/LabWristBefore` 和 `Saved/LabWristAfter` 的原地换弹骨骼采样。右腕相对参考姿势沿前臂长轴的最大扭转由 105.4° 降到 15.9°。两轮对应采样时间相差不到 1 ms，右手位置最大差约 0.07 cm，朝向差小于 0.18°。另已查看冲刺跳换弹中抬枪、退匣和装入时的画面。
- [手臂专项](../../Tools/unreal/validate_lab_arms.py) 64/64 项通过，10 组换弹动作测得的右腕最大整体转角均约 18.12°，冲刺跳空中换弹的水平速度峰值为 683.77 cm/s。逐帧检查手相对前臂的整体转角，包含弯曲和轴向扭转。保留每帧转角变化的检查，新增按住 W 与左 Shift、约 0.32 秒起跳、约 0.50 秒按 R 的组合。
- [完整 3C 回归](../../Tools/unreal/validate_motion_lab.py) 258/258 项通过。使用离屏 PIE、受控站位与引擎输入，未用实体键鼠试玩，未验证打包或 macOS。原有 CS8604 和引擎启动时的两条 `LogAutomationTest: Error: Condition failed` 仍存在。

## 2026-12-17 · 跳跃中换弹的前臂扭转

本轮只修改独立沙盒 MotionLab 的第一人称手臂姿态与验证。原工程、地图、骨架资产、跳跃参数、换弹时序和物品规则未改。旋转基准和复测入口见[第一人称动作](../engineering/first-person-motion.md#第一人称动作)。

- Windows UE 5.8.3 托管构建成功。离屏 PIE 以同一机位和输入对比 `Saved/LabAirBefore`、`Saved/LabAirAfter` 的骨骼采样。开始换弹约 0.43 秒起跳，右前臂相对视角的最大相邻帧转角从 112.38° 降至 5.60°，两组峰值对应的帧间隔均约 25 ms。同时起跳与换弹时，该转角从 70.19° 降至 5.60°。持枪原地跳跃时，两侧上臂、前臂与手相对起跳前的最大偏转从 37.50° 降至 0.57°。
- [手臂专项](../../Tools/unreal/validate_lab_arms.py) 分别在 40 和 60 帧上限下通过 49/49 项。覆盖同时起跳与换弹、送弹匣时起跳、抬头收枪时起跳、低头腾空后换弹、转身跳和前进跳。已检查起跳、落地、双臂每帧旋转、弹匣显示与补弹结果。已查看空中送入弹匣的画面，截图在 `Saved/LabArmsPIE/reload-jump.png`。
- [完整 3C 回归](../../Tools/unreal/validate_motion_lab.py) 258/258 项通过。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 158/158 项通过。使用引擎输入与受控站位，按当前 50% 水平灵敏度换算格斗测试的大幅转身输入，未修改玩家设置。未用实体键鼠试玩，未验证打包或 macOS。仍有原有的 CS8604 和每次引擎启动时的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 低头格挡与换弹时的手臂翻转

仅修改独立沙盒 [第一人称手臂求解](../../Script/OFFAIR/RegionBodyMotion.cs) 的 MotionLab 路径。原工程、地图、共享骨架、换弹时序和玩家灵敏度配置未改。

- 在相同机位下对比修复前后两次离屏 PIE。低头 70° 格挡时，右肘从越过视线中线 8.30 cm 变为位于中线右侧 10.77 cm。抬头 80° 换弹时，右前臂相对视角的最大相邻帧转角从 101.72° 降至 5.91°，对应采样间隔均为 25 ms。对照数据保存在本机 `Saved/LabArmBefore` 和 `Saved/LabArmAfter`。
- Windows UE 5.8.3 托管构建成功。[手臂专项](../../Tools/unreal/validate_lab_arms.py) 21/21 项通过。空手、站姿格挡、蹲姿格挡、飞刀、HUSH 腰射和瞄准均扫过 −70° 至 +80° 俯仰及一圈水平转向。与平视相比，双臂六根骨骼的最大位置偏差为 0.52 cm，最大朝向偏差为 2.82°。抬头、低头和转身换弹均完成，换算到 25 ms 的最大转角为 7.65°。已查看 `Saved/LabArmsPIE` 中的低头格挡与换弹截图。
- [完整 3C 回归](../../Tools/unreal/validate_motion_lab.py) 258/258 项通过。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 158/158 项通过。格斗测试在本机启动脚本中按玩家 50% 水平灵敏度换算大幅转身所需的鼠标位移。使用受控站位、程序转向和引擎输入，未用实体键鼠试玩，未验证打包或 macOS。仍有原有的 CS8604 和每次引擎启动时的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 守卫复活、格斗拳头尺寸与视角灵敏度

只修改独立沙盒的 3C 运行时代码、测试与说明。未改原工程、地图、共享骨架、输入映射和打包配置。操作与重置范围见[第一人称说明](../engineering/first-person-motion.md#视角灵敏度)。

- Windows UE 5.8.3 托管构建成功。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 158/158 项通过。举拳时，左右腕到中指根部的距离均为放松时的 90%。左右刺拳朝向、完美格挡和上勾拳的既有检查通过。第一组三拳击倒后约 5.01 秒重新生成守卫，玩家位置和尝试编号未变。新守卫承受前两拳后仍站立，第三拳倒地。
- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 45/45 项通过。背后处决后在出生点等过倒计时，守卫直到玩家让开才出现。击倒时附着在身体上的飞刀落到地面，可按 E 回收。用 HUSH 击倒、等复活再击倒后分别剩两发和一发，闸门保持打开。重试后旧计时不再生成守卫。
- [设置专项](../../Tools/unreal/validate_lab_settings.py) 25/25 项通过。测试中修正了按键重复触发和重开面板时误用已取消草稿的问题。拖动滑条可到 250%，滚轮单次上滚把 120% 调到 125%。水平和垂直设为 120% 与 80% 后，同样的鼠标位移使转角从 16.8°、8.4° 变为 20.16°、6.72°。飞刀和 HUSH 瞄准倍率 80% 时均为 16.13°、5.38°。监控倍率 120% 时为 18.14°、9.07°。监控退出、Backspace、死亡及重进 PIE 后本体倍率正确，移除导演后输入解锁并恢复原始倍率。测试结束恢复测试前的配置文件状态。
- 三组离屏 PIE 使用受控站位、引擎键盘事件及 Mouse2D。报告和截图在 `Saved/LabFightPIE`、`Saved/LabSentryPIE`、`Saved/LabSettingsPIE`。未用实体键鼠试玩，未验证打包或 macOS，未重跑完整 3C 套件。仍有原有的 CS8604 和引擎每次启动的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 掌心向下的刺拳与完美格挡回弹

本轮只改沙盒 `Lvl_3C_Test`。运行参数和重置规则见[第一人称说明](../engineering/first-person-motion.md#持刀与空手近战)。原工程、地图、共享手臂求解、骨架、蓝图和打包配置未改。

- Windows UE 5.8.3 托管构建成功。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 153/153 项通过，14 张截图。空挥前送、接触和回收初段，通过手腕、中指、食指和小指的根部骨骼计算朝向。两手掌轴与指根横轴叉积的视角局部 Z 分量均约为 −0.95，掌轴与接触时相比偏差小于 0.3°。三次命中时手腕前向深度分别为 25.95、26.18、26.32 cm，连打时肩臂稍向前送，125 cm 的距离判定不变。
- [音效脚本](../../Tools/unreal/build_lab_impacts.py) 单独导入 122 毫秒破风和 180 毫秒拍击两段 48 kHz 单声道短音。空挥播放破风，未触发拍击、闷响或冲击偏转。三次命中均检测到拍击和闷响，拳间回正。全速采样中，命中发生在按键后约 0.10 至 0.13 秒之间，后两拳约 0.31 秒时已收回。
- 两侧完美格挡的侧倾峰值约 4.6°。触发后约 0.55 秒仍侧倾约 3.4°，受力侧腕部视角局部 Z 约 −7.5 cm。约 0.75 秒时分别为 1.2° 和 −5.4 cm。约 1 秒时侧倾归零，腕部约 −4.2 cm，反击窗口仍然有效。左右反击、普通格挡、持刀受击、切换、重试和退出均通过专项检查。
- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，3 张截图。报告在 `Saved/LabFightPIE` 和 `Saved/LabSentryPIE`。离屏 PIE 使用受控站位、引擎输入与空音频输出，未验证真人操作、游戏内听感、打包或 macOS，未重跑完整 3C 套件。仍有原有的 CS8604 和每次启动的两条 `LogAutomationTest: Error: Condition failed`。本次守卫测试还在引擎初始化前记录了 Concert 模块 `FConcertSessionChallengeData::CreationTimeInTicks` 未初始化的错误。

## 2026-12-17 · 短刺拳、命中与格挡冲击

只改独立沙盒 `Lvl_3C_Test` 的运行时反馈、音效、说明与验证。未修改原工程、共享手臂求解、骨架、地图、蓝图或 Cook 配置。参数与重置策略见[第一人称说明](../engineering/first-person-motion.md#持刀与空手近战)。

- Windows UE 5.8.3 托管编译成功。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 140/140 项通过，14 张截图。相同站位下空挥伸展帧的手腕前向深度由约 31.2 cm 调至 27.3 cm。首版短刺拳手腕过高，修正后从肘至腕沿镜头向前约 23.9 cm、向上约 7.9 cm，左右拳对称。未改 125 cm 命中范围。空挥没有冲击音和镜头偏转，三次刺拳命中均有反馈，拳间回正。两侧上勾拳接触约 23 毫秒后手腕仍在接触高度，随后继续抬升并击飞。
- 读回玩家相机管理器的画面旋转。连续挡下守卫左拳和右拳分别为 −4.15°、+4.15°，换手前回正。两侧完美格挡分别为 ±3.25°，未防住时达到 6.25°。控制器横滚保持为零，重试、死亡、移除导演后无残留慢动作。
- 完美格挡的偏转和前臂卸力随世界半速。触发后约 0.18 秒仍在倾斜，约 0.47 秒复查时两侧均已回正且仍可反击。超时检查中，1.575 秒时仍在慢动作，1.600 秒时恢复。首次持刀受击曾令瞄准视野升至 84.53°，将冲击视野变化限制到空手后，复测受击中和回正后均为 82°。
- [声音生成脚本](../../Tools/unreal/build_lab_impacts.py) 经 UE 导入三个独立短音。源文件为 48 kHz 单声道 16 位 WAV，刺拳、上勾拳和格挡分别长 288、504 和 336 毫秒。检查了波形峰值、收尾衰减和命中时的音频组件播放状态，未试听游戏内最终混音。
- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，3 张截图，覆盖处决、飞刀、HUSH 和重建。报告在 `Saved/LabFightPIE` 和 `Saved/LabSentryPIE`。离屏测试使用受控站位和引擎按键，未测真人操作、打包或 macOS，未重跑完整 3C 套件。原有的 CS8604 和每次启动时两条 `LogAutomationTest: Error: Condition failed` 仍在。

## 2026-12-17 · 按实拍调整刺拳与上勾拳

仅修改独立沙盒 3C 测试场的格斗动作和判定时点。操作与参数见[第一人称说明](../engineering/first-person-motion.md#持刀与空手近战)。未修改原工程、共享手臂求解、骨架资产、地图或蓝图。

- Windows UE 5.8.3 托管编译成功。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 本轮 115/115 项通过，13 张截图。左右刺拳伸展时，非出拳手保持在下颌旁。故意打高后进入 `READY`，未按右键时仍受击退。三次命中可击倒守卫。
- 两侧上勾拳从镜头下方起拳。按镜头局部坐标测量，从接触到约 0.15 秒后，手腕继续升高约 17 cm，水平侧移均不足 1 cm，肘部在镜头前约 17 cm。守卫骨盆上升约 69 至 71 cm，玩家抬升约 34 cm 并正常落回。左右两侧均可在反击窗口后段触发同侧上勾拳。超时、切换和重试后检查时间倍率与心跳状态。
- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，3 张截图，覆盖背后处决、飞刀、HUSH 和重建。离屏 PIE 报告位于 `Saved/LabFightPIE`、`Saved/LabSentryPIE`。测试使用受控站位和引擎按键，未测真人手感、打包或 macOS，未重跑完整 3C 套件。仍有原有的 CS8604 和每次启动时两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 刺拳、心跳与上升反击

仅调整独立沙盒的 3C 测试场。新增[独立心跳音效](../../Content/OFFAIR/MotionLab/S_LabHeartbeat.uasset)和[作者脚本](../../Tools/unreal/build_lab_heartbeat.py)。未改原工程、已有共享资产、地图、蓝图或打包配置。试调值和操作见[第一人称说明](../engineering/first-person-motion.md#持刀与空手近战)。

- Windows UE 5.8.3 托管编译成功。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 本次 111/111 项通过，13 张截图。左右刺拳沿中线前伸，非出拳手护头。验证空挥、长按不重复、第三次命中倒地和转身、移远、隔挡或换刀时不误击。
- 完美格挡时世界倍率为 0.5。起始倍率设为 0.6 时降至 0.3，复位恢复 0.6。一轮超时检查首次观察到恢复时已过 2.18 秒，原因未确认。补记截止前后相邻帧后，最后一次运行在 1.583 秒仍有效，1.608 秒恢复正常，未触发长帧重测。分别等待 1.42 秒后反击，左右两侧均保留原手别并命中。此时守卫没有提前追击。
- 站立命中后约 0.113 秒，玩家胶囊抬升约 28 至 29 cm，守卫骨盆抬升约 54 至 56 cm，玩家随后落地恢复。遮挡取消时未升空，上升途中重置后恢复起点。[守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，含背后处决、飞刀、HUSH 和角色重建。
- 心跳源文件为 48 kHz 单声道 16 位 WAV，共 76800 帧，三组双拍，峰值 28100。UE 导入时长 1.6 秒。通过音频组件检查完美格挡播放、普通格挡静音、反击、换装、死亡、重试及导演销毁后停止。
- 报告位于 `Saved/LabFightPIE`、`Saved/LabSentryPIE`。离屏 PIE 使用受控站位与引擎按键，未试听最终混音，未测真人手感、低顶碰撞、打包和 macOS，未重跑完整 3C 套件。仍有原有的 CS8604 和每次启动时两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-17 · 格挡回弹近景修正

第一轮实机连拍中，受击侧拇指在回弹最强时被近裁面切掉数帧。保留相机回弹，受击手腕改为向内下方卸力，取消额外向镜头后缩。未改攻击判定、按键、倍率及其他装备。

重新编译并将[格斗专项](../../Tools/unreal/validate_lab_fight.py)的两侧格挡截图提前至回弹峰值附近，新增腕部深度和前臂方向检查。89/89 项通过，输出 13 张截图。受击手腕沿视线前向的距离约为 18.6 cm，前臂沿视角竖直方向的投影约为臂段长度的 97%，两侧截图均可见拇指轮廓。仍有下述编译警告与启动日志。此次姿势微调后只重跑格斗专项，守卫与完整 3C 结果来自微调前。

## 2026-12-17 · 高位防守、主动摆拳和上勾拳

只改独立沙盒的 `Lvl_3C_Test` 运行时、专项验证和说明。未改本体、共享资产、引擎配置、地图或蓝图。操作与试调值见[第一人称说明](../engineering/first-person-motion.md#持刀与空手近战)。

- Windows UE 5.8.3 托管编译成功。[格斗专项](../../Tools/unreal/validate_lab_fight.py) 本次通过 87/87 项，输出 13 张截图。记录的 24 次起手包含左右两侧。指定练习手别时，遇到另一侧先出拳会多检查一次普通过渡格挡，故总数随起手而变化。
- 普通摆拳可空挥，按住不连发。单次点击左右交替，第三次命中守卫倒地。转身、拉远、遮挡、出拳中切刀未造成误击。复现并处理了松开右键时左键偶发一帧松开又按下的情况，持续按住左键不会自动消耗反击机会。
- 在受控站位，格挡时两侧前臂沿视角竖直方向的投影约为臂段长度的 94%。完美格挡时站立视野从 95° 收至 81°，世界倍率降至 0.2，反击窗口实测约 0.80 秒。查看左右格挡、蓄力、接触和收势截图后调整了上勾拳的越线幅度和肘部位置。命中后约 0.085 秒，守卫骨盆分别上移约 13 cm 和 16 cm。
- 复测普通格挡、提前松手受击、转身脱离、轮盘切换、目标失效、死亡、重置和移除导演。世界倍率设为 0.6 时，完美格挡降至 0.12，重置后恢复 0.6。重置时检查相机暗角恢复。
- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，[完整 3C](../../Tools/unreal/validate_motion_lab.py) 258/258 项通过。覆盖背后处决、飞刀、HUSH、换弹、轮盘、信号钥匙与摄像头。报告位于 `Saved/LabFightPIE`、`Saved/LabSentryPIE` 和 `Saved/LabPIE`。
- 以上使用受控站位、引擎按键和 Mouse2D 输入，未验证真人键鼠手感、实际听感、打包及 macOS。仍有原有的 `RegionLoopDirector.cs:804` CS8604 警告，三次引擎启动各记录两条既有的 `LogAutomationTest: Error: Condition failed`。

## 2026-12-16 · 空手格挡和同侧勾拳

[格斗](../../Script/OFFAIR/MotionLabFight.cs) 仅接入沙盒的 `Lvl_3C_Test`。使用[守卫](../../Script/OFFAIR/MotionLabSentry.cs)的右拳、左拳动画和现有击退。身体胶囊负责阻挡玩家，骨骼保留武器命中检测。试调值与操作见[第一人称说明](../engineering/first-person-motion.md)。未重写二进制关卡、蓝图或共享资产。

- Windows UE 5.8.3 托管编译成功。[格斗 PIE](../../Tools/unreal/validate_lab_fight.py) 64/64 项通过，保存 8 张截图。检查两侧前伸手骨、完美格挡、同侧出拳和倒地。提前按住能连续挡住两拳，提前松开会受击，预先按住左键不会自动反击。守卫出拳前后持续向前格挡，身体间距稳定在约 70 cm。
- 近身偏离 15° 时，0.27 秒内水平跟随约 5.5°。Mouse2D 大幅转动约 66° 后停止，没有回拉。验证转身、移远、遮挡、换武器、轮盘、目标失效、死亡、重试和移除导演。实测慢动作超时约 0.8 秒，Tab 约 0.23 秒可打断。预设世界倍率 0.6 时，完美格挡降到 0.12，重置回到 0.6。
- [守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，包括处决、飞刀和 HUSH。[完整 3C](../../Tools/unreal/validate_motion_lab.py) 258/258 项通过，飞刀远、近两次水平投掷的下坠量仍为 20.15 cm、4.75 cm。
- 使用受控站位与引擎输入，报告分别保存在 `Saved/LabFightPIE`、`Saved/LabSentryPIE`、`Saved/LabPIE`。未测真人键鼠手感、打包及 macOS。仍有原来的 CS8604 和每次引擎启动时两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-16 · 取消飞刀瞄准预判

仅修改沙盒 3C 测试场。移除[飞刀](../../Script/OFFAIR/MotionLabFlight.cs)的参考线、预测落点和瞄准预判射线，[HUD](../../Script/OFFAIR/MotionLabTools.cs) 沿用中心准星。右键准备姿势、视野变化、离手后的飞行、碰撞、拖尾和回收流程保持不变。未改地图、蓝图或共享资产。

- Windows UE 5.8.3 托管编译成功。临时离屏 PIE 脚本调用[飞刀专项](../../Tools/unreal/validate_motion_lab.py)的 `check_flight`，另测持刀瞄准守卫及松开右键，合计 30/30 项通过。查看 `Saved/LabBladeAim/` 下的 `blade-aim-far.png`、`blade-aim-near.png` 和 `blade-aim-sentry.png`，瞄准时只显示中心小点。
- 保留竖直加速度 −980 cm/s²。水平投掷约 4.58 m 与 9.38 m 实测下落 4.75 cm 与 20.15 cm，与调整前一致。另测中途遮挡、侧墙、地面、插刀、回收、切换与死亡重置。
- 使用引擎输入和受控站位。本次未重跑完整 3C 回归，未测真人键鼠、打包及 macOS。仍见既有 CS8604 和引擎初始化的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-16 · 飞刀平射和固定参考线

[飞刀](../../Script/OFFAIR/MotionLabFlight.cs) 移除相对视线的上抛速度与初始下偏，保留 46 m/s 的前向速度。按住右键时，屏幕上的半透明灰线保持不动，单独的小点预测首个接触面。具体参数和视角限制见[第一人称说明](../engineering/first-person-motion.md)。只改沙盒 3C 测试场，未改地图、蓝图、模型、共享材质、配置或依赖。

- Windows UE 5.8.3 托管编译成功。[3C 离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 258/258 项通过，保存 46 张截图。[守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过。
- 从同一站位水平投掷，闸门距离出手点约 4.58 m 和 9.38 m 时分别下落 4.75 cm、20.15 cm。实际命中与计算值的偏差均小于 0.02 cm。另一次轻微向下投掷的高度采样依次为 169.35、162.85 和 145.96 cm，已检查中途遮挡、侧墙、地面、插刀、回收、切换和死亡重置。
- 对照 `Saved/LabPIE/blade-guide-far.png` 和 `blade-guide-near.png`，抽查横向 6 列、下坠段 4 行的线条亮度峰值，像素位置均一致。近墙不会拉短参考线。临时离屏脚本另做 14 项检查，覆盖瞄准、切换、投出和重置。
- 采用受控站位和引擎输入。未测真人键鼠、打包或 macOS。仍见既有 CS8604 和初始化期间的两条 `LogAutomationTest: Error: Condition failed`。

## 2026-12-16 · 飞刀固定弹道与瞄准预览

仅在沙盒 3C 测试场改动[飞刀飞行与 HUD](../../Script/OFFAIR/MotionLabFlight.cs) 和[瞄准条件](../../Script/OFFAIR/MotionLabTools.cs)。[操作和参数](../engineering/first-person-motion.md)已同步。地图、蓝图、共享资产、配置、依赖和摄像头弧线均未改动。

- Windows UE 5.8.3 托管构建成功。[3C 离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 256/256 项通过，保存 46 张截图。[守卫专项](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，覆盖飞刀命中骨骼、跟随、回收与复位。
- 同一站位水平瞄准，先向原位置的闸门投掷，再把 PIE 中的闸门移近 480 cm 复测。两次插刀点距计算值分别为 0.061 和 0.089 cm。两张 960×540 截图中，沿轨迹共同部分抽取的 6 列像素上，线条暗边的纵坐标一致。截图在 `Saved/LabPIE/blade-guide-far.png` 和 `blade-guide-near.png`。
- 旧测试假定飞刀能自动回到瞄准线。已按固定初速与重力更新侧墙、地面命中坐标，仍检查接触面、飞行中新增遮挡、移动闸门与回收。另在临时离屏测试中验证近墙、远处、守卫、蹲姿、轮盘、切换、松键、投出与重置，保留 14 张截图于 `Saved/LabBladeGuide/`。
- 使用引擎按键和受控站位，未测真人键鼠、打包或 macOS。仍见既有 CS8604、初始化期间的两条 `LogAutomationTest: Error: Condition failed` 和 VSM 队列警告。

## 2026-12-16 · Manny 定点守卫与背后处决

仅在沙盒独立 3C 测试场运行时加入[守卫](../../Script/OFFAIR/MotionLabSentry.cs)，位置和操作见[第一人称说明](../engineering/first-person-motion.md)。未改地图、蓝图、共享资产、配置或依赖。

- Windows UE 5.8.3 托管编译成功。[守卫专项 PIE](../../Tools/unreal/validate_lab_sentry.py) 36/36 项通过，保存 3 张截图。覆盖站立、侧面、正面、超距、遮挡、旋转后的背后判定和正面反击。处决期间重复 F 和按住左键未重复触发或丢刀，结束后恢复蹲姿、武器、视角、视野和输入。
- 验证动作中重置、死亡和销毁目标，倒地后重复 F 无效。另测飞刀跟随、回收与重置时解除附着，接入摄像头开门后拾取 HUSH 和弹药再射击，以及第一台无人机销毁后重置。
- [3C 回归](../../Tools/unreal/validate_motion_lab.py) 250/250 项通过，保存 44 张截图。一次与录制并行的运行在轮盘输入检查失败，单独重跑同一脚本通过。[双房间副本角色回归](../../Tools/unreal/validate_player_presentation.py) 14/14 项通过。
- 临时脚本从左后、正后、右后分别触发处决，帧率上限依次为 60、40、24。正常时间下三次均恢复输入，按 F 后 1.9 至 2.8 秒内骨盆高度最高 16.24 cm。并行离屏录制时曾出现一次倒地反弹，本次三次独立采样未复现。单独录制的 92 帧原速、半速无声预览位于 `Saved/LabSentryReel/`，不纳入 Git。
- 编译仍有既有 CS8604，离屏日志可见初始化期间两条 `LogAutomationTest: Error: Condition failed` 和找不到 RecastNavMesh 的警告。测试使用引擎输入、受控站位及死亡请求，未测真人键鼠、实际混音、双房间全流程、打包或 macOS。

## 2026-12-16 · 右手切换武器动画

[切换动画](../../Script/OFFAIR/MotionLabEquip.cs) 仅在沙盒 3C 测试场生效，[按键和中断规则](../engineering/first-person-motion.md) 已同步。没有改地图、蓝图、共享资产、配置或依赖。

- Windows UE 5.8.3 托管编译成功。[3C 离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 250/250 项通过，保存 44 张截图。[双房间副本角色回归](../../Tools/unreal/validate_player_presentation.py) 14/14 项通过。
- 数字键从 HUSH 切到飞刀、轮盘从飞刀切回 HUSH，逐帧可见性依次为旧武器、两者均隐藏、新武器。左右手挂点、右腕下降和回位、左手稳定性、弹量、移动和视角输入均已核对。还覆盖快速改选、同槽重选、投掷与换弹中断、持续按住左键。
- 初测发现松开数字键同帧死亡会在复活后再次选择旧槽位。改为持续采样按键边沿，在保持按键状态的同时清除切换动画。临时诊断重复三轮均保持空手，回归脚本保留此检查。另用临时脚本做 13 项无渲染检查，覆盖切换时接入监控后返回、持续瞄准、换弹中连续改选及拔出途中重置。
- 原速、半速无声预览来自 115 张 UE 离屏渲染帧，保存在 `Saved/LabSwitchPreview/`，不纳入 Git。预览录制后修正了复活按键处理，动作曲线未再调整。日志仍有既有的 CS8604、初始化前两条 `LogAutomationTest: Error: Condition failed` 和 VSM 队列警告。使用引擎输入和固定站位，未测真人键鼠、实际混音、双房间完整通关、打包或 macOS。

## 2026-12-16 · 举起信号钥匙时保持右手持握

仅调整独立测试场的[手部表现](../../Script/OFFAIR/MotionLabPresentation.cs)。左手举起时，右手继续握持已装备的飞刀或 HUSH。原有接入按键和动作占用规则不变。未改地图、蓝图、共享资产、配置或依赖。

- Windows UE 5.8.3 托管编译成功。[3C 离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 236/236 项通过，保存 44 张截图。[双房间副本角色测试](../../Tools/unreal/validate_player_presentation.py) 14/14 项通过，保存 6 张截图。
- 静止时从直视前方转向摄像头，连续 0.5 秒逐帧检查右手挂点、模型可见性和相对镜头的腕部高度。飞刀组最大下移 0.044 厘米，HUSH 组未低于起始高度，两组掌心挂点均保持对齐。画面见 `Saved/LabPIE/reader-blade.png` 和 `Saved/LabPIE/reader-hush.png`。
- 持刀时核对超距、蹲姿、移开视线、Q 接入与返回。扫描时按左键未投掷、未消耗弹药，摄像头内死亡和目标失效后均恢复本体控制。
- 仍见既有 CS8604、引擎初始化前的 `LogAutomationTest: Error: Condition failed` 和 VSM 队列警告。本次使用引擎输入和受控站位，未测真人键鼠、完整双房间通关、打包或 macOS。

## 2026-12-16 · 自动举起信号钥匙，单按 Q 接入

独立沙盒的 [摄像头交互](../../Script/OFFAIR/MotionLabSignal.cs) 和 [3C 操作说明](../engineering/first-person-motion.md) 已同步。仅改测试场逻辑、表现和验证，未改地图、蓝图、二进制资产、配置和依赖。

- Windows UE 5.8.3 托管编译成功。[渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 228/228 项通过，保存 42 张截图。已验证未拾取、自动举起、视线移开与道具恢复、遮挡和恢复、左键无效、蹲下单按 Q 接入、鼠标转向、面板开闸、Q 返回、重连、死亡与目标失效。遮挡只在 PIE 副本临时移动闸门，随后恢复。
- 站在世界 X 220、Y 0 处看向镜头，超过 29 米时设备可见，显示超距提示且 Q 不接入。保持 Q 并将测试角色移至 X 350、Y 0，恢复连线但不自动接入，退回原位连线消失，仍举着设备。实机对照见 `Saved/LabPIE/camera-far.png`、`camera-near.png`、`camera.png` 及 `camera-low.png`。
- 临时运行 [双房间角色验证](../../Tools/unreal/validate_player_presentation.py) 的 14 项检查和 2 项隔离检查。双房间副本开场单按 Q 后，监控状态、学习记录、信号钥匙、尝试编号和测试模式不变。临时脚本与预览不纳入 Git。
- 开发期间一次并行录制时冲刺左腕高度极值相差 1.21 厘米，超过原 1 厘米阈值。停止录制后沿用原标准复测，最终版冲刺两组腕部高度极值差分别为 0.01 和 0.04 厘米。仍见已有 CS8604、初始化前两条 `LogAutomationTest: Error: Condition failed` 和开发期间的 VSM 队列警告。使用引擎输入与固定站位，未测真人键鼠、完整双房间通关、打包或 macOS。

## 2026-12-16 · 测试场无限备弹与换弹动画

仅在独立沙盒的 3C 测试场接入 [换弹模块](../../Script/OFFAIR/MotionLabReload.cs)、双手动作、弹匣显示、HUD 与物品轮盘。按键和状态规则见 [3C 说明](../engineering/first-person-motion.md)。未改地图、蓝图、二进制资产、配置和依赖。

- Windows UE 5.8.3 托管编译成功。[3C 渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 213/213 项通过，保存 40 张截图。覆盖默认有限、两份地面补给、提前换弹、备弹不足、无限模式切换与还原、打空自动换弹、持续按键、换弹中输入屏蔽、切换道具与死亡中断、监控按键隔离。引擎按键与固定站位测试，未代替真人手感验证。
- 首轮预览发现相机组件继承 0.3 倍缩放，第一人称弹匣被裁切。已将弹匣按手部网格尺度放置，并检查旧匣旋转下落、新匣与左手同屏、回位后两者隐藏。截图见 `Saved/LabPIE/reload-drop.png` 和 `Saved/LabPIE/reload-in.png`。旧匣离开画面即隐藏，无场景落地碰撞。
- 在 `Saved/LabReloadControl` 临时扩展 [双房间角色表现验证](../../Tools/unreal/validate_player_presentation.py)，原有 14 项和 2 项隔离检查均通过。在双房间副本的初始状态按 I、R 后，弹量、持有状态、工具槽和尝试编号保持不变，相机下无测试弹匣组件。
- 本机 `Saved/LabReloadPreview/OFFAIR-Hush-Reload.webp` 由 61 帧实机画面按 0.72 倍速封装，首尾停顿，展示剩余 2 发时按 R。临时脚本和预览不纳入 Git。
- 仍见已有 CS8604 和初始化前两条 `LogAutomationTest: Error: Condition failed`。未验证真人键鼠、音效听感、完整双房间通关、打包及 macOS。

## 2026-12-16 · HUSH 右手姿态和第一人称光迹

仅在独立沙盒调整测试场 HUSH 的画面位置、手臂和手指姿态、光迹起点。未改地图、蓝图、模型、配置、扩散或命中判定。

- Windows UE 5.8.3 托管编译成功。[3C 渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 189/189 项通过，保存 38 张截图。站立持握时模型前端中心位于距画面左边缘 61.4% 宽度、距上边缘 58.1% 高度的位置。开镜时检查模型与右腕居中、拇指与食指分离。复查左手蹲行和冲刺、轮盘、监控、死亡及重试。
- 分别按第一人称和场景视野投影模型前端与光迹起点。一次开镜、两次未开镜，在特效出现时和约 0.022 秒后各取样一次。6 次投影距离以半屏宽度归一化，保留六位小数均为 0。实机帧见 `Saved/LabPIE/pistol.png`、`range.png`、`pistol-light.png`。
- [双房间角色表现](../../Tools/unreal/validate_player_presentation.py) 14/14 项通过，保存 6 张截图。使用引擎输入与固定站位，未测真人键鼠、完整双房间通关、打包或 macOS。仍见既有 CS8604、引擎初始化前两条 `LogAutomationTest: Error: Condition failed` 和测试场 VSM 队列溢出警告。
- 本机 `Saved/LabGripPreview/OFFAIR-Hush-Pose.webp` 由 61 帧离屏实机画面封装，按游戏时间的 0.48 倍速回放，持握、开镜、恢复与光迹处加停顿。预览和临时脚本不纳入 Git。

## 2026-12-16 · 测试场物品轮盘与 HUSH 视野

仅更改独立沙盒的 Motion Lab 托管逻辑、HUD、[3C 检查](../../Tools/unreal/validate_motion_lab.py)和说明。未改地图、蓝图、模型、配置或依赖。

- Windows UE 5.8.3 托管编译成功。3C 渲染离屏 PIE 183/183 项通过，保存 37 张截图。短按 Tab 的帮助页见 `Saved/LabPIE/help.png`。长按时检查三个方向、中心取消、锁定、飞刀待回收、松开确认、视角锁定与恢复、点击屏蔽、监控和持键死亡。复查左手步态和右手挂点。
- HUSH 站立时开镜视野 67°，松开恢复 95°。测试在画面特效消失前读取末端相对准星的位置，以半屏宽度归一化。完全开镜采样位于中心，未开镜两次采样分别为 `(-0.01950, -0.00972)` 与 `(-0.01982, 0.01506)`，均落在当次准星范围内。首轮按固定延时采样，一次未找到短时特效，随后改在弹量变化帧读取并重跑全套。
- [双房间角色表现](../../Tools/unreal/validate_player_presentation.py) 14/14 通过。使用引擎输入、固定站位、受控死亡和短时慢放，未测真人键鼠、完整双房间通关、打包或 macOS。仍有既有的 CS8604、启动时两条 `LogAutomationTest: Error: Condition failed`，测试期间见 VSM 队列溢出提示。
- 本机 `Saved/LabGearPreview/OFFAIR-Gear.webp` 由沙盒 95 帧实机画面封装，展示划选、切换、开镜和恢复。按游戏时间播放，在首尾及 HUSH 选中时加停顿。预览和临时脚本不纳入 Git。

## 2026-12-16 · 测试场 HUSH 右手持握与左手步态

仅改独立沙盒。后场展台保留场景中的 SIMULATOR 标牌，运行时展示 HUSH。未改地图、蓝图、原有飞刀网格、角色资源、依赖或 Cook 配置。

- Windows UE 5.8.3 托管编译成功。[3C 渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 最终 153/153 通过，保存 30 张截图。检查共享展示网格、右手挂点、空弹、两份地面补给、装备互换、聚焦、监控与死亡清理。首轮长按左键时计数重复减少，改用新按下事件并全程跟踪输入后复测，持续按住约 0.42 秒只扣一次。
- 同一跑道分别空手、持 HUSH 采样完整步幅。左腕相对镜头的三轴极值逐项对照，本次最大差值为蹲行 0.04 cm、冲刺 0.09 cm。左手除拇指外四指的弯曲投影在两种装备状态下均一致，精度 0.01 cm。持握时右前臂与腕至中指根方向的最大夹角分别约 4.61°、4.22°。参考 `Saved/LabPIE/pistol-sneak.png`、`pistol-sprint.png` 和 `range.png`。
- 额外采集 93 帧游戏画面，按游戏时间间隔封装 `Saved/LabHush/OFFAIR-Hush.webp`，展示蹲行、起身和冲刺，首尾留停顿。预览和临时脚本仅留本机。[沙盒双房间角色表现](../../Tools/unreal/validate_player_presentation.py) 14/14 通过。
- 使用 UE 注入输入、指定站位和受控死亡，未覆盖真人键鼠、完整双房间通关、打包或 macOS。空音频设备下确认 0.24 秒音效资源可加载，未试听实际混音。仍有原有的 `RegionLoopDirector.cs` CS8604、启动时两条 `LogAutomationTest: Error: Condition failed` 和测试场 VSM 队列溢出警告。

## 2026-12-16 · 测试场飞刀准备、出手与收手

本轮替代下方旧记录中的右键姿势和高弧线。仅改沙盒 3C 动作、飞行和测试。保留一把道具和手动回收，未改本体、地图、蓝图、网格或依赖。

- Windows UE 5.8.3 托管编译成功。[3C 渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 129/129 通过，保存 26 张截图。检查右键准备和松开、上下看 55°、直接点击、准备后点击、手中与场景显示交接、手指张开、收手、回收、准备时切换装备、出手前死亡与飞行中死亡。对照 `Saved/LabPIE/blade-focus.png`、`blade-windup.png` 和 `blade-arc.png`。
- 同一闸门站位，首次观察到道具离手至命中约 0.225 秒，弧线中段采样 Z 约 188.7 cm，闸门接触点 Z 约 166.1 cm。出手后才移入路径的训练靶可以拦截。闸门跟随、侧墙饰板、地面和离线靶停留均通过。
- 另在沙盒离屏慢放采集 81 帧，按游戏时间间隔封装本机 `Saved/LabClip/OFFAIR-throw.webp` 和 `OFFAIR-throw-slow.webp`，前后依次为右键准备后出手和直接出手，片段首尾留停顿。两次均停在闸门上。未将临时脚本和预览纳入 Git。
- [沙盒双房间角色表现](../../Tools/unreal/validate_player_presentation.py) 14/14 通过。使用引擎输入、指定站位和慢放，未覆盖真人操作、全部双房间流程、打包或 macOS。仍有既有的 CS8604、启动时两条 `LogAutomationTest: Error: Condition failed` 和测试场 VSM 队列溢出警告。

## 2026-12-16 · 测试场右腕和右键构图

调整沙盒 3C 持飞刀时的本地手臂、拇指和道具位置。未改地图、蓝图、共享网格、本体工程或飞行和回收逻辑。

- Windows UE 5.8.3 托管编译成功。[测试场渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 120/120 通过，保存 25 张截图。右腕偏角按肘到腕、腕到中指根部两向量的夹角计算。临时对照采样中，改前平视约 38°、低头 55° 约 76°。本轮平视、聚焦上下看 55°、蹲下及持物冲刺各采样约 9.9°。角度只衡量两段骨骼方向，不代表所有手指都有接触约束。
- 同机位核对 `Saved/LabPIE/blade.png` 和 `blade-focus.png`。按右键后连续 0.35 秒采样 14 次，依第一人称水平视野投影，刀尖从画面宽度的 76.5% 处移至 77.6%，未扫过准星。松开后恢复到 76.5%，场景视野回到 95°。切换道具、飞行、命中停留、取回和死亡复位也通过。
- [沙盒双房间角色表现](../../Tools/unreal/validate_player_presentation.py) 14/14 通过。测试使用引擎注入输入、固定站位和慢放，未覆盖真人操作、完整双房间通关、打包或 macOS。仍有既有的 CS8604、启动时两条 `LogAutomationTest: Error: Condition failed` 和测试场 VSM 队列溢出警告。

## 2026-12-16 · 测试场飞刀轨迹和命中停留

仅调整沙盒 3C 测试场的可回收道具。通过 UE 生成独立的 `SM_LabSignalBlade`，共 1440 个三角面、5 个材质槽。未重建地图或修改蓝图、共享模型和本体。

- Windows UE 5.8.3 托管编译成功。[3C 渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 111/111 通过，保存 25 张截图。闸门测试中，飞刀世界高度依次采到约 199、278 和 166 cm。命中闸门后随门上升。另一轮在出手后才将训练靶移入弧线，飞刀先接触训练靶并停下。
- 检查手持与场景网格一致、侧墙饰板优先于背后墙体、地面停留、训练靶表面停留、手动回收、飞行途中死亡及重置。对照本机 `Saved/LabPIE/` 下的 `blade.png`、`blade-arc.png`、`blade-gate.png` 和 `blade-panel.png`。高处命中会保留原位，可能超出拾取范围。
- 使用引擎注入输入、固定站位及慢放，未验证真人操作、完整双房间通关、打包或 macOS。仍有既有的 CS8604、引擎启动时两条 `LogAutomationTest: Error: Condition failed` 和测试场 VSM 队列溢出警告。

## 2026-12-16 · 测试场潜行暗角、手腕与设备拇指

只改沙盒测试场的第一人称表现。右手持物保留原姿势，未改地图、共享模型、蓝图、玩法规则或本体。

- Windows UE 5.8.3 托管编译成功。[3C 渲染离屏 PIE](../../Tools/unreal/validate_motion_lab.py) 94/94 通过。平视冲刺采样中，双手腕到中指根部的方向与前臂方向最大偏差 5.87°。拾取设备、抬头和蹲下时检查了左拇指末节指向面板且向下弯。对照同一机位的 10 种临时握姿后调整手指轮廓。此处没有绑定按钮接触点。
- 检查本机 `Saved/LabPIE/` 下的 `camera.png`、`camera-low.png`、`feed.png` 和 `camera-return-low.png`。蹲下时四周渐暗，监控中消失，返回仍蹲伏时恢复。另用同一蹲姿机位对照改动前后的 960 × 540 截图，左右边缘采样的 RGB 值约降 35%，上下约降 25%，中心两处采样各通道差值不超过 2。
- [旧双房间角色表现](../../Tools/unreal/validate_player_presentation.py) 14/14 通过。验证使用引擎注入按键、指定站位和慢放，未覆盖真人操作、全部动作帧、完整双房间通关、打包或 macOS。仍有既有的 CS8604、引擎启动时两条 `LogAutomationTest: Error: Condition failed` 和测试场的 VSM 队列溢出警告。

## 2026-12-16 · 测试场握拳与持物

本次只调整沙盒第一人称程序化姿态、道具挂点和测试。未改本体、地图、角色模型、物品数量、互动规则或按键。

- Windows UE 5.8.3 托管编译通过。[测试场专项](../../Tools/unreal/validate_motion_lab.py)渲染离屏 PIE 87/87 通过。检查双手四指的弯曲和恢复、持物跑步时空手握拳、切换后松手、接入监控隐藏、取回后再显示。对举起、抬头、奔跑、聚焦、蹲下和回收等站位，验证道具在相应手骨下，局部位置每轴偏差小于 0.25 cm。截图见本机 `Saved/LabPIE/sprint-equipped.png`、`blade.png`、`blade-focus.png`、`camera.png`。旧双房间[角色表现回归](../../Tools/unreal/validate_player_presentation.py) 14/14 通过。
- 期间两个沙盒编辑器发生热重载冲突，离屏画面曾出现旧任务 HUD。核对界面源文件内容不变后重新编译，复查截图已显示测试场 HUD。仍有启动时两条既有 `LogAutomationTest: Error: Condition failed` 和编译 CS8604 警告。测试采用模拟键鼠与指定站位，不能证明所有动画帧均无穿插，未验证实体键鼠、打包和 macOS。

## 2026-12-16 · 测试场按住 Shift 奔跑

仅 `Lvl_3C_Test` 改为按住任一 Shift 奔跑，松开最后一个 Shift 后平滑减速。Tab 按键表同步更新。双房间地图保留点按切换。本次未改地图、蓝图或输入配置。

Windows UE 5.8.3 托管编译和测试场窗口热重载完成。[测试场](../../Tools/unreal/validate_motion_lab.py)离屏 PIE 72/72 通过，覆盖短按不锁定、先按 Shift 再前进、前进中按右 Shift、左右键交替、滑行、蹲行和复活。持续按 W 时，速度上限从 420 升到 740 cm/s，松开两侧 Shift 后恢复 420 cm/s，视野恢复约 95°。[双房间移动回归](../../Tools/unreal/validate_body_motion.py) 41/41 通过。测试采用 UE 模拟按键，未做实体键鼠、打包或 macOS 验证。编译仍有既有 CS8604 警告，两次离屏启动均记录两条既有 `LogAutomationTest: Error: Condition failed`。

## 2026-12-16 · 测试场步态、翻越和背后击倒

本轮限于沙盒运行时代码、[动作测试](../../Tools/unreal/validate_motion_lab.py)和[移动说明](../engineering/first-person-motion.md)。未重存地图、基础蓝图或角色资产。Windows UE 5.8.3 托管构建通过。

- `Lvl_3C_Test` 渲染离屏 PIE 67/67 通过。按 W 在平直路面采样，蹲行 260 cm/s，奔跑 740 cm/s。镜头高度峰谷差依次约为蹲行 0.23、步行 0.81、奔跑 3.00 cm，测试期间控制器俯仰和偏航无漂移。双腕高度差的变化范围分别约为 4.44、16.03、28.74 cm。检查了本地肩线相对镜头的高度、右手食指一段骨节长度和左右手交替摆动。
- 翻越包含伸手、撑压、通过、动作中重置，攀上包含抬手与落点。站立、正面和侧面不能击倒，转动无人机后按实际背向判断。验证了接触前不记为离线、机身下沉、重复按键、完整收手、Backspace、死亡和目标销毁后的移动与转向恢复。截图见本机 `Saved/LabPIE/` 下的 walk、sprint、low-walk、vault、vault-push、climb、takedown、takedown-contact。
- 旧沙盒双房间[移动回归](../../Tools/unreal/validate_body_motion.py) 41/41 和[角色表现回归](../../Tools/unreal/validate_player_presentation.py) 14/14 通过。后者起初两次未能起跑。记录到高分辨率截图后，编辑器继续计时而游戏时钟停在 6.229 秒，模拟 Shift 的按下与释放落在同一游戏时刻。改用游戏时间等待截图后恢复与按键释放，保留原来的速度、双手交替、指节长度、手掌方向和死亡清理断言。
- 三次最终 PIE 启动仍各有两条既有 `LogAutomationTest: Error: Condition failed`，托管编译仍有 `RegionLoopDirector.cs` 的 CS8604 警告。以上测试使用模拟键鼠输入和受控站位，未做实体键鼠长时间手感评估、声音试听、完整剧情通关、打包或 macOS 验证。

## 2026-12-16 · 独立 3C 测试场

在 OFFAIR_Sandbox 新建 `/Game/OFFAIR/Levels/Lvl_3C_Test` 和两张子蓝图。见[场地与按键](../engineering/first-person-motion.md)。本次未保存旧地图、修改默认地图或添加打包入口。测试场复用沙盒内的运行时与基础资源，专用行为由地图导演实例的 MotionLab 开关启用。

- Windows UE 5.8.3，锁定工具链下托管构建通过。编辑器生成地图并编译两张子蓝图。[新图专项](../../Tools/unreal/validate_motion_lab.py) 渲染离屏 PIE 44/44 通过，检查角色、奔跑与滑行、低顶碰撞、翻越与中断、攀上、跳跃、训练靶交互、成对拾取、鼠标控制监控、闸门、回收与有限补给、死亡和设备失效后归还视角、旧尝试隔离及整场复位。结果和截图位于本机 `Saved/LabPIE/`。
- 沙盒原双房间[移动回归](../../Tools/unreal/validate_body_motion.py) 41/41 通过。两次启动在引擎初始化前均记录两条 `LogAutomationTest: Error: Condition failed`，原因未定位。托管编译仍有 `RegionLoopDirector.cs` 的 CS8604 警告。
- 自动化包含固定站位和 UE 模拟输入。未用真实键鼠从头走完，未试听音效、重跑完整双房间剧情、验证打包或 macOS。手测时请从 Player Start 出生，分道体验后用 Backspace 重置，再检查按键和镜头是否恢复。

## 双房间地图的 Shift 切换奔跑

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
