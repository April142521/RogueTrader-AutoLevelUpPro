# Auto Level-Up & Meta Builds (智能自动加点与强力配装)

A **Warhammer 40,000: Rogue Trader** (v1.7.0 / Base Game + DLC1 *Void Shadows* + DLC2 *Lex Imperialis* + DLC4 *Processional of the Damned*) built-in Unity Mod Manager mod that eliminates late-game level-up fatigue with curated Hard/Unfair-viable meta builds, customizable JSON profiles, and ToyBox-safe anti-softlock protection.

> **Links / 相关链接**
> - **GitHub Releases**: [Download Latest Release](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases)
> - **Nexus Mods**: *(Coming soon — link will be added once published on Nexus Mods)*

---

## Features / 核心功能

1. **Dual Level-Up Modes / 双重触发方式**
   - **One-Click Auto Level-Up (`一键自动升满`)**: Level up any individual character (`+Tier` / `Max`), all companions (skipping PC), or the entire party in one click from `Ctrl + F10`, plus a convenient per-character `Respec` (`洗点`) button.
   - **Automatic Background Level-Up (`后台自动升级`)**: Automatically levels companions (and optionally the Rogue Trader / Pets) safely outside combat, cutscenes, and loading screens whenever XP unlocks a new level. Per-companion exclude checkboxes included.
2. **Curated Top Meta Builds (DLC1–DLC4 Ready) / 内置版本顶级配装**
   - **5 Selectable Rogue Trader (PC) Meta Builds**:
     - Noble Sword & Bolter Arch-Militant (贵族枪剑首席战士)
     - Executioner Room-Wiper (行刑者清屏战神)
     - Noble Officer Grand Strategist (帝国贵族先手战略大师)
     - Operative One-Shot Assassin (暗影特工一击必杀刺客)
     - Sanctic & Pyro Psyker Nuker (神圣力量·炎术大师灵能核爆流)
   - **All 14 Companions Included**: Abelard, Argenta, Cassia, Idira, Pasqal, Heinrix, Jae, Yrliet, Ulfar, Marazhai, **Kibellah (DLC1)**, **Solomorne (DLC2)**, **Stella the Miraculist (DLC4)**, Uralon, plus 6 Universal Tier-1 Archetype Fallbacks for custom mercenaries.
   - **Fully Editable JSON (`Builds/builds.json`)**: Supports matching by English display name, localized name, Blueprint asset name, or AssetGuid — reload live in-game without restarting!
3. **3-Layer Anti-Softlock Protection (ToyBox Friendly) / 三层改属性防卡死保护**
   - Live `CanSelect()` validation skips maxed-out or already-owned attributes/skills/talents (such as Carouse / Medicae).
   - Smart heuristic fallback picks the strongest remaining legal option while avoiding unlisted off-weapon proficiencies/experts.
   - **Deadlock Breaker**: Safely bypasses completely greyed-out/unselectable skill or attribute slots (`Items.Count > 0 && !CanSelectAny`) in **both auto-leveling AND manual leveling**, preventing softlocks on edited saves.
4. **Bilingual UI / 中英文双语界面**: Automatically follows the game's locale (`zhCN` / `enGB`) aligned with official in-game terminology, with instant manual toggle.

---

## Installation / 安装方法

1. Download `AutoLevelUpPro_1.0.2.zip` from [Releases](https://github.com/April142521/RogueTrader-AutoLevelUpPro/releases).
2. Extract into your game's built-in Unity Mod Manager folder:
   ```text
   %USERPROFILE%\AppData\LocalLow\Owlcat Games\Warhammer 40000 Rogue Trader\UnityModManager\AutoLevelUpPro\
   ```
3. Launch the game and press **`Ctrl + F10`** to open the mod menu.

## Customizing Builds / 自定义配装

Edit `Builds/builds.json` to change any companion's Tier 2 career (`Tier2Careers`), attribute priority (`Attributes`), skill priority (`Skills`), or talent/ability priority (`PriorityFeatures`), then click **Reload builds.json** in-game.

## Building from Source / 从源码编译

Update the game path in `build.ps1` if needed and run:
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## License

MIT License — see [LICENSE](LICENSE).
