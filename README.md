# Auto Level-Up & Meta Builds / 智能自动加点与强力配装

> **Language / 语言导航**：[简体中文](#简体中文) | [English](#english)
>
> **Links / 相关链接**：
> - **Nexus Mods（N 网发布页）**：[Auto Level-Up and Meta Builds (DLC1-DLC4) on Nexus Mods](https://www.nexusmods.com/warhammer40kroguetrader/mods/737)
> - **GitHub Releases 下载**：[点击前往下载最新版](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases)

---

## 简体中文

一款专为 **《战锤40K：行商浪人》**（支持游戏 **v1.7.0**，完整覆盖本体 + DLC1《虚空之影》+ DLC2《帝国法典》+ DLC3《无限藏馆》+ DLC4《亡者行军》）打造的内置 Unity Mod Manager 模组。旨在彻底解决中后期十几名队友、55 级反复加点的繁琐疲劳，内置适配困难 / 不公（Hard / Unfair）难度的强力配装，并提供外置可编辑 JSON 配置与百宝袋（ToyBox）友好的三层防卡死保护。

### 核心功能

1. **双重触发模式（一键升满 + 后台自动）**
   - **一键自动升满**：在游戏内按 **`Ctrl + F10`** 打开面板，可对单个角色点击「升本阶 / 升满 / 洗点」，也可点击「一键升满全部队友（跳过主角）」或「一键升满全队（含主角）」。
   - **后台自动升级**：获取经验解锁新等级时，在非战斗、非对话过场、非读条状态下自动安全完成加点（支持分别开关队友、行商浪人主角与宠物/使魔，也支持单独排除任意队友）。
2. **内置版本高强度配装（全本体 + DLC1～DLC4 全部队友）**
   - **行商浪人（主角）内置 5 套顶级强力配装**（面板一键切换）：
     1. **贵族枪剑首席战士**（士兵 / 战士 / 狂信徒 → 首席战士 → 典范）
     2. **行刑者清屏战神**（刀锋舞者 / 战士 / 特工 → 行刑者 → 典范）
     3. **帝国贵族先手战略大师**（军官 / 特工 → 战略大师 → 典范）
     4. **暗影特工一击必杀刺客**（特工 / 战士 / 刀锋舞者 → 刺客 → 典范）
     5. **神圣力量·炎术大师灵能核爆流**（适配任意一阶职业 → 行刑者 / 战术专家 / 战略大师 / 监察官 → 典范）
   - **全 17 名队友完整预设**：阿贝拉德、阿洁塔、卡西娅、伊迪拉、帕斯卡、海因里希、婕伊、伊莉耶特、乌尔法、玛拉斋、**绮贝菈（DLC1）**、**索罗蒙（DLC2）**、**伊奥贡·操纵者（DLC3）**、**斯特拉·圣迹士（DLC4）**，以及隐藏队友因森蒂娅·库尔达、卡里戈斯·温特斯凯尔、残暴者乌拉隆，外加 6 套通用一阶职业模板（兼容雇佣兵与其他角色）。
   - **外置 JSON 热重载**：打开 `Builds/builds.json` 即可自由修改任意角色的二阶职业路线、属性/技能/天赋优先级（支持英文名、中文名、蓝图名或 GUID），改完后在游戏内点击「重新加载 builds.json」即时生效，无需重启。
3. **三层改属性防卡死保护（完美兼容 ToyBox 百宝袋）**
   - 每次选点均调用游戏原生 `CanSelect()` 校验，自动跳过已点满、已通过百宝袋提前获取或不满足前置条件的属性/技能/天赋。
   - 智能兜底评分避免在通用天赋槽里浪费点数去选无关的武器专家/专精。
   - **全灰死锁破除**：当使用百宝袋修改属性/技能（例如饮酒、医疗等）导致某个槽位所有选项全灰无法点击时，安全放行该死锁槽位，**无论自动升级还是手动升级都绝不会卡死**。
4. **中英双语界面**：自动跟随游戏语言切换，并完全对齐游戏官方简中译名，也支持在面板右上角随时手动切换中文 / EN。

### 安装方法

1. 前往 [Releases 页面](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases) 下载 `AutoLevelUpPro_1.0.3.zip`。
2. 解压到《行商浪人》内置 Unity Mod Manager 目录（无需安装外部 UMM 工具）：
   ```text
   %USERPROFILE%\AppData\LocalLow\Owlcat Games\Warhammer 40000 Rogue Trader\UnityModManager\AutoLevelUpPro\
   ```
   确保 `Info.json`、`AutoLevelUpPro.dll` 与 `Builds\builds.json` 位于 `AutoLevelUpPro` 文件夹内。
3. 启动游戏并读取存档，按 **`Ctrl + F10`** 即可配置和使用（与 ToyBox 完全兼容）。

### 自定义配装教程（修改现有路线 / 新增主角预设）

打开模组目录内的 `Builds/builds.json`（推荐使用记事本、VS Code 或 Notepad++，以 **UTF-8** 编码保存），改完后无需重启游戏，直接在 `Ctrl + F10` 面板点击 **「重新加载 builds.json」** 即可即时生效！

#### 1. 怎么给队友换二阶职业？（最常见）
在 `CompanionBuilds` 里找到对应队友（例如阿贝拉德 `AbelardCompanion`、帕斯卡 `PascalCompanion`），调整 `Tier2Careers` 数组的**第一个 GUID**即可：

```json
"Tier2Careers": [
  "d6c0498a227040c891e4e2703eb55c13",
  "fec9cd09f11b4615b7a17f441350d2d4"
]
```
> 上面表示：优先转 **行刑者**，如果不满足前置条件再退而求其次转 **先锋**。

**常用二阶/三阶职业 GUID 速查表**：
| 职业（官方简中） | 英文名 | GUID |
|---|---|---|
| 先锋 | Vanguard | `fec9cd09f11b4615b7a17f441350d2d4` |
| 首席战士 | Arch-Militant | `651684417def4c258c72ba91f481b817` |
| 刺客 | Assassin | `7b90955673a54136be9c11743943fdfe` |
| 赏金猎人 | Bounty Hunter | `6f276e8a8e2c4a548504ae39d2a7f22a` |
| 战略大师 | Grand Strategist | `a31b390cabe7464fbfd0e1ba53c4112f` |
| 战术专家 | Master Tactician | `604fa184d7d944c8ae5965f9700782b5` |
| 行刑者 | Executioner | `d6c0498a227040c891e4e2703eb55c13` |
| 监察官 | Overseer | `21b0fc8cfbe940ecbef0114d5d27b44a` |
| 监察官（索罗蒙专属） | Overseer (Solomorne) | `f95e3d9a049345ec918926f092ec67e2` |
| 典范（三阶） | Exemplar | `bcefe9c41c7841c9a99b1dbac1793025` |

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

### 从源码编译

如游戏路径不同，请先修改 `build.ps1` 中的游戏目录，随后运行：
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## English

A **Warhammer 40,000: Rogue Trader** (v1.7.0 / Base Game + DLC1 *Void Shadows* + DLC2 *Lex Imperialis* + DLC3 *The Infinite Museion* + DLC4 *Processional of the Damned*) built-in Unity Mod Manager mod that eliminates late-game level-up fatigue with curated Hard/Unfair-viable meta builds, customizable JSON profiles, and ToyBox-safe anti-softlock protection.

### Key Features

1. **Dual Level-Up Modes**
   - **One-Click Auto Level-Up**: Level up any individual character (`+Tier` / `Max`), all companions (skipping PC), or the entire party in one click from **`Ctrl + F10`**, plus a convenient per-character **`Respec`** button.
   - **Automatic Background Level-Up**: Safely levels companions (and optionally the Rogue Trader / Pets) automatically outside combat, cutscenes, and loading screens whenever XP unlocks a new level. Individual companions can be excluded via checkboxes.
2. **Curated Hard / Unfair-Viable Meta Builds (Base + DLC1–DLC4)**
   - **5 Selectable Rogue Trader (PC) Meta Builds**:
     1. Noble Sword & Bolter Arch-Militant
     2. Executioner Room-Wiper
     3. Noble Officer Grand Strategist
     4. Operative One-Shot Assassin
     5. Sanctic & Pyro Psyker Nuker
   - **All 17 Companions Included**: Abelard, Argenta, Cassia, Idira, Pasqal, Heinrix, Jae, Yrliet, Ulfar, Marazhai, **Kibellah (DLC1)**, **Solomorne (DLC2)**, **Eogunn the Manipulus (DLC3)**, **Stella the Miraculist (DLC4)**, plus secret companions Incendia Chorda, Calligos Winterscale, and Uralon — along with 6 Universal Tier-1 Archetype Fallbacks for custom mercenaries.
   - **100% Customizable JSON (`Builds/builds.json`)**: Matches by English display name, localized name, Blueprint asset name, or AssetGuid — reload live in-game without restarting!
3. **3-Layer Anti-Softlock Protection (ToyBox Friendly)**
   - Live `CanSelect()` validation skips maxed-out or already-owned attributes, skills, and talents.
   - Smart fallback scoring avoids wasting common talent slots on unlisted off-weapon experts/proficiencies.
   - **Deadlock Breaker**: Safely bypasses completely greyed-out/unselectable skill or attribute slots (such as maxed Carouse / Medicae on edited saves) in **both auto-leveling AND manual leveling**.
4. **Bilingual UI**: Automatically follows the game's locale (`enGB` / `zhCN`, aligned with official in-game terminology) with instant manual toggle.

### Installation

1. Download `AutoLevelUpPro_1.0.3.zip` from [Releases](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases).
2. Extract into your game's built-in Unity Mod Manager folder (no external UMM installer required):
   ```text
   %USERPROFILE%\AppData\LocalLow\Owlcat Games\Warhammer 40000 Rogue Trader\UnityModManager\AutoLevelUpPro\
   ```
3. Launch the game and press **`Ctrl + F10`** to open the mod menu. Fully compatible with ToyBox.

### Customizing & Adding Your Own Builds

Open `Builds/builds.json` in any UTF-8 text editor (Notepad, VS Code, Notepad++). After saving, click **Reload builds.json** inside the `Ctrl + F10` panel — no restart required!

- **Change a companion's Tier 2 career**: Reorder or replace the first GUID in that companion's `Tier2Careers` array using the Career GUID table above (`Vanguard`, `Arch-Militant`, `Assassin`, `Bounty Hunter`, `Grand Strategist`, `Master Tactician`, `Executioner`, `Overseer`, `Exemplar`).
- **Add a new Rogue Trader (PC) preset**: Append a new JSON object with a unique `Id` to `PcBuilds` (following the example above). It will automatically appear in the in-game PC build selector after clicking **Reload builds.json**.
- **`PriorityFeatures` matching**: Supports plain English display names (`"Wildfire"`), localized names (`"野火燎原"`), Blueprint asset names (`"Veteran_Wildfire_Feature"`), or 32-char AssetGuids. Items are evaluated strictly in order; maxed or unavailable picks are skipped automatically.

### Building from Source

Update the game path in `build.ps1` if needed and run:
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## License

MIT License — see [LICENSE](LICENSE).
