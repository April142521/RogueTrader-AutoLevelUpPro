// Attribution: This C# build-code decoder (and Builds/rt_planner_map.json) is a C# port/adaptation
// based on AlterAsc's JavaScript decoding code and data tables from the WH40K Rogue Trader Character
// Planner (https://rt-planner.pages.dev/ | https://github.com/alterasc).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace AutoLevelUpPro
{
    public class PlannerEntryLayout
    {
        public int Level;
        public int PathRank;
        public List<string> Groups = new List<string>();
        public List<string> SelectionIds = new List<string>();
    }

    public class PlannerCareerLayout
    {
        public string Id;
        public string Type; // "First", "Second", "Third"
        public List<PlannerEntryLayout> Entries = new List<PlannerEntryLayout>();
    }

    public class PlannerPrebuildInfo
    {
        public int Index;
        public string Id;
        public string BlueprintId;
        public List<string> Paths = new List<string>();
    }

    public class PlannerMapDatabase
    {
        public string Source;
        public int FormatVersion;
        public List<PlannerEntryLayout> OriginEntries = new List<PlannerEntryLayout>();
        public Dictionary<string, PlannerCareerLayout> CareerPaths = new Dictionary<string, PlannerCareerLayout>(StringComparer.OrdinalIgnoreCase);
        public List<PlannerPrebuildInfo> Prebuilds = new List<PlannerPrebuildInfo>();
        public Dictionary<string, Dictionary<string, string>> Tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    }

    public class PlannerDecodeResult
    {
        public bool Success;
        public string ErrorEn;
        public string ErrorZh;
        public int FormatVersion;
        public string RawCode;
        public bool IsMainCharacter;
        public string CharacterId;
        public string CharacterNameEn;
        public string CharacterNameZh;
        public string CharacterGuid;
        public string Tier1CareerGuid;
        public string Tier2CareerGuid;
        public string Tier3CareerGuid;
        public int TotalPicks;
        public BuildProfile Profile;
    }

    public static class PlannerCodeDecoder
    {
        private const string Base62Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        private const string ExemplarGuid = "bcefe9c41c7841c9a99b1dbac1793025";

        private static PlannerMapDatabase _mapDb;
        private static string _mapPath;
        public static string LastMapStatus { get; private set; }

        private static readonly Dictionary<string, string> CareerNameEn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "974496d72fbe4329b438ee15cf004bd2", "Warrior" },
            { "33725d84e95e4323ac46d8fbf899b250", "Officer" },
            { "06f4f78a9c1a472b85cd79a9a142153d", "Soldier" },
            { "1529e5a0e7844bf3bb8d0cc0501264d4", "Operative" },
            { "dd6948ee596346a69733d0bb107c2f42", "Bladedancer" },
            { "0c0b6f27111c43028e7d2a63da34cccd", "Zealot" },
            { "651684417def4c258c72ba91f481b817", "Arch-Militant" },
            { "7b90955673a54136be9c11743943fdfe", "Assassin" },
            { "fec9cd09f11b4615b7a17f441350d2d4", "Vanguard" },
            { "6f276e8a8e2c4a548504ae39d2a7f22a", "Bounty Hunter" },
            { "604fa184d7d944c8ae5965f9700782b5", "Master Tactician" },
            { "a31b390cabe7464fbfd0e1ba53c4112f", "Grand Strategist" },
            { "d6c0498a227040c891e4e2703eb55c13", "Executioner" },
            { "21b0fc8cfbe940ecbef0114d5d27b44a", "Overseer" },
            { "f95e3d9a049345ec918926f092ec67e2", "Overseer" },
            { "bcefe9c41c7841c9a99b1dbac1793025", "Exemplar" }
        };

        private static readonly Dictionary<string, string> CareerNameZh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "974496d72fbe4329b438ee15cf004bd2", "战士" },
            { "33725d84e95e4323ac46d8fbf899b250", "军官" },
            { "06f4f78a9c1a472b85cd79a9a142153d", "士兵" },
            { "1529e5a0e7844bf3bb8d0cc0501264d4", "特工" },
            { "dd6948ee596346a69733d0bb107c2f42", "刀锋舞者" },
            { "0c0b6f27111c43028e7d2a63da34cccd", "狂信徒" },
            { "651684417def4c258c72ba91f481b817", "首席战士" },
            { "7b90955673a54136be9c11743943fdfe", "刺客" },
            { "fec9cd09f11b4615b7a17f441350d2d4", "先锋" },
            { "6f276e8a8e2c4a548504ae39d2a7f22a", "赏金猎人" },
            { "604fa184d7d944c8ae5965f9700782b5", "战术专家" },
            { "a31b390cabe7464fbfd0e1ba53c4112f", "战略大师" },
            { "d6c0498a227040c891e4e2703eb55c13", "行刑者" },
            { "21b0fc8cfbe940ecbef0114d5d27b44a", "监察官" },
            { "f95e3d9a049345ec918926f092ec67e2", "监察官" },
            { "bcefe9c41c7841c9a99b1dbac1793025", "典范" }
        };

        private static readonly Dictionary<string, string> CompanionNameZh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "RogueTrader", "行商浪人" },
            { "Abelard", "阿贝拉德" },
            { "Idira", "伊迪拉" },
            { "Argenta", "阿洁塔" },
            { "Cassia", "卡西娅" },
            { "Heinrix", "海因里希" },
            { "Kibellah", "绮贝菈" },
            { "Pasqal", "帕斯卡" },
            { "Jae", "捷伊" },
            { "Yrliet", "伊莉耶特" },
            { "Solomorne", "索罗蒙" },
            { "Ulfar", "乌尔法" },
            { "Marazhai", "玛拉斋" },
            { "Eogunn", "伊奥贡" },
            { "Stella", "斯特拉" }
        };

        public static bool IsReady
        {
            get { return _mapDb != null && _mapDb.Tables != null && _mapDb.Tables.Count > 0; }
        }

        public static void Initialize(string modPath)
        {
            _mapPath = Path.Combine(modPath, "Builds", "rt_planner_map.json");
            ReloadMap();
        }

        public static void ReloadMap()
        {
            try
            {
                if (!string.IsNullOrEmpty(_mapPath) && File.Exists(_mapPath))
                {
                    string json = File.ReadAllText(_mapPath, Encoding.UTF8);
                    PlannerMapDatabase db = JsonConvert.DeserializeObject<PlannerMapDatabase>(json);
                    if (db != null && db.Tables != null && db.CareerPaths != null)
                    {
                        db.CareerPaths = new Dictionary<string, PlannerCareerLayout>(db.CareerPaths, StringComparer.OrdinalIgnoreCase);
                        db.Tables = new Dictionary<string, Dictionary<string, string>>(db.Tables, StringComparer.OrdinalIgnoreCase);
                        _mapDb = db;
                        LastMapStatus = string.Format("rt_planner_map.json ready ({0} careers, {1} prebuilds)",
                            db.CareerPaths.Count, db.Prebuilds != null ? db.Prebuilds.Count : 0);
                        return;
                    }
                }
                _mapDb = null;
                LastMapStatus = "rt_planner_map.json not found.";
            }
            catch (Exception ex)
            {
                _mapDb = null;
                LastMapStatus = "Error loading rt_planner_map.json: " + ex.Message;
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error(LastMapStatus);
                }
            }
        }

        public static string ExtractCodeFromInput(string rawInput)
        {
            if (string.IsNullOrEmpty(rawInput)) return "";
            string s = rawInput.Trim();

            int keyIdx = s.IndexOf("buildCode=", StringComparison.OrdinalIgnoreCase);
            if (keyIdx >= 0)
            {
                s = s.Substring(keyIdx + "buildCode=".Length);
                int ampIdx = s.IndexOf('&');
                if (ampIdx >= 0) s = s.Substring(0, ampIdx);
                int hashIdx = s.IndexOf('#');
                if (hashIdx >= 0) s = s.Substring(0, hashIdx);
            }

            // Strip any stray whitespace/newlines
            StringBuilder clean = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (!char.IsWhiteSpace(ch))
                {
                    clean.Append(ch);
                }
            }
            return clean.ToString();
        }

        public static string GetCareerDisplayName(string guid, bool zh)
        {
            if (string.IsNullOrEmpty(guid)) return zh ? "未指定" : "Unspecified";
            string name;
            if (zh && CareerNameZh.TryGetValue(guid, out name)) return name;
            if (!zh && CareerNameEn.TryGetValue(guid, out name)) return name;
            if (CareerNameEn.TryGetValue(guid, out name)) return name;
            return guid.Length > 8 ? guid.Substring(0, 8) : guid;
        }

        public static string GetCharacterDisplayName(string characterId, bool zh)
        {
            if (string.IsNullOrEmpty(characterId)) return zh ? "未知角色" : "Unknown";
            if (zh)
            {
                string zhName;
                if (CompanionNameZh.TryGetValue(characterId, out zhName)) return zhName;
            }
            if (string.Equals(characterId, "RogueTrader", StringComparison.OrdinalIgnoreCase))
            {
                return zh ? "行商浪人" : "Rogue Trader";
            }
            return characterId;
        }

        public static PlannerDecodeResult Decode(string rawInput, string customName)
        {
            PlannerDecodeResult res = new PlannerDecodeResult();

            if (!IsReady)
            {
                res.ErrorEn = "Missing Builds/rt_planner_map.json. Please reinstall AutoLevelUpPro v1.1.0+.";
                res.ErrorZh = "缺少 Builds/rt_planner_map.json 映射表，请重新完整解压 v1.1.0+。";
                return res;
            }

            string code = ExtractCodeFromInput(rawInput);
            if (string.IsNullOrEmpty(code))
            {
                res.ErrorEn = "Please paste a valid rt-planner.pages.dev build code or share URL.";
                res.ErrorZh = "请先粘贴 rt-planner.pages.dev 的配装代码或完整分享链接。";
                return res;
            }

            res.RawCode = code;

            try
            {
                byte[] decoded = DecodeBase62(code);
                if (decoded.Length < 2)
                {
                    res.ErrorEn = "Build code is too short or corrupted.";
                    res.ErrorZh = "配装代码过短或格式损坏。";
                    return res;
                }

                int payloadLen = decoded[0];
                if (payloadLen <= 0 || decoded.Length < 1 + payloadLen)
                {
                    res.ErrorEn = "Invalid build code header length.";
                    res.ErrorZh = "配装代码长度校验失败（可能复制不完整）。";
                    return res;
                }

                byte[] payload = new byte[payloadLen];
                Array.Copy(decoded, 1, payload, 0, payloadLen);

                BitStreamReader reader = new BitStreamReader(payload);
                int version = reader.Read(5);
                if (version < 1 || version > 5)
                {
                    res.ErrorEn = "Unsupported rt-planner code version: " + version;
                    res.ErrorZh = "不支持的 Planner 代码版本: " + version;
                    return res;
                }
                res.FormatVersion = version;

                int charIndex = reader.Read(5);
                PlannerPrebuildInfo prebuild = null;
                if (charIndex == 1)
                {
                    res.IsMainCharacter = true;
                    res.CharacterId = "RogueTrader";
                    res.CharacterGuid = "";
                }
                else if (charIndex > 1)
                {
                    prebuild = FindPrebuildByIndex(charIndex);
                    if (prebuild == null)
                    {
                        res.ErrorEn = "Unknown character index in build code: " + charIndex;
                        res.ErrorZh = "配装代码中包含未知的角色编号: " + charIndex;
                        return res;
                    }
                    res.IsMainCharacter = false;
                    res.CharacterId = prebuild.Id;
                    res.CharacterGuid = prebuild.BlueprintId;
                }
                else
                {
                    res.ErrorEn = "Invalid character index (0) in build code.";
                    res.ErrorZh = "配装代码中的角色编号无效（0）。";
                    return res;
                }

                res.CharacterNameEn = GetCharacterDisplayName(res.CharacterId, false);
                res.CharacterNameZh = GetCharacterDisplayName(res.CharacterId, true);

                // Initialize paths from prebuild defaults first (mirrors rt-planner setCharacter)
                string firstCareerGuid = null;
                string secondCareerGuid = null;
                if (prebuild != null && prebuild.Paths != null)
                {
                    for (int i = 0; i < prebuild.Paths.Count; i++)
                    {
                        PlannerCareerLayout cp;
                        if (_mapDb.CareerPaths.TryGetValue(prebuild.Paths[i], out cp))
                        {
                            if (string.Equals(cp.Type, "First", StringComparison.OrdinalIgnoreCase))
                                firstCareerGuid = cp.Id;
                            else if (string.Equals(cp.Type, "Second", StringComparison.OrdinalIgnoreCase))
                                secondCareerGuid = cp.Id;
                        }
                    }
                }

                int careerBits = version < 3 ? 4 : GetGroupBitWidth("CareerPath");
                string readFirst = ReadGroupValue(reader, "CareerPath", careerBits);
                if (!string.IsNullOrEmpty(readFirst))
                {
                    firstCareerGuid = readFirst;
                }
                string readSecond = ReadGroupValue(reader, "CareerPath", careerBits);
                if (!string.IsNullOrEmpty(readSecond))
                {
                    secondCareerGuid = readSecond;
                }

                // Skip 9 chargen stat raises (2 bits each = 18 bits)
                for (int s = 0; s < 9; s++)
                {
                    reader.Read(2);
                }

                res.Tier1CareerGuid = firstCareerGuid;
                res.Tier2CareerGuid = secondCareerGuid;
                res.Tier3CareerGuid = ExemplarGuid;

                BuildProfile profile = new BuildProfile();
                profile.SourceTag = "rt-planner";
                profile.PlannerCode = code;
                if (!string.IsNullOrEmpty(res.CharacterGuid))
                {
                    profile.UnitGuids.Add(res.CharacterGuid);
                }
                if (!string.IsNullOrEmpty(firstCareerGuid))
                {
                    profile.Tier1Careers.Add(firstCareerGuid);
                }
                if (!string.IsNullOrEmpty(secondCareerGuid))
                {
                    profile.Tier2Careers.Add(secondCareerGuid);
                }
                profile.Tier3Careers.Add(ExemplarGuid);

                // 1. Read OriginPath (level 0) to stay bit-aligned with the stream
                if (_mapDb.OriginEntries != null)
                {
                    ReadEntries(reader, version, null, _mapDb.OriginEntries, profile, false);
                }

                // 2. Read FirstCareerPath, SecondCareerPath, ExemplarPath in exact rt-planner order
                int totalPicks = 0;
                if (!string.IsNullOrEmpty(firstCareerGuid))
                {
                    PlannerCareerLayout cp1;
                    if (_mapDb.CareerPaths.TryGetValue(firstCareerGuid, out cp1))
                    {
                        totalPicks += ReadEntries(reader, version, cp1.Id, cp1.Entries, profile, true);
                    }
                }
                if (!string.IsNullOrEmpty(secondCareerGuid))
                {
                    PlannerCareerLayout cp2;
                    if (_mapDb.CareerPaths.TryGetValue(secondCareerGuid, out cp2))
                    {
                        totalPicks += ReadEntries(reader, version, cp2.Id, cp2.Entries, profile, true);
                    }
                }
                PlannerCareerLayout cp3;
                if (_mapDb.CareerPaths.TryGetValue(ExemplarGuid, out cp3))
                {
                    totalPicks += ReadEntries(reader, version, cp3.Id, cp3.Entries, profile, true);
                }

                res.TotalPicks = totalPicks;

                string t1En = GetCareerDisplayName(firstCareerGuid, false);
                string t2En = GetCareerDisplayName(secondCareerGuid, false);
                string t1Zh = GetCareerDisplayName(firstCareerGuid, true);
                string t2Zh = GetCareerDisplayName(secondCareerGuid, true);

                string routeEn = !string.IsNullOrEmpty(secondCareerGuid) ? (t1En + " -> " + t2En) : t1En;
                string routeZh = !string.IsNullOrEmpty(secondCareerGuid) ? (t1Zh + " → " + t2Zh) : t1Zh;

                string trimmedCustom = !string.IsNullOrEmpty(customName) ? customName.Trim() : "";
                if (!string.IsNullOrEmpty(trimmedCustom))
                {
                    profile.NameEn = "[Planner] " + trimmedCustom;
                    profile.NameZh = "[Planner] " + trimmedCustom;
                }
                else
                {
                    profile.NameEn = string.Format("[Planner] {0} ({1})", res.CharacterNameEn, routeEn);
                    profile.NameZh = string.Format("[Planner] {0}（{1}）", res.CharacterNameZh, routeZh);
                }

                profile.DescriptionEn = string.Format(
                    "Imported from rt-planner.pages.dev ({0} exact picks, format v{1}).",
                    totalPicks, version);
                profile.DescriptionZh = string.Format(
                    "导入自 rt-planner.pages.dev（含 {0} 项逐级精准加点，格式 v{1}）。",
                    totalPicks, version);

                profile.Id = "planner_" + res.CharacterId.ToLowerInvariant() + "_" + ComputeShortHash(code);

                res.Profile = profile;
                res.Success = true;
                return res;
            }
            catch (Exception ex)
            {
                res.ErrorEn = "Failed to decode rt-planner code: " + ex.Message;
                res.ErrorZh = "解析 Planner 代码失败：" + ex.Message;
                return res;
            }
        }

        private static int ReadEntries(
            BitStreamReader reader,
            int version,
            string careerPathGuid,
            List<PlannerEntryLayout> entries,
            BuildProfile profile,
            bool recordPicks)
        {
            int picks = 0;
            if (entries == null) return 0;

            for (int i = 0; i < entries.Count; i++)
            {
                PlannerEntryLayout entry = entries[i];
                if (entry == null || entry.Groups == null) continue;

                for (int j = 0; j < entry.Groups.Count; j++)
                {
                    string group = entry.Groups[j];
                    int bits;
                    if (version == 1 && string.Equals(group, "ChargenForgeWorld", StringComparison.Ordinal))
                    {
                        bits = 2;
                    }
                    else if (version == 1 && string.Equals(group, "ChargenOccupation", StringComparison.Ordinal))
                    {
                        bits = 5;
                    }
                    else
                    {
                        bits = GetGroupBitWidth(group);
                    }

                    string factGuid = ReadGroupValue(reader, group, bits);
                    if (!recordPicks || string.IsNullOrEmpty(factGuid))
                    {
                        continue;
                    }

                    picks++;

                    // 1. Exact slot match: <CareerPathGuid>:<PathRank>:<SelectionBlueprintGuid>
                    string selId = (entry.SelectionIds != null && j < entry.SelectionIds.Count) ? entry.SelectionIds[j] : "";
                    if (!string.IsNullOrEmpty(careerPathGuid) && !string.IsNullOrEmpty(selId))
                    {
                        string slotKey = careerPathGuid + ":" + entry.PathRank + ":" + selId;
                        profile.ExactSlotPicks[slotKey] = factGuid;
                    }

                    // 2. Level-indexed exact list fallback
                    List<string> lvList;
                    if (!profile.LevelPicks.TryGetValue(entry.Level, out lvList))
                    {
                        lvList = new List<string>();
                        profile.LevelPicks[entry.Level] = lvList;
                    }
                    lvList.Add(factGuid);

                    // 3. Ordered PriorityFeatures fallback (includes Abilities, Talents, Attributes, Skills by GUID;
                    // each GUID only matches legal slots of its own type, giving clean fallback if a level shifts or is maxed)
                    if (!ContainsIgnoreCase(profile.PriorityFeatures, factGuid))
                    {
                        profile.PriorityFeatures.Add(factGuid);
                    }
                }
            }

            return picks;
        }

        private static bool ContainsIgnoreCase(List<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static PlannerPrebuildInfo FindPrebuildByIndex(int index)
        {
            if (_mapDb == null || _mapDb.Prebuilds == null) return null;
            for (int i = 0; i < _mapDb.Prebuilds.Count; i++)
            {
                if (_mapDb.Prebuilds[i].Index == index)
                {
                    return _mapDb.Prebuilds[i];
                }
            }
            return null;
        }

        private static string NormalizeGroup(string group)
        {
            if (string.IsNullOrEmpty(group)) return "";
            switch (group)
            {
                case "ActiveAbility":
                case "FirstCareerAbility":
                case "SecondCareerAbility":
                case "FirstOrSecondCareerAbility":
                    return "Ability";
                case "Talent":
                case "FirstCareerTalent":
                case "SecondCareerTalent":
                case "FirstOrSecondCareerTalent":
                case "CommonTalent":
                    return "Talent";
                case "None":
                case "ChargenCareerPath":
                    return "";
                default:
                    return group;
            }
        }

        private static int GetGroupBitWidth(string group)
        {
            string norm = NormalizeGroup(group);
            if (string.IsNullOrEmpty(norm)) return 0;

            Dictionary<string, string> table;
            if (!_mapDb.Tables.TryGetValue(norm, out table) || table == null)
            {
                throw new InvalidOperationException("Missing lookup table for group: " + group);
            }

            int countPlusOne = table.Count + 1;
            int bits = 0;
            int val = 1;
            while (val < countPlusOne)
            {
                val <<= 1;
                bits++;
            }
            return bits;
        }

        private static string ReadGroupValue(BitStreamReader reader, string group, int bits)
        {
            if (bits <= 0) return null;
            int idx = reader.Read(bits);
            if (idx <= 0) return null;

            string norm = NormalizeGroup(group);
            Dictionary<string, string> table;
            if (!_mapDb.Tables.TryGetValue(norm, out table) || table == null)
            {
                return null;
            }

            string guid;
            if (table.TryGetValue(idx.ToString(), out guid))
            {
                return guid;
            }
            return null;
        }

        private static byte[] DecodeBase62(string input)
        {
            List<byte> digits = new List<byte>();
            for (int i = 0; i < input.Length; i++)
            {
                int val = Base62Alphabet.IndexOf(input[i]);
                if (val < 0)
                {
                    throw new FormatException("Invalid character in build code: '" + input[i] + "'");
                }

                int carry = val;
                for (int j = 0; j < digits.Count; j++)
                {
                    int cur = digits[j] * 62 + carry;
                    digits[j] = (byte)(cur & 0xFF);
                    carry = cur >> 8;
                }
                while (carry > 0)
                {
                    digits.Add((byte)(carry & 0xFF));
                    carry >>= 8;
                }
            }

            byte[] result = new byte[digits.Count];
            for (int i = 0; i < digits.Count; i++)
            {
                result[i] = digits[digits.Count - 1 - i];
            }
            return result;
        }

        private static string ComputeShortHash(string input)
        {
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < input.Length; i++)
                {
                    hash ^= input[i];
                    hash *= 16777619u;
                }
                return hash.ToString("x8");
            }
        }

        private class BitStreamReader
        {
            private readonly byte[] _data;
            private int _bitOffset;

            public BitStreamReader(byte[] data)
            {
                _data = data;
                _bitOffset = 0;
            }

            public int Read(int bitCount)
            {
                int result = 0;
                for (int i = 0; i < bitCount; i++)
                {
                    int byteIdx = _bitOffset >> 3;
                    int bitInByte = 7 - (_bitOffset & 7);
                    int bit = 0;
                    if (byteIdx < _data.Length)
                    {
                        bit = (_data[byteIdx] >> bitInByte) & 1;
                    }
                    result = (result << 1) | bit;
                    _bitOffset++;
                }
                return result;
            }
        }
    }
}
