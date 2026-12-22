# Auto Level-Up & Smart Auto-Equip / 智能自动加点与一键分装

> **v2.3.3 终极细节打磨 / POLISH v2.3.3**：补标 `RecoilGloves_Item`（`W_BURST,RANGED_ONLY`）并在 `ScoreAccessory` 中对纯连射饰品增加 `!UsesBurst` 硬拦截（未持连射武器时绝不再误穿精英背包/后坐力手套）；强化 `SwordAndShield` 风格严格排除双手武器并同步先锋阿贝拉德 `PrimaryWeaponStyle` 为 `SwordAndShield`，确保盾牌精通先锋稳拿单手武器+盾牌。
>
> **v2.3.2 重磅升级 / UPDATE v2.3.2 — 全员内置 Revan619 v1.7 不公（Unfair）1–55 级逐级精准 BD + 百宝袋无限制免疫！**
> - **全 26 套内置 BD 升级为 1–55 级逐级精准配装（`LevelPicks`）**：完整接入 **[Revan619 v1.7 (DLC4) Unfair Builds](https://docs.google.com/spreadsheets/d/1rskX4sYcNm6Wqt4rtm8EQqRR4__yrEuxCEzjwoKlHOY/edit)** 逐级表，覆盖全部 **17 名队友 + 4 套二阶备选预设 + 5 套主角预设**（共 26 套，100% 精准校验无遗漏词条）；彻底解决旧版优先级池导致阿洁塔前 15 级抢点多余武器/护甲专精的问题！同时新增职业槽 vs 通用槽防抢占机制与中途接管补点扫描（老存档中途启用也能平滑补齐关键核心天赋）。
> - **免疫 ToyBox「装备槽无限制」冲突 & 隐藏遗留槽自动救回**：移除《开拓者》引擎遗留的 4 个不可见槽位（`Glasses/Wrist/Belt/Shirt`），并在调用 `CanInsertItem` 前按 `BlueprintItemEquipment*` 子类严格白名单校验——即便玩家开启 ToyBox 忽略装备限制，也绝不再把头盔塞进隐藏槽或把普通货物装到身上，且一键分装会自动将已卡装备救回共享仓库并穿回正确槽位！
>
> **v2.3.1 热修复 / HOTFIX v2.3.1**：新增 `WeaponSetsUtils.IsWeaponSetVisible` 隐藏武器栏防护，彻底修复 DLC3 伊奥贡隐藏 Set 2 吞装备问题并**自动救回**已卡武器至共享仓库；同时从伊奥贡 `BisItems` 移除 1 级初始白板斧 `OmnissiahAxe_Mani_Item`。
>
> **v2.3.0 重磅升级 / MAJOR UPDATE v2.3.0 — 队友二阶职业双流派二选一 + v1.7 (DLC4) 配装与智能分装全面进化！**
> - **队友二阶职业双流派预设（二选一）**：新增 **「3. 队友二阶职业流派预设（二选一）」**，阿贝拉德、伊莉耶特、绮贝菈、伊奥贡 4 位队友可自由切换经典 / Revan619 v1.7 路线（存档自动兼容现有二阶职业；导入的 `rt-planner` 代码仍保持最高优先级）。斯特拉默认升级为帝皇导管灵能流，并支持 Set 1 双单手锤 + Set 2 双手锤。
> - **智能分装与 948 条语义词条深度体检**：新增 `GrenadeLauncher`、`TwoHandedHammer`、`MeltaAndOmnissianAxe` 风格与 `W_AREA` / `W_DUAL_MELEE` / `W_DUAL_PISTOL` 精准判定；支持索罗蒙单手霰弹+盾牌与副手榴弹发射器；清查修复 50 处蓝图误标/死词条及非拜死教/非刺客/非双近战/非灵能误穿问题，修复宠物不可洗点提示。
> - **特别鸣谢 [Revan619](https://docs.google.com/spreadsheets/d/1rskX4sYcNm6Wqt4rtm8EQqRR4__yrEuxCEzjwoKlHOY/edit)** 的 v1.7 (DLC4) 社区配装体系与 Nexus Mods 玩家 **`galedekarios`** 的分享反馈，以及持续鸣谢 **[AOIKAMI1](https://github.com/AOIKAMI1)**（Nexus: `DEATHBLUE1KAMI`）！
>
> **Language / 语言导航**：[简体中文](#简体中文) | [English](#english)
>
> **Links / 相关链接**：
> - **Nexus Mods（N 网发布页）**：[Auto Level-Up and Auto-Equip - Meta Builds (DLC1-DLC4) on Nexus Mods](https://www.nexusmods.com/warhammer40kroguetrader/mods/737)
> - **GitHub Releases 下载**：[点击前往下载最新版 (v2.3.3)](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases)

---

## 简体中文

一款专为 **《战锤40K：行商浪人》**（支持游戏 **v1.7.0+**，完整覆盖本体 + DLC1《虚空之影》+ DLC2《帝国法典》+ DLC3《无限藏馆》+ DLC4《亡者行军》）打造的内置 Unity Mod Manager 模组。集 **一键智能分装（含使魔协议 + 撤回快照）**、**直接导入 [rt-planner.pages.dev](https://rt-planner.pages.dev/) 配装代码（1–55 级逐槽精准复刻）**、全 17 队友 + 5 套主角困难/不公（Hard/Unfair）强力配装、外置可编辑 JSON 热重载与百宝袋（ToyBox）三层防卡死保护于一体。

### 核心功能

1. **一键智能分装（v2.3.0 深度语义体检升级！）**
   - **全游戏 948 条装备词条语义解析（`Builds/item_tags.json`）**：通过语言无关的描述 `Key` 读懂每件装备的真实词条效果，硬隔离 15 种职业专属技能（奔袭射击/灵能/导航者/冲锋/破绽/多面手/使魔/控制射击等）、武器专精（霰弹/爆弹/等离子/火焰/热熔/狙击/盾牌/榴弹发射器等）、双持近战/范围攻击与纯近战/纯远程限制，绝不把死词条或错配装给队友。
   - **三阶段闭环 + 首发 6 人组与使魔优先**：先穿护甲 → 再配齐主/副双武器栏与盾牌 → 最后读取每个角色**实际手持武器与已学职业**精准分配全身饰品与机械使魔 **协议芯片（`PetProtocol`）**；首发 6 人组优先，第二轮用仓库剩余装备武装替补席。
   - **32 套分装档案 + 全局最优分配 + 真·动态构筑感知**：内置 **32 套分装档案**（可编辑 `Builds/gear_profiles.json`，含 DLC4 斯特拉双单手锤 + 双手锤 `BluntHammer`/`TwoHandedHammer`、榴弹发射器 `GrenadeLauncher` 与热熔欧姆尼塞亚斧 `MeltaAndOmnissianAxe`），通过匈牙利算法全局最优分配；自定义 BD、`rt-planner.pages.dev` 导入与雇佣兵均可实时动态适配。
   - **五重防翻车护栏**：严格屏蔽 **离队/临时任务 NPC（防吞装备）**、**植入物（`Augments`）、腰带消耗品、货舱、任务锁定件与诅咒件（如光环装置 `HaloDevice`）**；纯手动点击触发，勾选设置自动持久化保存，自带 **一键「撤回上次分装（Undo）」** 与完整换装明细日志！
2. **原生导入 `rt-planner.pages.dev` 配装代码**
   - 在线配装器 **WH40K Rogue Trader Character Planner**（[rt-planner.pages.dev](https://rt-planner.pages.dev/)）生成的分享代码或完整 `?buildCode=...` 链接，现在可直接粘贴进 `Ctrl + F10` 面板（自带「粘贴」剪贴板按钮），纯离线精准解码。
   - 自动识别代码所属角色（主角或对应队友，含 DLC3 伊奥贡与 DLC4 斯特拉），也可手动套用到任意队友或自建雇佣兵；按 `(职业路径, 阶数, 槽位ID)` 实现 **1–55 级逐级逐槽精准复刻**，同时保留百宝袋防卡死保护与一键升满/后台自动升级。
   - 导入的配装单独保存在 `Builds/imported_builds.json` 中，随时可在队伍列表点击「还原」恢复默认内置配装，且更新 Mod 时不会丢失。
3. **双重触发模式（一键升满 + 后台自动）**
   - **一键自动升满**：在游戏内按 **`Ctrl + F10`** 打开面板，可对单个角色点击「升本阶 / 升满 / 洗点」，也可点击「一键升满全部队友（跳过主角）」或「一键升满全队（含主角）」。
   - **后台自动升级**：获取经验解锁新等级时，在非战斗、非对话过场、非读条状态下自动安全完成加点（支持分别开关队友、行商浪人主角与宠物/使魔，也支持单独排除任意队友）。
4. **内置版本高强度配装（全本体 + DLC1～DLC4 全部队友）**
   - **行商浪人（主角）内置 5 套顶级强力配装**（面板一键切换）：
     1. **贵族枪剑首席战士**（士兵 / 战士 / 狂信徒 → 首席战士 → 典范）
     2. **行刑者清屏战神**（刀锋舞者 / 战士 / 特工 → 行刑者 → 典范）
     3. **帝国贵族先手战略大师**（军官 / 特工 → 战略大师 → 典范）
     4. **暗影特工一击必杀刺客**（特工 / 战士 / 刀锋舞者 → 刺客 → 典范）
     5. **神圣力量·炎术大师灵能核爆流**（适配任意一阶职业 → 行刑者 / 战术专家 / 战略大师 / 监察官 → 典范）
   - **全 17 名队友完整预设**：阿贝拉德、阿洁塔、卡西娅、伊迪拉、帕斯卡、海因里希、婕伊、伊莉耶特、乌尔法、玛拉斋、**绮贝菈（DLC1）**、**索罗蒙（DLC2）**、**伊奥贡·操纵者（DLC3）**、**斯特拉·圣迹士（DLC4）**，以及隐藏队友因森蒂娅·库尔达、卡里戈斯·温特斯凯尔、残暴者乌拉隆，外加 6 套通用一阶职业模板（兼容雇佣兵与其他角色）。
   - **游戏内「推荐装备/武器/植入物」指引（v1.2.0 新增）**：全部 5 套主角、17 名队友与 6 套兜底模板均附带中英双语武器/护甲/饰品植入物推荐，主角方案下方直显，队伍列表点击右侧「装备」一键展开。
   - **全语言 100% 精准蓝图 GUID 匹配（v1.3.0 重大修复）**：内置全游戏 1,208 条精准蓝图 GUID 索引表（`Builds/en_feature_guids.json`），彻底摆脱对游戏英文回退包的依赖，简体中文/俄/德/法/日等任意语言客户端 100% 精准按构筑点出核心技能。
   - **外置 JSON 热重载**：打开 `Builds/builds.json` 即可自由修改任意角色的一/二/三阶职业路线、属性/技能/天赋优先级（支持英文名、中文名、蓝图名或 GUID），改完后在游戏内点击「重新加载配装」即时生效，无需重启。
5. **三层改属性防卡死保护（完美兼容 ToyBox 百宝袋）**
   - 每次选点均调用游戏原生 `CanSelect()` 校验，自动跳过已点满、已通过百宝袋提前获取或不满足前置条件的属性/技能/天赋。
   - 智能兜底评分避免在通用天赋槽里浪费点数去选无关的武器专家/专精。
   - **全灰死锁破除**：当使用百宝袋修改属性/技能（例如饮酒、医疗等）导致某个槽位所有选项全灰无法点击时，安全放行该死锁槽位，**无论自动升级还是手动升级都绝不会卡死**。
6. **高分屏自适应中英双语界面 & 细节打磨**
   - 自动跟随游戏语言切换，完全对齐游戏官方简中译名，支持面板右上角随时手动切换中文 / EN；全面自适应 1080p / 2K / 4K 与任意 UMM 缩放。
   - 后台自动升级或洗点后即时刷新地表与星图双 HUD 队友头像升级标及快捷栏新技能（绝不误关背包/角色面板）；队伍列表支持「全选 / 全不选」与单人勾选排除。

### 安装方法

1. 前往 [Releases 页面](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases) 下载 `AutoLevelUpPro_2.3.3.zip`。
2. 解压到《行商浪人》内置 Unity Mod Manager 目录（无需安装外部 UMM 工具）：
   ```text
   %USERPROFILE%\AppData\LocalLow\Owlcat Games\Warhammer 40000 Rogue Trader\UnityModManager\AutoLevelUpPro\
   ```
   确保 `Info.json`、`AutoLevelUpPro.dll`、`Builds\builds.json`、`Builds\gear_profiles.json`、`Builds\item_tags.json`、`Builds\en_feature_guids.json` 与 `Builds\rt_planner_map.json` 位于 `AutoLevelUpPro` 文件夹内。
3. 启动游戏并读取存档，按 **`Ctrl + F10`** 即可配置和使用（与 ToyBox 完全兼容）。

### 一键智能分装使用说明（v2.3.0）

1. 在非战斗状态下按 **`Ctrl + F10`**，下拉到 **「6. 一键智能分装」**（也可在上方第 5 区队伍列表对单个角色或宠物点 **「分装」**）。
2. 按需勾选：
   - **「替补席顺延分配仓库剩余装备」**：先给首发 6 人组 + 随行机械使魔分配全库最优装，再把剩下的装备分给替补席；
   - **「仅补空槽」**：保留角色身上所有已穿戴的装备，只把空着的槽位从仓库里自动补满；
   - **排除指定角色**：取消勾选第 5 区角色名字最左侧的复选框，一键分装会自动跳过该角色，不动他身上任何装备。
3. 点击 **「一键分装队友（跳过主角）」** 或 **「一键分装全队（含主角）」** 即可完成，点开 **「查看换装明细日志」** 可逐条查看每件装备的变更；如不满意，随时点 **「撤回上次分装」** 1 秒无损恢复原样！
4. 高阶玩家还可打开 `Builds/gear_profiles.json` 自定义任意角色的 `ArmorPreference`、`PrimaryWeaponStyle`、`SecondaryWeaponStyle` 与 `BisItems`（改完点「重新加载配装」免重启生效）。

### 导入 `rt-planner.pages.dev` 配装代码教程

1. 在 [rt-planner.pages.dev](https://rt-planner.pages.dev/) 配好主角或任意队友的加点后，点击网站上的 **Share / Copy Build Code** 复制代码或完整链接。
2. 回到游戏按 **`Ctrl + F10`**，找到 **「4. 导入 rt-planner.pages.dev 配装代码」** 区域。
3. 点击 **「粘贴」**（自动读取剪贴板，避免游戏内 Ctrl+V 失效），套用目标默认 **「自动识别代码所属角色」**（也可点击切换套用到指定队友或雇佣兵），可选填自定义备注名，最后点击 **「导入并应用」**。
4. 导入成功后，直接点击该角色的 **「升满」** 或等待后台自动升级，Mod 会严格按你导入的配装逐级点出每一级的一/二/三阶职业、属性、技能、能力与天赋；如需恢复默认内置配装，点击该角色右侧的 **「还原」**（或主角配装旁的 `×`）即可。

### 自定义配装教程（修改现有路线 / 新增主角预设）

打开模组目录内的 `Builds/builds.json`（推荐使用记事本、VS Code 或 Notepad++，以 **UTF-8** 编码保存），改完后无需重启游戏，直接在 `Ctrl + F10` 面板点击 **「重新加载 builds.json」** 即可即时生效！

#### 1. 怎么修改队友的预设？（换二阶职业 / 改属性、技能与天赋）
在 `CompanionBuilds` 中找到对应队友的键名（详见下方对照表），即可修改他的任意配装项：
- **`Tier1Careers`**：一阶职业优先列表（当使用百宝袋「0 级彻底洗点」清除了初始职业时，会自动按此恢复原职业或你自定义的一阶职业）；
- **`Tier2Careers`**：二阶职业优先列表，排第 1 个的就是首选职业（不满足前置条件时自动顺延第 2 个）；
- **`Attributes`**：属性加点优先级（排越前越优先点）；
- **`Skills`**：技能加点优先级（排越前越优先点）；
- **`PriorityFeatures`**：主动能力与天赋优先级（**直接填游戏内官方简中名或英文名均可**）。

**示例：把阿贝拉德从「先锋」改成「行刑者」，并优先点医疗与攻击痛处：**
```json
"AbelardCompanion": {
  "Id": "abelard_executioner_custom",
  "NameEn": "Abelard — Custom Executioner",
  "NameZh": "阿贝拉德 — 自定义行刑者",
  "UnitGuids": ["51604d37ac0e499da70e2c4a4f086066"],
  "Tier2Careers": [
    "d6c0498a227040c891e4e2703eb55c13",
    "fec9cd09f11b4615b7a17f441350d2d4"
  ],
  "Tier3Careers": ["bcefe9c41c7841c9a99b1dbac1793025"],
  "Attributes": ["WarhammerWeaponSkill", "WarhammerToughness", "WarhammerStrength", "WarhammerAgility"],
  "Skills": ["SkillMedicae", "SkillAthletics", "SkillCarouse", "SkillAwareness"],
  "PriorityFeatures": [
    "坚毅不倒",
    "攻击痛处",
    "痛苦狂欢",
    "鲁莽决意",
    "Peak Condition",
    "Heavy Armour Proficiency"
  ]
}
```
> 提示：同样可以把 `UniversalArchetypeFallbacks` 里的 6 个通用一阶职业模板改成你喜欢的雇佣兵配装（`FighterCareerPath` 战士、`LeaderCareerPath` 军官、`SoldierCareerPath` 士兵、`AdeptCareerPath` 特工、`ReaperCareerPath` 刀锋舞者、`Zealot_CareerPath` 狂信徒）。

**全 17 位队友键名对照表（在 `CompanionBuilds` 中按此查找）**：
| 队友（官方简中） | `builds.json` 键名 | 默认路线 |
|---|---|---|
| 阿贝拉德 | `AbelardCompanion` | 战士 → 先锋 / 首席战士（二选一） → 典范 |
| 阿洁塔 | `ArgentaCompanion` | 士兵 → 首席战士 → 典范 |
| 卡西娅 | `CassiaCompanion` | 军官 → 战略大师 → 典范 |
| 伊迪拉 | `IdiraCompanion` | 特工 → 监察官 → 典范 |
| 帕斯卡 | `PascalCompanion` | 特工 → 赏金猎人 → 典范 |
| 海因里希 | `HeinrixCompanion` | 战士 → 行刑者 → 典范 |
| 婕伊 | `JaeCompanion` | 军官 → 战术专家 → 典范 |
| 伊莉耶特 | `YrlietCompanion` | 特工 → 赏金猎人 / 刺客（二选一） → 典范 |
| 乌尔法 | `UlfarCompanion` | 士兵 → 首席战士 → 典范 |
| 玛拉斋 | `MarazhaiCompanion` | 战士 → 刺客 → 典范 |
| 绮贝菈（DLC1） | `KibellahCompanion` | 刀锋舞者 → 行刑者 / 首席战士（二选一） → 典范 |
| 索罗蒙（DLC2） | `SolomorneCompanion` | 士兵 → 监察官（专属） → 典范 |
| 伊奥贡（DLC3） | `EogannCompanion` | 军官 → 监察官 / 战略大师（二选一） → 典范 |
| 斯特拉（DLC4） | `StellaCompanion` | 狂信徒 → 首席战士（帝皇导管灵能） → 典范 |
| 因森蒂娅·库尔达 | `Chorda_Companion` | 士兵 → 战术专家 → 典范 |
| 卡里戈斯·温特斯凯尔 | `Winterscale_Companion` | 战士 → 首席战士 → 典范 |
| 残暴者乌拉隆 | `UralonCompanion` | 军官 → 战术专家 → 典范 |

**常用一阶/二阶/三阶职业 GUID 速查表**：
| 职业（官方简中） | 英文名 | 阶层 | GUID |
|---|---|---|---|
| 战士 | Warrior | 一阶 | `974496d72fbe4329b438ee15cf004bd2` |
| 军官 | Officer | 一阶 | `33725d84e95e4323ac46d8fbf899b250` |
| 士兵 | Soldier | 一阶 | `06f4f78a9c1a472b85cd79a9a142153d` |
| 特工 | Operative | 一阶 | `1529e5a0e7844bf3bb8d0cc0501264d4` |
| 刀锋舞者 | Bladedancer | 一阶 | `dd6948ee596346a69733d0bb107c2f42` |
| 狂信徒 | Zealot | 一阶 | `0c0b6f27111c43028e7d2a63da34cccd` |
| 先锋 | Vanguard | 二阶 | `fec9cd09f11b4615b7a17f441350d2d4` |
| 首席战士 | Arch-Militant | 二阶 | `651684417def4c258c72ba91f481b817` |
| 刺客 | Assassin | 二阶 | `7b90955673a54136be9c11743943fdfe` |
| 赏金猎人 | Bounty Hunter | 二阶 | `6f276e8a8e2c4a548504ae39d2a7f22a` |
| 战略大师 | Grand Strategist | 二阶 | `a31b390cabe7464fbfd0e1ba53c4112f` |
| 战术专家 | Master Tactician | 二阶 | `604fa184d7d944c8ae5965f9700782b5` |
| 行刑者 | Executioner | 二阶 | `d6c0498a227040c891e4e2703eb55c13` |
| 监察官 | Overseer | 二阶 | `21b0fc8cfbe940ecbef0114d5d27b44a` |
| 监察官（索罗蒙专属） | Overseer (Solomorne) | 二阶 | `f95e3d9a049345ec918926f092ec67e2` |
| 典范 | Exemplar | 三阶 | `bcefe9c41c7841c9a99b1dbac1793025` |

#### 2. 怎么给主角新增一套自定义配装预设？
在 `PcBuilds` 数组中照下面格式追加一个新对象（确保 `Id` 唯一，且用英文逗号分隔）：

```json
{
  "Id": "pc_my_custom_build",
  "NameEn": "My Custom Vanguard Tank",
  "NameZh": "我的自定义铁壁先锋",
  "DescriptionEn": "Warrior -> Vanguard -> Exemplar.",
  "DescriptionZh": "战士 → 先锋 → 典范。",
  "Tier2Careers": ["fec9cd09f11b4615b7a17f441350d2d4"],
  "Tier3Careers": ["bcefe9c41c7841c9a99b1dbac1793025"],
  "Attributes": ["WarhammerToughness", "WarhammerWeaponSkill", "WarhammerStrength", "WarhammerAgility"],
  "Skills": ["SkillAthletics", "SkillCarouse", "SkillCoercion", "SkillAwareness"],
  "PriorityFeatures": [
    "坚毅不倒",
    "Wildfire",
    "Defensive Stance",
    "Bulwark",
    "Peak Condition"
  ]
}
```

#### 3. 编写技巧（属性、技能与天赋名称怎么填？）
- **天赋与主动能力（`PriorityFeatures`）**：**直接填游戏里看到的中文名（官方简中）或英文名都行**，同时也支持蓝图名（如 `Veteran_Wildfire_Feature`）和 32 位 GUID，排在越前面优先级越高；已点满或不满足前提的项会自动跳过。
- **9 项属性名（`Attributes`）**：`WarhammerWeaponSkill`（武器技能）、`WarhammerBallisticSkill`（弹道技能）、`WarhammerStrength`（力量）、`WarhammerToughness`（坚韧）、`WarhammerAgility`（敏捷）、`WarhammerIntelligence`（智力）、`WarhammerPerception`（感知）、`WarhammerWillpower`（意志）、`WarhammerFellowship`（社交）。
- **13 项技能名（`Skills`）**：`SkillAthletics`（运动）、`SkillAwareness`（警觉）、`SkillCarouse`（饮酒）、`SkillPersuasion`（劝说）、`SkillDemolition`（爆破）、`SkillCoercion`（胁迫）、`SkillMedicae`（医疗）、`SkillLoreXenos`（知识-异形）、`SkillLoreWarp`（知识-亚空间）、`SkillLoreImperium`（知识-帝国）、`SkillTechUse`（科技使用）、`SkillCommerce`（商业）、`SkillLogic`（逻辑）。
- **防踩坑检查**：JSON 必须使用**英文双引号**和**英文逗号**，数组最后一项后面不要多写逗号；改完后点游戏里的 **「重新加载 builds.json」**，看到面板顶部提示 `Loaded builds.json (5 PC, 17 Companions, ...)` 即说明格式完全正确！

### 从源码编译

如游戏路径不同，请先修改 `build.ps1` 中的游戏目录，随后运行：
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## English

> **POLISH v2.3.3**: Tags `RecoilGloves_Item` (`W_BURST,RANGED_ONLY`) and hard-gates pure burst-only accessories when `!caps.UsesBurst` (preventing non-burst carriers from equipping burst backpacks/recoil gloves even if listed in `BisItems`); enforces strict 1H requirement for `SwordAndShield` and updates Vanguard `AbelardCompanion` to `PrimaryWeaponStyle = "SwordAndShield"` so Shield Mastery tanks always pair a 1H weapon with a Shield.
>
> **UPDATE v2.3.2 — Full Revan619 v1.7 (DLC4) Unfair Exact Lv.1–55 Built-In Presets + ToyBox "No Equipment Restrictions" Immunity!**
> - **All 26 Built-In Presets Upgraded to Exact Lv.1–55 `LevelPicks`**: Compiles **[Revan619's v1.7 (DLC4) Unfair Builds](https://docs.google.com/spreadsheets/d/1rskX4sYcNm6Wqt4rtm8EQqRR4__yrEuxCEzjwoKlHOY/edit)** into exact level-by-level `LevelPicks` across all **17 Companions + 4 Tier-2 Alt Presets + 5 PC Builds** (0 unresolved entries), eliminating early proficiency bloat (such as Argenta spending Tier-1 slots on extra weapon/armour proficiencies). Adds career-agnostic `Stat:*` matching, Archetype-vs-Common slot tie-breaking, and a mid-save chronological catch-up scan (`Lv.1..N-1`).
> - **ToyBox "No Equipment Restrictions" Immunity & Hidden Legacy-Slot Rescue**: Removes the 4 invisible Pathfinder legacy slots (`Glasses`/`Wrist`/`Belt`/`Shirt`) from Auto-Equip and enforces strict per-slot `BlueprintItemEquipment*` subtype whitelisting before `CanInsertItem` — preventing helmets from vanishing into hidden slots and preventing cargo/goods from ever being equipped even with ToyBox slot restrictions disabled, while automatically rescuing any previously trapped items back to shared stash.
>
> **HOTFIX v2.3.1**: Guards hidden Weapon Set 2 slots via `WeaponSetsUtils.IsWeaponSetVisible` — fixing DLC3 Eogunn (Manipulus) trapping weapons inside his invisible Set 2 and **automatically rescuing** previously trapped weapons back to the shared stash — and removes the Lv.1 starter clone `OmnissiahAxe_Mani_Item` from Eogunn's `BisItems`.
>
> **MAJOR UPDATE v2.3.0 — Companion 2-Way Tier-2 Presets, Revan619 v1.7 (DLC4) Meta & Deep Auto-Equip Audit!** Adds a dedicated **Section 3: Companion Tier-2 Build Presets (2-Way Choice)** for Abelard (`Vanguard` / `Arch-Militant`), Yrliet (`Bounty Hunter` / `Assassin`), Kibellah (`Executioner` / `Arch-Militant`), and Eogunn (`Overseer` / `Grand Strategist`) with automatic mid-save Tier-2 detection (while keeping imported `rt-planner` overrides at highest priority). Upgrades default Stella to Psyker Conduit (`Dual 1H Hammers` + `2H Hammer`), adds `GrenadeLauncher` / `TwoHandedHammer` / `MeltaAndOmnissianAxe` weapon styles plus `W_DUAL_MELEE` / `W_DUAL_PISTOL` / `W_AREA` / `REQ_FACT` gating across **948 tagged items & 32 gear profiles**, handles Solomorne's Shotgun+Shield & Grenade Launcher setups, fixes 50 blueprint tag/dead-item misassignments (`DeathCult` party buff, `ForceSword` non-psyker, `PowerArmour` light-dodge flip, `SwashbucklerCloak` dual-melee gate, `ParryingGloves`, `DeadeyeVisor`, `VolitionInhibitor`, `XenoEmitter`, `BootsOfKarskin`, `CommissarsAquila`), and guards pet respecs! Huge thanks to **[Revan619](https://docs.google.com/spreadsheets/d/1rskX4sYcNm6Wqt4rtm8EQqRR4__yrEuxCEzjwoKlHOY/edit)** for the v1.7 (DLC4) meta builds, Nexus user **`galedekarios`** for sharing the 14 `rt-planner` codes, and **[AOIKAMI1](https://github.com/AOIKAMI1)** (Nexus: **`DEATHBLUE1KAMI`**)!

A **Warhammer 40,000: Rogue Trader** (v1.7.0+ / Base Game + DLC1 *Void Shadows* + DLC2 *Lex Imperialis* + DLC3 *The Infinite Museion* + DLC4 *Processional of the Damned*) built-in Unity Mod Manager mod combining **Smart One-Click Auto-Equip (with Undo & Familiar PetProtocols)**, **direct `rt-planner.pages.dev` build code import**, curated Hard/Unfair-viable meta builds for all 17 companions + 5 PC builds, all-language 1,208-feature exact GUID matching, and ToyBox-safe anti-softlock protection.

### Key Features

1. **Semantic Smart One-Click Auto-Equip (Upgraded in v2.3.0!)**
   - **948-Item Semantic Description Engine (`Builds/item_tags.json`)**: Parses real item descriptions (language-independent via localization keys + blueprint overrides) to enforce archetype-exclusive ability requirements (`Run and Gun`, `Psychic Power`, `Navigator`, `Exploit`, `Versatility`, `Familiar`, `Controlled Shot`, etc.), weapon-family synergies (`Shotgun`, `Bolter`, `Plasma`, `Flamer`, `Melta`, `Sniper`, `Shield`, `Grenade Launcher`, etc.), dual-melee/area gates, and strict Melee vs. Ranged separation — refusing off-role dead-weight gear automatically.
   - **3-Phase Pipeline + Active 6 & Familiars First**: Phase 1 Armor -> Phase 2 Primary/Secondary Weapons & Shields -> Phase 3 Accessories & Familiar **PetProtocol chips** scored using each character's **actual equipped weapons + live learned careers**; Active 6 + Active Familiars always equip before Bench.
   - **32 Curated Gear Profiles & True Dynamic Adaptation**: Bundles **32 curated gear profiles** (`Builds/gear_profiles.json`, including DLC4 Stella's dual 1H + 2H hammer styles, `GrenadeLauncher`, and `MeltaAndOmnissianAxe`), allocates contested uniques globally via the Hungarian algorithm, and dynamically adapts to custom PCs, imported `rt-planner.pages.dev` builds, customized companions, and mercenaries!
   - **Bulletproof Safety & 1-Click Undo**: Strictly filters out **Ex-Companions & Temporary Quest NPCs** (preventing gear loss), and never touches **Implants (`Augments`), QuickSlots, Cargo, locked quest gear, or cursed items (`HaloDevice`)**; persists your equip checkboxes in `Settings.json`, includes **one-click Undo Last Equip**, and logs every swap!
2. **Direct `rt-planner.pages.dev` Build Code Import**
   - Paste any share code or full `?buildCode=...` URL from **WH40K Rogue Trader Character Planner** ([rt-planner.pages.dev](https://rt-planner.pages.dev/)) directly into the `Ctrl + F10` panel (includes a one-click **Paste** button) — 100% offline decoding!
   - Auto-detects the target character (Rogue Trader or companion, including DLC3 Eogunn & DLC4 Stella) or lets you override any companion/mercenary; replicates **exact level-by-level, slot-by-slot picks (Lv.1–55)** while keeping one-click/background auto-leveling and ToyBox anti-softlock safety.
   - Imported builds are saved separately in `Builds/imported_builds.json` (never overwritten by mod updates) and can be reset back to built-in meta builds in one click.
3. **Dual Level-Up Modes**
   - **One-Click Auto Level-Up**: Level up any individual character (`+Tier` / `Max`), all companions (skipping PC), or the entire party in one click from **`Ctrl + F10`**, plus a convenient per-character **`Respec`** button (preserving Tier-1 archetypes even with ToyBox Level-0 Respec).
   - **Automatic Background Level-Up**: Safely levels companions (and optionally the Rogue Trader / Pets) automatically outside combat, cutscenes, and loading screens whenever XP unlocks a new level. Individual companions can be excluded via checkboxes.
4. **Curated Hard / Unfair-Viable Meta Builds (Base + DLC1–DLC4)**
   - **5 Selectable Rogue Trader (PC) Meta Builds**:
     1. Noble Sword & Bolter Arch-Militant
     2. Executioner Room-Wiper
     3. Noble Officer Grand Strategist
     4. Operative One-Shot Assassin
     5. Sanctic & Pyro Psyker Nuker
   - **All 17 Companions Included**: Abelard, Argenta, Cassia, Idira, Pasqal, Heinrix, Jae, Yrliet, Ulfar, Marazhai, **Kibellah (DLC1)**, **Solomorne (DLC2)**, **Eogunn the Manipulus (DLC3)**, **Stella the Miraculist (DLC4)**, plus secret companions Incendia Chorda, Calligos Winterscale, and Uralon — along with 6 Universal Tier-1 Archetype Fallbacks for custom mercenaries.
   - **In-Game Recommended Gear & Implants Guide**: Curated bilingual weapon, armor, accessory, and implant recommendations for all 28 builds — shown under your selected PC build and via an expandable **Gear** button on every companion row.
   - **100% Language-Independent Exact GUID Matching**: Bundles a complete 1,208-feature exact AssetGuid index (`Builds/en_feature_guids.json`) so all builds work identically across English, Chinese, Russian, German, French, Spanish, Japanese, and Turkish game clients.
   - **100% Customizable JSON (`Builds/builds.json`)**: Matches by English display name, localized name, Blueprint asset name, or AssetGuid — reload live in-game without restarting!
5. **3-Layer Anti-Softlock Protection (ToyBox Friendly)**
   - Live `CanSelect()` validation skips maxed-out or already-owned attributes, skills, and talents.
   - Smart fallback scoring avoids wasting common talent slots on unlisted off-weapon experts/proficiencies.
   - **Deadlock Breaker**: Safely bypasses completely greyed-out/unselectable skill or attribute slots (such as maxed Carouse / Medicae on edited saves) in **both auto-leveling AND manual leveling**.
6. **HiDPI-Adaptive Bilingual UI & HUD Polish**: Automatically matches your game's locale (`enGB` / `zhCN`) with instant manual toggle, scales cleanly on 1080p/2K/4K displays, immediately clears stale companion level-up portrait icons after background leveling without closing open menus, and includes **Select All / Select None** per-companion toggles.

### Installation

1. Download `AutoLevelUpPro_2.3.3.zip` from [Releases](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases).
2. Extract into your game's built-in Unity Mod Manager folder (no external UMM installer required):
   ```text
   %USERPROFILE%\AppData\LocalLow\Owlcat Games\Warhammer 40000 Rogue Trader\UnityModManager\AutoLevelUpPro\
   ```
   Make sure `Info.json`, `AutoLevelUpPro.dll`, `Builds\builds.json`, `Builds\gear_profiles.json`, `Builds\item_tags.json`, `Builds\en_feature_guids.json`, and `Builds\rt_planner_map.json` are inside `AutoLevelUpPro`.
3. Launch the game and press **`Ctrl + F10`** to open the mod menu. Fully compatible with ToyBox.

### Using Smart Auto-Equip (v2.3.0)

1. Outside combat, press **`Ctrl + F10`** and scroll to **Section 6: Smart Auto-Equip** (or click the individual **Equip** button on any character or pet row in Section 5).
2. Choose your options:
   - **Also equip Bench with remaining stash gear**: Optimizes your Active 6 + Active Familiars first, then equips Bench characters & pets from remaining stash items.
   - **Fill empty slots only**: Keeps every currently equipped item untouched and only fills empty slots from your stash.
   - **Per-character lock**: Uncheck any companion's left checkbox in Section 5 to skip them completely during party Auto-Equip.
3. Click **Auto-Equip Companions (Skip PC)** or **Auto-Equip ENTIRE Party (Incl. PC)**, inspect the expandable **Auto-Equip Swap Log**, or click **Undo Last Equip** to instantly revert every slot!
4. Power users can also edit `Builds/gear_profiles.json` to customize `ArmorPreference`, `PrimaryWeaponStyle`, `SecondaryWeaponStyle`, and `BisItems` and click **Reload Builds** in-game without restarting.

### Importing `rt-planner.pages.dev` Build Codes

1. Create or open any Rogue Trader or companion build on [rt-planner.pages.dev](https://rt-planner.pages.dev/) and copy the share code or full `?buildCode=...` URL.
2. In-game, press **`Ctrl + F10`** and open **Section 4: Import rt-planner.pages.dev Build Code**.
3. Click **Paste** (reads directly from your system clipboard), leave Target on **Auto-detect from code** (or click to target any companion/mercenary), optionally enter a custom label, and click **Import & Apply**.
4. Hit **Max** (or let background auto-leveling run) — your character will follow the exact Tier 1/2/3 careers and every planned level pick! Click **Reset** on any overridden companion (or `×` on an imported PC build) at any time to revert to the built-in meta builds.

### Customizing & Adding Your Own Builds

Open `Builds/builds.json` in any UTF-8 text editor (Notepad, VS Code, Notepad++). After saving, click **Reload builds.json** inside the `Ctrl + F10` panel — no game restart required!

#### 1. Customize Any Companion Preset (Tier 2 Career, Stats, Skills, Talents)
Find the companion's key inside `CompanionBuilds` (see the 17-companion table below) and edit any field:
- **`Tier1Careers`**: Ordered list of Tier 1 Career GUIDs (used automatically if a character is respecced to Level 0, e.g. with ToyBox's "Respec From Level 0", so companions always keep their proper base archetype or any custom Tier 1 career you set).
- **`Tier2Careers`**: Ordered list of preferred Tier 2 Career GUIDs (the first legal career whose prerequisites are met is selected).
- **`Attributes` / `Skills`**: Ordered priority lists (higher items are picked first; maxed/unavailable stats are skipped automatically).
- **`PriorityFeatures`**: Ordered priority list of active abilities and talents (plain English display names, localized names, Blueprint names, or 32-char AssetGuids all work).

**Example — changing Abelard from Vanguard to Executioner:**
```json
"AbelardCompanion": {
  "Id": "abelard_executioner_custom",
  "NameEn": "Abelard — Custom Executioner",
  "NameZh": "阿贝拉德 — 自定义行刑者",
  "UnitGuids": ["51604d37ac0e499da70e2c4a4f086066"],
  "Tier2Careers": [
    "d6c0498a227040c891e4e2703eb55c13",
    "fec9cd09f11b4615b7a17f441350d2d4"
  ],
  "Tier3Careers": ["bcefe9c41c7841c9a99b1dbac1793025"],
  "Attributes": ["WarhammerWeaponSkill", "WarhammerToughness", "WarhammerStrength", "WarhammerAgility"],
  "Skills": ["SkillMedicae", "SkillAthletics", "SkillCarouse", "SkillAwareness"],
  "PriorityFeatures": [
    "Where It Hurts",
    "Carnival of Misery",
    "Reckless Abandon",
    "Peak Condition",
    "Heavy Armour Proficiency"
  ]
}
```
> Tip: You can also customize the 6 mercenary fallback builds inside `UniversalArchetypeFallbacks` (`FighterCareerPath` Warrior, `LeaderCareerPath` Officer, `SoldierCareerPath` Soldier, `AdeptCareerPath` Operative, `ReaperCareerPath` Bladedancer, `Zealot_CareerPath` Zealot).

**All 17 Companion Keys (`CompanionBuilds`)**:
| Companion | `builds.json` Key | Default Build Path |
|---|---|---|
| Abelard | `AbelardCompanion` | Warrior → Vanguard / Arch-Militant (2-Way) → Exemplar |
| Argenta | `ArgentaCompanion` | Soldier → Arch-Militant → Exemplar |
| Cassia | `CassiaCompanion` | Officer → Grand Strategist → Exemplar |
| Idira | `IdiraCompanion` | Operative → Overseer → Exemplar |
| Pasqal | `PascalCompanion` | Operative → Bounty Hunter → Exemplar |
| Heinrix | `HeinrixCompanion` | Warrior → Executioner → Exemplar |
| Jae | `JaeCompanion` | Officer → Master Tactician → Exemplar |
| Yrliet | `YrlietCompanion` | Operative → Bounty Hunter / Assassin (2-Way) → Exemplar |
| Ulfar | `UlfarCompanion` | Soldier → Arch-Militant → Exemplar |
| Marazhai | `MarazhaiCompanion` | Warrior → Assassin → Exemplar |
| Kibellah (DLC1) | `KibellahCompanion` | Bladedancer → Executioner / Arch-Militant (2-Way) → Exemplar |
| Solomorne (DLC2) | `SolomorneCompanion` | Soldier → Overseer (Unique) → Exemplar |
| Eogunn (DLC3) | `EogannCompanion` | Officer → Overseer / Grand Strategist (2-Way) → Exemplar |
| Stella (DLC4) | `StellaCompanion` | Zealot → Arch-Militant (Psyker Conduit) → Exemplar |
| Incendia Chorda | `Chorda_Companion` | Soldier → Master Tactician → Exemplar |
| Calligos Winterscale | `Winterscale_Companion` | Warrior → Arch-Militant → Exemplar |
| Uralon | `UralonCompanion` | Officer → Master Tactician → Exemplar |

**Tier 1, Tier 2 & Tier 3 Career GUID Reference**:
| Career | Tier | GUID |
|---|---|---|
| Warrior | Tier 1 | `974496d72fbe4329b438ee15cf004bd2` |
| Officer | Tier 1 | `33725d84e95e4323ac46d8fbf899b250` |
| Soldier | Tier 1 | `06f4f78a9c1a472b85cd79a9a142153d` |
| Operative | Tier 1 | `1529e5a0e7844bf3bb8d0cc0501264d4` |
| Bladedancer | Tier 1 | `dd6948ee596346a69733d0bb107c2f42` |
| Zealot | Tier 1 | `0c0b6f27111c43028e7d2a63da34cccd` |
| Vanguard | Tier 2 | `fec9cd09f11b4615b7a17f441350d2d4` |
| Arch-Militant | Tier 2 | `651684417def4c258c72ba91f481b817` |
| Assassin | Tier 2 | `7b90955673a54136be9c11743943fdfe` |
| Bounty Hunter | Tier 2 | `6f276e8a8e2c4a548504ae39d2a7f22a` |
| Grand Strategist | Tier 2 | `a31b390cabe7464fbfd0e1ba53c4112f` |
| Master Tactician | Tier 2 | `604fa184d7d944c8ae5965f9700782b5` |
| Executioner | Tier 2 | `d6c0498a227040c891e4e2703eb55c13` |
| Overseer | Tier 2 | `21b0fc8cfbe940ecbef0114d5d27b44a` |
| Overseer (Solomorne Unique) | Tier 2 | `f95e3d9a049345ec918926f092ec67e2` |
| Exemplar | Tier 3 | `bcefe9c41c7841c9a99b1dbac1793025` |

#### 2. Add a New Rogue Trader (PC) Preset
Append a new JSON object with a unique `Id` to the `PcBuilds` array (separated by a comma):
```json
{
  "Id": "pc_my_custom_build",
  "NameEn": "My Custom Vanguard Tank",
  "NameZh": "我的自定义铁壁先锋",
  "DescriptionEn": "Warrior -> Vanguard -> Exemplar.",
  "DescriptionZh": "战士 → 先锋 → 典范。",
  "Tier2Careers": ["fec9cd09f11b4615b7a17f441350d2d4"],
  "Tier3Careers": ["bcefe9c41c7841c9a99b1dbac1793025"],
  "Attributes": ["WarhammerToughness", "WarhammerWeaponSkill", "WarhammerStrength", "WarhammerAgility"],
  "Skills": ["SkillAthletics", "SkillCarouse", "SkillCoercion", "SkillAwareness"],
  "PriorityFeatures": [
    "Endure",
    "Defensive Stance",
    "Bulwark",
    "Peak Condition",
    "Heavy Armour Proficiency"
  ]
}
```
Click **Reload builds.json** inside `Ctrl + F10` and your new preset will appear in the PC build selector immediately.

#### 3. Stat Names, Feature Matching & Validation Tips
- **9 Attributes (`Attributes`)**: `WarhammerWeaponSkill`, `WarhammerBallisticSkill`, `WarhammerStrength`, `WarhammerToughness`, `WarhammerAgility`, `WarhammerIntelligence`, `WarhammerPerception`, `WarhammerWillpower`, `WarhammerFellowship`.
- **13 Skills (`Skills`)**: `SkillAthletics`, `SkillAwareness`, `SkillCarouse`, `SkillPersuasion`, `SkillDemolition`, `SkillCoercion`, `SkillMedicae`, `SkillLoreXenos`, `SkillLoreWarp`, `SkillLoreImperium`, `SkillTechUse`, `SkillCommerce`, `SkillLogic`.
- **`PriorityFeatures` matching**: Supports plain English display names (`"Wildfire"`), localized names (`"野火燎原"`), Blueprint asset names (`"Veteran_Wildfire_Feature"`), or 32-char AssetGuids. Items are evaluated strictly in order; maxed or unavailable picks are skipped automatically.
- **JSON syntax check**: Use standard double quotes (`"`) and avoid trailing commas after the last item in an array/object. After clicking **Reload builds.json** in-game, check the top status line for `Loaded builds.json (5 PC, 17 Companions, ...)` to confirm zero parse errors.

### Building from Source

Update the game path in `build.ps1` if needed and run:
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## Credits & Acknowledgements / 致谢

- **[AlterAsc](https://github.com/alterasc)** for creating the awesome online **[WH40K Rogue Trader Character Planner (`rt-planner.pages.dev`)](https://rt-planner.pages.dev/)** and its build-code format. AutoLevelUpPro's build-code importer (`src/PlannerCodeDecoder.cs` and `Builds/rt_planner_map.json`) is a C# port/adaptation based on AlterAsc's `rt-planner.pages.dev` JavaScript decoding code and data tables so players can easily import community build codes alongside our auto-leveler and Smart Auto-Equip.
  - 特别致谢 **[AlterAsc](https://github.com/alterasc)** 制作了极为出色的在线配装器 **[WH40K Rogue Trader Character Planner (`rt-planner.pages.dev`)](https://rt-planner.pages.dev/)** 及其配装代码格式。本 Mod 的配装代码导入器（`src/PlannerCodeDecoder.cs` 与 `Builds/rt_planner_map.json`）是基于 AlterAsc 的 `rt-planner.pages.dev` JavaScript 解码代码与数据表移植/适配的 C# 实现，方便玩家将 `rt-planner.pages.dev` 的社区分享代码直接配合本 Mod 使用。
- **[AOIKAMI1](https://github.com/AOIKAMI1)** (Nexus Mods: **`DEATHBLUE1KAMI`**) for submitting the detailed technical review package in [Issue #1](https://github.com/April142521/RogueTrader-AutoLevelUpPro/issues/1), inspiring `v2.2.0`'s Hungarian maximum-weight shared equipment allocation solver, staff-vs-melee Phase 3 isolation, Space Marine gauntlet fix, equipment-fact filtering, and read-only diagnostic reporting!
  - 特别致谢 **[AOIKAMI1](https://github.com/AOIKAMI1)**（Nexus Mods: **`DEATHBLUE1KAMI`**）在 [Issue #1](https://github.com/April142521/RogueTrader-AutoLevelUpPro/issues/1) 中提供的详尽源码分析与测试参考，直接促成了 `v2.2.0` 的匈牙利全局最优分装算法、法杖近战隔离修复、乌尔法星际战士手套修复、装备赋予词条过滤与只读诊断导出功能！
- **Revan619** & Nexus Mods user **`galedekarios`** for the comprehensive v1.7 (DLC4) companion meta build spreadsheet and 14 `rt-planner.pages.dev` share codes that directly inspired `v2.3.0`'s Companion 2-Way Tier-2 Presets, Stella Psyker Conduit overhaul, and dynamic auto-equip audit!
  - 特别鸣谢 **Revan619** 的 v1.7（含 DLC4）全队友配装攻略与 Nexus Mods 玩家 **`galedekarios`** 分享的 14 条 `rt-planner.pages.dev` 配装代码，直接促成了 `v2.3.0` 的二阶职业双流派二选一、斯特拉帝皇导管灵能改造与智能分装深度体检！
- **Community Contributors / 社区反馈致谢**：感谢 **AtWhim**、**sabergg4**、**Cavendicoo**、**iKoritsu**、**kangjiajinlong**、**youngstove** 及所有在 Nexus Mods、贴吧和小黑盒提供测试与建议的玩家！

## License

MIT License — see [LICENSE](LICENSE).
