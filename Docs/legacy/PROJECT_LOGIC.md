# 界隙 BeyondSight：项目逻辑说明

更新时间：2026-11-25 12:30（Asia/Shanghai）。本文描述当前代码与 GDD 的对应关系。画面为占位，不代表美术定稿。
2026-11-25 的改动：第 3 节补了默认难度缩放后的实际数值；第 5、6、9 节按当天的代码更新；数值现在集中在 `RulesConfig.cs`。逐条核对结果见 `Docs/VERIFICATION_LOG.md`，平衡模拟见 `Docs/BALANCE_SIM_2026-11-25.md`。

## 1. 游戏概述
《界隙 BeyondSight》是一款 PC 东方仙侠风格的机器文明塔防游戏。玩家在三条路线之间布置守卫，并用有限的裂隙能量把敌人从一条路线重定向到另一条路线。设计依据：内部 GDD《界隙_SpatialJoy2026_内部游戏设计说明》（私有文档，未随本仓库公开）。

## 2. 核心循环
1. 准备阶段：选择守卫类型，在守卫位预览，确认部署（扣水晶）。可以移动守卫（耗水晶，首次免费的升级在规则层已有开关，UI 未做）。
2. 潮汐（战斗）阶段：敌人从三条路线（L、M、R）入口向核心推进。守卫自动瞄准并开火。玩家可以激活裂隙，把经过入口节点的敌人改道到出口节点。
3. 结算：清完一波后补充水晶和裂隙能量，进入下一个准备阶段。
4. 结局：清完 4 波为胜利；核心生命值归零为失败。

## 3. 规则数值（Standard 难度，游戏里实际跑的值）
- 默认难度是 Standard。`GameState.ApplyDifficulty` 会把 `RulesConfig` 的默认值一次性缩放并写回配置，所以实际运行的是第三套数字：伤害 ×1.2，敌人数 ×0.65，速度 ×0.9，起始水晶改写，清潮奖励 ×1.1。完整对照表（GDD / `RulesConfig` 默认值 / 实际值）在 `Docs/VERIFICATION_LOG.md` 的 N1。以哪一套为准是待用户决定的事项（`Docs/OPEN_DECISIONS.md` 第 6 项）。
- 核心生命值 100。起始水晶：`RulesConfig` 里是 90，Standard 缩放后实际 150。击杀 +3 水晶（GDD 写的是击杀不额外发奖），波次奖励 `WaveDef.rewardCrystal` ×1.1。
- 守卫耐久 260（Standard 缩放后；GDD 写的是 100）。
- 守卫位 6 个（`Battlefield.Slots`）：0 左前外侧、1 左中内侧、2 中前左、3 中前右、4 右前外侧、5 右中内侧。
- 守卫类型（括号里是 Standard 难度下的实际伤害；`RulesConfig` 默认值是 22 / 40 / 8）：
  - 震弩（bolt）：水晶 40，伤害 22（26.4），间隔 1.5 s，射程 5.5，范围伤害半径 1.2。
  - 贯甲弩（piercer）：水晶 50，伤害 40（48），间隔 1.8 s，射程 7.0，无视 50% 护甲。
  - 掌霜仪（frost）：水晶 35，伤害 8（9.6），间隔 1.2 s，射程 5.5，减速 35%，持续 2 s。
- 敌人（速度是 `RulesConfig` 值，运行时 ×0.9）：
  - 疾影（runner）：生命 50，速度 1.6，护甲 0，核心伤害 1。
  - 甲卒（armored）：生命 160，速度 0.85，护甲 0.45，核心伤害 3。
  - 掷矛者（spearman）：生命 90，速度 1.0，护甲 0.1，核心伤害 2，矛程 3，矛伤 12，间隔 3 s。
  - 断界将（break_general，Boss）：生命 1200。当前 `bossBattleEnabled = false`，未进入战斗。
- 所有普通敌人都会在 4.5 范围内停下攻击守卫（甲卒每 1.9 s 5 点，疾影每 1.5 s 3 点，前摇 0.35 s）；掷矛者用上面的 GDD 数值（前摇 1.2 s）。GDD 写的是只有掷矛者攻击守卫。这一条现在是一个开关：`RulesConfig.minionMeleeEnabled`，**默认开，等于原来的行为，是临时基线**，等用户决定（`Docs/OPEN_DECISIONS.md` 第 6-乙项）。
- 核对出一个事实：掷矛者射程 3.0，而六个守卫位到最近车道的距离是 3.14–3.81，所以在这张地图上掷矛者够不到任何守卫。
- 上面这些数值（守卫、敌人、波次、经济、裂隙、难度缩放、小兵近战、出怪节奏、目标粘滞）现在全部在 `RulesConfig.cs` 一个文件里。没有集中的还有强化的常量和 Boss 的时间常量。`RulesConfig` 的文件头和每个相关字段都标着"TEMPORARY BASELINE - NOT A DECISION"。
- 平衡模拟（[SIM]，不是试玩）的结论：现在这套数值下只要部署守卫就 100% 获胜，每局都放满 6 个守卫；GDD 表格不防守也能赢。详见 `Docs/BALANCE_SIM_2026-11-25.md`。
- 波次：4 波，时长 40 / 45 / 50 / 55 秒。`RulesConfig` 默认数量是 18 / 16+8 / 18+10+8 / 22+12+10，Standard 缩放后实际是 12 / 10+5 / 12+6+5 / 14+8+6。车道目前由种子随机数决定（待定是否改为设计好的序列）。

## 4. 裂隙规则
- 节点 6 个：L1（左路 s=5.1）、L2（左路 s=17.6）、M1（中路 s=2.6）、M2（中路 s=14.5）、R1（右路 s=5.1）、R2（右路 s=17.6）。
- 允许的有向配对只有四组：L1→M2、M1→L2、R1→M2、M1→R2。非法配对可以选，但激活会被拒绝。
- 每次激活耗能 2，持续 6 s，冷却 18 s（从激活起算）。同一时间只允许一个链接。
- 能量上限 4。战斗中每 12 s 回复 1 点（只在战斗时间内计时）。每波结算时补到至少 3。
- 同一链接中，每个敌人只能经过一次（`visitedLinkSerial`）。被重定向的敌人保留生命和状态。
- 每波只能使用一次紧急封门（U09 升级后可用）。

## 5. 升级（U01–U12，规则层有开关，UI 未做）
- U01 霜触导电（frost chain）、U02 护甲回响、U03 折返弹道、U04 伏击首击、U05 凝霜余径、U06 落雷余波、U07 蓄势炮、U08 守卫换防、U09 紧急封门、U10 裂隙回收、U11 破阵标记、U12 共鸣接力。
- 规则层没有“选择升级”的命令。当前只能由代码设置开关。选择方式待用户决定（`Docs/OPEN_DECISIONS.md` 第 1 项）。
- 2026-11-25 新增一个**界面原型**（`Runtime/Battle/UpgradeCatalog.cs`、`UpgradePanel.cs`），默认关闭，带 `-bsUpgradeProto` 启动才出现。它显示三张卡（GDD 的名称和数值），可以选、可以确认，但确认之后不会打开任何规则开关，只在日志里记一行。卡片的前提条件和抽取规则是原型自己的假设，没有经过用户确认。

## 6. 代码结构
- `UnityProject/Assets/_Game/Runtime/Core/Rules/`：纯 C# 规则核心，命名空间 `BeyondSight.Core.Rules`，无引擎依赖（asmdef `BeyondSight.Core`）。数值集中在 `RulesConfig.cs`。
  - `GameState`：全部规则状态与结算。`GameCommand` 与 `CommandFactory`：所有玩家操作都通过命令进入，命令按 (runId, phaseId, commandId) 幂等。`EventLog`：只追加的事件日志。`Battlefield` 与 `RulesConfig`：地图与数值。`SaveData`、`SeededRandom`：存档与随机数。
- `Runtime/Battle/BattleController.cs`：表现适配层，命名空间 `BeyondSight.Battle`。负责输入、IMGUI 界面、胶囊敌人、塔的旋转与开火、投射物、结果面板。它只读取 `GameState` 与 `EventLog`，只通过命令修改规则。
  - 2026-11-25：裂隙提示、节点名、拒绝提示都加了深色底板（`HudDraw.cs`）；入口和出口之间有联结预览线；暂停键在右上角；改变资源的命令在日志里各带一行当时的余额。
  - 脚本玩家（`-bsAuto`）的日志和截图一律标 `[AUTO]`。`-bsAutoNoDeploy` 让脚本不部署守卫，用来跑失败路径。
- `Runtime/Boot/`：`BootEntry`（运行时组装，灯光默认值主光 1.15 / 环境光 0.45 / 天空曝光 0.75）、`WorldBuilder`（加载环境 FBX）、`WorldMap`（规则坐标到世界坐标）、`ShotRunner`（截图模式：截图名可以带状态门控，每张图写一个同名 `.json` 元数据，已经含有 PNG 的目录拒绝写入）。
- `Editor/`：材质构建、项目设置、Player 构建（`BootBuild` 在 exe 旁边写含 Git SHA 的 `build_info.txt`）、`ArtImportPostprocessor`。
- `Tests/EditMode/`：29 个规则测试（2026-11-25：原有 22 个，加 `RulesConfigTests.cs` 里的 7 个，覆盖近战开关、击杀奖励，并把当前实际数值钉死）。asmdef 不引用 `BeyondSight.Runtime`，所以适配层目前没有 EditMode 测试。
- `Tools/`：`unity_build.ps1`（只在互斥锁下构建）、`player_run.ps1`（直接启动已有的构建）、`unity_tests.ps1`（EditMode 测试）、`unity_lock.ps1`（单 Unity 进程互斥）、`csc_precheck.ps1`（Roslyn 编译预检，不启动 Unity）、`build_and_shoot.ps1`（构建并截图；战斗运行不用它）、`blender/`（建模脚本）、`py/`（布局数据、曝光测量、REF 并排图）、`sim/`（无界面的平衡模拟器，跑在纯 C# 规则核心上，用 Unity 自带的 Mono，不启动编辑器；结果是 [SIM] 证据，存在 `Evidence/Balance*/`）。

## 7. 坐标与比例
- 1 单位 = 1 m。Blender 中 Z 向上。
- 规则坐标 = GDD 归一化坐标 ×10。`WorldMap.S = 1.6`，世界 x = 规则 x × S，z = 规则 y × S。
- 核心位于规则坐标 (0, −10)。三条路线从 y=10 的入口走到核心。

## 8. 规则核心的不变量（测试覆盖）
- 部署事务：确认扣费一次；重复确认不重复扣费；取消不扣费；水晶不足被拒绝；战斗中不能部署。
- 裂隙：只在战斗中可用；非法配对被拒绝且不扣能量；冷却期间不能激活；每个敌人每个链接只过一次。
- 结算：每波奖励只发一次；失败只结算一次并冻结；同一种子产生相同日志；Boss 运行只产生一个结局。

## 9. 尚未实现或未验证
- 人工试玩：没有人工试玩记录。所有战斗证据都来自脚本（`[AUTO]`）。
- 敌人与 Boss 模型：胶囊占位。Boss 预警、警报、音效都未做。
- 升级：只有界面原型，没有接入规则。
- 胜负路径：Victory 和 Defeat（核心归零）都各有一次 `[AUTO]` 运行（2026-11-25，`Evidence/Battle06`、`Evidence/Defeat02`）。"再来一局"按钮存在，但重置是否干净没有人工验证过。
- 结算面板和暂停面板是半透明框，小字偏淡；部署预览的幽灵很淡；对局结束后联结线会留在画面上。
- 中文字体是系统字体的临时方案。
